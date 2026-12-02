using System;
using System.Collections.Generic;
using System.Linq;
using JitHub.Core.Models.Activation;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Commits;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Models.GitHub.PullRequests;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Models.GitHub.Users;
using JitHub.Core.Services.Performance;
using JitHub.Core.Services.Storage;
using JitHub.Performance.Readiness;

namespace JitHub.Core.Services.PullRequests;

/// <summary>
/// Builds the data that the public access token gets instead of GitHub data.
/// The performance gate gets a large pull request list and more comments. The
/// pr-shy-header and pr-reply-identities automation scenarios get data their
/// probes need, but only when automation folders are set.
/// </summary>
internal sealed class PullRequestPreviewData
{
    private readonly LaunchOptions _launchOptions;

    public PullRequestPreviewData(LaunchOptions launchOptions)
    {
        _launchOptions = launchOptions;
    }

    public static GitHubBranch[] Branches() =>
        new[] { new GitHubBranch { Name = "main" }, new GitHubBranch { Name = "feature/native-pr" } };

    public static GitHubActor[] Actors() =>
        new[] { new GitHubActor { Id = 1, Login = "preview-author" } };

    public static GitHubLabel[] Labels() =>
        new[] { new GitHubLabel { Id = 1, Name = "ui", Color = "7bc7a6" } };

    public static GitHubMilestone[] Milestones() =>
        new[] { new GitHubMilestone { Number = 1, Title = "vNext", State = "open" } };

    public static GitHubReaction[] Reactions() => Array.Empty<GitHubReaction>();

    public static GitHubPullRequest[] PullRequests(string owner, string repositoryName) =>
        ProductPerformanceLargeAccountFixture.IsBenchmarkEnabled
            ? ProductPerformanceLargeAccountFixture.CreatePullRequests(
                owner,
                repositoryName,
                ProductPerformanceLargeAccountFixture.BenchmarkItemCount(ProductPerformanceLargeAccountFixture.WorkItemCount))
            :
            [
                PullRequest(owner, repositoryName, 12),
                PullRequest(owner, repositoryName, 11),
                PullRequest(owner, repositoryName, 10)
            ];

    public static GitHubRepository Repository(string owner, string repositoryName) => new()
    {
        Name = repositoryName,
        FullName = $"{owner}/{repositoryName}",
        Owner = new GitHubRepositoryOwner { Login = owner },
        Permissions = new GitHubRepositoryPermissions { Pull = true }
    };

    public static GitHubPullRequest PullRequest(string owner, string repositoryName, int number) =>
        new()
        {
            Id = number,
            Number = number,
            Title = number switch
            {
                12 => "Keep review context visible while files load",
                11 => "Add keyboard shortcuts to pull request review",
                _ => "Resolve Markdown images in nested comments"
            },
            Body = "This pull request improves the repository review experience across long conversations and large changes.",
            State = "open",
            HtmlUrl = $"https://github.com/{owner}/{repositoryName}/pull/{number}",
            Comments = number % 4,
            CreatedAt = DateTimeOffset.UtcNow.AddDays(-number),
            UpdatedAt = DateTimeOffset.UtcNow.AddHours(-number),
            User = new GitHubActor { Login = "jithub-contributor" },
            Head = new GitHubPullRequestBranch { GitRef = "feature/review-context", Label = $"{owner}:feature/review-context" },
            Base = new GitHubPullRequestBranch { GitRef = "main", Label = $"{owner}:main" },
            Mergeable = true,
            MergeableState = "clean",
            RequestedReviewers = [new GitHubActor { Login = "reviewer" }]
        };

    public static GitHubIssue Issue(string owner, string repositoryName, int number) =>
        new()
        {
            Id = number,
            Number = number,
            Title = PullRequest(owner, repositoryName, number).Title,
            Body = "Preview mirrored issue metadata for this pull request.",
            State = "open",
            HtmlUrl = $"https://github.com/{owner}/{repositoryName}/pull/{number}",
            Comments = 2,
            CreatedAt = DateTimeOffset.UtcNow.AddDays(-3),
            UpdatedAt = DateTimeOffset.UtcNow.AddHours(-2),
            User = new GitHubActor { Login = "jithub-contributor" },
            Assignees = [new GitHubActor { Login = "jithub-contributor" }],
            Labels = [new GitHubLabel { Name = "ui", Color = "7bc7a6" }],
            Reactions = new GitHubReactionSummary()
        };

