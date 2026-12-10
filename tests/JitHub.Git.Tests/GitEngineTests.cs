using JitHub.Git.Discovery;
using JitHub.Git.Tests.TestSupport;
using Xunit;

namespace JitHub.Git.Tests;

public sealed class GitEngineTests
{
    [Theory]
    [InlineData("2.55.0.windows.5")]
    [InlineData("2.60.0")]
    public void Constructor_RefusesAGitJitHubDoesntSupport(string version)
    {
        Assert.True(GitVersion.TryParse(version, out GitVersion? parsed));
        GitInstallation installation = new(TestEngines.FakeExecutable, parsed, GitInstallationSource.Path);

        Assert.Throws<ArgumentException>(() => new GitEngine(installation, new GitEngineOptions(TestEngines.OutputDirectory)));
    }

    [Fact]
    public void DeleteFinishedOutputFiles_DeletesOnlyOutputFiles()
    {
        string directory = Path.Combine(Path.GetTempPath(), "jithub-git-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "a.out"), "output");
            File.WriteAllText(Path.Combine(directory, "a.err"), "error");
            File.WriteAllText(Path.Combine(directory, "keep.txt"), "other");
            GitEngine engine = new(
                new GitInstallation(TestEngines.FakeExecutable, GitVersionPolicy.MinimumSupported, GitInstallationSource.Path),
                new GitEngineOptions(directory));

            Assert.Equal(2, engine.DeleteFinishedOutputFiles());
            Assert.Equal(["keep.txt"], Directory.GetFiles(directory).Select(Path.GetFileName));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DeleteFinishedOutputFiles_KeepsFilesAProgramStillHasOpen()
    {
        string directory = Path.Combine(Path.GetTempPath(), "jithub-git-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string open = Path.Combine(directory, "running.out");
            using FileStream stream = new(open, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite);
            GitEngine engine = new(
                new GitInstallation(TestEngines.FakeExecutable, GitVersionPolicy.MinimumSupported, GitInstallationSource.Path),
                new GitEngineOptions(directory));

            Assert.Equal(0, engine.DeleteFinishedOutputFiles());
            Assert.True(File.Exists(open));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("relative")]
    [InlineData(@"\rooted")]
    [InlineData("C:drive-relative")]
    public void Options_RequireAFullyQualifiedFolder(string path)
    {
        Assert.Throws<ArgumentException>(() => new GitEngineOptions(path));
    }
}
