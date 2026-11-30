using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Adapters;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Trait("Category", "Live")]
public sealed class LiveProviderSearchTests
{
    private const string OmdbKeyVariable = "LAMUFLIX_TEST_OMDB_API_KEY";
    private const string TmdbKeyVariable = "LAMUFLIX_TEST_TMDB_API_KEY";
    private const string OpenSubtitlesKeyVariable = "LAMUFLIX_TEST_OPENSUBTITLES_API_KEY";
    private const string OmdbHost = "www.omdbapi.com";
    private const string TmdbHost = "api.themoviedb.org";
    private const string OpenSubtitlesHost = "api.opensubtitles.com";
    private const string OtherExternalHost = "www.example.com";
    private const string UserAgent = "LamuFlix/1.0 (personal library)";
    private static readonly TimeSpan SearchBudget = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task OmdbLiveSearch_WithKey_Passes()
    {
        // arrange
        var key = RequireKey(OmdbKeyVariable);
        using var client = CreateAllowedClient(OmdbHost);
        var provider = new OmdbMetadataProvider(
            client,
            Options.Create(new OmdbOptions
            {
                ApiKey = key,
                BaseUrl = $"https://{OmdbHost}/",
            }),
            TimeProvider.System,
            NullLogger<OmdbMetadataProvider>.Instance,
            new MetadataProviderHealthState());
        using var deadline = Deadline();

        // act
        var result = await provider.FindAsync(new MetadataLookup("The Matrix", null), deadline.Token);

        // assert
        var found = result.ShouldBeOfType<MetadataLookupResult.Found>();
        found.Metadata.Title.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task TmdbLiveSearch_WithKey_Passes()
    {
        // arrange
        var key = RequireKey(TmdbKeyVariable);
        using var client = CreateAllowedClient(TmdbHost);
        var provider = new TmdbMetadataProvider(
            client,
            Options.Create(new TmdbOptions
            {
                Enabled = true,
                ApiKey = key,
                BaseUrl = $"https://{TmdbHost}/3/",
            }),
            Options.Create(new OmdbOptions()),
            TimeProvider.System,
            NullLogger<TmdbMetadataProvider>.Instance,
            new SecondaryMetadataProviderHealthState());
        using var deadline = Deadline();

        // act
        var result = await provider.FindAsync(new MetadataLookup("Inception", null), deadline.Token);

        // assert
        var found = result.ShouldBeOfType<MetadataLookupResult.Found>();
        found.Metadata.Title.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task OpenSubtitlesLiveSearch_WithKey_UsesOnlyTheApiKey()
    {
        // arrange
        var key = RequireKey(OpenSubtitlesKeyVariable);
        using var client = CreateAllowedClient(OpenSubtitlesHost);
        var provider = new OpenSubtitlesSubtitleProvider(
            client,
            Options.Create(new SubtitleProviderOptions
            {
                ApiKey = key,
                BaseUrl = $"https://{OpenSubtitlesHost}/",
                UserAgent = UserAgent,
                DownloadAllowedHosts = [OpenSubtitlesHost],
                DownloadLinkHost = "www.opensubtitles.com",
                MaxDownloadBytes = 1024,
                RequestTimeout = SearchBudget,
            }),
            Options.Create(new SubtitlesOptions()),
            TimeProvider.System,
            new SubtitleLinkHostRefusals(),
            NullLogger<OpenSubtitlesSubtitleProvider>.Instance);
        using var deadline = Deadline();

        // act
        var result = await provider.SearchAsync(
            new SubtitleSearch(null, 0, "The Matrix", ["en"]),
            deadline.Token);

        // assert
        result.Candidates.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task ConcurrentNegativeProof_KeepsAllowancesClientLocalAndImmutable()
    {
        // arrange
        var transport = new ConcurrentRecordingHandler();
        var allowance = new List<string> { OmdbHost };
        using var liveClient = GuardedHttpClientFactory.Create(transport, allowedHosts: allowance);
        using var ordinaryClient = GuardedHttpClientFactory.Create(transport);
        allowance.Clear();
        allowance.Add(OtherExternalHost);
        using var barrier = new Barrier(2);
        using var deadline = Deadline();

        // act
        var failures = await Task.WhenAll(
            DenyAsync(ordinaryClient, $"https://{OmdbHost}/", barrier, deadline.Token),
            DenyAsync(liveClient, $"https://{OtherExternalHost}/", barrier, deadline.Token));

        // assert
        failures[0].ShouldBe(TestEgressGuardHandler.BlockedRequestMessagePrefix + OmdbHost);
        failures[1].ShouldBe(TestEgressGuardHandler.BlockedRequestMessagePrefix + OtherExternalHost);
        transport.Sends.ShouldBeEmpty();
        AllowanceIsClientLocalAndImmutable(liveClient, ordinaryClient);
    }

    private static async Task<string> DenyAsync(
        HttpClient client,
        string url,
        Barrier barrier,
        CancellationToken cancellationToken)
    {
        await Task.Yield();
        barrier.SignalAndWait(cancellationToken);
        var failure = await Should.ThrowAsync<HttpRequestException>(
            () => client.GetAsync(url, cancellationToken));
        return failure.Message;
    }

    private static string RequireKey(string variable)
    {
        var key = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrWhiteSpace(key))
        {
            Assert.Skip($"Set {variable} to run this Live smoke.");
        }

        return key;
    }

    private static HttpClient CreateAllowedClient(string host) =>
        GuardedHttpClientFactory.Create(
            new SocketsHttpHandler(),
            allowedHosts: [host],
            timeout: SearchBudget);

    private static CancellationTokenSource Deadline()
    {
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(SearchBudget);
        return deadline;
    }

    private static void AllowanceIsClientLocalAndImmutable(HttpClient liveClient, HttpClient ordinaryClient)
    {
        var allowanceField = typeof(TestEgressGuardHandler)
                .GetField("allowedHosts", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The guard allowance field was not found.");
        allowanceField.IsInitOnly.ShouldBeTrue();
        typeof(TestEgressGuardHandler)
            .GetFields(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(field => field.FieldType == typeof(IReadOnlySet<string>))
            .ShouldAllBe(field => field.IsInitOnly && !field.IsStatic);

        var liveAllowance = ReadAllowance(allowanceField, liveClient).ToArray();
        var ordinaryAllowance = ReadAllowance(allowanceField, ordinaryClient).ToArray();
        liveAllowance.ShouldBe([OmdbHost]);
        ordinaryAllowance.ShouldBeEmpty();
    }

    private static IReadOnlySet<string> ReadAllowance(FieldInfo field, HttpClient client)
    {
        var value = field.GetValue(GuardOf(client))
            ?? throw new InvalidOperationException("The guard allowance was not found.");
        return (IReadOnlySet<string>)value;
    }

    private static TestEgressGuardHandler GuardOf(HttpClient client)
    {
        var handlerField = typeof(HttpMessageInvoker)
                .GetField("_handler", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The HttpClient handler field was not found.");
        var handler = handlerField.GetValue(client);
        while (handler is not null)
        {
            if (handler is TestEgressGuardHandler guard)
            {
                return guard;
            }

            handler = handler is DelegatingHandler delegating ? delegating.InnerHandler : null;
        }

        throw new InvalidOperationException("The client does not use the test egress guard.");
    }

    private sealed class ConcurrentRecordingHandler : HttpMessageHandler
    {
        public ConcurrentQueue<Uri> Sends { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Sends.Enqueue(request.RequestUri ?? throw new InvalidOperationException("The request URI was not set."));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
