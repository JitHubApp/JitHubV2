using System;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Models.GitHub.Users;
using JitHub.Core.Services.Performance;

namespace JitHub.Core.Services.Issues;

/// <summary>
/// Creates the issues and comments used for the public access token. While the
/// performance fixture is on, the issues come from the fixture.
/// </summary>
internal static class IssuePreviewData
{
    /// <summary>Creates the issue shown for every issue number.</summary>
    public static GitHubIssue CreateIssue() => CreateIssues("JitHubApp", "JitHubV2")[0];

    public static GitHubIssue[] CreateIssues(string owner, string repositoryName) =>
        ProductPerformanceLargeAccountFixture.IsBenchmarkEnabled
            ? ProductPerformanceLargeAccountFixture.CreateIssues(
                owner,
                repositoryName,
                pullRequests: false,
                ProductPerformanceLargeAccountFixture.BenchmarkItemCount(ProductPerformanceLargeAccountFixture.WorkItemCount))
            :
            [
                CreateIssue(owner, repositoryName, 3, "Improve cached issue navigation"),
                CreateIssue(owner, repositoryName, 2, "Polish responsive issue inspector"),
                CreateIssue(owner, repositoryName, 1, "Keep issue refreshes quiet")
            ];

    public static GitHubIssueComment[] CreateComments() =>
    [
        new GitHubIssueComment
        {
            Id = 301,
            HtmlUrl = "https://github.com/JitHubApp/JitHubV2/issues/3#issuecomment-301",
            Body = "The cached issue detail stays visible while its discussion refreshes.",
            CreatedAt = DateTimeOffset.UtcNow.AddHours(-2),
            UpdatedAt = DateTimeOffset.UtcNow.AddHours(-2),
            Reactions = new GitHubReactionSummary
            {
                TotalCount = 5,
                PlusOne = 3,
                Heart = 2
            },
            User = new GitHubActor
            {
                Login = "jithub-reviewer",
                AvatarUrl = "ms-appx:///Assets/Octocat.png"
            }
        }
    ];

    private static GitHubIssue CreateIssue(string owner, string repositoryName, int number, string title) =>
        new()
        {
            Id = number,
            Number = number,
            Title = title,
            Body = "This public preview issue demonstrates cached, responsive repository issue navigation.",
            State = "open",
            HtmlUrl = $"https://github.com/{owner}/{repositoryName}/issues/{number}",
            RepositoryUrl = $"https://api.github.com/repos/{owner}/{repositoryName}",
            CreatedAt = DateTimeOffset.UtcNow.AddDays(-number),
            UpdatedAt = DateTimeOffset.UtcNow.AddHours(-number),
            User = new GitHubActor { Login = "jithub-preview", AvatarUrl = "ms-appx:///Assets/Octocat.png" }
        };
}
