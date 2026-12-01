using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace LamuFlix.Api.Status;

public abstract class RegisteredHealthStatusCheck : IStatusCheck
{
    private readonly HealthCheckService healthCheckService;

    protected RegisteredHealthStatusCheck(
        HealthCheckService healthCheckService,
        string name,
        int order,
        string fix,
        StatusKind? kind = null)
    {
        this.healthCheckService = healthCheckService;
        Name = name;
        Order = order;
        Fix = fix;
        Kind = kind ?? StatusKind.Cheap;
    }

    public int Order { get; }

    public string Name { get; }

    public StatusKind Kind { get; }

    public string Fix { get; }

    protected abstract string Label { get; }

    public virtual async Task<StatusCheck> RunAsync(CancellationToken ct)
    {
        var report = await healthCheckService.CheckHealthAsync(
            registration => string.Equals(registration.Name, Name, StringComparison.Ordinal),
            ct);
        if (!report.Entries.TryGetValue(Name, out var entry))
        {
            return Result(StatusState.Failing, "The check reported no result.");
        }

        return entry.Status switch
        {
            HealthStatus.Healthy => Result(StatusState.Ok, $"{Label} is healthy."),
            HealthStatus.Degraded => Result(StatusState.Warning, $"{Label} is degraded."),
            _ => Result(StatusState.Failing, $"{Label} is unhealthy."),
        };
    }

    protected StatusCheck Result(StatusState state, string summary) =>
        new(Name, Kind, state, summary, Fix);
}

public sealed class PostgresStatusCheck(HealthCheckService healthCheckService)
    : RegisteredHealthStatusCheck(
        healthCheckService,
        "postgres",
        2,
        "Check the database connection string and that Postgres is running.")
{
    protected override string Label => "Postgres";
}

public sealed class RabbitMqStatusCheck(HealthCheckService healthCheckService)
    : RegisteredHealthStatusCheck(
        healthCheckService,
        "rabbitmq",
        3,
        "Check RabbitMq:HostName and that the broker is running.")
{
    protected override string Label => "RabbitMQ";
}

public sealed class OutboxRelayStatusCheck(HealthCheckService healthCheckService)
    : RegisteredHealthStatusCheck(
        healthCheckService,
        "outbox-relay",
        4,
        "Check the outbox relay host service and RabbitMq:HostName.")
{
    protected override string Label => "The outbox relay";
}

public abstract class ConsumerStatusCheck(
    HealthCheckService healthCheckService,
    IOptions<HealthCheckServiceOptions> registrations,
    string name,
    int order,
    string fix)
    : RegisteredHealthStatusCheck(healthCheckService, name, order, fix)
{
    public override async Task<StatusCheck> RunAsync(CancellationToken ct)
    {
        var registered = registrations.Value.Registrations.Any(
            registration => string.Equals(registration.Name, Name, StringComparison.Ordinal));
        return registered
            ? await base.RunAsync(ct)
            : Result(StatusState.Off, $"{Label} is not enabled by configuration.");
    }
}

public sealed class EnrichmentConsumerStatusCheck(
    HealthCheckService healthCheckService,
    IOptions<HealthCheckServiceOptions> registrations)
    : ConsumerStatusCheck(
        healthCheckService,
        registrations,
        "enrichment-consumer",
        5,
        "Check RabbitMq:HostName and register the enrichment consumer prerequisites.")
{
    protected override string Label => "The enrichment consumer";
}

public sealed class FeaturesConsumerStatusCheck(
    HealthCheckService healthCheckService,
    IOptions<HealthCheckServiceOptions> registrations)
    : ConsumerStatusCheck(
        healthCheckService,
        registrations,
        "features-consumer",
        6,
        "Check RabbitMq:HostName and register the features consumer prerequisites.")
{
    protected override string Label => "The features consumer";
}
