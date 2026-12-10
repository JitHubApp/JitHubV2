using System.Collections;

namespace JitHub.Git.Processes.Internal;

/// <summary>Reads the environment variables of the JitHub process.</summary>
internal sealed class ProcessGitHostEnvironment : IGitHostEnvironment
{
    public static ProcessGitHostEnvironment Instance { get; } = new();

    private ProcessGitHostEnvironment()
    {
    }

    public IReadOnlyDictionary<string, string> GetVariables()
    {
        Dictionary<string, string> variables = new(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string name && entry.Value is string value)
            {
                variables[name] = value;
            }
        }

        return variables;
    }
}
