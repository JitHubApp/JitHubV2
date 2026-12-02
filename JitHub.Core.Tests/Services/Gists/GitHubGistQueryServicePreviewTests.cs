using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Gists;
using JitHub.Core.Tests.TestSupport;
using Xunit;
using static JitHub.Core.Tests.TestSupport.GistQueryServiceHarness;

namespace JitHub.Core.Tests.Services.Gists;

/// <summary>
/// Covers the preview Gists shown with the public access token, and the
/// changes a preview session makes to them. Nothing is sent or saved.
/// </summary>
public sealed class GitHubGistQueryServicePreviewTests
{
    private const string Token = GitHubAuthenticationConstants.PublicAccessToken;

    [Fact]
    public async Task Preview_NewGistsGetNumberedIdsAndComeFirst()
    {
        GistQueryServiceHarness harness = new();

        GistMutationResult<GitHubGist> first = await harness.Service.CreateAsync(Token, "public", CreateRequest("first"));
        GistMutationResult<GitHubGist> second = await harness.Service.CreateAsync(Token, "public", CreateRequest("second"));
        GitHubGist[] page = (await harness.Service.GetPageAsync(Token, "public", 1, 100)).Value!;

        Assert.Equal("preview-created-1001", first.Value.Id);
        Assert.Equal("preview-created-1002", second.Value.Id);
        Assert.Equal(GistMutationDurability.Durable, first.Durability);
        Assert.Equal("https://gist.github.com/jithub/preview-created-1001", first.Value.HtmlUrl);
        Assert.Equal("jithub", first.Value.Owner!.Login);
        Assert.Equal(
            ["preview-created-1001", "preview-created-1002"],
            page.Take(2).Select(static gist => gist.Id).Order(StringComparer.Ordinal));
        AssertNothingWasSentOrSaved(harness);
    }

    [Theory]
    [InlineData("preview-gist-007", "Release checklist", "release-checklist.md", "Markdown", true, 3)]
    [InlineData("preview-gist-008", "Helpful PowerShell commands", "release-tools.ps1", "PowerShell", false, 0)]
    [InlineData("preview-gist-003", "Repository query example", "repository-query.cs", "C#", true, 3)]
    public async Task Preview_TemplatesFollowTheirNumber(
        string id,
        string description,
        string filename,
        string language,
        bool isPublic,
        int comments)
    {
        GistQueryServiceHarness harness = new();

        GitHubGist gist = (await harness.Service.GetDetailAsync(Token, "public", id)).Value!;

        Assert.Equal(id, gist.Id);
        Assert.Equal(description, gist.Description);
        Assert.Equal(isPublic, gist.Public);
        Assert.Equal(comments, gist.Comments);
        Assert.Equal($"https://gist.github.com/jithub/{id}", gist.HtmlUrl);
        Assert.Equal($"https://api.github.com/gists/{id}", gist.ApiUrl);
        GitHubGistFile file = Assert.Single(gist.Files.Values);
        Assert.Equal(filename, file.Filename);
        Assert.Equal(language, file.Language);
        Assert.Equal(file.Content!.Length, file.Size);
        AssertNothingWasSentOrSaved(harness);
    }

    [Theory]
    [InlineData("abc", "preview-gist-001")]
    [InlineData("x-0", "preview-gist-001")]
    [InlineData("x-12", "preview-gist-012")]
    [InlineData("preview-gist-1000", "preview-gist-1000")]
    public async Task Preview_IdsUseTheirLastNumberOrTheFirstTemplate(string requested, string expected)
    {
        GistQueryServiceHarness harness = new();

        GitHubGist gist = (await harness.Service.GetDetailAsync(Token, "public", requested)).Value!;

        Assert.Equal(expected, gist.Id);
    }

    [Fact]
    public async Task Preview_UpdateChangesATemplateGistEverywhere()
    {
        GistQueryServiceHarness harness = new();

        GistMutationResult<GitHubGist> result = await harness.Service.UpdateAsync(
            Token,
            "public",
            "preview-gist-005",
            new GitHubGistUpdateRequest { Description = "Changed" });
        GitHubGist detail = (await harness.Service.GetDetailAsync(Token, "public", "preview-gist-005")).Value!;
        GitHubGist[] all = await ReadAllPagesAsync(harness);

        Assert.Equal(GistMutationDurability.Durable, result.Durability);
        Assert.Equal("Changed", detail.Description);
        Assert.Equal("preview-gist-005", all[0].Id);
        Assert.Equal("Changed", all[0].Description);
        Assert.Equal(137, all.Length);
        AssertNothingWasSentOrSaved(harness);
    }

