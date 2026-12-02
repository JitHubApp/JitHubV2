using System;
using System.Security.Cryptography;
using System.Text;

namespace JitHub.Core.Services.Gists;

/// <summary>Checks raw file URLs and names their cache entries.</summary>
internal static class GistRawFileSource
{
    /// <summary>
    /// Accepts only HTTPS URLs on GitHub's raw Gist host, on the default port
    /// and without user info. Drops any fragment.
    /// </summary>
    public static Uri Normalize(string rawUrl)
    {
        if (!Uri.TryCreate(rawUrl?.Trim(), UriKind.Absolute, out Uri? uri) ||
            !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            !uri.Host.Equals("gist.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            (!uri.IsDefaultPort && uri.Port != 443))
        {
            throw new ArgumentException("A trusted GitHub Gist raw URL is required.", nameof(rawUrl));
        }

        string normalized = uri.GetComponents(
            UriComponents.SchemeAndServer | UriComponents.PathAndQuery,
            UriFormat.UriEscaped);
        return new Uri(normalized, UriKind.Absolute);
    }

    /// <summary>A hash of the URL, so the cache doesn't show the owner or file name.</summary>
    public static string CreateIdentity(Uri source)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(source.AbsoluteUri));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
