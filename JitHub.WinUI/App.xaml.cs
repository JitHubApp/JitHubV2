using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.DependencyInjection;
using JitHub.Core.Helpers;
using JitHub.Core.Models.Theming;
using JitHub.Core.Services.Accounts;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.CodeViewer;
using JitHub.Core.Services.Commits;
using JitHub.Core.Services.Configuration;
using JitHub.Core.Services.Dashboard;
using JitHub.Core.Services.Dialogs;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Prefetch;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Services.Images;
using JitHub.Core.Services.Images.Caching;
using JitHub.Core.Services.Issues;
using JitHub.Core.Services.Lifecycle;
using JitHub.Core.Services.Localization;
using JitHub.Core.Services.Me;
using JitHub.Core.Services.Navigation;
using JitHub.Core.Services.Notifications;
using JitHub.Core.Services.Profile;
using JitHub.Core.Services.PullRequests;
using JitHub.Core.Services.Repositories;
using JitHub.Core.Services.Settings;
using JitHub.Core.Services.Stars;
using JitHub.Core.Services.Storage;
using JitHub.Core.Services.Telemetry;
using JitHub.Core.Services.Theming;
using JitHub.Core.Services.Threading;
using JitHub.Core.ViewModels.Authentication;
using JitHub.Core.ViewModels.CodeViewer;
using JitHub.Core.ViewModels.Dashboard;
using JitHub.Core.ViewModels.Gists;
using JitHub.Core.ViewModels.Notifications;
using JitHub.Core.ViewModels.Search;
using JitHub.Core.ViewModels.Settings;
using JitHub.Core.ViewModels.Stars;
using JitHub.Markdown.Images;
using JitHub.Markdown.Images.RemoteContent;
using JitHub.Markdown.Images.Repository;
using JitHub.Markdown.Lifetime;
using JitHub.Markdown.Links;
using JitHub.Markdown.Runtime;
using JitHub.Shared.Theming;
using JitHub.WinUI.Helpers;
using JitHub.WinUI.Models.Navigation;
using JitHub.WinUI.Services.Accounts;
using JitHub.WinUI.Services.Configuration;
using JitHub.WinUI.Services.Dialogs;
using JitHub.WinUI.Services.GitHub;
using JitHub.WinUI.Services.Markdown;
using JitHub.WinUI.Services.Navigation;
using JitHub.WinUI.Services.Notifications;
using JitHub.WinUI.Services.Settings;
using JitHub.WinUI.Services.Startup;
using JitHub.WinUI.Services.Telemetry;
using JitHub.WinUI.Services.Theming;
using JitHub.WinUI.Services.Threading;
using JitHub.WinUI.ViewModels;
using JitHub.WinUI.ViewModels.Commits;
using JitHub.WinUI.ViewModels.Issues;
using JitHub.WinUI.ViewModels.Me;
using JitHub.WinUI.ViewModels.Profile;
using JitHub.WinUI.ViewModels.PullRequests;
using JitHub.WinUI.ViewModels.Repositories;
using JitHub.WinUI.ViewModels.Shell;
using JitHub.WinUI.Views.Pages;
using JitHub.WinUI.Views.Pages.Design;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.Windows.AppLifecycle;
using Windows.Storage;

namespace JitHub.WinUI;

public partial class App : Application
{
    internal const int DiagnosticsCloseProbeBurstCount = 64;
    internal const string DiagnosticsCloseProbeBurstName = "diagnostics.close.probe.burst";
    internal const string DiagnosticsCloseProbeMarkerName = "diagnostics.close.probe.marker";
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly ApplicationActivationGate _activationGate = new();
    private string? _storedTheme;
    private string _storedPalette = ThemePaletteIds.JitHub;
    private bool _isStoredPaletteApplied;
    private bool _runtimeMergedDictionariesLoaded;
    private MainWindow? _mainWindow;
    private IServiceProvider? _services;
    private bool _startupTelemetryTracked;
    private Task? _startupSessionRestoreMonitorTask;
    private bool _accountRemovalRecoveryIncomplete;
    private AuthLifecycleAutomationContext? _authLifecycleAutomation;
    private readonly StartupLaunchExperience _launchExperience;

    internal App(StartupLaunchExperience launchExperience)
    {
        _launchExperience = launchExperience;
        Program.LogStartupPhase("app.constructor-enter");
        HandledFailureReporter.Configure(LogHandledException, LogHandledFailure);
        UnhandledException += App_UnhandledException;
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        AppDomain.CurrentDomain.ProcessExit += CurrentDomain_ProcessExit;
        TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
        InitializeComponent();
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        ThemeService initialThemeService = new(new SettingService());
        _storedTheme = initialThemeService.GetTheme();
        _storedPalette = initialThemeService.GetPalette();
        ApplyStoredTheme();
        Program.LogStartupPhase("app.constructor-exit");
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        // Startup is centralized in Program.Main so all activation kinds share one path.
    }

