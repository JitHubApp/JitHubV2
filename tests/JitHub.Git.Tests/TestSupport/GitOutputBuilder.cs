using System.Text;

namespace JitHub.Git.Tests.TestSupport;

/// <summary>Builds Git's null-terminated output for fake runs.</summary>
internal static class GitOutputBuilder
{
    /// <summary>Records each followed by a null character.</summary>
    public static byte[] Records(params string[] records) =>
        Encoding.UTF8.GetBytes(string.Concat(records.Select(static record => record + "\0")));

    /// <summary><c>git config --list -z --show-scope --show-origin</c> output.</summary>
    public static byte[] Config(params (string Scope, string Key, string Value)[] entries) =>
        Records(entries.SelectMany(static entry => new[] { entry.Scope, "file:config", entry.Key + "\n" + entry.Value }).ToArray());
}
