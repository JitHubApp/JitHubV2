using JitHub.Git.Processes;
using JitHub.Git.Processes.Internal;
using JitHub.Git.Safety.Internal;

namespace JitHub.Git.Safety;

/// <summary>
/// Lists the repository's settings and finds the ones that could run a program during automatic
/// work. Listing settings runs nothing from the repository. Run it immediately before each
/// automatic command.
/// </summary>
public sealed class RepositoryCommandInspector
{
    private readonly GitEngine _engine;

    /// <summary>Creates an inspector that runs Git with <paramref name="engine"/>.</summary>
    public RepositoryCommandInspector(GitEngine engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
    }

    /// <summary>Finds the settings that pause automatic status or fetch.</summary>
    public async Task<RepositoryCommandReport> InspectAsync(GitWorktree worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        byte[] output = await _engine.Executor.RunForOutputAsync(
            new GitCommandRequest
            {
                Kind = GitWorkKind.Background,
                WorkingDirectory = worktree.Path,
                ApprovedDirectory = worktree.ApprovedDirectory,
                Arguments = ["config", "--list", "-z", "--includes", "--show-scope", "--show-origin"],
            },
            cancellationToken).ConfigureAwait(false);

        try
        {
            return RepositoryCommandRules.Evaluate(GitConfigListParser.Parse(output));
        }
        catch (FormatException ex)
        {
            throw new GitCommandException(GitCommandFailure.UnexpectedOutput, exitCode: 0, errorOutput: null, ex);
        }
    }
}
