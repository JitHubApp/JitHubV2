using System;
using System.Text.Json.Serialization.Metadata;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Commits;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Models.GitHub.PullRequests;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Models.GitHub.Users;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Services.PullRequests;

/// <summary>
/// Builds the path and cache tags of each read of pull request data. Owner and
/// repository names are escaped in paths but not in tags.
/// </summary>
internal static class PullRequestRequests
{
    private static GitHubQueryJsonSerializerContext Json => GitHubQueryJsonSerializerContext.Default;

    public static PullRequestRequest<GitHubPullRequest[]> List(
        string owner,
        string repositoryName,
        GitHubPullRequestQueryOptions options,
        int pageSize,
        int pageNumber,
        GitHubRequestPriority priority)
    {
        string path = $"{RepositoryPath(owner, repositoryName)}/pulls?state={Escape(options.State)}&sort={Escape(options.Sort)}&direction={Escape(options.Direction)}&per_page={ClampPageSize(pageSize)}&page={Math.Max(1, pageNumber)}";
        if (!string.IsNullOrWhiteSpace(options.Head))
        {
            path += $"&head={Escape(options.Head)}";
        }

        if (!string.IsNullOrWhiteSpace(options.Base))
        {
            path += $"&base={Escape(options.Base)}";
        }

        return new PullRequestRequest<GitHubPullRequest[]>(
            path,
            Json.GitHubPullRequestArray,
            ["pull-requests", "pull-request-list", RepositoryTag(owner, repositoryName)])
        {
            Priority = priority
        };
    }

    public static PullRequestRequest<GitHubPullRequest> PullRequest(
        string owner,
        string repositoryName,
        int pullRequestNumber,
        GitHubRequestPriority priority = GitHubRequestPriority.Visible) =>
        new($"{RepositoryPath(owner, repositoryName)}/pulls/{pullRequestNumber}",
            Json.GitHubPullRequest,
            ["pull-requests", "pull-request-detail", PullRequestTag(owner, repositoryName, pullRequestNumber)])
        {
            Priority = priority
        };

    public static PullRequestRequest<GitHubIssue> Issue(
        string owner,
        string repositoryName,
        int pullRequestNumber,
        GitHubRequestPriority priority = GitHubRequestPriority.Visible) =>
        new($"{RepositoryPath(owner, repositoryName)}/issues/{pullRequestNumber}",
            Json.GitHubIssue,
            ["pull-requests", "pull-request-issue", PullRequestTag(owner, repositoryName, pullRequestNumber)])
        {
            Priority = priority
        };

    public static PullRequestRequest<GitHubRepository> Repository(string owner, string repositoryName) =>
        new(RepositoryPath(owner, repositoryName),
            Json.GitHubRepository,
            ["repository", "repository-metadata", RepositoryTag(owner, repositoryName)])
        {
            ResourceKind = GitHubCachePolicy.RepositoryMetadataResource
        };

    public static PullRequestRequest<GitHubIssueComment[]> Comments(
        string owner, string repositoryName, int pullRequestNumber, int pageSize, int pageNumber, GitHubRequestPriority priority) =>
        SectionPage(owner, repositoryName, pullRequestNumber, $"issues/{pullRequestNumber}/comments?sort=created&direction=asc&",
            Json.GitHubIssueCommentArray, "pull-request-comments", pageSize, pageNumber, priority);

    public static PullRequestRequest<GitHubCommit[]> Commits(
        string owner, string repositoryName, int pullRequestNumber, int pageSize, int pageNumber, GitHubRequestPriority priority) =>
        SectionPage(owner, repositoryName, pullRequestNumber, $"pulls/{pullRequestNumber}/commits?",
            Json.GitHubCommitArray, "pull-request-commits", pageSize, pageNumber, priority);

    public static PullRequestRequest<GitHubPullRequestReview[]> Reviews(
        string owner, string repositoryName, int pullRequestNumber, int pageSize, int pageNumber, GitHubRequestPriority priority) =>
        SectionPage(owner, repositoryName, pullRequestNumber, $"pulls/{pullRequestNumber}/reviews?",
            Json.GitHubPullRequestReviewArray, "pull-request-reviews", pageSize, pageNumber, priority);

    public static PullRequestRequest<GitHubPullRequestReviewComment[]> ReviewComments(
        string owner, string repositoryName, int pullRequestNumber, int pageSize, int pageNumber, GitHubRequestPriority priority) =>
        SectionPage(owner, repositoryName, pullRequestNumber, $"pulls/{pullRequestNumber}/comments?",
            Json.GitHubPullRequestReviewCommentArray, "pull-request-review-comments", pageSize, pageNumber, priority);

    public static PullRequestRequest<GitHubIssueEvent[]> TimelineEvents(
        string owner, string repositoryName, int pullRequestNumber, int pageSize, int pageNumber, GitHubRequestPriority priority) =>
        SectionPage(owner, repositoryName, pullRequestNumber, $"issues/{pullRequestNumber}/events?",
            Json.GitHubIssueEventArray, "pull-request-timeline", pageSize, pageNumber, priority);

    public static PullRequestRequest<GitHubCommitFile[]> Files(
        string owner, string repositoryName, int pullRequestNumber, int pageSize, int pageNumber, GitHubRequestPriority priority) =>
        SectionPage(owner, repositoryName, pullRequestNumber, $"pulls/{pullRequestNumber}/files?",
            Json.GitHubCommitFileArray, "pull-request-files", pageSize, pageNumber, priority);

