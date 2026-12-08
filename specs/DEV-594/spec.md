# Feature Specification: SubDL language filtering — one evidence-backed mapping, filtered searches, exact-language results

**Feature Branch**: `feature/594-spec`

**Created**: 2026-12-08

**Status**: Draft — live SubDL v2 evidence recorded and the size-M plan challenge repairs applied; Gate 1 pending Keel's independent reread of the repaired head and the owner merge

**Input**: DEV-594 ticket (Scope, Acceptance, named file boundaries and SubDL language rules transcribed in `recon-DEV-594:32–104`) and the settled rulings in `specs/DEV-594/brief.md` and `specs/DEV-594/CONCLUSIONS.md` (Q1–Q4).

## What the User Will See

- **Where**: The subtitle search surface for a movie — the CC panel's **Find more subtitles** results and the provider line under the results, in the browser player and through the existing subtitle search route.
- **What the user sees or does**:
  - Every language group in the results contains only rows that are really in that language. A `Portuguese (BR)` group no longer shows English, Korean or European Portuguese rows from any provider.
  - A language with no verified SubDL mapping shows SubDL settled as not offered — state `ok`, reason `language_not_offered` — with no SubDL rows, while the other providers' rows in that group are unaffected. Nothing fails and no error is shown.
  - Downloading a row from a language group writes the sidecar for that row's own language, so a `Portuguese (BR)` download lands as `-pt-BR.srt`.
  - Everything else in the subtitle surface is unchanged: OpenSubtitles results and their grouping, the language groups across providers, the provider line and the quota spend line, the track labels and the download record, the write guard, and video playback while quota and timeout messages show.
- **What it needs to show up**: The default Compose stack with subtitle acquisition configured (a usable SubDL key for SubDL rows; OpenSubtitles unchanged) and at least one library movie. The live SubDL v2 evidence is recorded in this spec (see Evidence record). The live before/after receipt is taken on a home-cluster library movie for which SubDL has Brazilian Portuguese results.

### Smoke Test

- **SMOKE-001**: **Given** a movie is playing and the CC panel's **Find more subtitles** results are shown for `Portuguese (BR)`, **When** the viewer reads the `Portuguese (BR)` group, **Then** every row in it is Brazilian Portuguese — no English, Korean or European Portuguese row appears from SubDL or from any other provider — and the other language groups still show their own rows.
- **SMOKE-002**: **Given** results are shown for a language with no verified SubDL mapping, **When** the viewer reads the existing provider line, **Then** SubDL's existing provider state and reason carry the terminal not-offered settlement — state `ok`, reason `language_not_offered`, quota unknown — with no SubDL rows, a working sibling provider's rows for that language are still listed, and no later SubDL attempt is made for that movie and language even when the search carried several identifiers. The same holds when SubDL is asked for a mapped language whose first response yields no rows in that language: SubDL's terminal result is carried on the provider line with the existing reason `ok`, no SubDL row appears, the sibling provider's matching rows are listed, the run costs exactly one SubDL subtitle search carrying the expected mapped code, and SubDL is not asked again for another identifier. The unmapped case costs zero SubDL HTTP requests of any kind. This ticket is `ui:none`: the settlement is carried by the existing provider state and reason mechanism, and no new UI rendering or copy is promised.
- **SMOKE-003**: **Given** a `Portuguese (BR)` row is listed, **When** the viewer selects it and downloads it, **Then** the new track appears in the panel as a `Portuguese (BR)` track, the download record names it, and the sidecar written for it is the `-pt-BR.srt` file holding that row's subtitle bytes.

## User Scenarios & Testing

### User Story 1 - A language group contains only that language (Priority: P1)

As a viewer searching subtitles for a language, I want the group for that language to contain only rows that are really in that language, so that I do not download the wrong language and find captions that do not match.

**Why this priority**: This is the ticket's stated problem. The provider response language is currently defaulted to `en` when blank and results are not filtered by language, so a group can show rows in other languages.

**Independent Test**: Search a movie for `Portuguese (BR)` through the existing search route with a provider response that mixes Brazilian Portuguese, Korean and English rows, and read the returned group.

**Acceptance Scenarios**:

1. **Given** a provider returns Brazilian Portuguese, Korean and English candidates for a `Portuguese (BR)` search, **When** the results are ranked, **Then** only the Brazilian Portuguese candidates are returned.
2. **Given** an OpenSubtitles candidate in the wrong language is present for a `Portuguese (BR)` search, **When** the results are ranked, **Then** that candidate is dropped.
3. **Given** a candidate whose language is blank or is not a language the app supports, **When** the results are ranked, **Then** that candidate is dropped.
4. **Given** a `pt` search and a `pt-BR` search, **When** each is ranked, **Then** neither accepts the other's candidates in either direction.
5. **Given** a candidate in a language that differs only by letter case from the searched language, **When** the results are ranked, **Then** the candidate is kept.

---

### User Story 2 - SubDL is searched for the language, never unfiltered (Priority: P1)

As a viewer searching subtitles, I want the SubDL provider to be asked for the language I searched, so that SubDL rows arrive already in that language instead of a mixed set that is filtered afterwards.

**Why this priority**: The ticket requires every SubDL subtitle search to carry the mapped language and forbids unfiltered searches; the request budget per movie and per language must not grow.

**Independent Test**: Search through the SubDL provider with a recorded request inspection and confirm the outbound subtitle search carries the mapped `languages` value for `pt-BR`, `en` and `ko`, and that the request count per language is unchanged.

