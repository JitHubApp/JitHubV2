namespace JitHub.Git.Processes.Internal;

/// <summary>What happens to running Git work when it's cancelled or JitHub closes.</summary>
internal enum GitStopBehavior
{
    /// <summary>
    /// Stop Git and every program it started. Used for reading, fetching, cloning and pushing;
    /// after a push, the caller checks the remote, because the push may have finished.
    /// </summary>
    StopProcessTree,

    /// <summary>
    /// Let Git finish, even after JitHub closes. Used for local changes, where stopping partway
    /// could leave a lock or a half-finished change.
    /// </summary>
    LetFinish,
}
