using JitHub.Git.Discovery;
using Xunit;

namespace JitHub.Git.Tests.Discovery;

public sealed class GitVersionTests
{
    [Theory]
    [InlineData("git version 2.56.1.windows.1\n", 2, 56, 1, null, 1)]
    [InlineData("git version 2.55.0.windows.5", 2, 55, 0, null, 5)]
    [InlineData("2.57.0-rc1.windows.1", 2, 57, 0, 1, 1)]
    [InlineData("git version 2.43.0", 2, 43, 0, null, null)]
    [InlineData("git version 2.39.3 (Apple Git-146)", 2, 39, 3, null, null)]
    public void TryParse_ReadsGitsVersionOutput(string text, int major, int minor, int patch, int? candidate, int? windows)
    {
        Assert.True(GitVersion.TryParse(text, out GitVersion? version));
        Assert.Equal(major, version.Major);
        Assert.Equal(minor, version.Minor);
        Assert.Equal(patch, version.Patch);
        Assert.Equal(candidate, version.ReleaseCandidate);
        Assert.Equal(windows, version.WindowsBuild);
        Assert.Equal(windows is not null, version.IsGitForWindows);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("git version")]
    [InlineData("git version 2.56")]
    [InlineData("hub version 2.56.1")]
    [InlineData("git version 2.56.1.windows")]
    [InlineData("git version 99999999999.0.0")]
    public void TryParse_RejectsOtherText(string? text)
    {
        Assert.False(GitVersion.TryParse(text, out GitVersion? version));
        Assert.Null(version);
    }

    [Theory]
    [InlineData("2.56.1.windows.1", "2.56.1.windows.2")]
    [InlineData("2.56.1-rc2.windows.1", "2.56.1.windows.1")]
    [InlineData("2.56.0.windows.9", "2.56.1.windows.1")]
    [InlineData("2.9.9.windows.1", "2.10.0.windows.1")]
    [InlineData("2.56.1", "2.56.1.windows.1")]
    public void CompareTo_OrdersOlderFirst(string older, string newer)
    {
        Assert.True(GitVersion.TryParse(older, out GitVersion? first));
        Assert.True(GitVersion.TryParse(newer, out GitVersion? second));
        Assert.True(first.CompareTo(second) < 0);
        Assert.True(second.CompareTo(first) > 0);
        Assert.NotEqual(first, second);
    }

    [Theory]
    [InlineData("2.56.1.windows.1")]
    [InlineData("2.57.0-rc1.windows.3")]
    [InlineData("2.43.0")]
    public void ToString_UsesGitsFormat(string text)
    {
        Assert.True(GitVersion.TryParse(text, out GitVersion? version));
        Assert.Equal(text, version.ToString());
        Assert.True(GitVersion.TryParse(version.ToString(), out GitVersion? again));
        Assert.Equal(version, again);
        Assert.Equal(version.GetHashCode(), again.GetHashCode());
    }
}