**Acceptance Scenarios**:

1. **Given** a search for a language that has a verified SubDL code, **When** the SubDL subtitle search is sent, **Then** the request carries `languages` with exactly that mapped code.
2. **Given** a search for `pt-BR`, `en` or `ko`, **When** the SubDL subtitle search is sent, **Then** the request carries the mapped code for that language, and the mapped values are the ones recorded in this spec's evidence record.
3. **Given** a movie searched by title and year, **When** the prerequisite movie lookup runs and the subtitle search follows, **Then** the number of SubDL search requests for that movie and language is unchanged from today — one subtitle search per language.
4. **Given** a SubDL response whose results are in the searched language plus blank, unknown and other-language values, **When** the results are converted, **Then** each result's language is mapped to the app's code, the blank, unknown and other-language results are dropped, and no result is defaulted to `en`.
5. **Given** any SubDL search, **When** the request is built, **Then** the DEV-554 transport rules hold: HTTPS only, the allowlisted host, the API key in the `X-API-Key` header and never in the URI, and no redirects on search.

---

### User Story 3 - A language with no verified SubDL mapping makes no request (Priority: P1)

As a viewer searching subtitles for a language with no verified SubDL mapping, I want SubDL to sit that search out and say so, so that the search is settled rather than failed and no quota or request is spent.

**Why this priority**: The ticket requires zero SubDL requests for a language with no SubDL code, including any prerequisite lookup, and requires a not-a-failure provider state whose reason value this spec names. Patron's Q2 disposition settles the 47 catalog entries with no verified mapping the same way, without code-or-no-code evidence for them.

**Independent Test**: Search for a language with no verified SubDL mapping — an unverified catalog entry such as `de` — and assert zero outbound SubDL requests of any kind, with the provider settled as `ok` / `language_not_offered`, no candidates and quota unknown.

**Acceptance Scenarios**:

1. **Given** a search for a language with no verified SubDL mapping, **When** the SubDL provider is asked, **Then** it makes no outbound request at all — no subtitle search and no prerequisite movie lookup — and returns no candidates.
2. **Given** the same search, **When** the provider outcome is read, **Then** the state is `ok`, the reason is `language_not_offered`, and the quota is unknown.
3. **Given** the same search, **When** the rest of the search runs, **Then** the other providers' rows and the rest of the subtitle surface are unaffected.
4. **Given** a search that carries several eligible identifiers for one movie — for example an IMDb ID, a TMDb ID and a title with year — **When** the search runs for a language with no verified SubDL mapping, **Then** SubDL makes zero outbound HTTP requests of any kind, asserted exactly on the HTTP request log as zero SubDL requests including any prerequisite movie lookup, no later SubDL input is attempted for that movie and language, and SubDL's terminal settlement is the one the provider line shows, with the provider-line reason `language_not_offered`.
5. **Given** a search for a mapped language whose first SubDL response contains no row in that language, **When** the search carries several eligible identifiers, **Then** SubDL's terminal result for that registration ends it: the HTTP request log shows exactly one SubDL subtitle search carrying the expected mapped `languages` code and no other SubDL request, no later SubDL input is attempted, and the provider-line reason is the existing `ok`, while an ordinary empty result from another provider keeps that provider's existing fallback and the title-and-year prerequisite lookup is unchanged. The prerequisite movie lookup is exercised separately on the branch whose input kind needs it; this mapped-empty case is never used as proof of zero SubDL calls.
6. **Given** a working sibling provider is configured, **When** the route returns for either search above, **Then** the sibling provider's matching rows are listed, no SubDL rows appear, SubDL's quota is unknown, and SubDL's provider line carries its terminal reason.
7. **Given** SubDL is disabled or its settings are invalid, or the search has no usable input, **When** such a search runs, **Then** the existing configuration and no-input precedence is unchanged: SubDL settles on its existing unavailable, invalid or no-search-input outcome with zero outbound requests, and the not-offered settlement does not override it.

---

### User Story 4 - The group and the download carry the row's own language (Priority: P2)

As a viewer who downloads a row from a language group, I want the downloaded track to be filed under that row's own language, so that the sidecar name, the track label and the download record all agree with what I picked.

**Why this priority**: The ticket requires the download binding to carry the candidate's own language, and the integration acceptance requires the download from the `pt-BR` group to write `-pt-BR.srt` holding the pt-BR file.

**Independent Test**: Search a movie through the existing search route against the mixed-language SubDL fake, read the `pt-BR` group, download one returned row, and read the written sidecar. The proof requires a known mapped `pt-BR` fake response that returns at least one SubDL row in `pt-BR`, and that returned SubDL row is the row selected and downloaded in the same test flow; a result set that is empty, or that contains only OpenSubtitles rows, does not satisfy this story.

**Acceptance Scenarios**:

1. **Given** the mixed-language SubDL fake is in place and a request with the mapped `pt-BR` `languages` value returns at least one SubDL row in Brazilian Portuguese, **When** the search route is called for `Portuguese (BR)`, **Then** the `pt-BR` group contains only Brazilian Portuguese rows, including that returned SubDL row.
2. **Given** that returned SubDL row is selected in the same test flow, **When** the normal download runs, **Then** it writes the `-pt-BR.srt` sidecar holding that row's subtitle bytes. An empty group, or a group whose only rows come from OpenSubtitles, fails this scenario.
3. **Given** the download completes, **When** the subtitle surface is read, **Then** the track label and the download record name that language, and the write guard still refuses to overwrite or delete an existing file.

