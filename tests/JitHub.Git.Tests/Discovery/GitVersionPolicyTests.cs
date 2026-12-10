using JitHub.Git.Discovery;
using Xunit;

namespace JitHub.Git.Tests.Discovery;

public sealed class GitVersionPolicyTests
{
    [Fact]
    public void MinimumSupported_IsGitForWindows2561()
    {
        Assert.Equal("2.56.1.windows.1", GitVersionPolicy.MinimumSupported.ToString());
    }

    [Theory]
    [InlineData("2.56.1.windows.1", GitVersionSupport.Supported)]
    [InlineData("2.56.1.windows.2", GitVersionSupport.Supported)]
    [InlineData("2.57.0-rc0.windows.1", GitVersionSupport.Supported)]
    [InlineData("3.0.0.windows.1", GitVersionSupport.Supported)]
    [InlineData("2.56.1-rc1.windows.1", GitVersionSupport.UpdateRequired)]
    [InlineData("2.56.0.windows.1", GitVersionSupport.UpdateRequired)]
    [InlineData("2.55.0.windows.5", GitVersionSupport.UpdateRequired)]
    [InlineData("2.56.1", GitVersionSupport.NotGitForWindows)]
    [InlineData("2.99.0", GitVersionSupport.NotGitForWindows)]
    public void Evaluate_AcceptsOnlyGitForWindowsFromTheMinimum(string text, GitVersionSupport expected)
    {
        Assert.True(GitVersion.TryParse(text, out GitVersion? version));
        Assert.Equal(expected, GitVersionPolicy.Evaluate(version));
    }
}
