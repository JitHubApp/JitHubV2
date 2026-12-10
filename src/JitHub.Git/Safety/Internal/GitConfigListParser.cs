using System.Text;

namespace JitHub.Git.Safety.Internal;

/// <summary>
/// Reads <c>git config --list -z --includes --show-scope --show-origin</c>. Each setting is
/// <c>scope\0origin\0key\nvalue\0</c>, or <c>scope\0origin\0key\0</c> when it has no value.
/// </summary>
internal static class GitConfigListParser
{
    public static IReadOnlyList<GitConfigEntry> Parse(ReadOnlySpan<byte> output)
    {
        List<GitConfigEntry> entries = [];
        while (!output.IsEmpty)
        {
            string scope = ReadField(ref output);
            string origin = ReadField(ref output);
            string keyAndValue = ReadField(ref output);
            int newline = keyAndValue.IndexOf('\n', StringComparison.Ordinal);
            string key = newline < 0 ? keyAndValue : keyAndValue[..newline];
            string? value = newline < 0 ? null : keyAndValue[(newline + 1)..];
            if (key.Length == 0)
            {
                throw new FormatException("A setting has no name.");
            }

            entries.Add(new GitConfigEntry(scope, origin, key, value));
        }

        return entries;
    }

    private static string ReadField(ref ReadOnlySpan<byte> output)
    {
        int end = output.IndexOf((byte)0);
        if (end < 0)
        {
            throw new FormatException("A setting isn't terminated.");
        }

        string field = Encoding.UTF8.GetString(output[..end]);
        output = output[(end + 1)..];
        return field;
    }
}