---

### User Story 5 - Live before/after proof on the home cluster (Priority: P2)

As the owner, I want a scrubbed live comparison of the same qualifying movie before and after the fix, so that the delivered behaviour is proven on real SubDL data and not only against a fake.

**Why this priority**: The ticket requires the live receipt and the recorded SubDL codes and field values.

**Independent Test**: Run the same `pt-BR` search for one home-library movie on current main and on the fixed delivery build and compare the group's counts by real language.

**Acceptance Scenarios**:

1. **Given** a home-library movie for which SubDL has Brazilian Portuguese results, **When** the `pt-BR` group is read on current main and on the fixed build, **Then** the counts by real language before and after are recorded with credentials scrubbed, from the same qualifying movie on both builds.
2. **Given** the fixed build, **When** the `pt-BR` group is read, **Then** every SubDL row in it is Brazilian Portuguese.
3. **Given** the receipt, **When** it is read, **Then** it cites the SubDL codes and response field values recorded in this spec.
4. **Given** a scrubbed upstream SubDL response captured alongside each actual route run — the before-fix pair captured on current main before the fix is deployed, and the fixed-build pair captured during the after run — **When** each run's route-visible SubDL rows are correlated against that run's own paired upstream rows through the stable provider identifier or another verified one-to-one link, **Then** both runs are counted by `subtitles[].language` through the same canonical decoder, and unresolved raw codes and uncorrelated rows are reported explicitly and are not counted as proven Brazilian Portuguese.

### Edge Cases

- A SubDL result whose language value is blank or whitespace: dropped; no `en` default.
- A SubDL result whose language value is not a language the app supports: dropped.
- A SubDL result in a language other than the searched one, even though a `languages` filter was sent: dropped.
- A candidate language that differs from the searched language only by letter case: kept, matched after case normalization.
- `pt` against `pt-BR` in both directions: never a match, even though both are Portuguese.
- A candidate whose language is an alias the app's language catalog already resolves to a canonical code: it resolves through that catalog, and the ranked result and binding carry the resolved canonical code. No specific alias example is asserted here unless the named recon supplies one.
- A language with no verified SubDL mapping: zero SubDL requests including the prerequisite movie lookup, settled `ok` / `language_not_offered`, no candidates, quota `Unknown`.
- A search carrying several eligible identifiers for one movie: SubDL's terminal result for that registration ends it, so no later SubDL input is attempted, whether the terminal result is the not-offered settlement or a mapped search that produced no row in the searched language.
- A provider whose ordinary result is empty with no terminal SubDL signal: its existing fallback to later inputs is unchanged, and the ticket's one-subtitle-search-per-language budget is proven for SubDL only.
- A disabled or invalidly configured SubDL, or a search with no usable input: the existing outcome and its precedence are unchanged and the not-offered settlement does not override them.
- A catalog language with no verified SubDL mapping whose provider support is undetermined: it sits out under the same settlement, its support is recorded as undetermined and never as provider-unsupported, and a SubDL code is added for it only on live evidence, never by inference.
- A search whose SubDL code exists but whose response carries a different field name or value shape than recorded: the response field and value shape are fixed by the recorded evidence; anything else is a dropped result, not a guess.
- SubDL quota and timeout messages during a search: they do not stop video playback.

## Requirements

### Functional Requirements

