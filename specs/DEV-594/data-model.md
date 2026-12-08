# Data model: SubDL language filtering (DEV-594)

**Date**: 2026-12-08 | **Branch**: `feature/594-spec`

No database entity, table, migration or persistence change is in scope (FR-020). The entities below are the in-memory and request/response shapes the feature reasons about; every evidence-dependent value is pending.

## App subtitle language (existing, read-only authority)

- **Source**: `src/LamuFlix.Core/Features/Subtitles/SupportedSubtitleLanguages.cs` (catalog `:9–60`, aliases `:71–90`, `TryResolve` `:147–160`).
- **Fields**: canonical `Code`, `EnglishName`, `NativeName`.
- **Rules**: 52 catalog entries today. `pt-BR` and `pt` are distinct entries. `TryResolve` is case-insensitive and resolves aliases (for example `pob` → `pt-BR`, `por` → `pt`).
- **Change**: none. This feature reads it; it does not edit it.

## SubDL language code (new value, beside the adapter)

- **What it is**: the code SubDL accepts in the `languages` query value for one app language.
- **Fields**: app canonical code → SubDL code; SubDL code → app canonical code (the same table read in both directions).
- **Rules**:
  - Exactly one mapping exists; it lives beside `SubDlSubtitleProvider` (D1).
  - An app language maps to at most one SubDL code.
  - An app language with no SubDL code is **not offered**: zero outbound requests and the `ok` / `language_not_offered` settlement (D3).
  - The contents are evidence-backed and currently **PENDING** (D7). A pending entry is not an unmapped entry.
- **Validation**: every key and every value is an app canonical code / a recorded SubDL code respectively; no value is inferred from documentation or from the current fixtures.

## SubDL result language value (response side)

- **What it is**: the value the recorded response field carries for one SubDL result.
- **Rules**:
  - The field name and value shape are **PENDING** evidence. The adapter currently reads `lang` into `SubtitleEntry.Language` (`SubDlSubtitleProvider.cs:453–461`); whether that remains the field is settled by the evidence, not by this document.
  - The value is mapped to an app canonical code through the same two-way mapping.
  - Blank, unknown and non-searched-language values are dropped; the `en` default is removed (D4).

## Subtitle candidate (existing)

- **Source**: `src/LamuFlix.Core/Ports/SubtitleCandidate.cs`.
- **Relevant fields**: `Language` (the provider-reported language), `ProviderId`, `FileReference`, `ReleaseName`, `DownloadCount`, `MatchesMovieHash`.
- **Rules added by this feature**:
  - `Language` is resolved through `SupportedSubtitleLanguages`; a candidate whose language does not resolve, or resolves to a canonical language other than the searched one, is dropped in ranking (D5).
  - The kept candidate's own resolved canonical language is what the ranked result and the download binding carry.

## Provider outcome (existing, one member added)

- **Source**: `src/LamuFlix.Core/Ports/SubtitleCandidate.cs` — `SubtitleProviderState`, `SubtitleProviderReason`, `SubtitleProviderOutcome`, `SubtitleProviderOutcomeNames`.
- **Change**: one new member of the closed `SubtitleProviderReason` enum, surfaced as the snake-case name `language_not_offered` by the existing naming helper (Q2; the only authorized production edit outside the adapter and the handler).
- **Not-offered settlement**: state `ok`, reason `language_not_offered`, quota `SubtitleQuota.Unknown`, no candidates. It is not a failure and not `off`.
- **Unchanged**: the existing states and reasons, the route, the DTO field set and the HTTP status codes.

## Ranked result and download binding (existing)

- **Ranked result**: `SubtitleSearchCandidate` (`src/LamuFlix.Core/Features/Subtitles/SearchSubtitlesResult.cs`) — its `Language` carries the kept candidate's own canonical language.
- **Binding**: `SubtitleCandidateBinding.Language` (`src/LamuFlix.Core/Features/Subtitles/SubtitleCandidateBinder.cs`) — carries the same language; the download handler uses the binding language for the sidecar name, the track label and the download record.
- **Invariant**: after the guard, every kept candidate's canonical language equals the searched canonical language, so the ranked result, the binding, the sidecar suffix (for example `-pt-BR.srt`), the track label and the download record all agree.

## State transitions (search)

| Situation | Outbound SubDL requests | Outcome | Candidates |
|---|---|---|---|
| Language has a verified SubDL code | unchanged: one subtitle search per language, plus the existing prerequisite lookup where the input kind needs it | as today | only results whose language maps to the searched language |
| Language has no SubDL code (confirmed by evidence) | zero, including any prerequisite lookup | `ok` / `language_not_offered`, quota unknown | none |
| Language code still pending evidence | not decided — pending evidence is never treated as unmapped | not decided | not decided |
| Result language blank, unknown or other | — | as today | dropped |
| SubDL disabled or invalid | zero (existing DEV-554 behaviour) | as today | none |

## Out of scope

- Any schema, table, migration or persistence change.
- Any public route, DTO field set or status code change.
- The OpenSubtitles provider, the sidecar store and the download command handler as edited surfaces; they are regression-only.
