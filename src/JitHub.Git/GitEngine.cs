using JitHub.Git.Discovery;
using JitHub.Git.Processes.Internal;

namespace JitHub.Git;

/// <summary>
/// Runs one Git installation. The readers and inspectors in this library take an engine and
/// build their commands on it.
/// </summary>
public sealed class GitEngine
{
    private readonly GitEngineOptions _options;

    /// <summary>Creates an engine for a Git program that <see cref="GitLocator"/> found.</summary>
    public GitEngine(GitInstallation installation, GitEngineOptions options)
        : this(
            installation,
            options,
            new WindowsGitProcessRunner(options?.TimeProvider ?? throw new ArgumentNullException(nameof(options))),
            ProcessGitHostEnvironment.Instance)
    {
    }

    internal GitEngine(
        GitInstallation installation,
        GitEngineOptions options,
        IGitProcessRunner runner,
        IGitHostEnvironment host)
    {
        ArgumentNullException.ThrowIfNull(installation);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(host);
        if (GitVersionPolicy.Evaluate(installation.Version) != GitVersionSupport.Supported)
        {
            throw new ArgumentException(
                "JitHub runs only supported Git for Windows versions. Check the installation with GitLocator first.",
                nameof(installation));
        }

        Installation = installation;
        _options = options;
        Executor = new GitCommandExecutor(installation, options, runner, host);
    }

    /// <summary>The Git program this engine runs.</summary>
    public GitInstallation Installation { get; }

    internal GitCommandExecutor Executor { get; }

    /// <summary>
    /// Deletes output files left by commands that have ended, including ones that outlived an
    /// earlier JitHub. Call it at startup, before running commands.
    /// </summary>
    /// <returns>How many files were deleted.</returns>
    public int DeleteFinishedOutputFiles() => OutputFileJanitor.DeleteFinished(_options.OutputDirectory);
}
