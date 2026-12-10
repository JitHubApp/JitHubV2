using JitHub.Git.Processes;
using JitHub.Git.Processes.Internal;
using JitHub.Git.Safety;
using JitHub.Git.Status.Internal;

namespace JitHub.Git.Status;

/// <summary>Reads a worktree's status.</summary>
public sealed class GitStatusReader
{
    private readonly GitEngine _engine;
    private readonly RepositoryCommandInspector _inspector;

    /// <summary>Creates a reader that runs Git with <paramref name="engine"/>.</summary>
    public GitStatusReader(GitEngine engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
        _inspector = new RepositoryCommandInspector(engine);
    }

    /// <summary>
    /// Reads the status of an open repository, including every untracked file and changes inside
    /// submodules. The repository's file monitoring and filters run as its settings say.
    /// </summary>
    public async Task<GitStatusSnapshot> ReadAsync(GitWorktree worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        byte[] output = await _engine.Executor.RunForOutputAsync(
            new GitCommandRequest
            {
                Kind = GitWorkKind.Read,
                WorkingDirectory = worktree.Path,
                ApprovedDirectory = worktree.ApprovedDirectory,
                Arguments = ["status", "--porcelain=v2", "-z", "--branch", "--show-stash", "--untracked-files=all", "--ignore-submodules=none"],
            },
            cancellationToken).ConfigureAwait(false);
        return Parse(output);
    }

    /// <summary>
    /// Reads the status for an automatic refresh. It first checks the repository's settings and
    /// pauses when status would run one of the repository's programs. It takes no optional locks,
    /// skips file monitoring and doesn't look inside submodules' working folders.
    /// </summary>
    public async Task<GitBackgroundStatus> ReadInBackgroundAsync(GitWorktree worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        RepositoryCommandReport commands = await _inspector.InspectAsync(worktree, cancellationToken).ConfigureAwait(false);
        if (commands.Blocks(BackgroundGitWork.Status))
        {
            return new GitBackgroundStatus(null, commands);
        }

        byte[] output = await _engine.Executor.RunForOutputAsync(
            new GitCommandRequest
            {
                Kind = GitWorkKind.Background,
                WorkingDirectory = worktree.Path,
                ApprovedDirectory = worktree.ApprovedDirectory,
                Arguments = ["status", "--porcelain=v2", "-z", "--branch", "--show-stash", "--untracked-files=normal", "--ignore-submodules=dirty"],
            },
            cancellationToken).ConfigureAwait(false);
        return new GitBackgroundStatus(Parse(output), commands);
    }

    private static GitStatusSnapshot Parse(byte[] output)
    {
        try
        {
            return PorcelainStatusParser.Parse(output);
        }
        catch (FormatException ex)
        {
            throw new GitCommandException(GitCommandFailure.UnexpectedOutput, exitCode: 0, errorOutput: null, ex);
        }
    }
}
