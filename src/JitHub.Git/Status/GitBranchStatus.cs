namespace JitHub.Git.Status;

/// <summary>The current branch and how it compares with its upstream.</summary>
public sealed class GitBranchStatus
{
    /// <summary>Creates a branch status.</summary>
    /// <param name="commitId">The current commit, or null before the first commit.</param>
    /// <param name="headName">The branch name, or null when HEAD is detached.</param>
    /// <param name="upstream">The upstream branch, if one is set.</param>
    /// <param name="ahead">Commits not on the upstream, when it exists.</param>
    /// <param name="behind">Upstream commits not on this branch, when it exists.</param>
    public GitBranchStatus(string? commitId, string? headName, string? upstream, int? ahead, int? behind)
    {
        CommitId = commitId;
        HeadName = headName;
        Upstream = upstream;
        Ahead = ahead;
        Behind = behind;
    }

    /// <summary>The current commit, or null before the first commit.</summary>
    public string? CommitId { get; }

    /// <summary>The branch name, or null when HEAD is detached.</summary>
    public string? HeadName { get; }

    /// <summary>Whether HEAD is detached from any branch.</summary>
    public bool IsDetached => HeadName is null;

    /// <summary>The upstream branch, if one is set.</summary>
    public string? Upstream { get; }

    /// <summary>Commits not on the upstream. Null when there's no upstream or it's gone.</summary>
    public int? Ahead { get; }

    /// <summary>Upstream commits not on this branch. Null when there's no upstream or it's gone.</summary>
    public int? Behind { get; }
}
