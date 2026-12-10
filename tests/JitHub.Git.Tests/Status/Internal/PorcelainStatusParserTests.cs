using System.Text;
using JitHub.Git.Status;
using JitHub.Git.Status.Internal;
using Xunit;

namespace JitHub.Git.Tests.Status.Internal;

public sealed class PorcelainStatusParserTests
{
    private const string Head = "0123456789abcdef0123456789abcdef01234567";
    private const string Blob = "89abcdef0123456789abcdef0123456789abcdef";

    [Fact]
    public void Parse_ReadsTheBranchHeaders()
    {
        GitStatusSnapshot snapshot = Parse(
            $"# branch.oid {Head}",
            "# branch.head feature/one",
            "# branch.upstream origin/feature/one",
            "# branch.ab +2 -13",
            "# stash 4");

        Assert.Equal(Head, snapshot.Branch.CommitId);
        Assert.Equal("feature/one", snapshot.Branch.HeadName);
        Assert.False(snapshot.Branch.IsDetached);
        Assert.Equal("origin/feature/one", snapshot.Branch.Upstream);
        Assert.Equal(2, snapshot.Branch.Ahead);
        Assert.Equal(13, snapshot.Branch.Behind);
        Assert.Equal(4, snapshot.StashCount);
        Assert.Empty(snapshot.Entries);
    }

    [Fact]
    public void Parse_ReadsANewRepositoryOnADetachedHead()
    {
        GitStatusSnapshot snapshot = Parse("# branch.oid (initial)", "# branch.head (detached)");

        Assert.Null(snapshot.Branch.CommitId);
        Assert.Null(snapshot.Branch.HeadName);
        Assert.True(snapshot.Branch.IsDetached);
        Assert.Null(snapshot.Branch.Upstream);
        Assert.Null(snapshot.Branch.Ahead);
        Assert.Equal(0, snapshot.StashCount);
    }

    [Fact]
    public void Parse_SkipsHeadersFromNewerGitVersions()
    {
        GitStatusSnapshot snapshot = Parse("# branch.head main", "# branch.future something new", "# lonely");

        Assert.Equal("main", snapshot.Branch.HeadName);
    }

    [Fact]
    public void Parse_ReadsChangedFilesWithSpacesInTheirNames()
    {
        GitStatusSnapshot snapshot = Parse(
            $"1 .M N... 100644 100644 100644 {Blob} {Blob} docs/read me.md",
            $"1 A. N... 000000 100644 100644 0000000000000000000000000000000000000000 {Blob} new.txt",
            $"1 D. N... 100644 000000 000000 {Blob} 0000000000000000000000000000000000000000 gone.txt",
            $"1 .T N... 100644 100644 120000 {Blob} {Blob} link");

        Assert.Collection(
            snapshot.Entries,
            entry => AssertEntry(entry, GitStatusEntryKind.Changed, "docs/read me.md", GitChange.None, GitChange.Modified),
            entry => AssertEntry(entry, GitStatusEntryKind.Changed, "new.txt", GitChange.Added, GitChange.None),
            entry => AssertEntry(entry, GitStatusEntryKind.Changed, "gone.txt", GitChange.Deleted, GitChange.None),
            entry => AssertEntry(entry, GitStatusEntryKind.Changed, "link", GitChange.None, GitChange.TypeChanged));
        Assert.Equal(Blob, snapshot.Entries[0].IndexObjectId);
        Assert.Null(snapshot.Entries[0].Submodule);
    }

    [Fact]
    public void Parse_ReadsARenameAndItsOriginalPath()
    {
        GitStatusSnapshot snapshot = Parse(
            $"2 RM N... 100644 100644 100644 {Blob} {Blob} R87 new name.txt",
            "old name.txt",
            "? after.txt");

        Assert.Collection(
            snapshot.Entries,
            entry =>
            {
                AssertEntry(entry, GitStatusEntryKind.RenamedOrCopied, "new name.txt", GitChange.Renamed, GitChange.Modified);
                Assert.Equal("old name.txt", entry.OriginalPath);
            },
            entry => AssertEntry(entry, GitStatusEntryKind.Untracked, "after.txt", GitChange.None, GitChange.None));
    }

