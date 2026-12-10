using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Accounts;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.Telemetry;
using JitHub.Core.ViewModels.Collections;

namespace JitHub.Core.ViewModels.Gists;

/// <summary>
/// The Gists page. It holds what the page binds to and starts the page's work. Loading the
/// library is in <see cref="GistLibrarySynchronizer"/>, the visible rows are in
/// <see cref="GistVisibleRows"/>, the selected gist's files are in <see cref="GistDetailLoader"/>
/// and <see cref="GistFullFileLoader"/>, and changes are in <see cref="GistMutations"/>.
/// </summary>
public sealed partial class GistsPageViewModel : ObservableObject, IDisposable, IAsyncDisposable, IGistsPageProjection
{
    private readonly IGitHubGistQueryService _queryService;
    private readonly GistAccountSession _session;
    private readonly GistsPageTelemetry _telemetry;
    private readonly GistLibrary _library = new();
    private readonly GistSynchronizationGate _synchronizationGate = new();
    private readonly GistBackgroundWork _work = new();
    private readonly GistVisibleRows _rows;
    private readonly GistLibrarySynchronizer _synchronizer;
    private readonly GistDetailLoader _details;
    private readonly GistFullFileLoader _fullFile;
    private readonly GistMutations _mutations;
    private TaskCompletionSource? _initializationCompletion;
    private bool _initialized;
    private string? _activeAccountPartition;

    internal GistProjectionApplyStatistics LastProjectionApplyStatistics => _rows.LastApplyStatistics;

    internal string? ActiveAccountPartition => _activeAccountPartition;

    public GistsPageViewModel(
        IGitHubGistQueryService queryService,
        IAuthService authService,
        IAccountService accountService,
        ITelemetryService telemetry)
    {
        _queryService = queryService;
        _session = new GistAccountSession(authService, accountService);
        _telemetry = new GistsPageTelemetry(telemetry);
        _rows = new GistVisibleRows(_library, _work, this);
        _synchronizer = new GistLibrarySynchronizer(queryService, _session, _library, _rows, _synchronizationGate, _work, _telemetry, this);
        _details = new GistDetailLoader(queryService, _session, _library, _synchronizationGate, _work, _telemetry, this);
        _fullFile = new GistFullFileLoader(queryService, _session, _library, _synchronizationGate, _work, _telemetry, this);
        _mutations = new GistMutations(queryService, _session, _library, _rows, _synchronizer, _work, _telemetry, this);
        NewGistCommand = new RelayCommand(() => NewGistRequested?.Invoke(this, EventArgs.Empty));
        EditGistCommand = new RelayCommand(() => EditGistRequested?.Invoke(this, EventArgs.Empty), () => HasSelection && !IsMutating && !IsDetailLoading);
        DeleteGistCommand = new RelayCommand(() => DeleteGistRequested?.Invoke(this, EventArgs.Empty), () => HasSelection && !IsMutating);
        CopyLinkCommand = new RelayCommand(() => CopyRequested?.Invoke(this, EventArgs.Empty), () => HasSelection);
        ShareCommand = new RelayCommand(() => ShareRequested?.Invoke(this, EventArgs.Empty), () => HasSelection);
        CopyFileCommand = new RelayCommand(() => CopyFileRequested?.Invoke(this, EventArgs.Empty), () => CanExportSelectedFile);
        SaveFileCommand = new RelayCommand(() => SaveFileRequested?.Invoke(this, EventArgs.Empty), () => CanExportSelectedFile);
        LoadFullFileCommand = new AsyncRelayCommand(_fullFile.LoadAsync, () => CanLoadFullFile);
    }

    public event EventHandler? NewGistRequested;

    public event EventHandler? EditGistRequested;

    public event EventHandler? DeleteGistRequested;

    public event EventHandler? ShareRequested;

    public event EventHandler? CopyRequested;

    public event EventHandler? CopyFileRequested;

    public event EventHandler? SaveFileRequested;

    public event EventHandler? VisibleProjectionApplying;

    public event EventHandler? VisibleProjectionApplied;

    public KeyedObservableCollection<GistViewItem, GitHubGist> Gists { get; } = [];

    public KeyedObservableCollection<GistFileViewItem, GitHubGistFile> Files { get; } = [];

    public IRelayCommand NewGistCommand { get; }

    public IRelayCommand EditGistCommand { get; }

    public IRelayCommand DeleteGistCommand { get; }

