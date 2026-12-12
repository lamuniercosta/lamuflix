# Backfill TMDb cast billing order

Run the script from a workstation with PowerShell 7, `kind`, `kubectl`, and access to the home cluster. Apply the `tmdb_cast_order` migration first. The script uses the standard home configuration and connects to its named kind context.

Provide the TMDb key through the `TMDB_API_KEY` environment variable or the configured `secretSourcePath` file. Run the script with the default home configuration as follows.

```powershell
pwsh -NoProfile -File scripts/home/Backfill-TmdbCastOrder.ps1
```

Use `-ConfigPath`, `-ClusterName`, or `-KubeconfigPath` when the home defaults do not identify the intended target.

Pass `-WhatIf` to check cluster, credentials, schema, and eligible row count without making TMDb requests or database changes.

The script fetches credits for each movie that has a TMDb ID and is missing billing order. It saves the first ten unique names in billing order, or an empty array when TMDb has no cast.

Each update requires the movie's TMDb ID to match and the cast order to still be missing. A lookup error, database error, or concurrent change stops the run. Rerun the command to resume from the remaining movies.
