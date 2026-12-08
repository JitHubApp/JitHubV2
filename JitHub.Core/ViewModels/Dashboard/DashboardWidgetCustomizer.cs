using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using JitHub.Core.Services.Dashboard;

namespace JitHub.Core.ViewModels.Dashboard;

/// <summary>
/// The customize dialog's staged layout: one row per widget that can be shown or
/// hidden, moved, and switched between the main and side rails.
/// </summary>
internal sealed class DashboardWidgetCustomizer
{
    private const string MainRail = "main";
    private const string SideRail = "side";

    private readonly IDashboardWidgetLayoutService _layouts;
    private readonly DashboardPageTelemetry _telemetry;

    public DashboardWidgetCustomizer(IDashboardWidgetLayoutService layouts, DashboardPageTelemetry telemetry)
    {
        _layouts = layouts;
        _telemetry = telemetry;
    }

    public ObservableCollection<DashboardWidgetCustomizeItem> Items { get; } = [];

    /// <summary>Stages the default layout in place of the rows shown now.</summary>
    public void StageDefault() => Stage(_layouts.CreateDefault());

    /// <summary>
    /// Replaces the rows with one per widget in <paramref name="layout"/>: main rail,
    /// then side rail, then hidden, each widget once.
    /// </summary>
    public void Stage(DashboardWidgetLayout layout)
    {
        Items.Clear();
        HashSet<string> hidden = new(layout.HiddenWidgetIds, StringComparer.Ordinal);

        foreach (string id in layout.MainWidgetIds.Concat(layout.SideWidgetIds).Concat(layout.HiddenWidgetIds))
        {
            if (Items.Any(item => string.Equals(item.Id, id, StringComparison.Ordinal)))
            {
                continue;
            }

            Items.Add(CreateItem(
                id,
                layout.SideWidgetIds.Contains(id) ? SideRail : MainRail,
                !hidden.Contains(id)));
        }
    }

    /// <summary>The staged rows as a normalized layout, in their current order.</summary>
    public DashboardWidgetLayout CreateLayout()
    {
        List<string> main = [];
        List<string> side = [];
        List<string> hidden = [];

        foreach (DashboardWidgetCustomizeItem item in Items)
        {
            if (!item.IsVisible)
            {
                hidden.Add(item.Id);
                continue;
            }

            if (string.Equals(item.Rail, SideRail, StringComparison.Ordinal))
            {
                side.Add(item.Id);
            }
            else
            {
                main.Add(item.Id);
            }
        }

        return _layouts.Normalize(new DashboardWidgetLayout(1, main, side, hidden));
    }

    private DashboardWidgetCustomizeItem CreateItem(string id, string rail, bool isVisible)
    {
        DashboardWidgetCustomizeItem item = new()
        {
            Id = id,
            Title = DashboardWidgetCatalog.Title(id),
            Glyph = DashboardWidgetCatalog.Glyph(id),
            Rail = rail,
            IsVisible = isVisible
        };
        item.ToggleVisibilityCommand = new RelayCommand(() =>
        {
            item.IsVisible = !item.IsVisible;
            _telemetry.TrackWidgetToggled(item.Id, item.IsVisible);
        });
        item.MoveUpCommand = new RelayCommand(() => Move(item, -1));
        item.MoveDownCommand = new RelayCommand(() => Move(item, 1));
        item.ToggleRailCommand = new RelayCommand(() => item.Rail = string.Equals(item.Rail, SideRail, StringComparison.Ordinal) ? MainRail : SideRail);
        return item;
    }

    /// <summary>Moves a row by <paramref name="delta"/>, stopping at either end.</summary>
    private void Move(DashboardWidgetCustomizeItem item, int delta)
    {
        int index = Items.IndexOf(item);
        if (index < 0)
        {
            return;
        }

        int target = Math.Clamp(index + delta, 0, Items.Count - 1);
        if (target == index)
        {
            return;
        }

        Items.Move(index, target);
    }
}
