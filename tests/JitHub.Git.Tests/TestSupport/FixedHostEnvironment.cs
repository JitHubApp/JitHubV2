using JitHub.Git.Processes.Internal;

namespace JitHub.Git.Tests.TestSupport;

/// <summary>A host environment with the given variables.</summary>
internal sealed class FixedHostEnvironment : IGitHostEnvironment
{
    private readonly IReadOnlyDictionary<string, string> _variables;

    public FixedHostEnvironment(IReadOnlyDictionary<string, string> variables)
    {
        _variables = variables;
    }

    public static FixedHostEnvironment Empty { get; } = new(new Dictionary<string, string>());

    public IReadOnlyDictionary<string, string> GetVariables() => _variables;
}
