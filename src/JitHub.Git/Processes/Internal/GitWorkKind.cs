namespace JitHub.Git.Processes.Internal;

/// <summary>The kinds of Git work, each with its own settings.</summary>
internal enum GitWorkKind
{
    /// <summary>
    /// Automatic status and fetch. No optional locks, lazy fetches, file monitoring or hooks.
    /// The repository's commands are checked first.
    /// </summary>
    Background,

    /// <summary>
    /// Status, diffs and history in an open repository. No external diff, text conversion or
    /// signature checks; file monitoring and filters follow the repository's settings.
    /// </summary>
    Read,

    /// <summary>
    /// Anything the user asks JitHub to change. Hooks, filters, signing and the user's settings
    /// work normally, and the work is allowed to finish.
    /// </summary>
    Change,
}
