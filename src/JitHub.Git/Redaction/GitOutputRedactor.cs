using System.Text.RegularExpressions;

namespace JitHub.Git.Redaction;

/// <summary>
/// Removes credentials from Git's output before JitHub shows it: passwords and tokens in URLs,
/// authorization headers, and known token formats.
/// </summary>
public static partial class GitOutputRedactor
{
    /// <summary>What replaces each credential.</summary>
    public const string Replacement = "***";

    /// <summary>Returns <paramref name="text"/> with credentials replaced.</summary>
    public static string Redact(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string redacted = UrlCredentials().Replace(text, "${scheme}" + Replacement + "@");
        redacted = AuthorizationHeader().Replace(redacted, "${name}: " + Replacement);
        redacted = BearerToken().Replace(redacted, "${scheme} " + Replacement);
        return KnownToken().Replace(redacted, Replacement);
    }

    // The user part of a URL, such as https://user:password@host or https://token@host.
    [GeneratedRegex(@"(?<scheme>[a-zA-Z][a-zA-Z0-9+.\-]*://)[^/\s@]+@", RegexOptions.CultureInvariant)]
    private static partial Regex UrlCredentials();

    [GeneratedRegex(@"(?<name>(?:proxy-)?authorization)\s*:\s*[^\r\n]+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex AuthorizationHeader();

    // A bearer token outside a header. Long enough that ordinary words after "bearer" stay.
    [GeneratedRegex(@"(?<scheme>\bbearer)\s+[A-Za-z0-9\-._~+/]{16,}=*", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex BearerToken();

    // GitHub, GitLab and Bitbucket token formats.
    [GeneratedRegex(
        @"\b(?:gh[pousr]_[A-Za-z0-9]{20,255}|github_pat_[A-Za-z0-9_]{20,255}|glpat-[A-Za-z0-9\-_]{20,}|ATBB[A-Za-z0-9]{24,})\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex KnownToken();
}
