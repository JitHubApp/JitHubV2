using JitHub.Git.Discovery;
using Xunit;

namespace JitHub.Git.Tests.Discovery;

public sealed class GitDiscoveryResultTests
{
    private static readonly GitInstallation Installation = new(
        @"C:\Program Files\Git\cmd\git.exe",
        GitVersionPolicy.MinimumSupported,
        GitInstallationSource.Registry);

    [Theory]
    [InlineData(GitDiscoveryStatus.Ready)]
    [InlineData(GitDiscoveryStatus.UpdateRequired)]
    [InlineData(GitDiscoveryStatus.NotGitForWindows)]
    public void Constructor_RequiresTheInstallationThatWasFound(GitDiscoveryStatus status)
    {
        Assert.Same(Installation, new GitDiscoveryResult(status, Installation).Installation);
        Assert.Throws<ArgumentException>(() => new GitDiscoveryResult(status, null));
    }

    [Fact]
    public void Constructor_RequiresNoInstallationWhenGitIsMissing()
    {
        Assert.Null(new GitDiscoveryResult(GitDiscoveryStatus.Missing, null).Installation);
        Assert.Throws<ArgumentException>(() => new GitDiscoveryResult(GitDiscoveryStatus.Missing, Installation));
    }

    [Fact]
    public void Installation_RequiresAFullyQualifiedPath()
    {
        Assert.Throws<ArgumentException>(() => new GitInstallation("git.exe", GitVersionPolicy.MinimumSupported, GitInstallationSource.Path));
    }
}