- **FR-001**: The system MUST hold exactly one two-way mapping between the app's canonical subtitle language codes and SubDL's language codes, kept beside the SubDL adapter and anchored to the app's supported-language catalog as the canonical authority. SubDL-specific values MUST NOT be added to the app catalog.
- **FR-002**: Every outbound SubDL subtitle search MUST carry a `languages` query value that is the mapped SubDL code for the searched language, and exactly one mapped preference is sent per request. SubDL MUST NOT search unfiltered, MUST NOT send more than one verified code in a request, and MUST process only the first subtitle page of a response — no further page is requested even when the response reports more pages.
- **FR-003**: For a searched language with no verified SubDL mapping, the SubDL provider MUST make zero outbound requests, including any prerequisite movie lookup, and MUST settle with no candidates, quota `Unknown`, state `ok` and reason `language_not_offered`. This settlement is not a failure. It applies both to a confirmed no-code language and to an unverified catalog entry sitting out under Patron's Q2 disposition.
- **FR-003a**: Zero outbound SubDL HTTP requests is distinct from internal dispatch bookkeeping: the search MAY reserve and dispatch internally once, and MUST make no outbound HTTP request of any kind for a language with no verified SubDL mapping. The early settlement applies to the current SubDL registration only when that registration has no candidates and carries the matching explicit outcome entry; the search MUST then settle that registration and make no further SubDL request for that movie and language. The two settlements are pinned: a mapped language whose dispatched search filtered to no candidate in the searched language settles state `ok`, the existing reason `ok` and quota `Unknown` with no candidates; a language with no verified SubDL mapping settles state `ok`, reason `language_not_offered` and quota `Unknown` with no candidates. The existing nonempty success path MUST be preserved unchanged — its explicit `ok` outcome entry, its candidate list and its quota — because the adapter's existing successful path also returns an explicit `ok` outcome entry; an explicit `ok` entry alone MUST NOT end the registration and MUST NOT discard normal successful mapped rows. An ordinary empty result from a provider that reports no terminal result MUST keep that provider's existing fallback to later inputs, and the title-and-year prerequisite lookup MUST stay as it is today. The existing failure outcomes and their precedence, and the existing unavailable, invalid and no-search-input outcomes and their precedence, MUST NOT change.
- **FR-003b**: A search input with zero preferences, with more than one preference, or with a preference that has no verified SubDL mapping MUST settle `ok` / `language_not_offered` with quota `Unknown`, no candidates and zero outbound SubDL HTTP requests, because such an input cannot carry the one verified code a request requires.
- **FR-004**: The reason value `language_not_offered` MUST be declared through the existing closed provider-reason mechanism and MUST be surfaced as the snake-case name `language_not_offered` by the existing outcome-name helper, with no change to any public route, DTO field set or HTTP status code. The terminal result MUST be carried by the provider's existing explicit per-registration outcome entry, which is what the search reads; the computed whole-result outcome and the port record shape MUST stay unchanged.
- **FR-005**: The number of SubDL search requests per movie MUST NOT increase, and the existing identity lookup and the total request budget MUST be preserved. One subtitle search applies to a searched language with a verified mapping, and that search reads only the first subtitle page of the response; no additional page request is permitted even when the response reports more pages. A searched language with no verified SubDL mapping costs zero outbound requests of any kind, including the prerequisite movie lookup. For a route request carrying several identifiers, the one-subtitle-search-per-language budget MUST hold for SubDL: once SubDL has produced its terminal result for that registration, no later SubDL input is attempted.
- **FR-006**: Each SubDL result's language MUST be read from the response field the recorded evidence identifies — `subtitles[].language`, never the display-only `lang` — and MUST be mapped to the app's canonical code. The five verified response tokens are matched case-insensitively as decoder policy over the observed uppercase wire values, so a response carrying a case variant of a verified token is decoded to the same canonical language. A result whose language is blank, unknown or not the searched language MUST be dropped, and the `en` default MUST be removed. The searched canonical language MUST be carried into response conversion so that the comparison is made against the language actually searched.
- **FR-007**: The DEV-554 transport contract MUST be preserved unchanged for both the subtitle search and the prerequisite movie lookup: HTTPS only, the allowlisted host, the API key in the `X-API-Key` header and never in the URI, and no redirects on search. The DEV-554 download rules are preserved as well: the key travels only on the eligible initial request to the validated origin, every redirected or separately hosted archive fetch is credential-free, and captured download URLs are neither logged nor treated as evidence of runtime transport.
- **FR-008**: Ranking MUST be provider-neutral. A candidate MUST be kept only when its own reported language resolves, through the app's supported-language catalog, to the same canonical language as the search. Catalog resolution is what supplies trimming, case handling and the catalog's own configured aliases; the guard then compares the two resolved canonical codes. All other candidates MUST be dropped, whatever the provider.
- **FR-009**: The language match MUST be exact on the resolved canonical codes. A `pt` search MUST NOT accept `pt-BR` candidates and a `pt-BR` search MUST NOT accept `pt` candidates. A candidate whose language is blank, whitespace-only, or does not resolve through the catalog MUST be dropped.
- **FR-010**: The ranked result MUST carry the kept candidate's own canonical language, and the download binding MUST carry that same language. The existing binder MUST NOT be edited: after the FR-008 guard every kept candidate's resolved canonical language equals the search's canonical language, so the ranked result and the binding already carry it. This invariant MUST be verified in the ranked result, the resolved binding and the sidecar flow rather than re-implemented.
- **FR-011**: OpenSubtitles compatibility MUST be preserved: an OpenSubtitles row whose reported string resolves to the searched canonical code MUST be kept with its existing grouping and its existing `languages` request behaviour unchanged; a row that resolves to another canonical code, and a row that fails catalog resolution, MUST be dropped by the provider-neutral guard of FR-008. No alias is created for an OpenSubtitles string, and an illustrative token is not treated as live evidence.
- **FR-012**: The DEV-552 behaviour MUST keep working: groups by language across providers, the provider line and the quota spend line.
- **FR-013**: The DEV-553 behaviour MUST keep working: track labels and the download record.
- **FR-014**: The DEV-501 safeguards MUST keep working: the write guard with no overwrite and no delete, and video playback that continues while quota and timeout messages show.
- **FR-015**: Downloads MUST stay viewer-selected and MUST never be automatic.
- **FR-016**: The SubDL fake response bodies MUST be replaced with the recorded, sanitized shape, and the three existing body files are storage labels only: which body a request receives MUST be decided by the controlled title identity and the `languages` value on the IMDb, TMDb and SD-ID branches, and a title's recorded rows MAY be reused across that title's identifier paths. The recorded About Time unfiltered capture is the shared body for an omitted `languages` value; the recorded About Time Brazilian Portuguese capture is the filtered About Time body; the recorded Parasite Korean capture is the separate Korean positive control. No cross-title graft is permitted. A fake request that carries a mapped `languages` value MUST return only that language, including a same-capture subset of that language's rows; where the captured title has no row in the requested language, the fake MAY return an empty response of the recorded shape, and request-value coverage MUST NOT depend on a positive result. A fake request with no `languages` value MUST return the mixed-language body, so that dropping the parameter shows up as a test failure. The mixed body MUST be selected at the HTTP boundary by the omission of `languages`, and the missing-filter regression MUST fail on request verification even if the adapter or the handler would otherwise remove wrong-language rows. The staged inputs MUST be re-checked for credential-shaped fields and non-placeholder credential values, the executable bodies MUST be scrub-checked before promotion, and captured download URLs MUST stay scrubbed and unlogged. Test identities and the download stubs MUST match the recorded selected `n_id` and the local subtitle bytes.
- **FR-017**: With the mixed-language fake in place and a known mapped `pt-BR` fake response that returns at least one SubDL row in Brazilian Portuguese, the existing search route MUST return only Brazilian Portuguese results in the `pt-BR` group, and a download of that returned SubDL row, selected and downloaded through the same test flow, MUST write the `-pt-BR.srt` sidecar holding the pt-BR file. An empty result set, or one containing only OpenSubtitles rows, MUST NOT satisfy this requirement.
- **FR-018**: The delivery MUST include a scrubbed live before/after receipt on a home-cluster library movie for which SubDL has Brazilian Portuguese results, taken on the same qualifying movie on both builds. Each actual route run MUST be paired with its own scrubbed upstream SubDL response: the before-fix pair is captured on current main before the fix is deployed, and the fixed-build pair is captured during the after run. Each route run's visible SubDL rows MUST then be correlated against its own paired upstream rows through the stable provider identifier or another verified one-to-one link, and both runs MUST be counted by `subtitles[].language` through the same canonical decoder. The receipt MUST record the `pt-BR` group's counts by real language before the fix on current main and after it, MUST show every SubDL row in the group as Brazilian Portuguese after the fix, MUST report unresolved raw codes and uncorrelated rows explicitly so that they cannot count as proven Brazilian Portuguese, and MUST cite the SubDL codes and response field values recorded in this spec. The receipt stays scrubbed.
- **FR-019**: Implementation MUST stay inside the approved file scope: the SubDL adapter for request mapping, the no-request early exit, result conversion and the explicit per-registration outcome it reports; the search handler for ranking and for honouring that terminal outcome for the current registration, stopping before any later reservation or dispatch; the app language catalog as read-only canonical authority; the `language_not_offered` reason declaration as the only authorized production edit outside the two named files; and the acceptance-required test and fixture wiring plus the existing SubDL fake bodies. The carrier MUST be the existing explicit outcome collection on the search result, leaving the computed whole-result outcome and the port record shape unchanged, and the existing last-reason observation MUST be reused rather than adding adapter logging. The first internal reservation and timeout before the first dispatch are retained; no additional pre-reservation mechanism is introduced and no-input precedence is unchanged. The OpenSubtitles provider, the sidecar store, the download command handler and the existing binder are regression-only or untouched surfaces and MUST NOT be edited.
- **FR-020**: No dependency, new project or layer, database schema, public route, DTO field set, HTTP status code, `Features:LocalPlay`, secret-handling or process-execution change is permitted.
- **FR-021**: The mapping table, the request case sensitivity, the response language field and its values, and Brazilian Portuguese availability MUST come from the recorded live SubDL v2 evidence in this spec's Evidence record. They MUST NOT be settled from documentation, from the current English fixtures, or by inference. Only the five recorded mappings may be sent; the 47 catalog entries with no verified mapping sit out under FR-003 with provider support recorded as undetermined, and a code is added for any of them only on live evidence. The staged fixture inputs are the only replacement-body sources, and owner controls that are not staged are historical evidence available to cite and are not loaded at Build.
- **FR-022**: The recorded evidence shows SubDL has a Brazilian Portuguese code, `BR_PT`, so the zero-request rule of FR-003 does not apply to `pt-BR` and the contingency is resolved. The positive `pt-BR` adapter, route-to-sidecar and live-receipt acceptance examples stand as written.

