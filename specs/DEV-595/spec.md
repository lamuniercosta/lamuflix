# Feature Specification: Subtitle search: hash-exact stage first, then the existing broad fallback, exact hits listed first

**Feature Branch**: `feature/595-spec`

**Created**: 2026-12-08

**Status**: gate1: provisional

**Input**: Ticket DEV-595 (size M, `ui: none`); grill-closed `brief.md` (Q1–Q7); `CONCLUSIONS.md`; Maestri notes `DEV-595` and `recon-DEV-595`; `specs/PRODUCT.md`; owner evidence `F:/Dev/lamuflix-player-rework/evidence-2026-12-08/EVIDENCE.md`. Quill invents no decision beyond the brief.

**Citation convention**: `recon-DEV-595` citations use current note line anchors — implementation seams `:14–35`, existing test surfaces `:22–28`, the **original ticket copy** Scope `:149–203` (search order `:151–160`, ordering `:162–166`, SubDL adapter `:168–170`, OpenSubtitles adapter `:172–174`, request budget `:176–182`, fakes `:193–195`, must keep working `:197–203`) and the **original ticket copy** Acceptance `:205–225`. That copy still carries the file-stem step and the extra SubDL request; the correction authority is the owner ruling at `DEV-595` note lines 12–13 plus `CONCLUSIONS.md` Q2, which drop the stem step, restrict the exact stage to OpenSubtitles `moviehash`, and keep SubDL broad only. Where the original copy and the correction differ, the correction governs. The ticket-internal line numbers quoted inside Patron rulings (`ticket lines 157–159`, `158–160`, `131–134`) are historical and are not used as anchors. Owner rulings are cited as `brief.md` Q*n* and `CONCLUSIONS.md` Q*n*.

## Owner question — Gate 1

None. The owner has already changed the ticket text (the file-stem step is dropped; `DEV-595` note line 12; `CONCLUSIONS.md` Q2), so no further ticket contradiction exists, and Q5 records no constitution departure and no mandatory production file beyond the named seams (`specs/PRODUCT.md` §5; `brief.md` Frozen scope). Ordinary owner Gate 1 remains **pending** until the user merges the Spec Kit PR.

## Clarifications

### Session 2026-12-08

- Q: Any remaining critical ambiguity for drafting? → A: None. Evidence dependency (Q1), provider sequence and budget (Q2), exact-hit field and ordering (Q3), partial results and provider outcome (Q4), file and structural scope (Q5), test strategy and order (Q6) and the closing bar and round cap (Q7) are settled in `brief.md` and `CONCLUSIONS.md`. No `[NEEDS CLARIFICATION]` marker appears in this spec. Any gap Quill cannot close from `brief.md` / `CONCLUSIONS.md` goes to `DRAFTING_RECEIPT.md` as `needs decision:`.

## What the User Will See *(mandatory)*

- **Where**: the subtitle search results the player shows for a movie — the Find subtitles results surface once DEV-593 has landed, or its DEV-593 successor after the Q6 pickup verification; before that, the existing playback acquisition results.
- **What the user sees or does**: inside each language group, subtitles that the provider matched against the exact video file are listed first, above the broader results for the same movie. Everything else about a row is unchanged: same columns, same labels, same match percent and download count, same provider names. There is no new badge, mark, label or column, and no new control.
- **What it needs to show up**: default Compose stack with at least one enabled subtitle provider, a library movie whose file has a usable video hash, and an OpenSubtitles configuration for the exact stage. Without a hash or without a provider that offers hash search, no hash request is issued, but skipping that request does not drop explicit markers: a row carrying an explicit true hash-match flag from the broad stage still ranks first in its language group, and the current tie-breaks apply within each partition.

### Smoke Test *(mandatory when something is visible)*

