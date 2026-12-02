using System;
using System.Globalization;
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
/// Loads every page of the pull request list, of a pull request's sections and
/// of its reactions, or gets every page of a section from GitHub again.
/// </summary>
internal sealed class PullRequestSectionReader
{
    private readonly PullRequestPageReader _pages;
    private readonly PullRequestRequestReader _reader;

    public PullRequestSectionReader(PullRequestPageReader pages, PullRequestRequestReader reader)
    {
        _pages = pages;
        _reader = reader;
    }

    public Task<PullRequestPagedSection<GitHubPullRequest>> GetAllPullRequestsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        GitHubPullRequestQueryOptions queryOptions,
        Action<PullRequestPagedSection<GitHubPullRequest>>? progress,
        CancellationToken cancellationToken) =>
        PullRequestSectionLoader.LoadAsync(
            (page, token) => _pages.GetPullRequestsAsync(
                accessToken, userId, owner, repositoryName, queryOptions, PullRequestPaging.PageSize, page, token),
            (page, token) => RefreshAsync(
                accessToken,
                userId,
                PullRequestRequests.List(
                    owner,
                    repositoryName,
                    queryOptions,
                    PullRequestPaging.PageSize,
                    page,
                    page == 1 ? GitHubRequestPriority.Visible : GitHubRequestPriority.BackgroundRefresh),
                token),
            static pullRequest => pullRequest.Number.ToString(CultureInfo.InvariantCulture),
            PullRequestPaging.ListApiLimit,
            progress,
            cancellationToken);

    public Task<PullRequestPagedSection<GitHubCommitFile>> GetAllFilesAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, CancellationToken cancellationToken) =>
        LoadAsync(
            accessToken,
            userId,
            (page, token) => _pages.GetFilesAsync(
                accessToken, userId, owner, repositoryName, pullRequestNumber, PullRequestPaging.PageSize, page, token),
            (page, priority) => PullRequestRequests.Files(owner, repositoryName, pullRequestNumber, PullRequestPaging.PageSize, page, priority),
            static file => file.Filename,
            apiLimit: null,
            cancellationToken);

    public Task<PullRequestPagedSection<GitHubIssueComment>> GetAllCommentsAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, CancellationToken cancellationToken) =>
        LoadAsync(
            accessToken,
            userId,
            (page, token) => _pages.GetCommentsAsync(
                accessToken, userId, owner, repositoryName, pullRequestNumber, PullRequestPaging.PageSize, page, token),
            (page, priority) => PullRequestRequests.Comments(owner, repositoryName, pullRequestNumber, PullRequestPaging.PageSize, page, priority),
            static comment => comment.Id.ToString(CultureInfo.InvariantCulture),
            apiLimit: null,
            cancellationToken);

    public Task<PullRequestPagedSection<GitHubCommit>> GetAllCommitsAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, CancellationToken cancellationToken) =>
        LoadAsync(
            accessToken,
            userId,
            (page, token) => _pages.GetCommitsAsync(
                accessToken, userId, owner, repositoryName, pullRequestNumber, PullRequestPaging.PageSize, page, token),
            (page, priority) => PullRequestRequests.Commits(owner, repositoryName, pullRequestNumber, PullRequestPaging.PageSize, page, priority),
            static commit => commit.Sha,
            PullRequestPaging.CommitApiLimit,
            cancellationToken);

    /// <summary>Loads reviews. Reviews without an ID are all kept, in page order.</summary>
    public Task<PullRequestPagedSection<GitHubPullRequestReview>> GetAllReviewsAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, CancellationToken cancellationToken) =>
        LoadAsync(
            accessToken,
            userId,
            (page, token) => _pages.GetReviewsAsync(
                accessToken, userId, owner, repositoryName, pullRequestNumber, PullRequestPaging.PageSize, page, token),
            (page, priority) => PullRequestRequests.Reviews(owner, repositoryName, pullRequestNumber, PullRequestPaging.PageSize, page, priority),
            static review => review.Id > 0 ? review.Id.ToString(CultureInfo.InvariantCulture) : string.Empty,
            apiLimit: null,
            cancellationToken);

    /// <summary>Loads review comments. Comments without an ID are all kept, in page order.</summary>
    public Task<PullRequestPagedSection<GitHubPullRequestReviewComment>> GetAllReviewCommentsAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, CancellationToken cancellationToken) =>
        LoadAsync(
            accessToken,
            userId,
            (page, token) => _pages.GetReviewCommentsAsync(
                accessToken, userId, owner, repositoryName, pullRequestNumber, PullRequestPaging.PageSize, page, token),
            (page, priority) => PullRequestRequests.ReviewComments(owner, repositoryName, pullRequestNumber, PullRequestPaging.PageSize, page, priority),
            static comment => comment.Id > 0 ? comment.Id.ToString(CultureInfo.InvariantCulture) : string.Empty,
            apiLimit: null,
            cancellationToken);

    public Task<PullRequestPagedSection<GitHubIssueEvent>> GetAllTimelineEventsAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, CancellationToken cancellationToken) =>
        LoadAsync(
            accessToken,
            userId,
            (page, token) => _pages.GetTimelineEventsAsync(
                accessToken, userId, owner, repositoryName, pullRequestNumber, PullRequestPaging.PageSize, page, token),
            (page, priority) => PullRequestRequests.TimelineEvents(owner, repositoryName, pullRequestNumber, PullRequestPaging.PageSize, page, priority),
            static timelineEvent => timelineEvent.Id.ToString(CultureInfo.InvariantCulture),
            apiLimit: null,
            cancellationToken);

    public Task<PullRequestPagedSection<GitHubReaction>> GetAllPullRequestReactionsAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, CancellationToken cancellationToken) =>
        LoadReactionsAsync(
            accessToken,
            userId,
            (page, priority) => PullRequestRequests.PullRequestReactions(owner, repositoryName, pullRequestNumber, page, priority),
            cancellationToken);

    public Task<PullRequestPagedSection<GitHubReaction>> GetAllCommentReactionsAsync(
        string accessToken, string userId, string owner, string repositoryName, long commentId, CancellationToken cancellationToken) =>
        LoadReactionsAsync(
            accessToken,
            userId,
            (page, priority) => PullRequestRequests.CommentReactions(owner, repositoryName, commentId, page, priority),
            cancellationToken);

    public Task<PullRequestPagedSection<GitHubReaction>> GetAllReviewCommentReactionsAsync(
        string accessToken, string userId, string owner, string repositoryName, long commentId, CancellationToken cancellationToken) =>
        LoadReactionsAsync(
            accessToken,
            userId,
            (page, priority) => PullRequestRequests.ReviewCommentReactions(owner, repositoryName, commentId, page, priority),
            cancellationToken);

    public Task<PullRequestPagedSection<GitHubIssueComment>> RefreshAllCommentsAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, CancellationToken cancellationToken) =>
        RefreshEveryPageAsync(
            accessToken,
            userId,
            page => PullRequestRequests.Comments(owner, repositoryName, pullRequestNumber, PullRequestPaging.PageSize, page, GitHubRequestPriority.Visible),
            static comment => comment.Id.ToString(CultureInfo.InvariantCulture),
            apiLimit: null,
            cancellationToken);

    public Task<PullRequestPagedSection<GitHubCommit>> RefreshAllCommitsAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, CancellationToken cancellationToken) =>
        RefreshEveryPageAsync(
            accessToken,
            userId,
            page => PullRequestRequests.Commits(owner, repositoryName, pullRequestNumber, PullRequestPaging.PageSize, page, GitHubRequestPriority.Visible),
            static commit => commit.Sha,
            PullRequestPaging.CommitApiLimit,
            cancellationToken);

    /// <summary>Gets every page of reviews again. Unlike loading, reviews are told apart by ID even when it's 0.</summary>
    public Task<PullRequestPagedSection<GitHubPullRequestReview>> RefreshAllReviewsAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, CancellationToken cancellationToken) =>
        RefreshEveryPageAsync(
            accessToken,
            userId,
            page => PullRequestRequests.Reviews(owner, repositoryName, pullRequestNumber, PullRequestPaging.PageSize, page, GitHubRequestPriority.Visible),
            static review => review.Id.ToString(CultureInfo.InvariantCulture),
            apiLimit: null,
            cancellationToken);

    /// <summary>Gets every page of review comments again. Unlike loading, comments are told apart by ID even when it's 0.</summary>
    public Task<PullRequestPagedSection<GitHubPullRequestReviewComment>> RefreshAllReviewCommentsAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, CancellationToken cancellationToken) =>
        RefreshEveryPageAsync(
            accessToken,
            userId,
            page => PullRequestRequests.ReviewComments(owner, repositoryName, pullRequestNumber, PullRequestPaging.PageSize, page, GitHubRequestPriority.Visible),
            static comment => comment.Id.ToString(CultureInfo.InvariantCulture),
            apiLimit: null,
            cancellationToken);

    public Task<PullRequestPagedSection<GitHubIssueEvent>> RefreshAllTimelineEventsAsync(
        string accessToken, string userId, string owner, string repositoryName, int pullRequestNumber, CancellationToken cancellationToken) =>
        RefreshEveryPageAsync(
            accessToken,
            userId,
            page => PullRequestRequests.TimelineEvents(owner, repositoryName, pullRequestNumber, PullRequestPaging.PageSize, page, GitHubRequestPriority.Visible),
            static timelineEvent => timelineEvent.Id.ToString(CultureInfo.InvariantCulture),
            apiLimit: null,
            cancellationToken);

    /// <summary>Loads every page, and refreshes out-of-date pages in the background.</summary>
    /// <param name="createRefreshRequest">Creates the request for a page at a priority.</param>
    private Task<PullRequestPagedSection<T>> LoadAsync<T>(
        string accessToken,
        string userId,
        Func<int, CancellationToken, Task<CachedResult<T[]>>> getPageAsync,
        Func<int, GitHubRequestPriority, PullRequestRequest<T[]>> createRefreshRequest,
        Func<T, string> keySelector,
        int? apiLimit,
        CancellationToken cancellationToken)
        where T : class =>
        PullRequestSectionLoader.LoadAsync(
            getPageAsync,
            (page, token) => RefreshAsync(
                accessToken, userId, createRefreshRequest(page, GitHubRequestPriority.BackgroundRefresh), token),
            keySelector,
            apiLimit,
            progress: null,
            cancellationToken);

    private Task<PullRequestPagedSection<GitHubReaction>> LoadReactionsAsync(
        string accessToken,
        string userId,
        Func<int, GitHubRequestPriority, PullRequestRequest<GitHubReaction[]>> createRequest,
        CancellationToken cancellationToken) =>
        GitHubAuthenticationConstants.IsPublicAccessToken(accessToken)
            ? Task.FromResult(PullRequestSectionStates.CreateCompleteSection(PullRequestPreviewData.Reactions()))
            : PullRequestSectionLoader.LoadSavedFirstAsync(
                _reader,
                accessToken,
                userId,
                createRequest,
                static reaction => reaction.Id.ToString(CultureInfo.InvariantCulture),
                apiLimit: null,
                cancellationToken);

    /// <summary>Gets every page from GitHub. The public access token isn't treated differently.</summary>
    private Task<PullRequestPagedSection<T>> RefreshEveryPageAsync<T>(
        string accessToken,
        string userId,
        Func<int, PullRequestRequest<T[]>> createRequest,
        Func<T, string> keySelector,
        int? apiLimit,
        CancellationToken cancellationToken)
        where T : class =>
        PullRequestSectionLoader.LoadAsync(
            (page, token) => RefreshAsync(accessToken, userId, createRequest(page), token),
            refreshPageAsync: null,
            keySelector,
            apiLimit,
            progress: null,
            cancellationToken);

    private Task<CachedResult<T>> RefreshAsync<T>(
        string accessToken,
        string userId,
        PullRequestRequest<T> request,
        CancellationToken cancellationToken)
        where T : class =>
        _reader.ReadAsync(accessToken, userId, request, QueryFetchPolicy.NetworkOnly, cancellationToken);
}
