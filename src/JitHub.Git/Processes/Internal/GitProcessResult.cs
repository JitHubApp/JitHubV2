namespace JitHub.Git.Processes.Internal;

/// <summary>How a Git program ended and what it wrote.</summary>
internal sealed class GitProcessResult
{
    public GitProcessResult(
        int exitCode,
        CapturedOutput output,
        CapturedOutput error,
        bool wasStopped,
        bool timedOut,
        bool cancellationRequested)
    {
        ExitCode = exitCode;
        StandardOutput = output.Bytes;
        OutputTruncated = output.Truncated;
        StandardError = error.Bytes;
        ErrorTruncated = error.Truncated;
        WasStopped = wasStopped;
        TimedOut = timedOut;
        CancellationRequested = cancellationRequested;
    }

    public int ExitCode { get; }

    public byte[] StandardOutput { get; }

    public bool OutputTruncated { get; }

    public byte[] StandardError { get; }

    public bool ErrorTruncated { get; }

    /// <summary>Whether the runner stopped the program before it ended on its own.</summary>
    public bool WasStopped { get; }

    /// <summary>Whether the program was stopped because it ran past its time limit.</summary>
    public bool TimedOut { get; }

    /// <summary>
    /// Whether the caller cancelled. Work that is allowed to finish still ran to the end.
    /// </summary>
    public bool CancellationRequested { get; }
}
