using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Tests.TestSupport.Gists;
using JitHub.Core.ViewModels.Gists;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Gists;

public sealed class GistEditorSessionTests
{
    [Fact]
    public void EditorFileDraft_ExposesCurrentFilenameToAutomation()
    {
        GistEditorFileDraft draft = new() { Filename = "first.txt" };
        List<string?> changedProperties = [];
        draft.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        Assert.Equal("Gist file first.txt", draft.AutomationName);

        draft.Filename = "renamed.txt";

        Assert.Equal("Gist file renamed.txt", draft.AutomationName);
        Assert.Contains(nameof(GistEditorFileDraft.AutomationName), changedProperties);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EditorFileDraft_WithoutAName_IsUntitled(string filename)
    {
        GistEditorFileDraft draft = new() { Filename = filename };

        Assert.Equal("Untitled Gist file", draft.AutomationName);
        Assert.True(draft.IsContentAvailable);
    }

    [Fact]
    public void CreateNew_StartsWithOneSelectedFile()
    {
        GistEditorSession session = GistEditorSession.CreateNew();

        Assert.True(session.IsNew);
        Assert.True(session.CanChangeVisibility);
        Assert.Equal("New gist", session.Title);
        GistEditorFileDraft file = Assert.Single(session.Files);
        Assert.Same(file, session.SelectedFile);
        Assert.Equal("file1.txt", file.Filename);
        Assert.Equal(string.Empty, file.OriginalFilename);
        Assert.True(session.CanSave);
        Assert.False(session.CanRemoveFile);
        Assert.False(session.RemoveFileCommand.CanExecute(null));
    }

    [Fact]
    public void CreateForEdit_LoadsTheGistsFilesInNameOrder()
    {
        GitHubGist gist = GistTestData.GistWithFiles(
            "one",
            "Notes",
            GistTestData.File("b.txt", "b"),
            GistTestData.File("A.txt", "a"),
            GistTestData.File("big.log", "partial", truncated: true),
            GistTestData.File("empty.txt", null));
        gist.Public = false;

        GistEditorSession session = GistEditorSession.CreateForEdit(gist);

        Assert.False(session.IsNew);
        Assert.False(session.CanChangeVisibility);
        Assert.Equal("Edit gist", session.Title);
        Assert.Equal("Notes", session.Description);
        Assert.False(session.IsPublic);
        Assert.Equal(["A.txt", "b.txt", "big.log", "empty.txt"], session.Files.Select(static file => file.Filename));
        Assert.Equal(["A.txt", "b.txt", "big.log", "empty.txt"], session.Files.Select(static file => file.OriginalFilename));
        Assert.Equal([true, true, false, false], session.Files.Select(static file => file.IsContentAvailable));
        Assert.Equal(string.Empty, session.Files[3].Content);
        Assert.Same(session.Files[0], session.SelectedFile);
        Assert.True(session.CanRemoveFile);
    }

    [Fact]
    public void CreateForEdit_WithoutFiles_AddsANewFile()
    {
        GistEditorSession session = GistEditorSession.CreateForEdit(GistTestData.GistWithFiles("one", null));

        Assert.Equal(string.Empty, session.Description);
        GistEditorFileDraft file = Assert.Single(session.Files);
        Assert.Equal("file1.txt", file.Filename);
        Assert.Same(file, session.SelectedFile);
    }

    [Fact]
    public void AddFile_SkipsNamesAlreadyInUse()
    {
        GistEditorSession session = GistEditorSession.CreateForEdit(GistTestData.GistWithFiles(
            "one",
            "Notes",
            GistTestData.File("FILE1.txt", "a"),
            GistTestData.File("file3.txt", "c")));

        session.AddFile();
        session.AddFile();

        Assert.Equal(["FILE1.txt", "file3.txt", "file2.txt", "file4.txt"], session.Files.Select(static file => file.Filename));
        Assert.Same(session.Files[3], session.SelectedFile);
    }

    [Fact]
    public void AddFileCommand_AddsAndSelectsAFile()
    {
        GistEditorSession session = GistEditorSession.CreateNew();
        List<string?> changes = [];
        session.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        session.AddFileCommand.Execute(null);

        Assert.Equal(2, session.Files.Count);
        Assert.Equal("file2.txt", session.SelectedFile?.Filename);
        Assert.True(session.CanRemoveFile);
        Assert.True(session.RemoveFileCommand.CanExecute(null));
        Assert.Contains(nameof(GistEditorSession.CanSave), changes);
        Assert.Contains(nameof(GistEditorSession.CanRemoveFile), changes);
    }

    [Fact]
    public void RemoveSelectedFile_SelectsTheFileThatTookItsPlace()
    {
        GistEditorSession session = GistEditorSession.CreateNew();
        session.AddFile();
        session.AddFile();
        session.SelectedFile = session.Files[1];

        session.RemoveFileCommand.Execute(null);

        Assert.Equal(["file1.txt", "file3.txt"], session.Files.Select(static file => file.Filename));
        Assert.Same(session.Files[1], session.SelectedFile);

        session.RemoveSelectedFile();

        Assert.Equal(["file1.txt"], session.Files.Select(static file => file.Filename));
        Assert.Same(session.Files[0], session.SelectedFile);
        Assert.False(session.CanRemoveFile);
    }

    [Fact]
    public void RemoveSelectedFile_KeepsTheLastFile()
    {
        GistEditorSession session = GistEditorSession.CreateNew();

        session.RemoveSelectedFile();

        Assert.Single(session.Files);
    }

    [Fact]
    public void RemovedFile_NoLongerChangesValidation()
    {
        GistEditorSession session = GistEditorSession.CreateNew();
        session.AddFile();
        GistEditorFileDraft removed = session.SelectedFile!;
        session.RemoveSelectedFile();
        List<string?> changes = [];
        session.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        removed.Filename = string.Empty;

        Assert.Empty(changes);
        Assert.True(session.CanSave);
    }

    [Fact]
    public void CanSave_RequiresDistinctNonBlankNames()
    {
        GistEditorSession session = GistEditorSession.CreateNew();
        session.AddFile();
        List<string?> changes = [];
        session.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        session.Files[1].Filename = "  ";
        Assert.False(session.CanSave);

        session.Files[1].Filename = " FILE1.TXT ";
        Assert.False(session.CanSave);

        session.Files[1].Filename = "other.txt";
        Assert.True(session.CanSave);
        Assert.Contains(nameof(GistEditorSession.CanSave), changes);
    }

    [Fact]
    public void ChangingDraftContent_RechecksValidation()
    {
        GistEditorSession session = GistEditorSession.CreateNew();
        List<string?> changes = [];
        session.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        session.Files[0].Content = "text";

        Assert.Equal([nameof(GistEditorSession.CanRemoveFile), nameof(GistEditorSession.CanSave)], changes);
    }

    [Fact]
    public void EditorSession_PreservesMultilineContentInCreateRequest()
    {
        GistEditorSession session = GistEditorSession.CreateNew();
        session.SelectedFile!.Filename = "sample.cs";
        session.SelectedFile.Content = "line one\r\nline two\r\nline three";

        GitHubGistCreateRequest request = session.BuildCreateRequest();

        Assert.True(session.CanSave);
        Assert.Equal("line one\r\nline two\r\nline three", request.Files["sample.cs"].Content);
    }

    [Fact]
    public void BuildCreateRequest_TrimsTheDescriptionAndNames()
    {
        GistEditorSession session = GistEditorSession.CreateNew();
        session.Description = "  Notes  ";
        session.IsPublic = true;
        session.SelectedFile!.Filename = "  a.txt ";
        session.SelectedFile.Content = " body ";

        GitHubGistCreateRequest request = session.BuildCreateRequest();

        Assert.Equal("Notes", request.Description);
        Assert.True(request.Public);
        KeyValuePair<string, GitHubGistFileWriteRequest> file = Assert.Single(request.Files);
        Assert.Equal("a.txt", file.Key);
        Assert.Equal(" body ", file.Value.Content);
    }

    [Fact]
    public void EditorSession_AddAndRemovePreserveDistinctDisplayedDraftFields()
    {
        GistEditorSession session = GistEditorSession.CreateNew();
        GistEditorFileDraft first = Assert.IsType<GistEditorFileDraft>(session.SelectedFile);
        session.CommitDisplayedFile(first, "first.cs", "first content", commitContent: true);

        session.AddFile();
        GistEditorFileDraft second = Assert.IsType<GistEditorFileDraft>(session.SelectedFile);
        session.CommitDisplayedFile(second, "second.md", "second content", commitContent: true);

        session.AddFile();
        session.RemoveSelectedFile();

        Assert.Collection(
            session.Files,
            file =>
            {
                Assert.Equal("first.cs", file.Filename);
                Assert.Equal("first content", file.Content);
            },
            file =>
            {
                Assert.Equal("second.md", file.Filename);
                Assert.Equal("second content", file.Content);
            });
        GitHubGistCreateRequest request = session.BuildCreateRequest();
        Assert.Equal("first content", request.Files["first.cs"].Content);
        Assert.Equal("second content", request.Files["second.md"].Content);
    }

    [Fact]
    public void CommitDisplayedFile_IgnoresAFileFromAnotherSession()
    {
        GistEditorSession session = GistEditorSession.CreateNew();
        GistEditorFileDraft stranger = new() { Filename = "stranger.txt" };

        session.CommitDisplayedFile(stranger, "renamed.txt", "content", commitContent: true);
        session.CommitDisplayedFile(null, "renamed.txt", "content", commitContent: true);

        Assert.Equal("stranger.txt", stranger.Filename);
        Assert.Equal("file1.txt", session.Files[0].Filename);
    }

    [Fact]
    public void CommitDisplayedFile_WithoutContent_OnlyRenames()
    {
        GistEditorSession session = GistEditorSession.CreateNew();
        GistEditorFileDraft file = session.Files[0];
        file.Content = "kept";

        session.CommitDisplayedFile(file, "renamed.txt", "replaced", commitContent: false);

        Assert.Equal("renamed.txt", file.Filename);
        Assert.Equal("kept", file.Content);
    }

    [Fact]
    public void CommitDisplayedFile_ForUnavailableContent_OnlyRenames()
    {
        GistEditorSession session = GistEditorSession.CreateForEdit(GistTestData.Gist("one", "Large file", truncated: true));
        GistEditorFileDraft file = session.Files[0];

        session.CommitDisplayedFile(file, "renamed.txt", "replaced", commitContent: true);

        Assert.Equal("renamed.txt", file.Filename);
        Assert.Equal("partial", file.Content);
    }

    [Fact]
    public void EditorSession_RenamesUnavailableFileWithoutOverwritingItsContent()
    {
        GitHubGist gist = GistTestData.Gist("one", "Large file", truncated: true);
        GistEditorSession session = GistEditorSession.CreateForEdit(gist);

        session.SelectedFile!.Filename = "renamed.txt";
        GitHubGistUpdateRequest request = session.BuildUpdateRequest(gist);

        GitHubGistFileUpdateRequest update = Assert.IsType<GitHubGistFileUpdateRequest>(request.Files["sample.txt"]);
        Assert.Equal("renamed.txt", update.Filename);
        Assert.Null(update.Content);
    }

    [Fact]
    public void BuildUpdateRequest_SendsOnlyWhatChanged()
    {
        GitHubGist gist = GistTestData.GistWithFiles(
            "one",
            "Notes",
            GistTestData.File("same.txt", "same"),
            GistTestData.File("edited.txt", "before"),
            GistTestData.File("renamed.txt", "moved"),
            GistTestData.File("removed.txt", "gone"));
        GistEditorSession session = GistEditorSession.CreateForEdit(gist);
        session.Description = "  New notes ";
        session.Files.Single(static file => file.Filename == "edited.txt").Content = "after";
        session.Files.Single(static file => file.Filename == "renamed.txt").Filename = " moved.txt ";
        session.SelectedFile = session.Files.Single(static file => file.Filename == "removed.txt");
        session.RemoveSelectedFile();
        session.AddFile();
        session.SelectedFile!.Filename = " added.txt ";
        session.SelectedFile.Content = "new";

        GitHubGistUpdateRequest request = session.BuildUpdateRequest(gist);

        Assert.Equal("New notes", request.Description);
        Assert.Equal(5, request.Files.Count);
        Assert.Null(request.Files["removed.txt"]);
        AssertUpdate(request, "same.txt", null, null);
        AssertUpdate(request, "edited.txt", null, "after");
        AssertUpdate(request, "renamed.txt", "moved.txt", null);
        AssertUpdate(request, "added.txt", null, "new");
    }

    [Fact]
    public void BuildUpdateRequest_ForAFileMissingFromTheOriginal_SendsItsContent()
    {
        GitHubGist gist = GistTestData.Gist("one", "Notes");
        GistEditorSession session = GistEditorSession.CreateForEdit(gist);
        GitHubGist withoutFiles = GistTestData.GistWithFiles("one", "Notes");

        GitHubGistUpdateRequest request = session.BuildUpdateRequest(withoutFiles);

        AssertUpdate(request, "sample.txt", null, "content");
    }

    private static void AssertUpdate(GitHubGistUpdateRequest request, string key, string? filename, string? content)
    {
        GitHubGistFileUpdateRequest update = Assert.IsType<GitHubGistFileUpdateRequest>(request.Files[key]);
        Assert.Equal(filename, update.Filename);
        Assert.Equal(content, update.Content);
    }
}
