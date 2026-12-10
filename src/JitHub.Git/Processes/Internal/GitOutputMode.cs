namespace JitHub.Git.Processes.Internal;

/// <summary>How Git's output reaches JitHub.</summary>
internal enum GitOutputMode
{
    /// <summary>Pipes, read as the output arrives. Only for work the runner may stop.</summary>
    Pipes,

    /// <summary>Files in JitHub's private cache. Every command that runs hooks uses them.</summary>
    Files,
}
