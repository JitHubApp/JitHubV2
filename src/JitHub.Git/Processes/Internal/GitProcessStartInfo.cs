namespace JitHub.Git.Processes.Internal;

/// <summary>Everything the runner needs to start one Git program.</summary>
internal sealed class GitProcessStartInfo
{
    public const int DefaultOutputLimit = 64 * 1024 * 1024;
    public const int DefaultErrorLimit = 1024 * 1024;

    public required string ExecutablePath { get; init; }

    public required IReadOnlyList<string> Arguments { get; init; }

    public required string WorkingDirectory { get; init; }

    /// <summary>The program's whole environment. Nothing else is inherited.</summary>
    public required IReadOnlyDictionary<string, string> Environment { get; init; }

    public ReadOnlyMemory<byte> StandardInput { get; init; }

    public GitOutputMode OutputMode { get; init; } = GitOutputMode.Pipes;

    /// <summary>Where output files go. Required with <see cref="GitOutputMode.Files"/>.</summary>
    public string? OutputDirectory { get; init; }

    public GitStopBehavior StopBehavior { get; init; } = GitStopBehavior.StopProcessTree;

    /// <summary>Stops the program after this long. Only work the runner may stop has one.</summary>
    public TimeSpan? Timeout { get; init; }

    public int OutputLimit { get; init; } = DefaultOutputLimit;

    public int ErrorLimit { get; init; } = DefaultErrorLimit;

    /// <summary>Checks the combinations the runner relies on.</summary>
    public void Validate()
    {
        if (OutputMode == GitOutputMode.Pipes && StopBehavior == GitStopBehavior.LetFinish)
        {
            // A pipe ends only when every program holding it closes it. The runner must be able
            // to stop leftover programs, so work it lets finish writes to files.
            throw new InvalidOperationException("Work that is allowed to finish must write its output to files.");
        }

        if (OutputMode == GitOutputMode.Files && string.IsNullOrEmpty(OutputDirectory))
        {
            throw new InvalidOperationException("Output files need an output folder.");
        }

        if (Timeout is not null && StopBehavior == GitStopBehavior.LetFinish)
        {
            throw new InvalidOperationException("Work that is allowed to finish can't have a time limit.");
        }
    }
}