    internal void HandleActivation(AppActivationArguments activationArguments)
    {
        Program.LogStartupPhase($"activation.received:thread-access={_dispatcherQueue.HasThreadAccess}");

        if (_dispatcherQueue.HasThreadAccess && _isStoredPaletteApplied)
        {
            QueueActivation(activationArguments);
            return;
        }

        // Application.Resources is not projected safely until Application.Start's
        // initialization callback returns. The first queued turn applies the selected
        // palette before MainWindow resolves any theme resources.
        if (!_dispatcherQueue.TryEnqueue(
                DispatcherQueuePriority.High,
                () => QueueActivation(activationArguments)))
        {
            LogActivationError(new InvalidOperationException("The activation dispatcher is unavailable."));
        }
    }

    private void QueueActivation(AppActivationArguments activationArguments)
    {
        try
        {
            _ = GetOrCreateMainWindow();
            _services ??= BuildServices();
            _ = GetService<IApplicationTaskCoordinator>().RunAsync(
                token => _activationGate.RunAsync(
                    HandleActivationAsync,
                    token),
                new ApplicationTaskOptions("app.activation"));
        }
        catch (Exception exception)
        {
            LogActivationError(exception);
            try
            {
                GetOrCreateMainWindow().ShowActivationError(FormatActivationError(exception));
            }
            catch (Exception recoveryException)
            {
                LogActivationError(new AggregateException(
                    "Activation could not be queued or displayed.",
                    exception,
                    recoveryException));
            }
        }
    }

    private async Task HandleActivationAsync(CancellationToken cancellationToken)
    {
        Program.LogStartupPhase("activation.async-enter");
        try
        {
            await ActivateCoreAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Program.LogStartupPhase("activation.async-canceled");
        }
        catch (Exception ex)
        {
            LogActivationError(ex);
            try
            {
                MainWindow mainWindow = GetOrCreateMainWindow();
                mainWindow.ShowActivationError(FormatActivationError(ex));
            }
            catch (Exception recoveryException)
            {
                LogActivationError(new AggregateException(
                    "Activation failed before the main window could be created.",
                    ex,
                    recoveryException));
            }

            throw;
        }
    }

    private async Task ActivateCoreAsync(CancellationToken cancellationToken)
    {
        MainWindow mainWindow = GetOrCreateMainWindow();
        Program.LogStartupPhase("activation.core.window-ready");
        _services ??= BuildServices();
        Program.LogStartupPhase("activation.core.services-ready");
        await ResumePendingAccountRemovalAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (!_startupTelemetryTracked)
        {
            Program.LogStartupPhase("activation.core.telemetry-start");
            GetService<ITelemetryService>().TrackEvent("app.started");
            _startupTelemetryTracked = true;
            Program.LogStartupPhase("activation.core.telemetry-ready");
        }

        InitializeNavigationTargets();
        Program.LogStartupPhase("activation.core.navigation-targets-ready");
        mainWindow.ProcessActivation();
        Program.LogStartupPhase("activation.core.window-activated");

        if (_accountRemovalRecoveryIncomplete)
        {
            GetService<NavigationService>().Unauthorized();
            mainWindow.ShowActivationError(
                "Local account-data removal is incomplete. JitHub will retry it the next time the app starts.");
            return;
        }

        if (TryHandleLaunchPageOverride())
        {
            Program.LogStartupPhase("activation.core.launch-override-complete");
            return;
        }

        StartStartupSessionRestoreIfNeeded();
        NavigateStartupPage();
    }

