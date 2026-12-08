using System.Globalization;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Tests.TestSupport.Gists;
using JitHub.Core.ViewModels.Gists;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Gists;

public sealed class GistViewItemTests
{
    [Fact]
    public void Create_ShowsTheGistsListText()
    {
        GitHubGist gist = GistTestData.GistWithFiles(
            "abc",
            "  Build notes  ",
            GistTestData.File("b.md", "b"),
            GistTestData.File("A.cs", "a"));
        gist.Public = false;
        gist.UpdatedAt = DateTimeOffset.Now.AddSeconds(-10);

        GistViewItem item = GistViewItem.Create(gist);

        Assert.Same(gist, item.Gist);
        Assert.Equal("abc", item.StableKey);
        Assert.Equal("GistRow_abc", item.AutomationId);
        Assert.Equal("Build notes", item.Title);
        Assert.Equal("A.cs +1", item.FileSummary);
        Assert.Equal("Secret", item.VisibilityText);
        Assert.Equal("Updated just now", item.UpdatedText);
        Assert.Equal("Build notes, Secret, A.cs +1, Updated just now", item.AutomationName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void AutomationId_WithoutAnId_SaysUnknown(string id)
    {
        GistViewItem item = GistViewItem.Create(GistTestData.Gist(id, "Notes"));

        Assert.Equal("GistRow_unknown", item.AutomationId);
    }

    [Fact]
    public void Title_WithoutADescription_UsesTheFirstFilename()
    {
        GistViewItem item = GistViewItem.Create(GistTestData.Gist("one", "   "));

        Assert.Equal("sample.txt", item.Title);
        Assert.Equal("Public", item.VisibilityText);
    }

    [Fact]
    public void Title_WithoutADescriptionOrFiles_SaysUntitled()
    {
        GistViewItem item = GistViewItem.Create(GistTestData.GistWithFiles("one", null));

        Assert.Equal("Untitled gist", item.Title);
        Assert.Equal("No files", item.FileSummary);
    }

    [Theory]
    [InlineData(5, "Updated 5m ago")]
    [InlineData(90, "Updated 1h ago")]
    [InlineData(60 * 5, "Updated 5h ago")]
    [InlineData(60 * 24 * 3, "Updated 3d ago")]
    [InlineData(60 * 24 * 29, "Updated 29d ago")]
    public void UpdatedText_DescribesRecentUpdatesRelatively(int minutesAgo, string expected)
    {
        GitHubGist gist = GistTestData.Gist("one", "Notes", updatedAt: DateTimeOffset.Now.AddMinutes(-minutesAgo).AddSeconds(-5));

        Assert.Equal(expected, GistViewItem.Create(gist).UpdatedText);
    }

    [Fact]
    public void UpdatedText_AfterThirtyDays_ShowsTheLocalDate()
    {
        DateTimeOffset updated = DateTimeOffset.Now.AddDays(-45);
        GitHubGist gist = GistTestData.Gist("one", "Notes", updatedAt: updated);

        Assert.Equal(
            updated.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.CurrentCulture),
            GistViewItem.Create(gist).UpdatedText);
    }

    [Fact]
    public void ApplyGist_WithTheSameListText_KeepsTheNewGistQuietly()
    {
        DateTimeOffset updated = DateTimeOffset.Now.AddHours(-2);
        GistViewItem item = GistViewItem.Create(GistTestData.Gist("one", "Notes", updatedAt: updated));
        GitHubGist next = GistTestData.Gist("one", "Notes", updatedAt: updated);
        next.CreatedAt = item.Gist.CreatedAt;
        next.Files["sample.txt"].Content = "new content";
        List<string?> changes = [];
        item.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        bool changed = item.ApplyGist(next);

        Assert.False(changed);
        Assert.Same(next, item.Gist);
        Assert.Empty(changes);
    }

    [Fact]
    public void ApplyGist_WithNewListText_RaisesEveryListProperty()
    {
        GistViewItem item = GistViewItem.Create(GistTestData.Gist("one", "Before"));
        List<string?> changes = [];
        item.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        bool changed = item.ApplyGist(GistTestData.Gist("one", "After"));

        Assert.True(changed);
        Assert.Equal("After", item.Title);
        Assert.Equal(
            [
                nameof(GistViewItem.Gist),
                nameof(GistViewItem.StableKey),
                nameof(GistViewItem.AutomationId),
                nameof(GistViewItem.Title),
                nameof(GistViewItem.FileSummary),
                nameof(GistViewItem.VisibilityText),
                nameof(GistViewItem.UpdatedText),
                nameof(GistViewItem.AutomationName)
            ],
            changes);
    }
}
