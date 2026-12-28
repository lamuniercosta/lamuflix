---
status: accepted
---

# Progressive HLS audio conversion

DEV-575 replaces ADR 0050's completed-MP4 delivery for AC3, E-AC3 and DTS with progressive HLS. The browser can play and seek before conversion completes. [ADR 0050](0050-browser-stream-audio-conversion-port.md)

## Decision

Keep the Core port `IStreamConversionService`, its Infrastructure adapter, the existing audio probe and selection rules, and the `IProcessRunner` boundary. Add HLS members to the port, migrate the API callers, then remove the completed-MP4 implementation, its range-serving path for converted movies, `PrepareAsync`, `OpenReadAsync`, and their result and reader lease types in the same Build PR. Supported audio keeps direct range streaming.

Build a complete VOD playlist from source keyframes on the first successful response. Read Matroska Cues first. When the index is unusable or the source is outside Matroska, share one ffprobe scan per source version and keep its result in a scratch sidecar. Run ffmpeg continuously from the requested position, with the agreed pre-roll for seeks. Copy video into fragmented MP4 and convert the selected audio to AAC stereo. Preserve source timestamps so the player can keep existing subtitle timing. Validate each run's init against the canonical init for the source version and audio ordinal before publishing its media.

Keep scan and conversion work under the same two-slot gate. Store finalized media in application scratch under a hashed source version and audio ordinal. Revalidate the source version before publishing or reusing media. Apply the 60-minute idle limit and 20 GiB scratch limit, and keep scan sidecars across startup cleanup. Stop owned process trees and observe exit before releasing their slots or deleting their staging output.

Authorize each HLS GET through the existing folder boundary and serve only final application-generated media for the authorized source and audio ordinal. The browser discovers playback mode from the playlist route, uses same-origin credentials, and loads hls.js only after a successful HLS playlist response. Error responses follow the approved ProblemDetails catalog and generated contract chain.

## Consequences

The manifest can advertise the full duration while media is still being generated. The scheduler can start a run near a seek target without converting earlier segments. Stable init and source timestamps make cross-run playback and subtitle timing explicit proof obligations. T002 passed P1–P5 before production HLS implementation. This ADR was accepted in the Build PR after HLS delivery and whole-file removal. Recheck ADR number collisions at the Build pre-PR rebase.

Basis for the architecture and lifecycle. [Brief, Q1–Q11 and C1–C10](../../specs/DEV-575/brief.md), [implementation plan](../../specs/DEV-575/plan.md), [Patron rulings and pickup receipt](../../specs/DEV-575/CONCLUSIONS.md)

## Amendment: MP4 keyframe table

For MP4 sources the keyframe index is read from the moov sample tables first, and the shared ffprobe scan runs only when that read is unusable. Matroska Cues and the scan behaviour for other files are unchanged.
