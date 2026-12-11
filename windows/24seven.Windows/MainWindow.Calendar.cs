using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TwentyFourSeven.Windows;

public partial class MainWindow
{
    private Dictionary<Guid, DesktopCategory> desktopCategories = new();
    private bool updatingPeriod;
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-PT");
    private int RangeDays => AgendaRange.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out var n) ? n : 31;

    private DateTime WeekStart(DateTime date)
    {
        int first = BrandTheme.SundayFirst ? 0 : 1;
        return date.Date.AddDays(-((7 + (int)date.DayOfWeek - first) % 7));
    }

    private (DateTime Start, int Days) VisiblePeriod()
    {
        var date = (AgendaDate.SelectedDate ?? DateTime.Today).Date;
        return RangeDays switch
        {
            1 => (date, 1),
            7 => (WeekStart(date), 7),
            _ => (new DateTime(date.Year, date.Month, 1), DateTime.DaysInMonth(date.Year, date.Month)),
        };
    }

    private async void PreviousPeriod_Click(object sender, RoutedEventArgs e) => await MovePeriodAsync(-1);
    private async void NextPeriod_Click(object sender, RoutedEventArgs e) => await MovePeriodAsync(1);
    private async void TodayPeriod_Click(object sender, RoutedEventArgs e) => await SelectPeriodAsync(DateTime.Today, false);

    private Task MovePeriodAsync(int direction)
    {
        var day = AgendaDate.SelectedDate ?? DateTime.Today;
        return SelectPeriodAsync(RangeDays == 31 ? day.AddMonths(direction) : day.AddDays(direction * RangeDays), false);
    }

    private async Task SelectPeriodAsync(DateTime day, bool openDay)
    {
        if (busy) return;
        updatingPeriod = true;
        try
        {
            AgendaDate.SelectedDate = day.Date;
            if (openDay) AgendaRange.SelectedIndex = 0;
        }
        finally { updatingPeriod = false; }
        BuildCalendarBoard();
        await RefreshAgendaAsync();
    }

    private static string UpperInitial(string text) => text.Length == 0 ? text : char.ToUpper(text[0], Pt) + text[1..];

    private void BuildCalendarBoard()
    {
        if (PeriodGrid is null || WeekdayGrid is null || AgendaDate is null || AgendaRange is null) return;
        var (first, count) = VisiblePeriod();
        PeriodTitle.Text = RangeDays switch
        {
            1 => UpperInitial(first.ToString("dddd, d MMMM yyyy", Pt)),
            7 => first.ToString("d MMM", Pt) + " – " + first.AddDays(6).ToString("d MMM yyyy", Pt),
            _ => UpperInitial(first.ToString("MMMM yyyy", Pt)),
        };
        CalendarBoard.Visibility = Visibility.Visible;
        BoardRow.Height = RangeDays == 7 ? new GridLength(140) : new GridLength(4, GridUnitType.Star);
        PeriodGrid.Children.Clear();
        WeekdayGrid.Children.Clear();
        if (RangeDays == 1)
        {
            BuildDayTimeline(first);
            return;
        }
        PeriodGrid.Columns = WeekdayGrid.Columns = 7;

        var gridStart = WeekStart(first);
        var cells = RangeDays == 7 ? 7 : ((int)(first - gridStart).TotalDays + count + 6) / 7 * 7;
        PeriodGrid.Rows = cells / 7;
        PeriodGrid.MinHeight = (cells / 7) * 94;
        var filter = (AgendaFilter.SelectedItem as CalendarOption)?.Id ?? Guid.Empty;
        var visible = agendaRows.Where(r => filter == Guid.Empty || r.CalendarId == filter).ToList();
        var selected = (AgendaDate.SelectedDate ?? DateTime.Today).Date;
        for (int i = 0; i < 7; i++)
        {
            var label = new TextBlock { Text = gridStart.AddDays(i).ToString("ddd", Pt).TrimEnd('.').ToUpper(Pt), FontSize = 11, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
            label.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            WeekdayGrid.Children.Add(label);
        }
        for (int i = 0; i < cells; i++)
        {
            var day = gridStart.AddDays(i);
            bool inside = day >= first && day < first.AddDays(count);
            var border = new Border { CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), Margin = new Thickness(2), Padding = new Thickness(3), ClipToBounds = true };
            border.SetResourceReference(Border.BorderBrushProperty, day == selected ? "AccentBrush" : "HairlineBrush");
            border.SetResourceReference(Border.BackgroundProperty, day == DateTime.Today ? "AccentSoftBrush" : inside ? "Surface2Brush" : "CanvasAltBrush");
            var panel = new StackPanel();
            var number = new Button { Content = day.Day.ToString(Pt), Padding = new Thickness(4,0,4,0), MinHeight = 24, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
            number.SetResourceReference(ForegroundProperty, day == DateTime.Today ? "AccentBrush" : inside ? "InkBrush" : "FaintBrush");
            number.ToolTip = "Abrir " + day.ToString("D", Pt);
            number.Click += async (_, _) => await SelectPeriodAsync(day, true);
            panel.Children.Add(number);
            if (inside)
            {
                var events = visible.Where(row => OnDay(row.Source, day)).ToList();
                foreach (var row in events.Take(3))
                {
                    var colorId = row.Source.CategoryId ?? agendaCalendars.FirstOrDefault(c => c.Id == row.CalendarId)?.DefaultCategoryId;
                    var color = colorId is Guid id && desktopCategories.TryGetValue(id, out var category) ? category.Color : null;
                    var pill = new Button { Padding = new Thickness(0), MinHeight = 18, FontSize = 10.5, FontWeight = FontWeights.Normal, BorderThickness = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0,1,0,0) };
                    pill.SetResourceReference(BackgroundProperty, "Surface3Brush");
                    var line = new DockPanel { LastChildFill = true };
                    var stripe = new Border { Width = 3, CornerRadius = new CornerRadius(2), Margin = new Thickness(0,0,4,0), Background = BrandTheme.CategoryBrush(color) };
                    DockPanel.SetDock(stripe, Dock.Left);
                    line.Children.Add(stripe);
                    string prefix = row.Source.AllDay ? "" : AgendaDates.Display(row.Source.Start, false).Date == day ? AgendaDates.Display(row.Source.Start, false).ToString(BrandTheme.Use24HourClock ? "HH:mm" : "h:mm tt", Pt) + " " : "";
                    var title = new TextBlock { Text = prefix + row.Title, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 10.5 };
                    line.Children.Add(title);
                    pill.Content = line;
                    pill.ToolTip = row.When + "\n" + row.Title + "\n" + row.Calendar;
                    pill.Click += (_, _) => { Appointments.SelectedItem = row; Appointments.ScrollIntoView(row); Appointments.Focus(); };
                    panel.Children.Add(pill);
                }
                if (events.Count > 3)
                {
                    var more = new Button { Content = $"+{events.Count - 3} eventos", MinHeight = 19, Padding = new Thickness(2,0,2,0), FontSize = 10, Background = Brushes.Transparent, BorderThickness = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Left };
                    more.SetResourceReference(ForegroundProperty, "MutedBrush");
                    more.Click += async (_, _) => await SelectPeriodAsync(day, true);
                    panel.Children.Add(more);
                }
            }
            border.Child = panel;
            PeriodGrid.Children.Add(border);
        }
    }

    private static bool OnDay(Appointment ev, DateTime day)
    {
        var start = AgendaDates.Display(ev.Start, ev.AllDay);
        var end = AgendaDates.Display(ev.End ?? ev.Start, ev.AllDay);
        return start < day.AddDays(1) && (ev.AllDay ? end >= day : end > day || start.Date == day);
    }
}
