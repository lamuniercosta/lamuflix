# DEV-557 — twin inventory (T008)

Source of truth: test names/bodies in `tests/LamuFlix.IntegrationTests/` at `da9a7211e6a385713299997f529c176025e9a141`, seeded from `recon-DEV-557:72-75`, ticket *Wanted* 3 / *Done when* 2, and brief Q4 / P6. A twin is a case with the same or nearly the same meaning in the OMDb (`MetadataProvider*`) and TMDb (`SecondaryMetadataProvider*`) lookup, resilience, or telemetry families. This table is committed before any twin deletion (P11).

## Removed twins → contract case

| Family | Removed test (`tests/LamuFlix.IntegrationTests/…`) | Contract case (`MetadataProviderContractSuite`) |
|---|---|---|
| lookup | `MetadataProviderLookupTests.cs:418` `FindAsync_Unauthorized_ReturnsFailedInvalidResponseAfterOneRequestWithAdviceLog` | `OrdinaryUnauthorized_FailsAsKeyProblemWithOneRequestAndUnauthorizedRecording` |
| lookup | `SecondaryMetadataProviderLookupTests.cs:215` `FindAsync_Unauthorized_ReturnsFailedInvalidResponseAfterOneRequest` | `OrdinaryUnauthorized_FailsAsKeyProblemWithOneRequestAndUnauthorizedRecording` |
| lookup | `MetadataProviderLookupTests.cs:319` `FindAsync_MovieNotFoundError_ReturnsNotFound` | `FindByTitle_WhenNothingMatches_ReturnsNotFound` |
| lookup | `SecondaryMetadataProviderLookupTests.cs:51` `FindAsync_EmptySearchResults_ReturnsNotFound` | `FindByTitle_WhenNothingMatches_ReturnsNotFound` |
| lookup / telemetry | `MetadataProviderLookupTests.cs:539` `FindAsync_AcrossOutcomes_NeverTagsAnActivityWithTheApiKey` | `AcrossOutcomes_NeverExposesTheKeyTitleOrImdbIdInTelemetry` (added at T008) |
| lookup / telemetry | `SecondaryMetadataProviderLookupTests.cs:494` `FindAsync_AcrossEveryOutcome_NeverLeaksTheApiKeyIntoLogsStateExceptionsTelemetryOrHealth` (activity-redaction part) | `AcrossOutcomes_NeverExposesTheKeyTitleOrImdbIdInTelemetry` (added at T008) |
| lookup / telemetry | `MetadataProviderLookupTests.cs:554` `FindAsync_UnderAmbientActivity_OpensExactlyOneMetadataLookupSpanWithoutOutcomeTags` | `Lookup_EmitsOneSpanAndOneDurationWithoutKeyTitleOrImdbId` (strengthened at T008: parent, source, status, no error tag, single provider tag, seconds unit) |
| lookup / telemetry | `MetadataProviderLookupTests.cs:595` `FindAsync_AFindingLookup_RecordsExactlyOneDurationMeasurementWithOnlyTheProviderTag` | `Lookup_EmitsOneSpanAndOneDurationWithoutKeyTitleOrImdbId` |
| lookup / telemetry | `SecondaryMetadataProviderTelemetryTests.cs:38` `FindAsync_AFindingLookup_OpensOneSpanOnTheTelemetrySourceAndRecordsOneProviderDuration` | `Lookup_EmitsOneSpanAndOneDurationWithoutKeyTitleOrImdbId` |
| lookup / telemetry | `MetadataProviderLookupTests.cs:575` `FindAsync_WhenFailed_TagsTheSpanWithTheCategoryCode` | `FailedLookup_TagsTheSpanWithTheFailureCategoryAndRecordsOneDuration` (added at T008) |
| lookup / telemetry | `MetadataProviderLookupTests.cs:611` `FindAsync_AFailingLookup_RecordsExactlyOneDurationMeasurementWithOnlyTheProviderTag` | `FailedLookup_TagsTheSpanWithTheFailureCategoryAndRecordsOneDuration` |
| lookup / telemetry | `MetadataProviderLookupTests.cs:643` `FindAsync_AFailingLookup_TagsTheSpanWithTheCategoryCodeAndRecordsExactlyOneDurationMeasurement` | `FailedLookup_TagsTheSpanWithTheFailureCategoryAndRecordsOneDuration` |
| lookup / telemetry | `SecondaryMetadataProviderTelemetryTests.cs:62` `FindAsync_AFailingLookup_TagsTheSpanWithTheCategoryCodeAndRecordsOneProviderDuration` | `FailedLookup_TagsTheSpanWithTheFailureCategoryAndRecordsOneDuration` |
| lookup / telemetry | `SecondaryMetadataProviderTelemetryTests.cs:85` `FindAsync_AcrossOutcomes_NeverTagsTheActivityWithSecretTitleOrImdbId` | `AcrossOutcomes_NeverExposesTheKeyTitleOrImdbIdInTelemetry` (added at T008) |
| resilience | `MetadataProviderResilienceTests.cs:52` `FindAsync_AlwaysRateLimited_ReturnsFailedRateLimitedAfterEveryAttempt` | `AlwaysRateLimited_FailsAsRateLimitedAfterRetries` |
| resilience | `SecondaryMetadataProviderResilienceTests.cs:80` `FindAsync_AlwaysRateLimited_ReturnsFailedRateLimitedAfterEveryAttempt` | `AlwaysRateLimited_FailsAsRateLimitedAfterRetries` |
| resilience | `MetadataProviderResilienceTests.cs:67` `FindAsync_AlwaysServerError_ReturnsFailedProviderUnavailableAfterEveryAttempt` | `AlwaysServerError_FailsAsProviderUnavailableAfterRetries` |
| resilience | `SecondaryMetadataProviderResilienceTests.cs:65` `FindAsync_AlwaysServerError_ReturnsFailedProviderUnavailableAfterEveryAttempt` | `AlwaysServerError_FailsAsProviderUnavailableAfterRetries` |
| resilience | `MetadataProviderResilienceTests.cs:82` `FindAsync_TransientServerErrorThenSuccess_ReturnsFoundAfterExactlyTwoRequests` | `TransientServerErrorThenSuccess_ReturnsFoundAfterRetries` |
| resilience | `SecondaryMetadataProviderResilienceTests.cs:38` `FindAsync_TransientServerErrorThenSuccess_ReturnsFoundAfterRetries` | `TransientServerErrorThenSuccess_ReturnsFoundAfterRetries` |
| resilience | `MetadataProviderResilienceTests.cs:97` `FindAsync_RetryAfterHeader_WaitsAtLeastTheHeaderDelay` | `RetryAfterInsideTheShippedBudget_WaitsAndRecovers` |
| resilience | `SecondaryMetadataProviderResilienceTests.cs:95` `FindAsync_RetryAfterHeader_WaitsAtLeastTheHeaderDelay` | `RetryAfterInsideTheShippedBudget_WaitsAndRecovers` |
| resilience | `MetadataProviderResilienceTests.cs:115` `FindAsync_RetryAfterBeyondTheTotalBudget_ReturnsFailedProviderUnavailableWithoutASecondRequest` | `RetryAfterPastTheShippedBudget_FailsWithoutASecondRequest` |
| resilience | `SecondaryMetadataProviderResilienceTests.cs:124` `FindAsync_RetryAfterBeyondTheTotalBudget_ReturnsFailedProviderUnavailableWithoutASecondRequest` | `RetryAfterPastTheShippedBudget_FailsWithoutASecondRequest` |
| resilience | `MetadataProviderResilienceTests.cs:130` `FindAsync_ResponseSlowerThanTheAttemptTimeout_ReturnsFailedProviderUnavailable` | `ResponseSlowerThanTheShippedAttemptTimeout_FailsAsProviderUnavailable` |
| resilience | `SecondaryMetadataProviderResilienceTests.cs:139` `FindAsync_ResponseSlowerThanTheAttemptTimeout_ReturnsFailedProviderUnavailable` | `ResponseSlowerThanTheShippedAttemptTimeout_FailsAsProviderUnavailable` |
| resilience | `MetadataProviderResilienceTests.cs:149` `FindAsync_UnreachableServer_ReturnsFailedProviderUnavailable` | `UnreachableServer_FailsAsProviderUnavailable` |
| resilience | `SecondaryMetadataProviderResilienceTests.cs:159` `FindAsync_UnreachableServer_ReturnsFailedProviderUnavailable` | `UnreachableServer_FailsAsProviderUnavailable` |
| resilience | `MetadataProviderResilienceTests.cs:169` `FindAsync_WhenTheBreakerOpens_ReturnsFailedProviderUnavailableWithoutANewRequest` | `BreakerOpening_StopsFurtherRequests` |
| resilience | `SecondaryMetadataProviderResilienceTests.cs:179` `FindAsync_WhenTheSecondaryBreakerOpens_LeavesOmdbCallableAndItsBreakerUntouched` (shared breaker part) | `BreakerOpening_StopsFurtherRequests` |
| resilience | `MetadataProviderResilienceTests.cs:191` `FindAsync_CancelledDuringTheBackoffWait_ThrowsOperationCanceled` | `CancelledDuringTheBackoffWait_ThrowsOperationCanceled` |
| resilience | `SecondaryMetadataProviderResilienceTests.cs:237` `FindAsync_CancelledDuringTheBackoffWait_ThrowsOperationCanceled` | `CancelledDuringTheBackoffWait_ThrowsOperationCanceled` |

