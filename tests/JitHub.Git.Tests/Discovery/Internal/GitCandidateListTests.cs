using JitHub.Git.Discovery;
using JitHub.Git.Discovery.Internal;
using Xunit;

namespace JitHub.Git.Tests.Discovery.Internal;

public sealed class GitCandidateListTests
{
    [Fact]
    public void Build_ListsTheSettingThenTheRegistryThenPath()
    {
        Sources sources = new(
            registry: [@"C:\Program Files\Git"],
            path: [@"C:\Windows\system32", @"C:\Program Files\Git\cmd", @"C:\PortableGit\cmd"]);

        IReadOnlyList<GitCandidate> candidates = GitCandidateList.Build(@"D:\Git\cmd\git.exe", sources);

        Assert.Equal(
            [
                new GitCandidate(@"D:\Git\cmd\git.exe", GitInstallationSource.Setting),
                new GitCandidate(@"C:\Program Files\Git\cmd\git.exe", GitInstallationSource.Registry),
                new GitCandidate(@"C:\Windows\system32\git.exe", GitInstallationSource.Path),
                new GitCandidate(@"C:\PortableGit\cmd\git.exe", GitInstallationSource.Path),
            ],
            candidates);
    }

    [Theory]
    [InlineData(".")]
    [InlineData("tools")]
    [InlineData(@"..\Git\cmd")]
    [InlineData(@"\Git\cmd")]
    [InlineData("C:Git")]
    [InlineData("")]
    public void Build_SkipsPathFoldersThatArentAbsolute(string folder)
    {
        IReadOnlyList<GitCandidate> candidates = GitCandidateList.Build(null, new Sources(registry: [], path: [folder]));

        Assert.Empty(candidates);
    }

    [Fact]
    public void Build_SkipsARelativeSettingAndRegistryFolder()
    {
        IReadOnlyList<GitCandidate> candidates = GitCandidateList.Build("git.exe", new Sources(registry: ["Git"], path: []));

        Assert.Empty(candidates);
    }

    [Fact]
    public void Build_ListsEachProgramOnceIgnoringCase()
    {
        Sources sources = new(
            registry: [@"C:\Program Files\Git", @"c:\program files\git\"],
            path: [@"C:\PROGRAM FILES\GIT\CMD"]);

        IReadOnlyList<GitCandidate> candidates = GitCandidateList.Build(null, sources);

        GitCandidate candidate = Assert.Single(candidates);
        Assert.Equal(GitInstallationSource.Registry, candidate.Source);
    }

    private sealed class Sources(string[] registry, string[] path) : IGitInstallationSources
    {
        public IEnumerable<string> GetRegistryInstallFolders() => registry;

        public IEnumerable<string> GetPathFolders() => path;

        public bool FileExists(string path) => true;
    }
}
