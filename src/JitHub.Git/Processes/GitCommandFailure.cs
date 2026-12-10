namespace JitHub.Git.Processes;

/// <summary>How a Git command failed.</summary>
public enum GitCommandFailure
{
    /// <summary>Windows couldn't start Git.</summary>
    StartFailed,

    /// <summary>Git ended with an exit code other than 0.</summary>
    ExitCode,

    /// <summary>Git ran past its time limit and was stopped.</summary>
    TimedOut,

    /// <summary>Git's output passed JitHub's limit and Git was stopped.</summary>
    OutputTooLarge,

    /// <summary>Git's output couldn't be read.</summary>
    UnexpectedOutput,
}
