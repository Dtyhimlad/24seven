using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace TwentyFourSeven.Windows;

internal sealed class NewAppointmentWindow : Window
{
    private readonly ComboBox calendars = new() { DisplayMemberPath = "Label" };
    private readonly TextBox title = new() { MaxLength = 500 };
    private readonly TextBox location = new() { MaxLength = 500 };
    private readonly TextBox description = new() { MaxLength = 8000, AcceptsReturn = true, Height = 65, TextWrapping = TextWrapping.Wrap };
    private readonly DatePicker date = new();
    private readonly DatePicker endDate = new();
    private readonly TextBox start = new() { Text = "09:00" };
    private readonly TextBox end = new() { Text = "10:00" };
    private readonly CheckBox allDay = new() { Content = "All day" };
    private readonly TextBlock error = new() { TextWrapping = TextWrapping.Wrap };
    public NewAppointment? Appointment { get; private set; }

    public NewAppointmentWindow(IReadOnlyList<CalendarOption> options, DateTime selectedDate, Guid? selectedCalendar, Appointment? existing = null)
    {
        Title = existing is null ? "New appointment" : "Edit appointment";
        Width = 430;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(18) };
        Content = panel;
        calendars.ItemsSource = options.Where(c => c.Writable).ToList();
        calendars.SelectedItem = options.FirstOrDefault(c => c.Writable && c.Id == selectedCalendar);
        if (calendars.SelectedIndex < 0 && calendars.Items.Count == 1) calendars.SelectedIndex = 0;
        date.SelectedDate = selectedDate.Date;
        endDate.SelectedDate = selectedDate.Date;
        if (existing is not null)
        {
            calendars.IsEnabled = false;
            title.Text = existing.Title;
            description.Text = existing.Description ?? "";
            location.Text = existing.Location ?? "";
            date.SelectedDate = AgendaDates.Display(existing.Start, existing.AllDay).Date;
            endDate.SelectedDate = AgendaDates.Display(existing.End ?? existing.Start, existing.AllDay).Date;
            start.Text = AgendaDates.Display(existing.Start, existing.AllDay).ToString("HH:mm:ss");
            end.Text = AgendaDates.Display(existing.End ?? existing.Start, existing.AllDay).ToString("HH:mm:ss");
            allDay.IsChecked = existing.AllDay;
            start.IsEnabled = end.IsEnabled = !existing.AllDay;
        }
        else date.SelectedDateChanged += (_, _) => endDate.SelectedDate = date.SelectedDate;
        Add(panel, "Calendar", calendars);
        Add(panel, "Title", title);
        Add(panel, "Start date", date);
        Add(panel, "Start (HH:mm or HH:mm:ss)", start);
        Add(panel, "End date (inclusive for all-day)", endDate);
        Add(panel, "End (HH:mm or HH:mm:ss)", end);
        panel.Children.Add(allDay);
        allDay.Checked += (_, _) => { start.IsEnabled = false; end.IsEnabled = false; };
        allDay.Unchecked += (_, _) => { start.IsEnabled = true; end.IsEnabled = true; };
        Add(panel, "Location (optional)", location);
        Add(panel, "Description (optional)", description);
        panel.Children.Add(error);
        var save = new Button { Content = existing is null ? "Create appointment" : "Save appointment", IsDefault = true, Margin = new Thickness(0, 10, 0, 0), Padding = new Thickness(8) };
        save.Click += (_, _) => Save();
        panel.Children.Add(save);
        var cancel = new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 5, 0, 0) };
        panel.Children.Add(cancel);
    }

    private static void Add(StackPanel panel, string label, Control field)
    {
        panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 7, 0, 3) });
        panel.Children.Add(field);
    }

    private void Save()
    {
        try
        {
            if (calendars.SelectedItem is not CalendarOption calendar || !calendar.Writable ||
                string.IsNullOrWhiteSpace(title.Text) || date.SelectedDate is not { } day || endDate.SelectedDate is not { } last || last.Date < day.Date)
                throw new ArgumentException("Select a writable calendar, title and date.");
            bool wholeDay = allDay.IsChecked == true;
            DateTimeOffset begins, finishes;
            if (wholeDay)
            {
                begins = new DateTimeOffset(DateTime.SpecifyKind(day.Date, DateTimeKind.Utc));
                finishes = new DateTimeOffset(DateTime.SpecifyKind(last.Date, DateTimeKind.Utc));
            }
            else
            {
                if (!TimeSpan.TryParseExact(start.Text.Trim(), new[] { @"hh\:mm", @"hh\:mm\:ss" }, CultureInfo.InvariantCulture, out var a) ||
                    !TimeSpan.TryParseExact(end.Text.Trim(), new[] { @"hh\:mm", @"hh\:mm\:ss" }, CultureInfo.InvariantCulture, out var b) ||
                    a >= TimeSpan.FromDays(1) || b >= TimeSpan.FromDays(1))
                    throw new ArgumentException("Enter valid start and end times.");
                begins = AgendaDates.AtLocal(day, a);
                finishes = AgendaDates.AtLocal(last, b);
                if (finishes < begins) throw new ArgumentException("The end cannot be before the start.");
            }
            Appointment = new NewAppointment(calendar.Id, title.Text.Trim(), Optional(description.Text),
                Optional(location.Text), begins, finishes, wholeDay);
            DialogResult = true;
        }
        catch (ArgumentException ex) { error.Text = ex.Message; }
    }

    private static string? Optional(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
