namespace LamuFlix.Infrastructure.Streaming;

internal readonly record struct SourceVersion(string Path, long Length, long LastWriteTicks);

internal sealed record ProbeSelection(int AudioOrdinal, string Codec)
{
    public bool NeedsConversion => Codec is "ac3" or "eac3" or "dts";
}

internal sealed record ProbeCacheEntry(ProbeSelection Selection);
