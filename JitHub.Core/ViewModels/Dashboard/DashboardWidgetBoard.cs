using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using JitHub.Core.Services.Dashboard;
using JitHub.Core.Services.Telemetry;

namespace JitHub.Core.ViewModels.Dashboard;

/// <summary>The saved widget layout and the widgets Home shows for it, in each rail.</summary>
internal sealed class DashboardWidgetBoard
{
    private readonly DashboardPageViewModel _dashboard;
    private readonly IDashboardWidgetLayoutService _layouts;
    private readonly IDashboardNavigator _navigator;
    private readonly DashboardPageTelemetry _telemetry;

    public DashboardWidgetBoard(
        DashboardPageViewModel dashboard,
        IDashboardWidgetLayoutService layouts,
        IDashboardNavigator navigator,
        DashboardPageTelemetry telemetry)
    {
        _dashboard = dashboard;
        _layouts = layouts;
        _navigator = navigator;
        _telemetry = telemetry;
        Layout = layouts.Load();
    }

    /// <summary>The layout in use, as saved and normalized.</summary>
    public DashboardWidgetLayout Layout { get; private set; }

    public ObservableCollection<DashboardWidgetViewItem> MainWidgets { get; } = [];

    public ObservableCollection<DashboardWidgetViewItem> SideWidgets { get; } = [];

    /// <summary>Saves <paramref name="staged"/>, then shows its normalized form.</summary>
    public void Save(DashboardWidgetLayout staged)
    {
        _layouts.Save(staged);
        Layout = _layouts.Normalize(staged);
        Rebuild();
    }

    /// <summary>Replaces both rails' widgets with new ones for <see cref="Layout"/>.</summary>
    public void Rebuild()
    {
        MainWidgets.Clear();
        SideWidgets.Clear();

        foreach (string id in Layout.MainWidgetIds)
        {
            MainWidgets.Add(CreateWidget(id));
        }

        foreach (string id in Layout.SideWidgetIds)
        {
            SideWidgets.Add(CreateWidget(id));
        }
    }

    private DashboardWidgetViewItem CreateWidget(string id)
    {
        return new DashboardWidgetViewItem
        {
            Id = id,
            Title = DashboardWidgetCatalog.Title(id),
            Subtitle = DashboardWidgetCatalog.Subtitle(id),
            Glyph = DashboardWidgetCatalog.Glyph(id),
            Height = DashboardWidgetCatalog.Height(id),
            Dashboard = _dashboard,
            ViewAllCommand = new RelayCommand(() => ViewAll(id))
        };
    }

    /// <summary>Opens the page behind a widget; only Notifications has one.</summary>
    private void ViewAll(string id)
    {
        string result = TelemetryTaxonomy.Results.Unavailable;
        try
        {
            switch (id)
            {
                case DashboardWidgetIds.Notifications:
                    result = TelemetryTaxonomy.NavigationResult(
                        _navigator.TryOpenNotificationsPage());
                    break;
            }
        }
        catch
        {
            result = TelemetryTaxonomy.Results.Error;
            throw;
        }
        finally
        {
            _telemetry.TrackViewAll(id, result);
        }
    }
}
