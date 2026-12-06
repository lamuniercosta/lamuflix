# Feature Specification: Outside-library Choices

**Feature Branch**: `feature/588-spec`

**Created**: 2026-12-06

**Status**: gate1: provisional

**Input**: DEV-588: Not in your library yet: Liked it, Watched it and Not interested on each card, with Undo

## What the User Will See

- **Where**: Home library, Not in your library yet row.
- **What the user sees or does**: Each card shows always-visible Liked it, Watched it, and Not interested buttons under its reason and above View on TMDB. Choosing one removes that title from the row and shows the matching single Undo notice directly below the row heading. Undo restores the card in its prior position; after a successful choice, another eligible title fills the row slot.
- **What it needs to show up**: The default Compose stack with the existing recommendation row and eligible outside-library titles.

### Smoke Test

- **SMOKE-001**: **Given** an outside-library title appears in the home library row, **When** the user chooses Liked it, **Then** the card leaves the row and a “Marked {Title} as liked · Undo” notice appears below the row heading.
- **SMOKE-002**: **Given** the user has just marked a row title, **When** the user activates Undo within 10 seconds, **Then** the title returns at its prior position and the replacement title is removed after refetch.

## User Scenarios & Testing

### User Story 1 - Mark a title and hide it (Priority: P1)

As a user browsing Not in your library yet, I can mark a title Liked it, Watched it, or Not interested so that it leaves this row and does not keep showing.

**Why this priority**: Recording a choice and hiding the exact title is the core value of the feature.

**Independent Test**: Mark a visible title with each choice and verify it is hidden, persisted, and does not cause candidate-specific TMDb or OMDb calls; verify a sibling from the same collection remains eligible.

**Acceptance Scenarios**:

1. **Given** an eligible outside-library title, **When** the user selects any of the three choices, **Then** the card leaves immediately, the choice is recorded, and the row refetches to fill its slot.
2. **Given** a title already has a choice, **When** candidates are considered for the row, **Then** that exact TMDb ID is excluded before IMDb evidence resolution and incurs no candidate-specific OMDb or TMDb operation.
3. **Given** two titles share a TMDb collection, **When** one is marked Not interested, **Then** the other remains eligible.
4. **Given** a choice PUT fails, **When** the request completes, **Then** only that card returns and the user is told the choice was not saved independently of the notice; the notice is cleared only if the failed operation owns it.
5. **Given** the row has a choice, **When** the last visible card is removed or the row refetches, **Then** the notice and row heading remain visible in their specified order.
6. **Given** multiple operations are pending for same-named cards with different TMDb IDs, **When** one operation fails or completes late, **Then** only its own card and notice operation can change.

### User Story 2 - Undo a recent choice (Priority: P1)

As a user who changes their mind immediately, I can undo a recent choice from its notice so the title returns to its prior place in the row.

**Why this priority**: The ticket defines Undo as the only reversal path, so it is required for a usable choice flow.

**Independent Test**: Make a choice, use the keyboard-focusable notice Undo control within 10 seconds, and verify restoration, DELETE behavior, and refetch of the replacement title.

**Acceptance Scenarios**:

1. **Given** a choice was just made, **When** the user activates Undo within 10 seconds, **Then** the card returns immediately at its previous position and DELETE is sent after its matching PUT succeeds.
   - The row refetches after PUT success to fill the slot; after Undo DELETE succeeds, it refetches again and removes that refill while the restored card remains at its prior position.
   - Consuming Undo dismisses its notice and prevents duplicate activation. A PUT-success refetch cannot remove or move the restored card while Undo is in flight, including when it completes after a newer reconciliation.
2. **Given** a newer choice replaces the notice, **When** an older operation completes, **Then** it does not replace or clear the active notice or alter another title's state.
3. **Given** DELETE fails, **When** Undo completes, **Then** the title is hidden again and “Undo failed” is announced politely.
4. **Given** the notice is visible, **When** 10 seconds pass without replacement, **Then** it disappears; notice changes are announced through a polite live region and the Undo button can receive keyboard focus.
5. **Given** a PUT or DELETE succeeds but its following refetch fails, **When** the row settles, **Then** the last mutation-consistent state remains without reviving a committed hidden card or duplicating the restored card or refill.
6. **Given** Undo DELETE succeeds and its refetch returns reordered results, **When** the row reconciles, **Then** the refill is removed and the restored card keeps its old position by ID.
7. **Given** a restored card is marked again before its Undo DELETE settles, **When** both writes complete, **Then** DELETE settles before the newer PUT is sent, and stale results cannot change the newer card state or active notice; operations for other IDs remain independent.

