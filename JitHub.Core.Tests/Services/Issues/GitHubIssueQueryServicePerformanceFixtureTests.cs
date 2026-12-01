using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Issues;
using JitHub.Core.Services.Me;
using JitHub.Core.Services.Performance;
using JitHub.Core.Tests.Services.Performance;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.Issues;

/// <summary>
/// Checks that the performance gate's issue list comes from its fixture. The
/// fixture is turned on with environment variables that affect the whole
/// process, so these tests can't run alongside others.
/// </summary>
[Collection(ProductPerformanceReadinessCollection.Name)]
public sealed class GitHubIssueQueryServicePerformanceFixtureTests : IDisposable
{
    private static readonly string[] VariableNames =
    [
        "JITHUB_PERFORMANCE_FIXTURE",
        "JITHUB_AUTOMATION_DATA_ROOT",
        "JITHUB_PREVIEW_PAGE",
        "JITHUB_PREVIEW_SCENARIO"
    ];

    private readonly (string Name, string? Value)[] _previousVariables =
        VariableNames.Select(static name => (name, Environment.GetEnvironmentVariable(name))).ToArray();
    private readonly string _dataRoot =
        Path.Combine(Path.GetTempPath(), "JitHub.Core.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        foreach ((string name, string? value) in _previousVariables)
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        if (Directory.Exists(_dataRoot))
        {
            Directory.Delete(_dataRoot, recursive: true);
        }
    }

    [Theory]
    [InlineData(null, ProductPerformanceLargeAccountFixture.StandardRouteItemCount)]
    [InlineData(ProductPerformanceLargeAccountFixture.Scenario, ProductPerformanceLargeAccountFixture.WorkItemCount)]
    public async Task IssueList_UsesTheFixture(string? scenario, int expectedCount)
    {
        Environment.SetEnvironmentVariable("JITHUB_PERFORMANCE_FIXTURE", "1");
        Environment.SetEnvironmentVariable("JITHUB_AUTOMATION_DATA_ROOT", _dataRoot);
        Environment.SetEnvironmentVariable("JITHUB_PREVIEW_PAGE", "issues");
        Environment.SetEnvironmentVariable("JITHUB_PREVIEW_SCENARIO", scenario);
        GitHubIssueQueryService service = new(new ScriptedGitHubQueryService(
            static _ => throw new InvalidOperationException("A preview must not send queries.")));

        IssuePagedSection<GitHubIssue> issues = await service.GetAllIssuesAsync(
            GitHubAuthenticationConstants.PublicAccessToken,
            string.Empty,
            "octo",
            "app",
            new GitHubIssueQueryOptions());
        GitHubIssue issue = (await service.GetIssueAsync(
            GitHubAuthenticationConstants.PublicAccessToken, string.Empty, "octo", "app", 7)).Value!;

        Assert.Equal(expectedCount, issues.Items.Length);
        Assert.Equal(PagedDataCompleteness.Complete, issues.State.Completeness);
        Assert.Equal("Performance issue 0001", issues.Items[0].Title);
        Assert.Equal("https://github.com/octo/app/issues/1", issues.Items[0].HtmlUrl);
        Assert.Equal("https://github.com/JitHubApp/JitHubV2/issues/1", issue.HtmlUrl);
    }
}
