# Feature Specification: SubDL language filtering — one evidence-backed mapping, filtered searches, exact-language results

**Feature Branch**: `feature/594-spec`

**Created**: 2026-12-08

**Status**: Draft — evidence hold (live SubDL v2 evidence pending; Gate 1 closed)

**Input**: DEV-594 ticket (Scope, Acceptance, named file boundaries and SubDL language rules transcribed in `recon-DEV-594:32–104`) and the settled rulings in `specs/DEV-594/brief.md` and `specs/DEV-594/CONCLUSIONS.md` (Q1–Q4).

## What the User Will See

- **Where**: The subtitle search surface for a movie — the CC panel's **Find more subtitles** results and the provider line under the results, in the browser player and through the existing subtitle search route.
- **What the user sees or does**:
  - Every language group in the results contains only rows that are really in that language. A `Portuguese (BR)` group no longer shows English, Korean or European Portuguese rows from any provider.
  - A language the SubDL provider does not offer shows SubDL settled as not offered — state `ok`, reason `language_not_offered` — with no SubDL rows, while the other providers' rows in that group are unaffected. Nothing fails and no error is shown.
  - Downloading a row from a language group writes the sidecar for that row's own language, so a `Portuguese (BR)` download lands as `-pt-BR.srt`.
  - Everything else in the subtitle surface is unchanged: OpenSubtitles results and their grouping, the language groups across providers, the provider line and the quota spend line, the track labels and the download record, the write guard, and video playback while quota and timeout messages show.
- **What it needs to show up**: The default Compose stack with subtitle acquisition configured (a usable SubDL key for SubDL rows; OpenSubtitles unchanged), at least one library movie, and the live SubDL v2 evidence recorded in this spec before Gate 1. The live before/after receipt is taken on a home-cluster library movie for which SubDL has Brazilian Portuguese results.

### Smoke Test

- **SMOKE-001**: **Given** a movie is playing and the CC panel's **Find more subtitles** results are shown for `Portuguese (BR)`, **When** the viewer reads the `Portuguese (BR)` group, **Then** every row in it is Brazilian Portuguese — no English, Korean or European Portuguese row appears from SubDL or from any other provider — and the other language groups still show their own rows.
- **SMOKE-002**: **Given** results are shown for a language SubDL has a confirmed no-code verdict for, **When** the viewer reads the existing provider line, **Then** SubDL's existing provider state and reason carry the not-offered settlement — state `ok`, reason `language_not_offered` — with no SubDL rows, and the other providers' rows for that language are still listed. This ticket is `ui:none`: the settlement is carried by the existing provider state and reason mechanism, and no new UI rendering or copy is promised.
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

### User Story 3 - A language SubDL does not offer makes no request (Priority: P1)

As a viewer searching subtitles for a language SubDL does not offer, I want SubDL to sit that search out and say so, so that the search is settled rather than failed and no quota or request is spent.

**Why this priority**: The ticket requires zero SubDL requests for a language with no SubDL code, including any prerequisite lookup, and requires a not-a-failure provider state whose reason value this spec names.

**Independent Test**: Search for a language the evidence record gives a confirmed no-code verdict for and assert zero outbound SubDL requests of any kind, with the provider settled as `ok` / `language_not_offered`, no candidates and quota unknown.

**Acceptance Scenarios**:

1. **Given** a search for a language with a confirmed no-code verdict, **When** the SubDL provider is asked, **Then** it makes no outbound request at all — no subtitle search and no prerequisite movie lookup — and returns no candidates.
2. **Given** the same search, **When** the provider outcome is read, **Then** the state is `ok`, the reason is `language_not_offered`, and the quota is unknown.
3. **Given** the same search, **When** the rest of the search runs, **Then** the other providers' rows and the rest of the subtitle surface are unaffected.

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

**Why this priority**: The ticket requires the live receipt and the recorded SubDL codes and field values; it is also the evidence that closes the Gate 1 hold.

**Independent Test**: Run the same `pt-BR` search for one home-library movie on current main and on the fixed delivery build and compare the group's counts by real language.

**Acceptance Scenarios**:

1. **Given** a home-library movie for which SubDL has Brazilian Portuguese results, **When** the `pt-BR` group is read on current main and on the fixed build, **Then** the counts by real language before and after are recorded with credentials scrubbed.
2. **Given** the fixed build, **When** the `pt-BR` group is read, **Then** every SubDL row in it is Brazilian Portuguese.
3. **Given** the receipt, **When** it is read, **Then** it cites the SubDL codes and response field values recorded in this spec.

