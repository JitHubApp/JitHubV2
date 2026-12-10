namespace JitHub.Git.Discovery;

/// <summary>
/// The oldest Git JitHub runs. Git for Windows 2.56.1 fixes six security flaws, and one of them
/// can run an attacker's code during a clone. Checking Git's security releases, and raising
/// this minimum when one ships, is a JitHub release step.
/// </summary>
public static class GitVersionPolicy
{
    /// <summary>The oldest supported version: Git for Windows 2.56.1.windows.1.</summary>
    public static GitVersion MinimumSupported { get; } = new(2, 56, 1, releaseCandidate: null, windowsBuild: 1);

    /// <summary>Says whether JitHub may run this Git.</summary>
    public static GitVersionSupport Evaluate(GitVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        if (!version.IsGitForWindows)
        {
            return GitVersionSupport.NotGitForWindows;
        }

        return version.CompareTo(MinimumSupported) >= 0
            ? GitVersionSupport.Supported
            : GitVersionSupport.UpdateRequired;
    }
}