    public IRelayCommand CopyLinkCommand { get; }

    public IRelayCommand ShareCommand { get; }

    public IRelayCommand CopyFileCommand { get; }

    public IRelayCommand SaveFileCommand { get; }

    public IAsyncRelayCommand LoadFullFileCommand { get; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial GistVisibilityFilter VisibilityFilter { get; set; }

    [ObservableProperty]
    public partial GistLibrarySort Sort { get; set; }

    [ObservableProperty]
    public partial GistViewItem? SelectedGistItem { get; set; }

    [ObservableProperty]
    public partial GistFileViewItem? SelectedFile { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingMore { get; set; }

    [ObservableProperty]
    public partial bool IsDetailLoading { get; set; }

    [ObservableProperty]
    public partial bool IsMutating { get; set; }

    [ObservableProperty]
    public partial bool IsFullFileLoading { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; } = true;

    [ObservableProperty]
    public partial bool IsErrorVisible { get; set; }

    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsDurabilityWarningVisible { get; set; }

    [ObservableProperty]
    public partial string DurabilityWarningMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasSelection { get; set; }

    public string SelectedTitle => SelectedGistItem?.Title ?? "Select a gist";

    public string SelectedDescription => string.IsNullOrWhiteSpace(SelectedGistItem?.Gist.Description)
        ? "No description"
        : SelectedGistItem.Gist.Description!;

    public string SelectedVisibilityText => SelectedGistItem?.VisibilityText ?? string.Empty;

    public string SelectedUpdatedText => SelectedGistItem?.UpdatedText ?? string.Empty;

    public string SelectedFileContent => SelectedFile?.ContentText ?? string.Empty;

    public string SelectedFileMeta => SelectedFile is null ? string.Empty : $"{SelectedFile.LanguageText}  {SelectedFile.SizeText}";

    public bool IsSelectedFileTruncated => SelectedFile?.IsTruncated == true;

    public string SelectedFileTruncationText => SelectedFile?.TruncationText ?? string.Empty;

    public bool IsSelectedFilePreviewCapped => SelectedFile?.IsPreviewCapped == true;

    public string SelectedFilePreviewStatus => SelectedFile?.PreviewStatus ?? string.Empty;

    public bool CanExportSelectedFile => SelectedFile?.File is { Truncated: false, Content: not null };

    public bool CanLoadFullFile => !IsFullFileLoading
        && SelectedFile?.File is { Truncated: true, RawUrl.Length: > 0 };

    bool IGistsPageProjection.IsInitialized => _initialized;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized)
        {
            return;
        }

        await _session.RefreshAsync(cancellationToken);
        if (!_session.TryGet(out string accessToken, out string userId))
        {
            if (_activeAccountPartition is not null)
            {
                ResetForAccountChange(accountPartition: null);
            }

            _initialized = true;
            ShowError(GistsPageText.SignInRequired);
            UpdateEmptyState();
            return;
        }

        string accountPartition = GitHubAccountPartition.Resolve(accessToken, userId);
        if (!string.Equals(_activeAccountPartition, accountPartition, StringComparison.Ordinal))
        {
            ResetForAccountChange(accountPartition);
        }

        _initialized = true;
        CancellationToken token = _work.StartLifetime(cancellationToken);
        _initializationCompletion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _telemetry.TrackOpened();
        IsLoading = Gists.Count == 0;
        try
        {
            await _synchronizer.LoadFirstRowsAsync(accessToken, userId, token);
        }
        finally
        {
            IsLoading = false;
            UpdateEmptyState();
            _initializationCompletion.TrySetResult();
        }
    }

    public void SetVisibilityFilter(GistVisibilityFilter filter)
    {
        if (VisibilityFilter == filter)
        {
            return;
        }

        VisibilityFilter = filter;
        _rows.Schedule();
        _telemetry.TrackFilterChanged("visibility");
    }

    public void SetSort(GistLibrarySort sort)
    {
        if (Sort == sort)
        {
            return;
        }

        Sort = sort;
        _rows.Schedule();
        _telemetry.TrackFilterChanged("sort");
    }

    public GistEditorSession CreateNewEditorSession() => GistEditorSession.CreateNew();

    public GistEditorSession? CreateEditEditorSession() => SelectedGistItem is null
        ? null
        : GistEditorSession.CreateForEdit(SelectedGistItem.Gist);