### Edge Cases

- A SubDL result whose language value is blank or whitespace: dropped; no `en` default.
- A SubDL result whose language value is not a language the app supports: dropped.
- A SubDL result in a language other than the searched one, even though a `languages` filter was sent: dropped.
- A candidate language that differs from the searched language only by letter case: kept, matched after case normalization.
- `pt` against `pt-BR` in both directions: never a match, even though both are Portuguese.
- A candidate whose language is an alias the app's language catalog already resolves to a canonical code: it resolves through that catalog, and the ranked result and binding carry the resolved canonical code. No specific alias example is asserted here unless the named recon supplies one.
- A language the evidence record gives a confirmed no-code verdict for: zero SubDL requests, settled `ok` / `language_not_offered`, quota unknown.
- A language whose SubDL code is still pending evidence: it is not treated as unmapped. Pending evidence is never proof that a language is unsupported, and no inferred absence ships.
- A search whose SubDL code exists but whose response carries a different field name or value shape than recorded: the response field and value shape are fixed by the recorded evidence; anything else is a dropped result, not a guess.
- SubDL quota and timeout messages during a search: they do not stop video playback.

## Requirements

### Functional Requirements

- **FR-001**: The system MUST hold exactly one two-way mapping between the app's canonical subtitle language codes and SubDL's language codes, kept beside the SubDL adapter and anchored to the app's supported-language catalog as the canonical authority. SubDL-specific values MUST NOT be added to the app catalog.
- **FR-002**: Every outbound SubDL subtitle search MUST carry a `languages` query value that is the mapped SubDL code for the searched language. SubDL MUST NOT search unfiltered.
- **FR-003**: For a searched language the evidence record gives a confirmed no-code verdict for, the SubDL provider MUST make zero outbound requests, including any prerequisite movie lookup, and MUST settle with no candidates, quota unknown, state `ok` and reason `language_not_offered`. This settlement is not a failure.
- **FR-004**: The reason value `language_not_offered` MUST be declared through the existing closed provider-reason mechanism and its existing snake-case naming, with no change to any public route, DTO field set or HTTP status code.
- **FR-005**: The number of SubDL search requests per movie MUST NOT increase, and the existing identity lookup and the total request budget MUST be preserved. One subtitle search applies to a searched language with a verified mapping; a searched language with a confirmed no-code verdict costs zero outbound requests of any kind, including the prerequisite movie lookup.
- **FR-006**: Each SubDL result's language MUST be read from the response field the recorded evidence identifies and MUST be mapped to the app's canonical code. A result whose language is blank, unknown or not the searched language MUST be dropped, and the `en` default MUST be removed.
- **FR-007**: The DEV-554 transport contract MUST be preserved unchanged: HTTPS only, the allowlisted host, the API key in the `X-API-Key` header and never in the URI, and no redirects on search.
- **FR-008**: Ranking MUST be provider-neutral. A candidate MUST be kept only when its own reported language resolves, through the app's supported-language catalog, to the same canonical language as the search. All other candidates MUST be dropped, whatever the provider.
- **FR-009**: The language match MUST be exact after case normalization. A `pt` search MUST NOT accept `pt-BR` candidates and a `pt-BR` search MUST NOT accept `pt` candidates. A candidate with a blank or unknown language MUST be dropped.
- **FR-010**: The ranked result MUST carry the kept candidate's own canonical language, and the download binding MUST carry that same language.
- **FR-011**: OpenSubtitles compatibility MUST be preserved: correctly matching OpenSubtitles rows and its existing grouping, including its existing `languages` request behaviour, MUST be unchanged, while wrong-language rows are deliberately dropped by the provider-neutral guard of FR-008.
- **FR-012**: The DEV-552 behaviour MUST keep working: groups by language across providers, the provider line and the quota spend line.
- **FR-013**: The DEV-553 behaviour MUST keep working: track labels and the download record.
- **FR-014**: The DEV-501 safeguards MUST keep working: the write guard with no overwrite and no delete, and video playback that continues while quota and timeout messages show.
- **FR-015**: Downloads MUST stay viewer-selected and MUST never be automatic.
- **FR-016**: The SubDL fake response bodies MUST be replaced with the recorded, sanitized shape. A fake request that carries a mapped `languages` value MUST return only that language; a fake request with no `languages` value MUST return a mixed-language body, so that dropping the parameter shows up as a test failure. The mixed body MUST be selected at the HTTP boundary by the omission of `languages`, and the missing-filter regression MUST fail on request verification even if the adapter or the handler would otherwise remove wrong-language rows.
- **FR-017**: With the mixed-language fake in place and a known mapped `pt-BR` fake response that returns at least one SubDL row in Brazilian Portuguese, the existing search route MUST return only Brazilian Portuguese results in the `pt-BR` group, and a download of that returned SubDL row, selected and downloaded through the same test flow, MUST write the `-pt-BR.srt` sidecar holding the pt-BR file. An empty result set, or one containing only OpenSubtitles rows, MUST NOT satisfy this requirement.
- **FR-018**: The delivery MUST include a scrubbed live before/after receipt on a home-cluster library movie for which SubDL has Brazilian Portuguese results: the `pt-BR` group's counts by real language before the fix on current main and after it, every SubDL row in the group being Brazilian Portuguese after the fix, and the SubDL codes and response field values recorded in this spec.
- **FR-019**: Implementation MUST stay inside the approved file scope: the SubDL adapter for request mapping, the no-request early exit and result conversion; the search handler for ranking and binding; the app language catalog as read-only canonical authority; the `language_not_offered` reason declaration as the only authorized production edit outside the two named files; and the acceptance-required test and fixture wiring plus the existing SubDL fake bodies. The OpenSubtitles provider, the sidecar store and the download command handler are regression-only surfaces and MUST NOT be edited.
- **FR-020**: No dependency, new project or layer, database schema, public route, DTO field set, HTTP status code, `Features:LocalPlay`, secret-handling or process-execution change is permitted.
- **FR-021**: The mapping table, the request case sensitivity, the response language field and its values, and Brazilian Portuguese availability MUST come from the recorded live SubDL v2 evidence. They MUST NOT be settled from documentation, from the current English fixtures, or by inference. A language whose code is still pending MUST NOT be treated as unmapped.
- **FR-022**: If the recorded evidence shows SubDL has no Brazilian Portuguese code, the zero-request rule of FR-003 applies to `pt-BR`, and the spec MUST return to Patron before completion, because the positive `pt-BR` adapter, integration and live-receipt acceptance examples would then need an owner decision. Until that decision, all acceptance text MUST be preserved as written.

