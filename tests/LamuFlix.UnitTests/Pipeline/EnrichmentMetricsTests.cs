using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Pipeline;

namespace LamuFlix.UnitTests.Pipeline;

[Collection(nameof(MetricsCollection))]
public sealed class EnrichmentMetricsTests
{
    private const string MeterName = "LamuFlix";
    private const string DurationInstrumentName = "lamuflix.enrichment.duration";
    private const string OutcomeInstrumentName = "lamuflix.enrichment.outcome";
    private const string ImportInstrumentName = "lamuflix.import.count";
    private const string SubtitleDurationInstrumentName = "lamuflix.subtitle.duration";
    private const string SubtitleOutcomeInstrumentName = "lamuflix.subtitle.outcome";

    [Fact]
    public void ApplicationMeter_PublishesExactlyTheRuledInstruments()
    {
        // arrange
        _ = EnrichmentMetrics.EnrichmentDuration;
        SubtitleTelemetry.Complete(null, new MovieId(1), TelemetryConstants.SubtitleSavedOutcome, TimeSpan.Zero);
        using var capture = new ApplicationMeterCapture();

        // assert
        capture.PublishedInstruments.Count.ShouldBe(5);
        capture.PublishedInstruments.Keys.ShouldContain(DurationInstrumentName);
        capture.PublishedInstruments.Keys.ShouldContain(OutcomeInstrumentName);
        capture.PublishedInstruments.Keys.ShouldContain(ImportInstrumentName);
        capture.PublishedInstruments.Keys.ShouldContain(SubtitleDurationInstrumentName);
        capture.PublishedInstruments.Keys.ShouldContain(SubtitleOutcomeInstrumentName);
        capture.PublishedInstruments[DurationInstrumentName].Meter.Name.ShouldBe(MeterName);
        capture.PublishedInstruments[OutcomeInstrumentName].Meter.Name.ShouldBe(MeterName);
        capture.PublishedInstruments[ImportInstrumentName].Meter.Name.ShouldBe(MeterName);
    }

    [Fact]
    public void SubtitleInstruments_CarryTheRuledTypesAndUnits()
    {
        // arrange
        SubtitleTelemetry.Complete(null, new MovieId(1), TelemetryConstants.SubtitleSavedOutcome, TimeSpan.Zero);
        using var capture = new ApplicationMeterCapture();

        // assert
        capture.PublishedInstruments[SubtitleDurationInstrumentName]
            .ShouldBeOfType<Histogram<double>>()
            .Unit.ShouldBe("s");
        capture.PublishedInstruments[SubtitleOutcomeInstrumentName]
            .ShouldBeOfType<Counter<long>>()
            .Unit.ShouldBeNull();
    }

    [Fact]
    public void PublishedInstruments_CarryTheRuledTypesAndUnits()
    {
        // arrange
        _ = EnrichmentMetrics.EnrichmentDuration;
        using var capture = new ApplicationMeterCapture();

        // assert
        capture.PublishedInstruments[DurationInstrumentName]
            .ShouldBeOfType<Histogram<double>>()
            .Unit.ShouldBe("s");
        capture.PublishedInstruments[OutcomeInstrumentName]
            .ShouldBeOfType<Counter<long>>()
            .Unit.ShouldBeNull();
        capture.PublishedInstruments[ImportInstrumentName]
            .ShouldBeOfType<Counter<long>>()
            .Unit.ShouldBeNull();
    }

    private sealed class ApplicationMeterCapture : IDisposable
    {
        private readonly ConcurrentDictionary<string, Instrument> publishedInstruments = new(StringComparer.Ordinal);
        private readonly MeterListener listener;

        public ApplicationMeterCapture()
        {
            listener = new MeterListener
            {
                InstrumentPublished = (instrument, _) =>
                {
                    if (!string.Equals(instrument.Meter.Name, MeterName, StringComparison.Ordinal))
                    {
                        return;
                    }

                    publishedInstruments[instrument.Name] = instrument;
                },
            };
            listener.Start();
        }

        public IReadOnlyDictionary<string, Instrument> PublishedInstruments => publishedInstruments;

        public void Dispose() => listener.Dispose();
    }
}
