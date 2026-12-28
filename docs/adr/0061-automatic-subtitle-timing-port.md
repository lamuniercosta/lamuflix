---
status: proposed
---

# Automatic subtitle timing behind a Core port

**Ticket** subtitle-auto-timing (feat/subtitle-auto-timing)

## Context

A subtitle file made for another release of the same film can run a constant number of seconds late or early. The player already has a manual "Subtitle delay" setting. Measuring the offset on the server lets the player use the measured value as the default, while leaving the subtitle file itself unchanged.

## Decision

Add one port, `LamuFlix.Core.Ports.ISubtitleTimingService`, with one method: `GetOrStart(videoPath, subtitlePath)` returns the current `SubtitleTimingState` (`Measuring`, `Measured` with a delay in milliseconds, or `Unclear`). The first call for a film and subtitle pair starts one background measurement and answers `Measuring` at once. The port takes fully qualified paths resolved inside the authorized library root, and the same pair of files, identified by path, size and modification time plus an algorithm version, is measured once. Results are kept in memory and as one small JSON file per pair under the stream conversion scratch directory. Failures are remembered in memory only and reported as `Unclear`, never as an error.

The matching itself is pure Core code: a lenient SRT cue reader and a matcher that correlates cue on-screen intervals against five windows sampled from the film, trying every shift from -60 s to +60 s in 0.1 s steps. It uses an embedded text subtitle track when one is present and its verdict is clear, and otherwise measures sound level in 100 ms steps. A verdict is only `Clear` when the best correlation, its margin over the best rival shift more than 2 s away, and the number of windows agreeing on the shift all pass the limits for that reference kind. Anything else is `Unclear`.

The HTTP surface is `GET /api/movies/{id}/subtitles/{trackId}/timing`, resolving the movie, folder authorisation and track exactly like the existing subtitle content route. A successful subtitle download also starts a measurement for the published file; a failure to start one never fails the download.

## Alternatives considered

- Measuring in the browser: the player has no access to the film's embedded tracks or sound, and would need the whole file downloaded first.
- Always trusting a provider or file-name match: the offset is a property of the release the file was made for, so only measuring against the film itself can find it.
- Returning an error while measuring: playback must not wait for or fail on a background measurement, so `Measuring` and `Unclear` both carry a zero delay.

## Consequences

This adds one named Core port, so Principle I of the constitution is amended (2.4.0) and the architecture-test whitelist gains `ISubtitleTimingService`. The matcher limits are provisional constants in Core, one instance per reference kind, ready to tune from real films. Measurements run one at a time on the server and use ffmpeg, so very short films and films without usable sound or cues answer `Unclear`. Subtitle files are never modified.
