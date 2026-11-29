# DEV-575 Conclusions (Patron rulings)

## Already decided by ticket text (cited, not re-ruled)
- HLS fMP4, video copy, AAC stereo: Scope 1. hls.js approved npm dep: Scope 4. Playlist and segment routes under `/api/movies/{id}/stream`, same folder auth, only app-generated files: Scope 5. Whole-file conversion removed, replaces DEV-572 Q1/Q2: Scope 6. Limits 2 concurrent / 60 min idle / 20 GiB, nothing in library, no schema change: Scope 7.

## Q1 - Keyframe index reader (charter 2.3 item 1)
Ruling: own minimal EBML/Matroska Cues reader in `LamuFlix.Infrastructure/Streaming`; no new NuGet package.
- Basis: Scope 2 (no whole-file read with a usable index) and AC1; ticket evidence shows a small parser read 1888 cues in 0.18 s; only `hls.js` is an approved new dependency (Scope 4), and no .NET package was proposed.
- Element set and bounds per Keel A1: EBML DocType matroska/webm; Segment data base; SeekHead (one chained hop); Info TimecodeScale (default 1000000) and Duration; Tracks video TrackEntry (same track as primary video today); Cues CueTime per video CueTrack. Skip other elements by size; reject Cues over 32 MiB or any element overrunning EOF.
- Unusable index (routes to Q2 path): no Cues seek entry or wrong ID; no video-track cue; first cue over 1 s; any cue gap or tail-to-Duration gap over 20 s; no Duration (ffprobe duration fallback allowed only without a whole-file read).

## Q2 - No usable index and non-MKV containers (charter 2.3 items 4, 5)
Ruling: one-time keyframe scan is the single fallback for any file without a usable Cues index; no MP4 stss/stts reader in this ticket.
- Basis: ticket Open question 2 offers scan-with-preparing; PRODUCT 2 (no speculative work, container mix unmeasured); a later container reader plugs into the same keyframe-source seam as a follow-up if data warrants (noted, no ticket).
- Scan runs ffprobe (key packets of the primary video stream) through the existing `IProcessRunner`, never `Process.Start` directly; deduplicated per source version and counted against the same 2-concurrent gate as conversion (Scope 7). Result cached as a small sidecar in the scratch directory keyed by source version (path, size, mtime); survives restart, no schema change, evicted on version change or under the 20 GiB cap oldest first. MKV Cues results cached in memory only.
- API (item 4): playlist GET waits up to 10 s for a running scan, then returns 503 with `Retry-After: 5`, no body; other failures return the standard problem response (AC11). No new DTO field. Player retries the manifest on 503 with a Preparing message; any non-503 failure shows the error.
- Test selection: AC1/AC4 movies are MKVs whose Cues pass Q1 (Scope 2 limits the no-whole-read promise to usable-index files); index-less files must meet AC2, AC3, AC5-AC11 once prepared. AC13 AC3 fixture carries Cues; scan fallback unit-tested with a stubbed `IProcessRunner`.
