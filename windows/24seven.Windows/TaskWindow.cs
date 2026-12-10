using System.Windows;
using System.Windows.Controls;

namespace TwentyFourSeven.Windows;

internal sealed class TaskWindow : Window
{
    private readonly ComboBox calendars = new() { DisplayMemberPath = "Label" };
    private readonly TextBox title = new() { MaxLength = 500 };
    private readonly TextBox notes = new() { MaxLength = 8000, AcceptsReturn = true, Height = 90, TextWrapping = TextWrapping.Wrap };
    private readonly DatePicker due = new();
    private readonly TextBlock error = new() { TextWrapping = TextWrapping.Wrap };
    private readonly AgendaTask? existing;
    public TaskDraft? Draft { get; private set; }

    public TaskWindow(IReadOnlyList<CalendarOption> options, Guid? selected, AgendaTask? original = null)
    {
        existing = original;
        Title = original is null ? "New task" : "Edit task";
        Width = 430;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(18) };
        Content = panel;
        calendars.ItemsSource = options.Where(c => c.Writable).ToList();
        calendars.SelectedItem = options.FirstOrDefault(c => c.Writable && c.Id == (original?.CalendarId ?? selected));
        if (calendars.SelectedIndex < 0 && calendars.Items.Count == 1) calendars.SelectedIndex = 0;
        calendars.IsEnabled = original is null;
        title.Text = original?.Title ?? "";
        notes.Text = original?.Notes ?? "";
        due.SelectedDate = original?.Due is { } d ? AgendaDates.Display(d, original.DueAllDay).Date : null;
        due.IsEnabled = original?.Due is null || original.DueAllDay;
        Add(panel, "Calendar", calendars);
        Add(panel, "Title", title);
        Add(panel, "Notes", notes);
        Add(panel, due.IsEnabled ? "Due date (optional, all day)" : "Existing timed due date (preserved)", due);
        panel.Children.Add(error);
        var save = new Button { Content = "Save task", IsDefault = true, Padding = new Thickness(8), Margin = new Thickness(0, 10, 0, 0) };
        save.Click += (_, _) => Save();
        panel.Children.Add(save);
        panel.Children.Add(new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 5, 0, 0) });
    }

    private static void Add(StackPanel panel, string label, Control field)
    {
        panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 7, 0, 3) });
        panel.Children.Add(field);
    }

    private void Save()
    {
        if (calendars.SelectedItem is not CalendarOption calendar || !calendar.Writable || string.IsNullOrWhiteSpace(title.Text))
        {
            error.Text = "Select a writable calendar and enter a title.";
            return;
        }
        DateTimeOffset? deadline = due.IsEnabled
            ? due.SelectedDate is { } day ? new DateTimeOffset(DateTime.SpecifyKind(day.Date, DateTimeKind.Utc)) : null
            : existing?.Due;
        Draft = new TaskDraft(calendar.Id, title.Text.Trim(), string.IsNullOrWhiteSpace(notes.Text) ? null : notes.Text.Trim(),
            deadline, deadline is not null && (due.IsEnabled || existing?.DueAllDay == true));
        DialogResult = true;
    }
}