    public Task<bool> CreateGistAsync(GistEditorSession session, CancellationToken cancellationToken = default) =>
        _mutations.CreateAsync(session, cancellationToken);

    public Task<bool> UpdateSelectedGistAsync(GistEditorSession session, CancellationToken cancellationToken = default) =>
        _mutations.UpdateSelectedAsync(session, cancellationToken);

    public Task<bool> DeleteSelectedGistAsync(CancellationToken cancellationToken = default) =>
        _mutations.DeleteSelectedAsync(cancellationToken);

    public void ReportActionError(string message, string action)
    {
        ShowError(message);
        _telemetry.TrackAction(action, "error");
    }

    public void TrackShareSuccess() => _telemetry.TrackAction("share", "success");

    public void TrackCopySuccess() => _telemetry.TrackAction("copy_link", "success");

    public void TrackCopyFileSuccess() => _telemetry.TrackAction("copy_file", "success");

    public void TrackActionSuccess(string action) => _telemetry.TrackAction(action, "success");

    /// <summary>
    /// Cancels the page's work, waits for it to end, and lets the query service finish writing
    /// its cache. The page can initialize again afterwards.
    /// </summary>
    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        _initialized = false;
        _synchronizationGate.Invalidate();
        _work.CancelAll();
        await _work.WaitForIdleAsync(
            [_initializationCompletion?.Task, LoadFullFileCommand.ExecutionTask],
            cancellationToken);
        await _queryService.DrainBackgroundWorkAsync(cancellationToken);
        _work.DisposeSources();
        _initializationCompletion = null;
        IsLoading = false;
        IsLoadingMore = false;
        IsDetailLoading = false;
        IsFullFileLoading = false;
        IsMutating = false;
    }

    public void Dispose() => _work.CancelAll();

    public ValueTask DisposeAsync() => new(StopAsync());

    internal Task WaitForProjectionAsync(CancellationToken cancellationToken = default) =>
        _rows.WaitForScheduledAsync(cancellationToken);

    partial void OnSearchTextChanged(string value)
    {
        CancellationTokenSource source = _work.Replace(GistOperation.Search);
        _work.Track(ApplySearchAfterDelayAsync(source.Token), source);
    }

    partial void OnSelectedGistItemChanged(GistViewItem? value)
    {
        _fullFile.Cancel();
        HasSelection = value is not null;
        NotifySelectedGistProjectionChanged();
        NotifyCommandStateChanged();
        if (value is null)
        {
            Files.ApplySnapshot(
                Array.Empty<GitHubGistFile>(),
                static file => file.Filename,
                static item => item.StableKey,
                GistFileViewItem.Create,
                static (item, file) => item.ApplyFile(file));
            SelectedFile = null;
            return;
        }

        ApplySelectedDetail(value.Gist);
        _details.Start(value.StableKey);
    }

    partial void OnSelectedFileChanged(GistFileViewItem? value)
    {
        _fullFile.Cancel();
        OnPropertyChanged(nameof(SelectedFileContent));
        OnPropertyChanged(nameof(SelectedFileMeta));
        OnPropertyChanged(nameof(IsSelectedFileTruncated));
        OnPropertyChanged(nameof(SelectedFileTruncationText));
        OnPropertyChanged(nameof(IsSelectedFilePreviewCapped));
        OnPropertyChanged(nameof(SelectedFilePreviewStatus));
        OnPropertyChanged(nameof(CanExportSelectedFile));
        CopyFileCommand.NotifyCanExecuteChanged();
        SaveFileCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanLoadFullFile));
        LoadFullFileCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsMutatingChanged(bool value) => NotifyCommandStateChanged();

    partial void OnIsDetailLoadingChanged(bool value) => NotifyCommandStateChanged();

    partial void OnIsFullFileLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanLoadFullFile));
        LoadFullFileCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Applies the search once typing pauses.</summary>
    private async Task ApplySearchAfterDelayAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(140, cancellationToken);
            await _rows.ApplyAsync(cancellationToken: cancellationToken);
            _telemetry.TrackFilterChanged("search");
        }
        catch (OperationCanceledException)
        {
            // Another keystroke or stopping the page replaced this search.
        }
    }

    /// <summary>Clears everything shown for the previous account; null means signed out.</summary>
    private void ResetForAccountChange(string? accountPartition)
    {
        _activeAccountPartition = accountPartition is null
            ? null
            : GitHubAccountPartition.Require(accountPartition);
        _rows.Reset();
        _details.Invalidate();
        _fullFile.Invalidate();
        _synchronizationGate.Invalidate();
        _library.Clear();
        SelectedGistItem = null;
        SelectedFile = null;
        Gists.Clear();
        Files.Clear();
        _synchronizer.Reset();
        IsErrorVisible = false;
        ErrorMessage = string.Empty;
        IsDurabilityWarningVisible = false;
        DurabilityWarningMessage = string.Empty;
        IsEmpty = true;
    }

    private void ApplySelectedDetail(GitHubGist gist)
    {
        string? selectedFilename = SelectedFile?.StableKey;
        GitHubGistFile[] files = gist.Files.Values
            .OrderBy(static file => file.Filename, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        Files.ApplySnapshot(
            files,
            static file => file.Filename,
            static item => item.StableKey,
            GistFileViewItem.Create,
            static (item, file) => item.ApplyFile(file));
        SelectedFile = selectedFilename is null
            ? Files.FirstOrDefault()
            : Files.FirstOrDefault(file => string.Equals(file.StableKey, selectedFilename, StringComparison.Ordinal)) ?? Files.FirstOrDefault();
        NotifySelectedGistProjectionChanged();
    }

    private void NotifySelectedGistProjectionChanged()
    {
        OnPropertyChanged(nameof(SelectedTitle));
        OnPropertyChanged(nameof(SelectedDescription));
        OnPropertyChanged(nameof(SelectedVisibilityText));
        OnPropertyChanged(nameof(SelectedUpdatedText));
    }

    private void NotifyCommandStateChanged()
    {
        EditGistCommand.NotifyCanExecuteChanged();
        DeleteGistCommand.NotifyCanExecuteChanged();
        CopyLinkCommand.NotifyCanExecuteChanged();
        ShareCommand.NotifyCanExecuteChanged();
    }

    private void UpdateEmptyState() => IsEmpty = !IsLoading && Gists.Count == 0;

    private void ShowError(string message)
    {
        ErrorMessage = message;
        IsErrorVisible = true;
    }

    void IGistsPageProjection.ShowError(string message) => ShowError(message);

    void IGistsPageProjection.ClearError()
    {
        ErrorMessage = string.Empty;
        IsErrorVisible = false;
    }

    void IGistsPageProjection.ShowPostCommitWarning(bool isDurabilityDegraded, bool projectionFailed)
    {
        string? warning = GistsPageText.PostCommitWarning(isDurabilityDegraded, projectionFailed);
        if (warning is null)
        {
            IsDurabilityWarningVisible = false;
            DurabilityWarningMessage = string.Empty;
            return;
        }

        DurabilityWarningMessage = warning;
        IsDurabilityWarningVisible = true;
    }

    void IGistsPageProjection.UpdateEmptyState() => UpdateEmptyState();

    void IGistsPageProjection.ApplySelectedDetail(GitHubGist gist) => ApplySelectedDetail(gist);

    void IGistsPageProjection.NotifySelectedFileContentChanged()
    {
        OnPropertyChanged(nameof(SelectedFileContent));
        OnPropertyChanged(nameof(IsSelectedFileTruncated));
        OnPropertyChanged(nameof(SelectedFileTruncationText));
        OnPropertyChanged(nameof(IsSelectedFilePreviewCapped));
        OnPropertyChanged(nameof(SelectedFilePreviewStatus));
        OnPropertyChanged(nameof(CanExportSelectedFile));
        OnPropertyChanged(nameof(CanLoadFullFile));
        CopyFileCommand.NotifyCanExecuteChanged();
        SaveFileCommand.NotifyCanExecuteChanged();
        LoadFullFileCommand.NotifyCanExecuteChanged();
    }

    void IGistsPageProjection.BeginMutation()
    {
        _synchronizationGate.Invalidate();
        _work.Cancel(GistOperation.Synchronization);
        _work.Cancel(GistOperation.Detail);
        _work.Cancel(GistOperation.FullFile);
        _details.Invalidate();
        _fullFile.Invalidate();
    }

    void IGistsPageProjection.RaiseVisibleProjectionApplying() =>
        VisibleProjectionApplying?.Invoke(this, EventArgs.Empty);

    void IGistsPageProjection.RaiseVisibleProjectionApplied() =>
        VisibleProjectionApplied?.Invoke(this, EventArgs.Empty);
}
