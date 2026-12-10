using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace JitHub.Git.Discovery;

/// <summary>
/// A Git version as <c>git version</c> reports it, such as <c>2.56.1.windows.1</c>.
/// </summary>
public sealed partial class GitVersion : IComparable<GitVersion>, IEquatable<GitVersion>
{
    private const string OutputPrefix = "git version ";

    /// <summary>Creates a version.</summary>
    /// <param name="major">The major version.</param>
    /// <param name="minor">The minor version.</param>
    /// <param name="patch">The patch version.</param>
    /// <param name="releaseCandidate">The release candidate number, or null for a release.</param>
    /// <param name="windowsBuild">The Git for Windows build number, or null for another Git.</param>
    public GitVersion(int major, int minor, int patch, int? releaseCandidate, int? windowsBuild)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(major);
        ArgumentOutOfRangeException.ThrowIfNegative(minor);
        ArgumentOutOfRangeException.ThrowIfNegative(patch);
        if (releaseCandidate is { } candidate)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(candidate, nameof(releaseCandidate));
        }

        if (windowsBuild is { } build)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(build, nameof(windowsBuild));
        }

        Major = major;
        Minor = minor;
        Patch = patch;
        ReleaseCandidate = releaseCandidate;
        WindowsBuild = windowsBuild;
    }

    /// <summary>The major version.</summary>
    public int Major { get; }

    /// <summary>The minor version.</summary>
    public int Minor { get; }

    /// <summary>The patch version.</summary>
    public int Patch { get; }

    /// <summary>The release candidate number, or null for a release.</summary>
    public int? ReleaseCandidate { get; }

    /// <summary>The Git for Windows build number, or null when this isn't Git for Windows.</summary>
    public int? WindowsBuild { get; }

    /// <summary>Whether this is a Git for Windows build.</summary>
    public bool IsGitForWindows => WindowsBuild is not null;

    /// <summary>
    /// Reads the output of <c>git version</c>, or the version text alone. Text after the
    /// version, such as a vendor note, is ignored.
    /// </summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out GitVersion? version)
    {
        version = null;
        if (text is null)
        {
            return false;
        }

        string trimmed = text.Trim();
        if (trimmed.StartsWith(OutputPrefix, StringComparison.Ordinal))
        {
            trimmed = trimmed[OutputPrefix.Length..];
        }

        Match match = VersionPattern().Match(trimmed);
        if (!match.Success
            || !TryReadNumber(match.Groups["major"], out int major)
            || !TryReadNumber(match.Groups["minor"], out int minor)
            || !TryReadNumber(match.Groups["patch"], out int patch)
            || !TryReadOptionalNumber(match.Groups["rc"], out int? releaseCandidate)
            || !TryReadOptionalNumber(match.Groups["windows"], out int? windowsBuild))
        {
            return false;
        }

        version = new GitVersion(major, minor, patch, releaseCandidate, windowsBuild);
        return true;
    }

    /// <summary>
    /// Orders by version, then puts release candidates before the release, then orders by
    /// Git for Windows build. A build without a Windows number comes first.
    /// </summary>
    public int CompareTo(GitVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        int result = Major.CompareTo(other.Major);
        if (result == 0)
        {
            result = Minor.CompareTo(other.Minor);
        }

        if (result == 0)
        {
            result = Patch.CompareTo(other.Patch);
        }

        if (result == 0)
        {
            result = (ReleaseCandidate ?? int.MaxValue).CompareTo(other.ReleaseCandidate ?? int.MaxValue);
        }

        if (result == 0)
        {
            result = (WindowsBuild ?? -1).CompareTo(other.WindowsBuild ?? -1);
        }

        return result;
    }

    /// <inheritdoc />
    public bool Equals(GitVersion? other) => CompareTo(other) == 0;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is GitVersion other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Major, Minor, Patch, ReleaseCandidate, WindowsBuild);

    /// <summary>The version in Git's own format, such as <c>2.56.1.windows.1</c>.</summary>
    public override string ToString()
    {
        string text = string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{Patch}");
        if (ReleaseCandidate is { } candidate)
        {
            text += string.Create(CultureInfo.InvariantCulture, $"-rc{candidate}");
        }

        if (WindowsBuild is { } build)
        {
            text += string.Create(CultureInfo.InvariantCulture, $".windows.{build}");
        }

        return text;
    }

    private static bool TryReadNumber(Group group, out int value) =>
        int.TryParse(group.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    private static bool TryReadOptionalNumber(Group group, out int? value)
    {
        value = null;
        if (!group.Success)
        {
            return true;
        }

        if (!TryReadNumber(group, out int number))
        {
            return false;
        }

        value = number;
        return true;
    }

    [GeneratedRegex(
        @"^(?<major>\d+)\.(?<minor>\d+)\.(?<patch>\d+)(?:-rc(?<rc>\d+))?(?:\.windows\.(?<windows>\d+))?(?:\s.*)?$",
        RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex VersionPattern();
}
