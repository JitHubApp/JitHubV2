using System.Text;
using JitHub.Git.Processes;
using JitHub.Git.Processes.Internal;

namespace JitHub.Git.Repositories;

/// <summary>Asks Git where a worktree's repository keeps its files.</summary>
public sealed class GitRepositoryLayoutReader
{
    /// <summary>Git's exit code for a fatal error, such as a folder outside any worktree.</summary>
    private const int FatalExitCode = 128;

    private readonly GitEngine _engine;

    /// <summary>Creates a reader that runs Git with <paramref name="engine"/>.</summary>
    public GitRepositoryLayoutReader(GitEngine engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
    }

    /// <summary>
    /// Reads the layout, or returns null when Git can't use the folder as a worktree: it isn't
    /// inside one, it's a bare repository, or Git doesn't trust it.
    /// </summary>
    public async Task<GitRepositoryLayout?> ReadAsync(GitWorktree worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        GitProcessResult result = await _engine.Executor.RunAsync(
            new GitCommandRequest
            {
                Kind = GitWorkKind.Read,
                WorkingDirectory = worktree.Path,
                ApprovedDirectory = worktree.ApprovedDirectory,
                Arguments = ["rev-parse", "--path-format=absolute", "--show-toplevel", "--git-dir", "--git-common-dir", "--show-object-format"],
            },
            cancellationToken).ConfigureAwait(false);

        if (result.ExitCode == FatalExitCode)
        {
            return null;
        }

        if (result.ExitCode != 0)
        {
            throw new GitCommandException(GitCommandFailure.ExitCode, result.ExitCode, errorOutput: null);
        }

        // rev-parse has no -z option, so each answer is one line.
        string[] lines = Encoding.UTF8.GetString(result.StandardOutput)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(static line => line.TrimEnd('\r'))
            .ToArray();
        if (lines.Length != 4)
        {
            throw new GitCommandException(GitCommandFailure.UnexpectedOutput, result.ExitCode, errorOutput: null);
        }

        GitObjectFormat format = lines[3] switch
        {
            "sha1" => GitObjectFormat.Sha1,
            "sha256" => GitObjectFormat.Sha256,
            _ => throw new GitCommandException(GitCommandFailure.UnexpectedOutput, result.ExitCode, errorOutput: null),
        };

        return new GitRepositoryLayout(ToWindowsPath(lines[0]), ToWindowsPath(lines[1]), ToWindowsPath(lines[2]), format);
    }

    private static string ToWindowsPath(string gitPath) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(gitPath.Replace('/', Path.DirectorySeparatorChar)));
}
