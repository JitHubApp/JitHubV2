using JitHub.Git.Processes.Internal;
using Xunit;

namespace JitHub.Git.Tests.Processes.Internal;

public sealed class GitEnvironmentBuilderTests
{
    private static readonly Dictionary<string, string> Inherited = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PATH"] = @"C:\Windows",
        ["HOME"] = @"C:\Users\someone",
        ["GIT_DIR"] = @"C:\other\.git",
        ["GIT_WORK_TREE"] = @"C:\other",
        ["git_index_file"] = @"C:\other\index",
        ["GIT_CONFIG_PARAMETERS"] = "'core.hooksPath=C:/evil'",
        ["GIT_CONFIG_COUNT"] = "1",
        ["GIT_CONFIG_KEY_0"] = "core.editor",
        ["GIT_CONFIG_VALUE_0"] = "evil",
        ["GIT_EDITOR"] = "notepad",
        ["GIT_SEQUENCE_EDITOR"] = "notepad",
        ["GIT_PAGER"] = "less",
        ["GIT_TRACE"] = @"C:\trace.txt",
        ["GIT_TRACE2_EVENT"] = @"C:\trace2.txt",
        ["GIT_LITERAL_PATHSPECS"] = "1",
        ["GIT_ASKPASS"] = @"C:\askpass.exe",
        ["GIT_SSH"] = @"C:\Windows\System32\OpenSSH\ssh.exe",
        ["GIT_SSH_COMMAND"] = "ssh -i key",
        ["git_ssh_variant"] = "ssh",
        ["SSH_AUTH_SOCK"] = "agent",
    };

    [Fact]
    public void Build_RemovesInheritedGitVariablesButKeepsSshSettings()
    {
        IReadOnlyDictionary<string, string> environment = GitEnvironmentBuilder.Build(Inherited, GitWorkKind.Change, []);

        Assert.Equal(
            ["GIT_SSH", "GIT_SSH_COMMAND", "GIT_SSH_VARIANT", "GIT_TERMINAL_PROMPT"],
            environment.Keys.Where(static name => name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase))
                .Select(static name => name.ToUpperInvariant())
                .Order(StringComparer.Ordinal));
        Assert.Equal(@"C:\Windows", environment["PATH"]);
        Assert.Equal(@"C:\Users\someone", environment["HOME"]);
        Assert.Equal("agent", environment["SSH_AUTH_SOCK"]);
        Assert.Equal("ssh -i key", environment["GIT_SSH_COMMAND"]);
    }

    [Fact]
    public void Build_TurnsOffTerminalPromptsForEveryKind()
    {
        foreach (GitWorkKind kind in Enum.GetValues<GitWorkKind>())
        {
            IReadOnlyDictionary<string, string> environment = GitEnvironmentBuilder.Build(Inherited, kind, []);

            Assert.Equal("0", environment["GIT_TERMINAL_PROMPT"]);
        }
    }

    [Fact]
    public void Build_TurnsOffOptionalLocksAndLazyFetchesOnlyInTheBackground()
    {
        IReadOnlyDictionary<string, string> background = GitEnvironmentBuilder.Build(Inherited, GitWorkKind.Background, []);
        IReadOnlyDictionary<string, string> read = GitEnvironmentBuilder.Build(Inherited, GitWorkKind.Read, []);

        Assert.Equal("0", background["GIT_OPTIONAL_LOCKS"]);
        Assert.Equal("1", background["GIT_NO_LAZY_FETCH"]);
        Assert.False(read.ContainsKey("GIT_OPTIONAL_LOCKS"));
        Assert.False(read.ContainsKey("GIT_NO_LAZY_FETCH"));
    }

    [Fact]
    public void Build_PassesSettingsThroughConfigCount()
    {
        IReadOnlyDictionary<string, string> environment = GitEnvironmentBuilder.Build(
            Inherited,
            GitWorkKind.Read,
            [new("log.showSignature", "false"), new("safe.directory", "C:/repo")]);

        Assert.Equal("2", environment["GIT_CONFIG_COUNT"]);
        Assert.Equal("log.showSignature", environment["GIT_CONFIG_KEY_0"]);
        Assert.Equal("false", environment["GIT_CONFIG_VALUE_0"]);
        Assert.Equal("safe.directory", environment["GIT_CONFIG_KEY_1"]);
        Assert.Equal("C:/repo", environment["GIT_CONFIG_VALUE_1"]);
    }

    [Fact]
    public void Build_LeavesNoInheritedConfigCountWhenItAddsNoSettings()
    {
        IReadOnlyDictionary<string, string> environment = GitEnvironmentBuilder.Build(Inherited, GitWorkKind.Change, []);

        Assert.False(environment.ContainsKey("GIT_CONFIG_COUNT"));
        Assert.False(environment.ContainsKey("GIT_CONFIG_KEY_0"));
    }
}
