using System.Security;
using Microsoft.Win32;

namespace JitHub.Git.Discovery.Internal;

/// <summary>Reads Git's installation folders from the Windows registry and <c>PATH</c>.</summary>
internal sealed class WindowsGitInstallationSources : IGitInstallationSources
{
    private const string GitForWindowsKey = @"SOFTWARE\GitForWindows";
    private const string MachineEnvironmentKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment";
    private const string UserEnvironmentKey = "Environment";

    public IEnumerable<string> GetRegistryInstallFolders()
    {
        foreach (RegistryHive hive in (RegistryHive[])[RegistryHive.LocalMachine, RegistryHive.CurrentUser])
        {
            foreach (RegistryView view in (RegistryView[])[RegistryView.Registry64, RegistryView.Registry32])
            {
                if (ReadValue(hive, view, GitForWindowsKey, "InstallPath") is { } folder)
                {
                    yield return folder;
                }
            }
        }
    }

    public IEnumerable<string> GetPathFolders()
    {
        // Windows builds PATH from the machine value, then the user's.
        string?[] values =
        [
            ReadValue(RegistryHive.LocalMachine, RegistryView.Default, MachineEnvironmentKey, "Path"),
            ReadValue(RegistryHive.CurrentUser, RegistryView.Default, UserEnvironmentKey, "Path"),
            Environment.GetEnvironmentVariable("PATH"),
        ];

        foreach (string? value in values)
        {
            if (value is null)
            {
                continue;
            }

            foreach (string folder in value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                yield return folder.Trim('"');
            }
        }
    }

    public bool FileExists(string path) => File.Exists(path);

    private static string? ReadValue(RegistryHive hive, RegistryView view, string keyPath, string valueName)
    {
        try
        {
            using RegistryKey root = RegistryKey.OpenBaseKey(hive, view);
            using RegistryKey? key = root.OpenSubKey(keyPath);
            return key?.GetValue(valueName) is string value
                ? Environment.ExpandEnvironmentVariables(value)
                : null;
        }
        catch (SecurityException)
        {
            // The key can't be read by this account, so it contributes no folders.
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            // Same as above.
            return null;
        }
        catch (IOException)
        {
            // The key was deleted while being read, so it contributes no folders.
            return null;
        }
    }
}
