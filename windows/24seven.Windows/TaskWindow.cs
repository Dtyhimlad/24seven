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
        Title = original is null ? "Nova tarefa" : "Editar tarefa";
        SetResourceReference(StyleProperty, typeof(Window));
        Width = 500;
        MaxHeight = SystemParameters.WorkArea.Height - 30;
        MinWidth = 420;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(18) };
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        calendars.ItemsSource = options.Where(c => c.Writable).ToList();
        calendars.SelectedItem = options.FirstOrDefault(c => c.Writable && c.Id == (original?.CalendarId ?? selected));
        if (calendars.SelectedIndex < 0 && calendars.Items.Count == 1) calendars.SelectedIndex = 0;
        calendars.IsEnabled = original is null;
        title.Text = original?.Title ?? "";
        notes.Text = original?.Notes ?? "";
        due.SelectedDate = original?.Due is { } d ? AgendaDates.Display(d, original.DueAllDay).Date : null;
        due.IsEnabled = original?.Due is null || original.DueAllDay;
        Add(panel, "Calendário", calendars);
        Add(panel, "Título", title);
        Add(panel, "Notas", notes);
        Add(panel, due.IsEnabled ? "Prazo (opcional, dia inteiro)" : "Prazo com hora existente (mantido)", due);
        error.SetResourceReference(TextBlock.ForegroundProperty, "DangerInkBrush");
        panel.Children.Add(error);
        var save = new Button { Content = "Guardar tarefa", IsDefault = true, Padding = new Thickness(8), Margin = new Thickness(0, 10, 0, 0) };
        save.SetResourceReference(StyleProperty, "PrimaryButton");
        save.Click += (_, _) => Save();
        panel.Children.Add(save);
        panel.Children.Add(new Button { Content = "Cancelar", IsCancel = true, Margin = new Thickness(0, 5, 0, 0) });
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
            error.Text = "Selecione um calendário editável e introduza um título.";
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