### User Story 3 - Keep choices local and consistent (Priority: P1)

As a user, I expect each choice to belong to one title, persist locally, and preserve the title snapshot needed by later recommendation work.

**Why this priority**: Reliable persistence and local-only choice data are necessary for marking and future reason text while preserving privacy.

**Independent Test**: Exercise record, repeat, replacement, and removal against a real database and verify stored fields, timestamps, unique title identity, and the specified API responses.

**Acceptance Scenarios**:

1. **Given** a valid choice request, **When** it is recorded, **Then** the service stores one row per TMDb ID with the choice, available title/year/poster snapshot, and UTC recording time and returns 204.
2. **Given** the same choice is recorded again, **When** the request is repeated, **Then** it is a no-op that preserves the original snapshot and timestamp.
3. **Given** a different valid choice is recorded for the same ID, **When** the request succeeds, **Then** that row is atomically replaced with the new choice and recording time.
4. **Given** no local snapshot is available, **When** a choice is recorded, **Then** the ID, choice, and UTC time are stored with nullable snapshot fields and no provider is called.
5. **Given** DELETE is sent for an existing or absent choice, **When** it completes, **Then** it returns 204; IDs less than or equal to zero and choices outside the closed set return RFC 7807 400 ProblemDetails with `traceId`.
6. **Given** a PUT has no local snapshot, **When** the API request succeeds, **Then** it returns 204 with null snapshot metadata and performs no provider work; when local recommendation contribution data is available, that metadata reads back from the same persisted row.
7. **Given** the PUT choice is missing or null in a parsed object, or is outside `liked`, `watched`, and `notInterested`, **When** the route handles it, **Then** it returns RFC 7807 400 ProblemDetails with `traceId` before dispatch; a TMDb ID of zero or a negative value follows the same pre-dispatch path on both PUT and DELETE.
8. **Given** an otherwise valid request is dispatched but fails command validation, **When** the API handles it, **Then** it returns the existing 422 response.

### Edge Cases

- A repeated identical PUT preserves stored snapshot fields and its original UTC timestamp.
- A different valid choice replaces the existing choice atomically.
- Competing writes for one ID serialize to a valid one-row outcome; concurrent first writes both succeed, and a repeat racing a replacement does not leak a unique-key failure.
- An identical-write no-op preserves snapshot and timestamp even after the injected UTC clock advances and available snapshot data changes.
- A choice with no locally available title/year/poster stores null snapshot values without a provider lookup.
- Undo can be activated before its PUT response; DELETE waits for that PUT to succeed.
- A stale PUT or DELETE response cannot change the active notice or resurrect another hidden title.
- When the last card leaves or a refetch occurs, the notice stays directly under the row heading.
- The exact notice strings are `Hidden {Title} · Undo`, `Marked {Title} as liked · Undo`, and `Marked {Title} as watched · Undo`.
- A successful PUT refetch fills the empty slot; successful Undo DELETE refetch drops that refill. The notice and heading survive both the last-card empty state and intervening refetches.
- A failed DELETE re-hides the title because its choice remains stored.

## Requirements

### Functional Requirements

