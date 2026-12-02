using System;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.Activation;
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
/// Reads pull requests, their sections and repository metadata through the
/// shared query service. The public access token gets preview data.
/// </summary>
public sealed class GitHubPullRequestQueryService : IGitHubPullRequestQueryService
{
    private readonly PullRequestRequestReader _reader;
    private readonly PullRequestPageReader _pages;
    private readonly PullRequestSectionReader _sections;
    private readonly PullRequestMetadataReader _metadata;
    private readonly PullRequestAggregateLoader _aggregates;

    public GitHubPullRequestQueryService(IGitHubQueryService queryService, LaunchOptions launchOptions)
    {
        _reader = new PullRequestRequestReader(queryService);
        _pages = new PullRequestPageReader(_reader, new PullRequestPreviewData(launchOptions));
        _sections = new PullRequestSectionReader(_pages, _reader);
        _metadata = new PullRequestMetadataReader(_reader);
        _aggregates = new PullRequestAggregateLoader(_pages, _sections, _reader);
    }

    public Task<PullRequestPagedSection<GitHubBranch>> GetAllRepositoryBranchesAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        CancellationToken cancellationToken = default) =>
        _metadata.GetAllBranchesAsync(accessToken, userId, owner, repositoryName, cancellationToken);

    public Task<PullRequestPagedSection<GitHubActor>> GetAllRepositoryCollaboratorsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        CancellationToken cancellationToken = default) =>
        _metadata.GetAllActorsAsync(
            accessToken, userId, owner, repositoryName, "collaborators", "pull-request-collaborators", cancellationToken);

    public Task<PullRequestPagedSection<GitHubActor>> GetAllRepositoryAssigneesAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        CancellationToken cancellationToken = default) =>
        _metadata.GetAllActorsAsync(
            accessToken, userId, owner, repositoryName, "assignees", "pull-request-assignees", cancellationToken);

    public Task<PullRequestPagedSection<GitHubLabel>> GetAllRepositoryLabelsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        CancellationToken cancellationToken = default) =>
        _metadata.GetAllLabelsAsync(accessToken, userId, owner, repositoryName, cancellationToken);

    public Task<PullRequestPagedSection<GitHubMilestone>> GetAllRepositoryMilestonesAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        CancellationToken cancellationToken = default) =>
        _metadata.GetAllMilestonesAsync(accessToken, userId, owner, repositoryName, cancellationToken);

    public Task<CachedResult<GitHubPullRequest[]>> GetPullRequestsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        GitHubPullRequestQueryOptions queryOptions,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _pages.GetPullRequestsAsync(accessToken, userId, owner, repositoryName, queryOptions, pageSize, pageNumber, cancellationToken);

    public Task<PullRequestPagedSection<GitHubPullRequest>> GetAllPullRequestsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        GitHubPullRequestQueryOptions queryOptions,
        Action<PullRequestPagedSection<GitHubPullRequest>>? progress = null,
        CancellationToken cancellationToken = default) =>
        _sections.GetAllPullRequestsAsync(accessToken, userId, owner, repositoryName, queryOptions, progress, cancellationToken);

    public Task<CachedResult<GitHubPullRequest>> GetPullRequestAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _pages.GetPullRequestAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

    public Task<CachedResult<GitHubIssue>> GetPullRequestIssueAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _pages.GetIssueAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

    public Task<CachedResult<GitHubIssueComment[]>> GetPullRequestCommentsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _pages.GetCommentsAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, pageSize, pageNumber, cancellationToken);

    public Task<CachedResult<GitHubCommit[]>> GetPullRequestCommitsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _pages.GetCommitsAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, pageSize, pageNumber, cancellationToken);

    public Task<CachedResult<GitHubPullRequestReview[]>> GetPullRequestReviewsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _pages.GetReviewsAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, pageSize, pageNumber, cancellationToken);

    public Task<CachedResult<GitHubPullRequestReviewComment[]>> GetPullRequestReviewCommentsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _pages.GetReviewCommentsAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, pageSize, pageNumber, cancellationToken);

    public Task<CachedResult<GitHubIssueEvent[]>> GetPullRequestTimelineEventsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _pages.GetTimelineEventsAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, pageSize, pageNumber, cancellationToken);

    public Task<CachedResult<GitHubCommitFile[]>> GetPullRequestFilesAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _pages.GetFilesAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, pageSize, pageNumber, cancellationToken);

    public Task<PullRequestPagedSection<GitHubCommitFile>> GetAllPullRequestFilesAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _sections.GetAllFilesAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

    public Task<PullRequestPagedSection<GitHubIssueComment>> GetAllPullRequestCommentsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _sections.GetAllCommentsAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

    public Task<PullRequestPagedSection<GitHubCommit>> GetAllPullRequestCommitsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _sections.GetAllCommitsAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

    public Task<PullRequestPagedSection<GitHubPullRequestReview>> GetAllPullRequestReviewsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _sections.GetAllReviewsAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

    public Task<PullRequestPagedSection<GitHubPullRequestReviewComment>> GetAllPullRequestReviewCommentsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _sections.GetAllReviewCommentsAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

    public Task<PullRequestPagedSection<GitHubIssueEvent>> GetAllPullRequestTimelineEventsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _sections.GetAllTimelineEventsAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

    public Task<PullRequestPagedSection<GitHubReaction>> GetAllPullRequestReactionsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _sections.GetAllPullRequestReactionsAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

    public Task<PullRequestPagedSection<GitHubReaction>> GetAllPullRequestCommentReactionsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        long commentId,
        CancellationToken cancellationToken = default) =>
        _sections.GetAllCommentReactionsAsync(accessToken, userId, owner, repositoryName, commentId, cancellationToken);

    public Task<PullRequestPagedSection<GitHubReaction>> GetAllPullRequestReviewCommentReactionsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        long commentId,
        CancellationToken cancellationToken = default) =>
        _sections.GetAllReviewCommentReactionsAsync(accessToken, userId, owner, repositoryName, commentId, cancellationToken);

    public Task<PullRequestPagedSection<GitHubIssueComment>> RefreshAllPullRequestCommentsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _sections.RefreshAllCommentsAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

    public Task<PullRequestPagedSection<GitHubCommit>> RefreshAllPullRequestCommitsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _sections.RefreshAllCommitsAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

    public Task<PullRequestPagedSection<GitHubPullRequestReview>> RefreshAllPullRequestReviewsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _sections.RefreshAllReviewsAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

    public Task<PullRequestPagedSection<GitHubPullRequestReviewComment>> RefreshAllPullRequestReviewCommentsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _sections.RefreshAllReviewCommentsAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

    public Task<PullRequestPagedSection<GitHubIssueEvent>> RefreshAllPullRequestTimelineEventsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _sections.RefreshAllTimelineEventsAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

    public Task<PullRequestOverviewAggregate?> GetPullRequestOverviewAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _aggregates.GetOverviewAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

    public Task<PullRequestDetailAggregate?> GetPullRequestDetailAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _aggregates.GetDetailAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

    public Task<PullRequestConversationAggregate?> GetPullRequestConversationAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _aggregates.GetConversationAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

    public Task<PullRequestConversationAggregate?> GetPullRequestPrefetchAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _aggregates.GetPrefetchAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

    public Task InvalidatePullRequestAsync(
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _reader.InvalidateAsync(
            userId,
            PullRequestRequests.PullRequestAndRepositoryTags(owner, repositoryName, pullRequestNumber),
            cancellationToken);

    public Task<PullRequestCapabilitySnapshot?> RefreshPullRequestCapabilitiesAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _aggregates.RefreshCapabilitiesAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);
}
