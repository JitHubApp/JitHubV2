namespace JitHub.Git.Safety;

/// <summary>
/// The repository's own settings that could run a program during automatic work. This prevents
/// surprises but isn't a sandbox: another program could change a setting after the check.
/// </summary>
public sealed class RepositoryCommandReport
{
    /// <summary>Creates a report.</summary>
    public RepositoryCommandReport(IReadOnlyList<RepositoryCommandSetting> settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Settings = settings;
    }

    /// <summary>The settings found, in the order Git listed them.</summary>
    public IReadOnlyList<RepositoryCommandSetting> Settings { get; }

    /// <summary>Whether a setting pauses <paramref name="work"/>.</summary>
    public bool Blocks(BackgroundGitWork work)
    {
        foreach (RepositoryCommandSetting setting in Settings)
        {
            if (setting.Pauses == work)
            {
                return true;
            }
        }

        return false;
    }
}