    private IServiceProvider BuildServices()
    {
        var services = new ServiceCollection();
        services.AddSingleton(Program.CurrentLaunchOptions);
        services.AddSingleton(new NavigationService(_mainWindow!.ContentFrameHost));
        services.AddSingleton<IUnauthorizedNavigator>(
            static provider => provider.GetRequiredService<NavigationService>());
        services.AddSingleton<DialogPresentationCoordinator>();
        services.AddSingleton<ModalService>();
        services.AddSingleton<INotificationService, NotificationService>();
        services.AddSingleton<IAppStoragePathProvider, AppStoragePathProvider>();
        services.AddSingleton<ILocalDiagnosticsStore, LocalDiagnosticsStore>();
        services.AddSingleton<IStoreTelemetrySink>(static _ => StoreEngagementTelemetrySinkFactory.Create());
        services.AddSingleton<ITelemetryService, TelemetryService>();
        services.AddSingleton<IAccountWorkQuiescence, AccountWorkQuiescence>();
        services.AddSingleton<IApplicationTaskCoordinator, ApplicationTaskCoordinator>();
        services.AddSingleton<IAdaptivePrefetchPolicy, AdaptivePrefetchPolicy>();
        services.AddSingleton<IAccountDataRemovalJournal, AccountDataRemovalJournal>();
        services.AddSingleton<IGitHubCacheStore, SqliteGitHubCacheStore>();
        services.AddSingleton<IGitHubImageCacheStore, GitHubImageCacheStore>();
        services.AddSingleton<IGitHubImageService, GitHubImageService>();
        services.AddSingleton<IMarkdownRemoteImagePolicy, MarkdownRemoteImagePolicy>();
        services.AddSingleton<IGitHubRequestQueue, GitHubRequestQueue>();
        RegisterAuthBoundaries(services);
        services.AddSingleton<IGitHubGraphQlTransport, GitHubGraphQlTransport>();
        services.AddSingleton<IGitHubGraphQlQueryService, GitHubGraphQlQueryService>();
        services.AddSingleton<IGitHubQueryService, GitHubQueryService>();
        services.AddSingleton<IGitHubRepositoryQueryService, GitHubRepositoryQueryService>();
        services.AddSingleton<IGitHubRepositoryIndexService, GitHubRepositoryIndexService>();
        services.AddSingleton<IRepositoryForkOwnershipStore, RepositoryForkOwnershipStore>();
        services.AddSingleton<IGitHubPilotQueryService, GitHubPilotQueryService>();
        services.AddSingleton<IGitHubRepositorySearchQueryService, GitHubRepositorySearchQueryService>();
        services.AddSingleton<IGitHubDashboardQueryService, GitHubDashboardQueryService>();
        services.AddSingleton<IGitHubNotificationQueryService, GitHubNotificationQueryService>();
        services.AddSingleton<IGistMutationJournal, GistMutationJournal>();
        services.AddSingleton<IGitHubGistQueryService, GitHubGistQueryService>();
        services.AddSingleton<NotificationInboxState>();
        services.AddSingleton<IGitHubMeQueryService, GitHubMeQueryService>();
        services.AddSingleton<IGitHubPullRequestQueryService, GitHubPullRequestQueryService>();
        services.AddSingleton<IGitHubIssueQueryService, GitHubIssueQueryService>();
        services.AddSingleton<IGitHubCommitQueryService, GitHubCommitQueryService>();
        services.AddSingleton<JitHub.Core.Services.CodeViewer.IGitHubRepoCodeQueryService, JitHub.Core.Services.CodeViewer.GitHubRepoCodeQueryService>();
        services.AddSingleton<IGitHubProfileQueryService, GitHubProfileQueryService>();
        services.AddSingleton<IStarLibraryStore, SqliteStarLibraryStore>();
        services.AddSingleton<IStarLibraryRecoveryStore, StarLibraryRecoveryStore>();
        services.AddSingleton<IGitHubStarQueryService, GitHubStarQueryService>();
        services.AddSingleton<IGitHubStarLibraryService, GitHubStarLibraryService>();
        services.AddSingleton<IIssueNavigationCache, IssueNavigationCache>();
        services.AddSingleton<IPullRequestNavigationCache, PullRequestNavigationCache>();
        services.AddSingleton<ICommitNavigationCache, CommitNavigationCache>();
        services.AddSingleton<IDashboardWidgetLayoutService, DashboardWidgetLayoutService>();
        services.AddSingleton<ISettingsDiagnosticsService, SettingsDiagnosticsService>();
        services.AddSingleton<ISettingsSourceNavigationService, SettingsSourceNavigationService>();
        services.AddSingleton(static provider =>
        {
            IGitHubClientService client = provider.GetRequiredService<IGitHubClientService>();
            return new GitHubMarkdownImageResolver(
                new GitHubMarkdownContentClient(client),
                client as IGitHubRepositoryImageClient,
                provider.GetRequiredService<IGitHubImageService>(),
                provider.GetRequiredService<IMarkdownRemoteImagePolicy>(),
                HandledFailureReporter.Report);
        });
        services.AddSingleton<IGitHubMarkdownImageResolverProvider>(
            static provider => provider.GetRequiredService<GitHubMarkdownImageResolver>());
        services.AddSingleton<IGitHubService>(static provider => new GitHubService(
            provider.GetRequiredService<IGitHubClientService>(),
            provider.GetRequiredService<GitHubMarkdownImageResolver>()));
        services.AddSingleton<IGitHubAccessTokenSink>(
            static provider => provider.GetRequiredService<IGitHubService>());
        RegisterMarkdownHostBoundaries(services);
        services.AddSingleton<IAuthService>(provider =>
        {
            AuthService authService = ActivatorUtilities.CreateInstance<AuthService>(provider);
            authService.AuthenticationCleared += MarkdownRuntime.ResetPerformanceSession;
            return authService;
        });
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<ISettingsPreferencesService, SettingsPreferencesService>();
        services.AddSingleton<LocalizationService>();
        services.AddSingleton<IRepoFileCacheService, RepoFileCacheService>();
        services.AddSingleton<ICacheRegistry, CacheRegistry>();
        services.AddSingleton<IAccountDataRemovalCoordinator, AccountDataRemovalCoordinator>();
        services.AddSingleton<ILanguageIdResolver, LanguageIdResolver>();
        services.AddSingleton<IFilePreviewResolver, FilePreviewResolver>();
        services.AddSingleton<JitHub.Core.Services.CodeViewer.IRepoTreeService, JitHub.Core.Services.CodeViewer.RepoTreeService>();
        services.AddSingleton<RepoCodeNavigationPreparationCache>();
        services.AddSingleton<RepositoryRoutePrefetchCoordinator>();
        services.AddSingleton<GlobalViewModel>();
        services.AddSingleton<IDashboardNavigator, ShellDashboardNavigator>();
        services.AddTransient<DashboardPageViewModel>();
        services.AddTransient<LoginPageViewModel>();
        services.AddTransient<ProfilePageViewModel>();
        services.AddTransient<RepoSearchResultPageViewModel>();
        services.AddTransient<RepoIssuePageViewModel>();
        services.AddTransient<RepoPullRequestPageViewModel>();
        services.AddTransient<RepoManagePageViewModel>();
        services.AddTransient<RepoCommitsPageViewModel>();
        services.AddTransient<SettingsPageViewModel>();
        services.AddTransient<MyIssuesPageViewModel>();
        services.AddTransient<MyPullRequestsPageViewModel>();
        services.AddSingleton<StarLibrarySessionState>();
        services.AddSingleton<IStarLibraryNavigator, ShellStarLibraryNavigator>();
        services.AddTransient<IUiThreadDispatcher>(static _ => DispatcherQueueUiThreadDispatcher.ForCurrentThread());
        services.AddTransient<StarLibraryPageViewModel>();
        services.AddTransient<GistsPageViewModel>();
        services.AddTransient(static provider => new NotificationsPageViewModel(
            provider.GetRequiredService<IGitHubNotificationQueryService>(),
            provider.GetRequiredService<IAuthService>(),
            provider.GetRequiredService<IAccountService>(),
            provider.GetRequiredService<ITelemetryService>(),
            provider.GetRequiredService<NotificationInboxState>(),
            provider.GetRequiredService<ShellPageViewModel>().OpenNotification,
            provider.GetRequiredService<IApplicationTaskCoordinator>(),
            provider.GetRequiredService<ShellPageViewModel>().PrefetchNotificationAsync));
        services.AddSingleton<ShellPageViewModel>();
        services.AddTransient<RepoCodePageViewModel>();

        IServiceProvider serviceProvider = services.BuildServiceProvider();
        serviceProvider.GetRequiredService<IApplicationTaskCoordinator>().TaskFailed += (_, failure) =>
            RecordBackgroundTaskFailure(serviceProvider, failure);
        Ioc.Default.ConfigureServices(serviceProvider);
        return serviceProvider;
    }

