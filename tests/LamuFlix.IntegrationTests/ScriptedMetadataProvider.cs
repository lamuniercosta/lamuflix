using System;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Ports;

namespace LamuFlix.IntegrationTests;

public sealed class ScriptedMetadataProvider : IMetadataProvider
{
    private readonly Func<MetadataLookup, MetadataLookupResult> script;

    public ScriptedMetadataProvider(Func<MetadataLookup, MetadataLookupResult> script)
    {
        this.script = script;
    }

    private int calls;

    public int Calls => Volatile.Read(ref calls);

    public Task<MetadataLookupResult> FindAsync(MetadataLookup lookup, CancellationToken ct)
    {
        Interlocked.Increment(ref calls);
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(script(lookup));
    }
}
