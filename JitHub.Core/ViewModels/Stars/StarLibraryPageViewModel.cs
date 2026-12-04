using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JitHub.Core.Helpers;
using JitHub.Core.Services.Accounts;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Lifecycle;
using JitHub.Core.Services.Stars;
using JitHub.Core.Services.Telemetry;
using JitHub.Core.Services.Threading;
using JitHub.Core.ViewModels.Collections;

namespace JitHub.Core.ViewModels.Stars;

/// <summary>
/// The Stars page. It holds what the page binds to and saves the page's choices;
/// loading and live updates are in <see cref="StarLibraryPageLoader"/>, and the
/// navigation lists are in <see cref="StarLibraryNavigationProjection"/>.
/// </summary>
/// <remarks>
/// This file is over 500 lines because it is the page's whole binding surface:
/// 39 public properties, 21 of them observable with 10 change hooks that the
/// toolkit requires on this class, and 22 public methods.
/// Moving more out would mean partial classes or new binding paths in the page.
/// </remarks>
[WinRT.GeneratedBindableCustomProperty]
public sealed partial class StarLibraryPageViewModel : ObservableObject, IDisposable, IStarLibraryPageProjection
{
    private static readonly TimeSpan SearchDebounce = TimeSpan.FromMilliseconds(180);
    private readonly IGitHubStarLibraryService _libraryService;
    private readonly IStarLibraryNavigator _navigator;
    private readonly StarLibrarySessionState _sessionState;
    private readonly StarLibraryAccountScope _account;
    private readonly StarLibraryPageWork _work;
    private readonly StarLibraryPageTelemetry _telemetry;
    private readonly StarLibraryNavigationProjection _navigation = new();
    private readonly StarLibraryPageLoader _loader;
    private bool _suppressQueryChanges;

    public StarLibraryPageViewModel(
        IAuthService authService,
        IAccountService accountService,
        IGitHubStarLibraryService libraryService,
        ITelemetryService telemetry,
        IStarLibraryNavigator navigator,
        StarLibrarySessionState sessionState,
        IApplicationTaskCoordinator taskCoordinator,
        IUiThreadDispatcher uiThread)
    {
        _libraryService = libraryService;
        _navigator = navigator;
        _sessionState = sessionState;
        _account = new StarLibraryAccountScope(authService, accountService);
        _work = new StarLibraryPageWork(taskCoordinator);
        _telemetry = new StarLibraryPageTelemetry(telemetry);
        _loader = new StarLibraryPageLoader(libraryService, _account, _work, _telemetry, uiThread, this);
        SortOptions = new ObservableCollection<StarSortOption>(StarLibraryText.CreateSortOptions());
        _suppressQueryChanges = true;
        SelectedSortOption = SortOptions.FirstOrDefault(option => option.Value == _sessionState.Sort) ?? SortOptions[0];
        SearchText = _sessionState.SearchText;
        SelectedLanguage = StarLibraryFilterOptions.NormalizeSessionDefault(_sessionState.Language, "All languages", StarLibraryText.AllLanguages);
        SelectedOwner = StarLibraryFilterOptions.NormalizeSessionDefault(_sessionState.Owner, "All owners", StarLibraryText.AllOwners);
        SelectedTopic = StarLibraryFilterOptions.NormalizeSessionDefault(_sessionState.Topic, "All topics", StarLibraryText.AllTopics);
        SelectedVisibility = StarLibraryFilterOptions.NormalizeOption(
            _sessionState.Visibility,
            VisibilityOptions,
            (string[])["All visibility", "Public", "Private"]);
        SelectedKind = StarLibraryFilterOptions.NormalizeOption(
            _sessionState.RepositoryKind,
            KindOptions,
            (string[])["All repositories", "Sources", "Forks"]);
        SelectedActivity = StarLibraryFilterOptions.NormalizeOption(
            _sessionState.Activity,
            ActivityOptions,
            (string[])["Active and archived", "Active", "Archived"]);
        SelectedCategoryState = StarLibraryFilterOptions.NormalizeOption(
            _sessionState.CategoryState,
            CategoryStateOptions,
            (string[])["Any category", "Categorized", "Uncategorized"]);
        _suppressQueryChanges = false;
        LanguageOptions.Add(StarLibraryText.AllLanguages);
        OwnerOptions.Add(StarLibraryText.AllOwners);
        TopicOptions.Add(StarLibraryText.AllTopics);
    }

