using JitHub.Core.Models.GitHub.Users;
using JitHub.Core.Services.Dashboard;

namespace JitHub.Core.Tests.TestSupport.Dashboard;

/// <summary>A dashboard query service that records each request and answers from the test.</summary>
internal sealed class ScriptedDashboardQueryService : IGitHubDashboardQueryService
{
    private readonly object _gate = new();
    private readonly List<DashboardSnapshotRequest> _requests = [];

    /// <summary>Gets or sets the answer to each request. By default every section is empty.</summary>
    public Func<DashboardSnapshotRequest, Task<DashboardHomeSnapshot>> Snapshot { get; set; } =
        static _ => Task.FromResult(DashboardTestData.Snapshot());

    public IReadOnlyList<DashboardSnapshotRequest> Requests
    {
        get
        {
            lock (_gate)
            {
                return _requests.ToArray();
            }
        }
    }

    public void ClearRequests()
    {
        lock (_gate)
        {
            _requests.Clear();
        }
    }

    /// <summary>Answers every request with <paramref name="snapshot"/>.</summary>
    public void Returns(DashboardHomeSnapshot snapshot) => Snapshot = _ => Task.FromResult(snapshot);

    /// <summary>Holds every request until the returned source completes.</summary>
    public TaskCompletionSource<DashboardHomeSnapshot> Hold()
    {
        TaskCompletionSource<DashboardHomeSnapshot> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Snapshot = _ => pending.Task;
        return pending;
    }

    public Task<DashboardHomeSnapshot> GetSnapshotAsync(
        string accessToken,
        string userId,
        GitHubUser? currentUser,
        CancellationToken cancellationToken = default)
    {
        DashboardSnapshotRequest request = new(accessToken, userId, currentUser, cancellationToken);
        lock (_gate)
        {
            _requests.Add(request);
        }

        return Snapshot(request);
    }
}
