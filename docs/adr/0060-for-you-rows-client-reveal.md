---
status: proposed
---

# Render the For You feed as one composed rows request with client-side reveal

**Ticket** DEV-603

## Context

DEV-600 composes row order, qualification and cross-row novelty on the server. Its composition proposal, ADR 0059, is carried by PR 611 at this planning baseline. The existing For You page groups a flat ranked page in the browser and offers Load more and Replace. [DEV-538 grouping ADR](0047-for-you-grouping.md)

## Decision

Fetch the composed rows once per visit from `GET /api/recommendations/rows` using the generated API contract. The server owns composition, order and item evidence. The client formats row titles and reveals rows locally from that response. A fresh visit fetches the recomposed feed. [Brief and Q5](../../specs/DEV-603/brief.md) · [Specification](../../specs/DEV-603/spec.md)

The card preserves the Library watched and review actions. On confirmed save, the page patches the watched and review flags of the current cached occurrence identified by stable row key and movie ID. If the occurrence has disappeared, skip the write. The opt-in feedback scope keeps repeated films in separate rows independent, including their pending and error state. Failed saves preserve the rows cache and follow the existing retry behavior. Order, membership, positions, evidence and other occurrences stay as composed until the next visit. Feedback saves and legacy refreshes leave the rows query free of invalidations and refetches. [Brief, Ruling R1 and Patron Q8/Q9 amendment](../../specs/DEV-603/brief.md)

## Alternatives considered

- Client grouping over a ranked page cannot reproduce the composer's qualification, order or cross-row novelty rules.
- Paging through the per-film endpoint repeats seed work and divides decisions that span rows.
- Server paging would need to preserve composition across a changing library.
- Persisting the revealed feed across visits would prevent the recomposition required on a fresh visit.

## Consequences

This supersedes the client layout in `0047-for-you-grouping.md`, including its grouping, four seed rows, six-card cap, Load more and Replace. DEV-604 later retired that ADR's DTO additions and `/api/recommendations/for-you` route; the rows feed replaced the flat ranked page. [DEV-538 grouping ADR](0047-for-you-grouping.md)

Implementation follows the DEV-600 merge and API type regeneration and the DEV-602 merge that lands `/explore`. The pickup check records the landed DEV-600 ADR path and number for Keel to link here once it is present on the pickup base. The DEV-602 rebase precedes the drift check because both features edit `ForYouPage.tsx`. [Implementation and verification plan](../../specs/DEV-603/plan.md)
