using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json.Serialization.Metadata;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Models.GitHub.Users;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Services.Issues;

/// <summary>
/// Creates every request for issue data, with its path, cache tags, priority and
/// preview data. Also names the cache tags used to invalidate that data.
/// </summary>
internal static class IssueRequests
{
    private const string ReactionMediaType = "application/vnd.github+json";

    public static IssueRequest<GitHubIssue[]> List(
        string owner,
        string repositoryName,
        GitHubIssueQueryOptions options,
        int pageSize,
        int pageNumber) =>
        new(
            BuildListPath(owner, repositoryName, options, pageSize, pageNumber),
            GitHubQueryJsonSerializerContext.Default.GitHubIssueArray,
            ["issues", "issue-list", RepositoryTag(owner, repositoryName)],
            () => pageNumber == 1 ? IssuePreviewData.CreateIssues(owner, repositoryName) : [])
        {
            Priority = PagePriority(pageNumber)
        };

    public static IssueRequest<GitHubIssue> Issue(string owner, string repositoryName, int issueNumber) =>
        new(
            IssuePath(owner, repositoryName, issueNumber),
            GitHubQueryJsonSerializerContext.Default.GitHubIssue,
            ["issues", "issue-detail", IssueTag(owner, repositoryName, issueNumber)],
            IssuePreviewData.CreateIssue);

    public static IssueRequest<GitHubIssueComment[]> Comments(
        string owner,
        string repositoryName,
        int issueNumber,
        int pageSize,
        int pageNumber) =>
        new(
            $"{IssuePath(owner, repositoryName, issueNumber)}/comments?sort=created&direction=asc&per_page={ClampPageSize(pageSize)}&page={Math.Max(1, pageNumber)}",
            GitHubQueryJsonSerializerContext.Default.GitHubIssueCommentArray,
            ["issues", "issue-comments", IssueTag(owner, repositoryName, issueNumber)],
            IssuePreviewData.CreateComments)
        {
            Priority = PagePriority(pageNumber)
        };

    public static IssueRequest<GitHubIssueEvent[]> Events(
        string owner,
        string repositoryName,
        int issueNumber,
        int pageSize,
        int pageNumber) =>
        new(
            $"{IssuePath(owner, repositoryName, issueNumber)}/events?per_page={ClampPageSize(pageSize)}&page={Math.Max(1, pageNumber)}",
            GitHubQueryJsonSerializerContext.Default.GitHubIssueEventArray,
            ["issues", "issue-timeline", IssueTag(owner, repositoryName, issueNumber)],
            static () => [])
        {
            Priority = PagePriority(pageNumber)
        };

    public static IssueRequest<GitHubReaction[]> IssueReactions(
        string owner,
        string repositoryName,
        int issueNumber,
        int pageNumber) =>
        Reactions(
            $"{IssuePath(owner, repositoryName, issueNumber)}/reactions",
            ["issues", "issue-reactions", IssueTag(owner, repositoryName, issueNumber)],
            pageNumber);

    public static IssueRequest<GitHubReaction[]> CommentReactions(
        string owner,
        string repositoryName,
        long commentId,
        int pageNumber) =>
        Reactions(
            $"{RepositoryPath(owner, repositoryName)}/issues/comments/{commentId}/reactions",
            ["issues", "issue-comment-reactions", RepositoryTag(owner, repositoryName)],
            pageNumber);

    public static IssueRequest<GitHubActor[]> Assignees(string owner, string repositoryName, int pageNumber) =>
        Metadata(
            $"{RepositoryPath(owner, repositoryName)}/assignees?per_page={IssuePaging.PageSize}&page={pageNumber}",
            GitHubQueryJsonSerializerContext.Default.GitHubActorArray,
            owner,
            repositoryName,
            pageNumber);

    public static IssueRequest<GitHubLabel[]> Labels(string owner, string repositoryName, int pageNumber) =>
        Metadata(
            $"{RepositoryPath(owner, repositoryName)}/labels?per_page={IssuePaging.PageSize}&page={pageNumber}",
            GitHubQueryJsonSerializerContext.Default.GitHubLabelArray,
            owner,
            repositoryName,
            pageNumber);

    public static IssueRequest<GitHubMilestone[]> Milestones(string owner, string repositoryName, int pageNumber) =>
        Metadata(
            $"{RepositoryPath(owner, repositoryName)}/milestones?state=all&per_page={IssuePaging.PageSize}&page={pageNumber}",
            GitHubQueryJsonSerializerContext.Default.GitHubMilestoneArray,
            owner,
            repositoryName,
            pageNumber);

    public static string RepositoryTag(string owner, string repositoryName) => $"repo:{owner}/{repositoryName}";

    public static string IssueTag(string owner, string repositoryName, int issueNumber) =>
        $"issue:{owner}/{repositoryName}#{issueNumber}";

    private static IssueRequest<GitHubReaction[]> Reactions(string path, string[] tags, int pageNumber) =>
        new(
            $"{path}?per_page={IssuePaging.PageSize}&page={pageNumber}",
            GitHubQueryJsonSerializerContext.Default.GitHubReactionArray,
            tags,
            static () => [])
        {
            Priority = PagePriority(pageNumber),
            AcceptMediaType = ReactionMediaType
        };

    private static IssueRequest<T[]> Metadata<T>(
        string relativePath,
        JsonTypeInfo<T[]> jsonTypeInfo,
        string owner,
        string repositoryName,
        int pageNumber) =>
        new(
            relativePath,
            jsonTypeInfo,
            ["issues", "issue-metadata", RepositoryTag(owner, repositoryName)],
            static () => [])
        {
            Priority = PagePriority(pageNumber),
            ResourceKind = GitHubCachePolicy.RepositoryMetadataResource
        };

    private static GitHubRequestPriority PagePriority(int pageNumber) =>
        pageNumber == 1 ? GitHubRequestPriority.Visible : GitHubRequestPriority.BackgroundRefresh;

    private static string BuildListPath(
        string owner,
        string repositoryName,
        GitHubIssueQueryOptions options,
        int pageSize,
        int pageNumber)
    {
        List<string> query =
        [
            $"state={Escape(options.State)}",
            $"sort={Escape(options.Sort)}",
            $"direction={Escape(options.Direction)}",
            $"per_page={ClampPageSize(pageSize)}",
            $"page={Math.Max(1, pageNumber)}"
        ];
        AddOptional(query, "since", options.Since?.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        AddOptional(query, "labels", options.Labels);
        AddOptional(query, "milestone", options.Milestone);
        AddOptional(query, "assignee", options.Assignee);
        AddOptional(query, "creator", options.Creator);
        AddOptional(query, "mentioned", options.Mentioned);
        AddOptional(query, "filter", options.Filter);
        return $"{RepositoryPath(owner, repositoryName)}/issues?{string.Join("&", query)}";
    }

    private static void AddOptional(List<string> query, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            query.Add($"{name}={Escape(value)}");
        }
    }

    private static string RepositoryPath(string owner, string repositoryName) =>
        $"repos/{Escape(owner)}/{Escape(repositoryName)}";

    private static string IssuePath(string owner, string repositoryName, int issueNumber) =>
        $"{RepositoryPath(owner, repositoryName)}/issues/{issueNumber}";

    private static int ClampPageSize(int pageSize) => Math.Clamp(pageSize, 1, IssuePaging.PageSize);

    private static string Escape(string value) => Uri.EscapeDataString(value ?? string.Empty);
}
