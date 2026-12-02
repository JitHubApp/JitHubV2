using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Performance;
using JitHub.Core.Tests.Services.Performance;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.Gists;

/// <summary>
/// Checks that the performance gate's Gist list comes from its fixture. The
/// fixture is turned on with environment variables that affect the whole
/// process, so these tests can't run alongside others.
/// </summary>
[Collection(ProductPerformanceReadinessCollection.Name)]
public sealed class GitHubGistQueryServicePerformanceFixtureTests : IDisposable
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
    [InlineData(ProductPerformanceLargeAccountFixture.Scenario, ProductPerformanceLargeAccountFixture.GistCount)]
    public async Task PreviewList_UsesTheFixture(string? scenario, int expectedCount)
    {
        Environment.SetEnvironmentVariable("JITHUB_PERFORMANCE_FIXTURE", "1");
        Environment.SetEnvironmentVariable("JITHUB_AUTOMATION_DATA_ROOT", _dataRoot);
        Environment.SetEnvironmentVariable("JITHUB_PREVIEW_PAGE", "gists");
        Environment.SetEnvironmentVariable("JITHUB_PREVIEW_SCENARIO", scenario);
        GistQueryServiceHarness harness = new();

        int total = 0;
        for (int page = 1; ; page++)
        {
            GitHubGist[] items = (await harness.Service.GetPageAsync(
                GitHubAuthenticationConstants.PublicAccessToken,
                "public",
                page,
                100)).Value!;
            if (items.Length == 0)
            {
                break;
            }

            total += items.Length;
        }

        Assert.Equal(expectedCount, total);
        Assert.Empty(harness.Queries.Queries);
        Assert.Empty(harness.Http.Requests);
    }
}
