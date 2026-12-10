namespace JitHub.Git.Processes.Internal;

/// <summary>The Git settings JitHub adds for each kind of work.</summary>
internal static class GitWorkSettings
{
    /// <summary>Git for Windows reads this path as the null device, so no hook is found.</summary>
    public const string NoHooksPath = "/dev/null";

    public static IReadOnlyList<KeyValuePair<string, string>> For(GitWorkKind kind, string? approvedDirectory)
    {
        List<KeyValuePair<string, string>> settings = [];
        switch (kind)
        {
            case GitWorkKind.Background:
                settings.Add(new("core.fsmonitor", "false"));
                settings.Add(new("core.hooksPath", NoHooksPath));
                break;
            case GitWorkKind.Read:
                settings.Add(new("log.showSignature", "false"));
                break;
            case GitWorkKind.Change:
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
        }

        if (approvedDirectory is not null)
        {
            // The user approved a folder another Windows account owns. Trust only that exact
            // path, for this command only, and never change global Git settings.
            settings.Add(new("safe.directory", approvedDirectory.Replace('\\', '/')));
        }

        return settings;
    }
}
