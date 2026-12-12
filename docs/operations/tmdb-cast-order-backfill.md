# Backfill TMDb cast billing order

After deploying the API with the `AddTmdbCastOrder` migration applied, run the operator mode once against the intended cluster:

```powershell
kubectl --kubeconfig <home-kubeconfig> -n lamuflix-home exec deploy/api -- dotnet /app/LamuFlix.Api.dll --backfill-tmdb-cast-order
```

The operator requires configured TMDb credentials and refuses to run while migrations are pending. It fetches credits for movies with a TMDb ID and no stored billing order. It saves each result only if the movie still has that TMDb ID and has not acquired an order concurrently. A failed lookup or concurrent change stops the run with a nonzero exit; rerun the command to resume. Previously completed movies are skipped. Movies without a TMDb ID retain the existing fallback cast display.

The operation contacts TMDb for each eligible movie. It does not replace the full-cast data used by recommendation signals and actor filters. Normal enrichment records billing order for new or refreshed matches.
