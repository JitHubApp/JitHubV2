using System.ComponentModel;
using System.Text;
using JitHub.Git.Processes.Internal;

namespace JitHub.Git.Discovery.Internal;

/// <summary>
/// Runs <c>git version</c> from JitHub's own folder, never from a repository, so no repository
/// settings apply.
/// </summary>
internal sealed class GitVersionProbe
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly IGitProcessRunner _runner;
    private readonly IGitHostEnvironment _host;
    private readonly string _workingDirectory;

    public GitVersionProbe(IGitProcessRunner runner, IGitHostEnvironment host, string workingDirectory)
    {
        _runner = runner;
        _host = host;
        _workingDirectory = workingDirectory;
    }

    /// <summary>Returns the version, or null when the program didn't run or answer as Git does.</summary>
    public async Task<GitVersion?> ReadVersionAsync(string executablePath, CancellationToken cancellationToken)
    {
        GitProcessStartInfo startInfo = new()
        {
            ExecutablePath = executablePath,
            Arguments = ["--no-pager", "version"],
            WorkingDirectory = _workingDirectory,
            Environment = GitEnvironmentBuilder.Build(_host.GetVariables(), GitWorkKind.Read, []),
            Timeout = Timeout,
            OutputLimit = 4096,
            ErrorLimit = 4096,
        };

        GitProcessResult result;
        try
        {
            result = await _runner.RunAsync(startInfo, cancellationToken).ConfigureAwait(false);
        }
        catch (Win32Exception)
        {
            // The file isn't a program Windows can start, so this candidate isn't Git.
            return null;
        }
        catch (IOException)
        {
            // Same as above: the program couldn't be started.
            return null;
        }

        if (result.WasStopped)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }

        return result.ExitCode == 0 && GitVersion.TryParse(Encoding.UTF8.GetString(result.StandardOutput), out GitVersion? version)
            ? version
            : null;
    }
}
