namespace JitHub.Git.Status;

/// <summary>One side of a status code: what changed in the index or in the working folder.</summary>
public enum GitChange
{
    /// <summary>Not changed (<c>.</c>).</summary>
    None,

    /// <summary>Modified (<c>M</c>).</summary>
    Modified,

    /// <summary>The file type changed, such as a file becoming a symbolic link (<c>T</c>).</summary>
    TypeChanged,

    /// <summary>Added (<c>A</c>).</summary>
    Added,

    /// <summary>Deleted (<c>D</c>).</summary>
    Deleted,

    /// <summary>Renamed (<c>R</c>).</summary>
    Renamed,

    /// <summary>Copied (<c>C</c>).</summary>
    Copied,

    /// <summary>Updated but unmerged (<c>U</c>).</summary>
    Unmerged,
}
