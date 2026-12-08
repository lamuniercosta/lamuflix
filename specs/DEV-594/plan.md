# Implementation Plan: SubDL language filtering (DEV-594)

**Branch**: `feature/594-spec` | **Date**: 2026-12-08 | **Spec**: `specs/DEV-594/spec.md` in the `feature/594-spec` worktree

**Input**: Feature specification from `specs/DEV-594/spec.md`, the frozen scope and rulings in `specs/DEV-594/brief.md` and `specs/DEV-594/CONCLUSIONS.md` (Q1–Q4), and the facts in `recon-DEV-594`.

**Status**: Draft with the live SubDL v2 evidence recorded and the size-M plan challenge repairs applied. Gate 1 stays pending: Keel's independent reread of the repaired head, and the owner merge of the specs-only PR.

## Summary

Add one evidence-backed, two-way SubDL language mapping beside the SubDL adapter, send the mapped `languages` value on every outbound SubDL subtitle search, settle a language with no verified SubDL mapping as `ok` / `language_not_offered` with zero outbound requests before any outbound work, map each result's language from the recorded response field with no `en` fallback, and make ranking provider-neutral and exact: a candidate is kept only when its own language resolves through `SupportedSubtitleLanguages` to the searched canonical language, and the kept candidate's own canonical language is carried in the ranked result and the download binding. Replace the SubDL fake bodies from sanitized recorded inputs, prove the route-to-sidecar path against the mixed-language fake, and deliver a scrubbed live before/after receipt.

The live SubDL v2 probe is complete and recorded in `spec.md`: five verified mappings (`pt-BR → BR_PT`, `pt → PT`, `en → EN`, `es → ES`, `ko → KO`), case-insensitive request codes, the uppercase `subtitles[].language` response code with display-only `lang`, and confirmed `BR_PT` availability. The other 47 `SupportedSubtitleLanguages` entries have no verified mapping and sit out with zero outbound requests (Patron Q2 disposition, 2026-12-08); their provider support is undetermined, never unsupported.

The terminal settlement travels on the carrier that already exists: the adapter reports its explicit per-registration outcome entry on the search result, the handler honours that terminal outcome for the current registration and stops before any later reservation or dispatch, and the existing last-reason observation carries the terminal result to the provider line. The early settlement applies only where the current SubDL registration has no candidates and carries the matching explicit outcome entry: mapped-empty settles state `ok`, the existing reason `ok` and quota `Unknown`; unmapped settles state `ok`, reason `language_not_offered` and quota `Unknown`. The existing nonempty success path keeps its explicit `ok` entry, its candidate list and its quota, because the adapter's successful path also returns an explicit `ok` entry and an explicit `ok` alone must never discard normal successful mapped rows. The computed whole-result outcome and the port record shape are unchanged, and the first internal reservation and timeout before the first dispatch are retained. A dispatched SubDL search that filters to zero candidates is terminal for that SubDL registration, which is what keeps the ticket's one-subtitle-search-per-language budget on a route request carrying several identifiers; an ordinary empty result from another provider keeps that provider's existing fallback, and the title-and-year prerequisite lookup is unchanged. The binder is untouched: after the guard, the ranked and bound language already equal the search's canonical language, and that invariant is verified rather than re-implemented.

## Technical Context

**Language/Version**: C# / .NET 10 (existing solution; no language or TFM change).

**Primary Dependencies**: existing only — `LamuFlix.Core`, `LamuFlix.Infrastructure`, `LamuFlix.Api`; tests use xUnit v3, Shouldly, NSubstitute, AutoFixture, Faker.Net, FsCheck.Xunit, WireMock.Net, Testcontainers and `WebApplicationFactory` (Constitution IX). No new NuGet or npm dependency (FR-020).

**Storage**: N/A — no schema or migration. Subtitle sidecars continue to be written by the existing sidecar store; this feature changes which language a download is filed under, not where files live.

