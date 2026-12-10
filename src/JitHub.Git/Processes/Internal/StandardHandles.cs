namespace JitHub.Git.Processes.Internal;

/// <summary>The inheritable handles a started program uses for its input, output and errors.</summary>
internal readonly record struct StandardHandles(nint Input, nint Output, nint Error);
