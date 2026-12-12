# DEV-600 taste assumptions

- `[assumed]` **Q3 — Decade row `subject` wire format:** `decadeLoved` rows carry `subject: { id: <decadeStart>, name: "<decadeStart>" }` using the 4-digit decade start integer and string (e.g., `{ id: 1990, name: "1990" }`), ratifying the ticket's `Open points for the spec` bullet 3 default and leaving localized/display title formatting (`"1990s favourites"`) to the web follow-up ticket (`Wanted 5` bullet 1).
- `[assumed]` **Q3 — Deterministic row `key` format for subjectless vs subject rows:** `rows[].key` is `"<kind>:<subject.id>"` when `subject` is non-null (matching `Wanted 5`'s `"becauseYouLiked:123"`) and `"<kind>"` when `subject` is `null` (singleton row kinds `series`, `recent`, `short`, `highlyRated`, `romcomsLoved`, `highestRated`).
