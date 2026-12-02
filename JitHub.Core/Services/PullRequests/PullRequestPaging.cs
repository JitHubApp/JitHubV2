namespace JitHub.Core.Services.PullRequests;

/// <summary>Limits for loading pull request data from GitHub.</summary>
internal static class PullRequestPaging
{
    public const int PageSize = 100;

    /// <summary>The most pull requests, branches, people, labels or milestones a list loads.</summary>
    public const int ListApiLimit = 5000;

    /// <summary>GitHub returns at most 250 commits for a pull request.</summary>
    public const int CommitApiLimit = 250;
}
