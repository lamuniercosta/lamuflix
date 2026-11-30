using System;
using System.IO;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.Hosting;

var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres")
    .WithImage("pgvector/pgvector", "0.8.7-pg17")
    .WithImageSHA256("ac08538c6f8b9904c33c8224c5e5706dbe760aca29db1d096972b4052c22a75d");

var database = postgres.AddDatabase(name: "DefaultConnection", databaseName: "lamuflix");

var rabbitmq = builder.AddRabbitMQ("rabbitmq")
    .WithImage("rabbitmq", "4-alpine");

var api = builder.AddProject<Projects.LamuFlix_Api>("api")
    .WithHttpEndpoint(name: "http")
    .WithHttpHealthCheck(path: "/health/ready", endpointName: "http")
    .WithReference(database)
    .WithReference(rabbitmq)
    .WaitFor(postgres)
    .WaitFor(database)
    .WaitFor(rabbitmq)
    .WithEnvironment("DOTNET_ENVIRONMENT", "Development")
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WithEnvironment("Database__ApplyMigrationsOnStartup", "true")
    .WithEnvironment("RabbitMq__HostName", rabbitmq.Resource.PrimaryEndpoint.Property(EndpointProperty.Host))
    .WithEnvironment("RabbitMq__Port", rabbitmq.Resource.PrimaryEndpoint.Property(EndpointProperty.Port))
    .WithEnvironment("RabbitMq__UserName", rabbitmq.Resource.UserNameReference)
    .WithEnvironment("RabbitMq__Password", rabbitmq.Resource.PasswordParameter)
    .WithEnvironment("Enrichment__ClaimLease", "00:00:30")
    .WithEnvironment("Enrichment__SweepInterval", "00:00:10")
    .WithEnvironment("RabbitMq__RetryDelay", "00:01:00");

var webDirectory = Path.GetFullPath(Path.Combine(builder.AppHostDirectory, "..", "..", "web"));

if (UseServiceFakes(builder))
{
    ConfigureServiceFakes(builder, api, webDirectory);
}

builder.AddExecutable(
        "web",
        "node",
        webDirectory,
        new[] { "node_modules/vite/bin/vite.js", "--port", "5173", "--strictPort" })
    .WithHttpEndpoint(port: 5173, targetPort: 5173, name: "http")
    .WithEnvironment("VITE_API_BASE_URL", api.GetEndpoint("http"))
    .WaitFor(api)
    .WithHttpHealthCheck(path: "/", endpointName: "http")
    .WithEndpointProxySupport(false);

builder.Build().Run();

static bool UseServiceFakes(IDistributedApplicationBuilder builder)
{
    var configured = Environment.GetEnvironmentVariable("UseServiceFakes");
    return string.IsNullOrWhiteSpace(configured)
        ? builder.Environment.IsDevelopment()
        : bool.TryParse(configured, out var enabled) && enabled;
}

