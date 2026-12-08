# Research: SubDL language filtering (DEV-594)

**Date**: 2026-12-08 | **Branch**: `feature/594-spec`

Sources: `specs/DEV-594/brief.md` and `specs/DEV-594/CONCLUSIONS.md` (Patron rulings Q1–Q4, decisions); `recon-DEV-594` (facts); `specs/PRODUCT.md` §§2–5; `.specify/memory/constitution.md` (cited in `plan.md` only).

## Decisions taken (from the brief and the rulings it rests on)

### D1 — One two-way mapping beside the adapter, anchored to the app catalog

- **Decision**: a single mapping between the app's canonical codes (`SupportedSubtitleLanguages`) and SubDL's codes lives beside `SubDlSubtitleProvider`; the app catalog stays the canonical authority and is not edited.
- **Rationale**: Q3 freezes the file boundary; ticket Scope names the adapter, the handler and the catalog as the relevant boundaries (`recon-DEV-594:88–96`).
- **Alternatives considered**: extending the app catalog with SubDL values (rejected: it would put provider-specific values in the canonical Core authority); a new mapping layer or service (rejected: new layer under `specs/PRODUCT.md` §5 item 2).

### D2 — Every SubDL subtitle search carries the mapped `languages` value; SubDL never searches unfiltered

- **Decision**: the outbound subtitle search query carries `languages=<SubDL code>` for the searched language; an unfiltered search is not permitted.
- **Rationale**: ticket Scope (`recon-DEV-594:36–38`, `:98–100`).
- **Alternatives considered**: filtering only after the response (rejected: the ticket forbids unfiltered searches and requires the filtered request so a dropped parameter is visible in tests).

### D3 — A language with no SubDL code makes zero requests and settles `ok` / `language_not_offered`

- **Decision**: for a confirmed unmapped language the provider makes no outbound request at all — no subtitle search and no prerequisite movie lookup — and settles with no candidates, quota unknown, state `ok` and reason `language_not_offered` declared through the existing closed `SubtitleProviderReason` / `SubtitleProviderOutcomeNames` mechanism.
- **Rationale**: Q2 (Patron §2.3 API-contract ruling within ticket authorization); ticket Scope and Acceptance (`recon-DEV-594:38`, `:73`). Existing reason strings are snake case (`provider_not_configured`, `no_search_input`), so the value is `language_not_offered`, and state `ok` keeps this settled search distinct from `off` for a disabled provider and from a failure state.
- **Alternatives considered**: a hyphenated reason name (rejected by Q2); a failure or `off` state (rejected: the ticket requires a not-a-failure settlement).

### D4 — Result language is read from the recorded response field, mapped to an app code, and blank / unknown / other-language results are dropped

- **Decision**: the adapter maps each result's language value to an app canonical code and drops blank, unknown and non-searched-language results; the `en` default is removed.
- **Rationale**: ticket Scope (`recon-DEV-594:39`); the current default to `en` is at `SubDlSubtitleProvider.cs:424–435` (`recon-DEV-594:9`).
- **Alternatives considered**: keeping the `en` fallback for blank values (rejected by the ticket).

### D5 — Provider-neutral exact-language guard and candidate-owned binding language

- **Decision**: `Rank` keeps a candidate only when its own language resolves through `SupportedSubtitleLanguages` to the same canonical language as the search, matching exactly after case normalization, with `pt` and `pt-BR` distinct in both directions; blank and unknown languages are dropped; the ranked result and the download binding carry the kept candidate's own canonical language.
- **Rationale**: ticket Scope (`recon-DEV-594:43–47`); Q3.
- **Alternatives considered**: prefix or base-language matching (rejected: the ticket requires exact matching after case normalization).

### D6 — Fakes are replaced from sanitized recorded inputs; a filtered request returns only that language and an unfiltered request returns a mixed body

- **Decision**: the three existing SubDL search bodies are replaced with the recorded shape; a request carrying a mapped `languages` value returns only that language and a request without one returns a mixed-language body (for example pt-BR, Korean and English), so dropping the parameter shows up as a test failure.
- **Rationale**: ticket Scope (`recon-DEV-594:56–58`); Q3 sequencing (inputs staged under `specs/DEV-594/` before Gate 1, executable fakes applied after Gate 1).
- **Alternatives considered**: keeping the current `lang: "en"` bodies (rejected: they cannot prove filtering; `recon-DEV-594:18`).

### D7 — Evidence hold, fixture staging and the pt-BR contingency