Counts: 31 removed twin entries — lookup 4, lookup/telemetry 10, resilience 17. Two contract cases were unmatched; both are added at T008 and both fixtures are re-run green before T009. Rows marked as a residual keep only adapter-specific assertions in the named file; the shared case itself lives only in the suite. In particular, the TMDb breaker and transient tests were reduced to their OMDb-independence and exact request-path residuals, and the TMDb telemetry file keeps one fake-clock elapsed-time residual (`FindAsync_FindingLookup_RecordsTheElapsedSecondsWithTheTmdbProviderTag`) because the contract has no virtual clock.

## Unmatched twins found at T008 (safety net)

1. Failure-category span tag plus failure duration (`MetadataProviderLookupTests.cs:575,611,643`; `SecondaryMetadataProviderTelemetryTests.cs:62`) had no contract case. Added `FailedLookup_TagsTheSpanWithTheFailureCategoryAndRecordsOneDuration` to `MetadataProviderContractSuite` and run both fixtures green before T009.
2. Key/title/IMDb-id redaction across outcomes (`MetadataProviderLookupTests.cs:516,539`; `SecondaryMetadataProviderLookupTests.cs:494`; `SecondaryMetadataProviderTelemetryTests.cs:85`) exceeded the one-found-lookup redaction case. Added `AcrossOutcomes_NeverExposesTheKeyTitleOrImdbIdInTelemetry` and run both fixtures green before T009. Log/health/state portions that need each probe's captured logs remain adapter-specific residuals in their own files (Q4).