    public GitHubIssueComment[] Comments(int pullRequestNumber)
    {
        int count = IsShyHeaderAutomationScenario()
            ? 12
            : ProductPerformanceReadiness.IsEnabled ? 8 : 1;
        return Enumerable.Range(0, count)
            .Select(index => new GitHubIssueComment
            {
                Id = (pullRequestNumber * 100) + index,
                NodeId = $"IC_preview_{pullRequestNumber}_{index}",
                HtmlUrl = $"https://github.com/JitHubApp/JitHubV2/pull/{pullRequestNumber}#issuecomment-{(pullRequestNumber * 100) + index}",
                Body = index switch
                {
                    0 => "I tested this with a long conversation and several changed files. The review context stays in place while each section loads.",
                    1 => "The latest build also preserves the selected file when the conversation refreshes.",
                    2 => "Keyboard navigation now reaches the review actions in the same order as the page.",
                    _ => "The updated review is ready for another pass."
                },
                CreatedAt = DateTimeOffset.UtcNow.AddHours(-(index + 3)),
                UpdatedAt = DateTimeOffset.UtcNow.AddHours(-(index + 3)),
                Reactions = index == 0
                    ? new GitHubReactionSummary
                    {
                        TotalCount = 6,
                        PlusOne = 4,
                        Eyes = 2
                    }
                    : new GitHubReactionSummary(),
                User = new GitHubActor { Login = index % 2 == 0 ? "reviewer" : "maintainer" }
            })
            .ToArray();
    }

    public GitHubCommit[] Commits()
    {
        if (IsShyHeaderAutomationScenario())
        {
            return Enumerable.Range(1, 24)
                .Select(index => new GitHubCommit
                {
                    Sha = $"3f9a{index:D3}",
                    Commit = new GitHubCommitInfo
                    {
                        Message = $"Polish pull request workspace stage {index:D2}",
                        Author = new GitHubCommitSignature
                        {
                            Name = index % 2 == 0 ? "preview-author" : "reviewer",
                            Date = DateTimeOffset.UtcNow.AddMinutes(-index * 12)
                        }
                    }
                })
                .ToArray();
        }

        return
        [
            new GitHubCommit
            {
                Sha = "3f9a1c2",
                Commit = new GitHubCommitInfo
                {
                    Message = "Polish pull request workspace",
                    Author = new GitHubCommitSignature { Name = "preview-author", Date = DateTimeOffset.UtcNow.AddHours(-2) }
                }
            }
        ];
    }

    public GitHubCommitFile[] Files()
    {
        if (IsShyHeaderAutomationScenario())
        {
            string patch = string.Join(
                '\n',
                new[] { "@@ -10,3 +10,163 @@", " <Grid>", "-  <TextBlock />" }
                    .Concat(Enumerable.Range(1, 160).Select(index => $"+  <TextBlock Text=\"Preview diff row {index:D3}\" />"))
                    .Append(" </Grid>"));
            return
            [
                new GitHubCommitFile
                {
                    Filename = "JitHub.WinUI/Views/Pages/RepoPullRequestPage.xaml",
                    Status = "modified",
                    Additions = 160,
                    Deletions = 1,
                    Changes = 161,
                    Patch = patch
                }
            ];
        }

        return
        [
            new GitHubCommitFile
            {
                Filename = "JitHub.WinUI/Views/Pages/RepoPullRequestPage.xaml",
                Status = "modified",
                Additions = 3,
                Deletions = 1,
                Changes = 4,
                Patch = "@@ -10,3 +10,5 @@\n <Grid>\n-  <TextBlock />\n+  <commit:CommitDiffViewer />\n+  <Button Content=\"Submit review\" />\n </Grid>"
            }
        ];
    }

    public GitHubPullRequestReview[] Reviews() => CreateReviews(IsReplyIdentityAutomationScenario());

    public GitHubPullRequestReviewComment[] ReviewComments() =>
        CreateReviewComments(IsReplyIdentityAutomationScenario());

    private GitHubPullRequestReview[] CreateReviews(bool includeIdentitylessItems)
    {
        List<GitHubPullRequestReview> reviews = IsShyHeaderAutomationScenario()
            ? Enumerable.Range(1, 18)
                .Select(index => new GitHubPullRequestReview
                {
                    Id = index,
                    Body = $"Responsive review checkpoint {index:D2} remains readable while the section scrolls.",
                    State = index % 3 == 0 ? "CHANGES_REQUESTED" : "APPROVED",
                    SubmittedAt = DateTimeOffset.UtcNow.AddMinutes(-index * 18),
                    User = new GitHubActor { Login = index % 2 == 0 ? "reviewer" : "maintainer" }
                })
                .ToList()
            :
            [
                new GitHubPullRequestReview
                {
                    Id = 1,
                    Body = "Looks good after the responsive pass.",
                    State = "APPROVED",
                    SubmittedAt = DateTimeOffset.UtcNow.AddHours(-1),
                    User = new GitHubActor { Login = "reviewer" }
                }
            ];
        if (includeIdentitylessItems)
        {
            reviews.InsertRange(
                0,
                (GitHubPullRequestReview[])
                [
                    new GitHubPullRequestReview
                    {
                        Id = 0,
                        NodeId = null,
                        Body = "",
                        State = "COMMENTED",
                        SubmittedAt = null,
                        User = null!
                    },
                    new GitHubPullRequestReview
                    {
                        Id = 0,
                        NodeId = null,
                        Body = "",
                        State = "PENDING",
                        SubmittedAt = null,
                        User = null!
                    }
                ]);
        }

        return [.. reviews];
    }