### Key Entities

- **App subtitle language**: a canonical code from the app's supported-language catalog, with its English and native names. `pt-BR` and `pt` are distinct languages.
- **SubDL language code**: the code SubDL accepts in the `languages` query value for an app language. One app language maps to at most one SubDL code; a language with no verified SubDL mapping is settled as not offered with zero requests, and its provider support is undetermined.
- **SubDL result language value**: the value the recorded response field carries for one result. It is mapped back to an app language; blank, unknown and other-language values are dropped.
- **Subtitle candidate**: a provider result with its own reported language, which ranking resolves and the download binding carries.
- **Provider outcome**: the provider's settled state, reason and quota for one search, carried by the explicit per-registration outcome entry the search result already exposes. The not-offered settlement is state `ok` with reason `language_not_offered`, no candidates and quota `Unknown`; a mapped search that produced no row in the searched language is a terminal `ok` for that registration carrying the existing reason `ok` and quota `Unknown`. A mapped nonempty search keeps the existing explicit `ok` entry, its candidate list and its quota. The computed whole-result outcome is derived from candidate count and is unchanged.

## Success Criteria

### Measurable Outcomes

- **SC-001**: For a provider response mixing Brazilian Portuguese, Korean and English candidates, a `Portuguese (BR)` search returns only the Brazilian Portuguese candidates; the same holds for a wrong-language OpenSubtitles candidate; blank and unknown-language candidates are dropped; `pt` and `pt-BR` never match each other in either direction; and a case-differing candidate is kept.
- **SC-002**: Every outbound SubDL subtitle search for a language with a verified mapping carries `languages` with exactly that mapped code, verified for all five pairs `pt-BR → BR_PT`, `pt → PT`, `en → EN`, `es → ES` and `ko → KO`, with one code per request; a request inspection shows the parameter is never omitted; only the first subtitle page of a response is processed and no further page is requested even when the response reports more pages; the per-movie, per-language SubDL request count, the existing identity lookup and the total request budget are unchanged; a route request carrying several identifiers still costs one SubDL subtitle search for that language; a language with no verified SubDL mapping costs zero outbound requests of any kind; and a search input with zero preferences, several preferences or an unmapped preference costs zero outbound SubDL requests.
- **SC-003**: A search for a language with no verified SubDL mapping produces zero outbound SubDL HTTP requests of any kind, including any prerequisite lookup, and settles as `ok` / `language_not_offered` with no candidates and quota `Unknown`, carried by the provider's explicit per-registration outcome entry with the computed whole-result outcome unchanged. The mapped-empty case settles as state `ok`, the existing reason `ok` and quota `Unknown` with no candidates, and it is a settled-end case and never a zero-call case: after a dispatched SubDL search that yields no row in the searched language, no later SubDL input is attempted for that movie and language, an ordinary empty result from another provider keeps that provider's existing fallback, and the title-and-year prerequisite lookup is unchanged. The early settlement applies only where the current SubDL registration has no candidates: a mapped nonempty result keeps the existing explicit `ok` entry, its candidate list and its quota, and no normal successful mapped row is discarded. Existing failure outcomes and other-provider fallback behaviour are unchanged. At route level with a working sibling provider, the sibling provider's matching rows are listed, no SubDL rows appear, SubDL's quota is unknown and its provider line carries the terminal reason. Disabled, invalid and no-input precedence is unchanged.
- **SC-004**: The API key never appears in a request URI for either the subtitle search or the prerequisite movie lookup; every SubDL search and lookup is HTTPS to an allowlisted host; no search follows a redirect; the DEV-554 download rules hold, with the key only on the eligible initial request to the validated origin and every redirected or separately hosted archive fetch credential-free; and captured download URLs are neither logged nor used as evidence of runtime transport.
- **SC-005**: Against the replaced fakes, a request with a mapped `languages` value returns only that language and a request without one returns the recorded About Time mixed body, selected at the HTTP boundary by the omission of `languages`; the missing-filter regression fails on request verification even when the adapter or handler would remove wrong-language rows. Body selection is decided by the controlled title identity and the `languages` value on the IMDb, TMDb and SD-ID branches rather than by filename; the About Time unfiltered capture, the About Time Brazilian Portuguese capture and the Parasite Korean capture stay separate, with no cross-title graft; a same-capture subset serves a filtered request for a language present in that capture, an empty response of the recorded shape serves a language absent from it, and the staged inputs and the executable bodies pass the credential scrub check.
- **SC-006**: Through the existing search route with the mixed-language fake, a known mapped `pt-BR` fake response returns at least one SubDL row in Brazilian Portuguese, the `pt-BR` group contains only Brazilian Portuguese rows, and downloading that returned SubDL row in the same test flow writes `-pt-BR.srt` holding that row's subtitle bytes; an empty or OpenSubtitles-only result set does not satisfy this outcome.
- **SC-007**: The kept candidate's own canonical language appears in the ranked result and in the download binding, and the sidecar, track label and download record agree with it. The existing binder is unchanged; the invariant is proven in the ranked result, the resolved binding and the actual download and sidecar flow.
- **SC-008**: OpenSubtitles compatibility is preserved as FR-011 states: a row whose reported string resolves to the searched canonical code keeps its existing grouping and request behaviour, while a row resolving to another canonical code and a row failing catalog resolution are dropped by the provider-neutral guard of FR-008, with no alias created for an OpenSubtitles string. The cross-provider language groups, the provider line and quota spend line, the track labels and download record, the no-overwrite and no-delete write guard, viewer-selected downloads, and video playback during quota and timeout messages all behave as they do today.
- **SC-009**: The scrubbed live receipt records the `pt-BR` group's counts by real language on current main and on the fixed build for the same qualifying home-library movie, shows every SubDL row in that group as Brazilian Portuguese after the fix, cites the codes and field values recorded in this spec, pairs each actual route run with its own scrubbed upstream response, correlates each run's route-visible SubDL rows against its own paired upstream rows through the stable provider identifier or another verified one-to-one link, counts both runs by `subtitles[].language` through the same canonical decoder, and reports unresolved raw codes and uncorrelated rows explicitly so that they cannot count as proven Brazilian Portuguese.
- **SC-010**: The applicable size-M .NET pipeline is green on the delivery diff: the three changed-scope static gates, the property suite for the exact-language invariant, mutation for eligible changed production C#, the vulnerable-package scan, format verification and the full test suite, with each script disposition reported exactly as the script reports it.