    public KeyedObservableCollection<StarRepositoryViewItem, StarLibraryItem> Repositories { get; } = [];

    public ObservableCollection<StarNavigationItem> NavigationItems => _navigation.Items;

    public ObservableCollection<StarNavigationGroup> NavigationGroups => _navigation.Groups;

    public ObservableCollection<StarCategoryViewItem> CustomCategories => _navigation.Categories;

    public ObservableCollection<StarFilterChipViewItem> ActiveFilterChips { get; } = [];

    public ObservableCollection<string> LanguageOptions { get; } = [];

    public ObservableCollection<string> OwnerOptions { get; } = [];

    public ObservableCollection<string> TopicOptions { get; } = [];

    public ObservableCollection<StarSortOption> SortOptions { get; }

    public string[] VisibilityOptions { get; } = [StarLibraryText.AllVisibility, StarLibraryText.Public, StarLibraryText.Private];

    public string[] KindOptions { get; } = [StarLibraryText.AllRepositories, StarLibraryText.Sources, StarLibraryText.Forks];

    public string[] ActivityOptions { get; } = [StarLibraryText.ActiveAndArchived, StarLibraryText.Active, StarLibraryText.Archived];

    public string[] CategoryStateOptions { get; } = [StarLibraryText.AnyCategory, StarLibraryText.Categorized, StarLibraryText.Uncategorized];

    [ObservableProperty]
    public partial StarNavigationItem? SelectedNavigationItem { get; set; }

