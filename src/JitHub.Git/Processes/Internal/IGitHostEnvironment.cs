namespace JitHub.Git.Processes.Internal;

/// <summary>JitHub's own environment variables, which Git starts from.</summary>
internal interface IGitHostEnvironment
{
    IReadOnlyDictionary<string, string> GetVariables();
}
