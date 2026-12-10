using JitHub.Git.Processes;
using JitHub.Git.Processes.Internal;
using JitHub.Git.Repositories;
using JitHub.Git.Tests.TestSupport;
using Xunit;

namespace JitHub.Git.Tests.Repositories;

public sealed class GitRepositoryLayoutReaderTests
{
    private static readonly GitWorktree Worktree = new(@"C:\repo\src", isOwnershipApproved: false);

    [Fact]
    public async Task ReadAsync_ReadsTheMainWorktree()
    {
        GitRepositoryLayout? layout = await Read(FakeGitProcessRunner.Exited(0, "C:/repo\nC:/repo/.git\nC:/repo/.git\nsha1\n"));

        Assert.NotNull(layout);
        Assert.Equal(@"C:\repo", layout.WorktreePath);
        Assert.Equal(@"C:\repo\.git", layout.GitDirectory);
        Assert.Equal(@"C:\repo\.git", layout.CommonDirectory);
        Assert.False(layout.IsLinkedWorktree);
        Assert.Equal(GitObjectFormat.Sha1, layout.ObjectFormat);
    }

    [Fact]
    public async Task ReadAsync_ReadsALinkedWorktreeWithWindowsLineEndings()
    {
        GitRepositoryLayout? layout = await Read(FakeGitProcessRunner.Exited(
            0,
            "D:/work/feature\r\nC:/repo/.git/worktrees/feature\r\nC:/repo/.git\r\nsha256\r\n"));

        Assert.NotNull(layout);
        Assert.Equal(@"D:\work\feature", layout.WorktreePath);
        Assert.Equal(@"C:\repo\.git\worktrees\feature", layout.GitDirectory);
        Assert.True(layout.IsLinkedWorktree);
        Assert.Equal(GitObjectFormat.Sha256, layout.ObjectFormat);
    }

    [Fact]
    public async Task ReadAsync_ReturnsNullOutsideAWorktree()
    {
        Assert.Null(await Read(FakeGitProcessRunner.Exited(128, "", "fatal: not a git repository")));
    }

    [Fact]
    public async Task ReadAsync_ReportsOtherErrorsWithoutGitsOutput()
    {
        GitCommandException exception = await Assert.ThrowsAsync<GitCommandException>(
            () => Read(FakeGitProcessRunner.Exited(1, "", "error: something")));

        Assert.Equal(GitCommandFailure.ExitCode, exception.Failure);
        Assert.Equal(1, exception.ExitCode);
    }

    [Theory]
    [InlineData("C:/repo\nC:/repo/.git\nsha1\n")]
    [InlineData("C:/repo\nC:/repo/.git\nC:/repo/.git\nsha3\n")]
    [InlineData("")]
    public async Task ReadAsync_ReportsOutputItCantRead(string output)
    {
        GitCommandException exception = await Assert.ThrowsAsync<GitCommandException>(
            () => Read(FakeGitProcessRunner.Exited(0, output)));

        Assert.Equal(GitCommandFailure.UnexpectedOutput, exception.Failure);
    }

    private static Task<GitRepositoryLayout?> Read(GitProcessResult result)
    {
        FakeGitProcessRunner runner = new(_ => result);
        return new GitRepositoryLayoutReader(TestEngines.WithRunner(runner)).ReadAsync(Worktree, CancellationToken.None);
    }
}