    private void RegisterMarkdownHostBoundaries(ServiceCollection services)
    {
        services.AddSingleton<IMarkdownRouteNavigator>(static provider => new ShellMarkdownRouteNavigator(provider));
    }

    private void RegisterAuthBoundaries(ServiceCollection services)
    {
        _authLifecycleAutomation = AuthLifecycleAutomationContext.TryCreate(Program.CurrentLaunchOptions);
        if (_authLifecycleAutomation is null)
        {
            services.AddSingleton<IGitHubRestTransport, GitHubRestTransport>();
            services.AddSingleton<IGitHubClientService, GitHubClientService>();
            services.AddSingleton<ISettingService, SettingService>();
            services.AddSingleton<IAppConfig, AppConfig>();
            services.AddSingleton<IAccountService, AccountService>();
            services.AddSingleton<ICredentialVaultBackend, WindowsCredentialVaultBackend>();
            services.AddSingleton<IAuthCredentialStore, AuthCredentialStore>();
            services.AddSingleton<IGitHubDeviceFlowClient, GitHubDeviceFlowClient>();
            services.AddSingleton<IDeviceAuthorizationPrompt,
                JitHub.WinUI.Views.Dialogs.GitHubDeviceAuthorizationPrompt>();
            services.AddSingleton<IExternalUriLauncher>(
                IsLoginLaunchFailurePreview()
                    ? new LoginLaunchFailureExternalUriLauncher()
                    : new WindowsExternalUriLauncher());
            return;
        }

        ISettingService settings = new SettingService();
        IAppConfig appConfig = new AppConfig();
        IAccountService account = new AccountService(settings);
        ICredentialVaultBackend credentialBackend = new FileCredentialVaultBackend(_authLifecycleAutomation.CredentialPath);
        IAuthCredentialStore credentials = new AuthCredentialStore(credentialBackend, appConfig);
        _authLifecycleAutomation.Seed(settings, account, credentials);

        services.AddSingleton(settings);
        services.AddSingleton(appConfig);
        services.AddSingleton(account);
        services.AddSingleton(credentialBackend);
        services.AddSingleton(credentials);
        services.AddSingleton(_authLifecycleAutomation.CreateUriLauncher());
        services.AddSingleton<IGitHubDeviceFlowClient>(_authLifecycleAutomation.CreateDeviceFlowClient());
        services.AddSingleton<IDeviceAuthorizationPrompt,
            JitHub.WinUI.Views.Dialogs.GitHubDeviceAuthorizationPrompt>();
        services.AddSingleton<IGitHubClientService>(new GitHubClientService(
            new System.Net.Http.HttpClient(_authLifecycleAutomation.CreateHttpMessageHandler())));
        services.AddSingleton<IGitHubRestTransport>(new GitHubRestTransport(
            new System.Net.Http.HttpClient(_authLifecycleAutomation.CreateHttpMessageHandler())));
    }

    private async Task ResumePendingAccountRemovalAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<AccountDataRemovalResult> results = await GetService<IAccountDataRemovalCoordinator>()
            .ResumePendingAsync(cancellationToken)
            .ConfigureAwait(true);
        _accountRemovalRecoveryIncomplete = results.Any(static result => !result.IsComplete);
    }

    private void InitializeNavigationTargets()
    {
        NavigationService navigationService = GetService<NavigationService>();
        navigationService.RootHomePage ??= typeof(ShellPage);
        navigationService.ShellHomePage ??= typeof(DashboardPage);
        navigationService.UnauthorizedPage ??= typeof(LoginPage);
    }

    private void NavigateStartupPage()
    {
        if (TryHandleLaunchPageOverride())
        {
            return;
        }

        if (_mainWindow?.ContentFrameHost.Content is not null)
        {
            return;
        }

        IAuthService authService = GetService<IAuthService>();
        IAccountService accountService = GetService<IAccountService>();
        NavigationService navigationService = GetService<NavigationService>();
        long persistedUserId = accountService.GetUser();

        if (authService.Authenticated ||
            (authService.RecoveryState == AuthSessionRecoveryState.None &&
             authService.CheckAuth(persistedUserId)))
        {
            navigationService.GoHome();
        }
        else
        {
            navigationService.Unauthorized();
        }
    }

    private void StartStartupSessionRestoreIfNeeded()
    {
        if (Program.CurrentLaunchOptions.HasPageOverride)
        {
            return;
        }

        if (_mainWindow?.ContentFrameHost.Content is not null)
        {
            return;
        }

        Task initializeTask = GetService<IAuthService>().InitializeAsync();
        if (initializeTask.IsCompletedSuccessfully)
        {
            ShowAuthRecoveryState(GetService<IAuthService>());
            return;
        }

        if (_startupSessionRestoreMonitorTask is not null &&
            !_startupSessionRestoreMonitorTask.IsCompleted)
        {
            return;
        }

        _startupSessionRestoreMonitorTask = ObserveStartupSessionRestoreAsync(initializeTask);
    }

    private async Task ObserveStartupSessionRestoreAsync(Task initializeTask)
    {
        try
        {
            await initializeTask;
        }
        catch (Exception ex)
        {
            LogActivationError(ex);
            string message = FormatActivationError(ex);
            if (_dispatcherQueue.HasThreadAccess)
            {
                GetOrCreateMainWindow().ShowActivationError(message);
            }
            else
            {
                _ = _dispatcherQueue.TryEnqueue(() => GetOrCreateMainWindow().ShowActivationError(message));
            }

            return;
        }

        if (_dispatcherQueue.HasThreadAccess)
        {
            ReconcileStartupNavigationAfterSessionRestore();
        }
        else
        {
            _ = _dispatcherQueue.TryEnqueue(ReconcileStartupNavigationAfterSessionRestore);
        }
    }

    private void ReconcileStartupNavigationAfterSessionRestore()
    {
        if (Program.CurrentLaunchOptions.HasPageOverride)
        {
            return;
        }

        IAuthService authService = GetService<IAuthService>();

        if (_mainWindow?.ContentFrameHost.Content is null)
        {
            NavigateStartupPage();
        }
        else if (!authService.Authenticated && _mainWindow?.ContentFrameHost.Content is not LoginPage)
        {
            GetService<NavigationService>().Unauthorized();
        }

        ShowAuthRecoveryState(authService);
    }

    private void ShowAuthRecoveryState(IAuthService authService)
    {
        switch (authService.RecoveryState)
        {
            case AuthSessionRecoveryState.Expired:
                _mainWindow?.ShowStatus("Your GitHub session expired. Sign in again to continue.");
                break;
            case AuthSessionRecoveryState.Offline:
                _mainWindow?.ShowStatus("GitHub is unavailable. JitHub will retry your saved session automatically.");
                break;
            case AuthSessionRecoveryState.ServiceUnavailable:
                _mainWindow?.ShowStatus("GitHub is temporarily unavailable. JitHub will retry your saved session.");
                break;
        }
    }

    private void ApplyStoredTheme()
    {
        string? themeOverride = Program.CurrentLaunchOptions.Theme;
        if (!string.IsNullOrWhiteSpace(themeOverride))
        {
            RequestedTheme = themeOverride.Equals("dark", StringComparison.OrdinalIgnoreCase)
                ? ApplicationTheme.Dark
                : themeOverride.Equals("light", StringComparison.OrdinalIgnoreCase)
                    ? ApplicationTheme.Light
                    : RequestedTheme;
            return;
        }

        if (!string.IsNullOrWhiteSpace(_storedTheme) &&
            !string.Equals(_storedTheme, ThemeConst.System, StringComparison.Ordinal))
        {
            RequestedTheme = ThemeService.GetApplicationThemeStatic(_storedTheme);
        }
    }

    private void ApplyStoredPalette()
    {
        string paletteId = GetConfiguredPalette();
        if (ThemePaletteRuntime.TryApply(Resources, paletteId, out Exception? error))
        {
            _storedPalette = paletteId;
            return;
        }

        _storedPalette = ThemePaletteIds.JitHub;
        if (error is not null)
        {
            LogHandledException(error, "theme-palette-startup");
        }

        if (!ThemePaletteRuntime.TryApply(Resources, ThemePaletteIds.JitHub, out Exception? fallbackError) &&
            fallbackError is not null)
        {
            LogHandledException(fallbackError, "theme-palette-startup-fallback");
        }
    }

    private void LoadRuntimeMergedDictionaries()
    {
        AddRuntimeMergedDictionary("ms-appx:///Styles/TabViewTheme.xaml");
        AddRuntimeMergedDictionary("ms-appx:///Styles/TabView.xaml");
    }

    private void AddRuntimeMergedDictionary(string source)
    {
        if (Resources.MergedDictionaries.Any(dictionary =>
                string.Equals(dictionary.Source?.OriginalString, source, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri(source, UriKind.Absolute)
        });
    }

    private MainWindow GetOrCreateMainWindow()
    {
        if (_mainWindow is null)
        {
            EnsureStoredPaletteApplied();
            Program.LogStartupPhase("window.construct-enter");
            try
            {
                _mainWindow = new MainWindow(_launchExperience);
            }
            catch (Exception exception)
            {
                _launchExperience.Complete();
                Program.LogStartupPhase($"window.construct-failed:{exception.GetType().FullName}:0x{exception.HResult:X8}");
                LogActivationError(exception);
                throw;
            }
            Program.LogStartupPhase("window.construct-exit");
            EnsureRuntimeMergedDictionariesLoaded();
            Program.LogStartupPhase("window.resources-ready");
            _mainWindow.ConfigureTheme(GetConfiguredTheme());
            Program.LogStartupPhase("window.theme-ready");
        }

        return _mainWindow;
    }

    private void EnsureStoredPaletteApplied()
    {
        if (_isStoredPaletteApplied)
        {
            return;
        }

        ApplyStoredPalette();
        _isStoredPaletteApplied = true;
        Program.LogStartupPhase($"application.palette-ready:{_storedPalette}");
    }

    internal void ApplyTheme(string? theme)
    {
        string normalizedTheme = NormalizeTheme(theme);
        _storedTheme = normalizedTheme;
        if (_services is not null)
        {
            GetService<IThemeService>().SetTheme(normalizedTheme);
        }

        if (_mainWindow is not null)
        {
            _mainWindow.ConfigureTheme(normalizedTheme);
        }
    }

    internal bool TryApplyPalette(string? paletteId)
    {
        string normalizedPalette = ThemePaletteCatalog.Normalize(paletteId);
        string previousPalette = ThemePaletteCatalog.Normalize(_storedPalette);
        if (!ThemePaletteRuntime.TryApply(Resources, normalizedPalette, out Exception? applyError))
        {
            if (applyError is not null)
            {
                LogHandledException(applyError, "theme-palette-apply");
            }

            return false;
        }

        try
        {
            if (_services is not null)
            {
                GetService<IThemeService>().SetPalette(normalizedPalette);
            }
            else
            {
                new ThemeService(new SettingService()).SetPalette(normalizedPalette);
            }

            _storedPalette = normalizedPalette;
            _mainWindow?.RefreshThemePalette();
            return true;
        }
        catch (Exception exception)
        {
            LogHandledException(exception, "theme-palette-persist");
            _ = ThemePaletteRuntime.TryApply(Resources, previousPalette, out Exception? rollbackError);
            if (rollbackError is not null)
            {
                LogHandledException(rollbackError, "theme-palette-rollback");
            }

            _mainWindow?.RefreshThemePalette();
            return false;
        }
    }

    private void EnsureRuntimeMergedDictionariesLoaded()
    {
        if (_runtimeMergedDictionariesLoaded)
        {
            return;
        }

        LoadRuntimeMergedDictionaries();
        _runtimeMergedDictionariesLoaded = true;
    }

    internal T GetService<T>()
        where T : notnull
    {
        if (_services is null)
        {
            throw new InvalidOperationException("Services have not been initialized.");
        }

        return _services.GetRequiredService<T>();
    }

    internal MainWindow CurrentMainWindow => GetOrCreateMainWindow();

    /// <summary>
    /// Gets the app-scoped ledger of Markdown renderers that borrow the shared
    /// Markdown providers. It outlives the service provider so the window close
    /// path can drain every renderer before those providers shut down.
    /// </summary>
    internal MarkdownRendererLifetimeRegistry MarkdownRenderers { get; } = new();

    /// <summary>
    /// Gets the Markdown engine, syntax highlighter, SVG worker and preparation
    /// session shared by every Markdown surface. Like <see cref="MarkdownRenderers"/>
    /// it outlives the service provider; the window close path shuts it down after
    /// every renderer has drained.
    /// </summary>
    internal JitHubMarkdownRuntime MarkdownRuntime { get; } = new();

    /// <summary>Gets the best-effort Windows runtime event helper shared by Markdown hosts.</summary>
    internal RuntimeEventSubscription MarkdownRuntimeEvents { get; } = new(HandledFailureReporter.Report);

    private static string FormatActivationError(Exception ex)
    {
        return UserFacingError.For(ex, UserFacingErrorKind.Activation, "activation");
    }

    private static void LogActivationError(Exception ex)
    {
        try
        {
            string logPath = Path.Combine(GetLogDirectoryPath(), "activation-error.log");
            string entry =
                $"[{DateTimeOffset.Now:O}]{Environment.NewLine}{ex}{Environment.NewLine}{new string('-', 80)}{Environment.NewLine}";
            File.AppendAllText(logPath, entry);
        }
        catch
        {
        }
    }

    private bool TryHandleLaunchPageOverride()
    {
        if (!Program.CurrentLaunchOptions.HasPageOverride)
        {
            return false;
        }

        if (string.Equals(Program.CurrentLaunchOptions.Page, "design-lab", StringComparison.OrdinalIgnoreCase))
        {
            bool hasAutomationRoots = AppDataPathPolicy.TryGetAutomationRoots(out _, out _);
            if (!DeveloperRoutePolicy.CanOpenDesignLab(
                    GetService<GlobalViewModel>().DevMode,
                    hasAutomationRoots))
            {
                return false;
            }
        }

        if (Program.CurrentLaunchOptions.IsPublicPreviewOverride)
        {
            GetService<IGitHubService>().SetAccessToken(GitHubClientService.PublicAccessToken);
            if (string.Equals(Program.CurrentLaunchOptions.Page, "profile", StringComparison.OrdinalIgnoreCase))
            {
                GetOrCreateMainWindow().ContentFrameHost.Navigate(
                    typeof(ProfilePage),
                    new UserProfilePageArgs("JitHubApp", Source: "preview"),
                    new SuppressNavigationTransitionInfo());
                return true;
            }

            GetOrCreateMainWindow().ContentFrameHost.Navigate(
                typeof(ShellPage),
                Program.CurrentLaunchOptions.Page,
                new SuppressNavigationTransitionInfo());
            return true;
        }

        Type? targetPage = Program.CurrentLaunchOptions.Page?.ToLowerInvariant() switch
        {
            "login" => typeof(LoginPage),
            "shell" => typeof(ShellPage),
            "profile" => typeof(ProfilePage),
            "settings" => typeof(SettingsPage),
            "design-lab" => typeof(DesignLabPage),
            _ => null
        };

        if (targetPage is null)
        {
            return false;
        }

        object? parameter = targetPage == typeof(ProfilePage)
            ? new UserProfilePageArgs("JitHubApp", Source: "preview")
            : targetPage == typeof(DesignLabPage) || targetPage == typeof(ShellPage)
                ? Program.CurrentLaunchOptions.Scenario
                : null;

        GetOrCreateMainWindow().ContentFrameHost.Navigate(targetPage, parameter, new SuppressNavigationTransitionInfo());
        return true;
    }

    private void App_UnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        LogUnhandledException(e.Exception, "xaml-unhandled");
        TrackExceptionTelemetry("app.exception.unhandled", e.Exception, "xaml-unhandled");
    }

    private void CurrentDomain_UnhandledException(object sender, System.UnhandledExceptionEventArgs e)
    {
        Exception? exception = e.ExceptionObject as Exception;
        LogUnhandledException(exception, "appdomain-unhandled");
        TrackExceptionTelemetry("app.exception.unhandled", exception, "appdomain-unhandled");
    }

    private static bool IsLoginLaunchFailurePreview() =>
        AppDataPathPolicy.TryGetAutomationRoots(out _, out _) &&
        string.Equals(Program.CurrentLaunchOptions.Page, "login", StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Program.CurrentLaunchOptions.Scenario, "login-launch-failure", StringComparison.OrdinalIgnoreCase);

    private void CurrentDomain_ProcessExit(object? sender, EventArgs e)
    {
        try
        {
            _ = ShutdownBackgroundTasksAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
            _ = ShutdownDiagnosticsAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
        }
        catch (Exception exception)
        {
            LogUnhandledException(exception, "diagnostics-shutdown");
        }

        MarkdownRuntime.ShutdownForProcessExit();
    }

    internal Task<DiagnosticsShutdownResult> ShutdownDiagnosticsAsync(
        TimeSpan timeout,
        CancellationToken cancellationToken = default) =>
        DiagnosticsShutdownCoordinator.DrainAsync(
            _services?.GetService<ILocalDiagnosticsStore>(),
            timeout,
            result => LogUnhandledException(
                new InvalidOperationException(result.Detail ?? result.Status.ToString()),
                "diagnostics-shutdown"),
            cancellationToken);

    internal async Task<ApplicationTaskShutdownResult> ShutdownBackgroundTasksAsync(
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        IApplicationTaskCoordinator? coordinator = _services?.GetService<IApplicationTaskCoordinator>();
        if (coordinator is null)
        {
            return new ApplicationTaskShutdownResult(true, 0);
        }

        ApplicationTaskShutdownResult result = await coordinator
            .ShutdownAsync(timeout, cancellationToken)
            .ConfigureAwait(true);
        if (!result.Completed)
        {
            RecordBackgroundTaskFailure(
                _services,
                new ApplicationTaskFailure(
                    "shutdown",
                    AccountPartition: null,
                    new TimeoutException($"{result.PendingTaskCount} background task(s) did not stop before shutdown.")));
        }

        return result;
    }

    private static void RecordBackgroundTaskFailure(
        IServiceProvider? services,
        ApplicationTaskFailure failure)
    {
        try
        {
            ISettingService? settings = services?.GetService<ISettingService>();
            if (settings is not null &&
                settings.Contains(SettingsKeys.DiagnosticsEnabled) &&
                !settings.Get<bool>(SettingsKeys.DiagnosticsEnabled))
            {
                return;
            }

            IReadOnlyDictionary<string, string?> properties = new Dictionary<string, string?>
            {
                ["feature"] = failure.Name,
                ["error_kind"] = failure.Exception.GetBaseException().GetType().Name,
                ["phase"] = "background"
            };
            services?.GetService<ITelemetryService>()?.TrackEvent(
                "app.background_task.failed",
                properties);
        }
        catch
        {
            // Diagnostics must never destabilize app shutdown or background refresh.
        }
    }

    internal void QueueDiagnosticsCloseProbeIfRequested()
    {
        if (!string.Equals(
                Program.CurrentLaunchOptions.Scenario,
                "diagnostics-close-probe",
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        ILocalDiagnosticsStore diagnostics = GetService<ILocalDiagnosticsStore>();
        int accepted = 0;
        for (int sequence = 0; sequence < DiagnosticsCloseProbeBurstCount; sequence++)
        {
            if (diagnostics.TryAppend(new LocalDiagnosticEvent(
                    DateTimeOffset.UtcNow,
                    "event",
                    DiagnosticsCloseProbeBurstName,
                    new Dictionary<string, string>
                    {
                        ["sequence"] = sequence.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ["total"] = DiagnosticsCloseProbeBurstCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    })))
            {
                accepted++;
            }
        }

        bool markerAccepted = diagnostics.TryAppend(new LocalDiagnosticEvent(
            DateTimeOffset.UtcNow,
            "event",
            DiagnosticsCloseProbeMarkerName,
            new Dictionary<string, string>
            {
                ["sequence"] = DiagnosticsCloseProbeBurstCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["accepted"] = accepted.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["total"] = DiagnosticsCloseProbeBurstCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
            }));

        if (accepted != DiagnosticsCloseProbeBurstCount || !markerAccepted)
        {
            LogUnhandledException(
                new InvalidOperationException(
                    $"The diagnostics close probe accepted {accepted}/{DiagnosticsCloseProbeBurstCount} burst events; marker accepted: {markerAccepted}."),
                "diagnostics-close-probe");
        }
    }

    private void TaskScheduler_UnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        LogUnhandledException(e.Exception, "task-unobserved");
        TrackExceptionTelemetry("app.exception.unhandled", e.Exception, "task-unobserved");
    }

    private static void LogUnhandledException(Exception? exception, string category)
    {
        try
        {
            string logPath = Path.Combine(GetLogDirectoryPath(), $"{category}.log");
            string entry =
                $"[{DateTimeOffset.Now:O}]{Environment.NewLine}{exception}{Environment.NewLine}{new string('-', 80)}{Environment.NewLine}";
            File.AppendAllText(logPath, entry);
        }
        catch
        {
        }
    }

    internal static void LogHandledException(Exception exception, string category)
    {
        LogUnhandledException(exception, category);
        TrackExceptionTelemetry("app.exception.handled", exception, category);
    }

    internal static void LogHandledFailure(string detail, string category)
    {
        LogUnhandledException(new InvalidOperationException(detail), category);
        TrackExceptionTelemetry("app.exception.handled", exception: null, category);
    }

    private static void TrackExceptionTelemetry(string eventName, Exception? exception, string category)
    {
        try
        {
            if (Current is not App app || app._services is null)
            {
                return;
            }

            app._services.GetService<ITelemetryService>()?.TrackEvent(
                eventName,
                new Dictionary<string, string?>
                {
                    ["error_kind"] = exception?.GetBaseException().GetType().Name
                        ?? TelemetryTaxonomy.ErrorKinds.Unexpected,
                    ["feature"] = TelemetryTaxonomy.FeatureForExceptionCategory(category)
                });
        }
        catch
        {
            // Fault reporting must remain outside the product failure boundary.
        }
    }

    private static string GetLogDirectoryPath()
    {
        string baseDirectory;
        if (AppDataPathPolicy.TryGetAutomationRoots(out string automationLocalFolder, out _))
        {
            baseDirectory = automationLocalFolder;
        }
        else
        {
            try
            {
                baseDirectory = ApplicationData.Current.LocalFolder.Path;
            }
            catch
            {
                baseDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "JitHub");
            }
        }

        string logDirectory = Path.Combine(baseDirectory, "logs");
        Directory.CreateDirectory(logDirectory);
        return logDirectory;
    }

    private string GetConfiguredTheme()
    {
        if (!string.IsNullOrWhiteSpace(Program.CurrentLaunchOptions.Theme))
        {
            return NormalizeTheme(Program.CurrentLaunchOptions.Theme);
        }

        return NormalizeTheme(_storedTheme);
    }

    private string GetConfiguredPalette()
    {
        string? launchPalette = Program.CurrentLaunchOptions.Palette;
        return string.IsNullOrWhiteSpace(launchPalette)
            ? ThemePaletteCatalog.Normalize(_storedPalette)
            : ThemePaletteCatalog.Normalize(launchPalette);
    }

    private static string NormalizeTheme(string? theme)
    {
        if (string.IsNullOrWhiteSpace(theme))
        {
            return ThemeConst.System;
        }

        if (string.Equals(theme, ThemeConst.Dark, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(theme, "dark", StringComparison.OrdinalIgnoreCase))
        {
            return ThemeConst.Dark;
        }

        if (string.Equals(theme, ThemeConst.Light, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase))
        {
            return ThemeConst.Light;
        }

        return ThemeConst.System;
    }

}