**Testing**: unit tests in `tests/LamuFlix.UnitTests/Features/Subtitles/` for the handler guard and binding; WireMock-backed integration tests in `tests/LamuFlix.IntegrationTests/SubDlSubtitleProviderTests.cs` for request mapping, the no-request early exit and result conversion; existing integration infrastructure for the public search route and the download-to-sidecar proof; FsCheck property tests for the exact-language invariant. Existing suites `SubDlSharedContractTests.cs` and `SupportedSubtitleLanguagesTests.cs` are reused where their assertions are relevant.

**Target Platform**: the existing API host and worker; no platform change.

**Project Type**: web service (existing .NET API) — backend only; the ticket is `ui:none` and no web file is in scope.

**Performance Goals**: unchanged. The number of SubDL search requests per movie MUST NOT increase and each language still costs one subtitle search request (FR-005).

**Constraints**: DEV-554 transport contract preserved (HTTPS only, allowlisted host, `X-API-Key` header and never in the URI, no redirects on search); SubDL never searches unfiltered; no route, DTO field set or HTTP status change; the Q2 reason value is declared through the existing closed reason mechanism; no dependency, project, layer, schema, `Features:LocalPlay`, secret-handling or `Process.Start` change; the OpenSubtitles provider, the sidecar store and the download command handler are regression-only surfaces.

**Scale/Scope**: two production files edited (SubDL adapter, search handler) plus the single authorized reason declaration in `src/LamuFlix.Core/Ports/SubtitleCandidate.cs`; `SubDlSubtitleProvider.Log.cs` is not edited and any edit to it returns to Patron; the app language catalog is read-only authority; the existing binder is untouched; test and fixture wiring plus the three existing SubDL fake bodies. The handler change is confined to honouring the adapter's explicit per-registration outcome for the current registration — no pre-reservation carrier, no change to the computed outcome, the port record shape, the existing configuration precedence or the no-input path. 52 app-supported languages: five carry a live-verified SubDL code and the other 47 sit out with no verified SubDL mapping.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Status | Basis |
|---|---|---|
| I. Ports and Adapters with a Feature-Organised Core | PASS | No new port, project or layer. The mapping lives in the Infrastructure adapter beside `SubDlSubtitleProvider`; `SupportedSubtitleLanguages` stays the read-only canonical authority in Core; the handler keeps ranking and binding inside the existing `Subtitles` feature folder. `SubtitleCandidate.cs` gains one member of the existing closed `SubtitleProviderReason` enum, which is not a new port. No ADR is required by this principle for an enum member; ADR authorship is Keel's if a reviewer judges one necessary. |
| II. Explicit Handlers and Decorators | PASS | `SearchSubtitlesQueryHandler` keeps its existing shape, registration and decorator order; no new handler, command, query or decorator. |
| III. Filters Are a Typed Query Model | PASS | No filter or query-model change. |
| IV. Enrichment Is an Explicit State Machine | N/A | No enrichment path is touched. |
| V. Validated Inputs, Consistent Error Responses | PASS | No new expected-failure type, no route, DTO field set or status change. The not-offered settlement reuses the existing closed outcome mechanism as state `ok` with reason `language_not_offered` (Q2). |
| VI. Observability Across Processes | PASS | Existing provider logging (`SubDlSubtitleProvider.Log.cs`) is untouched; the early exit adds no new outbound work to trace. The terminal result reaches the provider health surface through the existing last-reason observation in `SearchRegistrationAsync` → `Observe`, so no adapter logging is added and no captured URL is logged. |
| VII. Configuration Isolation and Deterministic Time | PASS | No options record, binding or validation change. The DEV-554 SubDL exception is preserved: effectively-disabled or invalid SubDL still makes zero outbound calls, search 409 rules are unchanged, and `GET /api/subtitles/languages` stays key-free and call-free. Time continues to come from the injected `TimeProvider`. |
| VIII. Ubiquitous Language in English | PASS | The new reason code is the snake-case English `language_not_offered`, matching the existing closed reason strings. |
| IX. Test Pyramid with Real Infrastructure | PASS | WireMock.Net for the SubDL HTTP boundary, existing Testcontainers / `WebApplicationFactory` infrastructure for the route and download proof, FsCheck for the exact-language invariant, Shouldly assertions, NSubstitute only where the existing suites already use it. No driver is mocked for behaviour that depends on real query translation or serialisation. |
| Pull Request Quality Gates / Static-Analysis Gates | PASS | The size-M .NET gate set runs on the delivery diff (Q4): the three changed-scope static gates, property tests, mutation for eligible changed production C#, vulnerable-package scan, format verification and the full suite. No threshold is lowered and each script disposition is reported as the script reports it. |
| API and Contract Rules | PASS | No public route, DTO field set or status code changes; the C# DTO → OpenAPI → generated TypeScript chain is untouched, so no generated artifact is regenerated. |
| Documentation Rules | PASS | No `README.md` change is named by the ticket; no ADR is authored by this plan. |

