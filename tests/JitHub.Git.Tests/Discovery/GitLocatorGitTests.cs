using JitHub.Git.Discovery;
using JitHub.Git.Tests.TestSupport;
using JitHub.Git.TestSupport;
using Xunit;

namespace JitHub.Git.Tests.Discovery;

/// <summary>Finding the Git installed on this computer.</summary>
[Trait(GitIntegrationSettings.TraitName, GitIntegrationSettings.TraitValue)]
public sealed class GitLocatorGitTests
{
    [GitIntegrationFact]
    public async Task LocateAsync_FindsTheConfiguredGit()
    {
        GitDiscoveryResult result = await new GitLocator(TimeProvider.System)
            .LocateAsync(GitIntegrationSettings.ExecutablePath, CancellationToken.None);

        AssertFoundGitForWindows(result);
        if (result.Status == GitDiscoveryStatus.UpdateRequired)
        {
            Assert.Equal(GitInstallationSource.Setting, result.Installation!.Source);
        }
    }

    [GitIntegrationFact]
    public async Task LocateAsync_FindsGitWithoutASetting()
    {
        GitDiscoveryResult result = await new GitLocator(TimeProvider.System).LocateAsync(null, CancellationToken.None);

        AssertFoundGitForWindows(result);
        Assert.NotEqual(GitInstallationSource.Setting, result.Installation!.Source);
    }

    private static void AssertFoundGitForWindows(GitDiscoveryResult result)
    {
        Assert.Contains(result.Status, (GitDiscoveryStatus[])[GitDiscoveryStatus.Ready, GitDiscoveryStatus.UpdateRequired]);
        GitInstallation installation = result.Installation!;
        Assert.True(File.Exists(installation.ExecutablePath));
        Assert.True(installation.Version.IsGitForWindows);
        Assert.Equal(
            result.Status == GitDiscoveryStatus.Ready,
            installation.Version.CompareTo(GitVersionPolicy.MinimumSupported) >= 0);
    }
}