- **SMOKE-001**: **Given** a library movie whose file carries a release name and at least one enabled subtitle provider that supports hash search, **When** the viewer runs a subtitle search for one language, **Then** the results for that language show the subtitles matched to that exact file above the broader results for the movie, with no duplicate rows and no new badge or label.
- **SMOKE-001 execution**: one focused case in the existing `web/e2e` suite, run against the assembled app with controlled data — a usable video hash, marked and broad subtitle rows, and one overlapping result — and mapped to its own web/e2e task (`CONCLUSIONS.md` "Phase 2 analyze — SMOKE-001 mapping"; `brief.md` Q5). The separate scrubbed before/after live receipt on the home cluster is not this smoke case and is not a substitute for it.

## Scope

**In scope** (`brief.md` Frozen scope; Q1–Q7; original ticket copy Scope `recon-DEV-595:149–203` and Acceptance `recon-DEV-595:205–225`, as corrected by `DEV-595` note lines 12–13 and `CONCLUSIONS.md` Q2):

1. **Exact stage**: for each requested language, one dedicated OpenSubtitles `moviehash` request when the provider declares the movie-hash capability and a video hash is available. This is the whole exact stage; the file-stem/file-name step is dropped by owner ruling.
2. **Broad stage**: runs after the exact stage whenever further calls remain permitted — including after an exact hit, after the exact stage was skipped (no capability or no usable hash), and after a non-blocking failure on an earlier step — using the existing supported IMDb id, then TMDb id, then title and year inputs, and stopping at the first of its first language-valid result, input exhaustion, a quota or rate-limit failure, or an expired shared deadline. It is not unconditional: when a stop condition is already reached, no further call is issued for that provider. SubDL runs the broad stage only, inside its existing request budget.
3. **Merge**: results of both stages are merged per provider and de-duplicated by provider and file id, with an explicit true hash-match flag retained from either stage. When the two stages return the same provider and file id with conflicting release metadata, the first language-valid row in stage order (exact before broad) is the row that survives, its release name and its score inputs stay together, and an explicit true hash-match flag from either row is retained (`CONCLUSIONS.md` "Patron ruling F7"; `ASSUMPTIONS.md` `[assumed]`).
4. **Ordering**: within each language group, rows with `hashMatch: true` come first; each partition keeps the server's existing match score, downloads, provider order and release name order; the web ranking adds `hashMatch` as the leading key on both ranking paths and preserves server order on ties.
5. **Partial outcomes**: accumulated language-valid rows survive a failure, the next permitted step is attempted after a non-blocking failure, quota/rate limit or an expired shared deadline stops further calls, caller cancellation propagates, a wrong-language-only response counts as empty for that step, and one classified provider outcome is reported by precedence even when rows survive. The same rule holds on both caller paths, including the non-streaming request that resolves to a single usable registration (`CONCLUSIONS.md` "Patron ruling F2"); with zero retained rows the existing legacy exception and its attached outcome are preserved for the failure selected by Q4 precedence, while an ordinary zero-result search with no classified failure still settles Empty, inside the existing route, DTO and status contract.
6. **Regressions and evidence**: evidence-derived provider fakes, handler and aggregation regressions, the fake-backed route contract assertions, the web ranking regression on both paths, the Size M .NET and web gates, and the scrubbed before/after live receipt.

**Out of scope**:

- The file-stem / file-name search step in any form, for any provider, including providers added later. The owner dropped it (`DEV-595` note line 12; `CONCLUSIONS.md` Q2). A stem step for a future provider is a separate ticket.
- Any new search input kind, port change, capability change or `ISubtitleProvider.DeclaredCapabilities` change (`brief.md` Q2, Q5).
- Any new route, DTO field, status code, generated OpenAPI or generated TypeScript artifact. `hashMatch` already exists end to end (`brief.md` Q3).
- Any new badge, label, column or control in the UI (`recon-DEV-595:166`).
- Any new NuGet or npm dependency, project, folder, layer, database schema, `Features:LocalPlay`, secret or `Process.Start` change, and any deletion or rewrite of a file the ticket does not name (`brief.md` Q5; `specs/PRODUCT.md` §5).
- Rebuilding DEV-594 language behaviour or DEV-593 ranking integration inside this ticket: both are pickup prerequisites, and their absence is a `needs recon` stop, not work for this round (`brief.md` Q6).
- Anything else is a follow-up issue, not a finding in this round (`brief.md` Frozen scope).