**Re-check after Phase 1 design**: no design element introduced in Phase 0 or Phase 1 adds a port, project, layer, dependency, schema, route, DTO field set, status code, `Features:LocalPlay` touch, secret handling or `Process.Start` use. The gate result is unchanged.

## Project Structure

### Documentation (this feature)

```text
specs/DEV-594/
├── spec.md                  # /speckit-specify output (public allowlist surface)
├── CONCLUSIONS.md           # Patron rulings Q1–Q4 (Keel/Patron; not edited here)
├── brief.md                 # Keel brief (not edited here)
├── plan.md                  # this file; the worktree copy under specs/DEV-594/ is the authoritative one
├── research.md              # Phase 0 output
├── data-model.md            # Phase 1 output
├── quickstart.md            # Phase 1 output
├── tasks.md                 # Phase 2 output; the worktree copy under specs/DEV-594/ is the authoritative one
├── fixtures/
│   └── subdl/               # the three staged, scrub-checked owner inputs (Q3)
│       ├── sd_imdb_lang_BR_PT.json
│       ├── sd_imdb_nolang.json
│       └── sd_parasite_lang_ko.json
└── checklists/
    └── requirements.md      # spec quality checklist (evidence request retired; probe received)
```

No `contracts/` directory is produced: the feature changes no public interface (FR-020), and the existing search and download routes, DTO field set and status codes are unchanged. The existing SubDL v2 adapter contract recorded in `specs/DEV-554/contracts/subdl-v2-adapter.md` remains the transport contract and is preserved, not extended.

### Source Code (repository root)

```text
src/LamuFlix.Infrastructure/Adapters/
├── SubDlSubtitleProvider.cs               # request mapping, no-request early exit, result conversion (EDIT)
└── SubDlSubtitleProvider.Log.cs           # existing logging partial (NO EDIT — any edit returns to Patron)

src/LamuFlix.Core/Features/Subtitles/
├── SearchSubtitlesQueryHandler.cs         # provider-neutral exact-language guard and binding language (EDIT)
└── SupportedSubtitleLanguages.cs          # canonical authority, read-only (NO EDIT)

src/LamuFlix.Core/Ports/
└── SubtitleCandidate.cs                   # language_not_offered reason declaration only (EDIT, Q2/Q3)

src/LamuFlix.Infrastructure/Adapters/      # regression surfaces, NO EDIT
├── OpenSubtitlesSubtitleProvider.cs
└── SubtitleProviderServiceCollectionExtensions.cs

src/LamuFlix.Core/Features/Subtitles/      # regression or untouched surfaces, NO EDIT
├── SubtitleCandidateBinder.cs             # existing binder; the guard makes ranked and bound language equal (NO EDIT)
├── SubtitleSidecarStore.cs
└── DownloadSubtitleCommandHandler.cs

tests/LamuFlix.IntegrationTests/
├── SubDlSubtitleProviderTests.cs          # request mapping, zero-request, conversion (EXTEND)
└── SubDlSharedContractTests.cs            # reuse where relevant

tests/LamuFlix.UnitTests/Features/Subtitles/
├── SearchSubtitlesQueryHandlerTests.cs    # guard, binding, exact pt vs pt-BR (EXTEND)
└── SupportedSubtitleLanguagesTests.cs     # reuse where relevant

tests/fakes/subdl/bodies/
├── subtitles-search-imdb.json             # replaced from sanitized recorded inputs (EDIT, after Gate 1)
├── subtitles-search-sdid.json             # replaced from sanitized recorded inputs (EDIT, after Gate 1)
└── subtitles-search-tmdb.json             # replaced from sanitized recorded inputs (EDIT, after Gate 1)
```

