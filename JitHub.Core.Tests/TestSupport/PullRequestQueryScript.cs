using System;
using System.Globalization;
using System.Linq;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Commits;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Models.GitHub.PullRequests;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Models.GitHub.Users;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>
/// Responses and descriptions shared by the tests of the pull request query
/// service, for use with <see cref="ScriptedGitHubQueryService"/>.
/// </summary>
internal static class PullRequestQueryScript
{
    /// <summary>An empty list, or a new empty object, of the type the query asks for.</summary>
    public static ScriptedGitHubResponse Empty(RecordedGitHubQuery query) =>
        new(query.ResultType.IsArray
            ? Array.CreateInstance(query.ResultType.GetElementType()!, 0)
            : CreateObject(query.ResultType));

    /// <summary>
    /// Returns a saved, out-of-date copy of each page until the page is
    /// refreshed. Page 1 has 100 items and page 2 has one, so a section loads
    /// two pages.
    /// </summary>
    public static ScriptedGitHubResponse TwoPagesSavedUntilRefreshed(RecordedGitHubQuery query)
    {
        ScriptedGitHubResponse page = TwoPages(query);
        return query.IsRefresh ? page : page with { CacheState = CacheState.Stale };
    }

    /// <summary>Page 1 has 100 items and page 2 has one. Later pages are empty.</summary>
    public static ScriptedGitHubResponse TwoPages(RecordedGitHubQuery query)
    {
        int page = PageNumber(query);
        return new ScriptedGitHubResponse(Items(
            query.ResultType.GetElementType()!,
            ((page - 1) * 100) + 1,
            page switch { 1 => 100, 2 => 1, _ => 0 }));
    }

    /// <summary>
    /// Pages 1 to 60 have 100 new items each, and later pages are empty. That's
    /// past every limit, so a section without its limit still ends.
    /// </summary>
    public static ScriptedGitHubResponse SixtyFullPages(RecordedGitHubQuery query) =>
        new(Items(
            query.ResultType.GetElementType()!,
            ((PageNumber(query) - 1) * 100) + 1,
            PageNumber(query) <= 60 ? 100 : 0));

    /// <summary>The page number in a query's path.</summary>
    public static int PageNumber(RecordedGitHubQuery query)
    {
        const string marker = "&page=";
        string path = query.RelativePath;
        int start = path.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        int end = path.IndexOf('&', start);
        return int.Parse(end < 0 ? path[start..] : path[start..end], CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Creates items numbered from <paramref name="first"/>. Each item's number
    /// is its ID or the value the service uses to tell items apart.
    /// </summary>
    public static Array Items(Type itemType, int first, int count)
    {
        int[] numbers = Enumerable.Range(first, count).ToArray();
        string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
        return itemType switch
        {
            _ when itemType == typeof(GitHubPullRequest) => numbers.Select(n => new GitHubPullRequest { Id = n, Number = n }).ToArray(),
            _ when itemType == typeof(GitHubIssueComment) => numbers.Select(n => new GitHubIssueComment { Id = n }).ToArray(),
            _ when itemType == typeof(GitHubCommit) => numbers.Select(n => new GitHubCommit { Sha = Text(n) }).ToArray(),
            _ when itemType == typeof(GitHubPullRequestReview) => numbers.Select(n => new GitHubPullRequestReview { Id = n }).ToArray(),
            _ when itemType == typeof(GitHubPullRequestReviewComment) => numbers.Select(n => new GitHubPullRequestReviewComment { Id = n }).ToArray(),
            _ when itemType == typeof(GitHubIssueEvent) => numbers.Select(n => new GitHubIssueEvent { Id = n }).ToArray(),
            _ when itemType == typeof(GitHubCommitFile) => numbers.Select(n => new GitHubCommitFile { Filename = Text(n) }).ToArray(),
            _ when itemType == typeof(GitHubReaction) => numbers.Select(n => new GitHubReaction { Id = n }).ToArray(),
            _ when itemType == typeof(GitHubBranch) => numbers.Select(n => new GitHubBranch { Name = Text(n) }).ToArray(),
            _ when itemType == typeof(GitHubActor) => numbers.Select(n => new GitHubActor { Id = n, Login = Text(n) }).ToArray(),
            _ when itemType == typeof(GitHubLabel) => numbers.Select(n => new GitHubLabel { Id = n, Name = Text(n) }).ToArray(),
            _ when itemType == typeof(GitHubMilestone) => numbers.Select(n => new GitHubMilestone { Number = n }).ToArray(),
            _ => throw new ArgumentException($"No test items for {itemType.Name}.", nameof(itemType))
        };
    }

    /// <summary>
    /// The read or refresh, path, tags, priority, cache resource kind and media
    /// type of a query, on one line.
    /// </summary>
    public static string Describe(RecordedGitHubQuery query) =>
        $"{(query.IsRefresh ? "Refresh" : query.FetchPolicy.ToString())} {query.RelativePath}" +
        $" [{string.Join(", ", query.Tags)}] {query.Priority} {query.ResourceKind} {query.AcceptMediaType ?? "-"}";

    private static object CreateObject(Type type) => type switch
    {
        _ when type == typeof(GitHubPullRequest) => new GitHubPullRequest(),
        _ when type == typeof(GitHubIssue) => new GitHubIssue(),
        _ when type == typeof(GitHubRepository) => new GitHubRepository(),
        _ => throw new ArgumentException($"No empty test object for {type.Name}.", nameof(type))
    };
}
