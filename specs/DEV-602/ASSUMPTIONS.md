# DEV-602 assumptions

- [assumed] Grid/List view state is local component state, not URL state. Page, sort, and filters live in the URL and restore from it; changing sort or a filter resets page to 1; invalid URL values fall back to page 1, sort `match`, no filters. Basis: Patron Q4 ruling in `CONCLUSIONS.md`.
- [assumed] Empty state copy, no titles at all: `No picks yet — like or watch more films in your library, then check back.` Basis: Patron Q5 taste ruling in `CONCLUSIONS.md`.
- [assumed] Empty state copy, no titles for the chosen filters: `No picks match these filters — clear a filter to see more.` Basis: Patron Q5 taste ruling in `CONCLUSIONS.md`.
- [assumed] Explore page landmark name: the `/explore` results area (toolbar, grid/list, pagination, empty state) is a `role="region"` labelled by a visible `h2` reading `Explore picks`. Basis: Patron Q12 taste ruling in `CONCLUSIONS.md`.
