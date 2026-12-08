# Data model: SubDL language filtering (DEV-594)

**Date**: 2026-12-08 | **Branch**: `feature/594-spec`

No database entity, table, migration or persistence change is in scope (FR-020). The entities below are the in-memory and request/response shapes the feature reasons about; every evidence-dependent value is recorded in the Evidence record of `spec.md` and the Q1 closure of `CONCLUSIONS.md`.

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
  - An app language with no verified SubDL mapping is **not offered**: zero outbound requests, including the prerequisite movie lookup, no candidates, quota `Unknown`, and the `ok` / `language_not_offered` settlement (D3).
  - The contents are evidence-backed: exactly the five verified pairs `pt-BR ↔ BR_PT`, `pt ↔ PT`, `en ↔ EN`, `es ↔ ES`, `ko ↔ KO` and no other entry (D7). The other 47 catalog entries carry no code and sit out under the Patron Q2 disposition (2026-12-08); their provider support is undetermined, never provider-unsupported.
  - Exactly one verified code is sent per request, because an unrecognized code (`KR`, `xx`, `ZZ`) returns HTTP 200 with `status: true` and mixed languages; multi-code behaviour is unresolved and no unverified code is ever sent.
  - The mapping is mutation-safe: one table read in both directions rather than a second independent table, constant pairs, and no mutation-sensitive static initialization.
  - A search input with zero preferences, several preferences or an unmapped preference settles as not offered with zero outbound HTTP requests, because it cannot carry the one verified code a request requires.
- **Validation**: every key and every value is an app canonical code / a recorded SubDL code respectively; no value is inferred from documentation or from the current fixtures, and a code is added for a currently unverified language only on live evidence.

## SubDL result language value (response side)

- **What it is**: the value the recorded response field carries for one SubDL result.
- **Rules**:
  - The recorded field is `subtitles[].language`, and its values are uppercase SubDL codes (`EN`, `BR_PT`, `PT`, `ES`, `KO` among others such as `AR`, `FA`, `IT`, `JA`, `ML`, `SQ`, `TA` and `TH`). The separate `subtitles[].lang` field is display text with inconsistent spelling and casing (for example `Brazillian Portuguese` and `brazillian-portuguese`) and is never used for matching. The adapter currently reads `lang` into `SubtitleEntry.Language` (`SubDlSubtitleProvider.cs:453–461`); the recorded evidence settles the field as `subtitles[].language`.
  - The value is mapped to an app canonical code through the same two-way mapping. The five verified tokens are matched case-insensitively as decoder policy over the observed uppercase wire values.
  - The searched canonical language is carried into response conversion, so the comparison is against the language actually searched.
  - Blank, unknown and non-searched-language values are dropped; the `en` default is removed (D4).
  - An empty result list means "no subtitles in that language", never "code unsupported" (About Time returned empty for the working `pt` and `ko` codes).
  - Only the first subtitle page of a response is read; no further page is requested even when the response reports more pages.

## Subtitle candidate (existing)

- **Source**: `src/LamuFlix.Core/Ports/SubtitleCandidate.cs`.
- **Relevant fields**: `Language` (the provider-reported language), `ProviderId`, `FileReference`, `ReleaseName`, `DownloadCount`, `MatchesMovieHash`.
- **Rules added by this feature**:
  - `Language` is resolved through `SupportedSubtitleLanguages`, which supplies trimming, case handling and the catalog's own configured aliases; a candidate whose language does not resolve, or resolves to a canonical language other than the searched one, is dropped in ranking (D5).
  - The kept candidate's own resolved canonical language is what the ranked result and the download binding carry.

## Provider outcome (existing, one member added)

