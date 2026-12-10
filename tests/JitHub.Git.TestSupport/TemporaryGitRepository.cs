using System.Diagnostics;
using System.Text;

namespace JitHub.Git.TestSupport;

/// <summary>
/// A repository in a new temporary folder, with its own home folder so the user's global Git
/// settings never apply. Setup commands also skip the system settings. Deleted on dispose.
/// </summary>
public sealed class TemporaryGitRepository : IDisposable
{
    private TemporaryGitRepository(string root)
    {
        Root = root;
        Path = System.IO.Path.Combine(root, "repo");
        HomeDirectory = System.IO.Path.Combine(root, "home");
        Directory.CreateDirectory(Path);
        Directory.CreateDirectory(HomeDirectory);
    }

    /// <summary>The folder holding the repository, its home folder and any scratch files.</summary>
    public string Root { get; }

    /// <summary>The repository's worktree.</summary>
    public string Path { get; }

    /// <summary>The home folder Git reads global settings from.</summary>
    public string HomeDirectory { get; }

    /// <summary>Creates a repository on branch <c>main</c> with a committer and LF line endings.</summary>
    /// <param name="objectFormat">The object format, such as <c>sha256</c>, or null for the default.</param>
    public static TemporaryGitRepository Create(string? objectFormat = null)
    {
        string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jithub-git-tests", Guid.NewGuid().ToString("N"));
        TemporaryGitRepository repository = new(root);
        try
        {
            List<string> init = ["init", "--quiet", "--initial-branch=main"];
            if (objectFormat is not null)
            {
                init.Add("--object-format=" + objectFormat);
            }

            repository.Git([.. init, "."]);
            repository.Git("config", "user.name", "JitHub Tests");
            repository.Git("config", "user.email", "tests@jithub.invalid");
            repository.Git("config", "core.autocrlf", "false");
            repository.Git("config", "commit.gpgSign", "false");
            return repository;
        }
        catch
        {
            repository.Dispose();
            throw;
        }
    }

    /// <summary>Runs Git in the worktree and returns its output. Throws when Git fails.</summary>
    public string Git(params string[] arguments) => GitIn(Path, arguments);

    /// <summary>Runs Git in another folder of this test, with the same isolated settings.</summary>
    public string GitIn(string workingDirectory, params string[] arguments)
    {
        ProcessStartInfo startInfo = new(GitIntegrationSettings.ExecutablePath)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (string name in startInfo.Environment.Keys.Where(static name => name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            startInfo.Environment.Remove(name);
        }

        startInfo.Environment.Remove("XDG_CONFIG_HOME");
        startInfo.Environment["HOME"] = HomeDirectory;
        startInfo.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        startInfo.Environment["GIT_TERMINAL_PROMPT"] = "0";

        using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("Git didn't start.");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"git {string.Join(' ', arguments)} exited with {process.ExitCode}: {error.Result}");
        }

        return output.Result;
    }

    /// <summary>Writes a file in the worktree, creating its folders, with the exact bytes given.</summary>
    public string WriteFile(string relativePath, string content)
    {
        string fullPath = System.IO.Path.Combine(Path, relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullPath)!);
        File.WriteAllBytes(fullPath, Encoding.UTF8.GetBytes(content));
        return fullPath;
    }

    /// <summary>Stages everything and commits it.</summary>
    public void CommitAll(string message)
    {
        Git("add", "--all");
        Git("commit", "--quiet", "--message", message);
    }

    /// <summary>
    /// A path in this test's folder, outside the worktree, with forward slashes so Git's shell
    /// can use it.
    /// </summary>
    public string ScratchPath(string name) => System.IO.Path.Combine(Root, name).Replace('\\', '/');

    /// <summary>
    /// Environment variables for the code under test: the process's own, with this test's home
    /// folder so the user's global settings don't apply. Git's system settings still apply.
    /// </summary>
    public IReadOnlyDictionary<string, string> CreateHostEnvironment()
    {
        Dictionary<string, string> variables = new(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string name && entry.Value is string value)
            {
                variables[name] = value;
            }
        }

        variables.Remove("XDG_CONFIG_HOME");
        variables["HOME"] = HomeDirectory;
        return variables;
    }

    public void Dispose()
    {
        if (!Directory.Exists(Root))
        {
            return;
        }

        // Git marks its object files read-only.
        foreach (string file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(Root, recursive: true);
    }
}