**Precedence**: the original ticket copy at `recon-DEV-595:149–225` is approved authority (`specs/PRODUCT.md` §3) only as amended by the correction authority — the owner ruling recorded in `DEV-595` note lines 12–13 and `CONCLUSIONS.md` Q2. `brief.md` Q1–Q7 and `CONCLUSIONS.md` govern plan boundaries. Quill invents no decisions. The Spec Kit PR remains `specs/**` only.

**Dependencies**: DEV-594 language behaviour and DEV-593 ranking integration are pickup prerequisites to re-verify against main at implementation start (`brief.md` Q6). DEV-552 grouping, provider line and quota line, DEV-553 track labels and download provenance, DEV-501 write guard and uninterrupted video, and DEV-593 side panel and Find popup must keep working (`recon-DEV-595:197–203`). Downloads stay viewer-selected.

## Domain vocabulary *(spec-local restatement of ticket and brief meanings only)*

**Exact stage**
The hash-only first stage of a subtitle search for one language and one provider: one dedicated `moviehash` request, issued only when the provider declares the movie-hash capability and a video hash is available.
_Avoid_: a file-stem or file-name request; more than one exact request per language and provider; an exact stage that suppresses the broad stage

**Broad stage**
The existing fallback sequence — supported IMDb id, then TMDb id, then title and year — run after the exact stage for the same language and provider, stopping at its first language-valid result.
_Avoid_: skipping it because the exact stage found something; running a step the provider does not declare; continuing past its first language-valid result

**Explicit hash-match flag**
The provider's own `moviehash_match` value on a candidate, carried as the existing `hashMatch` field. It is never inferred from a release name, a file name, or the mere fact that a row came back in a hash response.
_Avoid_: `exactMatch`; a second marker field; inferring the flag from presence in the hash response

**Language-valid row**
A candidate whose language satisfies the requested language under the DEV-594 rules. A response whose rows are all invalid for the requested language counts as empty for that step.
_Avoid_: treating a wrong-language-only response as a failure; counting a dropped row as a result

**Provider outcome**
The single classified result reported on the provider line for one provider: its state and reason, chosen by precedence quota/rate limit, then timeout, then generic failure, with the latest outcome winning inside a class.
_Avoid_: suppressing the outcome because rows survived; reporting more than one outcome per provider; reporting caller cancellation as a timeout

**Legacy single-registration path**
The existing non-streaming caller path that selects one usable registration (`SingleLegacyRegistration`) and settles with `settleErrors: false`. It returns retained language-valid rows with the classified provider outcome exactly as the streamed path does; with zero retained rows it keeps its existing exception and attached outcome for the failure selected by Q4 precedence, and settles Empty when no classified failure occurred.
_Avoid_: losing collected rows when a later stage fails; changing the route, DTO or status contract; reporting caller cancellation as a timeout

**Score input versus explicit marker**
The existing `MatchesMovieHash` score input, which falls back to the hash-response flag when the provider attribute is absent, and which is passed to the scorer. It affects the match score only; the exact-first partition is governed solely by the explicit marker.
_Avoid_: removing the existing score fallback; letting an existing score promote an unmarked row into the explicit-first partition; inferring the marker from a score input

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Exact-file subtitles are found and listed first (Priority: P1) 🎯 MVP

The viewer searches subtitles for a movie and the subtitles uploaded against that exact video file appear at the top of their language group, above the broader results for the same movie.

**Why this priority**: It is the ticket's headline outcome — file matches listed first (`recon-DEV-595:151–166`, Acceptance `:207–220`).

**Independent Test**: Handler and aggregation tests in `SearchSubtitlesQueryHandlerTests.cs` and `SearchSubtitlesAggregationTests.cs` drive a stub provider that answers a hash request and a broad request, and assert the dedicated hash request, the broad stage after it, dedupe by provider and file id, the retained explicit flag, and exact-first ordering within the language group.

