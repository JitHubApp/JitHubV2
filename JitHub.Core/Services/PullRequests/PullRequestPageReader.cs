using System;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Commits;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Models.GitHub.PullRequests;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Services.PullRequests;

/// <summary>
/// Reads one page of pull requests or of a pull request section, or one pull
/// request or its issue, using saved data first. The public access token gets
/// preview data, and nothing is sent.
/// </summary>
internal sealed class PullRequestPageReader
{
    private readonly PullRequestRequestReader _reader;
    private readonly PullRequestPreviewData _preview;

    public PullRequestPageReader(PullRequestRequestReader reader, PullRequestPreviewData preview)
    {
        _reader = reader;
        _preview = preview;
    }

    /// <summary>Reads a page of the list. Every page is read at visible priority.</summary>
    public Task<CachedResult<GitHubPullRequest[]>> GetPullRequestsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        GitHubPullRequestQueryOptions queryOptions,
        int pageSize,
        int pageNumber,
        CancellationToken cancellationToken) =>
        GitHubAuthenticationConstants.IsPublicAccessToken(accessToken)
            ? Preview(PullRequestPreviewData.PullRequests(owner, repositoryName))
            : ReadSavedFirstAsync(
                accessToken,
                userId,
                PullRequestRequests.List(owner, repositoryName, queryOptions, pageSize, pageNumber, GitHubRequestPriority.Visible),
                cancellationToken);

    public Task<CachedResult<GitHubPullRequest>> GetPullRequestAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, CancellationToken cancellationToken) =>
        GitHubAuthenticationConstants.IsPublicAccessToken(accessToken)
            ? Preview(PullRequestPreviewData.PullRequest(owner, repositoryName, pullRequestNumber))
            : ReadSavedFirstAsync(accessToken, userId, PullRequestRequests.PullRequest(owner, repositoryName, pullRequestNumber), cancellationToken);

    public Task<CachedResult<GitHubIssue>> GetIssueAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, CancellationToken cancellationToken) =>
        GitHubAuthenticationConstants.IsPublicAccessToken(accessToken)
            ? Preview(PullRequestPreviewData.Issue(owner, repositoryName, pullRequestNumber))
            : ReadSavedFirstAsync(accessToken, userId, PullRequestRequests.Issue(owner, repositoryName, pullRequestNumber), cancellationToken);

    public Task<CachedResult<GitHubIssueComment[]>> GetCommentsAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, int pageSize, int pageNumber, CancellationToken cancellationToken) =>
        GitHubAuthenticationConstants.IsPublicAccessToken(accessToken)
            ? Preview(_preview.Comments(pullRequestNumber))
            : ReadSavedFirstAsync(
                accessToken,
                userId,
                PullRequestRequests.Comments(owner, repositoryName, pullRequestNumber, pageSize, pageNumber, GitHubRequestPriority.Visible),
                cancellationToken);

    public Task<CachedResult<GitHubCommit[]>> GetCommitsAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, int pageSize, int pageNumber, CancellationToken cancellationToken) =>
        GitHubAuthenticationConstants.IsPublicAccessToken(accessToken)
            ? Preview(_preview.Commits())
            : ReadSavedFirstAsync(
                accessToken,
                userId,
                PullRequestRequests.Commits(owner, repositoryName, pullRequestNumber, pageSize, pageNumber, GitHubRequestPriority.Visible),
                cancellationToken);

    public Task<CachedResult<GitHubPullRequestReview[]>> GetReviewsAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, int pageSize, int pageNumber, CancellationToken cancellationToken) =>
        GitHubAuthenticationConstants.IsPublicAccessToken(accessToken)
            ? Preview(_preview.Reviews())
            : ReadSavedFirstAsync(
                accessToken,
                userId,
                PullRequestRequests.Reviews(owner, repositoryName, pullRequestNumber, pageSize, pageNumber, GitHubRequestPriority.Visible),
                cancellationToken);

    public Task<CachedResult<GitHubPullRequestReviewComment[]>> GetReviewCommentsAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, int pageSize, int pageNumber, CancellationToken cancellationToken) =>
        GitHubAuthenticationConstants.IsPublicAccessToken(accessToken)
            ? Preview(_preview.ReviewComments())
            : ReadSavedFirstAsync(
                accessToken,
                userId,
                PullRequestRequests.ReviewComments(owner, repositoryName, pullRequestNumber, pageSize, pageNumber, GitHubRequestPriority.Visible),
                cancellationToken);

    public Task<CachedResult<GitHubIssueEvent[]>> GetTimelineEventsAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, int pageSize, int pageNumber, CancellationToken cancellationToken) =>
        GitHubAuthenticationConstants.IsPublicAccessToken(accessToken)
            ? Preview(_preview.TimelineEvents())
            : ReadSavedFirstAsync(
                accessToken,
                userId,
                PullRequestRequests.TimelineEvents(owner, repositoryName, pullRequestNumber, pageSize, pageNumber, GitHubRequestPriority.Visible),
                cancellationToken);

    /// <summary>Reads a page of changed files. Pages after the first are read at background priority.</summary>
    public Task<CachedResult<GitHubCommitFile[]>> GetFilesAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, int pageSize, int pageNumber, CancellationToken cancellationToken) =>
        GitHubAuthenticationConstants.IsPublicAccessToken(accessToken)
            ? Preview(_preview.Files())
            : ReadSavedFirstAsync(
                accessToken,
                userId,
                PullRequestRequests.Files(
                    owner,
                    repositoryName,
                    pullRequestNumber,
                    pageSize,
                    pageNumber,
                    pageNumber == 1 ? GitHubRequestPriority.Visible : GitHubRequestPriority.BackgroundRefresh),
                cancellationToken);

    private Task<CachedResult<T>> ReadSavedFirstAsync<T>(
        string accessToken,
        string userId,
        PullRequestRequest<T> request,
        CancellationToken cancellationToken)
        where T : class =>
        _reader.ReadAsync(accessToken, userId, request, QueryFetchPolicy.StaleFirst, cancellationToken);

    private static Task<CachedResult<T>> Preview<T>(T value)
        where T : class =>
        Task.FromResult(new CachedResult<T>(value, CacheState.Fresh, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(5)));
}
