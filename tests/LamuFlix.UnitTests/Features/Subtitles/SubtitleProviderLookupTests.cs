using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class SubtitleProviderLookupTests
{
    private const string Alpha = "alpha";
    private const string Beta = "beta";

    [Fact]
    public void Lookup_orders_providers_by_provider_order_and_ignores_unknown_or_duplicate_names()
    {
        // arrange
        var logger = new CapturingLogger();

        // act
        var lookup = Lookup(logger, ["beta", "beta", "missing", Alpha]);

        // assert
        lookup.Providers.Select(provider => provider.ProviderId).ShouldBe([Beta, Alpha]);
        logger.Messages.ShouldContain(message => message.Contains("duplicate_provider_order", StringComparison.Ordinal));
        logger.Messages.ShouldContain(message => message.Contains("unknown_provider_order", StringComparison.Ordinal));
    }

    [Fact]
    public void Lookup_appends_providers_omitted_from_provider_order_in_registration_order()
    {
        // act
        var lookup = Lookup(new CapturingLogger(), [Beta]);

        // assert
        lookup.Providers.Select(provider => provider.ProviderId).ShouldBe([Beta, Alpha]);
    }

    [Fact]
    public void Lookup_resolves_a_provider_by_its_stable_id()
    {
        // act
        var lookup = Lookup(new CapturingLogger(), []);

        // assert
        lookup.TryGet(Alpha, out var alpha).ShouldBeTrue();
        alpha.ProviderId.ShouldBe(Alpha);
        lookup.TryGet("missing", out _).ShouldBeFalse();
    }

    [Fact]
    public void Lookup_marks_an_unsafe_provider_unusable_with_a_redacted_warning_and_no_host_abort()
    {
        // arrange
        const string rawUrl = "http://user:secret@api.example.invalid/v1/?token=abc";
        var logger = new CapturingLogger();
        var configuration = SubtitleProviderConfiguration.Unsafe(Alpha, SupportedCapabilities());

        // act
        var lookup = Lookup(logger, [], configuration);
        var provider = lookup.TryGet(Alpha, out var found) ? found : throw new InvalidOperationException();

        // assert
        provider.Availability.State.ShouldBe(SubtitleProviderState.Unusable);
        provider.Availability.Reason.ShouldBe(SubtitleProviderReason.UnsafeBaseUrl);
        provider.Availability.IsUsable.ShouldBeFalse();
        logger.Messages.ShouldContain(message =>
            message.Contains(Alpha, StringComparison.Ordinal)
            && message.Contains("unsafe_base_url", StringComparison.Ordinal)
            && !message.Contains(rawUrl, StringComparison.Ordinal)
            && !message.Contains("secret", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, true, SubtitleProviderState.Off, SubtitleProviderReason.Off)]
    [InlineData(true, false, SubtitleProviderState.Off, SubtitleProviderReason.ProviderNotConfigured)]
    public void Lookup_marks_a_provider_off_before_any_io(
        bool enabled,
        bool configured,
        SubtitleProviderState state,
        SubtitleProviderReason reason)
    {
        // arrange
        var configuration = new SubtitleProviderConfiguration(
            Alpha,
            enabled,
            configured,
            UnsafeBaseUrl: false,
            SupportedCapabilities(),
            TimeSpan.Zero);

        // act
        var lookup = Lookup(new CapturingLogger(), [], configuration);
        lookup.TryGet(Alpha, out var provider).ShouldBeTrue();

        // assert
        provider.Availability.State.ShouldBe(state);
        provider.Availability.Reason.ShouldBe(reason);
        provider.Availability.IsUsable.ShouldBeFalse();
    }

    [Fact]
    public void Lookup_owns_one_observation_state_object_per_provider_for_the_host_lifetime()
    {
        // arrange
        var lookup = Lookup(new CapturingLogger(), []);
        lookup.TryGet(Alpha, out var first).ShouldBeTrue();
        var outcome = new SubtitleProviderOutcome(Alpha, SubtitleProviderState.Ok, SubtitleProviderReason.Ok);

        // act
        lookup.Observe(Alpha, outcome);
        lookup.TryGet(Alpha, out var again).ShouldBeTrue();

        // assert
        again.ShouldBeSameAs(first);
        again.LastObservation.ShouldNotBeNull();
        again.LastObservation.Value.Outcome.ShouldBe(outcome);
    }

    [Fact]
    public async Task Lookup_spacing_respects_cancellation_without_converting_it_to_a_timeout()
    {
        // arrange
        var lookup = Lookup(new CapturingLogger(), []);

        // act
        var act = async () => await lookup.ReserveAsync(Alpha, new CancellationToken(canceled: true));

        // assert
        await Should.ThrowAsync<OperationCanceledException>(act);
    }

    [Fact]
    public void Lookup_rejects_null_dependencies()
    {
        // arrange
        var providers = (IEnumerable<ISubtitleProvider>)[new StubProvider(Alpha)];
        var configurations = (IReadOnlyList<string>)[Alpha];
        var clock = TimeProvider.System;
        var logger = NullLogger<SubtitleProviderLookup>.Instance;
        var validConfigurations = (IReadOnlyList<SubtitleProviderConfiguration>)
            [SubtitleProviderConfiguration.Usable(Alpha, SupportedCapabilities(), TimeSpan.Zero)];

        // act + assert
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate nulls exercise the guards
        Should.Throw<ArgumentNullException>(() => new SubtitleProviderLookup(null!, validConfigurations, configurations, clock, logger));
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate nulls exercise the guards
        Should.Throw<ArgumentNullException>(() => new SubtitleProviderLookup(providers, null!, configurations, clock, logger));
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate nulls exercise the guards
        Should.Throw<ArgumentNullException>(() => new SubtitleProviderLookup(providers, validConfigurations, null!, clock, logger));
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate nulls exercise the guards
        Should.Throw<ArgumentNullException>(() => new SubtitleProviderLookup(providers, validConfigurations, configurations, null!, logger));
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate nulls exercise the guards
        Should.Throw<ArgumentNullException>(() => new SubtitleProviderLookup(providers, validConfigurations, configurations, clock, null!));
    }

    [Fact]
    public void Unsafe_configuration_flags_an_unsafe_base_url()
    {
        // act
        var configuration = SubtitleProviderConfiguration.Unsafe(Alpha, SupportedCapabilities());

        // assert
        configuration.UnsafeBaseUrl.ShouldBeTrue();
        configuration.Enabled.ShouldBeTrue();
        configuration.Configured.ShouldBeTrue();
    }

    [Fact]
    public void Blank_provider_order_name_is_ignored_with_a_warning()
    {
        // arrange
        var logger = new CapturingLogger();

        // act
        var lookup = Lookup(logger, ["", Beta]);

        // assert
        lookup.Providers.Select(provider => provider.ProviderId).ShouldBe([Beta, Alpha]);
        logger.Messages.ShouldContain(message => message.Contains("blank_provider_order", StringComparison.Ordinal));
        logger.Messages.ShouldNotContain(message => message.Contains("unknown_provider_order", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, SubtitleProviderState.Off, SubtitleProviderReason.Off)]
    [InlineData(true, SubtitleProviderState.Unusable, SubtitleProviderReason.ProviderNotConfigured)]
    public void Lookup_marks_a_keyed_invalid_archive_provider_without_guessing(
        bool hasCredential,
        SubtitleProviderState state,
        SubtitleProviderReason reason)
    {
        // arrange
        var configuration = new SubtitleProviderConfiguration(
            Alpha,
            Enabled: true,
            Configured: false,
            UnsafeBaseUrl: false,
            SupportedCapabilities(),
            TimeSpan.Zero,
            HasCredential: hasCredential,
            KeyedInvalidIsUnusable: true);

        // act
        var lookup = Lookup(new CapturingLogger(), [], configuration);
        lookup.TryGet(Alpha, out var provider).ShouldBeTrue();

        // assert
        provider.Availability.State.ShouldBe(state);
        provider.Availability.Reason.ShouldBe(reason);
        provider.Availability.IsUsable.ShouldBeFalse();
    }

    [Fact]
    public void Lookup_skips_providers_with_blank_ids_before_classification()
    {
        // arrange
        var logger = new CapturingLogger();

        // act
        var lookup = new SubtitleProviderLookup(
            [new StubProvider(" "), new StubProvider(Alpha)],
            [
                SubtitleProviderConfiguration.Usable(Alpha, SupportedCapabilities(), TimeSpan.Zero),
                SubtitleProviderConfiguration.Usable(" ", SupportedCapabilities(), TimeSpan.Zero),
            ],
            [],
            TimeProvider.System,
            logger);

        // assert
        lookup.TryGet(" ", out _).ShouldBeFalse();
        lookup.Providers.Select(provider => provider.ProviderId).ShouldBe([Alpha]);
    }

    [Fact]
    public void Lookup_returns_an_unlisted_provider_as_off_with_all_safety_flags_clear()
    {
        // act
        var lookup = new SubtitleProviderLookup(
            [new StubProvider(Alpha)],
            [],
            [],
            TimeProvider.System,
            new CapturingLogger());
        lookup.TryGet(Alpha, out var provider).ShouldBeTrue();

        // assert
        provider.Availability.Enabled.ShouldBeFalse();
        provider.Availability.Configured.ShouldBeFalse();
        provider.Availability.UnsafeBaseUrl.ShouldBeFalse();
        provider.Availability.IsUsable.ShouldBeFalse();
    }

    [Fact]
    public async Task Lookup_reserve_for_an_unknown_provider_completes_without_spacing()
    {
        // arrange
        var lookup = Lookup(new CapturingLogger(), []);

        // act
        await lookup.ReserveAsync("missing", CancellationToken.None);

        // assert
        lookup.TryGet("missing", out _).ShouldBeFalse();
    }

    private static IReadOnlyList<SubtitleSearchInputKind> SupportedCapabilities() =>
        [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear];

    private static SubtitleProviderLookup Lookup(
        ILogger<SubtitleProviderLookup> logger,
        IReadOnlyList<string> order,
        SubtitleProviderConfiguration? alphaConfiguration = null) =>
        new(
            [new StubProvider(Alpha), new StubProvider(Beta)],
            [
                alphaConfiguration ?? SubtitleProviderConfiguration.Usable(Alpha, SupportedCapabilities(), TimeSpan.Zero),
                SubtitleProviderConfiguration.Usable(Beta, SupportedCapabilities(), TimeSpan.Zero),
            ],
            order,
            TimeProvider.System,
            logger);

    private sealed class StubProvider(string providerId) : ISubtitleProvider
    {
        public string ProviderId => providerId;

        public IReadOnlyList<SubtitleSearchInputKind> DeclaredCapabilities =>
            [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear];

        public Task<SubtitleSearchResult> SearchAsync(SubtitleSearch search, CancellationToken cancellationToken) =>
            Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown));

        public Task<SubtitleDownload> DownloadAsync(SubtitleCandidate candidate, CancellationToken cancellationToken) =>
            Task.FromResult(new SubtitleDownload([], SubtitleQuota.Unknown));
    }

    private sealed class CapturingLogger : ILogger<SubtitleProviderLookup>
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Messages.Enqueue(formatter(state, exception));
    }
}
