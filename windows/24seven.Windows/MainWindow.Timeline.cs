using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace TwentyFourSeven.Windows;

public partial class MainWindow
{
    private const double HourHeight = 48;
    private const double DayHeight = 24 * HourHeight;
    private const double MinuteHeight = HourHeight / 60;

    private sealed record TimedRow(AgendaRow Row, double From, double To, int Lane);

    private void BuildDayTimeline(DateTime day)
    {
        PeriodGrid.Columns = WeekdayGrid.Columns = 1;
        PeriodGrid.Rows = 1;
        PeriodGrid.MinHeight = 0;
        var filter = (AgendaFilter.SelectedItem as CalendarOption)?.Id ?? Guid.Empty;
        var rows = agendaRows.Where(r => (filter == Guid.Empty || r.CalendarId == filter) && OnDay(r.Source, day)).ToList();
        var header = new StackPanel();
        var allDayLabel = new TextBlock { Text = "Dia inteiro", Margin = new Thickness(2, 0, 0, 3), FontWeight = FontWeights.SemiBold };
        allDayLabel.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        header.Children.Add(allDayLabel);
        foreach (var row in rows.Where(r => r.Source.AllDay))
        {
            var button = TimelineEvent(row, false);
            button.Margin = new Thickness(2, 1, 2, 2);
            button.MinHeight = 28;
            header.Children.Add(button);
        }
        if (!rows.Any(r => r.Source.AllDay))
        {
            var empty = new TextBlock { Text = "Sem eventos de dia inteiro", Margin = new Thickness(2, 0, 0, 4), FontSize = 11 };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "FaintBrush");
            header.Children.Add(empty);
        }

        // All-day items stay above the hourly grid; the agenda table remains available below.
        var stack = new StackPanel();
        stack.Children.Add(header);
        var timeline = new Grid { Height = DayHeight, ClipToBounds = true, Margin = new Thickness(0, 6, 0, 0) };
        timeline.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
        timeline.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int hour = 0; hour < 24; hour++)
        {
            timeline.RowDefinitions.Add(new RowDefinition { Height = new GridLength(HourHeight) });
            var label = new TextBlock
            {
                Text = day.AddHours(hour).ToString(BrandTheme.Use24HourClock ? "HH:mm" : "h tt", Pt),
                FontSize = 11, Margin = new Thickness(0, 2, 7, 0), HorizontalAlignment = HorizontalAlignment.Right
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            Grid.SetRow(label, hour);
            timeline.Children.Add(label);
            var line = new Border { BorderThickness = new Thickness(0, 1, 0, 0), IsHitTestVisible = false };
            line.SetResourceReference(Border.BorderBrushProperty, "HairlineBrush");
            line.SetResourceReference(Border.BackgroundProperty, hour % 2 == 0 ? "Surface2Brush" : "SurfaceBrush");
            Grid.SetRow(line, hour);
            Grid.SetColumn(line, 1);
            timeline.Children.Add(line);
        }

        var intervals = rows.Where(r => !r.Source.AllDay).Select(row =>
        {
            var start = AgendaDates.Display(row.Source.Start, false);
            var end = AgendaDates.Display(row.Source.End ?? row.Source.Start, false);
            double from = Math.Clamp((start - day).TotalMinutes, 0, 1439);
            double to = Math.Clamp((end - day).TotalMinutes, from, 1440);
            // Keep short/zero-duration events visible and use the visual length in lane allocation.
            to = Math.Min(1440, Math.Max(to, from + 24));
            return (Row: row, From: from, To: to);
        }).OrderBy(r => r.From).ThenBy(r => r.To).ToList();

        var laneEnds = new List<double>();
        var placed = new List<TimedRow>();
        foreach (var interval in intervals)
        {
            int lane = laneEnds.FindIndex(end => end <= interval.From);
            if (lane < 0) { lane = laneEnds.Count; laneEnds.Add(interval.To); }
            else laneEnds[lane] = interval.To;
            placed.Add(new TimedRow(interval.Row, interval.From, interval.To, lane));
        }
        var overlay = new Grid { ClipToBounds = true };
        for (int i = 0; i < Math.Max(1, laneEnds.Count); i++)
            overlay.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetRowSpan(overlay, 24);
        Grid.SetColumn(overlay, 1);
        timeline.Children.Add(overlay);
        foreach (var item in placed)
        {
            var button = TimelineEvent(item.Row, true);
            button.VerticalAlignment = VerticalAlignment.Top;
            button.Margin = new Thickness(2, item.From * MinuteHeight + 1, 2, 0);
            button.MinHeight = 0;
            button.Height = Math.Max(1, Math.Min(DayHeight - item.From * MinuteHeight - 1, (item.To - item.From) * MinuteHeight - 2));
            Grid.SetColumn(button, item.Lane);
            overlay.Children.Add(button);
        }

        if (day == DateTime.Today)
        {
            var now = new Border { Height = 2, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, Math.Min(DayHeight - 2, DateTime.Now.TimeOfDay.TotalMinutes * MinuteHeight), 0, 0),
                IsHitTestVisible = false };
            now.SetResourceReference(Border.BackgroundProperty, "HighlightBrush");
            Grid.SetColumn(now, 1);
            Grid.SetRowSpan(now, 24);
            timeline.Children.Add(now);
        }
        stack.Children.Add(timeline);
        PeriodGrid.Children.Add(stack);
    }

    private Button TimelineEvent(AgendaRow row, bool timed)
    {
        var categoryId = row.Source.CategoryId ?? agendaCalendars.FirstOrDefault(c => c.Id == row.CalendarId)?.DefaultCategoryId;
        var color = categoryId is Guid id && desktopCategories.TryGetValue(id, out var category) ? category.Color : null;
        var button = new Button { Padding = new Thickness(3, 0, 3, 0), BorderThickness = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center,
            FontSize = 11, FontWeight = FontWeights.Normal, ClipToBounds = true };
        button.SetResourceReference(BackgroundProperty, "Surface3Brush");
        var dock = new DockPanel();
        var stripe = new Border { Width = 4, Background = BrandTheme.CategoryBrush(color), Margin = new Thickness(0, 0, 5, 0), CornerRadius = new CornerRadius(2) };
        DockPanel.SetDock(stripe, Dock.Left);
        dock.Children.Add(stripe);
        var prefix = timed ? AgendaDates.Display(row.Source.Start, false).ToString(BrandTheme.Use24HourClock ? "HH:mm" : "h:mm tt", Pt) + "  " : "";
        dock.Children.Add(new TextBlock { Text = prefix + row.Title, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        button.Content = dock;
        button.ToolTip = row.When + "\n" + row.Title + "\n" + row.Calendar;
        button.Click += (_, _) => { Appointments.SelectedItem = row; Appointments.ScrollIntoView(row); Appointments.Focus(); };
        return button;
    }
}