**Acceptance Scenarios**:

1. **Given** a provider that declares movie-hash search and a usable video hash, **When** a search runs for one language, **Then** exactly one dedicated hash request is issued before any broad request.
2. **Given** the exact stage returned results, **When** the search continues, **Then** the broad stage still runs.
3. **Given** a candidate returned by both stages with the same provider and file id, **When** the results are merged, **Then** it appears once and keeps its explicit true hash-match flag.
4. **Given** merged results in one language group, **When** they are ranked, **Then** rows with the explicit true flag come first, and each partition keeps match score, then downloads, then provider order, then release name.
5. **Given** a provider that does not declare movie-hash search, or no usable video hash, **When** a search runs, **Then** no hash request is issued and the broad stage runs as today.
6. **Given** a step returns a mix of rows valid and invalid for the requested language, **When** the step is processed, **Then** only the language-valid rows are accumulated, and a step whose rows are all invalid cannot stop the broad stage.

---

### User Story 2 - Partial results and the provider line stay honest (Priority: P1)

A step that fails, times out or is rate-limited does not discard what earlier steps found, the search moves on where it is permitted to, and the provider line still reports one classified problem.

**Why this priority**: Ticket Scope requires earlier results to be kept and the problem to be reported, and Q4 fixes the precedence and the stop conditions (`recon-DEV-595:158–160`; `brief.md` Q4).

**Independent Test**: Handler and aggregation tests assert retained rows after a failure, continuation after a non-blocking failure, the stop conditions, the single classified outcome with its precedence, caller cancellation propagation, wrong-language-only fall-through, the Empty broad outcome with surviving exact rows, and independent provider settlement.

**Acceptance Scenarios**:

1. **Given** the exact stage collected language-valid rows and a later step fails, **When** the provider settles, **Then** those rows are still returned and the provider line reports one classified outcome.
2. **Given** a non-blocking failure on one step, **When** the search continues, **Then** the next permitted step is attempted.
3. **Given** a quota or rate-limit failure, or an expired shared deadline, **When** the search continues, **Then** no further call is made for that provider and the accumulated rows are returned.
4. **Given** more than one failure occurred for one provider, **When** the provider settles, **Then** one outcome is reported, chosen by precedence quota or rate limit, then timeout, then generic failure, with the latest outcome winning inside a class.
5. **Given** the caller cancels, **When** the search is in flight, **Then** cancellation propagates and is never reported as a provider timeout.
6. **Given** a broad step returns only rows that are invalid for the requested language, **When** the broad stage continues, **Then** that step counts as empty and the next broad input is tried.
7. **Given** no broad step yields a language-valid row and no classified failure occurred, **When** the provider settles, **Then** the broad outcome is Empty and any exact rows survive.
8. **Given** two providers answering at different speeds, **When** each settles, **Then** each provider's results are published when that provider settles.
9. **Given** a non-streaming request that resolves to one usable registration and a later stage fails after rows were collected, **When** the provider settles, **Then** those rows are returned with the classified provider outcome, exactly as on the streamed path.
10. **Given** a non-streaming request with zero retained rows, **When** the provider settles, **Then** the existing legacy exception and its attached outcome are preserved for the classified failure selected under Q4 precedence, caller cancellation still propagates, and pre-settled providers behave as they do today.
11. **Given** a non-streaming request with zero retained rows and no classified failure occurred, **When** the provider settles, **Then** the outcome is Empty and the existing legacy exception is not raised.

---

### User Story 3 - The route and the web keep the exact-first order (Priority: P1)

The search route serializes the existing `hashMatch` field, orders each language group exact-first with the server's tie-breaks, removes duplicates, and reports partial provider diagnostics; the web ranking keeps that order on both of its ranking paths.

**Why this priority**: The ticket requires the API to mark exact-stage results so the web can keep the order, and Q3 fixes the field and both sides' tie-breaks (`recon-DEV-595:162–166`, `:164–165`; `brief.md` Q3).

