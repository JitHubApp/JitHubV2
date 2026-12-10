using System.Text;

namespace JitHub.Git.Processes.Internal;

/// <summary>
/// Builds a Windows command line that the C runtime splits back into the same arguments.
/// Git for Windows reads its arguments this way and doesn't expand wildcards.
/// </summary>
internal static class WindowsCommandLine
{
    public static string Build(string executablePath, IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(executablePath);
        ArgumentNullException.ThrowIfNull(arguments);
        if (executablePath.Contains('"', StringComparison.Ordinal))
        {
            throw new ArgumentException("A program path can't contain a quotation mark.", nameof(executablePath));
        }

        StringBuilder builder = new();
        builder.Append('"').Append(executablePath).Append('"');
        foreach (string argument in arguments)
        {
            ArgumentNullException.ThrowIfNull(argument, nameof(arguments));
            if (argument.Contains('\0', StringComparison.Ordinal))
            {
                throw new ArgumentException("An argument can't contain a null character.", nameof(arguments));
            }

            builder.Append(' ');
            AppendArgument(builder, argument);
        }

        return builder.ToString();
    }

    private static void AppendArgument(StringBuilder builder, string argument)
    {
        if (argument.Length > 0 && argument.AsSpan().IndexOfAny(" \t\n\v\"") < 0)
        {
            builder.Append(argument);
            return;
        }

        builder.Append('"');
        int backslashes = 0;
        foreach (char character in argument)
        {
            if (character == '\\')
            {
                backslashes++;
                continue;
            }

            if (character == '"')
            {
                // Each backslash before a quotation mark is doubled, and the mark is escaped.
                builder.Append('\\', (backslashes * 2) + 1);
            }
            else
            {
                builder.Append('\\', backslashes);
            }

            backslashes = 0;
            builder.Append(character);
        }

        // Backslashes before the closing quotation mark are doubled so they stay literal.
        builder.Append('\\', backslashes * 2);
        builder.Append('"');
    }
}
