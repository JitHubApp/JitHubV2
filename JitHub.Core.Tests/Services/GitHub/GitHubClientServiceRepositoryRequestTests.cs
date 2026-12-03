using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.GitHub;

/// <summary>
/// Checks the request that each account, repository, star, watch, metadata and
/// search method sends: method, path, query, sign-in, API version, Accept and body.
/// </summary>
public sealed class GitHubClientServiceRepositoryRequestTests
{
    private const string Token = "token";
    private const string Owner = "octo org";
    private const string Name = "c#/repo";

    private static readonly Dictionary<string, (string Response, Func<GitHubClientService, Task> Call)> Calls = new()
    {
        ["TokenScopes"] = ("{}", client => client.GetTokenScopesAsync(Token)),
        ["CurrentUser"] = ("{}", client => client.GetCurrentUserAsync(Token)),
        ["CurrentUserWithPublicToken"] = ("{}", client => client.GetCurrentUserAsync(GitHubClientService.PublicAccessToken)),
        ["Repository"] = ("{}", client => client.GetRepositoryAsync(Token, Owner, Name)),
        ["RepositoryById"] = ("{}", client => client.GetRepositoryAsync(Token, 42L)),
        ["CreateRepository"] = ("{}", client => client.CreateRepositoryAsync(
            Token,
            new GitHubRepositoryCreateOptions
            {
                Name = "sample",
                Description = "A sample",
                Homepage = "https://example.com",
                Private = true,
                Visibility = "private",
                AutoInit = true,
                LicenseTemplate = "mit",
                GitignoreTemplate = "VisualStudio",
                HasIssues = false,
                HasProjects = true,
                HasWiki = false
            })),
        ["CreateRepositoryWithBlankFields"] = ("{}", client => client.CreateRepositoryAsync(
            Token,
            new GitHubRepositoryCreateOptions
            {
                Name = "sample",
                Description = " ",
                Homepage = "",
                Visibility = " ",
                LicenseTemplate = "",
                GitignoreTemplate = " "
            })),
        ["Fork"] = ("{}", client => client.ForkRepositoryAsync(Token, Owner, Name)),
        ["Delete"] = ("{}", client => client.DeleteRepositoryAsync(Token, Owner, Name)),
        ["RepositoriesForCurrentUser"] = ("[]", client => client.GetRepositoriesForCurrentUserAsync(Token, 30, 2)),
        ["RepositoriesForPublicToken"] = ("[]", client => client.GetRepositoriesForCurrentUserAsync(GitHubClientService.PublicAccessToken, 30, 2)),
        ["IsStarred"] = ("{}", client => client.IsRepositoryStarredAsync(Token, Owner, Name)),
        ["Star"] = ("{}", client => client.StarRepositoryAsync(Token, Owner, Name)),
        ["Unstar"] = ("{}", client => client.UnstarRepositoryAsync(Token, Owner, Name)),
        ["IsWatched"] = ("{}", client => client.IsRepositoryWatchedAsync(Token, Owner, Name)),
        ["Watch"] = ("{}", client => client.WatchRepositoryAsync(Token, Owner, Name)),
        ["Unwatch"] = ("{}", client => client.UnwatchRepositoryAsync(Token, Owner, Name)),
        ["Stargazers"] = ("[]", client => client.GetStargazersAsync(Token, Owner, Name, 50, 3)),
        ["StarredForUser"] = ("[]", client => client.GetStarredRepositoriesForUserAsync(Token, "mona lisa", 25, 2, "created", "asc")),
        ["StarredForUserWithBlankSort"] = ("[]", client => client.GetStarredRepositoriesForUserAsync(Token, "mona", sort: " ", direction: null)),
        ["StarredForCurrentUser"] = ("[]", client => client.GetStarredRepositoriesForCurrentUserAsync(Token, 25, 2, "updated", "desc")),
        ["StarredForCurrentUserByDefault"] = ("[]", client => client.GetStarredRepositoriesForCurrentUserAsync(Token)),
        ["UserEvents"] = ("[]", client => client.GetUserEventsAsync(Token, "mona lisa", 30, 2)),
        ["ReceivedEvents"] = ("[]", client => client.GetReceivedEventsAsync(Token, "mona lisa", 30, 2)),
        ["Branches"] = ("[]", client => client.GetBranchesAsync(Token, Owner, Name, 50, 2)),
        ["Assignees"] = ("[]", client => client.GetAssigneesAsync(Token, Owner, Name, 50, 2)),
        ["Collaborators"] = ("[]", client => client.GetCollaboratorsAsync(Token, Owner, Name, 50, 2)),
        ["IsCollaborator"] = ("{}", client => client.IsCollaboratorAsync(Token, Owner, Name, "mona lisa")),
        ["IsCollaboratorWithBlankLogin"] = ("{}", client => client.IsCollaboratorAsync(Token, Owner, Name, " ")),
        ["Labels"] = ("[]", client => client.GetLabelsAsync(Token, Owner, Name, 50, 2)),
        ["Milestones"] = ("[]", client => client.GetMilestonesAsync(Token, Owner, Name, 50, 2)),
        ["Search"] = ("{\"items\":[]}", client => client.SearchRepositoriesAsync(Token, "jit hub", 10, 2)),
        ["SearchForAFullName"] = ("{\"items\":[]}", client => client.SearchRepositoriesAsync(Token, " octo/hello ", 10)),
        ["SearchForANameWithSpaces"] = ("{\"items\":[]}", client => client.SearchRepositoriesAsync(Token, "octo / hello", 10)),
        ["SearchForAPathWithThreeParts"] = ("{\"items\":[]}", client => client.SearchRepositoriesAsync(Token, "a/b/c", 10)),
    };

