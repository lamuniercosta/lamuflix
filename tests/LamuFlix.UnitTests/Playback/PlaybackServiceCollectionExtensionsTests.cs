using System;
using System.Collections.Generic;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Playback;
using LamuFlix.ServiceDefaults;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LamuFlix.UnitTests.Playback;

public sealed class PlaybackServiceCollectionExtensionsTests
{
    private const string SelectedFile = "/library/film.mkv";

    [Theory]
    [InlineData(true, typeof(ProcessMediaPlayerLauncher))]
    [InlineData(false, typeof(DisabledMediaPlayerLauncher))]
    public void AddLamuFlixPlayback_ResolvesLauncherFromLocalPlayFlag(bool localPlay, Type expected)
    {
        // arrange
        var services = NewServices(localPlay, []);

        // act
        services.AddLamuFlixPlayback();

        // assert
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IMediaPlayerLauncher>().ShouldBeOfType(expected);
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "LocalPlay is disabled in this environment.")]
    public void AddLamuFlixPlayback_ResolvedLauncher_GuardsEnsureEnabledFromLocalPlayFlag(bool localPlay, string? expectedMessage)
    {
        // arrange
        var services = NewServices(localPlay, []);
        services.AddLamuFlixPlayback();

        // act
        using var provider = services.BuildServiceProvider();
        var launcher = provider.GetRequiredService<IMediaPlayerLauncher>();
        var exception = Record.Exception(launcher.EnsureEnabled);

        // assert
        if (expectedMessage is null)
        {
            exception.ShouldBeNull();
            return;
        }

        exception.ShouldBeOfType<FeatureDisabledException>().Message.ShouldBe(expectedMessage);
    }

    private static ServiceCollection NewServices(bool localPlay, Dictionary<string, string?> values)
    {
        values[$"{FeatureOptions.SectionName}:{nameof(FeatureOptions.LocalPlay)}"] = localPlay ? "true" : "false";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IFileSystem>(new MockFileSystem(new Dictionary<string, MockFileData>
        {
            [SelectedFile] = new MockFileData("video"),
        }));
        services.AddLamuFlixOptions();
        return services;
    }
}
