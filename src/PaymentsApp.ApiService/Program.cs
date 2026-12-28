using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using PaymentsApp.ApiService.Features.Accounts;
using PaymentsApp.ApiService.Features.InterestAccrual;
using PaymentsApp.ApiService.Features.Payments;
using PaymentsApp.ApiService.Features.PaymentImport;
using PaymentsApp.ApiService.Infrastructure.Persistence;
using PaymentsApp.ApiService.Infrastructure.Keycloak;
using AccountEndpoints = PaymentsApp.ApiService.Features.Accounts.Endpoint;
using CollectionEffectivenessEndpoints = PaymentsApp.ApiService.Features.CollectionEffectiveness.Endpoint;
using PaymentEndpoints = PaymentsApp.ApiService.Features.Payments.Endpoint;
using PaymentImportEndpoints = PaymentsApp.ApiService.Features.PaymentImport.Endpoint;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using OpenTelemetry.Metrics;

var builder = WebApplication.CreateBuilder(args);
var apiAudience = builder.Configuration["Keycloak:Audience"] ?? "api";
var balanceReaderClientId =
    builder.Configuration["Keycloak:BalanceReaderClientId"] ?? "cases-api-auto-close";

builder.AddServiceDefaults();
builder.Services.AddOpenTelemetry()
    .WithMetrics(metrics => metrics.AddPrometheusExporter());
builder.AddNpgsqlDbContext<PaymentsDbContext>("payments");
builder.Services.AddProblemDetails();
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
    options.MultipartBodyLengthLimit = PaymentWorkbookImportService.MaximumWorkbookBytes + 64 * 1024);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddOptions<InterestAccrualOptions>()
    .Bind(builder.Configuration.GetSection(InterestAccrualOptions.SectionName))
    .Validate(
        options => options.AnnualRatePercent is >= 0 and <= 1000,
        "InterestAccrual:AnnualRatePercent must be between 0 and 1000.")
    .ValidateOnStart();
