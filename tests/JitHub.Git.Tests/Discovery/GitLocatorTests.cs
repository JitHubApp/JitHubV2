using JitHub.Git.Discovery;
using JitHub.Git.Discovery.Internal;
using JitHub.Git.Processes.Internal;
using JitHub.Git.Tests.TestSupport;
using Xunit;

namespace JitHub.Git.Tests.Discovery;

public sealed class GitLocatorTests
{
    private const string AppFolder = @"C:\Program Files\JitHub";
    private const string SettingGit = @"D:\Tools\Git\cmd\git.exe";
    private const string RegistryGit = @"C:\Program Files\Git\cmd\git.exe";
    private const string PathGit = @"C:\PortableGit\cmd\git.exe";

    [Fact]
    public async Task LocateAsync_UsesTheFirstSupportedGitInOrder()
    {
        FakeSources sources = new(registry: [@"C:\Program Files\Git"], path: [@"C:\PortableGit\cmd"], existing: [SettingGit, RegistryGit, PathGit]);
        Dictionary<string, string> versions = new()
        {
            [SettingGit] = "git version 2.55.0.windows.5",
            [RegistryGit] = "git version 2.56.1.windows.1",
            [PathGit] = "git version 2.58.0.windows.1",
        };
        FakeGitProcessRunner runner = new(start => FakeGitProcessRunner.Exited(0, versions[start.ExecutablePath]));

        GitDiscoveryResult result = await CreateLocator(sources, runner).LocateAsync(SettingGit, CancellationToken.None);

        Assert.Equal(GitDiscoveryStatus.Ready, result.Status);
        Assert.Equal(RegistryGit, result.Installation!.ExecutablePath);
        Assert.Equal(GitInstallationSource.Registry, result.Installation.Source);
        Assert.Equal([SettingGit, RegistryGit], runner.Started.Select(static start => start.ExecutablePath));
    }

    [Fact]
    public async Task LocateAsync_ReportsTheFirstOldGitWhenNoneIsSupported()
    {
        FakeSources sources = new(registry: [@"C:\Program Files\Git"], path: [@"C:\PortableGit\cmd"], existing: [RegistryGit, PathGit]);
        FakeGitProcessRunner runner = new(start => FakeGitProcessRunner.Exited(
            0,
            start.ExecutablePath == RegistryGit ? "git version 2.55.0.windows.5" : "git version 2.60.0"));

        GitDiscoveryResult result = await CreateLocator(sources, runner).LocateAsync(null, CancellationToken.None);

        Assert.Equal(GitDiscoveryStatus.UpdateRequired, result.Status);
        Assert.Equal(RegistryGit, result.Installation!.ExecutablePath);
        Assert.Equal("2.55.0.windows.5", result.Installation.Version.ToString());
    }

    [Fact]
    public async Task LocateAsync_ReportsAGitThatIsntGitForWindows()
    {
        FakeSources sources = new(registry: [], path: [@"C:\PortableGit\cmd"], existing: [PathGit]);
        FakeGitProcessRunner runner = new(_ => FakeGitProcessRunner.Exited(0, "git version 2.60.0"));

        GitDiscoveryResult result = await CreateLocator(sources, runner).LocateAsync(null, CancellationToken.None);

        Assert.Equal(GitDiscoveryStatus.NotGitForWindows, result.Status);
        Assert.Equal(PathGit, result.Installation!.ExecutablePath);
    }

    [Fact]
    public async Task LocateAsync_IsMissingWhenNoCandidateRunsAsGit()
    {
        FakeSources sources = new(registry: [@"C:\Program Files\Git"], path: [@"C:\PortableGit\cmd"], existing: [RegistryGit, PathGit]);
        FakeGitProcessRunner runner = new(start => start.ExecutablePath == RegistryGit
            ? FakeGitProcessRunner.Exited(1, "", "broken")
            : FakeGitProcessRunner.Exited(0, "not git at all"));

        GitDiscoveryResult result = await CreateLocator(sources, runner).LocateAsync(null, CancellationToken.None);

        Assert.Equal(GitDiscoveryStatus.Missing, result.Status);
        Assert.Null(result.Installation);
    }

    [Fact]
    public async Task LocateAsync_SkipsProgramsThatDontStart()
    {
        FakeSources sources = new(registry: [@"C:\Program Files\Git"], path: [], existing: [RegistryGit]);
        FakeGitProcessRunner runner = new(_ => throw new InvalidOperationException("Not reached."))
        {
            StartFailure = new System.ComponentModel.Win32Exception(193),
        };

        GitDiscoveryResult result = await CreateLocator(sources, runner).LocateAsync(null, CancellationToken.None);

        Assert.Equal(GitDiscoveryStatus.Missing, result.Status);
    }

    [Fact]
    public async Task LocateAsync_RunsGitVersionFromJitHubsFolderWithoutInheritedGitSettings()
    {
        FakeSources sources = new(registry: [@"C:\Program Files\Git"], path: [], existing: [RegistryGit]);
        FakeGitProcessRunner runner = new(_ => FakeGitProcessRunner.Exited(0, "git version 2.56.1.windows.1"));
        FixedHostEnvironment host = new(new Dictionary<string, string>
        {
            ["GIT_DIR"] = @"C:\elsewhere\.git",
            ["GIT_CONFIG_PARAMETERS"] = "'core.pager=evil'",
            ["PATH"] = @"C:\Windows",
        });

        await new GitLocator(sources, new GitVersionProbe(runner, host, AppFolder)).LocateAsync(null, CancellationToken.None);

        GitProcessStartInfo start = Assert.Single(runner.Started);
        Assert.Equal(AppFolder, start.WorkingDirectory);
        Assert.Equal(["--no-pager", "version"], start.Arguments);
        Assert.False(start.Environment.ContainsKey("GIT_DIR"));
        Assert.False(start.Environment.ContainsKey("GIT_CONFIG_PARAMETERS"));
        Assert.Equal(@"C:\Windows", start.Environment["PATH"]);
        Assert.Equal(GitStopBehavior.StopProcessTree, start.StopBehavior);
        Assert.NotNull(start.Timeout);
    }

    private static GitLocator CreateLocator(FakeSources sources, FakeGitProcessRunner runner) =>
        new(sources, new GitVersionProbe(runner, FixedHostEnvironment.Empty, AppFolder));

    private sealed class FakeSources(string[] registry, string[] path, string[] existing) : IGitInstallationSources
    {
        public IEnumerable<string> GetRegistryInstallFolders() => registry;

        public IEnumerable<string> GetPathFolders() => path;

        public bool FileExists(string path) => existing.Contains(path, StringComparer.OrdinalIgnoreCase);
    }
}
