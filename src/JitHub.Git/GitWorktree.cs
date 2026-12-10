namespace JitHub.Git;

/// <summary>A working folder of a repository the user added, which Git runs in.</summary>
public sealed class GitWorktree
{
    /// <summary>Creates a worktree reference.</summary>
    /// <param name="path">The worktree's full path.</param>
    /// <param name="isOwnershipApproved">
    /// Whether the user approved this folder although another Windows account owns it. Git
    /// then trusts this exact path, for JitHub's commands only.
    /// </param>
    public GitWorktree(string path, bool isOwnershipApproved)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!System.IO.Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException("The worktree path must be fully qualified.", nameof(path));
        }

        Path = path;
        IsOwnershipApproved = isOwnershipApproved;
    }

    /// <summary>The worktree's full path.</summary>
    public string Path { get; }

    /// <summary>Whether the user approved this folder although another Windows account owns it.</summary>
    public bool IsOwnershipApproved { get; }

    internal string? ApprovedDirectory => IsOwnershipApproved ? Path : null;
}
