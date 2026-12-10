namespace JitHub.Git.Safety;

/// <summary>A repository setting that could run a program during automatic work.</summary>
public sealed class RepositoryCommandSetting
{
    /// <summary>Creates a setting record.</summary>
    /// <param name="name">The setting's name, with any credentials in it removed.</param>
    /// <param name="scope">Where Git read it: <c>local</c> or <c>worktree</c>.</param>
    /// <param name="pauses">The automatic work it pauses.</param>
    public RepositoryCommandSetting(string name, string scope, BackgroundGitWork pauses)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(scope);
        Name = name;
        Scope = scope;
        Pauses = pauses;
    }

    /// <summary>The setting's name, such as <c>filter.crypt.clean</c>. Its value isn't kept.</summary>
    public string Name { get; }

    /// <summary>Where Git read it: <c>local</c> or <c>worktree</c>, including files those include.</summary>
    public string Scope { get; }

    /// <summary>The automatic work it pauses.</summary>
    public BackgroundGitWork Pauses { get; }
}
