namespace JitHub.Git.Processes.Internal;

/// <summary>Starts a Git program and waits for it to end.</summary>
internal interface IGitProcessRunner
{
    /// <summary>
    /// Runs the program. Throws <see cref="OperationCanceledException"/> only when cancelled
    /// before it starts; after that, the result says whether it was stopped.
    /// </summary>
    Task<GitProcessResult> RunAsync(GitProcessStartInfo startInfo, CancellationToken cancellationToken);
}
