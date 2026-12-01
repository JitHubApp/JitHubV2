using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Models.GitHub.Users;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Me;

namespace JitHub.Core.Services.Issues;

/// <summary>
/// Reads issues and their comments, events, reactions and repository metadata,
/// and combines them for callers. <see cref="IssueRequests"/> describes each
/// request, and <see cref="IssueListLoader"/> and <see cref="IssueSectionLoader{T}"/>
/// load data that has more than one page.
/// </summary>
public sealed class GitHubIssueQueryService : IGitHubIssueQueryService
{
    private readonly IGitHubQueryService _queryService;
    private readonly IssueRequestReader _reader;

    public GitHubIssueQueryService(IGitHubQueryService queryService)
    {
        _queryService = queryService;
        _reader = new IssueRequestReader(queryService);
    }

    public async Task<CachedResult<GitHubIssue[]>> GetIssuesPageAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        GitHubIssueQueryOptions queryOptions,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        CachedResult<GitHubIssue[]> result = await _reader.ReadAsync(
            accessToken,
            userId,
            IssueRequests.List(owner, repositoryName, queryOptions, pageSize, pageNumber),
            refresh: false,
            cancellationToken);
        GitHubIssue[] issuesOnly = (result.Value ?? []).Where(static issue => !issue.IsPullRequest).ToArray();
        return result with { Value = issuesOnly };
    }

    public Task<IssuePagedSection<GitHubIssue>> GetAllIssuesAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        GitHubIssueQueryOptions queryOptions,
        CancellationToken cancellationToken = default) =>
        LoadAllIssuesAsync(
            accessToken,
            userId,
            owner,
            repositoryName,
            queryOptions,
            progress: null,
            cancellationToken);

    public Task<IssuePagedSection<GitHubIssue>> GetAllIssuesProgressivelyAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        GitHubIssueQueryOptions queryOptions,
        Func<IssuePagedSection<GitHubIssue>, CancellationToken, Task> progress,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        return LoadAllIssuesAsync(
            accessToken,
            userId,
            owner,
            repositoryName,
            queryOptions,
            progress,
            cancellationToken);
    }

    public Task<CachedResult<GitHubIssue>> GetIssueAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int issueNumber,
        CancellationToken cancellationToken = default) =>
        _reader.ReadAsync(
            accessToken,
            userId,
            IssueRequests.Issue(owner, repositoryName, issueNumber),
            refresh: false,
            cancellationToken);

    public Task<CachedResult<GitHubIssue>> RefreshIssueAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int issueNumber,
        CancellationToken cancellationToken = default) =>
        _reader.ReadAsync(
            accessToken,
            userId,
            IssueRequests.Issue(owner, repositoryName, issueNumber),
            refresh: true,
            cancellationToken);

    public Task<CachedResult<GitHubIssueComment[]>> GetIssueCommentsPageAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int issueNumber,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _reader.ReadAsync(
            accessToken,
            userId,
            IssueRequests.Comments(owner, repositoryName, issueNumber, pageSize, pageNumber),
            refresh: false,
            cancellationToken);

    public Task<IssuePagedSection<GitHubIssueComment>> GetAllIssueCommentsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int issueNumber,
        CancellationToken cancellationToken = default) =>
        LoadAllCommentsAsync(
            accessToken,
            userId,
            owner,
            repositoryName,
            issueNumber,
            progress: null,
            cancellationToken);

    public Task<IssuePagedSection<GitHubIssueComment>> GetAllIssueCommentsProgressivelyAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int issueNumber,
        Func<IssuePagedSection<GitHubIssueComment>, CancellationToken, Task> progress,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        return LoadAllCommentsAsync(
            accessToken,
            userId,
            owner,
            repositoryName,
            issueNumber,
            progress,
            cancellationToken);
    }

    public async Task<IssuePrefetchAggregate> GetIssuePrefetchAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int issueNumber,
        CancellationToken cancellationToken = default)
    {
        Task<CachedResult<GitHubIssue>> issueTask = _reader.ReadAsync(
            accessToken,
            userId,
            IssueRequests.Issue(owner, repositoryName, issueNumber) with
            {
                Priority = GitHubRequestPriority.Prefetch
            },
            refresh: false,
            cancellationToken);
        Task<CachedResult<GitHubIssueComment[]>> commentsTask = _reader.ReadAsync(
            accessToken,
            userId,
            IssueRequests.Comments(owner, repositoryName, issueNumber, IssuePaging.PageSize, pageNumber: 1) with
            {
                Priority = GitHubRequestPriority.Prefetch
            },
            refresh: false,
            cancellationToken);
        await Task.WhenAll(issueTask, commentsTask);

        CachedResult<GitHubIssue> issue = await issueTask;
        return new IssuePrefetchAggregate(
            issue.Value ?? throw new InvalidOperationException("The issue prefetch returned no issue."),
            (await commentsTask).Value ?? []);
    }

    public Task<CachedResult<GitHubIssueEvent[]>> GetIssueEventsPageAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int issueNumber,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default) =>
        _reader.ReadAsync(
            accessToken,
            userId,
            IssueRequests.Events(owner, repositoryName, issueNumber, pageSize, pageNumber),
            refresh: false,
            cancellationToken);

    public Task<IssuePagedSection<GitHubIssueEvent>> GetAllIssueEventsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int issueNumber,
        CancellationToken cancellationToken = default) =>
        LoadSectionAsync(
            accessToken,
            userId,
            page => IssueRequests.Events(owner, repositoryName, issueNumber, IssuePaging.PageSize, page),
            static item => item.Id.ToString(CultureInfo.InvariantCulture),
            progress: null,
            cancellationToken);

    public async Task<IssueDetailAggregate?> GetIssueDetailAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int issueNumber,
        CancellationToken cancellationToken = default)
    {
        Task<CachedResult<GitHubIssue>?> issueTask = CaptureAsync(() => GetIssueAsync(
            accessToken, userId, owner, repositoryName, issueNumber, cancellationToken));
        Task<IssuePagedSection<GitHubIssueComment>?> commentsTask = CaptureAsync(() => GetAllIssueCommentsAsync(
            accessToken, userId, owner, repositoryName, issueNumber, cancellationToken));
        Task<IssuePagedSection<GitHubIssueEvent>?> eventsTask = CaptureAsync(() => GetAllIssueEventsAsync(
            accessToken, userId, owner, repositoryName, issueNumber, cancellationToken));
        await Task.WhenAll(issueTask, commentsTask, eventsTask);

        CachedResult<GitHubIssue>? issue = await issueTask;
        if (issue?.Value is null)
        {
            return null;
        }

        IssuePagedSection<GitHubIssueComment> comments =
            await commentsTask ?? IssueSectionStates.CreateFailedSection<GitHubIssueComment>();
        IssuePagedSection<GitHubIssueEvent> events =
            await eventsTask ?? IssueSectionStates.CreateFailedSection<GitHubIssueEvent>();
        return new IssueDetailAggregate(
            issue.Value,
            comments.Items,
            events.Items,
            IssueSectionStates.FromResult(issue),
            comments.State,
            events.State);
    }

    public async Task<IssueRepositoryMetadata> GetRepositoryMetadataAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        CancellationToken cancellationToken = default)
    {
        Task<IssuePagedSection<GitHubActor>> assigneesTask = LoadSectionAsync(
            accessToken,
            userId,
            page => IssueRequests.Assignees(owner, repositoryName, page),
            static actor => actor.Id > 0 ? actor.Id.ToString(CultureInfo.InvariantCulture) : actor.Login,
            progress: null,
            cancellationToken);
        Task<IssuePagedSection<GitHubLabel>> labelsTask = LoadSectionAsync(
            accessToken,
            userId,
            page => IssueRequests.Labels(owner, repositoryName, page),
            static label => label.Id > 0 ? label.Id.ToString(CultureInfo.InvariantCulture) : label.Name,
            progress: null,
            cancellationToken);
        Task<IssuePagedSection<GitHubMilestone>> milestonesTask = LoadSectionAsync(
            accessToken,
            userId,
            page => IssueRequests.Milestones(owner, repositoryName, page),
            static milestone => milestone.Number.ToString(CultureInfo.InvariantCulture),
            progress: null,
            cancellationToken);
        await Task.WhenAll(assigneesTask, labelsTask, milestonesTask);
        IssuePagedSection<GitHubActor> assignees = await assigneesTask;
        IssuePagedSection<GitHubLabel> labels = await labelsTask;
        IssuePagedSection<GitHubMilestone> milestones = await milestonesTask;
        return new IssueRepositoryMetadata(
            assignees.Items,
            labels.Items,
            milestones.Items,
            assignees.State,
            labels.State,
            milestones.State);
    }

    public Task<CachedResult<GitHubReaction[]>> GetIssueReactionsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int issueNumber,
        CancellationToken cancellationToken = default) =>
        _reader.ReadAsync(
            accessToken,
            userId,
            IssueRequests.IssueReactions(owner, repositoryName, issueNumber, pageNumber: 1),
            refresh: false,
            cancellationToken);

    public Task<IssuePagedSection<GitHubReaction>> GetAllIssueReactionsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int issueNumber,
        CancellationToken cancellationToken = default) =>
        LoadSectionAsync(
            accessToken,
            userId,
            page => IssueRequests.IssueReactions(owner, repositoryName, issueNumber, page),
            static reaction => reaction.Id.ToString(CultureInfo.InvariantCulture),
            progress: null,
            cancellationToken);

    public Task<CachedResult<GitHubReaction[]>> GetIssueCommentReactionsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        long commentId,
        CancellationToken cancellationToken = default) =>
        _reader.ReadAsync(
            accessToken,
            userId,
            IssueRequests.CommentReactions(owner, repositoryName, commentId, pageNumber: 1),
            refresh: false,
            cancellationToken);

    public Task<IssuePagedSection<GitHubReaction>> GetAllIssueCommentReactionsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        long commentId,
        CancellationToken cancellationToken = default) =>
        LoadSectionAsync(
            accessToken,
            userId,
            page => IssueRequests.CommentReactions(owner, repositoryName, commentId, page),
            static reaction => reaction.Id.ToString(CultureInfo.InvariantCulture),
            progress: null,
            cancellationToken);

    public Task InvalidateIssueAsync(
        string userId,
        string owner,
        string repositoryName,
        int issueNumber,
        CancellationToken cancellationToken = default) =>
        _queryService.InvalidateTagsAsync(
            GitHubAccountPartition.Require(userId),
            (string[])
            [
                IssueRequests.IssueTag(owner, repositoryName, issueNumber),
                IssueRequests.RepositoryTag(owner, repositoryName)
            ],
            cancellationToken);

    public Task InvalidateRepositoryIssuesAsync(
        string userId,
        string owner,
        string repositoryName,
        CancellationToken cancellationToken = default) =>
        _queryService.InvalidateTagsAsync(
            GitHubAccountPartition.Require(userId),
            (string[])[IssueRequests.RepositoryTag(owner, repositoryName)],
            cancellationToken);

    private Task<IssuePagedSection<GitHubIssue>> LoadAllIssuesAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        GitHubIssueQueryOptions queryOptions,
        Func<IssuePagedSection<GitHubIssue>, CancellationToken, Task>? progress,
        CancellationToken cancellationToken) =>
        IssueListLoader.LoadAsync(
            (page, refresh, token) => _reader.ReadAsync(
                accessToken,
                userId,
                IssueRequests.List(owner, repositoryName, queryOptions, IssuePaging.PageSize, page),
                refresh,
                token),
            progress,
            cancellationToken);

    private Task<IssuePagedSection<GitHubIssueComment>> LoadAllCommentsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        int issueNumber,
        Func<IssuePagedSection<GitHubIssueComment>, CancellationToken, Task>? progress,
        CancellationToken cancellationToken) =>
        LoadSectionAsync(
            accessToken,
            userId,
            page => IssueRequests.Comments(owner, repositoryName, issueNumber, IssuePaging.PageSize, page),
            static comment => comment.Id.ToString(CultureInfo.InvariantCulture),
            progress,
            cancellationToken);

    private Task<IssuePagedSection<T>> LoadSectionAsync<T>(
        string accessToken,
        string userId,
        Func<int, IssueRequest<T[]>> createPageRequest,
        Func<T, string> keySelector,
        Func<IssuePagedSection<T>, CancellationToken, Task>? progress,
        CancellationToken cancellationToken)
        where T : class =>
        IssueSectionLoader<T>.LoadAsync(
            (page, refresh, token) => _reader.ReadAsync(
                accessToken,
                userId,
                createPageRequest(page),
                refresh,
                token),
            keySelector,
            progress,
            cancellationToken);

    private static async Task<T?> CaptureAsync<T>(Func<Task<T>> operation)
        where T : class
    {
        try
        {
            return await operation();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Safe to ignore. Without the issue, there's no detail to return. If a
            // section fails, its state says so and the rest of the detail is kept.
            return null;
        }
    }
}
