# DEV-560 — Assumptions

- [assumed] Q11: page route `/status`; nav label "Status"; sort order failing, warning, off, ok, then ticket Wanted 2 order within a state; button label "Run live checks" verbatim from ticket Wanted 3. Basis: Keel recommendation; ticket Wanted 5 (failing sorts first).
- [assumed] Q12: one ADR covering status checks plus the LocalPlay / library-root reason codes, extending ADR 0041; Status-page e2e in the existing Playwright suite; the home-cluster screenshot is a PR-time owner/Conductor step (still required in the PR per Done-when), not a task gate. Basis: Keel recommendation.
