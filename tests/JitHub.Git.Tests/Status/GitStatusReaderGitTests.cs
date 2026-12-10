using JitHub.Git.Status;
using JitHub.Git.Tests.TestSupport;
using JitHub.Git.TestSupport;
using Xunit;

namespace JitHub.Git.Tests.Status;

/// <summary>Status read from real repositories.</summary>
[Trait(GitIntegrationSettings.TraitName, GitIntegrationSettings.TraitValue)]
public sealed class GitStatusReaderGitTests
{
    [GitIntegrationFact]
    public async Task ReadAsync_ReadsEveryKindOfChange()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();
        repository.WriteFile("tracked.txt", "one\n");
        repository.WriteFile("rename me.txt", "content long enough for Git to see that this file was renamed\n");
        repository.WriteFile("delete.txt", "gone soon\n");
        repository.CommitAll("first");
        repository.WriteFile("tracked.txt", "two\n");
        repository.Git("mv", "rename me.txt", "renamed.txt");
        repository.Git("rm", "--quiet", "delete.txt");
        repository.WriteFile("added.txt", "new\n");
        repository.Git("add", "added.txt");
        repository.WriteFile("folder/naïve 名前.txt", "untracked\n");

        GitStatusSnapshot snapshot = await Reader(repository).ReadAsync(Worktree(repository), CancellationToken.None);

        Assert.Equal("main", snapshot.Branch.HeadName);
        Assert.Equal(repository.Git("rev-parse", "HEAD").Trim(), snapshot.Branch.CommitId);
        Assert.Null(snapshot.Branch.Upstream);
        Dictionary<string, GitStatusEntry> entries = snapshot.Entries.ToDictionary(static entry => entry.Path);
        Assert.Equal(5, entries.Count);
        AssertEntry(entries["tracked.txt"], GitStatusEntryKind.Changed, GitChange.None, GitChange.Modified);
        AssertEntry(entries["renamed.txt"], GitStatusEntryKind.RenamedOrCopied, GitChange.Renamed, GitChange.None);
        Assert.Equal("rename me.txt", entries["renamed.txt"].OriginalPath);
        AssertEntry(entries["delete.txt"], GitStatusEntryKind.Changed, GitChange.Deleted, GitChange.None);
        AssertEntry(entries["added.txt"], GitStatusEntryKind.Changed, GitChange.Added, GitChange.None);
        AssertEntry(entries["folder/naïve 名前.txt"], GitStatusEntryKind.Untracked, GitChange.None, GitChange.None);
    }

    [GitIntegrationFact]
    public async Task ReadAsync_ReadsUpstreamCountsAndStashes()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();
        repository.WriteFile("a.txt", "a\n");
        repository.CommitAll("first");
        repository.Git("branch", "base");
        repository.WriteFile("a.txt", "b\n");
        repository.CommitAll("second");
        repository.Git("branch", "--quiet", "--set-upstream-to=base");
        repository.WriteFile("a.txt", "stashed\n");
        repository.Git("stash", "push", "--quiet", "--message", "work");

        GitStatusSnapshot snapshot = await Reader(repository).ReadAsync(Worktree(repository), CancellationToken.None);

        Assert.Equal("base", snapshot.Branch.Upstream);
        Assert.Equal(1, snapshot.Branch.Ahead);
        Assert.Equal(0, snapshot.Branch.Behind);
        Assert.Equal(1, snapshot.StashCount);
        Assert.Empty(snapshot.Entries);
    }

    [GitIntegrationFact]
    public async Task ReadAsync_ReadsANewRepository()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();

        GitStatusSnapshot snapshot = await Reader(repository).ReadAsync(Worktree(repository), CancellationToken.None);

        Assert.Null(snapshot.Branch.CommitId);
        Assert.Equal("main", snapshot.Branch.HeadName);
        Assert.Empty(snapshot.Entries);
    }

    [GitIntegrationFact]
    public async Task ReadInBackgroundAsync_ShowsUntrackedFoldersAndLeavesTheIndexAlone()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();
        string tracked = repository.WriteFile("tracked.txt", "same\n");
        repository.CommitAll("first");
        repository.WriteFile("folder/one.txt", "1\n");
        repository.WriteFile("folder/two.txt", "2\n");
        File.SetLastWriteTimeUtc(tracked, DateTime.UtcNow.AddHours(1));
        string index = Path.Combine(repository.Path, ".git", "index");
        byte[] indexBefore = File.ReadAllBytes(index);

        GitBackgroundStatus background = await Reader(repository).ReadInBackgroundAsync(Worktree(repository), CancellationToken.None);

        Assert.False(background.IsPaused);
        GitStatusEntry folder = Assert.Single(background.Snapshot!.Entries);
        Assert.Equal("folder/", folder.Path);
        Assert.Equal(indexBefore, File.ReadAllBytes(index));

        // Control: a status the user opens may refresh the index.
        await Reader(repository).ReadAsync(Worktree(repository), CancellationToken.None);
        Assert.NotEqual(indexBefore, File.ReadAllBytes(index));
    }

    [GitIntegrationFact]
    public async Task ReadInBackgroundAsync_PausesInsteadOfRunningTheRepositorysFilter()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();
        string marker = repository.ScratchPath("filter-ran");
        repository.Git("config", "filter.crypt.clean", $"echo ran >> '{marker}'; cat");
        repository.WriteFile(".gitattributes", "*.secret filter=crypt\n");
        string secret = repository.WriteFile("data.secret", "hidden\n");
        repository.CommitAll("first");
        File.Delete(marker);

        // A new modified time with the same content makes status compare the content through the filter.
        File.SetLastWriteTimeUtc(secret, DateTime.UtcNow.AddHours(1));

        GitBackgroundStatus background = await Reader(repository).ReadInBackgroundAsync(Worktree(repository), CancellationToken.None);

        Assert.True(background.IsPaused);
        Assert.Equal("filter.crypt.clean", Assert.Single(background.Commands.Settings).Name);
        Assert.False(File.Exists(marker));

        // Control: the status the user opens runs the filter, so the check above is meaningful.
        GitStatusSnapshot snapshot = await Reader(repository).ReadAsync(Worktree(repository), CancellationToken.None);
        Assert.True(File.Exists(marker));
        Assert.Empty(snapshot.Entries);
    }

    [GitIntegrationFact]
    public async Task ReadInBackgroundAsync_RunsWithTheStandardGitLfsFilter()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();
        repository.Git("config", "filter.lfs.clean", "git-lfs clean -- %f");
        repository.Git("config", "filter.lfs.smudge", "git-lfs smudge -- %f");
        repository.Git("config", "filter.lfs.process", "git-lfs filter-process");
        repository.Git("config", "filter.lfs.required", "true");

        GitBackgroundStatus background = await Reader(repository).ReadInBackgroundAsync(Worktree(repository), CancellationToken.None);

        Assert.False(background.IsPaused);
        Assert.Empty(background.Commands.Settings);
    }

    private static GitStatusReader Reader(TemporaryGitRepository repository) => new(TestEngines.Real(repository));

    private static GitWorktree Worktree(TemporaryGitRepository repository) => new(repository.Path, isOwnershipApproved: false);

    private static void AssertEntry(GitStatusEntry entry, GitStatusEntryKind kind, GitChange index, GitChange worktree)
    {
        Assert.Equal(kind, entry.Kind);
        Assert.Equal(index, entry.IndexChange);
        Assert.Equal(worktree, entry.WorktreeChange);
    }
}