    [ObservableProperty]
    public partial StarSortOption SelectedSortOption { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SelectedLanguage { get; set; } = StarLibraryText.AllLanguages;

    [ObservableProperty]
    public partial string SelectedOwner { get; set; } = StarLibraryText.AllOwners;

    [ObservableProperty]
    public partial string SelectedTopic { get; set; } = StarLibraryText.AllTopics;

    [ObservableProperty]
    public partial string SelectedVisibility { get; set; } = StarLibraryText.AllVisibility;

    [ObservableProperty]
    public partial string SelectedKind { get; set; } = StarLibraryText.AllRepositories;

    [ObservableProperty]
    public partial string SelectedActivity { get; set; } = StarLibraryText.ActiveAndArchived;

    [ObservableProperty]
    public partial string SelectedCategoryState { get; set; } = StarLibraryText.AnyCategory;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsSyncing { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; } = true;

    [ObservableProperty]
    public partial bool HasMore { get; set; }

    [ObservableProperty]
    public partial bool HasSelection { get; set; }

    [ObservableProperty]
    public partial int SelectedCount { get; set; }

    [ObservableProperty]
    public partial string ResultCountText { get; set; } = StarLibraryText.Count(0, complete: true);

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EmptyTitle { get; set; } = StarLibraryText.NoStarsTitle;

    [ObservableProperty]
    public partial string EmptyMessage { get; set; } = StarLibraryText.NoStarsMessage;

    [ObservableProperty]
    public partial string SelectionText { get; set; } = string.Empty;

    public bool HasActiveFilters => ActiveFilterChips.Count > 0;

    public bool CanEditSelectedCategory => SelectedNavigationItem?.Category is not null;

    public string CurrentViewTitle => SelectedNavigationItem?.Title ?? StarLibraryText.AllStars;

    public IReadOnlyCollection<long> SelectedRepositoryIds => _sessionState.SelectedRepositoryIds;

    public double ListScrollOffset
    {
        get => _sessionState.ScrollOffset;
        set => _sessionState.ScrollOffset = Math.Max(0, value);
    }

    int IStarLibraryPageProjection.RowCount => Repositories.Count;

    private StarLibraryFilterSelection CurrentFilters => new(
        SelectedLanguage,
        SelectedOwner,
        SelectedTopic,
        SelectedVisibility,
        SelectedKind,
        SelectedActivity,
        SelectedCategoryState);

    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        _loader.InitializeAsync(cancellationToken);

    public void Dispose()
    {
        _loader.Dispose();
        _work.Dispose();
    }

    public void SaveSelection(IEnumerable<StarRepositoryViewItem> items)
    {
        _sessionState.SelectedRepositoryIds.Clear();
        foreach (long repositoryId in items.Select(static item => item.Repository.Id))
        {
            _sessionState.SelectedRepositoryIds.Add(repositoryId);
        }
    }

    public async Task LoadMoreAsync(CancellationToken cancellationToken = default)
    {
        if (!HasMore || IsLoading)
        {
            return;
        }

        StarLibraryPage page = await _libraryService.QueryAsync(
            CreateQuery(Repositories.Count, StarLibraryPageLoader.LocalPageSize),
            cancellationToken);
        HashSet<string> existing = Repositories.Select(static item => item.Key).ToHashSet(StringComparer.Ordinal);
        foreach (StarLibraryItem item in page.Items)
        {
            if (existing.Add(item.Key))
            {
                Repositories.Add(StarRepositoryViewItem.FromItem(item));
            }
        }

        HasMore = page.HasMore;
    }

    public void SetSelection(IReadOnlyList<StarRepositoryViewItem> selected)
    {
        SaveSelection(selected);
        SelectedCount = selected.Count;
        HasSelection = selected.Count > 0;
        SelectionText = StarLibraryText.Selection(selected.Count);
    }

    public void OpenRepository(StarRepositoryViewItem? item)
    {
        if (item is not null)
        {
            _navigator.OpenRepository(item.Repository);
            _telemetry.TrackAction("open_repository", "success");
        }
    }

    public Task PrefetchRepositoryAsync(StarRepositoryViewItem? item) =>
        item is null
            ? Task.CompletedTask
            : _navigator.PrefetchRepositoryCodeAsync(item.Repository, _work.Token);

    public Task PrefetchLikelyRepositoriesAsync(int count = 1) =>
        Task.WhenAll(Repositories
            .Take(Math.Max(0, count))
            .Select(item => _navigator.PrefetchRepositoryCodeAsync(item.Repository, _work.Token)));

    public void OpenOwner(StarRepositoryViewItem? item)
    {
        if (!string.IsNullOrWhiteSpace(item?.Owner))
        {
            _navigator.OpenUserProfile(item.Owner, "stars");
            _telemetry.TrackAction("open_owner", "success");
        }
    }

    public void CopyRepositoryLink(StarRepositoryViewItem? item)
    {
        if (string.IsNullOrWhiteSpace(item?.Repository.HtmlUrl))
        {
            return;
        }

        bool succeeded = PlatformHelper.CopyString(item.Repository.HtmlUrl);
        StatusText = succeeded ? StarLibraryText.LinkCopied : StarLibraryText.LinkCopyFailed;
        _telemetry.TrackAction(
            TelemetryTaxonomy.Actions.CopyLink,
            succeeded ? TelemetryTaxonomy.Results.Success : TelemetryTaxonomy.Results.Error);
    }

    public async Task<StarUndoState?> UnstarAsync(StarRepositoryViewItem? viewItem, CancellationToken cancellationToken = default)
    {
        if (viewItem is null)
        {
            return null;
        }

        IReadOnlyList<string> categoryIds = viewItem.Item.Categories.Select(static category => category.Id).ToArray();
        await _account.RefreshAsync(cancellationToken);
        await _libraryService.UnstarAsync(_account.AccessToken, _account.UserId, viewItem.Item, cancellationToken);
        await _loader.RefreshRowsAsync();
        StatusText = StarLibraryText.Unstarred(viewItem.FullName);
        return new StarUndoState(viewItem.Item, categoryIds);
    }

    public async Task UnstarManyAsync(IReadOnlyList<StarRepositoryViewItem> items, CancellationToken cancellationToken = default)
    {
        await _account.RefreshAsync(cancellationToken);
        foreach (StarRepositoryViewItem item in items)
        {
            await _libraryService.UnstarAsync(_account.AccessToken, _account.UserId, item.Item, cancellationToken);
        }

        await _loader.RefreshRowsAsync();
        StatusText = StarLibraryText.BulkUnstarred(items.Count);
    }

    public async Task UndoUnstarAsync(StarUndoState? undo, CancellationToken cancellationToken = default)
    {
        if (undo is null)
        {
            return;
        }

        await _account.RefreshAsync(cancellationToken);
        await _libraryService.RestoreStarAsync(_account.AccessToken, _account.UserId, undo.Item, undo.CategoryIds, cancellationToken);
        await _loader.RefreshRowsAsync();
        StatusText = StarLibraryText.Restored(undo.Item.Repository.FullName);
    }

    public async Task<StarCategory> CreateCategoryAsync(string name, string color, CancellationToken cancellationToken = default)
    {
        StarCategory category = await _libraryService.CreateCategoryAsync(_account.UserId, name, color, cancellationToken);
        await _loader.RefreshNavigationAsync();
        if (!SelectCategory(category.Id))
        {
            SelectedNavigationItem = _navigation.AppendCategory(category);
        }

        return category;
    }

    public bool SelectCategory(string categoryId)
    {
        StarNavigationItem? navigationItem = _navigation.FindCategory(categoryId);
        if (navigationItem is null)
        {
            return false;
        }

        SelectedNavigationItem = navigationItem;
        return true;
    }

    public async Task UpdateCategoryAsync(StarCategoryViewItem item, string name, string color, CancellationToken cancellationToken = default)
    {
        await _libraryService.UpdateCategoryAsync(_account.UserId, item.Id, name, color, cancellationToken);
        await _loader.RefreshNavigationAsync();
    }

    public async Task DeleteCategoryAsync(StarCategoryViewItem item, CancellationToken cancellationToken = default)
    {
        await _libraryService.DeleteCategoryAsync(_account.UserId, item.Id, cancellationToken);
        SelectedNavigationItem = _navigation.FindSmartList(StarSmartList.All);
        await _loader.RefreshNavigationAsync();
        await _loader.RefreshRowsAsync();
    }

    public async Task MoveCategoryAsync(StarCategoryViewItem item, int delta, CancellationToken cancellationToken = default)
    {
        int target = Math.Clamp(item.Position + delta, 0, Math.Max(0, CustomCategories.Count - 1));
        await _libraryService.ReorderCategoryAsync(_account.UserId, item.Id, target, cancellationToken);
        await _loader.RefreshNavigationAsync();
    }

    public async Task AddToCategoryAsync(string categoryId, IReadOnlyList<StarRepositoryViewItem> items, CancellationToken cancellationToken = default)
    {
        long[] ids = items.Select(static item => item.Repository.Id).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return;
        }

        await _libraryService.AddToCategoryAsync(_account.UserId, categoryId, ids, cancellationToken);
        await _loader.RefreshNavigationAsync();
        await _loader.RefreshRowsAsync();
        StatusText = ids.Length == 1 ? StarLibraryText.AddedToCategory : StarLibraryText.BulkAddedToCategory(ids.Length);
    }

