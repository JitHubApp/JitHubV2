namespace JitHub.Git.Discovery.Internal;

/// <summary>Where Git for Windows records its installation folders.</summary>
internal interface IGitInstallationSources
{
    /// <summary>The <c>InstallPath</c> values of the Git for Windows registry entries.</summary>
    IEnumerable<string> GetRegistryInstallFolders();

    /// <summary>
    /// The <c>PATH</c> folders, read again from the registry so a new installation is found
    /// without restarting JitHub, then the process's own <c>PATH</c>.
    /// </summary>
    IEnumerable<string> GetPathFolders();

    bool FileExists(string path);
}
