using JitHub.Git.Processes.Internal;
using JitHub.Git.Tests.TestSupport;
using Xunit;

namespace JitHub.Git.Tests.Processes.Internal;

public sealed class WindowsCommandLineTests
{
    private const string Executable = @"C:\Program Files\Git\cmd\git.exe";

    /// <summary>Arguments a command line must quote or escape carefully.</summary>
    internal static readonly string[] Samples =
    [
        "",
        " ",
        "plain",
        "two words",
        "tab\there",
        "line\nbreak",
        "vertical\vtab",
        "\"",
        "\"quoted\"",
        "say \"hi\"",
        @"back\slash",
        @"trailing\",
        @"trailing\\",
        @"with space\",
        @"\\server\share\",
        "\\\"",
        "\\\\\"",
        "a\\\\\"b",
        ":(top,literal)file name.txt",
        "%PATH%",
        "^&|<>()",
        "*.cs",
        "ünïcødé 名前 🙂",
        "-c",
        "--format=%H %s",
    ];

    public static TheoryData<string> UnusualArguments => new(Samples);

    [Theory]
    [MemberData(nameof(UnusualArguments))]
    public void Build_KeepsEachArgumentExactly(string argument)
    {
        string commandLine = WindowsCommandLine.Build(Executable, ["status", argument, "--end"]);

        Assert.Equal([Executable, "status", argument, "--end"], WindowsArgumentSplitter.Split(commandLine));
    }

    [Fact]
    public void Build_KeepsRandomArgumentsExactly()
    {
        const string alphabet = " \t\"\\ab:/*?%^&|<>()'`$\u00e9\u540d";
        Random random = new(20261209);
        for (int round = 0; round < 2000; round++)
        {
            string[] arguments = new string[random.Next(1, 5)];
            for (int index = 0; index < arguments.Length; index++)
            {
                char[] characters = new char[random.Next(0, 12)];
                for (int position = 0; position < characters.Length; position++)
                {
                    characters[position] = alphabet[random.Next(alphabet.Length)];
                }

                arguments[index] = new string(characters);
            }

            string commandLine = WindowsCommandLine.Build(Executable, arguments);

            Assert.Equal([Executable, .. arguments], WindowsArgumentSplitter.Split(commandLine));
        }
    }

    [Fact]
    public void Build_RefusesWhatACommandLineCantCarry()
    {
        Assert.Throws<ArgumentException>(() => WindowsCommandLine.Build(Executable, ["a\0b"]));
        Assert.Throws<ArgumentException>(() => WindowsCommandLine.Build("C:\\a\"b\\git.exe", []));
    }
}
