using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using BCU.Wpf.Services;
using UninstallTools;

namespace BCU.Wpf;

public partial class TreemapWindow : Window
{
    public ApplicationUninstallerEntry SelectedEntry { get; private set; }

    public TreemapWindow(IEnumerable<ApplicationUninstallerEntry> entries)
    {
        InitializeComponent();
        Title = AppLocalization.Text("TreemapTitle");
        IntroText.Text = AppLocalization.Text("TreemapIntro");
        CloseButton.Content = AppLocalization.Text("TreemapClose");
        SelectButton.Content = AppLocalization.Text("TreemapSelect");
        DetailText.Text = AppLocalization.Text("TreemapPrompt");
        var sized = entries.Where(x => x is not DemoApplicationEntry && x.EstimatedSize.GetKbSize() > 0)
            .OrderByDescending(x => x.EstimatedSize.GetKbSize()).ToArray();
        EntriesList.ItemsSource = sized;
        Map.SetEntries(sized);
        Map.EntrySelected += entry => EntriesList.SelectedItem = entry;
        if (sized.Length == 0) DetailText.Text = AppLocalization.Text("TreemapEmpty");
    }

    private void EntriesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        SelectedEntry = EntriesList.SelectedItem as ApplicationUninstallerEntry;
        SelectButton.IsEnabled = SelectedEntry != null;
        DetailText.Text = SelectedEntry == null ? AppLocalization.Text("TreemapPrompt") : $"{SelectedEntry.DisplayName} — {SelectedEntry.EstimatedSize}";
        Map.SelectedEntry = SelectedEntry;
    }

    private void Select_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedEntry != null) DialogResult = true;
    }

    private void EntriesList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SelectedEntry != null && ItemsControl.ContainerFromElement(EntriesList, e.OriginalSource as DependencyObject) is ListBoxItem)
            DialogResult = true;
    }
}

/// <summary>One drawing surface keeps thousands of rectangles out of the WPF visual tree.</summary>
public sealed class TreemapSurface : FrameworkElement
{
    private ApplicationUninstallerEntry[] _entries = Array.Empty<ApplicationUninstallerEntry>();
    private double[] _prefix = Array.Empty<double>();
    private readonly List<(Rect Rect, ApplicationUninstallerEntry Entry)> _hitAreas = new();
    private ApplicationUninstallerEntry _selected;
    public event Action<ApplicationUninstallerEntry> EntrySelected;

    public ApplicationUninstallerEntry SelectedEntry
    {
        get => _selected;
        set { _selected = value; InvalidateVisual(); }
    }

    public void SetEntries(ApplicationUninstallerEntry[] entries)
    {
        _entries = entries;
        _prefix = new double[entries.Length + 1];
        for (var i = 0; i < entries.Length; i++) _prefix[i + 1] = _prefix[i] + entries[i].EstimatedSize.GetKbSize();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        _hitAreas.Clear();
        if (_entries.Length == 0 || ActualWidth <= 0 || ActualHeight <= 0) return;
        DrawRange(dc, 0, _entries.Length, new Rect(0, 0, ActualWidth, ActualHeight));
    }

    private void DrawRange(DrawingContext dc, int start, int end, Rect area)
    {
        if (area.Width < 1 || area.Height < 1 || start >= end) return;
        if (end - start == 1)
        {
            var entry = _entries[start];
            var hash = StringComparer.OrdinalIgnoreCase.GetHashCode(entry.Publisher ?? entry.DisplayName ?? "");
            var hue = (uint)hash;
            var color = Color.FromRgb((byte)(65 + hue % 120), (byte)(85 + (hue >> 8) % 120), (byte)(105 + (hue >> 16) % 120));
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            dc.DrawRectangle(brush, new Pen(entry == _selected ? Brushes.White : Brushes.WhiteSmoke, entry == _selected ? 3 : 1), area);
            _hitAreas.Add((area, entry));
            if (area.Width < 70 || area.Height < 28) return;
            var text = new FormattedText(entry.DisplayName ?? "", CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip)
            { MaxTextWidth = Math.Max(1, area.Width - 8), MaxTextHeight = Math.Max(1, area.Height - 6), Trimming = TextTrimming.CharacterEllipsis };
            dc.PushClip(new RectangleGeometry(area));
            dc.DrawText(text, new Point(area.X + 4, area.Y + 3));
            dc.Pop();
            return;
        }
        var total = _prefix[end] - _prefix[start];
        var midpoint = _prefix[start] + total / 2;
        var split = Array.BinarySearch(_prefix, start + 1, end - start - 1, midpoint);
        if (split < 0) split = ~split;
        split = Math.Clamp(split, start + 1, end - 1);
        var ratio = (_prefix[split] - _prefix[start]) / total;
        if (area.Width >= area.Height)
        {
            var width = area.Width * ratio;
            DrawRange(dc, start, split, new Rect(area.X, area.Y, width, area.Height));
            DrawRange(dc, split, end, new Rect(area.X + width, area.Y, area.Width - width, area.Height));
        }
        else
        {
            var height = area.Height * ratio;
            DrawRange(dc, start, split, new Rect(area.X, area.Y, area.Width, height));
            DrawRange(dc, split, end, new Rect(area.X, area.Y + height, area.Width, area.Height - height));
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var entry = FindAt(e.GetPosition(this));
        ToolTip = entry == null ? null : $"{entry.DisplayName} — {entry.EstimatedSize}";
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var entry = FindAt(e.GetPosition(this));
        if (entry != null) EntrySelected?.Invoke(entry);
    }

    private ApplicationUninstallerEntry FindAt(Point point) =>
        _hitAreas.FirstOrDefault(x => x.Rect.Contains(point)).Entry;
}