**Structure Decision**: Stay inside the existing projects, feature folders and test projects. No new project, top-level folder, layer, port or dependency (Q3; `specs/PRODUCT.md` §5 items 1–2). The two-way mapping lives beside `SubDlSubtitleProvider` in Infrastructure, anchored to `SupportedSubtitleLanguages` as the canonical authority; the exact-language guard and the binding language stay in `SearchSubtitlesQueryHandler`. The single authorized production edit outside those two files is the `language_not_offered` reason declaration in `src/LamuFlix.Core/Ports/SubtitleCandidate.cs` (Q2; `specs/PRODUCT.md` §5 item 6). Q3 permits exactly those two named implementation files, that reason declaration, and the acceptance-required test and fake wiring; any further production file edit — including `SubDlSubtitleProvider.Log.cs` — returns to Patron before it is made. The OpenSubtitles provider, the sidecar store and the download command handler are regression-only surfaces that return to Patron before any edit.

## Complexity Tracking

> No Constitution Check violations require justification.

| Violation | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|-------------------------------------|
| none | — | — |

## Evidence staging and pre-Gate-1 inputs (Q1, Q3)

- The live SubDL v2 probe is complete. The owner supplied the scrubbed filtered and unfiltered bodies on 2026-12-08 in owner evidence bundle `evidence-2026-12-08` (`EVIDENCE.md`, DEV-594 section, with its `subdl/` directory holding `sd_imdb_lang_BR_PT.json`, `sd_imdb_nolang.json` and `sd_parasite_lang_ko.json`), and the five verified mappings, the uppercase `subtitles[].language` code, the display-only `lang` field, request case insensitivity, unknown-code behaviour and `BR_PT` availability are recorded in `spec.md`.
- The other 47 catalog entries have no verified SubDL mapping and sit out with zero outbound requests under the Patron Q2 disposition; no code-or-no-code evidence is required for them before spec freeze or Gate 1.
- The three scrub-checked fixture inputs are staged under `specs/DEV-594/fixtures/subdl/` on this specs-only pull request: [`sd_imdb_lang_BR_PT.json`](fixtures/subdl/sd_imdb_lang_BR_PT.json) (filtered About Time), [`sd_imdb_nolang.json`](fixtures/subdl/sd_imdb_nolang.json) (unfiltered mixed About Time) and [`sd_parasite_lang_ko.json`](fixtures/subdl/sd_parasite_lang_ko.json) (Korean positive control). Provenance and SHA-256 values are recorded in `spec.md`.
- Fixture handoff: the About Time and Parasite captures stay separate and no cross-title graft is permitted. The About Time unfiltered capture is the shared body for an omitted `languages` value, the About Time `BR_PT` capture is the filtered About Time body, and the Parasite `KO` capture is the separate Korean positive control. The three executable body filenames are storage labels; matcher selection is explicit by controlled title identity and the `languages` value on the IMDb, TMDb and SD-ID branches, and a title's recorded rows may be reused across that title's identifier paths. A filtered request for a language present in a capture uses a same-capture subset; a language absent from that capture uses an empty response of the recorded shape, and request-value coverage does not depend on a positive result. Only the first subtitle page is read, and the unfiltered capture reports eleven pages. Test identities and the download stubs align to the recorded selected `n_id` and the local subtitle bytes. The staged inputs are re-checked for credential-shaped fields and non-placeholder credential values, the promoted executable bodies are scrub-checked, captured download URLs stay scrubbed and unlogged, and unstaged owner controls remain historical evidence available to cite and are not loaded at Build.
- The executable fakes and WireMock matching rules are applied only after Gate 1 in Build (Q3). This plan writes no production or test file.
- The Brazilian Portuguese contingency is resolved: the verified `BR_PT` code means the zero-request rule does not apply to `pt-BR`, and the positive `pt-BR` adapter, route-to-sidecar and live-receipt acceptance examples stand as written (FR-022).
- The pre-fix baseline for the live comparison is preserved on current main before the fix is deployed (brief, Test strategy 1).

