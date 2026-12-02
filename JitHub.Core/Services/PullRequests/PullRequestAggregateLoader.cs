using System;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Commits;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Models.GitHub.PullRequests;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Services.PullRequests;

/// <summary>
/// Combines a pull request with its issue and sections. A combined read is
/// missing only when the pull request can't be read. Its other parts show
/// their own state instead of failing it.
/// </summary>
internal sealed class PullRequestAggregateLoader
{
    private readonly PullRequestPageReader _pages;
    private readonly PullRequestSectionReader _sections;
    private readonly PullRequestRequestReader _reader;

    public PullRequestAggregateLoader(
        PullRequestPageReader pages,
        PullRequestSectionReader sections,
        PullRequestRequestReader reader)
    {
        _pages = pages;
        _sections = sections;
        _reader = reader;
    }

    public async Task<PullRequestOverviewAggregate?> GetOverviewAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken)
    {
        Task<CachedResult<GitHubPullRequest>?> pullRequestTask = TryReadSectionAsync(
            () => _pages.GetPullRequestAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken));
        Task<CachedResult<GitHubIssue>?> issueTask = TryReadSectionAsync(
            () => _pages.GetIssueAsync(accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken));
        await Task.WhenAll(pullRequestTask, issueTask);

        CachedResult<GitHubPullRequest>? pullRequest = await pullRequestTask;
        if (pullRequest?.Value is null)
        {
            return null;
        }

        CachedResult<GitHubIssue>? issue = await issueTask;
        return new PullRequestOverviewAggregate(
            pullRequest.Value,
            issue?.Value,
            PullRequestSectionStates.FromResult(pullRequest),
            PullRequestSectionStates.FromResult(issue));
    }

    public async Task<PullRequestDetailAggregate?> GetDetailAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken)
    {
        PullRequestOverviewAggregate? overview = await GetOverviewAsync(
            accessToken,
            userId,
            owner,
            repositoryName,
            pullRequestNumber,
            cancellationToken);
        if (overview is null)
        {
            return null;
        }

        Task<PullRequestPagedSection<GitHubIssueComment>> commentsTask = _sections.GetAllCommentsAsync(
            accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);
        Task<PullRequestPagedSection<GitHubCommit>> commitsTask = _sections.GetAllCommitsAsync(
            accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);
        Task<PullRequestPagedSection<GitHubPullRequestReview>> reviewsTask = _sections.GetAllReviewsAsync(
            accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);
        Task<PullRequestPagedSection<GitHubPullRequestReviewComment>> reviewCommentsTask = _sections.GetAllReviewCommentsAsync(
            accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);
        Task<PullRequestPagedSection<GitHubIssueEvent>> timelineTask = _sections.GetAllTimelineEventsAsync(
            accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);
        Task<PullRequestPagedSection<GitHubCommitFile>> filesTask = _sections.GetAllFilesAsync(
            accessToken, userId, owner, repositoryName, pullRequestNumber, cancellationToken);

        await Task.WhenAll(commentsTask, commitsTask, reviewsTask, reviewCommentsTask, timelineTask, filesTask);

        PullRequestPagedSection<GitHubIssueComment> comments = await commentsTask;
        PullRequestPagedSection<GitHubCommit> commits = await commitsTask;
        PullRequestPagedSection<GitHubPullRequestReview> reviews = await reviewsTask;
        PullRequestPagedSection<GitHubPullRequestReviewComment> reviewComments = await reviewCommentsTask;
        PullRequestPagedSection<GitHubIssueEvent> timeline = await timelineTask;
        PullRequestPagedSection<GitHubCommitFile> files = await filesTask;

        return new PullRequestDetailAggregate(
            overview.PullRequest,
            overview.Issue,
            comments.Items,
            commits.Items,
            reviews.Items,
            reviewComments.Items,
            timeline.Items,
            overview.PullRequestState,
            overview.IssueState,
            comments.State,
            commits.State,
            reviews.State,
            reviewComments.State,
            timeline.State,
            files.Items,
            files.State);
    }

    public async Task<PullRequestConversationAggregate?> GetConversationAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken)
    {
        PullRequestOverviewAggregate? overview = await GetOverviewAsync(
            accessToken,
            userId,
            owner,
            repositoryName,
            pullRequestNumber,
            cancellationToken);
        if (overview is null)
        {
            return null;
        }

        PullRequestPagedSection<GitHubIssueComment> comments = await _sections.GetAllCommentsAsync(
            accessToken,
            userId,
            owner,
            repositoryName,
            pullRequestNumber,
            cancellationToken);
        return new PullRequestConversationAggregate(
            overview.PullRequest,
            overview.Issue,
            comments.Items,
            overview.PullRequestState,
            overview.IssueState,
            comments.State);
    }

    /// <summary>
    /// Reads the pull request, its issue and the first page of comments at
    /// prefetch priority, using saved data first. The public access token gets
    /// the whole preview conversation.
    /// </summary>
    public async Task<PullRequestConversationAggregate?> GetPrefetchAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken)
    {
        if (GitHubAuthenticationConstants.IsPublicAccessToken(accessToken))
        {
            return await GetConversationAsync(
                accessToken,
                userId,
                owner,
                repositoryName,
                pullRequestNumber,
                cancellationToken);
        }

        Task<CachedResult<GitHubPullRequest>?> pullRequestTask = TryReadSectionAsync(() => _reader.ReadAsync(
            accessToken,
            userId,
            PullRequestRequests.PullRequest(owner, repositoryName, pullRequestNumber, GitHubRequestPriority.Prefetch),
            QueryFetchPolicy.StaleFirst,
            cancellationToken));
        Task<CachedResult<GitHubIssue>?> issueTask = TryReadSectionAsync(() => _reader.ReadAsync(
            accessToken,
            userId,
            PullRequestRequests.Issue(owner, repositoryName, pullRequestNumber, GitHubRequestPriority.Prefetch),
            QueryFetchPolicy.StaleFirst,
            cancellationToken));
        Task<CachedResult<GitHubIssueComment[]>?> commentsTask = TryReadSectionAsync(() => _reader.ReadAsync(
            accessToken,
            userId,
            PullRequestRequests.Comments(
                owner,
                repositoryName,
                pullRequestNumber,
                PullRequestPaging.PageSize,
                1,
                GitHubRequestPriority.Prefetch),
            QueryFetchPolicy.StaleFirst,
            cancellationToken));
        await Task.WhenAll(pullRequestTask, issueTask, commentsTask);

        CachedResult<GitHubPullRequest>? pullRequest = await pullRequestTask;
        if (pullRequest?.Value is null)
        {
            return null;
        }

        CachedResult<GitHubIssue>? issue = await issueTask;
        CachedResult<GitHubIssueComment[]>? comments = await commentsTask;
        return new PullRequestConversationAggregate(
            pullRequest.Value,
            issue?.Value,
            comments?.Value ?? [],
            PullRequestSectionStates.FromResult(pullRequest),
            PullRequestSectionStates.FromResult(issue),
            PullRequestSectionStates.FromResult(comments));
    }

    /// <summary>
    /// Gets the repository, pull request and issue from GitHub to decide what
    /// the person can do. Failures are passed on. The result is missing if any
    /// of the three is.
    /// </summary>
    public async Task<PullRequestCapabilitySnapshot?> RefreshCapabilitiesAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int pullRequestNumber,
        CancellationToken cancellationToken)
    {
        if (GitHubAuthenticationConstants.IsPublicAccessToken(accessToken))
        {
            return new PullRequestCapabilitySnapshot(
                PullRequestPreviewData.Repository(owner, repositoryName),
                PullRequestPreviewData.PullRequest(owner, repositoryName, pullRequestNumber),
                PullRequestPreviewData.Issue(owner, repositoryName, pullRequestNumber));
        }

        Task<CachedResult<GitHubRepository>> repositoryTask = _reader.ReadAsync(
            accessToken,
            userId,
            PullRequestRequests.Repository(owner, repositoryName),
            QueryFetchPolicy.NetworkOnly,
            cancellationToken);
        Task<CachedResult<GitHubPullRequest>> pullRequestTask = _reader.ReadAsync(
            accessToken,
            userId,
            PullRequestRequests.PullRequest(owner, repositoryName, pullRequestNumber),
            QueryFetchPolicy.NetworkOnly,
            cancellationToken);
        Task<CachedResult<GitHubIssue>> issueTask = _reader.ReadAsync(
            accessToken,
            userId,
            PullRequestRequests.Issue(owner, repositoryName, pullRequestNumber),
            QueryFetchPolicy.NetworkOnly,
            cancellationToken);

        await Task.WhenAll(repositoryTask, pullRequestTask, issueTask);
        CachedResult<GitHubRepository> repository = await repositoryTask;
        CachedResult<GitHubPullRequest> pullRequest = await pullRequestTask;
        CachedResult<GitHubIssue> issue = await issueTask;
        return repository.Value is null || pullRequest.Value is null || issue.Value is null
            ? null
            : new PullRequestCapabilitySnapshot(repository.Value, pullRequest.Value, issue.Value);
    }

    /// <returns>The result, or null if the read failed for any reason other than cancellation.</returns>
    private static async Task<CachedResult<T>?> TryReadSectionAsync<T>(Func<Task<CachedResult<T>>> read)
        where T : class
    {
        try
        {
            return await read();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // A missing part shows as "Refresh failed." in the combined read.
            return null;
        }
    }
}
