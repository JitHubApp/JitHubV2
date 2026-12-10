using System.Collections.Frozen;
using JitHub.Git.Redaction;

namespace JitHub.Git.Safety.Internal;

/// <summary>
/// Finds the repository's own settings that could run a program during automatic status or
/// fetch. Only <c>local</c> and <c>worktree</c> settings count, including files they include;
/// the user's global and system settings are theirs to run.
/// </summary>
internal static class RepositoryCommandRules
{
    // The exact commands `git lfs install` writes. Status may run them.
    private static readonly FrozenDictionary<string, string> StandardLfsFilters = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["clean"] = "git-lfs clean -- %f",
        ["process"] = "git-lfs filter-process",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static RepositoryCommandReport Evaluate(IEnumerable<GitConfigEntry> entries)
    {
        List<RepositoryCommandSetting> settings = [];
        foreach (GitConfigEntry entry in entries)
        {
            if (!IsRepositoryScope(entry.Scope) || string.IsNullOrEmpty(entry.Value))
            {
                // An empty value clears a setting instead of naming a program.
                continue;
            }

            if (Pauses(entry) is { } work)
            {
                settings.Add(new RepositoryCommandSetting(GitOutputRedactor.Redact(entry.Key), entry.Scope, work));
            }
        }

        return new RepositoryCommandReport(settings);
    }

    private static bool IsRepositoryScope(string scope) =>
        scope.Equals("local", StringComparison.OrdinalIgnoreCase)
        || scope.Equals("worktree", StringComparison.OrdinalIgnoreCase);

    private static BackgroundGitWork? Pauses(GitConfigEntry entry)
    {
        int firstDot = entry.Key.IndexOf('.', StringComparison.Ordinal);
        int lastDot = entry.Key.LastIndexOf('.');
        if (firstDot <= 0 || lastDot == entry.Key.Length - 1)
        {
            return null;
        }

        string section = entry.Key[..firstDot];
        string variable = entry.Key[(lastDot + 1)..];
        string? subsection = lastDot > firstDot ? entry.Key[(firstDot + 1)..lastDot] : null;

        if (Is(section, "filter") && subsection is not null && (Is(variable, "clean") || Is(variable, "process")))
        {
            bool isStandardLfs = subsection == "lfs"
                && StandardLfsFilters.TryGetValue(variable.ToLowerInvariant(), out string? standard)
                && entry.Value == standard;
            return isStandardLfs ? null : BackgroundGitWork.Status;
        }

        bool runsDuringFetch = (Is(section, "core") && subsection is null
                && (Is(variable, "sshCommand") || Is(variable, "gitProxy") || Is(variable, "askPass")))
            || (Is(section, "credential") && Is(variable, "helper"))
            || (Is(section, "remote") && subsection is not null && (Is(variable, "uploadpack") || Is(variable, "vcs")));
        return runsDuringFetch ? BackgroundGitWork.Fetch : null;
    }

    // Section and variable names are case-insensitive; subsection names aren't.
    private static bool Is(string name, string expected) => name.Equals(expected, StringComparison.OrdinalIgnoreCase);
}
