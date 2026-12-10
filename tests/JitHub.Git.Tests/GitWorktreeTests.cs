using Xunit;

namespace JitHub.Git.Tests;

public sealed class GitWorktreeTests
{
    [Fact]
    public void ApprovedDirectory_IsThePathOnlyWhenTheUserApprovedIt()
    {
        Assert.Equal(@"D:\Shared\repo", new GitWorktree(@"D:\Shared\repo", isOwnershipApproved: true).ApprovedDirectory);
        Assert.Null(new GitWorktree(@"D:\Shared\repo", isOwnershipApproved: false).ApprovedDirectory);
    }

    [Theory]
    [InlineData("")]
    [InlineData("repo")]
    [InlineData(@"..\repo")]
    [InlineData("C:repo")]
    public void Constructor_RequiresAFullyQualifiedPath(string path)
    {
        Assert.Throws<ArgumentException>(() => new GitWorktree(path, isOwnershipApproved: false));
    }
}
