# Requirements Quality Checklist: Progressive HLS audio conversion

**Purpose**: Unit-test the English of DEV-575 requirements for completeness, clarity, consistency, and coverage (not runtime verification).
**Created**: 2026-11-28
**Feature**: [specs/DEV-575/spec.md](../spec.md) · [plan.md](../plan.md) · [tasks.md](../tasks.md)

**Note**: Checklist items judge whether requirements are well-written and Gate-1-ready. They do **not** claim T001, Build, acceptance, or merge readiness.

## Scope and precedence

- [x] CHK001 Ticket Scope items 1–7 and AC1–AC13 are named as authority without rewriting them into weaker goals
- [x] CHK002 Out-of-scope list includes ticket exclusions and Q2/Q5/Q7/Q8/Q9 ruling exclusions
- [x] CHK003 Scope 6 replacement of DEV-572 Q1/Q2 is explicit
- [x] CHK004 No structural owner checkbox is invented; ordinary Gate 1 remains pending

## Delivery and playback behaviour

- [x] CHK005 HLS fMP4 + video copy + AAC stereo is required in FR/SC with measurable AC1/AC2/AC3 timings
- [x] CHK006 Complete VOD playlist / full duration from first successful playlist response is unambiguous
- [x] CHK007 Seek-without-waiting-for-earlier-parts is stated separately from start-up timing
- [x] CHK008 Direct-path codecs (AAC/MP3/Opus/Vorbis) and “no hls.js on direct” are both required
- [x] CHK009 Preparing vs Loading vs Error responsibilities are distinguished (playlist 503 vs segment wait vs fatal)

## Keyframe index and fallback

- [x] CHK010 Usable Cues criteria and unusable→scan path are specified without leaving a second fallback method open
- [x] CHK011 AC1’s no-whole-file-read promise is bounded to usable-index files; index-less files defer AC1 until prepared
- [x] CHK012 Scan concurrency/sidecar/survival rules are present (not only “run ffprobe somehow”)

## API and trust boundary

- [x] CHK013 Three `hls/` routes, content types, and 409/503/500/404 behaviours are enumerated
- [x] CHK014 Folder authorization and “only app-generated files” trust boundary appear as blocking closing-bar items
- [x] CHK015 Contract chain (C# → openapi.json → types.ts) is required; no hand-rolled web DTOs
- [x] CHK016 Existing stream route 409 “HLS required” for conversion codecs is explicit

## Player and subtitles

- [x] CHK017 media-chrome kept; hls.js always for HLS; native HLS explicitly out of this ticket
- [x] CHK018 Subtitle path remains outside HLS; R1 facts close Q5 reopen condition
- [x] CHK019 Preparing copy is tied to `ASSUMPTIONS.md` `[assumed]` wording
- [x] CHK020 Ambient same-origin credential model (R3/C1) is stated for playlist discovery, every hls.js reload, and every init/fragment request

## Limits, removal, proof

- [x] CHK021 2 concurrent / 60 min idle / 20 GiB / no library writes / no schema are restated as hard limits
- [x] CHK022 Whole-file removal in the same PR (no flag) is a required story/task, not optional cleanup
- [x] CHK023 Proof task (T002) P1–P5 bars (with C6 reproducible methods) and in-spec vs structural failure split are present before production code
- [x] CHK024 Third-movie gate-full behaviour is recorded as risk, not silent AC

## Verification coverage in requirements

- [x] CHK025 AC13 unit+integration (never skip missing ffmpeg) is required
- [x] CHK026 AC12 browser evidence on both environments with decoded audio bytes > 0 is required
- [x] CHK027 AC5 manual listening at four positions is required and marked manual
- [x] CHK028 Size L three-axis review and two-round cap appear in closing bar / assumptions
- [x] CHK029 `pending recon` R6/R7 are visible so Gate 1 reviewers do not assume invented sample IDs or cluster targeting; R2 is closed (informational) and no longer listed as blocking

## Consistency across artifacts

- [x] CHK030 spec user stories map to plan approach phases and tasks.md phases without contradictory ordering
- [x] CHK031 Authorized file envelope in plan matches brief Plan decisions (including not-touched list)
- [x] CHK032 Fixture decision follows Q10 generate path given R4 (no silent reuse of 2 s temp MKV)
- [x] CHK033 CI ffmpeg: R5 “already installed” + Q10 “never skip” are both reflected (no invented workflow edit)

## Analyze amendments (D1–D7) — re-ticked after round-1 fixes

- [x] CHK034 D1: Every non-2xx from `hls/` routes and stream-route 409 is `ProblemDetails` with `traceId`; 503 also carries `Retry-After: 5`; new exception types mapped only in the single `IExceptionHandler` (spec FR-007/Scope 5; plan Constitution V + Charter §2.3 item 4; T009/T017)
- [x] CHK035 D3: `CONTEXT.md` is in the Build envelope (additions only); DEV-564 vocabulary check is a required gate covering UI copy and OpenAPI (plan + T020 + T014 checkpoint)
- [x] CHK036 D4/C8: Proposed ADR at `docs/adr/0056-progressive-hls-audio-conversion.md` is in the envelope; T019 confirms it and rechecks number conflicts; ADR carried outside Spec PR and accepted in Build; ADR 0050 retained verbatim (plan + T019)
- [x] CHK037 D7: AC12 Playwright spec is authored in Build (`web/e2e/`, T021); Downstream acceptance runs that spec

## Plan-challenge amendments (C1–C10) — re-ticked after step-6 repairs

- [x] CHK038 C1: Ambient credentials on discovery/reload/init/fragment; per-GET folder auth; final bytes only; T002/T021/T014/T017 coverage named
- [x] CHK039 C2: Async cancellable 10 s/20 s waits; no waiter slot; one shared in-flight scan; duplicate/disconnect coverage; ruled 5 s cadence retained
- [x] CHK040 C3: Owned tree stop/escalate/exit; startup wipe isolation; T017 forced-hang with real child identity and real-time exit guard
- [x] CHK041 C4: Full SHA-256 source-version tuple; revalidation; global reservations; concurrent writer/reservation-release; idle cleanup
- [x] CHK042 C5: Canonical init; frontier from contiguous finalized segments; Q9 a–e; no debounce; rapid seek churn under AC2/two slots
- [x] CHK043 C6: Reproducible P1/P2/P5 methods in plan/T002; movie 959 codec/profile; scripted AC5 record; R7 codec/Cues at T001; R6/R7 pending before T021 targets
- [x] CHK044 C7: Additive T007 → migrate T009 → remove T015; internal sealed collaborators; ArchitectureTests whitelist unchanged
- [x] CHK045 C8: ADR 0056 path/lifecycle; T019 confirm + conflict recheck; ADR 0050 retained verbatim
- [x] CHK046 C9: Source-generated EventIds; Infra vs API log ownership; Method_Condition_Expected/AAA; invariant culture test; FakeTimeProvider at T001; fixture helper
- [x] CHK047 C10: Exact six-entry RFC 7807 catalog in FR-007/plan Contract; generated ProblemDetails; type/status/context branching; titles display-only

## Notes

- Generated by `/speckit-checklist` for domain focus “progressive HLS audio conversion / AC acceptance quality”.
- Items are drafting-quality checks. Runtime evidence remains later pipeline stages.
- CHK034–CHK037 added and ticked after Keel analyze round-1 fix application (2026-11-28).
- CHK038–CHK047 added and ticked after Keel plan-challenge consolidated repairs (2026-11-28).