### Key Entities

- **App subtitle language**: a canonical code from the app's supported-language catalog, with its English and native names. `pt-BR` and `pt` are distinct languages.
- **SubDL language code**: the code SubDL accepts in the `languages` query value for an app language. One app language maps to at most one SubDL code; a language with no SubDL code is not offered.
- **SubDL result language value**: the value the recorded response field carries for one result. It is mapped back to an app language; blank, unknown and other-language values are dropped.
- **Subtitle candidate**: a provider result with its own reported language, which ranking resolves and the download binding carries.
- **Provider outcome**: the provider's settled state, reason and quota for one search. The not-offered settlement is state `ok` with reason `language_not_offered` and unknown quota.

## Success Criteria

### Measurable Outcomes

- **SC-001**: For a provider response mixing Brazilian Portuguese, Korean and English candidates, a `Portuguese (BR)` search returns only the Brazilian Portuguese candidates; the same holds for a wrong-language OpenSubtitles candidate; blank and unknown-language candidates are dropped; `pt` and `pt-BR` never match each other in either direction; and a case-differing candidate is kept.
- **SC-002**: Every outbound SubDL subtitle search for a language with a verified mapping carries `languages` with exactly that mapped code, for `pt-BR`, `en` and `ko` among the others; a request inspection shows the parameter is never omitted; the per-movie, per-language SubDL request count, the existing identity lookup and the total request budget are unchanged; and a confirmed no-code language costs zero outbound requests of any kind.
- **SC-003**: A search for a language with a confirmed no-code verdict produces zero outbound SubDL requests of any kind, including any prerequisite lookup, and settles as `ok` / `language_not_offered` with no candidates and unknown quota.
- **SC-004**: The API key never appears in a request URI; every SubDL search is HTTPS to an allowlisted host; and no search follows a redirect.
- **SC-005**: Against the replaced fakes, a request with a mapped `languages` value returns only that language and a request without one returns a mixed-language body, selected at the HTTP boundary by the omission of `languages`; the missing-filter regression fails on request verification even when the adapter or handler would remove wrong-language rows.
- **SC-006**: Through the existing search route with the mixed-language fake, a known mapped `pt-BR` fake response returns at least one SubDL row in Brazilian Portuguese, the `pt-BR` group contains only Brazilian Portuguese rows, and downloading that returned SubDL row in the same test flow writes `-pt-BR.srt` holding that row's subtitle bytes; an empty or OpenSubtitles-only result set does not satisfy this outcome.
- **SC-007**: The kept candidate's own canonical language appears in the ranked result and in the download binding, and the sidecar, track label and download record agree with it.
- **SC-008**: OpenSubtitles results and grouping, the cross-provider language groups, the provider line and quota spend line, the track labels and download record, the no-overwrite and no-delete write guard, viewer-selected downloads, and video playback during quota and timeout messages all behave as they do today.
- **SC-009**: The scrubbed live receipt records the `pt-BR` group's counts by real language on current main and on the fixed build for the same qualifying home-library movie, shows every SubDL row in that group as Brazilian Portuguese after the fix, and cites the codes and field values recorded in this spec.
- **SC-010**: The applicable size-M .NET pipeline is green on the delivery diff: the three changed-scope static gates, the property suite for the exact-language invariant, mutation for eligible changed production C#, the vulnerable-package scan, format verification and the full test suite, with each script disposition reported exactly as the script reports it.

