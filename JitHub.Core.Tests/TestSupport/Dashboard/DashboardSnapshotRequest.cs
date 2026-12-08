using JitHub.Core.Models.GitHub.Users;

namespace JitHub.Core.Tests.TestSupport.Dashboard;

/// <summary>One request for the Home dashboard's snapshot.</summary>
internal sealed record DashboardSnapshotRequest(
    string AccessToken,
    string UserId,
    GitHubUser? User,
    CancellationToken CancellationToken);
