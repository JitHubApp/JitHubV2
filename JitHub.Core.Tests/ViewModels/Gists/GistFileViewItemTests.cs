using System.Globalization;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Gists;
using JitHub.Core.Tests.TestSupport.Gists;
using JitHub.Core.ViewModels.Gists;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Gists;

public sealed class GistFileViewItemTests
{
    [Fact]
    public void Create_ShowsTheFilesText()
    {
        GistFileViewItem item = GistFileViewItem.Create(GistTestData.File("main.cs", "class A {}", "C#", 1536));

        Assert.Equal("main.cs", item.StableKey);
        Assert.Equal("main.cs", item.Filename);
        Assert.Equal("C#", item.LanguageText);
        Assert.Equal(KiloBytes(1.5), item.SizeText);
        Assert.Equal("class A {}", item.ContentText);
        Assert.False(item.IsPreviewCapped);
        Assert.Equal(string.Empty, item.PreviewStatus);
        Assert.False(item.IsTruncated);
        Assert.Equal(string.Empty, item.TruncationText);
        Assert.Equal($"main.cs, C#, {KiloBytes(1.5)}", item.AutomationName);
    }

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1023, "1023 B")]
    public void SizeText_BelowOneKilobyte_UsesBytes(int size, string expected)
    {
        GistFileViewItem item = GistFileViewItem.Create(GistTestData.File("a.txt", "a", size: size));

        Assert.Equal(expected, item.SizeText);
    }

    [Theory]
    [InlineData(1024, 1.0)]
    [InlineData(10 * 1024 + 300, 10.3)]
    public void SizeText_FromOneKilobyte_UsesKilobytesWithOneDecimal(int size, double expected)
    {
        GistFileViewItem item = GistFileViewItem.Create(GistTestData.File("a.txt", "a", size: size));

        Assert.Equal(KiloBytes(expected), item.SizeText);
    }

    [Fact]
    public void BlankNameAndLanguage_FallBackToFileAndText()
    {
        GistFileViewItem item = GistFileViewItem.Create(GistTestData.File(" ", "a", language: " "));

        Assert.Equal("file", item.Filename);
        Assert.Equal("Text", item.LanguageText);
    }

    [Fact]
    public void TruncatedFileWithoutContent_ExplainsWhatIsMissing()
    {
        GistFileViewItem item = GistFileViewItem.Create(GistTestData.File("big.log", null, truncated: true));

        Assert.True(item.IsTruncated);
        Assert.Equal("GitHub did not include this large file in the gist response.", item.ContentText);
        Assert.Equal("This preview is incomplete. Load the full file to inspect all content.", item.TruncationText);
    }

    [Fact]
    public void FileWithoutContent_AsksToSelectItAgain()
    {
        GistFileViewItem item = GistFileViewItem.Create(GistTestData.File("a.txt", null));

        Assert.Equal("Select the file again after the gist finishes loading.", item.ContentText);
    }

    [Fact]
    public void LargeContent_IsCappedBeforeThePreview()
    {
        string content = new('x', GistFileRenderPolicy.MaximumPreviewCharacters + 10);

        GistFileViewItem item = GistFileViewItem.Create(GistTestData.File("big.txt", content));

        Assert.True(item.IsPreviewCapped);
        Assert.Equal(GistFileRenderPolicy.MaximumPreviewCharacters, item.ContentText.Length);
        Assert.Equal(GistFileRenderPolicy.Create(content).StatusText, item.PreviewStatus);
        Assert.Same(content, item.File.Content);
    }

    [Fact]
    public void ApplyFile_WithTheSameFile_RaisesNothing()
    {
        GistFileViewItem item = GistFileViewItem.Create(GistTestData.File("a.txt", "a", "Text", 1));
        GitHubGistFile next = GistTestData.File("a.txt", "a", "Text", 1);
        List<string?> changes = [];
        item.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        bool changed = item.ApplyFile(next);

        Assert.False(changed);
        Assert.Same(next, item.File);
        Assert.Empty(changes);
    }

    [Theory]
    [InlineData("b.txt", "a", "Text", 1, false)]
    [InlineData("a.txt", "b", "Text", 1, false)]
    [InlineData("a.txt", "a", "C#", 1, false)]
    [InlineData("a.txt", "a", "Text", 2, false)]
    [InlineData("a.txt", "a", "Text", 1, true)]
    public void ApplyFile_WithAnyChange_RaisesEveryFileProperty(
        string filename,
        string content,
        string language,
        int size,
        bool truncated)
    {
        GistFileViewItem item = GistFileViewItem.Create(GistTestData.File("a.txt", "a", "Text", 1));
        List<string?> changes = [];
        item.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        bool changed = item.ApplyFile(GistTestData.File(filename, content, language, size, truncated));

        Assert.True(changed);
        Assert.Equal(
            [
                nameof(GistFileViewItem.File),
                nameof(GistFileViewItem.StableKey),
                nameof(GistFileViewItem.Filename),
                nameof(GistFileViewItem.LanguageText),
                nameof(GistFileViewItem.SizeText),
                nameof(GistFileViewItem.ContentText),
                nameof(GistFileViewItem.IsPreviewCapped),
                nameof(GistFileViewItem.PreviewStatus),
                nameof(GistFileViewItem.IsTruncated),
                nameof(GistFileViewItem.TruncationText),
                nameof(GistFileViewItem.AutomationName)
            ],
            changes);
    }

    private static string KiloBytes(double value) =>
        $"{value.ToString("0.#", CultureInfo.CurrentCulture)} KB";

    [Fact]
    public void ApplyFullContent_ReplacesThePartialPreview()
    {
        GitHubGistFile file = GistTestData.File("big.txt", "partial", truncated: true);
        GistFileViewItem item = GistFileViewItem.Create(file);
        List<string?> changes = [];
        item.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        item.ApplyFullContent("full content");

        Assert.Equal("full content", file.Content);
        Assert.False(file.Truncated);
        Assert.Equal("full content", item.ContentText);
        Assert.False(item.IsTruncated);
        Assert.Equal(string.Empty, item.TruncationText);
        Assert.Equal(
            [
                nameof(GistFileViewItem.File),
                nameof(GistFileViewItem.ContentText),
                nameof(GistFileViewItem.IsPreviewCapped),
                nameof(GistFileViewItem.PreviewStatus),
                nameof(GistFileViewItem.IsTruncated),
                nameof(GistFileViewItem.TruncationText),
                nameof(GistFileViewItem.AutomationName)
            ],
            changes);
    }
}
