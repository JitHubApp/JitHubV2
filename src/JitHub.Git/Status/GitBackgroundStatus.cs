using JitHub.Git.Safety;

namespace JitHub.Git.Status;

/// <summary>
/// The result of an automatic status check. It is paused when the repository has settings that
/// would run a program during status; the repository then updates only while it is open.
/// </summary>
public sealed class GitBackgroundStatus
{
    /// <summary>Creates a result.</summary>
    /// <param name="snapshot">The status, or null when the check was paused.</param>
    /// <param name="commands">The repository settings found before the check.</param>
    public GitBackgroundStatus(GitStatusSnapshot? snapshot, RepositoryCommandReport commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        Snapshot = snapshot;
        Commands = commands;
    }

    /// <summary>The status, or null when the check was paused.</summary>
    public GitStatusSnapshot? Snapshot { get; }

    /// <summary>Whether the check was paused because of the repository's settings.</summary>
    public bool IsPaused => Snapshot is null;

    /// <summary>The repository settings found before the check.</summary>
    public RepositoryCommandReport Commands { get; }
}