    [Fact]
    public async Task Preview_DeleteHidesATemplateGistFromTheList()
    {
        GistQueryServiceHarness harness = new();

        GistMutationResult<bool> result = await harness.Service.DeleteAsync(Token, "public", "preview-gist-003");
        GitHubGist[] all = await ReadAllPagesAsync(harness);
        GitHubGist detail = (await harness.Service.GetDetailAsync(Token, "public", "preview-gist-003")).Value!;

        Assert.True(result.Value);
        Assert.Equal(GistMutationDurability.Durable, result.Durability);
        Assert.Equal(136, all.Length);
        Assert.DoesNotContain(all, static gist => gist.Id == "preview-gist-003");
        // The detail still opens the template, as before.
        Assert.Equal("Repository query example", detail.Description);
        AssertNothingWasSentOrSaved(harness);
    }

    [Fact]
    public async Task Preview_UpdateRenamesReplacesRemovesAndAddsFiles()
    {
        GistQueryServiceHarness harness = new();
        GitHubGist created = (await harness.Service.CreateAsync(
            Token,
            "public",
            new GitHubGistCreateRequest
            {
                Description = "files",
                Files = new Dictionary<string, GitHubGistFileWriteRequest>
                {
                    ["one.txt"] = new() { Content = "11111" },
                    ["two.txt"] = new() { Content = "22" },
                    ["three.txt"] = new() { Content = "333" }
                }
            })).Value;

        GitHubGist updated = (await harness.Service.UpdateAsync(
            Token,
            "public",
            created.Id,
            new GitHubGistUpdateRequest
            {
                Description = "renamed",
                Files = new Dictionary<string, GitHubGistFileUpdateRequest?>
                {
                    ["one.txt"] = new() { Filename = "uno.txt" },
                    ["two.txt"] = new() { Content = "x" },
                    ["three.txt"] = null,
                    ["new.txt"] = new() { Content = "nn" }
                }
            })).Value;

        Assert.Equal("renamed", updated.Description);
        Assert.Equal(["new.txt", "two.txt", "uno.txt"], updated.Files.Keys.Order(StringComparer.Ordinal));
        AssertFile(updated.Files["uno.txt"], "uno.txt", "11111", 5);
        AssertFile(updated.Files["two.txt"], "two.txt", "x", 1);
        AssertFile(updated.Files["new.txt"], "new.txt", "nn", 2);
        Assert.Null(updated.Files["new.txt"].Language);
        Assert.Equal(string.Empty, updated.Files["new.txt"].RawUrl);
        Assert.False(updated.Files["new.txt"].Truncated);
        Assert.True(updated.UpdatedAt >= created.CreatedAt);
    }

    [Fact]
    public async Task Preview_ChangesBelongToOneService()
    {
        GistQueryServiceHarness first = new();
        GistQueryServiceHarness second = new();

        await first.Service.CreateAsync(Token, "public", CreateRequest("only here"));
        await first.Service.DeleteAsync(Token, "public", "preview-gist-001");

        GitHubGist[] firstList = await ReadAllPagesAsync(first);
        GitHubGist[] secondList = await ReadAllPagesAsync(second);
        Assert.Equal(137, firstList.Length);
        Assert.Equal(137, secondList.Length);
        Assert.DoesNotContain(secondList, static gist => gist.Id.StartsWith("preview-created-", StringComparison.Ordinal));
        Assert.Contains(secondList, static gist => gist.Id == "preview-gist-001");
    }

    [Theory]
    [InlineData(0, 500, 100)]
    [InlineData(-3, 0, 1)]
    [InlineData(1, 7, 7)]
    public async Task Preview_ClampsThePageAndPageSize(int page, int pageSize, int expectedCount)
    {
        GistQueryServiceHarness harness = new();

        GitHubGist[] items = (await harness.Service.GetPageAsync(Token, "public", page, pageSize)).Value!;

        Assert.Equal(expectedCount, items.Length);
        Assert.Equal("preview-gist-001", items[0].Id);
    }

    private static async Task<GitHubGist[]> ReadAllPagesAsync(GistQueryServiceHarness harness)
    {
        List<GitHubGist> all = [];
        for (int page = 1; ; page++)
        {
            GitHubGist[] items = (await harness.Service.GetPageAsync(Token, "public", page, 100)).Value!;
            if (items.Length == 0)
            {
                return all.ToArray();
            }

            all.AddRange(items);
        }
    }

    private static void AssertFile(GitHubGistFile file, string filename, string content, int size)
    {
        Assert.Equal(filename, file.Filename);
        Assert.Equal(content, file.Content);
        Assert.Equal(size, file.Size);
        Assert.Equal("text/plain", file.Type);
    }

    private static void AssertNothingWasSentOrSaved(GistQueryServiceHarness harness)
    {
        Assert.Empty(harness.Queries.Queries);
        Assert.Empty(harness.Http.Requests);
        Assert.Empty(harness.Queue.Requests);
        Assert.Empty(harness.Cache.Writes);
        Assert.Equal(0, harness.Journal.ReadCount);
    }
}