**Independent Test**: The existing fake-backed subtitle route integration suite asserts serialized `hashMatch`, exact-first order within each language group, stable server tie-breaks, duplicate removal and partial provider diagnostics; the existing web playback test suite asserts exact-first ordering with the current tie-breaks on both ranking paths using generated types.

**Acceptance Scenarios**:

1. **Given** a fake-backed search response, **When** the route serializes it, **Then** each candidate carries `hashMatch`, each language group lists `hashMatch: true` rows first, duplicates are removed, server tie-breaks are stable, and partial provider diagnostics are present.
2. **Given** candidates delivered by the route, **When** the web ranks them on either ranking path, **Then** `hashMatch` is the leading key, followed by the existing match score, downloads and release name keys, and ties on those web keys preserve the server order.
3. **Given** the ranked results, **When** the viewer looks at them, **Then** no new badge, label or column appears.
4. **Given** a candidate offered while the merged search is still streaming, **When** the final response has been published, **Then** that candidate is still selectable by its displayed id through the existing viewer-selected download path.

---

### User Story 4 - Nothing that already works regresses (Priority: P2)

Language grouping and filtering, the provider and quota lines, track labels and download provenance, the write guard, uninterrupted video, the side panel and the Find popup, and viewer-selected downloads all keep working.

**Why this priority**: The ticket's "Must keep working" list and Acceptance require it (`recon-DEV-595:197–203`, `:219–220`), and Q6 makes DEV-594 and DEV-593 pickup prerequisites.

**Independent Test**: The existing subtitle suites run as regressions on the delivery head: the handler, aggregation, provider and route suites, plus the web playback suites.

**Acceptance Scenarios**:

1. **Given** a search for one language, **When** every step runs, **Then** the language filter is sent on each request and rows invalid for that language are dropped, as DEV-594 requires.
2. **Given** results from several providers, **When** they render, **Then** grouping by language, the provider line and the quota line behave as DEV-552 built them.
3. **Given** a downloaded subtitle, **When** the track list reloads, **Then** DEV-553 labels and download provenance are unchanged.
4. **Given** a quota or timeout message, **When** the viewer watches, **Then** the video keeps playing and the DEV-501 write guard still refuses overwrite and delete.
5. **Given** the side panel and the Find popup, **When** the viewer uses them, **Then** DEV-593 behaviour is unchanged and downloads stay viewer-selected.

### Edge Cases

