---
status: accepted
---

# Record outside-library choices and allow marked titles to seed discovery

**Ticket** DEV-588 · **Accepted** 2026-12-06

This decision amends [ADR-0049](0049-for-you-outside-library-discovery.md) for the **Not in your library yet** row. The main For You list and the Related rail remain library-only.

## DEV-588 choice and eligibility policy

A user can record one local choice per TMDb movie ID in the row: **Liked it**, **Watched it**, or **Not interested**. Each choice hides that exact title from the row before candidate-specific IMDb evidence is resolved. Other movies in the same collection remain eligible under the existing rules. Recording a choice uses locally available metadata and makes zero provider calls. Serving the row makes zero candidate-specific TMDb or OMDb calls for the hidden title. Choices carry zero seed weight in DEV-588.

## DEV-589 discovery policy

DEV-589 owns implementation of the seed behavior authorized here. Titles marked **Liked it** or **Watched it** may seed the outside-library row through their own first-page TMDb recommendations, fetched in the background. A recommendation reason may name those marked seed titles as well as library seed titles. **Not interested** only hides the selected title.

The background fetch sends only TMDb movie IDs to TMDb. Viewing history, taste data, and recorded choices stay local. The row serves recommendations from persisted local data, with any authorized TMDb seed fetch performed in the background.

The policy comes from DEV-588 Wanted 1 as recorded in the [delivery plan](../../specs/DEV-588/plan.md#delivery-sequence) and [T001](../../specs/DEV-588/tasks.md#phase-1-setup-and-approved-prerequisites). The [feature specification](../../specs/DEV-588/spec.md#scope-boundaries) assigns seed implementation to DEV-589.