- **FR-001**: The system MUST let the user record exactly one local choice per outside-library TMDb movie ID from the closed set Liked it, Watched it, and Not interested.
- **FR-002**: The system MUST hide a title with any recorded choice from Not in your library yet, excluding its exact ID before IMDb evidence resolution and leaving same-collection siblings eligible.
- **FR-003**: The system MUST NOT assign seed weight to these choices in DEV-588.
- **FR-004**: The system MUST preserve title, release year, and poster path available from the local persisted recommendation-contribution source, plus UTC recording time, when a choice is first recorded; snapshot fields MAY be null when local metadata is unavailable. With no local snapshot, the system MUST persist the ID, choice, and UTC with nullable metadata, return 204, and perform no provider work.
- **FR-005**: Repeating the same choice MUST preserve the original choice, snapshot, and timestamp; recording a different valid choice MUST atomically replace the row and recording time.
- **FR-006**: PUT `/api/recommendations/not-in-library/{tmdbId}/choice` with `{ "choice": "liked" | "watched" | "notInterested" }` MUST look up available snapshot metadata from the local persisted recommendation-contribution source, return 204 on success, and MUST NOT call a metadata provider.
- **FR-007**: DELETE `/api/recommendations/not-in-library/{tmdbId}/choice` MUST return 204 whether or not a choice exists.
- **FR-008**: An ID less than or equal to zero or a missing, null, or outside-the-closed-set choice in a parsed PUT object MUST be rejected before command dispatch and return RFC 7807 400 ProblemDetails including `traceId`. Both PUT and DELETE MUST cover ID zero and negative ID. A dispatched request that fails command validation MUST retain the existing 422 response.
- **FR-009**: The row MUST show three always-visible buttons under the reason and above View on TMDB: “👍 Liked it”, “✓ Watched it”, and “✕ Not interested”; each accessible name MUST include the title.
- **FR-010**: Choosing a choice MUST remove the card immediately, start the 10-second notice, and refetch after successful PUT to fill the slot. PUT failure MUST restore only that card and report that the choice was not saved independently of the notice; it MUST clear the notice only when that failed operation owns it.
- **FR-011**: The one notice MUST use exactly `Hidden {Title} · Undo`, `Marked {Title} as liked · Undo`, or `Marked {Title} as watched · Undo`; sit directly below the row heading and survive last-card removal and refetch; be keyboard accessible; and be announced through a polite live region. A newer choice replaces the notice and makes the earlier choice final.
- **FR-012**: Undo MUST restore the card immediately at its old position and consume/dismiss its notice to prevent duplicate activation; send DELETE only after the matching PUT succeeds. The required PUT-success refetch MUST NOT remove or move that restored card while Undo is in flight, including late completion after newer reconciliation. Refetch after successful DELETE MUST remove the replacement title while preserving the restored card's prior position by ID, including when results reorder. Failed refetches after either successful write MUST retain the last mutation-consistent state without reviving a committed hidden card or duplicating the restored card/refill. DELETE failure MUST re-hide the card and announce “Undo failed”.
- **FR-013**: Operation results MUST be associated with TMDb ID and per-click operation identity so stale results cannot alter another card, a newer operation on the same card, or the active notice; same-named cards with different IDs remain isolated.
- **FR-014**: The feature MUST preserve the existing row behavior covered by DEV-561 and DEV-571 and add an end-to-end mark-and-Undo flow.
- **FR-015**: The delivery PR MUST show the home-library row before and after a choice.

### Key Entities

- **Outside-library choice**: One local choice for a TMDb movie ID, with a closed choice value, nullable title/year/poster snapshot, and UTC recording time.
- **Outside-library recommendation card**: An eligible title shown in the row with its reason, TMDb link, and three choice controls.
- **Undo notice**: The single temporary notice representing the most recent choice and its reversible operation during the 10-second window.

## Success Criteria

### Measurable Outcomes

- **SC-001**: Each of the three choices removes its title from the row and a successful refetch fills the vacated slot when another eligible title exists.
- **SC-002**: Repeating an identical choice leaves the original snapshot and UTC timestamp unchanged; a different choice updates the same title record.
- **SC-003**: A marked title causes zero candidate-specific OMDb or TMDb calls during row selection, while an eligible same-collection sibling can still appear.
- **SC-004**: Undo within 10 seconds restores the title at its prior position; the notice expires after 10 seconds and a newer choice replaces it.
- **SC-005**: The specified row regression e2e tests and the new mark-and-Undo e2e pass, and the PR contains before-and-after home-library evidence.

## Assumptions

- **A-001**: The one Undo notice is placed directly under the Not in your library yet heading, as recorded in ASSUMPTIONS.md and approved in CONCLUSIONS.md Q3.
- **A-002**: On DELETE failure, “Undo failed” is announced through the existing polite live region, as recorded in ASSUMPTIONS.md and approved in CONCLUSIONS.md Q4.

## Scope Boundaries

- DEV-589 owns seed weighting, background first-page TMDb recommendations for Liked it and Watched it, reasons that name marked seeds, and library carry-over.
- DEV-590 owns batches and Show different picks.
- Hidden-title lists, settings or other reversal surfaces, collection-level dismissal, “show fewer like this,” and a separate watched-and-disliked choice are out of scope.
- For You and Related remain library-only.
