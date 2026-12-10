namespace JitHub.Git.Safety.Internal;

/// <summary>One setting from <c>git config --list --show-scope --show-origin</c>.</summary>
/// <param name="Scope">Where Git read it, such as <c>local</c>, <c>worktree</c> or <c>global</c>.</param>
/// <param name="Origin">The file or source it came from.</param>
/// <param name="Key">The full name, with the section and variable in lowercase.</param>
/// <param name="Value">The value, or null for a setting written without one.</param>
internal sealed record GitConfigEntry(string Scope, string Origin, string Key, string? Value);
