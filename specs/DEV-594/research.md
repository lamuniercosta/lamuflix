# Research: SubDL language filtering (DEV-594)

**Date**: 2026-12-08 | **Branch**: `feature/594-spec`

Sources: `specs/DEV-594/brief.md` and `specs/DEV-594/CONCLUSIONS.md` (Patron rulings Q1–Q4, decisions); `recon-DEV-594` (facts); `specs/PRODUCT.md` §§2–5; `.specify/memory/constitution.md` (cited in `plan.md` only). The live SubDL v2 probe is recorded in the Q1 closure of `CONCLUSIONS.md` and in the Evidence record of `spec.md` (owner evidence bundle `evidence-2026-12-08`, `EVIDENCE.md` DEV-594 section).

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

- **Decision**: for a language with **no verified SubDL mapping** the provider makes no outbound request at all — no subtitle search and no prerequisite movie lookup — and settles with no candidates, quota `Unknown`, state `ok` and reason `language_not_offered` declared through the existing closed `SubtitleProviderReason` / `SubtitleProviderOutcomeNames` mechanism. This covers both a confirmed no-code language and an unverified catalog entry sitting out under the Patron Q2 disposition (2026-12-08), which settles the 47 catalog entries with no verified mapping and requires no code-or-no-code evidence for them before spec freeze or Gate 1.
- **Carrier and budget (plan challenge, Patron Q3 items 1 and 2)**: the terminal settlement travels on the explicit per-registration outcome entry the search result already exposes; the computed whole-result outcome, derived from candidate count, and the port record shape are unchanged. The handler honours that terminal outcome for the current registration and returns before any later reservation or dispatch; the first internal reservation and timeout before the first dispatch are retained, and no pre-reservation carrier is introduced. Zero outbound SubDL HTTP is the requirement, not zero internal dispatch bookkeeping. A dispatched SubDL search that filters to zero candidates is terminal for that SubDL registration, which is what proves the one-subtitle-search-per-language budget for a route request carrying several identifiers; an ordinary empty result from a provider reporting no terminal outcome keeps that provider's existing fallback, and the title-and-year prerequisite lookup is unchanged. The existing unavailable, invalid and no-search-input outcomes and their precedence are preserved, and the terminal result reaches the provider line through the existing last-reason observation. A search input with zero preferences, several preferences or an unmapped preference settles the same way with zero outbound HTTP, because it cannot carry the one verified code a request requires. The route-level proof uses a working sibling provider and is not claimed from adapter tests.
- **Rationale**: Q2 (Patron §2.3 API-contract ruling within ticket authorization) and its 2026-12-08 Q2-47 disposition; ticket Scope and Acceptance (`recon-DEV-594:38`, `:73`). Existing reason strings are snake case (`provider_not_configured`, `no_search_input`), so the value is `language_not_offered`, and state `ok` keeps this settled search distinct from `off` for a disabled provider and from a failure state. Unverified support is recorded as undetermined, never as provider-unsupported, and a code is added later only on live evidence.
- **Alternatives considered**: a hyphenated reason name (rejected by Q2); a failure or `off` state (rejected: the ticket requires a not-a-failure settlement).

### D4 — Result language is read from the recorded response field, mapped to an app code, and blank / unknown / other-language results are dropped

- **Decision**: the adapter reads each result's language from the recorded response field `subtitles[].language`, whose values are uppercase SubDL codes (`EN`, `BR_PT`, `PT`, `ES`, `KO` among others such as `AR`, `FA`, `IT`, `JA`, `ML`, `SQ`, `TA` and `TH`), maps that code to an app canonical code through the same two-way mapping, and drops blank, unknown and non-searched-language results; the `en` default is removed. The five verified response tokens are matched case-insensitively as decoder policy over the observed uppercase wire values, and the searched canonical language is carried into response conversion so the comparison is against the language actually searched. Only the first subtitle page of a response is read; no further page is requested even when the response reports more pages. The separate `subtitles[].lang` field is display text with inconsistent spelling and casing (for example `Brazillian Portuguese` and `brazillian-portuguese`) and is never used for matching.
- **Rationale**: ticket Scope (`recon-DEV-594:39`); the Q1 closure in `CONCLUSIONS.md` and the Evidence record in `spec.md`; the current default to `en` is at `SubDlSubtitleProvider.cs:424–435` (`recon-DEV-594:9`).
- **Alternatives considered**: keeping the `en` fallback for blank values (rejected by the ticket); matching on the display-only `lang` field (rejected: its spelling and casing are inconsistent, so it cannot be mapped reliably).

### D5 — Provider-neutral exact-language guard and candidate-owned binding language

- **Decision**: `Rank` keeps a candidate only when its own language resolves through `SupportedSubtitleLanguages` to the same canonical language as the search. Catalog resolution supplies trimming, case handling and the catalog's own configured aliases; the guard then compares the two resolved canonical codes, with `pt` and `pt-BR` distinct in both directions. Blank, whitespace and unresolved languages are dropped. The ranked result and the download binding carry the kept candidate's own canonical language, and the existing binder is not edited: after the guard, every kept candidate's resolved canonical language equals the search's canonical language, so the invariant is verified in the ranked result, the resolved binding and the sidecar flow rather than re-implemented. An OpenSubtitles row whose reported string resolves to the searched canonical code keeps its existing grouping and request behaviour; a row resolving to another canonical code, and a row failing catalog resolution, are dropped. No alias is created for an OpenSubtitles string, and an illustrative token is not treated as live evidence.
- **Rationale**: ticket Scope (`recon-DEV-594:43–47`); Q3.
- **Alternatives considered**: prefix or base-language matching (rejected: the ticket requires exact matching after case normalization).

