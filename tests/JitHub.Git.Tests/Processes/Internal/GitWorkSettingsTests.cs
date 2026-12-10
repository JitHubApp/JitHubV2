using JitHub.Git.Processes.Internal;
using Xunit;

namespace JitHub.Git.Tests.Processes.Internal;

public sealed class GitWorkSettingsTests
{
    [Fact]
    public void Background_TurnsOffFileMonitoringAndHooks()
    {
        Assert.Equal(
            [new("core.fsmonitor", "false"), new("core.hooksPath", "/dev/null")],
            GitWorkSettings.For(GitWorkKind.Background, approvedDirectory: null));
    }

    [Fact]
    public void Read_TurnsOffSignatureChecks()
    {
        Assert.Equal(
            [new("log.showSignature", "false")],
            GitWorkSettings.For(GitWorkKind.Read, approvedDirectory: null));
    }

    [Fact]
    public void Change_LeavesTheUsersSettingsAlone()
    {
        Assert.Empty(GitWorkSettings.For(GitWorkKind.Change, approvedDirectory: null));
    }

    [Fact]
    public void ApprovedDirectory_TrustsOnlyThatExactPathForEveryKind()
    {
        foreach (GitWorkKind kind in Enum.GetValues<GitWorkKind>())
        {
            IReadOnlyList<KeyValuePair<string, string>> settings = GitWorkSettings.For(kind, @"D:\Shared\repo");

            Assert.Equal(new KeyValuePair<string, string>("safe.directory", "D:/Shared/repo"), settings[^1]);
            Assert.Single(settings, static setting => setting.Key == "safe.directory");
        }
    }
}