- **No usable video hash**: no hash request is issued; the broad stage runs as today.
- **Provider without movie-hash capability**: no hash request is issued; SubDL runs the broad stage only.
- **Exact hit with an empty broad stage**: the exact rows survive and the broad outcome is Empty.
- **Broad stage fails after an exact hit**: exact rows survive and one classified outcome is reported.
- **Quota or rate limit mid-sequence**: no further call for that provider; accumulated rows are returned.
- **Shared deadline expires mid-sequence**: no further call; the provider settles as timeout and the accumulated rows are returned.
- **Caller cancellation**: propagates; never reported as a provider timeout.
- **Wrong-language-only response**: counts as empty for that step, so the broad stage falls through to its next input.
- **Duplicate across stages with conflicting flags**: one row survives, keeping the explicit true flag.
- **Broad row carrying an explicit provider hash-match flag**: the flag is retained; a row without an explicit flag never gains one from its release name or from appearing in a hash response.
- **Provider that settles late**: its results arrive when it settles; other providers are unaffected.
- **Ties on every web key**: the server order is preserved.
- **Duplicate across stages with conflicting release metadata**: the first language-valid row in stage order (exact before broad) survives with its release name and score inputs; an explicit true flag from either row is retained.
- **Hash response row with no `moviehash_match` attribute**: its existing score input still applies, but it carries no explicit marker and is never promoted into the exact-first partition.
- **Two language searches sharing one registration**: each queued `MinimumRequestGap` wait consumes the existing whole-provider deadline; no new numeric concurrency bound is introduced.
- **Non-streaming request with one usable registration and a later stage failure**: retained rows and the classified outcome are returned; with zero rows the existing legacy exception and attached outcome stand for the classified failure selected under Q4 precedence, while an ordinary zero-result search with no classified failure settles Empty.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: For each requested language and each usable provider, the search MUST run an exact stage consisting of exactly one dedicated movie-hash request, and MUST issue it only when the provider declares the movie-hash capability and a usable video hash is available.
- **FR-002**: The search MUST NOT issue any file-stem or file-name request to any provider. The exact stage is the hash step only.
- **FR-003**: No new search input kind, port member, capability entry or `DeclaredCapabilities` change MAY be introduced. The existing port, capability and provider declarations are used as they are.
- **FR-004**: The broad stage MUST run after the exact stage for the same language and provider whenever further calls remain permitted — after an exact hit, after the exact stage was skipped (no capability or no usable hash), and after a non-blocking failure on an earlier step. The broad stage MUST stop at the first of: its first language-valid result, exhaustion of the provider's supported inputs, a quota or rate-limit failure, or an expired shared deadline. When a stop condition is reached, NO further call may be issued for that provider.
- **FR-005**: The broad stage MUST try the provider's existing supported inputs in the order IMDb id, then TMDb id, then title and year, MUST skip an input the provider does not declare or cannot form, and MUST stop at its first language-valid result.
- **FR-006**: SubDL MUST run the broad stage only, within its existing request budget; no additional SubDL request is introduced.
- **FR-007**: The whole-provider `RequestTimeout` and the provider's `MinimumRequestGap` MUST keep applying as they do today. No timeout, gap or budget setting is added or changed. A queued gap wait for one registration consumes the existing whole-provider deadline; no new numeric concurrency bound is introduced (`CONCLUSIONS.md` Sentry F5).
- **FR-008**: Results of the exact and broad stages MUST be merged per provider and de-duplicated by provider and file id, so a candidate returned by both stages appears once. For a shared provider and file id, the surviving row MUST be the first language-valid row in stage order (exact before broad), and its release name and score inputs MUST stay together so a conflicting duplicate cannot rewrite its display or its score (`CONCLUSIONS.md` "Patron ruling F7"; `ASSUMPTIONS.md` `[assumed]`).
- **FR-009**: The merged row MUST keep an explicit true hash-match flag from either stage. The flag MUST come only from the provider's explicit `moviehash_match` value; it MUST NOT be inferred from a release name, a file name, or the mere presence of a row in a hash response. The existing `MatchesMovieHash` score input, including its fallback to the hash-response flag when the attribute is absent, MUST be preserved for scoring; it MUST NOT promote an unmarked row into the explicit-first partition (`CONCLUSIONS.md` Sentry F3).
- **FR-010**: The response MUST carry the existing `hashMatch` field, populated from that explicit provider flag. No new field, alias, route or status code is introduced, and the generated OpenAPI and TypeScript artifacts are unchanged.
- **FR-011**: Within each language group, rows with `hashMatch: true` MUST come first. Within each partition the server MUST keep its existing order: match score, then download count, then provider order, then release name.
- **FR-012**: The web ranking MUST use `hashMatch` as the leading key on both of its ranking paths, followed by its existing match score, download count and release name keys, and MUST preserve the server order where those web keys tie.
- **FR-013**: The web MUST consume the existing generated TypeScript candidate type. No hand-rolled duplicate of the candidate shape may be introduced.
- **FR-014**: There MUST NOT be any new badge, mark, label, column or control in the UI.
- **FR-015**: When a step fails, times out or is rate-limited, the language-valid rows already collected for that provider MUST be kept.
- **FR-016**: After a non-blocking failure the search MUST continue to the next permitted step. The blocking conditions are a quota or rate-limit failure and an expired shared deadline; those MUST stop further calls for that provider.
- **FR-017**: When more than one failure occurred for one provider, exactly one classified provider outcome MUST be reported even when rows survive, chosen by precedence quota or rate limit, then timeout, then generic failure, with the latest outcome winning inside a class.
- **FR-018**: Caller cancellation MUST propagate and MUST NEVER be reported as a provider timeout.
- **FR-019**: A response whose rows are all invalid for the requested language MUST count as empty for that step, so the broad stage falls through to its next input.
- **FR-020**: When no broad step yields a language-valid row and no classified failure occurred, the broad outcome MUST be Empty and any exact rows MUST survive.
- **FR-021**: Each provider's results MUST be published when that provider settles; providers settle independently.
- **FR-022**: The DEV-594 language rules MUST apply to every step: the language filter is sent and rows invalid for the requested language are dropped. The rule MUST be enforced before accumulation and before any step is allowed to stop the broad stage (`CONCLUSIONS.md` Sentry F1).
- **FR-023**: DEV-552 grouping, provider line and quota line, DEV-553 track labels and download provenance, DEV-501 write guard and uninterrupted video, and DEV-593 side panel and Find popup MUST keep working. Downloads MUST stay viewer-selected and MUST NEVER be automatic.
- **FR-024**: Production edits MUST stay inside the approved slice: `src/LamuFlix.Core/Features/Subtitles/SearchSubtitlesQueryHandler.cs` and the web ranking in `web/src/features/playback/useSubtitleAcquisition.ts` (or its DEV-593 successor after pickup verification). An edit to `src/LamuFlix.Infrastructure/Adapters/OpenSubtitlesSubtitleProvider.cs` is permitted only where required for the dedicated movie-hash request, the language filter or the explicit marker. The SubDL adapter, the capability port, the DTO, `web/src/api/openapi.json` and `web/src/api/types.ts` are test or contract surfaces and MUST NOT be edited. Any other tracked edit, deletion or rewrite MUST return to Patron for a fresh ruling.
- **FR-025**: At implementation start, DEV-594 language behaviour and DEV-593 ranking integration MUST be re-verified against main. If either is absent, work MUST stop as `needs recon` and MUST NOT be rebuilt inside this ticket.
- **FR-026**: No new NuGet or npm dependency, project, top-level folder, architectural layer, database schema change, `Features:LocalPlay` change, secret handling or `Process.Start` use MAY be introduced.
- **FR-027**: Production work MUST NOT begin before Gate 1.
- **FR-028**: The Q4 partial-outcome rule MUST hold on both caller paths, including the non-streaming path that resolves to a single usable registration: retained language-valid rows are returned with the classified provider outcome when a later step fails. With zero retained rows the existing legacy exception and its attached outcome MUST be preserved for the classified failure selected under Q4 precedence (quota or rate limit, then timeout, then generic failure, latest winning inside a class); an ordinary zero-result search with no classified failure MUST settle Empty and MUST NOT raise that exception. Caller cancellation MUST still propagate and pre-settled providers MUST behave as they do today. No route, DTO field or status code changes (`CONCLUSIONS.md` "Patron ruling F2").
- **FR-029**: A candidate offered during the controlled merged search MUST remain selectable after the final response is published, using its displayed id through the existing viewer-selected download path. Identical stream and final ids and broader capacity benchmarks are out of scope (`CONCLUSIONS.md` Sentry F4).
- **FR-030**: Tracked fixtures MUST use sanitized, representative release labels that preserve the ordering comparison and the overlap, and the linked receipt MUST retain only the scrubbed release identifiers needed to verify ordering and match. Credentials, host secrets, raw paths and unrelated identifying data MUST NOT appear in tracked source; raw receipts stay outside tracked source (`CONCLUSIONS.md` Sentry F8).

