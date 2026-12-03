using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Activities;
using JitHub.Core.Models.GitHub.Commits;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Models.GitHub.PullRequests;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Models.GitHub.Users;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.GitHub.Client;
using JitHub.Core.Services.PullRequests;
using JitHub.Markdown.Images.Caching;
using JitHub.Markdown.Images.Repository;
using MarkdownRenderer.Images;

namespace JitHub.Core.Services.GitHub;

/// <summary>
/// Sends GitHub REST requests. Each area of the API has its own client in
/// <c>Services/GitHub/Client</c>. This class creates them on one HttpClient
/// and passes each call to the client for its area.
/// </summary>
/// <remarks>
/// This file is over 500 lines because it implements every method of
/// <see cref="IGitHubClientService"/> as one call, with no logic of its own.
/// It gets shorter when callers depend on narrower interfaces for the areas
/// they use.
/// </remarks>
public sealed class GitHubClientService : IGitHubClientService, IGitHubRepositoryImageClient
{
    public const string PublicAccessToken = GitHubAuthenticationConstants.PublicAccessToken;

    private readonly GitHubAccountClient _accounts;
    private readonly GitHubRepositoryClient _repositories;
    private readonly GitHubStarClient _stars;
    private readonly GitHubRepositoryMetadataClient _repositoryMetadata;
    private readonly GitHubIssueClient _issues;
    private readonly GitHubCommentClient _comments;
    private readonly GitHubReactionClient _reactions;
    private readonly GitHubPullRequestClient _pullRequests;
    private readonly GitHubPullRequestReviewClient _reviews;
    private readonly GitHubCommitClient _commits;
    private readonly GitHubContentClient _contents;
    private readonly GitHubReadmeClient _readmes;

    public GitHubClientService() : this(new HttpClient())
    {
    }

    public GitHubClientService(HttpClient httpClient)
    {
        GitHubApiConnection connection = new(httpClient);
        _accounts = new GitHubAccountClient(connection);
        _repositories = new GitHubRepositoryClient(connection);
        _stars = new GitHubStarClient(connection);
        _repositoryMetadata = new GitHubRepositoryMetadataClient(connection);
        _issues = new GitHubIssueClient(connection);
        _comments = new GitHubCommentClient(connection);
        _reactions = new GitHubReactionClient(connection);
        _pullRequests = new GitHubPullRequestClient(connection);
        _reviews = new GitHubPullRequestReviewClient(connection);
        _commits = new GitHubCommitClient(connection);
        _contents = new GitHubContentClient(connection);
        _readmes = new GitHubReadmeClient(connection);
    }

    public static bool IsPublicAccessToken(string? token) =>
        GitHubAuthenticationConstants.IsPublicAccessToken(token);

    public Task<IReadOnlySet<string>> GetTokenScopesAsync(
        string token,
        CancellationToken cancellationToken = default) =>
        _accounts.GetTokenScopesAsync(token, cancellationToken);

    public Task<GitHubUser> GetCurrentUserAsync(string token, CancellationToken cancellationToken = default) =>
        _accounts.GetCurrentUserAsync(token, cancellationToken);

    public Task<GitHubRepository> GetRepositoryAsync(
        string token,
        string owner,
        string name,
        CancellationToken cancellationToken = default) =>
        _repositories.GetRepositoryAsync(token, owner, name, cancellationToken);

    public Task<GitHubRepository> GetRepositoryAsync(
        string token,
        long repositoryId,
        CancellationToken cancellationToken = default) =>
        _repositories.GetRepositoryAsync(token, repositoryId, cancellationToken);

    public Task<GitHubRepository> CreateRepositoryAsync(
        string token,
        GitHubRepositoryCreateOptions options,
        CancellationToken cancellationToken = default) =>
        _repositories.CreateRepositoryAsync(token, options, cancellationToken);

    public Task<bool> IsRepositoryStarredAsync(
        string token,
        string owner,
        string name,
        CancellationToken cancellationToken = default) =>
        _stars.IsRepositoryStarredAsync(token, owner, name, cancellationToken);

