using JitHub.Git.Safety;
using JitHub.Git.Safety.Internal;
using Xunit;

namespace JitHub.Git.Tests.Safety.Internal;

public sealed class RepositoryCommandRulesTests
{
    [Theory]
    [InlineData("filter.crypt.clean", "git-crypt clean")]
    [InlineData("filter.crypt.process", "crypt-filter")]
    [InlineData("filter.a.b.clean", "cat")]
    [InlineData("FILTER.crypt.CLEAN", "cat")]
    [InlineData("filter.lfs.clean", "git-lfs clean -- %f && touch pwned")]
    [InlineData("filter.lfs.process", "C:/Tools/git-lfs.exe filter-process")]
    [InlineData("filter.LFS.clean", "git-lfs clean -- %f")]
    public void Evaluate_PausesStatusForTheRepositorysFilters(string key, string value)
    {
        RepositoryCommandReport report = Evaluate(new GitConfigEntry("local", "file:.git/config", key, value));

        RepositoryCommandSetting setting = Assert.Single(report.Settings);
        Assert.Equal(key, setting.Name);
        Assert.Equal("local", setting.Scope);
        Assert.Equal(BackgroundGitWork.Status, setting.Pauses);
        Assert.True(report.Blocks(BackgroundGitWork.Status));
        Assert.False(report.Blocks(BackgroundGitWork.Fetch));
    }

    [Theory]
    [InlineData("filter.lfs.clean", "git-lfs clean -- %f")]
    [InlineData("filter.lfs.process", "git-lfs filter-process")]
    [InlineData("filter.lfs.smudge", "git-lfs smudge -- %f")]
    [InlineData("filter.lfs.required", "true")]
    [InlineData("filter.crypt.smudge", "git-crypt smudge")]
    [InlineData("filter.crypt.required", "true")]
    public void Evaluate_AllowsStandardGitLfsAndFilterSettingsStatusDoesntRun(string key, string value)
    {
        Assert.Empty(Evaluate(new GitConfigEntry("local", "file:.git/config", key, value)).Settings);
    }

    [Theory]
    [InlineData("core.sshcommand", "ssh -i key")]
    [InlineData("core.gitproxy", "proxy-command")]
    [InlineData("core.askpass", "askpass.exe")]
    [InlineData("credential.helper", "store")]
    [InlineData("credential.https://example.com.helper", "store")]
    [InlineData("remote.origin.uploadpack", "git-upload-pack --evil")]
    [InlineData("remote.origin.vcs", "mediawiki")]
    [InlineData("remote.my.fork.uploadpack", "x")]
    public void Evaluate_PausesFetchForTheRepositorysCommands(string key, string value)
    {
        RepositoryCommandReport report = Evaluate(new GitConfigEntry("worktree", "file:.git/config.worktree", key, value));

        RepositoryCommandSetting setting = Assert.Single(report.Settings);
        Assert.Equal(BackgroundGitWork.Fetch, setting.Pauses);
        Assert.Equal("worktree", setting.Scope);
        Assert.True(report.Blocks(BackgroundGitWork.Fetch));
        Assert.False(report.Blocks(BackgroundGitWork.Status));
    }

    [Theory]
    [InlineData("remote.origin.url", "https://github.com/o/r.git")]
    [InlineData("remote.origin.pushurl", "https://github.com/o/r.git")]
    [InlineData("core.sshcommand.extra", "x")]
    [InlineData("credential.username", "someone")]
    [InlineData("core.editor", "vim")]
    [InlineData("filter", "x")]
    [InlineData("filter.clean", "x")]
    [InlineData("filter.crypt.", "x")]
    public void Evaluate_IgnoresSettingsThatRunNothingDuringAutomaticWork(string key, string value)
    {
        Assert.Empty(Evaluate(new GitConfigEntry("local", "file:.git/config", key, value)).Settings);
    }

    [Theory]
    [InlineData("system")]
    [InlineData("global")]
    [InlineData("command")]
    public void Evaluate_IgnoresTheUsersOwnSettings(string scope)
    {
        RepositoryCommandReport report = Evaluate(
            new(scope, "file:somewhere", "filter.crypt.clean", "git-crypt clean"),
            new(scope, "file:somewhere", "credential.helper", "manager"));

        Assert.Empty(report.Settings);
    }

    [Fact]
    public void Evaluate_IgnoresSettingsThatClearAValue()
    {
        RepositoryCommandReport report = Evaluate(
            new GitConfigEntry("local", "file:.git/config", "credential.helper", ""),
            new GitConfigEntry("local", "file:.git/config", "filter.crypt.clean", null));

        Assert.Empty(report.Settings);
    }

    [Fact]
    public void Evaluate_RemovesCredentialsFromSettingNames()
    {
        RepositoryCommandReport report = Evaluate(
            new GitConfigEntry("local", "file:.git/config", "credential.https://user:hunter2@example.com.helper", "store"));

        Assert.Equal("credential.https://***@example.com.helper", Assert.Single(report.Settings).Name);
    }

    [Fact]
    public void Evaluate_KeepsGitsOrder()
    {
        RepositoryCommandReport report = Evaluate(
            new GitConfigEntry("local", "file:.git/config", "credential.helper", "store"),
            new GitConfigEntry("local", "file:.git/config", "filter.crypt.clean", "x"));

        Assert.Equal(["credential.helper", "filter.crypt.clean"], report.Settings.Select(static setting => setting.Name));
    }

    private static RepositoryCommandReport Evaluate(params GitConfigEntry[] entries) => RepositoryCommandRules.Evaluate(entries);
}
