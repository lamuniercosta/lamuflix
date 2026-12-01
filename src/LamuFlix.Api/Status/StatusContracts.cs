using System;
using System.Collections.Generic;

namespace LamuFlix.Api.Status;

public sealed record StatusCheck(
    string Name,
    // ReSharper disable once NotAccessedPositionalProperty.Global - Serialized by System.Text.Json, never read in code.
    StatusKind Kind,
    StatusState State,
    string Summary,
    string Fix,
    DateTimeOffset? LastResultAt = null);

public sealed record StatusResponse(
    IReadOnlyList<StatusCheck> Checks,
    DateTimeOffset CheckedAt,
    string? Version,
    string Commit,
    string KeySet);

public sealed record StatusResponseMetadata(string? Version, string Commit, string KeySet)
{
    private const string ReleaseVariable = "LAMUFLIX_RELEASE";
    private const string CommitVariable = "LAMUFLIX_COMMIT";
    private const string UnknownCommit = "unknown";

    public static StatusResponseMetadata FromEnvironment(string keySet) =>
        new(
            NormalizeRelease(Environment.GetEnvironmentVariable(ReleaseVariable)),
            NormalizeCommit(Environment.GetEnvironmentVariable(CommitVariable)),
            keySet);

    private static string? NormalizeRelease(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    private static string NormalizeCommit(string? value) =>
        string.IsNullOrWhiteSpace(value) ? UnknownCommit : value;
}
