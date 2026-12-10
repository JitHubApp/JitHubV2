namespace JitHub.Git.TestSupport;

/// <summary>
/// Tests that run the real Git carry the trait <c>Category=GitIntegration</c> and run only when
/// <c>JITHUB_GIT_INTEGRATION=1</c> is set, so a plain <c>dotnet test</c> stays fast. CI sets it
/// and fails if any of them is skipped.
/// </summary>
public static class GitIntegrationSettings
{
    public const string TraitName = "Category";
    public const string TraitValue = "GitIntegration";
    public const string EnableVariable = "JITHUB_GIT_INTEGRATION";
    public const string ExecutableVariable = "JITHUB_GIT_EXECUTABLE";
    public const string SkipReason = "Set JITHUB_GIT_INTEGRATION=1 to run tests that use the real Git.";

    public static bool IsEnabled => Environment.GetEnvironmentVariable(EnableVariable) == "1";

    /// <summary>
    /// The Git program the tests run: <c>JITHUB_GIT_EXECUTABLE</c> when set, otherwise Git for
    /// Windows' default location.
    /// </summary>
    public static string ExecutablePath =>
        Environment.GetEnvironmentVariable(ExecutableVariable) is { Length: > 0 } configured
            ? configured
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "Git",
                "cmd",
                "git.exe");
}