    [Theory]
    [InlineData("TokenScopes", "GET /user auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("CurrentUser", "GET /user auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("CurrentUserWithPublicToken", "GET /user auth:- version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("Repository", "GET /repos/octo%20org/c%23%2Frepo auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("RepositoryById", "GET /repositories/42 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("CreateRepository", "POST /user/repos auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"name\":\"sample\",\"description\":\"A sample\",\"homepage\":\"https://example.com\",\"private\":true,\"visibility\":\"private\",\"auto_init\":true,\"license_template\":\"mit\",\"gitignore_template\":\"VisualStudio\",\"has_issues\":false,\"has_projects\":true,\"has_wiki\":false}")]
    [InlineData("CreateRepositoryWithBlankFields", "POST /user/repos auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"name\":\"sample\",\"private\":false,\"auto_init\":false}")]
    [InlineData("Fork", "POST /repos/octo%20org/c%23%2Frepo/forks auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("Delete", "DELETE /repos/octo%20org/c%23%2Frepo auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("RepositoriesForCurrentUser", "GET /user/repos?sort=updated&direction=desc&per_page=30&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("RepositoriesForPublicToken", "GET /users/JitHubApp/repos?sort=updated&direction=desc&per_page=30&page=2 auth:- version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("IsStarred", "GET /user/starred/octo%20org/c%23%2Frepo auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("Star", "PUT /user/starred/octo%20org/c%23%2Frepo auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("Unstar", "DELETE /user/starred/octo%20org/c%23%2Frepo auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("IsWatched", "GET /repos/octo%20org/c%23%2Frepo/subscription auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("Watch", "PUT /repos/octo%20org/c%23%2Frepo/subscription auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"subscribed\":true,\"ignored\":false}")]
    [InlineData("Unwatch", "DELETE /repos/octo%20org/c%23%2Frepo/subscription auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("Stargazers", "GET /repos/octo%20org/c%23%2Frepo/stargazers?per_page=50&page=3 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("StarredForUser", "GET /users/mona%20lisa/starred?per_page=25&page=2&sort=created&direction=asc auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("StarredForUserWithBlankSort", "GET /users/mona/starred?per_page=100&page=1 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("StarredForCurrentUser", "GET /user/starred?per_page=25&page=2&sort=updated&direction=desc auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("StarredForCurrentUserByDefault", "GET /user/starred?per_page=100&page=1 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("UserEvents", "GET /users/mona%20lisa/events?per_page=30&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("ReceivedEvents", "GET /users/mona%20lisa/received_events?per_page=30&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("Branches", "GET /repos/octo%20org/c%23%2Frepo/branches?per_page=50&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("Assignees", "GET /repos/octo%20org/c%23%2Frepo/assignees?per_page=50&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("Collaborators", "GET /repos/octo%20org/c%23%2Frepo/collaborators?per_page=50&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("IsCollaborator", "GET /repos/octo%20org/c%23%2Frepo/collaborators/mona%20lisa auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("IsCollaboratorWithBlankLogin", "")]
    [InlineData("Labels", "GET /repos/octo%20org/c%23%2Frepo/labels?per_page=50&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("Milestones", "GET /repos/octo%20org/c%23%2Frepo/milestones?state=all&per_page=50&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("Search", "GET /search/repositories?q=jit%20hub&per_page=10&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("SearchForAFullName", "GET /repos/octo/hello auth:Bearer token version:2022-11-28 accept:application/vnd.github+json | GET /search/repositories?q=%20octo%2Fhello%20&per_page=10&page=1 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("SearchForANameWithSpaces", "GET /search/repositories?q=octo%20%2F%20hello&per_page=10&page=1 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("SearchForAPathWithThreeParts", "GET /search/repositories?q=a%2Fb%2Fc&per_page=10&page=1 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    public async Task Request_IsTheOneGitHubExpects(string call, string expected)
    {
        (string response, Func<GitHubClientService, Task> send) = Calls[call];
        using GitHubClientHarness harness = new(response);

        await send(harness.Client);

        Assert.Equal(expected, harness.Requests);
    }

    [Theory]
    [InlineData("TokenScopes", "completed")]
    [InlineData("CurrentUser", "GitHubApiException: GitHub returned an empty user payload.")]
    [InlineData("CurrentUserWithPublicToken", "GitHubApiException: GitHub returned an empty user payload.")]
    [InlineData("Repository", "GitHubApiException: GitHub returned an empty repository payload.")]
    [InlineData("RepositoryById", "GitHubApiException: GitHub returned an empty repository payload.")]
    [InlineData("CreateRepository", "GitHubApiException: GitHub returned an empty repository payload.")]
    [InlineData("CreateRepositoryWithBlankFields", "GitHubApiException: GitHub returned an empty repository payload.")]
    [InlineData("Fork", "GitHubApiException: GitHub returned an empty repository payload.")]
    [InlineData("Delete", "completed")]
    [InlineData("RepositoriesForCurrentUser", "GitHubApiException: GitHub returned an empty repository list payload.")]
    [InlineData("RepositoriesForPublicToken", "GitHubApiException: GitHub returned an empty repository list payload.")]
    [InlineData("IsStarred", "completed")]
    [InlineData("Star", "completed")]
    [InlineData("Unstar", "completed")]
    [InlineData("IsWatched", "GitHubApiException: GitHub returned an empty repository subscription payload.")]
    [InlineData("Watch", "completed")]
    [InlineData("Unwatch", "completed")]
    [InlineData("Stargazers", "GitHubApiException: GitHub returned an empty stargazer list payload.")]
    [InlineData("StarredForUser", "GitHubApiException: GitHub returned an empty starred repository list payload.")]
    [InlineData("StarredForUserWithBlankSort", "GitHubApiException: GitHub returned an empty starred repository list payload.")]
    [InlineData("StarredForCurrentUser", "GitHubApiException: GitHub returned an empty starred repository list payload.")]
    [InlineData("StarredForCurrentUserByDefault", "GitHubApiException: GitHub returned an empty starred repository list payload.")]
    [InlineData("UserEvents", "GitHubApiException: GitHub returned an empty user event list payload.")]
    [InlineData("ReceivedEvents", "GitHubApiException: GitHub returned an empty received event list payload.")]
    [InlineData("Branches", "GitHubApiException: GitHub returned an empty branch list payload.")]
    [InlineData("Assignees", "GitHubApiException: GitHub returned an empty assignee list payload.")]
    [InlineData("Collaborators", "GitHubApiException: GitHub returned an empty collaborator list payload.")]
    [InlineData("IsCollaborator", "completed")]
    [InlineData("IsCollaboratorWithBlankLogin", "completed")]
    [InlineData("Labels", "GitHubApiException: GitHub returned an empty label list payload.")]
    [InlineData("Milestones", "GitHubApiException: GitHub returned an empty milestone list payload.")]
    [InlineData("Search", "GitHubApiException: GitHub returned an empty repository search payload.")]
    [InlineData("SearchForAFullName", "GitHubApiException: GitHub returned an empty repository search payload.")]
    [InlineData("SearchForANameWithSpaces", "GitHubApiException: GitHub returned an empty repository search payload.")]
    [InlineData("SearchForAPathWithThreeParts", "GitHubApiException: GitHub returned an empty repository search payload.")]
    public async Task EmptyReply_FailsOrCompletesAsBefore(string call, string expected)
    {
        (_, Func<GitHubClientService, Task> send) = Calls[call];
        using GitHubClientHarness harness = new("null");

        string outcome = await GitHubClientHarness.OutcomeAsync(() => send(harness.Client));

        Assert.Equal(expected, outcome);
    }
}