## Assumptions

- No assumptions are recorded. The four Patron rulings in `CONCLUSIONS.md` (Q1–Q4) settle the evidence hold, the not-offered reason value and state, the file and task boundary with the fixture handoff, and the delivery closing bar.
- The evidence-dependent facts are pending, not assumed: the SubDL code for each app language, request case sensitivity, the response language field and its value shape, Brazilian Portuguese availability, and the sanitized real response bodies. They are recorded as pending in the evidence record below.
- `ASSUMPTIONS.md` is not created for this feature.

## Evidence record — live SubDL v2 (PENDING)

Status: **pending**. No scrubbed live SubDL v2 evidence exists in the worktree or the authorized notes, and none is available to seats (`recon-DEV-594:106–108`). Every entry below stays explicitly pending until the owner supplies scrubbed with-and-without-`languages` response bodies through the Conductor. Documentation, the current English fixtures and inference MUST NOT be used to settle any entry (FR-021).

Required from the evidence, per `recon-DEV-594:49–58`:

1. One real SubDL v2 subtitle search with `languages` and one without, for a home-library movie, credentials scrubbed.
2. The accepted SubDL code for **every** app-supported language, and whether the request is case-sensitive. For any catalog language SubDL does not offer, the evidence MUST record a confirmed no-code verdict; a confirmed no-code verdict is a recorded outcome, not a gap, and it is what authorises the zero-request rule for that language.
3. The response field that carries each result's language, and what its values look like.
4. Whether SubDL has a Brazilian Portuguese code at all.
5. Sanitized real response bodies, staged as the replacement fixture inputs before Gate 1.

### Accepted SubDL code per app language (all pending)

