using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using Microsoft.AspNetCore.Mvc.Testing;
using LamuFlix.Infrastructure.Adapters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class SubtitleAcquisitionOptionsCompositionTests(ApiHostFactory factory)
    : IClassFixture<ApiHostFactory>
{
    [Fact]
    public void StartedComposition_BindsSaveEnabledFalseWithEmptyPreferences()
    {
        // arrange
        using var scope = factory.Services.CreateScope();

        // act
        var subtitles = scope.ServiceProvider.GetRequiredService<IOptions<SubtitlesOptions>>().Value;

        // assert
        subtitles.SaveEnabled.ShouldBeFalse();
        subtitles.PreferredLanguages.ShouldBeEmpty();
    }

    [Fact]
    public void StartedComposition_SurfacesUnconfiguredAcquisitionAsAPrepareTimeFailureNotAStartupFailure()
    {
        // arrange
        using var unconfigured = new ApiHostFactory(retainSweeper: false, additionalSettings: new Dictionary<string, string?>
        {
            [$"{SubtitleProviderOptions.SectionName}:{nameof(SubtitleProviderOptions.ApiKey)}"] = string.Empty,
        });
        using var scope = unconfigured.Services.CreateScope();

        // act
        var exception = Should.Throw<OptionsValidationException>(
            () => scope.ServiceProvider.GetRequiredService<IOptions<SubtitleProviderOptions>>().Value);

        // assert
        exception.Message.ShouldContain(nameof(SubtitleProviderOptions.ApiKey));
        exception.Message.ShouldContain(nameof(SubtitleProviderOptions.MaxDownloadBytes));
        exception.Message.ShouldContain(nameof(SubtitleProviderOptions.RequestTimeout));
    }

    [Fact]
    public void StartedComposition_RegistersTheSubtitleProviderAdapterWithoutOpeningAcquisitionOptions()
    {
        // arrange
        using var scope = factory.Services.CreateScope();

        // act
        var provider = scope.ServiceProvider.GetService<ISubtitleProvider>();
        var options = scope.ServiceProvider.GetService<IOptions<SubtitleProviderOptions>>();

        // assert
        provider.ShouldBeOfType<OpenSubtitlesSubtitleProvider>();
        options.ShouldNotBeNull();
    }

    [Fact]
    public void StartedComposition_RegistersAcquisitionValidatorsButNoStartupValidator()
    {
        // arrange
        using var scope = factory.Services.CreateScope();

        // act
        var subtitlesValidators = scope.ServiceProvider.GetServices<IValidateOptions<SubtitlesOptions>>();
        var providerValidators = scope.ServiceProvider.GetServices<IValidateOptions<SubtitleProviderOptions>>();
        var startupValidators = scope.ServiceProvider.GetServices<IStartupValidator>().ToArray();

        // assert
        subtitlesValidators.ShouldContain(validator => validator is SubtitlesOptionsValidator);
        providerValidators.ShouldContain(validator => validator is SubtitleProviderOptionsValidator);
        startupValidators.ShouldNotContain(validator =>
            (validator.GetType().FullName ?? string.Empty).Contains("Subtitle", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unsafe_base_url_marks_the_provider_unusable_and_keeps_the_host_running()
    {
        // arrange
        using var host = new ApiHostFactory(
            retainSweeper: false,
            retainHealthChecks: true,
            additionalSettings: new Dictionary<string, string?>
            {
                [$"{SubtitleProviderOptions.SectionName}:{nameof(SubtitleProviderOptions.BaseUrl)}"] =
                    "http://127.0.0.1:59999/",
            });
        using var scope = host.Services.CreateScope();
        var lookup = scope.ServiceProvider.GetRequiredService<SubtitleProviderLookup>();
        using var client = host.CreateClient();

        // act
        lookup.TryGet(OpenSubtitlesSubtitleProvider.ProviderName, out var registration).ShouldBeTrue();
        var response = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);

        // assert
        registration.Availability.State.ShouldBe(SubtitleProviderState.Unusable);
        registration.Availability.Reason.ShouldBe(SubtitleProviderReason.UnsafeBaseUrl);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public void StartedComposition_RegistersTheLinkHostRefusalsAsOneProcessWideInstance()
    {
        // arrange
        using var scope = factory.Services.CreateScope();

        // act
        var root = factory.Services.GetRequiredService<SubtitleLinkHostRefusals>();
        var again = factory.Services.GetRequiredService<SubtitleLinkHostRefusals>();
        var scoped = scope.ServiceProvider.GetRequiredService<SubtitleLinkHostRefusals>();

        // assert
        again.ShouldBeSameAs(root);
        scoped.ShouldBeSameAs(root);
    }
}
