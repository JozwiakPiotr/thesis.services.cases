var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres");
var casesDatabase = postgres.AddDatabase("cases");
var paymentsDatabase = postgres.AddDatabase("payments");

var apiService = builder.AddProject<Projects.CasesApp_ApiService>("apiservice")
    .WithReference(casesDatabase)
    .WithEnvironment("Keycloak__Authority", "https://keycloak.contoso.lab/realms/cases")
    .WithEnvironment("Keycloak__MetadataAddress", "http://keycloak.cases.svc.cluster.local:8080/realms/cases/.well-known/openid-configuration")
    .WithEnvironment("Keycloak__BackchannelBaseAddress", "http://keycloak.cases.svc.cluster.local:8080")
    .WaitFor(casesDatabase)
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/health", endpointName: "http");

var paymentsApi = builder.AddProject<Projects.PaymentsApp_ApiService>("paymentsapi")
    .WithReference(paymentsDatabase)
    .WithEnvironment("Keycloak__Authority", "https://keycloak.contoso.lab/realms/cases")
    .WithEnvironment("Keycloak__MetadataAddress", "http://keycloak.cases.svc.cluster.local:8080/realms/cases/.well-known/openid-configuration")
    .WithEnvironment("Keycloak__BackchannelBaseAddress", "http://keycloak.cases.svc.cluster.local:8080")
    .WaitFor(paymentsDatabase)
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/health", endpointName: "http");

builder.AddProject<Projects.DebtorApp>("debtorapp")
    .WithReference(apiService)
    .WithReference(paymentsApi)
    .WithEnvironment("Keycloak__Authority", "https://keycloak.contoso.lab/realms/cases")
    .WithEnvironment("Keycloak__MetadataAddress", "http://keycloak.cases.svc.cluster.local:8080/realms/cases/.well-known/openid-configuration")
    .WithEnvironment("Keycloak__BackchannelBaseAddress", "http://keycloak.cases.svc.cluster.local:8080")
    .WithEnvironment("ASPNETCORE_FORWARDEDHEADERS_ENABLED", "true")
    .WithEndpoint("https", endpoint => endpoint.Port = 7338)
    .WithEndpoint("http", endpoint => endpoint.Port = 5590)
    .WaitFor(apiService)
    .WaitFor(paymentsApi)
    .WithHttpHealthCheck("/health", endpointName: "http");

builder.Build().Run();
