using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using BCU.Wpf.Services;
using UninstallTools;
using UninstallTools.Lists;

namespace BCU.Wpf;

public partial class FilterWindow : Window
{
    private readonly ObservableCollection<RuleRow> _rows = new();
    public UninstallList Result { get; private set; }

    public FilterWindow(UninstallList current = null)
    {
        InitializeComponent();
        Title = AppLocalization.Text("FilterTitle");
        IntroText.Text = AppLocalization.Text("FilterIntro");
        RemoveButton.Content = AppLocalization.Text("FilterRemove");
        CancelButton.Content = AppLocalization.Text("FilterCancel");
        ApplyButton.Content = AppLocalization.Text("FilterApply");
        var headers = new[] { AppLocalization.Text("FilterGroup"), AppLocalization.Text("FilterField"), AppLocalization.Text("FilterComparison"),
            AppLocalization.Text("FilterValue"), AppLocalization.Text("FilterInvert"), AppLocalization.Text("FilterExclude"), AppLocalization.Text("FilterEnabled") };
        for (var i = 0; i < headers.Length; i++) RuleGrid.Columns[i].Header = headers[i];
        var targets = new[] { new TargetChoice("", AppLocalization.Text("FilterAllFields")) }
            .Concat(ComparisonTargetInfo.ComparisonTargets.Select(x => new TargetChoice(x.Id, x.DisplayName))).ToArray();
        ((DataGridComboBoxColumn)RuleGrid.Columns[1]).ItemsSource = targets;
        ((DataGridComboBoxColumn)RuleGrid.Columns[2]).ItemsSource = Enum.GetValues<ComparisonMethod>();
        RuleGrid.ItemsSource = _rows;
        if (current?.Filters == null) return;
        var group = 0;
        foreach (var filter in current.Filters)
        {
            group++;
            foreach (var condition in filter.ComparisonEntries)
                _rows.Add(new RuleRow { Group = group, Target = condition.TargetPropertyId, Method = condition.ComparisonMethod,
                    Text = condition.FilterText, Invert = condition.InvertResults, Exclude = filter.Exclude,
                    Enabled = current.Enabled && filter.Enabled && condition.Enabled });
        }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        foreach (var row in RuleGrid.SelectedItems.OfType<RuleRow>().ToArray()) _rows.Remove(row);
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        RuleGrid.CommitEdit(DataGridEditingUnit.Cell, true);
        if (!RuleGrid.CommitEdit(DataGridEditingUnit.Row, true)) return;
        try
        {
            if (_rows.Any(x => x.Group < 1 || string.IsNullOrWhiteSpace(x.Text)))
                throw new ArgumentException(AppLocalization.Text("FilterMissingValue"));
            var groups = _rows.GroupBy(x => x.Group).ToArray();
            if (groups.Any(g => g.Select(x => x.Exclude).Distinct().Count() > 1))
                throw new ArgumentException(AppLocalization.Text("FilterMixedExclude"));
            var filters = groups.Select(g => new Filter("Group " + g.Key, g.First().Exclude,
                g.Select(x => new FilterCondition(x.Text, x.Method, x.Target)
                { InvertResults = x.Invert, Enabled = x.Enabled }).ToArray()));
            var list = new UninstallList(filters);
            _ = ApplicationListService.CreateMatcher(list); // Validate regular expressions before applying.
            Result = list;
            DialogResult = true;
        }
        catch (Exception error) when (error is ArgumentException or System.IO.InvalidDataException)
        {
            MessageBox.Show(this, error.Message, AppLocalization.Text("FilterInvalid"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public sealed class RuleRow
    {
        public int Group { get; set; } = 1;
        public string Target { get; set; } = nameof(ApplicationUninstallerEntry.DisplayName);
        public ComparisonMethod Method { get; set; } = ComparisonMethod.Contains;
        public string Text { get; set; } = string.Empty;
        public bool Invert { get; set; }
        public bool Exclude { get; set; }
        public bool Enabled { get; set; } = true;
    }

    public sealed record TargetChoice(string Id, string Name);
}
