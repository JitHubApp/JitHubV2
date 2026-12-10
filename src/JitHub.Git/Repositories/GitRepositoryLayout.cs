namespace JitHub.Git.Repositories;

/// <summary>Where a worktree's repository keeps its files, as Git reports it.</summary>
public sealed class GitRepositoryLayout
{
    /// <summary>Creates a layout.</summary>
    /// <param name="worktreePath">The top folder of the worktree.</param>
    /// <param name="gitDirectory">This worktree's Git folder.</param>
    /// <param name="commonDirectory">The Git folder every worktree of the repository shares.</param>
    /// <param name="objectFormat">How the repository names its objects.</param>
    public GitRepositoryLayout(string worktreePath, string gitDirectory, string commonDirectory, GitObjectFormat objectFormat)
    {
        ArgumentException.ThrowIfNullOrEmpty(worktreePath);
        ArgumentException.ThrowIfNullOrEmpty(gitDirectory);
        ArgumentException.ThrowIfNullOrEmpty(commonDirectory);
        WorktreePath = worktreePath;
        GitDirectory = gitDirectory;
        CommonDirectory = commonDirectory;
        ObjectFormat = objectFormat;
    }

    /// <summary>The top folder of the worktree.</summary>
    public string WorktreePath { get; }

    /// <summary>This worktree's Git folder.</summary>
    public string GitDirectory { get; }

    /// <summary>
    /// The Git folder every worktree of the repository shares. Linked worktrees have the same
    /// one, so JitHub uses it to allow one change at a time per repository.
    /// </summary>
    public string CommonDirectory { get; }

    /// <summary>Whether this is a linked worktree rather than the main one.</summary>
    public bool IsLinkedWorktree => !string.Equals(GitDirectory, CommonDirectory, StringComparison.OrdinalIgnoreCase);

    /// <summary>How the repository names its objects.</summary>
    public GitObjectFormat ObjectFormat { get; }
}