- **Source**: `src/LamuFlix.Core/Ports/SubtitleCandidate.cs` — `SubtitleProviderState`, `SubtitleProviderReason`, `SubtitleProviderOutcome`, `SubtitleProviderOutcomeNames`.
- **Change**: one new member of the closed `SubtitleProviderReason` enum, surfaced as the snake-case name `language_not_offered` by the existing naming helper (Q2; the only authorized production edit outside the adapter and the handler).
- **Carrier**: the terminal settlement is reported on the explicit per-registration outcome entry `SubtitleSearchResult.ProviderOutcomes` that the search result already exposes. The computed `SubtitleSearchResult.Outcome`, derived from candidate count, and the port record shape are unchanged. The handler honours the terminal entry for the current registration and returns before any later reservation or dispatch only when that registration has no candidates; the terminal result reaches the provider line through the existing last-reason observation.
- **Not-offered settlement**: state `ok`, reason `language_not_offered`, quota `SubtitleQuota.Unknown`, no candidates. It is not a failure and not `off`.
- **Mapped-empty settlement**: a dispatched SubDL search that filters to zero candidates is a terminal `ok` for that registration — state `ok`, the existing reason `ok`, quota `SubtitleQuota.Unknown`, no candidates — which ends further SubDL inputs for that movie and language. An ordinary empty result from a provider reporting no terminal outcome keeps that provider's existing fallback.
- **Mapped nonempty (preserved)**: the existing successful adapter path also returns an explicit `ok` outcome entry; the early settlement therefore applies only where the current registration has no candidates, and a mapped nonempty result keeps its explicit `ok` entry, its candidate list and its quota. An explicit `ok` entry alone never ends the registration and never discards normal successful mapped rows.
- **Unchanged**: the existing states and reasons, the existing unavailable, invalid and no-search-input outcomes and their precedence, the route, the DTO field set and the HTTP status codes.

## Ranked result and download binding (existing)

- **Ranked result**: `SubtitleSearchCandidate` (`src/LamuFlix.Core/Features/Subtitles/SearchSubtitlesResult.cs`) — its `Language` carries the kept candidate's own canonical language.
- **Binding**: `SubtitleCandidateBinding.Language` (`src/LamuFlix.Core/Features/Subtitles/SubtitleCandidateBinder.cs`) — carries the same language; the download handler uses the binding language for the sidecar name, the track label and the download record. The binder is not edited.
- **Invariant**: after the guard, every kept candidate's canonical language equals the searched canonical language, so the ranked result, the binding, the sidecar suffix (for example `-pt-BR.srt`), the track label and the download record all agree. The invariant is verified in the ranked result, the resolved binding and the actual download and sidecar flow rather than re-implemented.

## State transitions (search)

| Situation | Outbound SubDL requests | Outcome | Candidates |
|---|---|---|---|
| Language has a verified SubDL code (one of the five recorded pairs) | unchanged: one subtitle search per language carrying that one mapped code, reading only the first subtitle page, plus the existing prerequisite lookup where the input kind needs it | as today | only results whose `subtitles[].language` maps to the searched language |
| Verified code dispatched, response filtered to zero candidates in the searched language | the one dispatched search only; terminal for that SubDL registration, so no later SubDL input is attempted | terminal `ok` on the explicit per-registration entry, with the existing reason `ok` and quota `Unknown`; computed outcome unchanged | none |
| Verified code dispatched, response holds candidates in the searched language | unchanged: the one dispatched search | the existing explicit `ok` entry is preserved; early settlement does not apply | the candidate list and the quota, unchanged |
| Language has no verified SubDL mapping (a confirmed no-code language, or one of the 47 unverified catalog entries sitting out under the Patron Q2 disposition) | zero, including any prerequisite movie lookup | `ok` / `language_not_offered`, quota `Unknown` | none |
| Search input with zero, several or unmapped preferences | zero | `ok` / `language_not_offered`, quota `Unknown` | none |
| Ordinary empty result from a provider reporting no terminal outcome | as today | as today, with the existing fallback to later inputs preserved | none |
| Result language blank, unknown or other | — | as today | dropped |
| SubDL disabled or invalid | zero (existing DEV-554 behaviour) | as today, with existing precedence preserved | none |
| No usable search input | zero | as today (no-search-input), with existing precedence preserved | none |

An unverified entry's provider support is undetermined, never provider-unsupported; a code is added for it only on live evidence, never by inference.

## Out of scope

- Any schema, table, migration or persistence change.
- Any public route, DTO field set or status code change.
- The OpenSubtitles provider, the sidecar store, the download command handler and the candidate binder as edited surfaces; they are regression-only or untouched.
