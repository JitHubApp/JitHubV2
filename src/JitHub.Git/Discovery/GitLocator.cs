using JitHub.Git.Discovery.Internal;
using JitHub.Git.Processes.Internal;

namespace JitHub.Git.Discovery;

/// <summary>
/// Finds Git for Windows. It looks at the program chosen in JitHub's settings, the Git for
/// Windows registry entry, then absolute folders in <c>PATH</c>, and uses the first supported
/// one. JitHub never downloads or installs Git; the setup page links to the official download.
/// </summary>
/// <remarks>
/// Look again when JitHub starts, when the chosen program file changes, and when the window
/// becomes active after Git was missing. <c>PATH</c> is reread from the registry each time.
/// </remarks>
public sealed class GitLocator
{
    private readonly IGitInstallationSources _sources;
    private readonly GitVersionProbe _probe;

    /// <summary>Creates a locator.</summary>
    /// <param name="timeProvider">The clock for the version check's time limit.</param>
    public GitLocator(TimeProvider timeProvider)
        : this(
            new WindowsGitInstallationSources(),
            new GitVersionProbe(
                new WindowsGitProcessRunner(timeProvider),
                ProcessGitHostEnvironment.Instance,
                AppContext.BaseDirectory))
    {
    }

    internal GitLocator(IGitInstallationSources sources, GitVersionProbe probe)
    {
        _sources = sources;
        _probe = probe;
    }

    /// <summary>Looks for Git.</summary>
    /// <param name="configuredExecutablePath">The program chosen in JitHub's settings, if any.</param>
    /// <param name="cancellationToken">Stops looking.</param>
    public async Task<GitDiscoveryResult> LocateAsync(string? configuredExecutablePath, CancellationToken cancellationToken)
    {
        GitInstallation? firstFound = null;
        GitDiscoveryStatus firstStatus = GitDiscoveryStatus.Missing;
        foreach (GitCandidate candidate in GitCandidateList.Build(configuredExecutablePath, _sources))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_sources.FileExists(candidate.ExecutablePath))
            {
                continue;
            }

            GitVersion? version = await _probe.ReadVersionAsync(candidate.ExecutablePath, cancellationToken).ConfigureAwait(false);
            if (version is null)
            {
                continue;
            }

            GitInstallation installation = new(candidate.ExecutablePath, version, candidate.Source);
            GitVersionSupport support = GitVersionPolicy.Evaluate(version);
            if (support == GitVersionSupport.Supported)
            {
                return new GitDiscoveryResult(GitDiscoveryStatus.Ready, installation);
            }

            if (firstFound is null)
            {
                firstFound = installation;
                firstStatus = support == GitVersionSupport.UpdateRequired
                    ? GitDiscoveryStatus.UpdateRequired
                    : GitDiscoveryStatus.NotGitForWindows;
            }
        }

        return new GitDiscoveryResult(firstStatus, firstFound);
    }
}
