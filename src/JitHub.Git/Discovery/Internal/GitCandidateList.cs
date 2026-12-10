namespace JitHub.Git.Discovery.Internal;

/// <summary>
/// Lists where to look for Git, in order: the program chosen in JitHub's settings, the Git for
/// Windows registry entry, then absolute folders in <c>PATH</c>. Relative folders are skipped,
/// so Git is never taken from the current folder or a repository.
/// </summary>
internal static class GitCandidateList
{
    private const string ExecutableName = "git.exe";

    public static IReadOnlyList<GitCandidate> Build(string? configuredExecutablePath, IGitInstallationSources sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        List<GitCandidate> candidates = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(configuredExecutablePath))
        {
            Add(configuredExecutablePath, GitInstallationSource.Setting);
        }

        foreach (string folder in sources.GetRegistryInstallFolders())
        {
            if (IsAbsoluteFolder(folder))
            {
                // cmd\git.exe sets up Git's environment the way Git for Windows' own shortcuts do.
                Add(Path.Combine(folder, "cmd", ExecutableName), GitInstallationSource.Registry);
            }
        }

        foreach (string folder in sources.GetPathFolders())
        {
            if (IsAbsoluteFolder(folder))
            {
                Add(Path.Combine(folder, ExecutableName), GitInstallationSource.Path);
            }
        }

        return candidates;

        void Add(string path, GitInstallationSource source)
        {
            if (!Path.IsPathFullyQualified(path) || path.Contains('"', StringComparison.Ordinal))
            {
                return;
            }

            string fullPath = Path.GetFullPath(path);
            if (seen.Add(fullPath))
            {
                candidates.Add(new GitCandidate(fullPath, source));
            }
        }
    }

    private static bool IsAbsoluteFolder(string folder) =>
        folder.Length > 0 && Path.IsPathFullyQualified(folder) && folder.IndexOfAny(Path.GetInvalidPathChars()) < 0;
}
