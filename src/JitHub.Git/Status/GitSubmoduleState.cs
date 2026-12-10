namespace JitHub.Git.Status;

/// <summary>How a submodule entry changed.</summary>
public sealed class GitSubmoduleState
{
    /// <summary>Creates a submodule state.</summary>
    public GitSubmoduleState(bool commitChanged, bool hasTrackedChanges, bool hasUntrackedFiles)
    {
        CommitChanged = commitChanged;
        HasTrackedChanges = hasTrackedChanges;
        HasUntrackedFiles = hasUntrackedFiles;
    }

    /// <summary>The submodule points to a different commit.</summary>
    public bool CommitChanged { get; }

    /// <summary>The submodule has changes to tracked files.</summary>
    public bool HasTrackedChanges { get; }

    /// <summary>The submodule has untracked files.</summary>
    public bool HasUntrackedFiles { get; }
}
