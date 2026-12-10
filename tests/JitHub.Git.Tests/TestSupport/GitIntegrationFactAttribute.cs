using JitHub.Git.TestSupport;
using Xunit;

namespace JitHub.Git.Tests.TestSupport;

/// <summary>A test that runs the real Git. Skipped unless <c>JITHUB_GIT_INTEGRATION=1</c>.</summary>
public sealed class GitIntegrationFactAttribute : FactAttribute
{
    public GitIntegrationFactAttribute()
    {
        if (!GitIntegrationSettings.IsEnabled)
        {
            Skip = GitIntegrationSettings.SkipReason;
        }
    }
}
