using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace LamuFlix.Evaluation.IntegrationTests.TestSupport;

internal sealed record CommandResult(int ExitCode, string StandardOutput, string StandardError)
{
    public string Output => StandardOutput + StandardError;

    public string Describe() =>
        "exit code " + ExitCode.ToString(CultureInfo.InvariantCulture)
        + Environment.NewLine + "stdout:" + Environment.NewLine + StandardOutput
        + Environment.NewLine + "stderr:" + Environment.NewLine + StandardError;
}

internal static class EvaluationCommand
{
    internal static readonly TimeSpan Timeout = TimeSpan.FromMinutes(8);

    internal static readonly TimeSpan StreamDrainTimeout = TimeSpan.FromSeconds(30);

    public static string RepositoryRoot { get; } = FindRepositoryRoot();

    private static string ScriptPath => Path.Combine(RepositoryRoot, "scripts", "run-evaluation.ps1");

    private static string SnapshotScriptPath =>
        Path.Combine(RepositoryRoot, "scripts", "run-recommendation-snapshot.ps1");

    public static string FixturePath =>
        Path.Combine(RepositoryRoot, "tests", "LamuFlix.Evaluation", "Fixtures", "baseline.json");

    public static string DefaultOutputPath =>
        Path.Combine(RepositoryRoot, "artifacts", "evaluation", "metrics-summary.json");

    private static readonly object BuildGate = new();
    private static bool _evaluationBuilt;

    public static CommandResult Run(string workingDirectory, params string[] arguments)
    {
        var isHelp = Array.Exists(arguments, arg => string.Equals(arg, "-Help", StringComparison.OrdinalIgnoreCase));
        if (isHelp)
        {
            return RunScript(ScriptPath, "scripts/run-evaluation.ps1", workingDirectory, arguments);
        }

        if (!_evaluationBuilt)
        {
            lock (BuildGate)
            {
                if (!_evaluationBuilt)
                {
                    var initial = RunScript(ScriptPath, "scripts/run-evaluation.ps1", workingDirectory, arguments);
                    var exePath = Path.Combine(RepositoryRoot, "artifacts", "evaluation", "bin", "LamuFlix.Evaluation.dll");
                    if (File.Exists(exePath))
                    {
                        _evaluationBuilt = true;
                    }

                    return initial;
                }
            }
        }

        var noBuildRequested = Array.Exists(
            arguments,
            argument => string.Equals(argument, "-NoBuild", StringComparison.OrdinalIgnoreCase));
        return RunScript(
            ScriptPath,
            "scripts/run-evaluation.ps1",
            workingDirectory,
            noBuildRequested ? arguments : [.. arguments, "-NoBuild"]);
    }

    public static CommandResult RunSnapshot(string workingDirectory, params string[] arguments) =>
        RunScript(SnapshotScriptPath, "scripts/run-recommendation-snapshot.ps1", workingDirectory, arguments);

    private static CommandResult RunScript(
        string scriptPath,
        string scriptName,
        string workingDirectory,
        params string[] arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workingDirectory);
        ArgumentNullException.ThrowIfNull(arguments);

        var startInfo = new ProcessStartInfo("pwsh")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        startInfo.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "false";
        startInfo.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        startInfo.Environment["UseSharedCompilation"] = "false";

        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(scriptPath);
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("pwsh could not be started.");
        var standardOutput = process.StandardOutput.ReadToEndAsync();
        var standardError = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(Timeout))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException(scriptName + " did not finish within " + Timeout);
        }

        Task[] readers = [standardOutput, standardError];
        if (!Task.WaitAll(readers, StreamDrainTimeout))
        {
            process.Kill(entireProcessTree: true);
            if (!Task.WaitAll(readers, StreamDrainTimeout))
            {
                throw new TimeoutException(scriptName + " streams did not close within " + StreamDrainTimeout);
            }
        }

        return new CommandResult(
            process.ExitCode,
            standardOutput.GetAwaiter().GetResult(),
            standardError.GetAwaiter().GetResult());
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "LamuFlix.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(
            "Could not locate the repository root (LamuFlix.sln) above " + AppContext.BaseDirectory);
    }
}