| # | App code | English name | SubDL code | Case-sensitive request | Evidence source |
|---|----------|--------------|------------|------------------------|-----------------|
| 1 | `pt-BR` | Portuguese (BR) | PENDING | PENDING | PENDING |
| 2 | `pt` | Portuguese | PENDING | PENDING | PENDING |
| 3 | `en` | English | PENDING | PENDING | PENDING |
| 4 | `es` | Spanish | PENDING | PENDING | PENDING |
| 5 | `sq` | Albanian | PENDING | PENDING | PENDING |
| 6 | `de` | German | PENDING | PENDING | PENDING |
| 7 | `ar` | Arabic | PENDING | PENDING | PENDING |
| 8 | `hy` | Armenian | PENDING | PENDING | PENDING |
| 9 | `eu` | Basque | PENDING | PENDING | PENDING |
| 10 | `be` | Belarusian | PENDING | PENDING | PENDING |
| 11 | `bn` | Bengali | PENDING | PENDING | PENDING |
| 12 | `bs` | Bosnian | PENDING | PENDING | PENDING |
| 13 | `bg` | Bulgarian | PENDING | PENDING | PENDING |
| 14 | `ca` | Catalan | PENDING | PENDING | PENDING |
| 15 | `zh` | Chinese | PENDING | PENDING | PENDING |
| 16 | `ko` | Korean | PENDING | PENDING | PENDING |
| 17 | `hr` | Croatian | PENDING | PENDING | PENDING |
| 18 | `cs` | Czech | PENDING | PENDING | PENDING |
| 19 | `da` | Danish | PENDING | PENDING | PENDING |
| 20 | `sk` | Slovak | PENDING | PENDING | PENDING |
| 21 | `sl` | Slovenian | PENDING | PENDING | PENDING |
| 22 | `sr` | Serbian | PENDING | PENDING | PENDING |
| 23 | `nl` | Dutch | PENDING | PENDING | PENDING |
| 24 | `et` | Estonian | PENDING | PENDING | PENDING |
| 25 | `fi` | Finnish | PENDING | PENDING | PENDING |
| 26 | `fr` | French | PENDING | PENDING | PENDING |
| 27 | `gl` | Galician | PENDING | PENDING | PENDING |
| 28 | `ka` | Georgian | PENDING | PENDING | PENDING |
| 29 | `el` | Greek | PENDING | PENDING | PENDING |
| 30 | `he` | Hebrew | PENDING | PENDING | PENDING |
| 31 | `hi` | Hindi | PENDING | PENDING | PENDING |
| 32 | `hu` | Hungarian | PENDING | PENDING | PENDING |
| 33 | `is` | Icelandic | PENDING | PENDING | PENDING |
| 34 | `id` | Indonesian | PENDING | PENDING | PENDING |
| 35 | `it` | Italian | PENDING | PENDING | PENDING |
| 36 | `ja` | Japanese | PENDING | PENDING | PENDING |
| 37 | `lv` | Latvian | PENDING | PENDING | PENDING |
| 38 | `lt` | Lithuanian | PENDING | PENDING | PENDING |
| 39 | `mk` | Macedonian | PENDING | PENDING | PENDING |
| 40 | `ms` | Malay | PENDING | PENDING | PENDING |
| 41 | `no` | Norwegian | PENDING | PENDING | PENDING |
| 42 | `fa` | Persian | PENDING | PENDING | PENDING |
| 43 | `pl` | Polish | PENDING | PENDING | PENDING |
| 44 | `ro` | Romanian | PENDING | PENDING | PENDING |
| 45 | `ru` | Russian | PENDING | PENDING | PENDING |
| 46 | `sv` | Swedish | PENDING | PENDING | PENDING |
| 47 | `th` | Thai | PENDING | PENDING | PENDING |
| 48 | `tr` | Turkish | PENDING | PENDING | PENDING |
| 49 | `uk` | Ukrainian | PENDING | PENDING | PENDING |
| 50 | `ur` | Urdu | PENDING | PENDING | PENDING |
| 51 | `vi` | Vietnamese | PENDING | PENDING | PENDING |
| 52 | `cy` | Welsh | PENDING | PENDING | PENDING |

The app-code column is the app's supported-language catalog as it exists today (`src/LamuFlix.Core/Features/Subtitles/SupportedSubtitleLanguages.cs:9–60`); the catalog is the canonical authority and is not edited by this feature.

The `SubDL code` column accepts either a recorded code or a confirmed no-code verdict for that catalog language. A confirmed no-code verdict is an explicit recorded outcome — `CONFIRMED NO CODE` — that authorises the zero-request rule of FR-003 for that language; a still-PENDING entry authorises nothing and MUST NOT be read as an absence.

### Response language field and values (PENDING)

| Question | Recorded answer |
|----------|-----------------|
| Which response field carries a result's language | PENDING |
| What its values look like (codes, names, casing) | PENDING |
| Whether SubDL has a Brazilian Portuguese code | PENDING |
| Request case sensitivity for `languages` | PENDING |

### Sanitized fixture inputs (PENDING)

No sanitized real response bodies have been supplied, so no replacement fixture inputs are staged yet. When they arrive they are staged under `specs/DEV-594/` on this specs-only pull request before Gate 1; the executable fakes and matching rules are applied only after Gate 1 in Build (Q3).

### Evidence-request item for the draft spec PR

- [ ] Owner supplies scrubbed live SubDL v2 evidence through the Conductor: one search with `languages` and one without for a home-library movie, the accepted code for every app-supported language, request case sensitivity, the response language field and its values, whether a Brazilian Portuguese code exists, and sanitized response bodies. This is an evidence request under the existing ticket, not a structural owner decision. Gate 1 stays closed until the evidence lands and the entries above are filled.

## Out of Scope

- Any new dependency, project, layer, database schema, public route, DTO field set or HTTP status code.
- `Features:LocalPlay`, secret handling and process execution.
- Editing the OpenSubtitles provider, the sidecar store or the download command handler; they are regression surfaces only.
- Any inferred or documentation-derived SubDL mapping.
- Rewriting the positive `pt-BR` acceptance examples; that needs an owner decision if the evidence shows no Brazilian Portuguese code (FR-022).
