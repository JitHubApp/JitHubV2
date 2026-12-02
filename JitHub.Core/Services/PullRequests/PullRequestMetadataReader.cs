using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Models.GitHub.Users;
using JitHub.Core.Services.Authentication;

namespace JitHub.Core.Services.PullRequests;

/// <summary>
/// Loads the repository's branches, collaborators, assignees, labels and
/// milestones for creating and editing pull requests. The public access token
/// gets preview data, and nothing is sent.
/// </summary>
internal sealed class PullRequestMetadataReader
{
    private readonly PullRequestRequestReader _reader;

    public PullRequestMetadataReader(PullRequestRequestReader reader)
    {
        _reader = reader;
    }

    public Task<PullRequestPagedSection<GitHubBranch>> GetAllBranchesAsync(
        string accessToken, string userId, string owner, string repositoryName, CancellationToken cancellationToken) =>
        GitHubAuthenticationConstants.IsPublicAccessToken(accessToken)
            ? Task.FromResult(PullRequestSectionStates.CreateCompleteSection(PullRequestPreviewData.Branches()))
            : PullRequestSectionLoader.LoadSavedFirstAsync(
                _reader,
                accessToken,
                userId,
                (page, priority) => PullRequestRequests.Branches(owner, repositoryName, page, priority),
                static branch => branch.Name,
                PullRequestPaging.ListApiLimit,
                cancellationToken);

    /// <param name="endpoint">The kind of people: collaborators or assignees.</param>
    /// <param name="tag">The cache tag for that kind of people.</param>
    public Task<PullRequestPagedSection<GitHubActor>> GetAllActorsAsync(
        string accessToken,
        string userId,
        string owner,
        string repositoryName,
        string endpoint,
        string tag,
        CancellationToken cancellationToken) =>
        GitHubAuthenticationConstants.IsPublicAccessToken(accessToken)
            ? Task.FromResult(PullRequestSectionStates.CreateCompleteSection(PullRequestPreviewData.Actors()))
            : PullRequestSectionLoader.LoadSavedFirstAsync(
                _reader,
                accessToken,
                userId,
                (page, priority) => PullRequestRequests.Actors(owner, repositoryName, endpoint, tag, page, priority),
                static actor => actor.Login,
                PullRequestPaging.ListApiLimit,
                cancellationToken);

    public Task<PullRequestPagedSection<GitHubLabel>> GetAllLabelsAsync(
        string accessToken, string userId, string owner, string repositoryName, CancellationToken cancellationToken) =>
        GitHubAuthenticationConstants.IsPublicAccessToken(accessToken)
            ? Task.FromResult(PullRequestSectionStates.CreateCompleteSection(PullRequestPreviewData.Labels()))
            : PullRequestSectionLoader.LoadSavedFirstAsync(
                _reader,
                accessToken,
                userId,
                (page, priority) => PullRequestRequests.Labels(owner, repositoryName, page, priority),
                static label => label.Name,
                PullRequestPaging.ListApiLimit,
                cancellationToken);

    public Task<PullRequestPagedSection<GitHubMilestone>> GetAllMilestonesAsync(
        string accessToken, string userId, string owner, string repositoryName, CancellationToken cancellationToken) =>
        GitHubAuthenticationConstants.IsPublicAccessToken(accessToken)
            ? Task.FromResult(PullRequestSectionStates.CreateCompleteSection(PullRequestPreviewData.Milestones()))
            : PullRequestSectionLoader.LoadSavedFirstAsync(
                _reader,
                accessToken,
                userId,
                (page, priority) => PullRequestRequests.Milestones(owner, repositoryName, page, priority),
                static milestone => milestone.Number.ToString(CultureInfo.InvariantCulture),
                PullRequestPaging.ListApiLimit,
                cancellationToken);
}
