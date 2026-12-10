using JitHub.Git.Discovery;
using JitHub.Git.Processes.Internal;
using JitHub.Git.TestSupport;

namespace JitHub.Git.Tests.TestSupport;

/// <summary>Engines for tests.</summary>
internal static class TestEngines
{
    public const string FakeExecutable = @"C:\Git\cmd\git.exe";

    public static string OutputDirectory { get; } = Path.Combine(Path.GetTempPath(), "jithub-git-tests", "output");

    /// <summary>An engine whose commands go to <paramref name="runner"/>.</summary>
    public static GitEngine WithRunner(FakeGitProcessRunner runner, IGitHostEnvironment? host = null) => new(
        new GitInstallation(FakeExecutable, GitVersionPolicy.MinimumSupported, GitInstallationSource.Registry),
        new GitEngineOptions(OutputDirectory),
        runner,
        host ?? FixedHostEnvironment.Empty);

    /// <summary>
    /// An engine that runs the real Git with <paramref name="repository"/>'s home folder. The
    /// installation is recorded as supported, so the tests also run on an older Git.
    /// </summary>
    public static GitEngine Real(TemporaryGitRepository repository, TimeSpan? backgroundTimeout = null)
    {
        GitEngineOptions options = new(Path.Combine(repository.Root, "output"))
        {
            BackgroundTimeout = backgroundTimeout ?? TimeSpan.FromSeconds(30),
        };
        return new GitEngine(
            new GitInstallation(GitIntegrationSettings.ExecutablePath, GitVersionPolicy.MinimumSupported, GitInstallationSource.Path),
            options,
            new WindowsGitProcessRunner(TimeProvider.System),
            new FixedHostEnvironment(repository.CreateHostEnvironment()));
    }
}
