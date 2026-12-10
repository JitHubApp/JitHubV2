namespace JitHub.Git.Discovery;

/// <summary>The result of looking for Git.</summary>
public sealed class GitDiscoveryResult
{
    /// <summary>Creates a result.</summary>
    /// <param name="status">What was found.</param>
    /// <param name="installation">
    /// The program to use when <paramref name="status"/> is <see cref="GitDiscoveryStatus.Ready"/>;
    /// otherwise the first program found, or null when none was.
    /// </param>
    public GitDiscoveryResult(GitDiscoveryStatus status, GitInstallation? installation)
    {
        if (status == GitDiscoveryStatus.Missing ? installation is not null : installation is null)
        {
            throw new ArgumentException(
                "A missing Git has no installation, and every other result has one.",
                nameof(installation));
        }

        Status = status;
        Installation = installation;
    }

    /// <summary>What was found.</summary>
    public GitDiscoveryStatus Status { get; }

    /// <summary>
    /// The program to use when <see cref="Status"/> is <see cref="GitDiscoveryStatus.Ready"/>;
    /// otherwise the first program found, which the setup page names. Null when Git is missing.
    /// </summary>
    public GitInstallation? Installation { get; }
}