static void ConfigureServiceFakes(
    IDistributedApplicationBuilder builder,
    IResourceBuilder<ProjectResource> api,
    string webDirectory)
{
    var repositoryDirectory = Path.GetFullPath(Path.Combine(webDirectory, ".."));
    var stubScript = Path.Combine(webDirectory, "e2e", "stub.mjs");
    var fixturesDirectory = Path.Combine(repositoryDirectory, "tests", "fakes");
    var certificate = Environment.GetEnvironmentVariable("LAMUFLIX_FAKE_TLS_CERT_FILE");
    var certificateKey = Environment.GetEnvironmentVariable("LAMUFLIX_FAKE_TLS_KEY_FILE");
    var libraryPath = Environment.GetEnvironmentVariable("LAMUFLIX_FAKE_LIBRARY_PATH")
        ?? Path.Combine(repositoryDirectory, "docker", "sample-library");

    RequireFakeFile(stubScript, "stub.mjs");
    RequireFakeDirectory(Path.Combine(fixturesDirectory, "omdb", "mappings"), "fixtures");
    certificate = RequireFakeFile(certificate, "TLS certificate");
    certificateKey = RequireFakeFile(certificateKey, "TLS certificate key");

    var serviceFakes = builder.AddContainer("service-fakes", "docker.io/library/node", "26.12-alpine")
        .WithHttpEndpoint(name: "http", targetPort: 18080)
        .WithHttpsEndpoint(name: "https", targetPort: 18443);

    var httpEndpoint = RequireFakeEndpoint(serviceFakes, "http");
    var httpsEndpoint = RequireFakeEndpoint(serviceFakes, "https");
    var linkEndpoint = RequireFakeEndpoint(
        serviceFakes,
        "https",
        KnownNetworkIdentifiers.LocalhostNetwork);

    serviceFakes
        .WithBindMount(stubScript, "/e2e/stub.mjs", isReadOnly: true)
        .WithBindMount(fixturesDirectory, "/e2e/fakes", isReadOnly: true)
        .WithBindMount(certificate, "/e2e/tls/cert.pem", isReadOnly: true)
        .WithBindMount(certificateKey, "/e2e/tls/key.pem", isReadOnly: true)
        .WithEnvironment("E2E_STUB_PORT", "18080")
        .WithEnvironment("E2E_STUB_TLS_PORT", "18443")
        .WithEnvironment("E2E_STUB_BIND_HOST", "0.0.0.0")
        .WithEnvironment("E2E_STUB_FIXTURES_DIR", "/e2e/fakes")
        .WithEnvironment("E2E_STUB_TLS_CERT_FILE", "/e2e/tls/cert.pem")
        .WithEnvironment("E2E_STUB_TLS_KEY_FILE", "/e2e/tls/key.pem")
        .WithEnvironment("E2E_STUB_LINK_HOST", "localhost")
        .WithEnvironment("E2E_STUB_LINK_BASE_URL", linkEndpoint.Property(EndpointProperty.Url))
        .WithEnvironment("E2E_STUB_SUBTITLE_API_KEY", "fake-key")
        .WithEnvironment("E2E_STUB_FAKE_MODE", "true")
        .WithArgs("node", "/e2e/stub.mjs", "serve");

    api.WaitFor(serviceFakes)
        .WithEnvironment("Omdb__ApiKey", "fake-key")
        .WithEnvironment("Omdb__BaseUrl", ReferenceExpression.Create($"{httpEndpoint.Property(EndpointProperty.Url)}/"))
        .WithEnvironment("Tmdb__Enabled", "true")
        .WithEnvironment("Tmdb__ApiKey", "fake-key")
        .WithEnvironment("Tmdb__BaseUrl", ReferenceExpression.Create($"{httpEndpoint.Property(EndpointProperty.Url)}/"))
        .WithEnvironment("Ollama__Endpoint", ReferenceExpression.Create($"{httpEndpoint.Property(EndpointProperty.Url)}/"))
        .WithEnvironment("Subtitles__SaveEnabled", "true")
        .WithEnvironment("Subtitles__PreferredLanguages__0", "en")
        .WithEnvironment("Subtitles__OpenSubtitles__ApiKey", "fake-key")
        .WithEnvironment("Subtitles__OpenSubtitles__BaseUrl", ReferenceExpression.Create($"{httpsEndpoint.Property(EndpointProperty.Url)}/"))
        .WithEnvironment("Subtitles__OpenSubtitles__UserAgent", "LamuFlix-FakeMode/DEV-549")
        .WithEnvironment("Subtitles__OpenSubtitles__DownloadAllowedHosts__0", "localhost")
        .WithEnvironment("Subtitles__OpenSubtitles__DownloadLinkHost", "localhost")
        .WithEnvironment("Subtitles__OpenSubtitles__MaxDownloadBytes", "1048576")
        .WithEnvironment("Subtitles__OpenSubtitles__RequestTimeout", "00:00:15")
        .WithEnvironment("Library__RootPath", libraryPath);
}

static string RequireFakeFile(string? path, string description)
{
    if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
    {
        throw new InvalidOperationException(
            $"service-fakes: cannot resolve {description} for the fake launch (path: {path ?? "<missing>"}).");
    }

    return path;
}

static void RequireFakeDirectory(string path, string description)
{
    if (!Directory.Exists(path))
    {
        throw new InvalidOperationException(
            $"service-fakes: cannot resolve {description} for the fake launch (path: {path}).");
    }
}

static EndpointReference RequireFakeEndpoint(
    IResourceBuilder<ContainerResource> serviceFakes,
    string name,
    NetworkIdentifier? network = null)
{
    try
    {
        return network is null
            ? serviceFakes.GetEndpoint(name)
            : serviceFakes.GetEndpoint(name, network);
    }
    catch (Exception error)
    {
        throw new InvalidOperationException(
            $"service-fakes: cannot resolve the '{name}' fake endpoint wiring.", error);
    }
}
