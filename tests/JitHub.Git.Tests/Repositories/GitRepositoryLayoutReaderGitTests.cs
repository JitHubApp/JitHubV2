using JitHub.Git.Repositories;
using JitHub.Git.Tests.TestSupport;
using JitHub.Git.TestSupport;
using Xunit;

namespace JitHub.Git.Tests.Repositories;

/// <summary>Layouts read from real repositories.</summary>
[Trait(GitIntegrationSettings.TraitName, GitIntegrationSettings.TraitValue)]
public sealed class GitRepositoryLayoutReaderGitTests
{
    [GitIntegrationFact]
    public async Task ReadAsync_FindsTheTopOfTheWorktreeFromASubfolder()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();
        repository.WriteFile("marker.txt", "main\n");
        Directory.CreateDirectory(Path.Combine(repository.Path, "src", "deep"));

        GitRepositoryLayout? layout = await Read(repository, Path.Combine(repository.Path, "src", "deep"));

        Assert.NotNull(layout);
        Assert.True(File.Exists(Path.Combine(layout.WorktreePath, "marker.txt")));
        Assert.DoesNotContain('/', layout.WorktreePath);
        Assert.Equal(Path.Combine(layout.WorktreePath, ".git"), layout.GitDirectory, ignoreCase: true);
        Assert.Equal(layout.GitDirectory, layout.CommonDirectory);
        Assert.False(layout.IsLinkedWorktree);
        Assert.Equal(GitObjectFormat.Sha1, layout.ObjectFormat);
    }

    [GitIntegrationFact]
    public async Task ReadAsync_ReadsALinkedWorktree()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();
        repository.WriteFile("a.txt", "a\n");
        repository.CommitAll("first");
        string linked = Path.Combine(repository.Root, "linked");
        repository.Git("worktree", "add", "--quiet", "-b", "feature", linked);
        File.WriteAllText(Path.Combine(linked, "marker.txt"), "linked\n");

        GitRepositoryLayout? main = await Read(repository, repository.Path);
        GitRepositoryLayout? layout = await Read(repository, linked);

        Assert.NotNull(main);
        Assert.NotNull(layout);
        Assert.True(layout.IsLinkedWorktree);
        Assert.True(File.Exists(Path.Combine(layout.WorktreePath, "marker.txt")));
        Assert.Equal(main.GitDirectory, layout.CommonDirectory, ignoreCase: true);
    }

    [GitIntegrationFact]
    public async Task ReadAsync_ReadsASha256Repository()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create(objectFormat: "sha256");

        GitRepositoryLayout? layout = await Read(repository, repository.Path);

        Assert.Equal(GitObjectFormat.Sha256, layout?.ObjectFormat);
    }

    [GitIntegrationFact]
    public async Task ReadAsync_ReturnsNullOutsideARepository()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();

        Assert.Null(await Read(repository, repository.HomeDirectory));
    }

    private static Task<GitRepositoryLayout?> Read(TemporaryGitRepository repository, string folder) =>
        new GitRepositoryLayoutReader(TestEngines.Real(repository))
            .ReadAsync(new GitWorktree(folder, isOwnershipApproved: false), CancellationToken.None);
}
