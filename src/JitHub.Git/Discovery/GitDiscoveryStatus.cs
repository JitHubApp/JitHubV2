namespace JitHub.Git.Discovery;

/// <summary>What JitHub found when it looked for Git.</summary>
public enum GitDiscoveryStatus
{
    /// <summary>A supported Git for Windows was found.</summary>
    Ready,

    /// <summary>No Git program that runs was found.</summary>
    Missing,

    /// <summary>Only Git for Windows versions before the minimum were found.</summary>
    UpdateRequired,

    /// <summary>Only Git programs that aren't Git for Windows were found.</summary>
    NotGitForWindows,
}
