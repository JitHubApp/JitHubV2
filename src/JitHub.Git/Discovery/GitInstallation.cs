namespace JitHub.Git.Discovery;

/// <summary>A Git program found on the PC, with the version it reported.</summary>
public sealed class GitInstallation
{
    /// <summary>Creates an installation record.</summary>
    /// <param name="executablePath">The full path of <c>git.exe</c>.</param>
    /// <param name="version">The version the program reported.</param>
    /// <param name="source">Where JitHub found the program.</param>
    public GitInstallation(string executablePath, GitVersion version, GitInstallationSource source)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        ArgumentNullException.ThrowIfNull(version);
        if (!Path.IsPathFullyQualified(executablePath))
        {
            throw new ArgumentException("The Git program path must be fully qualified.", nameof(executablePath));
        }

        ExecutablePath = executablePath;
        Version = version;
        Source = source;
    }

    /// <summary>The full path of <c>git.exe</c>.</summary>
    public string ExecutablePath { get; }

    /// <summary>The version the program reported.</summary>
    public GitVersion Version { get; }

    /// <summary>Where JitHub found the program.</summary>
    public GitInstallationSource Source { get; }
}