    private static GitHubPullRequestReviewComment[] CreateReviewComments(bool includeIdentitylessItems)
    {
        List<GitHubPullRequestReviewComment> comments =
        [
            new()
            {
                Id = 200,
                NodeId = "PRRC_preview_200",
                PullRequestReviewId = 1,
                HtmlUrl = "https://github.com/JitHubApp/JitHubV2/pull/1#discussion_r200",
                Body = "This control now keeps the detail pane stable.",
                Path = "JitHub.WinUI/Views/Pages/RepoPullRequestPage.xaml",
                DiffHunk = "@@ -1,3 +1,3 @@\n+ AdaptiveWorkspace",
                CreatedAt = DateTimeOffset.UtcNow.AddHours(-1),
                UpdatedAt = DateTimeOffset.UtcNow.AddHours(-1),
                Reactions = new GitHubReactionSummary
                {
                    TotalCount = 4,
                    PlusOne = 3,
                    Heart = 1
                },
                User = new GitHubActor { Login = "reviewer" }
            },
            new()
            {
                Id = 201,
                NodeId = "PRRC_preview_201",
                PullRequestReviewId = 1,
                InReplyToId = 200,
                HtmlUrl = "https://github.com/JitHubApp/JitHubV2/pull/1#discussion_r201",
                Body = "Agreed. The reply controls should stay attached to the discussion.",
                Path = "JitHub.WinUI/Views/Pages/RepoPullRequestPage.xaml",
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-45),
                UpdatedAt = DateTimeOffset.UtcNow.AddMinutes(-45),
                Reactions = new GitHubReactionSummary
                {
                    TotalCount = 1,
                    Hooray = 1
                },
                User = new GitHubActor { Login = "jithub-preview" }
            }
        ];
        if (includeIdentitylessItems)
        {
            comments.InsertRange(
                0,
                (GitHubPullRequestReviewComment[])
                [
                    new GitHubPullRequestReviewComment
                    {
                        Id = 0,
                        NodeId = null,
                        PullRequestReviewId = null,
                        Body = "Identityless review fixture A.",
                        Path = "fixture/a.cs",
                        CreatedAt = default,
                        User = null!
                    },
                    new GitHubPullRequestReviewComment
                    {
                        Id = 0,
                        NodeId = null,
                        PullRequestReviewId = null,
                        Body = "Identityless review fixture B.",
                        Path = "fixture/b.cs",
                        CreatedAt = default,
                        User = null!
                    }
                ]);
        }

        return [.. comments];
    }

    private bool IsReplyIdentityAutomationScenario() =>
        AppDataPathPolicy.TryGetAutomationRoots(out _, out _) &&
        string.Equals(
            _launchOptions.Scenario,
            "pr-reply-identities",
            StringComparison.OrdinalIgnoreCase);

    private bool IsShyHeaderAutomationScenario() =>
        AppDataPathPolicy.TryGetAutomationRoots(out _, out _) &&
        string.Equals(
            _launchOptions.Scenario,
            "pr-shy-header",
            StringComparison.OrdinalIgnoreCase);

    public GitHubIssueEvent[] TimelineEvents()
    {
        if (IsShyHeaderAutomationScenario())
        {
            return Enumerable.Range(1, 24)
                .Select(index => new GitHubIssueEvent
                {
                    Id = index,
                    Event = "review_requested",
                    CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-index * 20),
                    Actor = new GitHubActor { Login = index % 2 == 0 ? "preview-author" : "maintainer" },
                    RequestedReviewer = new GitHubActor { Login = $"reviewer-{index:D2}" }
                })
                .ToArray();
        }

        return
        [
            new GitHubIssueEvent
            {
                Id = 1,
                Event = "review_requested",
                CreatedAt = DateTimeOffset.UtcNow.AddHours(-4),
                Actor = new GitHubActor { Login = "preview-author" },
                RequestedReviewer = new GitHubActor { Login = "reviewer" }
            }
        ];
    }
}
