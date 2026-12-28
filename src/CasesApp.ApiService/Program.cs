using CasesApp.ApiService.Features.DebtCases;
using CasesApp.ApiService.Features.DebtCases.AutoClose;
using CasesApp.ApiService.Features.DebtCases.Commission;
using CasesApp.ApiService.Features.DebtCases.Import;
using CasesApp.ApiService.Features.Dialer;
using CasesApp.ApiService.Features.Dialer.Services;
using CasesApp.ApiService.Features.Negotiators;
using CasesApp.ApiService.Infrastructure.Keycloak;
using CasesApp.ApiService.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using OpenTelemetry.Metrics;

var builder = WebApplication.CreateBuilder(args);

// Add service defaults & Aspire client integrations.
builder.AddServiceDefaults();
builder.Services.AddOpenTelemetry()
    .WithMetrics(metrics => metrics.AddPrometheusExporter());
builder.AddNpgsqlDbContext<DebtCaseDbContext>("cases");

// Add services to the container.
builder.Services.AddProblemDetails();
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
    options.MultipartBodyLengthLimit = CaseWorkbookImportService.MaximumWorkbookBytes + 64 * 1024);
builder.Services.AddSingleton<WorkbookReader>();
builder.Services.AddScoped<ICaseWorkbookImportService, CaseWorkbookImportService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.Configure<PaymentsBalanceOptions>(options =>
{
    options.BaseAddress = builder.Configuration["PaymentsApi:BaseAddress"] ?? string.Empty;
    options.KeycloakBackchannelBaseAddress =
        builder.Configuration["Keycloak:BackchannelBaseAddress"] ?? string.Empty;
    options.KeycloakRealm = builder.Configuration["Keycloak:PaymentsReader:Realm"] ?? "cases";
    options.ClientId = builder.Configuration["Keycloak:PaymentsReader:ClientId"] ?? string.Empty;
    options.ClientSecret = builder.Configuration["Keycloak:PaymentsReader:ClientSecret"] ?? string.Empty;
});
var paymentsReaderCaPath =
    builder.Configuration["Keycloak:PaymentsReader:CaCertificatePath"]
    ?? builder.Configuration["Keycloak:Admin:CaCertificatePath"];
builder.Services.AddHttpClient<IPaymentBalanceClient, PaymentsBalanceClient>()
    .ConfigureHttpClient(client => client.Timeout = TimeSpan.FromSeconds(15))
    .ConfigurePrimaryHttpMessageHandler(() =>
        !string.IsNullOrWhiteSpace(paymentsReaderCaPath) && File.Exists(paymentsReaderCaPath)
            ? new KeycloakAdminHttpMessageHandler(paymentsReaderCaPath)
            : new HttpClientHandler());
builder.Services.Configure<AutoCloseCasesOptions>(
    builder.Configuration.GetSection("AutoCloseCases"));
builder.Services.Configure<CommissionOptions>(
    builder.Configuration.GetSection("Commission"));
builder.Services.AddOptions<AutoCloseCasesOptions>()
    .Validate(options => options.IntervalMinutes > 0,
        "AutoCloseCases:IntervalMinutes must be greater than zero.")
    .ValidateOnStart();
builder.Services.AddScoped<AutoCloseCasesService>();
builder.Services.AddOptions<CommissionOptions>()
    .Validate(options => options.RatePercent is >= 0 and <= 100,
        "Commission:RatePercent must be between 0 and 100.")
    .ValidateOnStart();
builder.Services.AddScoped<CommissionInvoiceGenerationService>();
builder.Services.AddHostedService<AutoCloseCasesWorker>();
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
        options.Audience = builder.Configuration["Keycloak:Audience"] ?? "api";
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
    options.AddPolicy("Managers", policy => policy
        .RequireAuthenticatedUser()
        .RequireAssertion(context =>
            KeycloakGroupClaims.IsMemberOf(context.User, "managers")));
    options.AddPolicy("CaseReaders", policy => policy
        .RequireAuthenticatedUser()
        .RequireAssertion(context =>
            KeycloakGroupClaims.IsMemberOf(context.User, "managers")
            || KeycloakGroupClaims.IsMemberOf(context.User, "negotiators")));
    options.AddPolicy("Negotiators", policy => policy
        .RequireAuthenticatedUser()
        .RequireAssertion(context =>
            KeycloakGroupClaims.IsMemberOf(context.User, "negotiators")));
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});
builder.Services.AddScoped<IDialerService, DialerService>();

if (builder.Configuration.GetValue<bool>("Keycloak:Admin:SynchronizationEnabled"))
{
    builder.Services.AddOptions<KeycloakAdminOptions>()
        .BindConfiguration("Keycloak:Admin")
        .Validate(options =>
            Uri.TryCreate(options.BaseAddress, UriKind.Absolute, out _),
            "Keycloak:Admin:BaseAddress must be an absolute URI.")
        .Validate(options =>
            !Uri.TryCreate(options.BaseAddress, UriKind.Absolute, out var baseAddress)
            || baseAddress.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrWhiteSpace(options.CaCertificatePath),
            "Keycloak:Admin:CaCertificatePath is required when the Admin API uses HTTPS.")
        .Validate(options =>
            string.IsNullOrWhiteSpace(options.CaCertificatePath)
            || File.Exists(options.CaCertificatePath),
            "Keycloak:Admin:CaCertificatePath must point to an existing CA certificate.")
        .Validate(options => !string.IsNullOrWhiteSpace(options.Realm),
            "Keycloak:Admin:Realm is required.")
        .Validate(options => !string.IsNullOrWhiteSpace(options.ClientId),
            "Keycloak:Admin:ClientId is required.")
        .Validate(options => !string.IsNullOrWhiteSpace(options.ClientSecret),
            "Keycloak:Admin:ClientSecret is required.")
        .Validate(options => !string.IsNullOrWhiteSpace(options.NegotiatorsGroup),
            "Keycloak:Admin:NegotiatorsGroup is required.")
        .ValidateOnStart();
    builder.Services.AddOptions<NegotiatorSyncOptions>()
        .BindConfiguration("Keycloak:Admin:Sync")
        .Validate(options => options.IntervalMinutes > 0,
            "Keycloak:Admin:Sync:IntervalMinutes must be greater than zero.")
        .ValidateOnStart();
    var caCertificatePath = builder.Configuration["Keycloak:Admin:CaCertificatePath"];
    builder.Services.AddHttpClient<IKeycloakAdminClient, KeycloakAdminClient>()
        .ConfigurePrimaryHttpMessageHandler(() =>
            string.IsNullOrWhiteSpace(caCertificatePath)
                ? new HttpClientHandler()
                : new KeycloakAdminHttpMessageHandler(caCertificatePath));
    builder.Services.AddScoped<
        INegotiatorSynchronizationService,
        NegotiatorSynchronizationService>();
    builder.Services.AddHostedService<NegotiatorSyncWorker>();
}

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<DebtCaseDbContext>();
    await dbContext.Database.OpenConnectionAsync();
    await dbContext.Database.MigrateAsync();
}

// Configure the HTTP request pipeline.
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapGet("/", () => "Cases API is running.");
app.MapDebtCaseEndpoints();
app.MapDialerEndpoints();
app.MapNegotiatorEndpoints();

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
