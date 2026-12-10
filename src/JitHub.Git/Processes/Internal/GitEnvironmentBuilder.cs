using System.Collections.Frozen;
using System.Globalization;

namespace JitHub.Git.Processes.Internal;

/// <summary>
/// Builds the environment for one Git command. Inherited <c>GIT_*</c> variables can redirect
/// Git, add settings, choose an editor or write trace files, so they are removed; the user's
/// SSH settings are kept. Settings JitHub adds go through <c>GIT_CONFIG_COUNT</c>.
/// </summary>
/// <remarks>
/// Hooks inherit this environment. Nothing here changes how Git treats paths.
/// </remarks>
internal static class GitEnvironmentBuilder
{
    private const string GitPrefix = "GIT_";

    private static readonly FrozenSet<string> KeptGitVariables = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "GIT_SSH",
        "GIT_SSH_COMMAND",
        "GIT_SSH_VARIANT");

    public static IReadOnlyDictionary<string, string> Build(
        IReadOnlyDictionary<string, string> inherited,
        GitWorkKind kind,
        IReadOnlyList<KeyValuePair<string, string>> settings)
    {
        ArgumentNullException.ThrowIfNull(inherited);
        ArgumentNullException.ThrowIfNull(settings);

        Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> variable in inherited)
        {
            if (!variable.Key.StartsWith(GitPrefix, StringComparison.OrdinalIgnoreCase)
                || KeptGitVariables.Contains(variable.Key))
            {
                environment[variable.Key] = variable.Value;
            }
        }

        // Nobody can answer a terminal prompt: Git runs without a console.
        environment["GIT_TERMINAL_PROMPT"] = "0";
        if (kind == GitWorkKind.Background)
        {
            environment["GIT_OPTIONAL_LOCKS"] = "0";
            environment["GIT_NO_LAZY_FETCH"] = "1";
        }

        if (settings.Count > 0)
        {
            environment["GIT_CONFIG_COUNT"] = settings.Count.ToString(CultureInfo.InvariantCulture);
            for (int index = 0; index < settings.Count; index++)
            {
                string suffix = index.ToString(CultureInfo.InvariantCulture);
                environment["GIT_CONFIG_KEY_" + suffix] = settings[index].Key;
                environment["GIT_CONFIG_VALUE_" + suffix] = settings[index].Value;
            }
        }

        return environment;
    }
}
