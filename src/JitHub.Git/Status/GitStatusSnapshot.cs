namespace JitHub.Git.Status;

/// <summary>A worktree's status at one moment. Each refresh replaces the whole snapshot.</summary>
public sealed class GitStatusSnapshot
{
    /// <summary>Creates a snapshot.</summary>
    public GitStatusSnapshot(GitBranchStatus branch, int stashCount, IReadOnlyList<GitStatusEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(branch);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentOutOfRangeException.ThrowIfNegative(stashCount);
        Branch = branch;
        StashCount = stashCount;
        Entries = entries;
    }

    /// <summary>The current branch and how it compares with its upstream.</summary>
    public GitBranchStatus Branch { get; }

    /// <summary>How many stashes the repository has.</summary>
    public int StashCount { get; }

    /// <summary>The changed, conflicted, untracked and ignored files, in Git's order.</summary>
    public IReadOnlyList<GitStatusEntry> Entries { get; }
}