    public Task StarRepositoryAsync(
        string token,
        string owner,
        string name,
        CancellationToken cancellationToken = default) =>
        _stars.StarRepositoryAsync(token, owner, name, cancellationToken);

    public Task UnstarRepositoryAsync(
        string token,
        string owner,
        string name,
        CancellationToken cancellationToken = default) =>
        _stars.UnstarRepositoryAsync(token, owner, name, cancellationToken);

    public Task<bool> IsRepositoryWatchedAsync(
        string token,
        string owner,
        string name,
        CancellationToken cancellationToken = default) =>
        _repositories.IsRepositoryWatchedAsync(token, owner, name, cancellationToken);

    public Task WatchRepositoryAsync(
        string token,
        string owner,
        string name,
        CancellationToken cancellationToken = default) =>
        _repositories.WatchRepositoryAsync(token, owner, name, cancellationToken);

    public Task UnwatchRepositoryAsync(
        string token,
        string owner,
        string name,
        CancellationToken cancellationToken = default) =>
        _repositories.UnwatchRepositoryAsync(token, owner, name, cancellationToken);

    public Task<GitHubRepository> ForkRepositoryAsync(
        string token,
        string owner,
        string name,
        CancellationToken cancellationToken = default) =>
        _repositories.ForkRepositoryAsync(token, owner, name, cancellationToken);

    public Task DeleteRepositoryAsync(
        string token,
        string owner,
        string name,
        CancellationToken cancellationToken = default) =>
        _repositories.DeleteRepositoryAsync(token, owner, name, cancellationToken);