## Assumptions

- No assumptions are recorded. The four Patron rulings in `CONCLUSIONS.md` (Q1–Q4) settle the evidence requirement, the not-offered reason value and state, the file and task boundary with the fixture handoff, and the delivery closing bar. Patron's 2026-12-08 Q2 disposition settles the 47 unverified catalog entries.
- The evidence-dependent facts are recorded, not assumed: the SubDL code for each verified app language, request case insensitivity, the response language field and its uppercase values, Brazilian Portuguese availability, and the sanitized real response bodies staged as fixture inputs. See Evidence record.
- `ASSUMPTIONS.md` is not created for this feature.

## Evidence record — live SubDL v2 (RECORDED 2026-12-08)

Status: **recorded**. The owner supplied the scrubbed live SubDL v2 filtered and unfiltered probes on 2026-12-08. Source: owner evidence bundle `evidence-2026-12-08` — `EVIDENCE.md` (DEV-594 section) and the sanitized bodies in its `subdl/` directory. The Q1 closure and the Patron Q2 disposition are recorded in `specs/DEV-594/CONCLUSIONS.md`.

### Verified mappings (five catalog entries)

| Canonical app language | Verified SubDL request code | Response `subtitles[].language` | Positive control (owner body; staged or evidence citation) |
| --- | --- | --- | --- |
| `pt-BR` | `BR_PT` | `BR_PT` | About Time, 3 rows in `sd_imdb_lang_BR_PT.json` |
| `pt` | `PT` | `PT` | Parasite, 4 rows in `sd_parasite_lang_pt.json` |
| `en` | `EN` | `EN` | About Time, 10 rows on page 1 in `sd_imdb_lang_en.json` |
| `es` | `ES` | `ES` | About Time, 2 rows in `sd_imdb_lang_es.json` |
| `ko` | `KO` | `KO` | Parasite, 1 row in `sd_parasite_lang_ko.json` |

