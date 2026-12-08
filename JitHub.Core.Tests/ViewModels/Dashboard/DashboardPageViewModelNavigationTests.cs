using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Tests.TestSupport.Dashboard;
using JitHub.Core.ViewModels.Activities;
using JitHub.Core.ViewModels.Dashboard;
using Xunit;
using static JitHub.Core.Tests.TestSupport.Dashboard.DashboardTestData;

namespace JitHub.Core.Tests.ViewModels.Dashboard;

public sealed class DashboardPageViewModelNavigationTests
{
    [Theory]
    [InlineData("new_repository", "TryOpenNewRepositoryModal")]
    [InlineData("search_repositories", "FocusCommandSearch")]
    [InlineData("manage_repositories", "TryOpenManageRepositories")]
    [InlineData("my_issues", "TryOpenMyIssuesPage")]
    [InlineData("my_pull_requests", "TryOpenMyPullRequestsPage")]
    public void QuickAction_OpensItsDestinationAndTracksIt(string id, string call)
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = harness.Create();

        viewModel.QuickActions.Single(action => action.Id == id).Command!.Execute(null);

        Assert.Equal([call], harness.Navigator.Calls);
        Assert.Equal(
            [$"action={id} result=started source=home", $"action={id} result=success source=home"],
            harness.Events("dashboard.quick_action.executed"));
    }

    [Theory]
    [InlineData("new_repository", "rejected")]
    [InlineData("search_repositories", "success")]
    [InlineData("my_pull_requests", "rejected")]
    public void QuickAction_WhenTheShellRefuses_TracksTheRefusal(string id, string result)
    {
        DashboardPageHarness harness = new();
        harness.Navigator.Accepts = false;
        DashboardPageViewModel viewModel = harness.Create();

        viewModel.QuickActions.Single(action => action.Id == id).Command!.Execute(null);

        Assert.Equal($"action={id} result={result} source=home", harness.Events("dashboard.quick_action.executed")[^1]);
    }

    [Fact]
    public void QuickAction_WhenTheShellFails_TracksTheErrorAndRethrows()
    {
        DashboardPageHarness harness = new();
        harness.Navigator.Failure = new InvalidOperationException("shell");
        DashboardPageViewModel viewModel = harness.Create();

        Assert.Throws<InvalidOperationException>(() =>
            viewModel.QuickActions.Single(static action => action.Id == "my_issues").Command!.Execute(null));

        Assert.Equal(
            ["action=my_issues result=started source=home", "action=my_issues result=error source=home"],
            harness.Events("dashboard.quick_action.executed"));
    }

    [Theory]
    [InlineData(false, "recent_repositories")]
    [InlineData(true, "recommendations")]
    public async Task RepositoryCard_OpensTheRepositoryAndTracksIt(bool recommendation, string section)
    {
        DashboardPageHarness harness = new();
        GitHubRepository repository = Repository("owner/app", 1);
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(recommendation
            ? Snapshot(recommendations: Section(new[] { repository }))
            : Snapshot(repositories: Section(new[] { repository })));
        DashboardRepositoryCardItem card = recommendation ? viewModel.RecommendedRepositories[0] : viewModel.RecentRepositories[0];

        card.Command!.Execute(null);

        Assert.Equal(["OpenRepository owner/app"], harness.Navigator.Calls);
        Assert.Same(repository, Assert.Single(harness.Navigator.OpenedRepositories));
        Assert.Equal([$"result=opened section={section} source=home"], harness.Events("dashboard.section.loaded"));
    }

    [Fact]
    public async Task RepositoryCard_UpdatedInPlace_StillOpensTheRepositoryItWasCreatedFor()
    {
        DashboardPageHarness harness = new();
        GitHubRepository first = Repository("owner/app", 1);
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(repositories: Section(new[] { first })));
        DashboardRepositoryCardItem card = viewModel.RecentRepositories[0];
        GitHubRepository second = Repository("owner/app", 1);
        harness.Dashboard.Returns(Snapshot(repositories: Section(new[] { second })));
        await viewModel.RefreshDashboardAsync();

        card.Command!.Execute(null);

        Assert.Same(second, card.Repository);
        Assert.Same(first, Assert.Single(harness.Navigator.OpenedRepositories));
    }

    [Fact]
    public void ActivityTarget_Missing_OpensNothing()
    {
        DashboardPageHarness harness = new();

        harness.Create().NavigateActivityTargetCommand.Execute(null);

        Assert.Empty(harness.Navigator.Calls);
    }

    [Theory]
    [InlineData(ActivityNavigationTargetKind.UnsupportedTodo, "owner/app")]
    [InlineData(ActivityNavigationTargetKind.Issue, "")]
    [InlineData(ActivityNavigationTargetKind.Repository, "   ")]
    public void ActivityTarget_ThatCannotOpen_OpensNothing(ActivityNavigationTargetKind kind, string repository)
    {
        DashboardPageHarness harness = new();

        harness.Create().NavigateActivityTargetCommand.Execute(new ActivityNavigationTarget
        {
            Kind = kind,
            RepositoryFullName = repository,
            Repository = Repository("owner/app")
        });

        Assert.Empty(harness.Navigator.Calls);
    }

    [Theory]
    [InlineData(ActivityNavigationTargetKind.Repository)]
    [InlineData(ActivityNavigationTargetKind.Issue)]
    [InlineData(ActivityNavigationTargetKind.PullRequest)]
    [InlineData(ActivityNavigationTargetKind.Commit)]
    public void ActivityTarget_WithItsRepository_OpensThatRepository(ActivityNavigationTargetKind kind)
    {
        DashboardPageHarness harness = new();
        GitHubRepository repository = Repository("owner/app", 3);
        ActivityNavigationTarget target = new() { Kind = kind, RepositoryFullName = "other/name", Repository = repository, Number = 5 };

        harness.Create().NavigateActivityTargetCommand.Execute(target);

        (GitHubRepository opened, ActivityNavigationTarget openedTarget) = Assert.Single(harness.Navigator.ActivityTargets);
        Assert.Same(repository, opened);
        Assert.Same(target, openedTarget);
    }

    [Theory]
    [InlineData("octo/app", "octo", "app", "https://github.com/octo")]
    [InlineData("octo / app", "octo", "app", "https://github.com/octo")]
    [InlineData("a/b/c", "a", "b/c", "https://github.com/a")]
    [InlineData("app", "", "app", null)]
    public void ActivityTarget_WithoutItsRepository_BuildsOneFromTheName(
        string fullName,
        string owner,
        string name,
        string? ownerUrl)
    {
        DashboardPageHarness harness = new();

        harness.Create().NavigateActivityTargetCommand.Execute(new ActivityNavigationTarget
        {
            Kind = ActivityNavigationTargetKind.Issue,
            RepositoryFullName = fullName
        });

        GitHubRepository repository = Assert.Single(harness.Navigator.ActivityTargets).Repository;
        Assert.Equal(name, repository.Name);
        Assert.Equal(fullName, repository.FullName);
        Assert.Equal($"https://github.com/{fullName}", repository.HtmlUrl);
        Assert.Equal(owner, repository.Owner.Login);
        Assert.Equal(ownerUrl, repository.Owner.HtmlUrl);
    }

    [Fact]
    public void ActivityTarget_WithAnUnnamedRepository_BuildsOneFromTheName()
    {
        DashboardPageHarness harness = new();
        GitHubRepository unnamed = new() { Id = 4 };

        harness.Create().NavigateActivityTargetCommand.Execute(new ActivityNavigationTarget
        {
            Kind = ActivityNavigationTargetKind.Commit,
            RepositoryFullName = "octo/app",
            Repository = unnamed
        });

        GitHubRepository repository = Assert.Single(harness.Navigator.ActivityTargets).Repository;
        Assert.NotSame(unnamed, repository);
        Assert.Equal("octo/app", repository.FullName);
    }

    [Fact]
    public async Task ActivityCards_UseTheViewModelsNavigationCommand()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(activity: Section(ActivityList(1))));

        ActivitySentencePartViewModel link = viewModel.RecentActivity[0].SentenceParts.First(static part => part.Target is not null);

        Assert.Same(viewModel.NavigateActivityTargetCommand, link.Command);
    }

    [Fact]
    public async Task Reconnect_SignsInAndTracksIt()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = harness.Create();

        await viewModel.ReconnectCommand.ExecuteAsync(null);

        Assert.Equal(1, harness.Auth.SignInCount);
        Assert.Equal(
            ["result=started source=home", "result=success source=home"],
            harness.Events("dashboard.reconnect.clicked"));
    }

    [Fact]
    public async Task Reconnect_WhenCancelled_TracksItAndRethrows()
    {
        DashboardPageHarness harness = new();
        harness.Auth.SignIn = static () => Task.FromException(new OperationCanceledException());
        DashboardPageViewModel viewModel = harness.Create();

        await Assert.ThrowsAsync<OperationCanceledException>(() => viewModel.ReconnectCommand.ExecuteAsync(null));

        Assert.Equal(
            ["result=started source=home", "result=cancelled source=home"],
            harness.Events("dashboard.reconnect.clicked"));
    }

    [Fact]
    public async Task Reconnect_WhenSignInFails_TracksItAndRethrows()
    {
        DashboardPageHarness harness = new();
        harness.Auth.SignIn = static () => Task.FromException(new InvalidOperationException("broker"));
        DashboardPageViewModel viewModel = harness.Create();

        await Assert.ThrowsAsync<InvalidOperationException>(() => viewModel.ReconnectCommand.ExecuteAsync(null));

        Assert.Equal(
            ["result=started source=home", "result=error source=home"],
            harness.Events("dashboard.reconnect.clicked"));
    }

    [Fact]
    public void SignOut_SignsOut()
    {
        DashboardPageHarness harness = new();

        harness.Create().SignOut();

        Assert.Equal(1, harness.Auth.SignOutCount);
    }

    [Fact]
    public void CompactSideRail_CollapsesTheRailAndExpandingClosesTheDrawer()
    {
        DashboardPageViewModel viewModel = new DashboardPageHarness().Create();
        List<string?> changes = [];
        viewModel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        viewModel.SetCompactSideRail(true);
        viewModel.OpenSideRailCommand.Execute(null);
        viewModel.SetCompactSideRail(true);

        Assert.True(viewModel.IsSideRailCompact);
        Assert.False(viewModel.IsSideRailExpanded);
        Assert.True(viewModel.IsSideRailDrawerOpen);
        Assert.Contains(nameof(DashboardPageViewModel.IsSideRailExpanded), changes);

        viewModel.SetCompactSideRail(false);

        Assert.True(viewModel.IsSideRailExpanded);
        Assert.False(viewModel.IsSideRailDrawerOpen);
    }

    [Fact]
    public void OpenSideRail_TogglesTheDrawerAndTracksOnlyOpening()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = harness.Create();

        viewModel.OpenSideRailCommand.Execute(null);
        Assert.True(viewModel.IsSideRailDrawerOpen);
        viewModel.OpenSideRailCommand.Execute(null);
        Assert.False(viewModel.IsSideRailDrawerOpen);

        Assert.Equal(["result=opened source=home"], harness.Events("dashboard.side_rail.opened"));
    }

    [Fact]
    public void CloseSideRail_ClosesTheDrawer()
    {
        DashboardPageViewModel viewModel = new DashboardPageHarness().Create();
        viewModel.OpenSideRailCommand.Execute(null);

        viewModel.CloseSideRailCommand.Execute(null);

        Assert.False(viewModel.IsSideRailDrawerOpen);
    }

    [Theory]
    [InlineData(1000, 477, 124)]
    [InlineData(701, 327, 124)]
    [InlineData(636, 295, 112)]
    [InlineData(600, 277, 104)]
    [InlineData(596, 275, 104)]
    [InlineData(595, 559, 124)]
    [InlineData(100, 240, 124)]
    public void CardWidths_FollowTheMainRailWidth(double mainRail, double repositoryCard, double quickActionCard)
    {
        DashboardPageViewModel viewModel = new DashboardPageHarness().Create();

        viewModel.SetDashboardCardWidths(mainRail);

        Assert.Equal(repositoryCard, viewModel.RepositoryCardWidth);
        Assert.Equal(quickActionCard, viewModel.QuickActionCardWidth);
    }
}
