# DEV-575 Conclusions (Patron rulings)

## Already decided by ticket text (cited, not re-ruled)
- HLS fMP4, video copy, AAC stereo: Scope 1. hls.js approved npm dep: Scope 4. Playlist and segment routes under `/api/movies/{id}/stream`, same folder auth, only app-generated files: Scope 5. Whole-file conversion removed, replaces DEV-572 Q1/Q2: Scope 6. Limits 2 concurrent / 60 min idle / 20 GiB, nothing in library, no schema change: Scope 7.

## Q1 - Keyframe index reader (charter 2.3 item 1)
Ruling: own minimal EBML/Matroska Cues reader in `LamuFlix.Infrastructure/Streaming`; no new NuGet package.
- Basis: Scope 2 (no whole-file read with a usable index) and AC1; ticket evidence shows a small parser read 1888 cues in 0.18 s; only `hls.js` is an approved new dependency (Scope 4), and no .NET package was proposed.
- Element set and bounds per Keel A1: EBML DocType matroska/webm; Segment data base; SeekHead (one chained hop); Info TimecodeScale (default 1000000) and Duration; Tracks video TrackEntry (same track as primary video today); Cues CueTime per video CueTrack. Skip other elements by size; reject Cues over 32 MiB or any element overrunning EOF.
- Unusable index (routes to Q2 path): no Cues seek entry or wrong ID; no video-track cue; first cue over 1 s; any cue gap or tail-to-Duration gap over 20 s; no Duration (ffprobe duration fallback allowed only without a whole-file read).