    public async Task RemoveFromCurrentCategoryAsync(IReadOnlyList<StarRepositoryViewItem> items, CancellationToken cancellationToken = default)
    {
        string? categoryId = SelectedNavigationItem?.Category?.Id;
        if (string.IsNullOrWhiteSpace(categoryId))
        {
            return;
        }

        await _libraryService.RemoveFromCategoryAsync(_account.UserId, categoryId, items.Select(static item => item.Repository.Id).ToArray(), cancellationToken);
        await _loader.RefreshNavigationAsync();
        await _loader.RefreshRowsAsync();
    }

    public void ClearFilters()
    {
        _suppressQueryChanges = true;
        SelectedLanguage = StarLibraryText.AllLanguages;
        SelectedOwner = StarLibraryText.AllOwners;
        SelectedTopic = StarLibraryText.AllTopics;
        SelectedVisibility = StarLibraryText.AllVisibility;
        SelectedKind = StarLibraryText.AllRepositories;
        SelectedActivity = StarLibraryText.ActiveAndArchived;
        SelectedCategoryState = StarLibraryText.AnyCategory;
        _suppressQueryChanges = false;
        ScheduleQueryChange("clear");
    }

    public void RemoveFilter(string id)
    {
        _suppressQueryChanges = true;
        switch (id)
        {
            case "language": SelectedLanguage = StarLibraryText.AllLanguages; break;
            case "owner": SelectedOwner = StarLibraryText.AllOwners; break;
            case "topic": SelectedTopic = StarLibraryText.AllTopics; break;
            case "visibility": SelectedVisibility = StarLibraryText.AllVisibility; break;
            case "kind": SelectedKind = StarLibraryText.AllRepositories; break;
            case "activity": SelectedActivity = StarLibraryText.ActiveAndArchived; break;
            case "category": SelectedCategoryState = StarLibraryText.AnyCategory; break;
        }

        _suppressQueryChanges = false;
        ScheduleQueryChange(id);
    }

