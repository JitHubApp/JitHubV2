using JitHub.Git.Safety;
using JitHub.Git.Tests.TestSupport;
using JitHub.Git.TestSupport;
using Xunit;

namespace JitHub.Git.Tests.Safety;

/// <summary>Settings read from real repositories.</summary>
[Trait(GitIntegrationSettings.TraitName, GitIntegrationSettings.TraitValue)]
public sealed class RepositoryCommandInspectorGitTests
{
    [GitIntegrationFact]
    public async Task InspectAsync_FindsRepositorySettingsAndSettingsTheyInclude()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();
        repository.Git("config", "credential.helper", "store");
        repository.WriteFile(Path.Combine(".git", "extra.config"), "[filter \"included\"]\n\tclean = cat\n");
        repository.Git("config", "include.path", "extra.config");

        RepositoryCommandReport report = await Inspect(repository);

        Assert.Collection(
            report.Settings,
            setting =>
            {
                Assert.Equal("credential.helper", setting.Name);
                Assert.Equal(BackgroundGitWork.Fetch, setting.Pauses);
            },
            setting =>
            {
                Assert.Equal("filter.included.clean", setting.Name);
                Assert.Equal("local", setting.Scope);
                Assert.Equal(BackgroundGitWork.Status, setting.Pauses);
            });
    }

    [GitIntegrationFact]
    public async Task InspectAsync_IgnoresTheUsersGlobalSettings()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();
        repository.Git("config", "--global", "credential.helper", "manager");
        repository.Git("config", "--global", "filter.crypt.clean", "git-crypt clean");

        RepositoryCommandReport report = await Inspect(repository);

        Assert.Empty(report.Settings);
    }

    private static Task<RepositoryCommandReport> Inspect(TemporaryGitRepository repository) =>
        new RepositoryCommandInspector(TestEngines.Real(repository))
            .InspectAsync(new GitWorktree(repository.Path, isOwnershipApproved: false), CancellationToken.None);
}
