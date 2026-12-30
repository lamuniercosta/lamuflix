using System;
using System.Linq;
using System.Threading.Tasks;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.RabbitMq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace LamuFlix.UnitTests.RabbitMq;

public sealed class ThumbnailCompositionTests
{
    [Fact]
    public void ThumbnailRequestedArguments_DeclareAQuorumQueueWithSingleActiveConsumerAndDeadLettering()
    {
        // arrange
        var arguments = RabbitMqTopology.ThumbnailRequestedArguments();

        // act
        var queueType = arguments["x-queue-type"];
        var singleActiveConsumer = arguments["x-single-active-consumer"];
        var deadLetterExchange = arguments["x-dead-letter-exchange"];
        var deadLetterRoutingKey = arguments["x-dead-letter-routing-key"];

        // assert
        queueType.ShouldBe("quorum");
        singleActiveConsumer.ShouldBe(true);
        deadLetterExchange.ShouldBe(RabbitMqTopology.ExchangeName);
        deadLetterRoutingKey.ShouldBe(RabbitMqTopology.ThumbnailDeadLetterQueue);
        arguments.Keys.ShouldNotContain("x-delivery-limit");
    }

    [Theory]
    [InlineData(false, typeof(InactiveThumbnailConsumer))]
    [InlineData(true, typeof(ThumbnailConsumer))]
    public async Task AddLamuFlixRabbitMq_UsesTheStartupThumbnailFlagToChooseTheConsumer(
        bool enabled,
        Type expected)
    {
        // arrange
        var services = NewServices(new ThumbnailOptions { Enabled = enabled });
        services.AddLamuFlixRabbitMq();

        // act
        await using var provider = services.BuildServiceProvider();
        var selected = provider.GetServices<IHostedService>()
            .Where(service => service is ThumbnailConsumer or InactiveThumbnailConsumer)
            .ToArray();

        // assert
        selected.Length.ShouldBe(1);
        selected[0].GetType().ShouldBe(expected);
    }

    private static ServiceCollection NewServices(ThumbnailOptions thumbnailOptions)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Substitute.For<IHostEnvironment>());
        services.AddSingleton(Substitute.For<IThumbnailGenerator>());
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(thumbnailOptions));
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(new LibraryOptions
        {
            RootPath = "library",
        }));
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(new RabbitMqOptions
        {
            HostName = "broker",
            RetryDelay = TimeSpan.FromSeconds(30),
        }));
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(new EnrichmentOptions
        {
            MaxAttempts = 3,
            ClaimLease = TimeSpan.FromSeconds(5),
        }));
        return services;
    }
}