    public static PullRequestRequest<GitHubReaction[]> PullRequestReactions(
        string owner, string repositoryName, int pullRequestNumber, int pageNumber, GitHubRequestPriority priority) =>
        Reactions(owner, repositoryName, $"issues/{pullRequestNumber}/reactions",
            "pull-request-reactions", PullRequestTag(owner, repositoryName, pullRequestNumber), pageNumber, priority);

    public static PullRequestRequest<GitHubReaction[]> CommentReactions(
        string owner, string repositoryName, long commentId, int pageNumber, GitHubRequestPriority priority) =>
        Reactions(owner, repositoryName, $"issues/comments/{commentId}/reactions",
            "pull-request-comment-reactions", $"issue-comment:{commentId}", pageNumber, priority);

    public static PullRequestRequest<GitHubReaction[]> ReviewCommentReactions(
        string owner, string repositoryName, long commentId, int pageNumber, GitHubRequestPriority priority) =>
        Reactions(owner, repositoryName, $"pulls/comments/{commentId}/reactions",
            "pull-request-review-comment-reactions", $"review-comment:{commentId}", pageNumber, priority);

    public static PullRequestRequest<GitHubBranch[]> Branches(
        string owner, string repositoryName, int pageNumber, GitHubRequestPriority priority) =>
        Metadata(owner, repositoryName, "branches?", Json.GitHubBranchArray, "pull-request-branches", pageNumber, priority);

    /// <param name="endpoint">The kind of people: collaborators or assignees.</param>
    public static PullRequestRequest<GitHubActor[]> Actors(
        string owner, string repositoryName, string endpoint, string tag, int pageNumber, GitHubRequestPriority priority) =>
        Metadata(owner, repositoryName, $"{endpoint}?", Json.GitHubActorArray, tag, pageNumber, priority);

    public static PullRequestRequest<GitHubLabel[]> Labels(
        string owner, string repositoryName, int pageNumber, GitHubRequestPriority priority) =>
        Metadata(owner, repositoryName, "labels?", Json.GitHubLabelArray, "pull-request-labels", pageNumber, priority);

    public static PullRequestRequest<GitHubMilestone[]> Milestones(
        string owner, string repositoryName, int pageNumber, GitHubRequestPriority priority) =>
        Metadata(owner, repositoryName, "milestones?state=all&", Json.GitHubMilestoneArray, "pull-request-milestones", pageNumber, priority);

    /// <summary>The tags that cover everything saved for a pull request and its repository.</summary>
    public static string[] PullRequestAndRepositoryTags(string owner, string repositoryName, int pullRequestNumber) =>
        [PullRequestTag(owner, repositoryName, pullRequestNumber), RepositoryTag(owner, repositoryName)];

    /// <param name="resource">The path after the repository, up to the page size.</param>
    private static PullRequestRequest<T> SectionPage<T>(
        string owner,
        string repositoryName,
        int pullRequestNumber,
        string resource,
        JsonTypeInfo<T> jsonTypeInfo,
        string tag,
        int pageSize,
        int pageNumber,
        GitHubRequestPriority priority)
        where T : class =>
        new($"{RepositoryPath(owner, repositoryName)}/{resource}per_page={ClampPageSize(pageSize)}&page={Math.Max(1, pageNumber)}",
            jsonTypeInfo,
            ["pull-requests", tag, PullRequestTag(owner, repositoryName, pullRequestNumber)])
        {
            Priority = priority
        };

    private static PullRequestRequest<GitHubReaction[]> Reactions(
        string owner,
        string repositoryName,
        string resource,
        string tag,
        string itemTag,
        int pageNumber,
        GitHubRequestPriority priority) =>
        new($"{RepositoryPath(owner, repositoryName)}/{resource}?per_page={PullRequestPaging.PageSize}&page={pageNumber}",
            Json.GitHubReactionArray,
            ["pull-requests", tag, itemTag, RepositoryTag(owner, repositoryName)])
        {
            Priority = priority
        };

    /// <param name="resource">The path after the repository, up to the page size.</param>
    private static PullRequestRequest<T> Metadata<T>(
        string owner,
        string repositoryName,
        string resource,
        JsonTypeInfo<T> jsonTypeInfo,
        string tag,
        int pageNumber,
        GitHubRequestPriority priority)
        where T : class =>
        new($"{RepositoryPath(owner, repositoryName)}/{resource}per_page={PullRequestPaging.PageSize}&page={pageNumber}",
            jsonTypeInfo,
            ["pull-requests", "pull-request-metadata", tag, RepositoryTag(owner, repositoryName)])
        {
            Priority = priority
        };

    private static string RepositoryPath(string owner, string repositoryName) =>
        $"repos/{Escape(owner)}/{Escape(repositoryName)}";

    private static string RepositoryTag(string owner, string repositoryName) =>
        $"repo:{owner}/{repositoryName}";

    private static string PullRequestTag(string owner, string repositoryName, int pullRequestNumber) =>
        $"pr:{owner}/{repositoryName}#{pullRequestNumber}";

    private static int ClampPageSize(int pageSize) => Math.Clamp(pageSize, 1, 100);

    private static string Escape(string value) => Uri.EscapeDataString(value ?? string.Empty);
}