## Verification Approach

1. **Adapter and fixture proof** (WireMock, after Gate 1). Request matching on the sanitized filtered and mixed bodies staged under `specs/DEV-594/fixtures/subdl/`, selected by controlled title identity and the `languages` value on the IMDb, TMDb and SD-ID branches rather than by filename. Assert the exact mapped `languages` value for all five verified pairs — `BR_PT`, `PT`, `EN`, `ES` and `KO` — with one code per request, so that no single wrong pair can pass; bounded request counts on the existing search branches, with the existing identity lookup and the total request budget preserved; a multi-page payload proving that only the first subtitle page is processed and that no further page request is made even when the response reports more pages; the no-request early exit running before any outbound work, so a language with no verified SubDL mapping costs zero outbound HTTP requests of any kind, proven separately for the IMDb, TMDb and title-and-year inputs including that input's prerequisite movie lookup; zero outbound HTTP requests for a search input with zero preferences, with several preferences, or with an unmapped preference; the header-only key on both the subtitle search and the prerequisite movie lookup, with the key never in a URI, and the preserved DEV-554 download and redirect credential rules — the key only on the eligible initial request to the validated origin, credential-free archive fetches, and no logging of captured URLs; correct decoding from `subtitles[].language`, matched case-insensitively as decoder policy over the observed uppercase wire values, with a response case variant tested next to the blank, unknown and wrong-language cases, and the searched canonical language carried into response conversion so the comparison is against the language actually searched; and a check that fails if the adapter omits `languages`, proven both by request verification and by the mixed body selected at the HTTP boundary — the missing-filter regression must fail on request verification even if the adapter or handler removes wrong-language rows. The adapter reports its terminal settlement on the explicit per-registration outcome entry the search result already exposes, leaving the computed whole-result outcome and the port record shape unchanged. The two settlement shapes are pinned side by side: mapped-empty is state `ok`, the existing reason `ok`, quota `Unknown` and no candidates; unmapped is state `ok`, reason `language_not_offered`, quota `Unknown` and no candidates. A mapped nonempty search keeps the existing explicit `ok` entry, its candidate list and its quota, and the existing failure outcomes are unchanged. The zero-request guard and its proof complete with this adapter slice, before the provider-neutral handler slice.
2. **Provider-neutral handler proof** (unit, after the adapter slice). A mixed pt-BR / Korean / English provider response for a pt-BR search yields only the pt-BR candidates, driven by synthetic handler input rather than by a shared fixture; the same for a wrong-language OpenSubtitles candidate, while an OpenSubtitles row that resolves to the searched canonical code keeps its existing grouping and request behaviour, and a row that fails catalog resolution is dropped; blank, whitespace and unknown codes are dropped; catalog resolution supplies trimming, case handling and the catalog's own configured aliases, and the guard then compares resolved canonical codes; `pt` and `pt-BR` never match each other in either direction. The handler honours the adapter's terminal outcome for the current registration and stops before any later reservation or dispatch only when that registration has no candidates and carries the matching explicit outcome entry, covered across multiple eligible input kinds, while a mapped nonempty explicit `ok` retains its candidates and quota, an ordinary empty result from another provider keeps that provider's existing fallback, the title-and-year prerequisite lookup is unchanged, and the existing failure, unavailable, invalid and no-input precedence is preserved. The retained candidate's own canonical language appears in the ranked result and in the resolved binding, and the existing binder is unchanged. Valid results, grouping, provider state and quota presentation are preserved. The no-verified-mapping settlement stays attached to the existing provider state and reason mechanism, observed through the existing `SearchRegistrationAsync` → `Observe` path; this `ui:none` ticket promises no new UI rendering or copy.
3. **Exact-language invariant** (property). Add the FsCheck property as an explicit test addition before running its suite: over generated candidate language strings and a searched canonical language, a candidate is kept if and only if its language resolves through `SupportedSubtitleLanguages` to exactly the searched canonical language, and every kept candidate's ranked language equals that canonical language. Generators draw from real catalog codes, catalog alias variants, distinct canonical languages including both the `pt` and `pt-BR` directions, and blank, whitespace and unknown values, so the drop branch is exercised as heavily as the keep branch. The property covers catalog-based keep/drop and the ranked canonical code only; the resolved download binding and the sidecar flow are proven in the focused handler tests and the route and download tests rather than restated in the property.
4. **Route and download proof** (integration, existing infrastructure). Through the existing search route with the mixed-capable SubDL fake, a known mapped `pt-BR` fake response returns at least one SubDL row in Brazilian Portuguese and the `pt-BR` group contains only Brazilian Portuguese rows; that returned SubDL row is selected and downloaded in the same test flow, and the normal download writes `-pt-BR.srt` holding the matching subtitle bytes. An empty result set, or one containing only OpenSubtitles rows, does not satisfy the proof. A separate route scenario proves the request budget for a route request carrying several identifiers: with a valid mapped filter whose first SubDL response yields no row in that language, and with a working sibling provider configured, the route returns the sibling provider's matching row, no SubDL rows and unknown quota, the HTTP request log shows exactly one SubDL subtitle search carrying the expected mapped code and no other SubDL request, and the provider-line reason is the specific existing `ok`. The same route-level shape is asserted for a language with no verified SubDL mapping, with the HTTP request log showing exactly zero SubDL calls of any kind and the provider-line reason `language_not_offered`. The prerequisite movie lookup is exercised separately on the branch whose input kind needs it, and the mapped-empty case is never used as proof of zero calls. This budget is not claimed from adapter-only tests. Viewer selection, the write guards, track labels, the download record and nonblocking network/quota behaviour are covered through existing regression coverage or focused additions where required.
5. **Live delivery receipt** (owner cluster, scrubbed). Each actual route run is paired with its own scrubbed upstream SubDL response: the before-fix pair is captured on current main before the fix is deployed, and the fixed-build pair is captured during the after run on the fixed delivery build. Each route run is correlated against its own paired response through the stable provider identifier or another verified one-to-one link, and both runs are counted by `subtitles[].language` through the same canonical decoder. Record counts by real language in the `pt-BR` group before and after, show every SubDL row after as Brazilian Portuguese, report unresolved raw codes and uncorrelated rows explicitly so they cannot count as proven Brazilian Portuguese, and cite the recorded codes and response values. The same qualifying movie is used on both builds and credentials stay scrubbed.
6. **Gates** (size-M .NET suite, Q4). The three changed-scope static gates, the property suite, mutation for eligible changed production C#, the vulnerable-package scan, format verification and the full test suite on the delivery diff, plus hosted checks on the delivery head. Script dispositions are reported exactly, including `SKIPPED (scope-empty)`, `SKIP`, N/A and `Could not run` where applicable. The ticket's size-S gates line is a floor subsumed by the governing size-M suite.
7. **Review and hosted-check closure** (after the delivery gates, Q4 and the brief's closing bar). Sentry, Ledger and Compass all report on the delivery diff. The bar is no unresolved verified in-scope finding through Low with a concrete failure or contract breach. Review round one covers the feature diff and its findings are frozen; a single round-two review runs only if round-one findings remain open after the round-one fixes, and it reviews the round-one fix diff against those frozen findings. The loop is capped at two rounds with at most two fix commits per round. Survivors above the bar at the cap go to Patron for PR disposition, and clearance is withheld while any above-bar finding remains. Clearance also requires the local gate receipts and hosted checks to be green on the final delivery head after any review fixes.

## Phase 0 / Phase 1 note

`research.md`, `data-model.md` and `quickstart.md` record the Q1–Q4 rulings, the plan-challenge dispositions and the `recon-DEV-594` facts for Build; they do not reopen decisions. The recorded live probe and the five-entry mapping in `spec.md` are the evidence authority; the 47 unverified catalog entries sit out with no verified SubDL mapping and their provider support is undetermined. The three staged fixture inputs under `specs/DEV-594/fixtures/subdl/` are the only replacement-body sources. Gate 1 stays pending Keel's independent reread of the repaired head and the owner merge of the specs-only PR.