- Decode the uppercase code from `subtitles[].language`. The separate `lang` field is display text with inconsistent spelling and casing, for example `Brazillian Portuguese` and `brazillian-portuguese`, and MUST NOT be used for matching.
- The five verified response tokens are matched case-insensitively as decoder policy; uppercase is the observed wire format, not the matching rule.
- Staged positive controls are `sd_imdb_lang_BR_PT.json`, `sd_imdb_nolang.json` and `sd_parasite_lang_ko.json` under `specs/DEV-594/fixtures/subdl/`. The controls `sd_parasite_lang_pt.json`, `sd_imdb_lang_en.json` and `sd_imdb_lang_es.json` are not staged: they remain historical evidence from the owner bundle `evidence-2026-12-08`, available to cite and not loaded at Build.
- Requests accepted case variants for the five verified mappings: the Brazilian Portuguese aliases `pt-BR` and `pt_BR` resolve to `BR_PT`, and the European Portuguese aliases `pt-PT` and `PT_PT` resolve to `PT`.
- About Time yielded empty results for `pt` and `ko`; the Parasite positives confirm those codes work. An empty list means "no subtitles in that language", never "code unsupported".
- Unrecognized filters `KR`, `xx` and `ZZ` returned HTTP 200 with `status: true` and mixed languages for Parasite, so an unknown code is silently ignored rather than rejected. The `en,BR_PT` probe returned only English on page 1 and leaves multi-code behaviour unresolved. Send exactly one verified code per request and retain both the adapter rejection and the provider-neutral exact-language guard.

### Request and response facts

| Question | Recorded answer |
|----------|-----------------|
| Which response field carries a result's language | `subtitles[].language` |
| What its values look like | Uppercase SubDL codes: `EN`, `BR_PT`, `PT`, `ES`, `KO` among others such as `AR`, `FA`, `IT`, `JA`, `ML`, `SQ`, `TA` and `TH` |
| Which field is display-only | `subtitles[].lang`, mixed spelling and casing; never used for matching |
| Whether SubDL has a Brazilian Portuguese code | Yes — `BR_PT` |
| Request case sensitivity for `languages` | Case-insensitive for the five verified mappings |
| Behaviour of an unknown request code | HTTP 200 with `status: true`; the filter is silently ignored and mixed languages are returned |
| Behaviour of a multi-code request | Unresolved; one verified code per request is required |
| Response shape | Top-level `status`, `results`, `subtitles`, `totalPages`, `currentPage`; 10 rows per page by default |

### Accepted SubDL code per app language (52 catalog entries)

| # | App code | English name | SubDL code | Case-sensitive request | Evidence source |
|---|----------|--------------|------------|------------------------|-----------------|
| 1 | `pt-BR` | Portuguese (BR) | `BR_PT` | No — case-insensitive | Owner live probe 2026-12-08 (`EVIDENCE.md`, DEV-594 section) |
| 2 | `pt` | Portuguese | `PT` | No — case-insensitive | Owner live probe 2026-12-08 (`EVIDENCE.md`, DEV-594 section) |
| 3 | `en` | English | `EN` | No — case-insensitive | Owner live probe 2026-12-08 (`EVIDENCE.md`, DEV-594 section) |
| 4 | `es` | Spanish | `ES` | No — case-insensitive | Owner live probe 2026-12-08 (`EVIDENCE.md`, DEV-594 section) |
| 5 | `sq` | Albanian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 6 | `de` | German | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 7 | `ar` | Arabic | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 8 | `hy` | Armenian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 9 | `eu` | Basque | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 10 | `be` | Belarusian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 11 | `bn` | Bengali | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 12 | `bs` | Bosnian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 13 | `bg` | Bulgarian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 14 | `ca` | Catalan | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 15 | `zh` | Chinese | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 16 | `ko` | Korean | `KO` | No — case-insensitive | Owner live probe 2026-12-08 (`EVIDENCE.md`, DEV-594 section) |
| 17 | `hr` | Croatian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 18 | `cs` | Czech | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 19 | `da` | Danish | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 20 | `sk` | Slovak | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 21 | `sl` | Slovenian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 22 | `sr` | Serbian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 23 | `nl` | Dutch | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 24 | `et` | Estonian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 25 | `fi` | Finnish | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 26 | `fr` | French | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 27 | `gl` | Galician | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 28 | `ka` | Georgian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 29 | `el` | Greek | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 30 | `he` | Hebrew | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 31 | `hi` | Hindi | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 32 | `hu` | Hungarian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 33 | `is` | Icelandic | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 34 | `id` | Indonesian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 35 | `it` | Italian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 36 | `ja` | Japanese | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 37 | `lv` | Latvian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 38 | `lt` | Lithuanian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 39 | `mk` | Macedonian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 40 | `ms` | Malay | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 41 | `no` | Norwegian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 42 | `fa` | Persian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 43 | `pl` | Polish | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 44 | `ro` | Romanian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 45 | `ru` | Russian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 46 | `sv` | Swedish | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 47 | `th` | Thai | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 48 | `tr` | Turkish | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 49 | `uk` | Ukrainian | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 50 | `ur` | Urdu | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 51 | `vi` | Vietnamese | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |
| 52 | `cy` | Welsh | `UNVERIFIED — sits out` | n/a — no code entered | None; sits out under the Patron Q2 disposition (2026-12-08) |

