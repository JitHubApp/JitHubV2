namespace JitHub.Git.Status;

/// <summary>One file in a status snapshot.</summary>
public sealed class GitStatusEntry
{
    /// <summary>Creates an entry.</summary>
    /// <param name="kind">The kind of entry.</param>
    /// <param name="path">The path from the top of the worktree, with forward slashes.</param>
    /// <param name="originalPath">The path before a rename or copy, if any.</param>
    /// <param name="indexChange">What changed in the index. For a conflict, the first side.</param>
    /// <param name="worktreeChange">What changed in the working folder. For a conflict, the second side.</param>
    /// <param name="submodule">The submodule's state when the entry is a submodule.</param>
    /// <param name="indexObjectId">The object ID in the index, when Git reports one.</param>
    public GitStatusEntry(
        GitStatusEntryKind kind,
        string path,
        string? originalPath,
        GitChange indexChange,
        GitChange worktreeChange,
        GitSubmoduleState? submodule,
        string? indexObjectId)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Kind = kind;
        Path = path;
        OriginalPath = originalPath;
        IndexChange = indexChange;
        WorktreeChange = worktreeChange;
        Submodule = submodule;
        IndexObjectId = indexObjectId;
    }

    /// <summary>The kind of entry.</summary>
    public GitStatusEntryKind Kind { get; }

    /// <summary>The path from the top of the worktree, with forward slashes.</summary>
    public string Path { get; }

    /// <summary>The path before a rename or copy, if any.</summary>
    public string? OriginalPath { get; }

    /// <summary>What changed in the index. For a conflict, the first side.</summary>
    public GitChange IndexChange { get; }

    /// <summary>What changed in the working folder. For a conflict, the second side.</summary>
    public GitChange WorktreeChange { get; }

    /// <summary>The submodule's state when the entry is a submodule; otherwise null.</summary>
    public GitSubmoduleState? Submodule { get; }

    /// <summary>
    /// The object ID in the index, when Git reports one. Its length depends on the repository's
    /// object format.
    /// </summary>
    public string? IndexObjectId { get; }
}