    public Task<IReadOnlyList<GitHubRepository>> GetRepositoriesForCurrentUserAsync(
        string token,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _repositories.GetRepositoriesForCurrentUserAsync(token, pageSize, pageNumber, cancellationToken);

    public Task<IReadOnlyList<GitHubActor>> GetStargazersAsync(
        string token,
        string owner,
        string name,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _stars.GetStargazersAsync(token, owner, name, pageSize, pageNumber, cancellationToken);

    public Task<IReadOnlyList<GitHubRepository>> GetStarredRepositoriesForUserAsync(
        string token,
        string userName,
        int pageSize = 100,
        int pageNumber = 1,
        string? sort = null,
        string? direction = null,
        CancellationToken cancellationToken = default) =>
        _stars.GetStarredRepositoriesForUserAsync(token, userName, pageSize, pageNumber, sort, direction, cancellationToken);

    public Task<IReadOnlyList<GitHubRepository>> GetStarredRepositoriesForCurrentUserAsync(
        string token,
        int pageSize = 100,
        int pageNumber = 1,
        string? sort = null,
        string? direction = null,
        CancellationToken cancellationToken = default) =>
        _stars.GetStarredRepositoriesForCurrentUserAsync(token, pageSize, pageNumber, sort, direction, cancellationToken);

    public Task<IReadOnlyList<GitHubActivityEvent>> GetUserEventsAsync(
        string token,
        string userName,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _accounts.GetUserEventsAsync(token, userName, pageSize, pageNumber, cancellationToken);

    public Task<IReadOnlyList<GitHubActivityEvent>> GetReceivedEventsAsync(
        string token,
        string userName,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _accounts.GetReceivedEventsAsync(token, userName, pageSize, pageNumber, cancellationToken);

    public Task<IReadOnlyList<GitHubBranch>> GetBranchesAsync(
        string token,
        string owner,
        string name,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _repositoryMetadata.GetBranchesAsync(token, owner, name, pageSize, pageNumber, cancellationToken);

    public Task<IReadOnlyList<GitHubActor>> GetAssigneesAsync(
        string token,
        string owner,
        string name,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _repositoryMetadata.GetAssigneesAsync(token, owner, name, pageSize, pageNumber, cancellationToken);

    public Task<IReadOnlyList<GitHubActor>> GetCollaboratorsAsync(
        string token,
        string owner,
        string name,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _repositoryMetadata.GetCollaboratorsAsync(token, owner, name, pageSize, pageNumber, cancellationToken);

    public Task<bool> IsCollaboratorAsync(
        string token,
        string owner,
        string name,
        string login,
        CancellationToken cancellationToken = default) =>
        _repositoryMetadata.IsCollaboratorAsync(token, owner, name, login, cancellationToken);

    public Task<IReadOnlyList<GitHubLabel>> GetLabelsAsync(
        string token,
        string owner,
        string name,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _repositoryMetadata.GetLabelsAsync(token, owner, name, pageSize, pageNumber, cancellationToken);

    public Task<IReadOnlyList<GitHubMilestone>> GetMilestonesAsync(
        string token,
        string owner,
        string name,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _repositoryMetadata.GetMilestonesAsync(token, owner, name, pageSize, pageNumber, cancellationToken);

    public Task<IReadOnlyList<GitHubIssue>> GetIssuesAsync(
        string token,
        string owner,
        string name,
        int pageSize,
        int pageNumber = 1,
        GitHubIssueQueryOptions? queryOptions = null,
        bool includePullRequests = false,
        CancellationToken cancellationToken = default) =>
        _issues.GetIssuesAsync(token, owner, name, pageSize, pageNumber, queryOptions, includePullRequests, cancellationToken);

    public Task<IReadOnlyList<GitHubIssue>> GetCurrentUserIssuesAsync(
        string token,
        int pageSize,
        int pageNumber = 1,
        GitHubIssueQueryOptions? queryOptions = null,
        CancellationToken cancellationToken = default) =>
        _issues.GetCurrentUserIssuesAsync(token, pageSize, pageNumber, queryOptions, cancellationToken);

    public Task<GitHubIssue> GetIssueAsync(
        string token,
        string owner,
        string name,
        int issueNumber,
        CancellationToken cancellationToken = default) =>
        _issues.GetIssueAsync(token, owner, name, issueNumber, cancellationToken);

    public Task<IReadOnlyList<GitHubIssueComment>> GetIssueCommentsAsync(
        string token,
        string owner,
        string name,
        int issueNumber,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _comments.GetIssueCommentsAsync(token, owner, name, issueNumber, pageSize, pageNumber, cancellationToken);

    public Task<IReadOnlyList<GitHubIssueEvent>> GetIssueEventsAsync(
        string token,
        string owner,
        string name,
        int issueNumber,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _issues.GetIssueEventsAsync(token, owner, name, issueNumber, pageSize, pageNumber, cancellationToken);

    public Task<GitHubIssue> CreateIssueAsync(
        string token,
        string owner,
        string name,
        string title,
        string? body,
        CancellationToken cancellationToken = default) =>
        _issues.CreateIssueAsync(token, owner, name, title, body, cancellationToken);

    public Task<GitHubIssue> UpdateIssueAsync(
        string token,
        string owner,
        string name,
        int issueNumber,
        string? title,
        string? body,
        string? state = null,
        CancellationToken cancellationToken = default) =>
        _issues.UpdateIssueAsync(token, owner, name, issueNumber, title, body, state, cancellationToken);

    public Task<GitHubIssue> UpdateIssueMetadataAsync(
        string token,
        string owner,
        string name,
        int issueNumber,
        IReadOnlyList<string> assignees,
        IReadOnlyList<string> labels,
        int? milestone,
        CancellationToken cancellationToken = default) =>
        _issues.UpdateIssueMetadataAsync(token, owner, name, issueNumber, assignees, labels, milestone, cancellationToken);

    public Task<GitHubIssueComment> CreateIssueCommentAsync(
        string token,
        string owner,
        string name,
        int issueNumber,
        string body,
        CancellationToken cancellationToken = default) =>
        _comments.CreateIssueCommentAsync(token, owner, name, issueNumber, body, cancellationToken);

    public Task<GitHubIssueComment> UpdateIssueCommentAsync(
        string token,
        string owner,
        string name,
        long commentId,
        string body,
        CancellationToken cancellationToken = default) =>
        _comments.UpdateIssueCommentAsync(token, owner, name, commentId, body, cancellationToken);

    public Task DeleteIssueCommentAsync(
        string token,
        string owner,
        string name,
        long commentId,
        CancellationToken cancellationToken = default) =>
        _comments.DeleteIssueCommentAsync(token, owner, name, commentId, cancellationToken);

    public Task<GitHubIssueComment> PinIssueCommentAsync(
        string token,
        string owner,
        string name,
        long commentId,
        CancellationToken cancellationToken = default) =>
        _comments.PinIssueCommentAsync(token, owner, name, commentId, cancellationToken);

    public Task UnpinIssueCommentAsync(
        string token,
        string owner,
        string name,
        long commentId,
        CancellationToken cancellationToken = default) =>
        _comments.UnpinIssueCommentAsync(token, owner, name, commentId, cancellationToken);

    public Task MinimizeCommentAsync(
        string token,
        string nodeId,
        string classifier,
        CancellationToken cancellationToken = default) =>
        _comments.MinimizeCommentAsync(token, nodeId, classifier, cancellationToken);

    public Task UnminimizeCommentAsync(
        string token,
        string nodeId,
        CancellationToken cancellationToken = default) =>
        _comments.UnminimizeCommentAsync(token, nodeId, cancellationToken);

    public Task<IReadOnlyList<GitHubReaction>> GetIssueReactionsAsync(
        string token,
        string owner,
        string name,
        int issueNumber,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _reactions.GetIssueReactionsAsync(token, owner, name, issueNumber, pageSize, pageNumber, cancellationToken);

    public Task<IReadOnlyList<GitHubReaction>> GetIssueCommentReactionsAsync(
        string token,
        string owner,
        string name,
        long commentId,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _reactions.GetIssueCommentReactionsAsync(token, owner, name, commentId, pageSize, pageNumber, cancellationToken);

    public Task ReactToIssueAsync(
        string token,
        string owner,
        string name,
        int issueNumber,
        string reactionContent,
        CancellationToken cancellationToken = default) =>
        _reactions.ReactToIssueAsync(token, owner, name, issueNumber, reactionContent, cancellationToken);

    public Task ReactToIssueCommentAsync(
        string token,
        string owner,
        string name,
        long commentId,
        string reactionContent,
        CancellationToken cancellationToken = default) =>
        _reactions.ReactToIssueCommentAsync(token, owner, name, commentId, reactionContent, cancellationToken);

    public Task DeleteIssueReactionAsync(
        string token,
        string owner,
        string name,
        int issueNumber,
        long reactionId,
        CancellationToken cancellationToken = default) =>
        _reactions.DeleteIssueReactionAsync(token, owner, name, issueNumber, reactionId, cancellationToken);

    public Task DeleteIssueCommentReactionAsync(
        string token,
        string owner,
        string name,
        long commentId,
        long reactionId,
        CancellationToken cancellationToken = default) =>
        _reactions.DeleteIssueCommentReactionAsync(token, owner, name, commentId, reactionId, cancellationToken);

    public Task<IReadOnlyList<GitHubPullRequest>> GetPullRequestsAsync(
        string token,
        string owner,
        string name,
        int pageSize,
        int pageNumber = 1,
        GitHubPullRequestQueryOptions? queryOptions = null,
        CancellationToken cancellationToken = default) =>
        _pullRequests.GetPullRequestsAsync(token, owner, name, pageSize, pageNumber, queryOptions, cancellationToken);

    public Task<GitHubPullRequest> GetPullRequestAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        CancellationToken cancellationToken = default) =>
        _pullRequests.GetPullRequestAsync(token, owner, name, pullRequestNumber, cancellationToken);

    public Task<IReadOnlyList<GitHubCommit>> GetPullRequestCommitsAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _pullRequests.GetPullRequestCommitsAsync(token, owner, name, pullRequestNumber, pageSize, pageNumber, cancellationToken);

    public Task<IReadOnlyList<GitHubPullRequestReview>> GetPullRequestReviewsAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _reviews.GetPullRequestReviewsAsync(token, owner, name, pullRequestNumber, pageSize, pageNumber, cancellationToken);

    public Task<IReadOnlyList<GitHubPullRequestReviewComment>> GetPullRequestReviewCommentsAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _reviews.GetPullRequestReviewCommentsAsync(token, owner, name, pullRequestNumber, pageSize, pageNumber, cancellationToken);

    public Task<GitHubPullRequestReviewComment> ReplyToPullRequestReviewCommentAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        long commentId,
        string body,
        CancellationToken cancellationToken = default) =>
        _reviews.ReplyToPullRequestReviewCommentAsync(token, owner, name, pullRequestNumber, commentId, body, cancellationToken);

    public Task<GitHubPullRequestReviewComment> UpdatePullRequestReviewCommentAsync(
        string token,
        string owner,
        string name,
        long commentId,
        string body,
        CancellationToken cancellationToken = default) =>
        _reviews.UpdatePullRequestReviewCommentAsync(token, owner, name, commentId, body, cancellationToken);

    public Task DeletePullRequestReviewCommentAsync(
        string token,
        string owner,
        string name,
        long commentId,
        CancellationToken cancellationToken = default) =>
        _reviews.DeletePullRequestReviewCommentAsync(token, owner, name, commentId, cancellationToken);

    public Task<GitHubPullRequest> CreatePullRequestAsync(
        string token,
        string owner,
        string name,
        string title,
        string head,
        string @base,
        string? body,
        CancellationToken cancellationToken = default) =>
        _pullRequests.CreatePullRequestAsync(token, owner, name, title, head, @base, body, cancellationToken);

    public Task<GitHubPullRequest> UpdatePullRequestAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        string? title,
        string? body,
        string? state = null,
        CancellationToken cancellationToken = default) =>
        _pullRequests.UpdatePullRequestAsync(token, owner, name, pullRequestNumber, title, body, state, cancellationToken);

    public Task AddPullRequestReviewersAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        IReadOnlyList<string> reviewers,
        CancellationToken cancellationToken = default) =>
        _pullRequests.AddPullRequestReviewersAsync(token, owner, name, pullRequestNumber, reviewers, cancellationToken);

    public Task RemovePullRequestReviewersAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        IReadOnlyList<string> reviewers,
        CancellationToken cancellationToken = default) =>
        _pullRequests.RemovePullRequestReviewersAsync(token, owner, name, pullRequestNumber, reviewers, cancellationToken);

    public Task<IReadOnlyList<GitHubReaction>> GetPullRequestReviewCommentReactionsAsync(
        string token,
        string owner,
        string name,
        long commentId,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _reactions.GetPullRequestReviewCommentReactionsAsync(token, owner, name, commentId, pageSize, pageNumber, cancellationToken);

    public Task ReactToPullRequestReviewCommentAsync(
        string token,
        string owner,
        string name,
        long commentId,
        string reactionContent,
        CancellationToken cancellationToken = default) =>
        _reactions.ReactToPullRequestReviewCommentAsync(token, owner, name, commentId, reactionContent, cancellationToken);

    public Task DeletePullRequestReviewCommentReactionAsync(
        string token,
        string owner,
        string name,
        long commentId,
        long reactionId,
        CancellationToken cancellationToken = default) =>
        _reactions.DeletePullRequestReviewCommentReactionAsync(token, owner, name, commentId, reactionId, cancellationToken);

    public Task<GitHubPullRequestMergeResult> MergePullRequestAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        string mergeMethod,
        string? commitTitle,
        string? commitMessage,
        CancellationToken cancellationToken = default) =>
        _pullRequests.MergePullRequestAsync(token, owner, name, pullRequestNumber, mergeMethod, commitTitle, commitMessage, cancellationToken);

    public Task<IReadOnlyList<GitHubCommit>> GetCommitsAsync(
        string token,
        string owner,
        string name,
        string? gitRef,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _commits.GetCommitsAsync(token, owner, name, gitRef, pageSize, pageNumber, cancellationToken);

    public Task<GitHubCommit> GetCommitAsync(
        string token,
        string owner,
        string name,
        string gitRef,
        CancellationToken cancellationToken = default) =>
        _commits.GetCommitAsync(token, owner, name, gitRef, cancellationToken);

    public Task<IReadOnlyList<GitHubCommitComment>> GetCommitCommentsAsync(
        string token,
        string owner,
        string name,
        string gitRef,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _commits.GetCommitCommentsAsync(token, owner, name, gitRef, pageSize, pageNumber, cancellationToken);

    public Task<GitHubCommitComment> CreateCommitCommentAsync(
        string token,
        string owner,
        string name,
        string gitRef,
        string body,
        string? path = null,
        int? position = null,
        CancellationToken cancellationToken = default) =>
        _commits.CreateCommitCommentAsync(token, owner, name, gitRef, body, path, position, cancellationToken);

    public Task<GitHubPullRequestReview> CreatePullRequestReviewAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        PullRequestReviewSubmission submission,
        CancellationToken cancellationToken = default) =>
        _reviews.CreatePullRequestReviewAsync(token, owner, name, pullRequestNumber, submission, cancellationToken);

    public Task<GitHubRepositoryContent> GetRepositoryContentAsync(
        string token,
        string owner,
        string name,
        string path,
        string? gitRef = null,
        CancellationToken cancellationToken = default) =>
        _contents.GetRepositoryContentAsync(token, owner, name, path, gitRef, cancellationToken);

    public Task<string> GetRenderedReadmeHtmlAsync(
        string token,
        string owner,
        string name,
        string? gitRef = null,
        CancellationToken cancellationToken = default) =>
        _readmes.GetRenderedReadmeHtmlAsync(token, owner, name, gitRef, cancellationToken);

    public Task<IReadOnlyList<GitHubRepositoryContent>> GetRepositoryContentsAsync(
        string token,
        string owner,
        string name,
        string? path,
        string? gitRef = null,
        CancellationToken cancellationToken = default) =>
        _contents.GetRepositoryContentsAsync(token, owner, name, path, gitRef, cancellationToken);

    public Task<GitHubBlob> GetBlobAsync(
        string token,
        string owner,
        string name,
        string sha,
        CancellationToken cancellationToken = default) =>
        _contents.GetBlobAsync(token, owner, name, sha, cancellationToken);

    public Task<GitHubCompareResult> CompareCommitsAsync(
        string token,
        string owner,
        string name,
        string @base,
        string head,
        CancellationToken cancellationToken = default) =>
        _commits.CompareCommitsAsync(token, owner, name, @base, head, cancellationToken);

    public Task<IReadOnlyList<GitHubCheckRun>> GetCheckRunsAsync(
        string token,
        string owner,
        string name,
        string gitRef,
        int pageSize = 100,
        int pageNumber = 1,
        string? checkName = null,
        string? status = null,
        string? filter = null,
        CancellationToken cancellationToken = default) =>
        _commits.GetCheckRunsAsync(token, owner, name, gitRef, pageSize, pageNumber, checkName, status, filter, cancellationToken);

    public Task<IReadOnlyList<GitHubRepository>> SearchRepositoriesAsync(
        string token,
        string query,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _repositories.SearchRepositoriesAsync(token, query, pageSize, pageNumber, cancellationToken);

    public Task<GitHubTree> GetTreeAsync(
        string token,
        string owner,
        string name,
        string treeSha,
        bool recursive,
        CancellationToken cancellationToken = default) =>
        _contents.GetTreeAsync(token, owner, name, treeSha, recursive, cancellationToken);

    Task<GitHubImageDownload?> IGitHubRepositoryImageClient.GetRepositoryImageContentAsync(
        string token,
        string owner,
        string name,
        string path,
        string? gitRef,
        IMarkdownImageSourceByteAdmission admission,
        CancellationToken cancellationToken) =>
        _contents.GetRepositoryImageContentAsync(
            token, owner, name, path, gitRef, admission, cancellationToken);
}