    [Fact]
    public void Parse_ReadsConflictsUntrackedAndIgnoredFiles()
    {
        GitStatusSnapshot snapshot = Parse(
            $"u UU N... 100644 100644 100644 100644 {Blob} {Blob} {Blob} conflict.txt",
            $"u AU N... 000000 100644 100644 100644 0000000000000000000000000000000000000000 {Blob} {Blob} added by us.txt",
            "? folder/untracked.txt",
            "! build/output.log");

        Assert.Collection(
            snapshot.Entries,
            entry => AssertEntry(entry, GitStatusEntryKind.Unmerged, "conflict.txt", GitChange.Unmerged, GitChange.Unmerged),
            entry => AssertEntry(entry, GitStatusEntryKind.Unmerged, "added by us.txt", GitChange.Added, GitChange.Unmerged),
            entry => AssertEntry(entry, GitStatusEntryKind.Untracked, "folder/untracked.txt", GitChange.None, GitChange.None),
            entry => AssertEntry(entry, GitStatusEntryKind.Ignored, "build/output.log", GitChange.None, GitChange.None));
    }

    [Fact]
    public void Parse_ReadsSubmoduleStates()
    {
        GitStatusSnapshot snapshot = Parse(
            $"1 .M SC.U 160000 160000 160000 {Blob} {Blob} libs/one",
            $"1 .M S.M. 160000 160000 160000 {Blob} {Blob} libs/two");

        GitSubmoduleState first = snapshot.Entries[0].Submodule!;
        Assert.True(first.CommitChanged);
        Assert.False(first.HasTrackedChanges);
        Assert.True(first.HasUntrackedFiles);
        GitSubmoduleState second = snapshot.Entries[1].Submodule!;
        Assert.False(second.CommitChanged);
        Assert.True(second.HasTrackedChanges);
        Assert.False(second.HasUntrackedFiles);
    }

    [Fact]
    public void Parse_ReadsUtf8Paths()
    {
        GitStatusSnapshot snapshot = Parse("? naïve 名前 🙂.txt");

        Assert.Equal("naïve 名前 🙂.txt", Assert.Single(snapshot.Entries).Path);
    }

    [Fact]
    public void Parse_ReadsEmptyOutput()
    {
        GitStatusSnapshot snapshot = PorcelainStatusParser.Parse([]);

        Assert.Empty(snapshot.Entries);
        Assert.Null(snapshot.Branch.CommitId);
    }

    [Theory]
    [InlineData("? unterminated", false)]
    [InlineData("x what.txt", true)]
    [InlineData("?", true)]
    [InlineData("? ", true)]
    [InlineData("1 .M N... 100644 100644 100644 abc", true)]
    [InlineData("1 .Z N... 100644 100644 100644 abc abc file.txt", true)]
    [InlineData("1 .M X... 100644 100644 100644 abc abc file.txt", true)]
    [InlineData("2 R. N... 100644 100644 100644 abc abc R100 renamed.txt", true)]
    [InlineData("# branch.ab 2 -3", true)]
    [InlineData("# branch.ab +2 -x", true)]
    [InlineData("# stash -1", true)]
    public void Parse_RefusesMalformedOutput(string record, bool terminated)
    {
        byte[] output = Encoding.UTF8.GetBytes(terminated ? record + "\0" : record);

        Assert.Throws<FormatException>(() => PorcelainStatusParser.Parse(output));
    }

    private static GitStatusSnapshot Parse(params string[] records) =>
        PorcelainStatusParser.Parse(Encoding.UTF8.GetBytes(string.Concat(records.Select(static record => record + "\0"))));

    private static void AssertEntry(GitStatusEntry entry, GitStatusEntryKind kind, string path, GitChange index, GitChange worktree)
    {
        Assert.Equal(kind, entry.Kind);
        Assert.Equal(path, entry.Path);
        Assert.Equal(index, entry.IndexChange);
        Assert.Equal(worktree, entry.WorktreeChange);
    }
}