### D6 — Fakes are replaced from sanitized recorded inputs; a filtered request returns only that language and an unfiltered request returns a mixed body

- **Decision**: the three existing SubDL search bodies are replaced with the recorded shape; a request carrying a mapped `languages` value returns only that language and a request without one returns a mixed-language body, so dropping the parameter shows up as a test failure. The About Time and Parasite captures stay separate with no cross-title graft: the About Time unfiltered capture is the shared body for an omitted `languages` value, the About Time `BR_PT` capture is the filtered About Time body, and the Parasite `KO` capture is the separate Korean positive control. The executable body filenames are storage labels; matcher selection is explicit by controlled title identity and the `languages` value on the IMDb, TMDb and SD-ID branches, and a title's recorded rows may be reused across that title's identifier paths. A filtered request for a language present in a capture uses a same-capture subset; a language absent from that capture uses an empty response of the recorded shape, and request-value coverage does not depend on a positive result. The BR/KO/EN mixed case stays synthetic at handler level. Test identities and the download stubs align to the recorded selected `n_id` and the local subtitle bytes; staged inputs and promoted executable bodies are scrub-checked, captured download URLs stay scrubbed and unlogged, and unstaged owner controls remain evidence citations not loaded at Build.
- **Rationale**: ticket Scope (`recon-DEV-594:56–58`); Q3 sequencing (inputs staged under `specs/DEV-594/` before Gate 1, executable fakes applied after Gate 1).
- **Alternatives considered**: keeping the current `lang: "en"` bodies (rejected: they cannot prove filtering; `recon-DEV-594:18`).

### D7 — Evidence hold, fixture staging and the pt-BR contingency

- **Decision**: the live SubDL v2 probe is received and recorded (owner evidence bundle `evidence-2026-12-08`, `EVIDENCE.md` DEV-594 section, and its `subdl/` directory). Five mappings are verified: `pt-BR ↔ BR_PT`, `pt ↔ PT`, `en ↔ EN`, `es ↔ ES`, `ko ↔ KO`; the response code is decoded from the uppercase `subtitles[].language` and `lang` is display-only; requests accept case variants for the five verified mappings (the `pt-BR` / `pt_BR` aliases resolve to `BR_PT` and the `pt-PT` / `PT_PT` aliases resolve to `PT`); `BR_PT` confirms Brazilian Portuguese availability, so the zero-request rule does not apply to `pt-BR` and the positive `pt-BR` acceptance examples stand. Exactly one verified code is sent per request, because unrecognized filters (`KR`, `xx`, `ZZ`) returned HTTP 200 with `status: true` and mixed languages, so an unknown code is silently ignored rather than rejected; multi-code behaviour is unresolved and both exact-language guards are retained. The other 47 `SupportedSubtitleLanguages` entries have no verified mapping and sit out with zero outbound calls under the Patron Q2 disposition. The three scrub-checked inputs are staged under `specs/DEV-594/fixtures/subdl/` on the specs-only PR; the executable fakes and WireMock rules are applied after Gate 1.
- **Rationale**: the Q1 closure and the Q2-47 disposition in `CONCLUSIONS.md`; Q3 for the staging sequence; `recon-DEV-594:49–58`.
- **Alternatives considered**: inferring the remaining codes from docs or the current fixtures (rejected: only live-verified codes may be sent); probing the other 47 entries before Gate 1 (rejected by the Q2-47 disposition); waiving the evidence (rejected: it would drop a ticket delivery).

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

## Recorded evidence status

| Item | Status |
|---|---|
| SubDL code per app-supported language | RECORDED for five entries (`pt-BR → BR_PT`, `pt → PT`, `en → EN`, `es → ES`, `ko → KO`); the other 47 catalog entries have no verified mapping and sit out under the Patron Q2 disposition (2026-12-08) |
| Request case sensitivity for `languages` | RECORDED — case-insensitive for the five verified mappings |
| Response field carrying a result's language, and its value shape | RECORDED — `subtitles[].language`, uppercase SubDL codes; `subtitles[].lang` is display-only |
| Whether SubDL has a Brazilian Portuguese code | RECORDED — yes, `BR_PT` |
| Sanitized real response bodies for the replacement fakes | RECORDED — `sd_imdb_lang_BR_PT.json`, `sd_imdb_nolang.json` and `sd_parasite_lang_ko.json` staged under `specs/DEV-594/fixtures/subdl/`, with SHA-256 values and owner provenance in `spec.md` |
| Behaviour of an unrecognized request code | RECORDED — HTTP 200 with `status: true` and mixed languages; one verified code per request is required |
| Multi-code requests | UNRESOLVED by the probe; one verified code per request is required |
| Response paging | RECORDED — the unfiltered About Time capture reports `totalPages` 11 with 10 rows on `currentPage` 1; only the first page is read and no further page is requested |
| Staged and unstaged controls | RECORDED — `sd_imdb_lang_BR_PT.json`, `sd_imdb_nolang.json` and `sd_parasite_lang_ko.json` are staged under `specs/DEV-594/fixtures/subdl/`; `sd_parasite_lang_pt.json`, `sd_imdb_lang_en.json` and `sd_imdb_lang_es.json` are unstaged historical evidence available to cite and not loaded at Build |

Absence of a verified mapping is never proof that a language is unsupported: an unverified entry's provider support is recorded as undetermined, and no inferred absence ships (Q1, Q2, and the 2026-12-08 Q2-47 disposition).
