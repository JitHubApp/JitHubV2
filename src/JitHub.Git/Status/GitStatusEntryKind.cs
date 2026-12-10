namespace JitHub.Git.Status;

/// <summary>The kind of a status entry.</summary>
public enum GitStatusEntryKind
{
    /// <summary>A tracked file with changes.</summary>
    Changed,

    /// <summary>A tracked file that was renamed or copied.</summary>
    RenamedOrCopied,

    /// <summary>A file with a merge conflict.</summary>
    Unmerged,

    /// <summary>A file Git doesn't track.</summary>
    Untracked,

    /// <summary>A file Git ignores.</summary>
    Ignored,
}
