namespace JitHub.Git.Discovery;

/// <summary>Where JitHub found a Git program, in the order it looks.</summary>
public enum GitInstallationSource
{
    /// <summary>The program chosen in JitHub's settings.</summary>
    Setting,

    /// <summary>The Git for Windows registry entry.</summary>
    Registry,

    /// <summary>An absolute folder in <c>PATH</c>.</summary>
    Path,
}