## Residuals that stay (Q4)

- `MetadataProviderResilienceTests.cs`: `FindAsync_ShippedComposition_CommitsOneReservationPerPhysicalRequest`, `FindAsync_CancelledDuringTheBackoffWait_SpendsNoExtraReservation`, `FindAsync_OpenBreaker_SpendsNoFurtherGateInvocationOrReservation`, and the quota/persistence-gate cases — reservation accounting and the injected gate are OMDb-only and cannot be expressed by the shared port contract.
- `SecondaryMetadataProviderResilienceTests.cs`: `FindAsync_CancelledDuringTheRequest_ThrowsOperationCanceled` — TMDb-only stay case (explicit ticket/brief/P6). The TMDb breaker and transient cases keep only their adapter-specific residuals (OMDb breaker independence; exact TMDb request-path sequence) after the shared assertions move to the suite.
- `MetadataProviderLookupTests.cs`: field mapping, OMDb wire-shape (title/type/year/escaping), automatic direct-vs-search selection, pre-cancelled token, malformed/invalid OMDb body cases, `FindAsync_AcrossOutcomes_NeverLogsTheApiKey` (captured-log corpus), and `FindAsync_AgainstTheStub…` HTTP-client-log assertions in `MetadataProviderTelemetryTests.cs` — adapter-specific surfaces the port contract does not expose.
- `SecondaryMetadataProviderLookupTests.cs` and `SecondaryMetadataProviderTelemetryTests.cs`: TMDb wire-shape and status-body variants, disabled/blank-key startup behaviour, and captured log/health residual assertions — adapter-specific surfaces, not twins of shared port outcomes.
- `SecondaryMetadataProviderTelemetryTests.cs` baseline InspectCode `MethodHasAsyncOverloadWithCancellation` warnings at `:98,:102` (Q7): both lines belonged to `FindAsync_AcrossOutcomes_NeverTagsTheActivityWithSecretTitleOrImdbId`, removed as a twin. The file remains in the diff for the retained fake-clock residual, so Q7 was resolved by removing the offending synchronous resets; scoped InspectCode is clean at WARNING+.

## Stay surfaces confirmed read-only (P2 / Q4)

`MetadataProviderTmdbSignalTests.cs`, `SecondaryMetadataProviderTrailerTests.cs`, `SecondaryMetadataProviderMappingTests.cs`, `MetadataProviderCompositionTests.cs`, `SecondaryMetadataProviderCompositionTests.cs`, `MetadataProviderChainCompositionTests.cs`: surveyed by test name and purpose at `da9a7211`. Their rate-limit/401/breaker/telemetry occurrences are chain, supplement, health, or wiring assertions for a different port path; they are not the lookup/resilience/telemetry adapter twins. No twin was found in a stay surface, so no Patron ruling is requested. TMDb cancel-during-request stays; OMDb request-limit-body 401 (quota) stays OMDb-only outside the shared 401 assertion.
