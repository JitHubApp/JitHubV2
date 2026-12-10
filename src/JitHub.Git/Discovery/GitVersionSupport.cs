namespace JitHub.Git.Discovery;

/// <summary>Whether JitHub may run a Git version.</summary>
public enum GitVersionSupport
{
    /// <summary>Git for Windows at or after the minimum version.</summary>
    Supported,

    /// <summary>Git for Windows before the minimum version.</summary>
    UpdateRequired,

    /// <summary>A Git that isn't Git for Windows.</summary>
    NotGitForWindows,
}