- **Decision**: the live SubDL v2 evidence is a pre-Gate-1 dependency; the mapping table, case sensitivity, response field and values, Brazilian Portuguese availability and sanitized bodies stay explicitly pending in `spec.md`; sanitized fixture inputs are staged under `specs/DEV-594/` on the specs-only PR; the executable fakes are applied after Gate 1. If the evidence shows no Brazilian Portuguese code, the zero-request rule applies and the spec returns to Patron before completion, with all acceptance text preserved.
- **Rationale**: Q1 and Q3; `recon-DEV-594:49–58`, `:106–108`.
- **Alternatives considered**: inferring the mapping from docs or the current fixtures (rejected by Q1); waiving the evidence (rejected: it would drop a ticket delivery).

### D8 — Delivery closing bar

- **Decision**: two review rounds with at most two fix commits per round; no unresolved verified in-scope finding through Low with a concrete failure or contract breach across Sentry, Ledger and Compass; survivors at the cap returned to Patron for PR disposition with clearance withheld; the applicable size-M .NET pipeline including mutation and property tests for the exact-language invariant, the ticket-specific regressions, the scrubbed live before/after receipt and hosted checks on the delivery head. The ticket's size-S gates line is a floor subsumed by the governing size-M suite.
- **Rationale**: Q4.
- **Alternatives considered**: treating the ticket's size-S line as the governing bar (rejected by Q4).

## Facts used (from `recon-DEV-594`)

- The SubDL adapter builds its queries at `SubDlSubtitleProvider.cs:137–191`; ID queries at `:145–175`; `Query` at `:206`; the key is sent as `X-API-Key` at `:32`, `:222–225`; the response `lang` value deserializes to `SubtitleEntry.Language` at `:453–461`; `ToCandidate` at `:424–435` preserves the trimmed provider language and defaults blank values to `en` at `:428`. No language query parameter exists on the provider search path today (`:9`).
- The handler passes the selected canonical language code in `SubtitleSearch` (`SearchSubtitlesQueryHandler.cs:532–546`), collects provider candidates at `:429–456`, ranks from `:616` and emits ranked results with the searched `languageCode` at `:649–659`; the ranked batch is issued through the existing candidate binder (`:10`).
- The app catalog and canonicalization live in `SupportedSubtitleLanguages.cs` (catalog `:9–60`, aliases `:71–90`, `TryResolve` `:147–160`) (`:11`).
- Registration constructs the named `subdl` client and the provider at `SubtitleProviderServiceCollectionExtensions.cs:31–39`, with the provider identity check at `:54`; the logging partial is `SubDlSubtitleProvider.Log.cs` (`:12`).
- Existing tests: 23 `[Fact]`/`[Theory]` attributes in `tests/LamuFlix.IntegrationTests/SubDlSubtitleProviderTests.cs`, 32 in `tests/LamuFlix.UnitTests/Features/Subtitles/SearchSubtitlesQueryHandlerTests.cs`, 20 in `tests/LamuFlix.UnitTests/Features/Subtitles/SupportedSubtitleLanguagesTests.cs`; `SubDlSharedContractTests.cs` is a related integration file (`:15–17`, `:19`).
- The three SubDL search fixtures each carry `"lang": "en"` today: `tests/fakes/subdl/bodies/subtitles-search-imdb.json:5`, `subtitles-search-sdid.json:5`, `subtitles-search-tmdb.json:5` (`:18`).
- The DEV-554 adapter contract (`specs/DEV-554/contracts/subdl-v2-adapter.md:1–24`) records the HTTPS origin, `X-API-Key` header and redirect handling that must be preserved (`:22`).
- No §2.3 escalation is apparent from the current scope: no dependency, project or layer, no schema, no new public route, DTO field set or status code, and no `Features:LocalPlay`, secret or `Process.Start` touch (`:21–23`).
- Baseline gates at intake HEAD `187f0bea` over the 8 in-scope files: `run-roslyn-analyzers.ps1 -Files` exit 0 (0 diagnostics), `run-cyclomatic-complexity.ps1 -Files` exit 0 (0 over threshold 15), `run-jetbrains-inspectcode.ps1 -Files` exit 0 (0 WARNING+) (`DEV-594` note line 8).

## Pending — not decided here

| Item | Status |
|---|---|
| SubDL code for each of the 52 app-supported languages | PENDING (live evidence) |
| Request case sensitivity for `languages` | PENDING |
| Response field carrying a result's language, and its value shape | PENDING |
| Whether SubDL has a Brazilian Portuguese code | PENDING |
| Sanitized real response bodies for the replacement fakes | PENDING |

Missing or pending evidence is never proof that a language is unsupported, and no inferred absence ships (Q1, Q2).
