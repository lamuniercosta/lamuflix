# DEV-590 assumptions

- [assumed] Advance requests the last successfully served batch plus one. When the API wraps, reconcile the response to the batch-1 query key without issuing a second request for the wrap. Patron Q3, based on recon-DEV-590 lines 52 and 55–60.
- [assumed] Disable advance while a request is pending. A failed advance retains the cards and indicator, and the next click retries the same batch. Patron Q3.
- [assumed] Keep the action visible whenever the row is visible, including when a single batch wraps to itself. The API envelope has no batch count. Preserve the existing hidden-empty-section behavior. Patron Q3, based on recon-DEV-590 lines 13 and 52.