    StarLibraryQuery IStarLibraryPageProjection.CreateQuery(int offset, int limit) => CreateQuery(offset, limit);

    void IStarLibraryPageProjection.ApplyInitialPage(StarLibraryPage page)
    {
        Dictionary<StarSmartList, int> initialCounts = new()
        {
            [StarSmartList.All] = page.TotalCount,
            [StarSmartList.RecentlyStarred] = page.TotalCount
        };
        RebuildNavigation([], initialCounts);
        ApplyPage(page);
    }

    void IStarLibraryPageProjection.ApplyPage(StarLibraryPage page) => ApplyPage(page);

    void IStarLibraryPageProjection.ApplyNavigation(StarLibrarySnapshot snapshot)
    {
        bool wasSuppressingQueryChanges = _suppressQueryChanges;
        _suppressQueryChanges = true;
        try
        {
            RebuildNavigation(snapshot.Categories, snapshot.SmartListCounts);
            SelectedLanguage = StarLibraryFilterOptions.ReplaceOptions(LanguageOptions, StarLibraryText.AllLanguages, snapshot.Languages, SelectedLanguage);
            SelectedOwner = StarLibraryFilterOptions.ReplaceOptions(OwnerOptions, StarLibraryText.AllOwners, snapshot.Owners, SelectedOwner);
            SelectedTopic = StarLibraryFilterOptions.ReplaceOptions(TopicOptions, StarLibraryText.AllTopics, snapshot.Topics, SelectedTopic);
        }
        finally
        {
            _suppressQueryChanges = wasSuppressingQueryChanges;
        }
    }

    void IStarLibraryPageProjection.ApplySyncStatus(StarLibraryPage page)
    {
        IsSyncing = page.SyncState.IsSyncing;
        ResultCountText = StarLibraryText.Count(page.TotalCount, page.SyncState.IsComplete);
    }

    partial void OnSelectedNavigationItemChanged(StarNavigationItem? value)
    {
        if (value is not null)
        {
            _sessionState.SelectedNavigationId = value.Id;
        }

        OnPropertyChanged(nameof(CurrentViewTitle));
        OnPropertyChanged(nameof(CanEditSelectedCategory));
        if (!_suppressQueryChanges && value is not null)
        {
            ScheduleQueryChange("navigation");
        }
    }

    partial void OnSelectedSortOptionChanged(StarSortOption value)
    {
        if (value is not null)
        {
            _sessionState.Sort = value.Value;
        }

        if (!_suppressQueryChanges && value is not null)
        {
            ScheduleQueryChange("sort");
        }
    }

    partial void OnSearchTextChanged(string value)
    {
        _sessionState.SearchText = value ?? string.Empty;
        if (!_suppressQueryChanges)
        {
            ScheduleQueryChange("search", SearchDebounce, _work.RestartSearchDelay());
        }
    }

    partial void OnSelectedLanguageChanged(string value)
    {
        _sessionState.Language = value ?? StarLibraryText.AllLanguages;
        OnFilterChanged("language");
    }

    partial void OnSelectedOwnerChanged(string value)
    {
        _sessionState.Owner = value ?? StarLibraryText.AllOwners;
        OnFilterChanged("owner");
    }

    partial void OnSelectedTopicChanged(string value)
    {
        _sessionState.Topic = value ?? StarLibraryText.AllTopics;
        OnFilterChanged("topic");
    }

    partial void OnSelectedVisibilityChanged(string value)
    {
        _sessionState.Visibility = value ?? StarLibraryText.AllVisibility;
        OnFilterChanged("visibility");
    }

    partial void OnSelectedKindChanged(string value)
    {
        _sessionState.RepositoryKind = value ?? StarLibraryText.AllRepositories;
        OnFilterChanged("kind");
    }

