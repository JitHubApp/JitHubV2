namespace JitHub.Git.Processes;

/// <summary>
/// A Git command failed. The message is fixed text for each failure, so it never contains
/// paths, names, credentials or Git's output and is safe to log.
/// </summary>
public sealed class GitCommandException : Exception
{
    internal GitCommandException(
        GitCommandFailure failure,
        int? exitCode,
        string? errorOutput,
        Exception? innerException = null)
        : base(MessageFor(failure), innerException)
    {
        Failure = failure;
        ExitCode = exitCode;
        ErrorOutput = errorOutput ?? string.Empty;
    }

    /// <summary>How the command failed.</summary>
    public GitCommandFailure Failure { get; }

    /// <summary>Git's exit code, when it ran to the end.</summary>
    public int? ExitCode { get; }

    /// <summary>
    /// The start of Git's error output, with credentials removed, for showing to the user.
    /// It is never part of <see cref="Exception.Message"/> or <see cref="Exception.ToString"/>,
    /// and must not be logged.
    /// </summary>
    public string ErrorOutput { get; }

    private static string MessageFor(GitCommandFailure failure) => failure switch
    {
        GitCommandFailure.StartFailed => "Git couldn't be started.",
        GitCommandFailure.ExitCode => "Git reported an error.",
        GitCommandFailure.TimedOut => "Git didn't finish in time and was stopped.",
        GitCommandFailure.OutputTooLarge => "Git's output was larger than JitHub reads, so Git was stopped.",
        GitCommandFailure.UnexpectedOutput => "Git's output wasn't in the expected format.",
        _ => "A Git command failed.",
    };
}
