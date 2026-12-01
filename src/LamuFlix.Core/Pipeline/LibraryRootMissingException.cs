using System;

namespace LamuFlix.Core.Pipeline;

public sealed class LibraryRootMissingException : Exception
{
    public LibraryRootMissingException(string configuredPath)
        : base($"Set Library:RootPath to a folder that exists. Configured path: {configuredPath}.")
    {
        ConfiguredPath = configuredPath;
    }

    public string ConfiguredPath { get; }
}