    partial void OnSelectedActivityChanged(string value)
    {
        _sessionState.Activity = value ?? StarLibraryText.ActiveAndArchived;
        OnFilterChanged("activity");
    }

    partial void OnSelectedCategoryStateChanged(string value)
    {
        _sessionState.CategoryState = value ?? StarLibraryText.AnyCategory;
        OnFilterChanged("category");
    }

    private void OnFilterChanged(string filterType)
    {
        if (!_suppressQueryChanges)
        {
            ScheduleQueryChange(filterType);
        }
    }

    private void ScheduleQueryChange(
        string filterType,
        TimeSpan? delay = null,
        CancellationToken cancellationToken = default)
    {
        _loader.ScheduleAccountTask(
            "stars.page_query_projection",
            async taskToken =>
            {
                using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
                    taskToken,
                    cancellationToken);
                if (delay is TimeSpan debounce)
                {
                    await Task.Delay(debounce, linked.Token);
                }

                linked.Token.ThrowIfCancellationRequested();
                RebuildFilterChips();
                await _telemetry.TrackQueryChangeAsync(
                    filterType,
                    _sessionState.Sort,
                    () => _loader.RefreshRowsAsync(linked.Token));
            });
    }

    private void RebuildNavigation(
        IReadOnlyList<StarCategory> categories,
        IReadOnlyDictionary<StarSmartList, int> smartListCounts)
    {
        string? selectedId = SelectedNavigationItem?.Id ?? _sessionState.SelectedNavigationId;
        bool wasSuppressingQueryChanges = _suppressQueryChanges;
        _suppressQueryChanges = true;
        _navigation.Rebuild(categories, smartListCounts);
        SelectedNavigationItem = _navigation.Find(selectedId) ?? NavigationItems.FirstOrDefault();
        _suppressQueryChanges = wasSuppressingQueryChanges;
        OnPropertyChanged(nameof(CurrentViewTitle));
        OnPropertyChanged(nameof(CanEditSelectedCategory));
    }

    private void ApplyPage(StarLibraryPage page)
    {
        if (Repositories.Count == 0)
        {
            Repositories.ResetSnapshot(
                page.Items,
                static item => item.Key,
                StarRepositoryViewItem.FromItem);
        }
        else
        {
            Repositories.ApplySnapshot(
                page.Items,
                static item => item.Key,
                static item => item.Key,
                StarRepositoryViewItem.FromItem,
                static (existing, item) => existing.UpdateFrom(item));
        }

        HasMore = page.HasMore;
        IsEmpty = Repositories.Count == 0;
        IsSyncing = page.SyncState.IsSyncing;
        ResultCountText = StarLibraryText.Count(page.TotalCount, page.SyncState.IsComplete);
        (EmptyTitle, EmptyMessage) = StarLibraryText.EmptyState(
            hasQuery: !string.IsNullOrWhiteSpace(SearchText) || !CurrentFilters.ToFilter().IsEmpty,
            isCategory: SelectedNavigationItem?.Category is not null,
            isOffline: !string.IsNullOrWhiteSpace(page.SyncState.ErrorMessage));
    }

    private void RebuildFilterChips()
    {
        ActiveFilterChips.Clear();
        foreach ((string id, string value) in CurrentFilters.GetActiveFilters())
        {
            ActiveFilterChips.Add(new StarFilterChipViewItem(id, value, new RelayCommand(() => RemoveFilter(id))));
        }

        OnPropertyChanged(nameof(HasActiveFilters));
    }

    private StarLibraryQuery CreateQuery(int offset, int limit)
    {
        StarNavigationItem? selected = SelectedNavigationItem;
        StarLibrarySort sort = selected?.SmartList switch
        {
            StarSmartList.RecentlyActive => StarLibrarySort.RecentlyActive,
            StarSmartList.RecentlyStarred => StarLibrarySort.RecentlyStarred,
            _ => SelectedSortOption?.Value ?? StarLibrarySort.RecentlyStarred
        };
        return new StarLibraryQuery(
            _account.UserId,
            selected?.SmartList ?? StarSmartList.All,
            selected?.Category?.Id,
            SearchText ?? string.Empty,
            CurrentFilters.ToFilter(),
            sort,
            offset,
            limit);
    }
}
