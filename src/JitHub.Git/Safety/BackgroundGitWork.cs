namespace JitHub.Git.Safety;

/// <summary>Git work JitHub does automatically, which repository settings can pause.</summary>
public enum BackgroundGitWork
{
    /// <summary>Automatic status.</summary>
    Status,

    /// <summary>Automatic fetch.</summary>
    Fetch,
}
