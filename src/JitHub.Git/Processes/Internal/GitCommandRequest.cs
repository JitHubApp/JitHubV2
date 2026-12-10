namespace JitHub.Git.Processes.Internal;

/// <summary>One Git command, described by what it does rather than how it runs.</summary>
internal sealed class GitCommandRequest
{
    public required GitWorkKind Kind { get; init; }

    public required string WorkingDirectory { get; init; }

    /// <summary>Git's arguments, after the ones JitHub always adds.</summary>
    public required IReadOnlyList<string> Arguments { get; init; }

    /// <summary>A folder another Windows account owns that the user approved, if any.</summary>
    public string? ApprovedDirectory { get; init; }

    public ReadOnlyMemory<byte> StandardInput { get; init; }

    /// <summary>
    /// Whether the command can run hooks without being a local change, such as a push, clone
    /// or user fetch. Its output then goes to files.
    /// </summary>
    public bool RunsHooks { get; init; }

    /// <summary>A time limit for Read work. Background work uses the engine's limit.</summary>
    public TimeSpan? Timeout { get; init; }
}