The app-code column is the app's supported-language catalog as it exists today (`src/LamuFlix.Core/Features/Subtitles/SupportedSubtitleLanguages.cs:9–60`); the catalog is the canonical authority and is not edited by this feature.

The `SubDL code` column carries a recorded code only for the five verified entries. An `UNVERIFIED — sits out` row authorises the zero-request rule of FR-003 for that language and records its provider support as undetermined, never as provider-unsupported; no code is entered for it, and a code is added later only on live evidence, never by inference (Patron Q2 disposition, 2026-12-08, in `CONCLUSIONS.md`).

### Sanitized fixture inputs (staged under `specs/DEV-594/fixtures/subdl/`, Q3)

The three inputs are copied unmodified from the owner evidence bundle `evidence-2026-12-08` (`subdl/` directory), under their original filenames, and were verified to parse as JSON and to carry no credentials — the download URLs hold `api_key=<redacted>`.

| Staged file | Owner source basename | Recorded content |
| --- | --- | --- |
| `specs/DEV-594/fixtures/subdl/sd_imdb_lang_BR_PT.json` | `sd_imdb_lang_BR_PT.json` (owner bundle `evidence-2026-12-08`, `subdl/`) | About Time (`tt2194499`), filtered `languages=BR_PT`: 3 rows, every `language` is `BR_PT`; `totalPages` 1; `n_id` values `nhIYTuZnXf`, `lmd7D35BpA`, `suetHlqFN6` |
| `specs/DEV-594/fixtures/subdl/sd_imdb_nolang.json` | `sd_imdb_nolang.json` (owner bundle `evidence-2026-12-08`, `subdl/`) | About Time (`tt2194499`), unfiltered: 10 rows on `currentPage` 1 of `totalPages` 11, mixing `BR_PT` (1 row, `n_id` `nhIYTuZnXf`), `EN` (4 rows) and five other codes (`IT`, `FA`, `ML`, `JA`, `SQ`); no Korean row |
| `specs/DEV-594/fixtures/subdl/sd_parasite_lang_ko.json` | `sd_parasite_lang_ko.json` (owner bundle `evidence-2026-12-08`, `subdl/`) | Parasite (`tt6751668`), filtered `languages=ko`: 1 row, `language` is `KO`, `n_id` `PRFGDeZcNs` |

The About Time and Parasite captures stay separate: the About Time unfiltered capture is the shared body for an omitted `languages` value, the About Time `BR_PT` capture is the filtered About Time body, and the Parasite `KO` capture is the separate Korean positive control. No Korean row is grafted onto About Time and no About Time row onto Parasite. The three staged files are storage sources; which body a request receives is decided by the controlled title identity and the `languages` value on the IMDb, TMDb and SD-ID branches, and a title's recorded rows may be reused across that title's identifier paths. The About Time mixed capture carries `BR_PT`, `EN` and five other codes but no Korean row, so a Korean request against that title uses an empty response of the recorded shape, and request-value coverage does not depend on a positive result. Only the first subtitle page is read; the unfiltered capture reports eleven pages.

Provenance: the owner `EVIDENCE.md` (DEV-594 section) of bundle `evidence-2026-12-08` and its `subdl/` directory, 2026-12-08. SHA-256 of the staged copies, identical to their sources: `sd_imdb_lang_BR_PT.json` `e59e1216c392c4bd1f36b4a8194bfb1ab3aed92fa6303b7eff9cd2a185782b1d`; `sd_imdb_nolang.json` `7b6ff1fdc4bdb8e8e4b9955790ea9d3d3ac76b8bd422ac11c9c12005f8b652ff`; `sd_parasite_lang_ko.json` `4b9574a67569b8ae75a56f87765f29a6d6d26ef83e35807932dd735657b547c1`.

Build uses the recorded response shape to supply the mixed body when `languages` is omitted and only the mapped language when it is supplied, with an empty response of the recorded shape where the captured title has no row in the requested language. The executable test fakes and WireMock matching rules are applied only after Gate 1 in Build (Q3); the staged inputs and the promoted executable bodies are scrub-checked for credential-shaped fields and non-placeholder credential values, and captured download URLs stay scrubbed and unlogged. Test identities and the download stubs are aligned to the recorded selected `n_id` and the local subtitle bytes.

## Out of Scope

- Any new dependency, project, layer, database schema, public route, DTO field set or HTTP status code.
- `Features:LocalPlay`, secret handling and process execution.
- Editing the OpenSubtitles provider, the sidecar store or the download command handler; they are regression surfaces only.
- Any inferred or documentation-derived SubDL mapping.
- Rewriting the positive `pt-BR` acceptance examples; the recorded `BR_PT` code resolves the FR-022 contingency, so those examples stand.