builder.Services.AddScoped<InterestAccrualService>();
builder.Services.AddSingleton<WorkbookReader>();
builder.Services.AddScoped<IPaymentWorkbookImportService, PaymentWorkbookImportService>();
builder.Services.AddHostedService<InterestAccrualWorker>();
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        var authority = builder.Configuration["Keycloak:Authority"]
            ?? throw new InvalidOperationException("Keycloak:Authority configuration is required.");
        var metadataAddress = builder.Configuration["Keycloak:MetadataAddress"]
            ?? throw new InvalidOperationException("Keycloak:MetadataAddress configuration is required.");
        var backchannelBaseAddress = builder.Configuration["Keycloak:BackchannelBaseAddress"]
            ?? throw new InvalidOperationException(
                "Keycloak:BackchannelBaseAddress configuration is required.");

        options.Authority = authority;
        options.MetadataAddress = metadataAddress;
        options.TokenValidationParameters.ValidateAudience = false;
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = context =>
            {
                var hasApiAudience = context.Principal?
                    .FindAll("aud")
                    .Any(claim => string.Equals(claim.Value, apiAudience, StringComparison.Ordinal)) == true;
                var isBalanceReader = context.Principal?
                    .HasClaim("azp", balanceReaderClientId) == true;
                if (!hasApiAudience && !isBalanceReader)
                {
                    context.Fail("The token must target the Payments API or its balance-reader client.");
                }

                return Task.CompletedTask;
            }
        };
        options.RequireHttpsMetadata = false;

        var backchannel = new HttpClient(
            new KeycloakBackchannelHandler(
                new Uri(authority),
                new Uri(backchannelBaseAddress)))
        {
            BaseAddress = new Uri(backchannelBaseAddress)
        };
        options.Backchannel = backchannel;
        options.ConfigurationManager = new ConfigurationManager<OpenIdConnectConfiguration>(
            metadataAddress,
            new OpenIdConnectConfigurationRetriever(),
            new HttpDocumentRetriever(backchannel)
            {
                RequireHttps = false
            });
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(ManagerAuthorization.PolicyName, ManagerAuthorization.CreatePolicy());
    options.AddPolicy(
        "BalanceReaders",
        policy => policy
            .RequireAuthenticatedUser()
            .RequireAssertion(context =>
                context.User.FindAll("aud").Any(claim => claim.Value == apiAudience)
                || context.User.HasClaim("azp", balanceReaderClientId)));
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});
builder.Services.AddOpenApi();
builder.Services.AddValidation();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
    await dbContext.Database.EnsureCreatedAsync();
    await dbContext.Database.ExecuteSqlRawAsync(
        """
        ALTER TABLE financial_accounts
            ADD COLUMN IF NOT EXISTS "InterestRate" numeric(9, 6) NOT NULL DEFAULT 0;
        """);
    await dbContext.Database.ExecuteSqlRawAsync(
        """
        ALTER TABLE financial_accounts
            ADD COLUMN IF NOT EXISTS "InterestType" integer NOT NULL DEFAULT 0;
        """);
    await dbContext.Database.ExecuteSqlRawAsync(
        """
        ALTER TABLE financial_accounts
            ADD COLUMN IF NOT EXISTS "InterestLastCalculatedAt" timestamp with time zone
                NOT NULL DEFAULT CURRENT_TIMESTAMP;
        """);
    await dbContext.Database.ExecuteSqlRawAsync(
        """
        ALTER TABLE financial_accounts
            ADD COLUMN IF NOT EXISTS "InterestAccrualRemainder" numeric(18, 8)
                NOT NULL DEFAULT 0;
        """);
    await dbContext.Database.ExecuteSqlRawAsync(
        """
        DO $$
        BEGIN
            IF NOT EXISTS (
                SELECT 1
                FROM pg_constraint
                WHERE conname = 'CK_financial_accounts_interest_type'
                  AND conrelid = 'financial_accounts'::regclass
            ) THEN
                ALTER TABLE financial_accounts
                    ADD CONSTRAINT "CK_financial_accounts_interest_type"
                    CHECK ("InterestType" IN (0, 1, 2));
            END IF;
        END
        $$;
        """);
    await dbContext.Database.ExecuteSqlRawAsync(
        """
        DO $$
        BEGIN
            IF NOT EXISTS (
                SELECT 1
                FROM pg_constraint
                WHERE conname = 'CK_financial_accounts_interest_rate'
                  AND conrelid = 'financial_accounts'::regclass
            ) THEN
                ALTER TABLE financial_accounts
                    ADD CONSTRAINT "CK_financial_accounts_interest_rate"
                    CHECK ("InterestRate" >= 0 AND "InterestRate" <= 1000);
            END IF;
        END
        $$;
        """);
    // EnsureCreated does not add tables to a database created by an earlier model version.
    await dbContext.Database.ExecuteSqlRawAsync(
        """
        CREATE TABLE IF NOT EXISTS manual_payments (
            "PaymentId" uuid NOT NULL PRIMARY KEY,
            "AccountId" uuid NOT NULL,
            "ExternalId" character varying(128) NOT NULL,
            "PaymentDate" timestamp with time zone NOT NULL,
            "TotalAmount" numeric(18, 2) NOT NULL,
            "PrincipalAllocation" numeric(18, 2) NOT NULL,
            "InterestAllocation" numeric(18, 2) NOT NULL,
            "AdditionalCostsAllocation" numeric(18, 2) NOT NULL,
            "RecordedAt" timestamp with time zone NOT NULL,
            CONSTRAINT "FK_manual_payments_financial_accounts_AccountId"
                FOREIGN KEY ("AccountId")
                REFERENCES financial_accounts ("AccountId")
                ON DELETE RESTRICT
        );
        """);
    await dbContext.Database.ExecuteSqlRawAsync(
        """
        CREATE UNIQUE INDEX IF NOT EXISTS ix_manual_payments_account_id_external_id
            ON manual_payments ("AccountId", "ExternalId");
        """);
}

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapGet("/", () => "Payments API is running.");
AccountEndpoints.Map(app);
PaymentEndpoints.Map(app);
PaymentImportEndpoints.Map(app);
CollectionEffectivenessEndpoints.Map(app);
app.MapDefaultEndpoints();
app.MapPrometheusScrapingEndpoint().AllowAnonymous();

app.Run();

sealed class KeycloakBackchannelHandler(
    Uri publicBaseAddress,
    Uri backchannelBaseAddress) : DelegatingHandler(new HttpClientHandler
    {
        ServerCertificateCustomValidationCallback =
            HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
    })
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (request.RequestUri is Uri uri
            && uri.Host.Equals(
                publicBaseAddress.Host,
                StringComparison.OrdinalIgnoreCase))
        {
            request.RequestUri = new UriBuilder(uri)
            {
                Scheme = backchannelBaseAddress.Scheme,
                Host = backchannelBaseAddress.Host,
                Port = backchannelBaseAddress.IsDefaultPort
                    ? -1
                    : backchannelBaseAddress.Port
            }.Uri;
        }

        return base.SendAsync(request, cancellationToken);
    }
}