### Key Entities *(include if feature involves data)*

- **Search stage**: one of exact or broad, scoped to one language and one provider; the exact stage is a single hash request, the broad stage is the existing ordered input sequence.
- **Candidate row**: one subtitle candidate with provider id, file id, language, release name, download count, match score and the explicit hash-match flag.
- **Language group**: the requested language's rows after merge and de-duplication, ordered exact-first.
- **Provider settlement**: one provider's outcome plus its accumulated rows, published when that provider settles.
- **Provider outcome**: the single classified state and reason for one provider, chosen by the stated precedence.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: For a library movie with a usable video hash and one requested language, the hash-capable provider issues exactly one hash request and the other provider issues none.
- **SC-002**: Per provider and per language, the count of requests actually issued equals the bounded set: the one hash request where supported, plus only those broad steps actually issued up to and including the first language-valid broad step. The sequence ends at the first of that hit, input exhaustion, a quota or rate-limit failure, or an expired shared deadline, and no call is issued after such a stop condition. The count is of issued requests, not of permitted steps: when the exact stage itself ends on a quota or rate-limit failure or on an expired shared deadline, the issued broad count is zero and that zero is the expected result.
- **SC-003**: No file-stem or file-name request is issued in any test or live run.
- **SC-004**: No API key appears in any request URI in any test or live run.
- **SC-005**: In the fake-backed route response, every candidate carries `hashMatch`, every language group lists `hashMatch: true` rows first, no duplicate provider-and-file-id row appears, and server tie-breaks are stable.
- **SC-006**: On both web ranking paths, every `hashMatch: true` row precedes every `hashMatch: false` row in its language group, and rows that tie on all web keys keep the server order.
- **SC-007**: After a step failure the accumulated language-valid rows are still returned and exactly one classified provider outcome is reported, matching the stated precedence.
- **SC-008**: Each provider's rows appear when that provider settles, with no provider's settlement delaying another's.
- **SC-009**: A scrubbed before/after live receipt exists on the home cluster for one release-named library movie with the same movie and language inputs in both runs, recording per-provider request counts, the first three results in each relevant language group, and whether the top release matches the video file's release.
- **SC-010**: The applicable Size M .NET and web gates pass on the delivery head, and every DEV-552, DEV-553, DEV-501 and DEV-593 behaviour named in "Must keep working" still passes.
- **SC-011**: At the closing bar there are zero open in-scope Critical, High, Medium or Low findings, each closed with evidence or an explicit allowed disposition with rationale, with Sentry, Ledger and Compass evidence and Keel adjudication.
- **SC-012**: On the non-streaming single-registration path, retained language-valid rows and the classified provider outcome are returned after a later stage failure, and with zero rows the existing legacy exception and its attached outcome are preserved for the classified failure selected under Q4 precedence while an ordinary zero-result search with no classified failure settles Empty, with caller cancellation and pre-settled behaviour unchanged and no route, DTO or status change in the diff.
- **SC-013**: A candidate offered during the controlled merged search is still downloadable by its displayed id after the final response, through the existing viewer-selected download path.
- **SC-014**: Two language searches sharing one registration show the `MinimumRequestGap` spacing, classify the timeout correctly, and issue zero calls after the whole-provider deadline expires, all asserted with the injected fake clock and no wall-clock sleep.
- **SC-015**: Tracked fixtures and the linked receipt contain no credential, host secret, raw path or unrelated identifying data, while the release labels still support the ordering and overlap comparison.

## Assumptions

- One Patron taste ruling is recorded as `[assumed]` in `specs/DEV-595/ASSUMPTIONS.md`: for a shared provider and file id, the first language-valid row in stage order (exact before broad) supplies display and score inputs while an explicit true `hashMatch` from either row is retained (`CONCLUSIONS.md` "Patron ruling F7"). `brief.md` records no other assumption and no open decision.
- Baseline facts observed at the drafting base `970cc63d` and carried as given, not assumed: DEV-594 is not on main (its commits are reachable only from `feature/594-spec`), and DEV-593's implementation is not on main (no `FindSubtitlesDialog` exists under `web/src/features/playback/`, and main's head is `d3360cf4`). Both are pickup prerequisites under Q6 and FR-025.
- Standing gate semantics are preserved: a scope-empty exit is reported with the pipeline's skip vocabulary and never as a pass, and a gate that could not run has not passed.
