using JitHub.Git.Processes.Internal;
using Xunit;

namespace JitHub.Git.Tests.Processes.Internal;

public sealed class ChildProcessTests
{
    [Fact]
    public void BuildEnvironmentBlock_SortsNamesAndEndsWithTwoNulls()
    {
        Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Path"] = @"C:\Windows",
            ["GIT_TERMINAL_PROMPT"] = "0",
            ["home"] = @"C:\Users\someone",
            ["EMPTY"] = "",
        };

        string block = ChildProcess.BuildEnvironmentBlock(environment);

        Assert.Equal("EMPTY=\0GIT_TERMINAL_PROMPT=0\0home=C:\\Users\\someone\0Path=C:\\Windows\0\0", block);
    }

    [Theory]
    [InlineData("", "value")]
    [InlineData("A=B", "value")]
    [InlineData("A\0B", "value")]
    [InlineData("NAME", "a\0b")]
    public void BuildEnvironmentBlock_RefusesWhatTheBlockCantCarry(string name, string value)
    {
        Dictionary<string, string> environment = new() { [name] = value };

        Assert.Throws<ArgumentException>(() => ChildProcess.BuildEnvironmentBlock(environment));
    }
}
