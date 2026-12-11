using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace TwentyFourSeven.Windows;

public partial class MainWindow : Window
{
    private ServerClient? client;
    private bool busy;
    private bool checkingUpdates;
    private readonly DispatcherTimer timer = new();
    private readonly DispatcherTimer agendaTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    private IReadOnlyList<CalendarOption> agendaCalendars = [];
    private IReadOnlyList<AgendaRow> agendaRows = [];
    private IReadOnlyList<TaskRow> taskRows = [];
    private bool updatingFilters;
    private DesktopState? savedState;
    private bool initialized;
    private bool loadingPreferences;
    private TrayIntegration? tray;
    private SyncProfile? confirmed;
    private SyncProfile? resumeProfile;
    private readonly Dictionary<string, DateTimeOffset> notified = new();

    public MainWindow()
    {
        InitializeComponent();
        UpdateNotice.Text = $"Versão {DesktopUpdates.Installed}";
        FromDate.SelectedDate = DateTime.Today.AddDays(-30);
        ToDate.SelectedDate = DateTime.Today.AddMonths(6);
        timer.Tick += AutoTick;
        AgendaDate.SelectedDate = DateTime.Today;
        BuildCalendarBoard();
        agendaTimer.Tick += async (_, _) => { if (!busy && client is not null) await RefreshAgendaAsync(); };
        tray = new TrayIntegration(
            () => Dispatcher.BeginInvoke(new Action(RestoreWindow)),
            () => Dispatcher.BeginInvoke(new Action(() => { StopAuto(); Log("Sincronização automática parada."); })),
            () => Dispatcher.BeginInvoke(new Action(() => { if (!busy) Close(); else RestoreWindow(); })));
        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized && MinimizeToTray.IsChecked == true)
                Hide();
        };
        initialized = true;
        loadingPreferences = true;
        try { StartWithWindows.IsChecked = WindowsStartup.Enabled; }
        catch { DesktopNotice.Text = "Não foi possível ler a configuração de arranque do Windows."; }
        finally { loadingPreferences = false; }
        Loaded += RestoreStateAsync;
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        if (checkingUpdates) return;
        var address = ServerAddress.Text.Trim();
        if (string.IsNullOrWhiteSpace(address))
        {
            UpdateNotice.Text = "Indique primeiro o endereço do servidor.";
            return;
        }
        checkingUpdates = true;
        CheckUpdatesButton.IsEnabled = false;
        try
        {
            UpdateNotice.Text = "A verificar…";
            var release = await DesktopUpdates.CheckAsync(address);
            if (release is null)
                UpdateNotice.Text = "Não existe um instalador disponível neste servidor.";
            else if (release.Version <= DesktopUpdates.Installed)
                UpdateNotice.Text = $"Versão {DesktopUpdates.Installed} — atualizada.";
            else
            {
                UpdateNotice.Text = $"Nova versão: {release.Version}";
                if (MessageBox.Show(this, $"Versão instalada: {DesktopUpdates.Installed}\nNova versão: {release.Version}\n\nAbrir a página Aplicações para descarregar o instalador? Feche o 24seven antes de instalar.", "Atualização do 24seven", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                    DesktopUpdates.Open(release);
            }
        }
        catch (Exception)
        {
            UpdateNotice.Text = "Não foi possível verificar atualizações.";
        }
        finally
        {
            checkingUpdates = false;
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    private void SetBusy(bool value)
    {
        busy = value;
        ConnectButton.IsEnabled = !value && client is null;
        DisconnectButton.IsEnabled = !value && client is not null;
        ImportButton.IsEnabled = !value && client is not null && !timer.IsEnabled;
        StartAutoButton.IsEnabled = !value && !timer.IsEnabled && client is not null && confirmed is { PickedFolder: false };
        StopAutoButton.IsEnabled = timer.IsEnabled;
        tray?.SetState(MinimizeToTray.IsChecked == true || DesktopReminders.IsChecked == true, timer.IsEnabled);
        Interval.IsEnabled = !value && !timer.IsEnabled;
        ResumeSync.IsEnabled = !value && !timer.IsEnabled && RememberSettings.IsChecked == true && client is not null && confirmed is { PickedFolder: false };
        RefreshAgenda.IsEnabled = !value && client is not null;
        NewEventButton.IsEnabled = !value && client is not null && agendaCalendars.Any(c => c.Writable);
        UpdateActionButtons();
        AgendaDate.IsEnabled = !value;
        PreviousPeriod.IsEnabled = TodayPeriod.IsEnabled = NextPeriod.IsEnabled = !value;
        PeriodGrid.IsEnabled = !value;
        AgendaRange.IsEnabled = !value;
        AgendaFilter.IsEnabled = !value;
        ServerAddress.IsEnabled = !value && client is null;
        Email.IsEnabled = !value && client is null;
        Password.IsEnabled = !value && client is null;
        Destination.IsEnabled = !value && !timer.IsEnabled;
        FromDate.IsEnabled = !value && !timer.IsEnabled;
        ToDate.IsEnabled = !value && !timer.IsEnabled;
        SelectFolder.IsEnabled = !value && !timer.IsEnabled;
        FullDetails.IsEnabled = !value && !timer.IsEnabled;
    }

    private async void Connect_Click(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        SetBusy(true);
        ServerClient? pending = null;
        try
        {
            Status.Text = "A ligar…";
            pending = new ServerClient(ServerAddress.Text);
            var password = Password.Password;
            Password.Clear();
            await pending.LoginAsync(Email.Text.Trim(), password);
            var calendars = await pending.CalendarsAsync();
            client = pending;
            pending = null;
            client.SessionChanged += SaveState;
            RestoreHistoryForCurrentAccount();
            SetCalendarOptions(calendars);
            await LoadAgendaAsync();
            agendaTimer.Start();
            ConnectionPanel.IsExpanded = false;
            Status.Text = "Ligado. Calendário e tarefas carregados.";
            SaveState();
        }
        catch (Exception ex)
        {
            Status.Text = ex.Message;
            if (client is not null)
            {
                try { await client.SignOutAsync(); } catch { }
                client.Dispose();
                client = null;
                SaveState();
                ClearAgenda();
            }
            if (pending is not null)
            {
                try { await pending.SignOutAsync(); } catch { /* local session will be discarded */ }
                pending.Dispose();
            }
        }
        finally { Password.Clear(); SetBusy(false); }
    }

    private async void RestoreStateAsync(object sender, RoutedEventArgs e)
    {
        Loaded -= RestoreStateAsync;
        try
        {
            savedState = DesktopStateStore.Load();
            if (savedState is not { } state) return;
            ServerAddress.Text = state.Server;
            Email.Text = state.Email;
            loadingPreferences = true;
            try
            {
                RememberSettings.IsChecked = true;
                Interval.SelectedIndex = Math.Clamp(state.IntervalIndex, 0, 3);
                FullDetails.IsChecked = state.IncludeDetails;
                SelectFolder.IsChecked = state.ChooseFolder;
                MinimizeToTray.IsChecked = state.MinimizeToTray;
                DesktopReminders.IsChecked = state.DesktopReminders;
                ResumeSync.IsChecked = state.ResumeProfile is not null;
            }
            finally { loadingPreferences = false; }
            tray?.SetState(MinimizeToTray.IsChecked == true || DesktopReminders.IsChecked == true, false);
            if (state.Session is null) return;
            SetBusy(true);
            client = new ServerClient(state.Server);
            client.SessionChanged += SaveState;
            RestoreHistoryForCurrentAccount();
            await client.ResumeAsync(state.Session);
            await LoadAgendaAsync();
            agendaTimer.Start();
            ConnectionPanel.IsExpanded = false;
            if (state.ResumeProfile is { PickedFolder: false } profile
                && profile.FolderKey.Length == 64 && profile.FolderKey.All(Uri.IsHexDigit)
                && profile.FromDays <= profile.ToDays && (long)profile.ToDays - profile.FromDays <= 366
                && Math.Abs((long)profile.FromDays) <= 36500 && Math.Abs((long)profile.ToDays) <= 36500
                && agendaCalendars.Any(c => c.Id == profile.CalendarId && c.Owned && c.Subscription is null))
            {
                confirmed = resumeProfile = profile;
                Destination.SelectedItem = Destination.Items.Cast<CalendarOption>().FirstOrDefault(c => c.Id == profile.CalendarId);
                FromDate.SelectedDate = DateTime.Today.AddDays(profile.FromDays);
                ToDate.SelectedDate = DateTime.Today.AddDays(profile.ToDays);
                FullDetails.IsChecked = profile.Details;
                SelectFolder.IsChecked = false;
                timer.Interval = TimeSpan.FromMinutes(new[] { 5, 15, 30, 60 }[Math.Clamp(state.IntervalIndex, 0, 3)]);
                timer.Start();
                Log("Sessão restaurada. A sincronização Outlook anteriormente autorizada foi retomada.");
            }
            else
            {
                resumeProfile = null;
                ResumeSync.IsChecked = false;
                Status.Text = "Sessão restaurada. A sincronização automática Outlook permanece desativada.";
            }
            SaveState();
        }
        catch
        {
            timer.Stop();
            resumeProfile = confirmed = null;
            ResumeSync.IsChecked = false;
            client?.Dispose();
            client = null;
            ClearAgenda();
            History.Items.Clear();
            if (savedState is not null)
            {
                savedState = savedState with { Session = null, ResumeProfile = null };
                try { DesktopStateStore.Save(savedState); } catch { }
            }
            ConnectionPanel.IsExpanded = true;
            Status.Text = "Não foi possível restaurar a sessão. Inicie sessão manualmente.";
        }
        finally { SetBusy(false); }
    }

    private void RestoreHistoryForCurrentAccount()
    {
        History.Items.Clear();
        if (savedState is not { } state || !string.Equals(state.Server.Trim().TrimEnd('/'), ServerAddress.Text.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase)
            || !string.Equals(state.Email.Trim(), Email.Text.Trim(), StringComparison.OrdinalIgnoreCase)) return;
        foreach (var row in state.History.Take(100)) History.Items.Add(row);
    }

    private void SaveState()
    {
        if (!initialized || RememberSettings.IsChecked != true) return;
        try
        {
            savedState = new DesktopState(ServerAddress.Text.Trim(), Email.Text.Trim(), client?.Session,
                Interval.SelectedIndex, FullDetails.IsChecked == true, SelectFolder.IsChecked == true,
                History.Items.Cast<string>().Take(100).ToList(), MinimizeToTray.IsChecked == true, resumeProfile, DesktopReminders.IsChecked == true);
            DesktopStateStore.Save(savedState);
            StorageNotice.Text = "Sessão e preferências protegidas por esta conta Windows.";
        }
        catch { StorageNotice.Text = "Não foi possível guardar as preferências locais."; }
    }

    private void RememberSettings_Checked(object sender, RoutedEventArgs e)
    {
        if (initialized && !loadingPreferences && client is not null) { SaveState(); SetBusy(busy); }
    }

    private void TrayPreference_Changed(object sender, RoutedEventArgs e)
    {
        if (!initialized || loadingPreferences) return;
        tray?.SetState(MinimizeToTray.IsChecked == true || DesktopReminders.IsChecked == true, timer.IsEnabled);
        if (client is not null) SaveState();
    }

    private void ReminderPreference_Changed(object sender, RoutedEventArgs e)
    {
        if (!initialized || loadingPreferences) return;
        tray?.SetState(MinimizeToTray.IsChecked == true || DesktopReminders.IsChecked == true, timer.IsEnabled);
        if (client is not null) SaveState();
    }

    private void ResumeSync_Unchecked(object sender, RoutedEventArgs e)
    {
        if (!initialized || loadingPreferences) return;
        resumeProfile = null;
        if (client is not null) SaveState();
    }

    private void StartupPreference_Changed(object sender, RoutedEventArgs e)
    {
        if (!initialized || loadingPreferences) return;
        try
        {
            WindowsStartup.SetEnabled(StartWithWindows.IsChecked == true);
            DesktopNotice.Text = StartWithWindows.IsChecked == true ? "O 24seven iniciará com o Windows." : "Arranque automático do Windows desativado.";
        }
        catch (Exception ex)
        {
            DesktopNotice.Text = ex.Message;
            loadingPreferences = true;
            try { StartWithWindows.IsChecked = WindowsStartup.Enabled; }
            catch { StartWithWindows.IsChecked = false; }
            finally { loadingPreferences = false; }
        }
    }

    private void RestoreWindow()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void RememberSettings_Unchecked(object sender, RoutedEventArgs e)
    {
        if (!initialized || loadingPreferences) return;
        resumeProfile = null;
        ResumeSync.IsChecked = false;
        savedState = null;
        SetBusy(busy);
        try { DesktopStateStore.Clear(); StorageNotice.Text = "Sessão e preferências locais removidas."; }
        catch { StorageNotice.Text = "Não foi possível remover os dados locais. Verifique as permissões dos ficheiros."; }
    }

    private async void Disconnect_Click(object sender, RoutedEventArgs e)
    {
        if (busy || client is null) return;
        StopAuto();
        agendaTimer.Stop();
        confirmed = null;
        SetBusy(true);
        try { await client.SignOutAsync(); Status.Text = "Sessão terminada."; }
        catch { Status.Text = "Sessão local eliminada. Não foi possível confirmar a saída no servidor."; }
        finally
        {
            client.Dispose();
            client = null;
            SaveState(); // retain preferences/history if opted in, never the signed-out token
            History.Items.Clear();
            notified.Clear();
            ConnectionPanel.IsExpanded = true;
            ClearAgenda();
            SetBusy(false);
        }
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        if (busy || client is null || timer.IsEnabled) return;
        if (Destination.SelectedItem is not CalendarOption destination)
        {
            Status.Text = "Selecione o calendário de destino.";
            return;
        }
        if (FromDate.SelectedDate is not { } from || ToDate.SelectedDate is not { } to
            || to.Date < from.Date || (to.Date - from.Date).TotalDays > 366)
        {
            Status.Text = "Selecione um intervalo válido de até 367 dias (inclusive).";
            return;
        }
        var pick = SelectFolder.IsChecked == true;
        var details = FullDetails.IsChecked == true;
        SetBusy(true);
        byte[]? data = null;
        try
        {
            Status.Text = "A exportar do Outlook…";
            var exported = await OutlookExporter.ExportAsync(from, to, pick, details);
            if (exported is null) { Status.Text = "Exportação cancelada."; return; }
            data = exported.Data;
            var message = $"Origem: {exported.FolderName}\nIntervalo: {from:d} – {to:d}\nDestino: {destination.Name}\nServidor: {ServerAddress.Text}\nTamanho: {data.Length:N0} bytes\n\n"
                + (details ? "Podem ser incluídas descrições e locais de eventos não privados. " : "Serão incluídos os títulos e a disponibilidade. ")
                + "Os eventos privados podem aparecer como períodos ocupados. Enviar para o servidor para pré-visualização (sem alterações à base de dados)?";
            if (MessageBox.Show(this, message, "Confirmar pré-visualização Outlook", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                Status.Text = "Sincronização cancelada; nada foi enviado.";
                return;
            }
            var preview = await client.SyncOutlookAsync(destination.Id, exported.FolderKey, data, preview: true);
            if (MessageBox.Show(this, Summary(preview) + "\n\nAplicar estas alterações? Os eventos ausentes não são eliminados.", "Aplicar sincronização Outlook", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                Status.Text = "Apenas pré-visualização; nada foi guardado.";
                return;
            }
            var result = await client.SyncOutlookAsync(destination.Id, exported.FolderKey, data, preview: false);
            confirmed = new SyncProfile(destination.Id, destination.Name, exported.FolderKey,
                (from.Date - DateTime.Today).Days, (to.Date - DateTime.Today).Days, details, pick);
            Log(Summary(result));
            await RefreshAfterSyncAsync();
        }
        catch (Exception ex) { Status.Text = ex.Message; }
        finally
        {
            if (data is not null) Array.Clear(data);
            SetBusy(false);
        }
    }

    private async Task RefreshAfterSyncAsync()
    {
        try { await LoadAgendaAsync(); }
        catch { ClearAgenda(); Status.Text += " Não foi possível atualizar o calendário; tente novamente."; }
    }

    private void SetCalendarOptions(IReadOnlyList<CalendarOption> calendars)
    {
        var selected = (Destination.SelectedItem as CalendarOption)?.Id;
        var selectedFilter = (AgendaFilter.SelectedItem as CalendarOption)?.Id;
        agendaCalendars = calendars;
        Destination.ItemsSource = calendars.Where(c => c.Owned && c.Subscription is null).ToList();
        Destination.SelectedItem = Destination.Items.Cast<CalendarOption>().FirstOrDefault(c => c.Id == selected);
        updatingFilters = true;
        try
        {
            AgendaFilter.ItemsSource = new[] { new CalendarOption(Guid.Empty, "Todos os calendários", null, null) }.Concat(calendars).ToList();
            AgendaFilter.SelectedItem = AgendaFilter.Items.Cast<CalendarOption>().FirstOrDefault(c => c.Id == selectedFilter);
            if (AgendaFilter.SelectedIndex < 0) AgendaFilter.SelectedIndex = 0;
        }
        finally { updatingFilters = false; }
    }

    private async Task LoadAgendaAsync()
    {
        if (client is null) return;
        // Profile appearance is independent of calendar availability. A transient failure keeps
        // the current theme and never prevents the calendar from loading.
        try { BrandTheme.Apply(await client.AppearanceAsync()); ThemeLabel.Text = BrandTheme.CurrentName; }
        catch { }
        try { desktopCategories = (await client.CategoriesAsync()).ToDictionary(c => c.Id); }
        catch { desktopCategories.Clear(); }
        var (date, days) = VisiblePeriod();
        // The extra UTC day on each side covers all-day rows stored at UTC midnight.
        // Filter using displayed dates afterwards, including appointments spanning the window.
        var from = new DateTimeOffset(DateTime.SpecifyKind(date.AddDays(-1), DateTimeKind.Utc));
        var to = new DateTimeOffset(DateTime.SpecifyKind(date.AddDays(days + 1), DateTimeKind.Utc));
        var events = await client.EventsAsync(from, to);
        var tasks = await client.TasksAsync(IncludeDoneTasks.IsChecked == true);
        // Re-read permissions after fetching data; never display rows for an absent calendar.
        var calendars = await client.CalendarsAsync();
        var byId = calendars.ToDictionary(c => c.Id);
        var next = date.AddDays(days);
        agendaRows = events.Where(e => byId.ContainsKey(e.CalendarId) && e.InvitationStatus != "Declined")
            .Where(e => AgendaDates.Display(e.Start, e.AllDay) < next &&
                (e.End is { } end ? (e.AllDay ? AgendaDates.Display(end, true) >= date : AgendaDates.Display(end, false) > date || AgendaDates.Display(e.Start, false) >= date)
                    : AgendaDates.Display(e.Start, e.AllDay) >= date))
            .Select(e => new AgendaRow(byId[e.CalendarId].Name, e.Title,
                AgendaDates.Label(e.Start, e.AllDay) + (e.AllDay ? " · dia inteiro" : e.End is { } end ? " – " + AgendaDates.Label(end, false) : ""),
                e.Location, e.Description, e.CalendarId, AgendaDates.Display(e.Start, e.AllDay), e))
            .OrderBy(e => e.SortDate).ThenBy(e => e.Title).ToList();
        taskRows = tasks.Where(t => byId.ContainsKey(t.CalendarId))
            .Select(t => new TaskRow(byId[t.CalendarId].Name, t.Title, t.Due is { } due ? AgendaDates.Label(due, t.DueAllDay) : "Sem prazo",
                t.Status switch { "Completed" => "Concluída", "Cancelled" => "Cancelada", "InProgress" => "Em curso", _ => "Pendente" }, t.Notes, t.CalendarId, t)).ToList();
        SetCalendarOptions(calendars);
        ApplyAgendaFilter();
        if (DesktopReminders.IsChecked == true)
        {
            try { await CheckRemindersAsync(calendars, tasks); }
            catch { DesktopNotice.Text = "Não foi possível verificar os lembretes. Será feita nova tentativa na próxima atualização."; }
        }
    }

    private async Task CheckRemindersAsync(IReadOnlyList<CalendarOption> calendars, IReadOnlyList<AgendaTask> tasks)
    {
        if (client is null || tray is null) return;
        var now = DateTimeOffset.UtcNow;
        var own = calendars.Where(c => c.Owned && c.Subscription is null).Select(c => c.Id).ToHashSet();
        // Keep this polling query bounded: the preview supports WebPush offsets up to 24 h.
        var events = await client.EventsAsync(now.AddMinutes(-2), now.AddDays(1));
        var latestOwn = (await client.CalendarsAsync()).Where(c => c.Owned && c.Subscription is null).Select(c => c.Id).ToHashSet();
        own.IntersectWith(latestOwn);
        if (DesktopReminders.IsChecked != true) return;
        foreach (var old in notified.Where(x => x.Value < now.AddDays(-2)).Select(x => x.Key).ToList())
            notified.Remove(old);
        int count = 0;
        void Consider(string kind, Guid id, DateTimeOffset start, IReadOnlyList<AgendaReminder>? reminders)
        {
            foreach (var reminder in reminders ?? [])
            {
                if (reminder.Channel != "WebPush" || reminder.MinutesBefore is < 0 or > 1440) continue;
                var due = start.AddMinutes(-reminder.MinutesBefore);
                if (due > now || due < now.AddMinutes(-2)) continue;
                var key = $"{kind}:{id:N}:{start.UtcTicks}:{reminder.MinutesBefore}";
                if (notified.TryAdd(key, now)) count++;
            }
        }
        foreach (var e in events.Where(e => own.Contains(e.CalendarId) && !e.AllDay && e.InvitationStatus != "Declined"))
            Consider("event", e.Id, e.Start, e.Reminders);
        foreach (var t in tasks.Where(t => own.Contains(t.CalendarId) && !t.DueAllDay && t.Status is not ("Completed" or "Cancelled") && t.Due is not null))
            Consider("task", t.Id, t.Due!.Value, t.Reminders);
        if (count > 0) tray.Notify(count == 1 ? "Tem um lembrete de calendário." : $"Tem {count} lembretes de calendário.");
    }

    private void ClearAgenda()
    {
        agendaRows = [];
        taskRows = [];
        desktopCategories.Clear();
        if (client is null) { BrandTheme.Apply(null); ThemeLabel.Text = BrandTheme.CurrentName; }
        SetCalendarOptions([]);
        ApplyAgendaFilter();
    }

    private void ApplyAgendaFilter()
    {
        if (Appointments is null || Tasks is null) return;
        var id = (AgendaFilter.SelectedItem as CalendarOption)?.Id ?? Guid.Empty;
        var selectedEvent = Appointments.SelectedItem as AgendaRow;
        var selectedTask = Tasks.SelectedItem as TaskRow;
        var visible = agendaRows.Where(r => id == Guid.Empty || r.CalendarId == id).ToList();
        Appointments.ItemsSource = visible;
        EventCount.Text = $"{visible.Count} evento(s)";
        BuildCalendarBoard();
        var visibleTasks = taskRows.Where(r => id == Guid.Empty || r.CalendarId == id).ToList();
        Tasks.ItemsSource = visibleTasks;
        AppointmentDetails.Text = "";
        if (selectedEvent is not null)
            Appointments.SelectedItem = visible.FirstOrDefault(r => r.Source.Id == selectedEvent.Source.Id && r.Source.Start == selectedEvent.Source.Start);
        if (selectedTask is not null)
            Tasks.SelectedItem = visibleTasks.FirstOrDefault(r => r.Source.Id == selectedTask.Source.Id);
        UpdateActionButtons();
    }

    private async void AgendaDate_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (initialized && !updatingPeriod) { BuildCalendarBoard(); await RefreshAgendaAsync(); }
    }

    private async void AgendaRange_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (initialized && !updatingPeriod) { BuildCalendarBoard(); await RefreshAgendaAsync(); }
    }

    private void AgendaFilter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!updatingFilters) ApplyAgendaFilter();
    }

    private void Appointment_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (AppointmentDetails is null) return;
        AppointmentDetails.Text = Appointments.SelectedItem is AgendaRow row
            ? string.Join("\n", new[] { row.Location, row.Description,
                row.Source.OutlookManaged ? "Gerido pelo Outlook — edite na origem." :
                row.Source.Recurring ? "Evento recorrente — edite no calendário Web." :
                row.Source.Attendees?.Count > 0 || row.Source.InvitationStatus != null || row.Source.OrganizerEmail != null ? "Evento com convidados — edite no calendário Web." : null
            }.Where(x => !string.IsNullOrWhiteSpace(x))) : "";
        UpdateActionButtons();
    }

    private bool Writable(Guid calendarId) => agendaCalendars.Any(c => c.Id == calendarId && c.Writable);

    private bool CanEdit(Appointment e) => Writable(e.CalendarId) && !e.OutlookManaged &&
        !e.Recurring && e.SeriesMasterId is null && e.RecurrenceId is null &&
        e.InvitationStatus is null && e.OrganizerEmail is null && e.Attendees?.Count == 0;

    private void UpdateActionButtons()
    {
        if (EditEventButton is null || Tasks is null || Appointments is null) return;
        var allowed = !busy && client is not null;
        EditEventButton.IsEnabled = DeleteEventButton.IsEnabled =
            allowed && Appointments.SelectedItem is AgendaRow ev && CanEdit(ev.Source);
        NewTaskButton.IsEnabled = allowed && agendaCalendars.Any(c => c.Writable);
        var taskAllowed = allowed && Tasks.SelectedItem is TaskRow task && Writable(task.CalendarId);
        EditTaskButton.IsEnabled = DoneTaskButton.IsEnabled = DeleteTaskButton.IsEnabled = taskAllowed;
        IncludeDoneTasks.IsEnabled = !busy;
    }

    private void Task_Changed(object sender, SelectionChangedEventArgs e) => UpdateActionButtons();
    private async void TaskFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (initialized) await RefreshAgendaAsync();
    }

    private async Task RunMutationAsync(Func<Task> action)
    {
        if (busy || client is null) return;
        SetBusy(true);
        try { await action(); }
        catch (Exception ex) { await RefreshAfterSyncAsync(); Status.Text = ex.Message; }
        finally { SetBusy(false); }
    }

    private async Task<Appointment> FreshEditableAsync(AgendaRow row)
    {
        var fresh = await client!.AppointmentAsync(row.Source.Id);
        agendaCalendars = await client.CalendarsAsync();
        if (!CanEdit(fresh))
            throw new InvalidOperationException("Este evento já não é editável aqui. Atualize ou use o calendário Web.");
        return fresh;
    }

    private async void EditEvent_Click(object sender, RoutedEventArgs e)
    {
        if (Appointments.SelectedItem is not AgendaRow row) return;
        await RunMutationAsync(async () =>
        {
            var fresh = await FreshEditableAsync(row);
            var dialog = new NewAppointmentWindow(agendaCalendars, fresh.Start.Date, fresh.CalendarId, fresh) { Owner = this };
            if (dialog.ShowDialog() != true || dialog.Appointment is not { } draft) return;
            var latest = await FreshEditableAsync(row);
            if (latest != fresh && (latest.Title != fresh.Title || latest.Start != fresh.Start || latest.End != fresh.End ||
                latest.Description != fresh.Description || latest.Location != fresh.Location || latest.CalendarId != fresh.CalendarId ||
                latest.CategoryId != fresh.CategoryId || latest.AllDay != fresh.AllDay || latest.TimeZone != fresh.TimeZone))
                throw new InvalidOperationException("O evento foi alterado. Atualize e volte a abri-lo.");
            await client!.UpdateAppointmentAsync(latest, draft);
            Status.Text = "Evento atualizado.";
            await RefreshAfterSyncAsync();
        });
    }

    private async void DeleteEvent_Click(object sender, RoutedEventArgs e)
    {
        if (Appointments.SelectedItem is not AgendaRow row) return;
        await RunMutationAsync(async () =>
        {
            var fresh = await FreshEditableAsync(row);
            if (MessageBox.Show(this, $"Eliminar {fresh.Title} do 24seven?", "Eliminar evento", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            var latest = await FreshEditableAsync(row);
            if (latest.Title != fresh.Title || latest.Start != fresh.Start || latest.End != fresh.End)
                throw new InvalidOperationException("O evento foi alterado. Atualize e tente novamente.");
            await client!.DeleteAppointmentAsync(latest.Id);
            Status.Text = "Evento eliminado.";
            await RefreshAfterSyncAsync();
        });
    }

    private async Task<AgendaTask> FreshTaskAsync(TaskRow row)
    {
        var fresh = await client!.TaskAsync(row.Source.Id);
        agendaCalendars = await client.CalendarsAsync();
        if (!Writable(fresh.CalendarId))
            throw new InvalidOperationException("Esta tarefa já não pode ser editada.");
        return fresh;
    }

    private async void NewTask_Click(object sender, RoutedEventArgs e) =>
        await RunMutationAsync(async () =>
        {
            agendaCalendars = await client!.CalendarsAsync();
            var dialog = new TaskWindow(agendaCalendars, (AgendaFilter.SelectedItem as CalendarOption)?.Id) { Owner = this };
            if (dialog.ShowDialog() != true || dialog.Draft is not { } draft) return;
            await client.CreateTaskAsync(draft);
            Status.Text = "Tarefa criada.";
            await RefreshAfterSyncAsync();
        });

    private async void EditTask_Click(object sender, RoutedEventArgs e)
    {
        if (Tasks.SelectedItem is not TaskRow row) return;
        await RunMutationAsync(async () =>
        {
            var original = await FreshTaskAsync(row);
            var dialog = new TaskWindow(agendaCalendars, original.CalendarId, original) { Owner = this };
            if (dialog.ShowDialog() != true || dialog.Draft is not { } draft) return;
            var latest = await FreshTaskAsync(row);
            if (latest.UpdatedAt != original.UpdatedAt || latest.CalendarId != original.CalendarId)
                throw new InvalidOperationException("A tarefa foi alterada. Atualize e volte a abri-la.");
            await client!.UpdateTaskAsync(latest, draft);
            Status.Text = "Tarefa atualizada.";
            await RefreshAfterSyncAsync();
        });
    }

    private async void DoneTask_Click(object sender, RoutedEventArgs e)
    {
        if (Tasks.SelectedItem is not TaskRow row) return;
        await RunMutationAsync(async () =>
        {
            var task = await FreshTaskAsync(row);
            var done = task.Status != "Completed";
            if (done && MessageBox.Show(this, $"Concluir {task.Title} e as subtarefas pendentes?", "Concluir tarefa",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            await client!.SetTaskDoneAsync(task.Id, done);
            Status.Text = done ? "Tarefa concluída." : "Tarefa reaberta.";
            await RefreshAfterSyncAsync();
        });
    }

    private async void DeleteTask_Click(object sender, RoutedEventArgs e)
    {
        if (Tasks.SelectedItem is not TaskRow row) return;
        await RunMutationAsync(async () =>
        {
            var task = await FreshTaskAsync(row);
            if (MessageBox.Show(this, $"Eliminar {task.Title} e as respetivas subtarefas?", "Eliminar tarefa",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            var latest = await FreshTaskAsync(row);
            if (latest.UpdatedAt != task.UpdatedAt || latest.CalendarId != task.CalendarId)
                throw new InvalidOperationException("A tarefa foi alterada. Atualize e tente novamente.");
            await client!.DeleteTaskAsync(task.Id);
            Status.Text = "Tarefa eliminada.";
            await RefreshAfterSyncAsync();
        });
    }

    private async void RefreshAgenda_Click(object sender, RoutedEventArgs e) => await RefreshAgendaAsync();

    private async Task RefreshAgendaAsync()
    {
        if (busy || client is null) return;
        SetBusy(true);
        try { await LoadAgendaAsync(); }
        catch (Exception ex) { ClearAgenda(); Status.Text = "Falha ao atualizar o calendário: " + ex.Message; }
        finally { SetBusy(false); }
    }

    private async void NewEvent_Click(object sender, RoutedEventArgs e)
    {
        if (busy || client is null) return;
        SetBusy(true);
        try
        {
            var dialog = new NewAppointmentWindow(agendaCalendars, AgendaDate.SelectedDate ?? DateTime.Today,
                (AgendaFilter.SelectedItem as CalendarOption)?.Id) { Owner = this };
            if (dialog.ShowDialog() != true || dialog.Appointment is not { } appointment) return;
            await client.CreateAppointmentAsync(appointment);
            Status.Text = "Evento criado.";
            await RefreshAfterSyncAsync();
        }
        catch (Exception ex) { Status.Text = ex.Message; }
        finally { SetBusy(false); }
    }

    private static string Summary(OutlookSyncResult result) =>
        $"Criados: {result.Created}; atualizados: {result.Updated}; sem alterações: {result.Unchanged}; ignorados: {result.Skipped}.";

    private void Log(string text)
    {
        Status.Text = text;
        History.Items.Insert(0, $"{DateTime.Now:g} — {text}");
        while (History.Items.Count > 100) History.Items.RemoveAt(History.Items.Count - 1);
        SaveState();
    }

    private void StartAuto_Click(object sender, RoutedEventArgs e)
    {
        if (busy || client is null || confirmed is not { PickedFolder: false } profile) return;
        if (Interval.SelectedItem is not ComboBoxItem item || !int.TryParse(item.Tag?.ToString(), out var minutes)) return;
        var resume = ResumeSync.IsChecked == true && RememberSettings.IsChecked == true;
        if (MessageBox.Show(this, $"Sincronizar a pasta predefinida do Outlook com {profile.CalendarName} a cada {minutes} minutos enquanto a aplicação estiver aberta? Serão mantidos o intervalo relativo de datas e as definições de privacidade. Não serão efetuadas alterações no Outlook nem eliminações automáticas."
            + (resume ? "\n\nAutoriza também a retoma automática desta sincronização após reiniciar a aplicação com a sessão memorizada." : ""),
            "Ativar sincronização automática", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        resumeProfile = resume ? profile : null;
        timer.Interval = TimeSpan.FromMinutes(minutes);
        timer.Start();
        SetBusy(false);
        Log($"Sincronização automática ativada: {profile.CalendarName}, a cada {minutes} minutos.");
    }

    private void StopAuto_Click(object sender, RoutedEventArgs e)
    {
        StopAuto();
        Log("Sincronização automática parada. Um pedido já iniciado poderá terminar.");
    }

    private void StopAuto()
    {
        timer.Stop();
        resumeProfile = null;
        ResumeSync.IsChecked = false;
        if (client is not null) SaveState();
        SetBusy(busy);
    }

    private async void AutoTick(object? sender, EventArgs e)
    {
        if (!timer.IsEnabled || busy || client is null || confirmed is not { } profile) return;
        SetBusy(true);
        byte[]? data = null;
        try
        {
            var calendars = await client.CalendarsAsync();
            if (!calendars.Any(c => c.Id == profile.CalendarId && c.Owned && c.Subscription is null))
                throw new InvalidOperationException("O destino autorizado já não está disponível.");
            var today = DateTime.Today;
            var exported = await OutlookExporter.ExportAsync(today.AddDays(profile.FromDays), today.AddDays(profile.ToDays), false, profile.Details);
            if (exported is null) throw new InvalidOperationException("O Outlook não devolveu um calendário.");
            data = exported.Data;
            if (!timer.IsEnabled) return;
            if (exported.FolderKey != profile.FolderKey)
                throw new InvalidOperationException("A pasta do Outlook mudou. Confirme uma nova sincronização manual.");
            var result = await client.SyncOutlookAsync(profile.CalendarId, profile.FolderKey, data, preview: false);
            Log("Sincronização automática: " + Summary(result));
            await RefreshAfterSyncAsync();
        }
        catch (Exception ex)
        {
            StopAuto();
            Log("Sincronização automática parada devido a uma falha.");
            Status.Text = "Sincronização automática parada: " + ex.Message;
        }
        finally
        {
            if (data is not null) Array.Clear(data);
            SetBusy(false);
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Keep the app alive while an Outlook or HTTP operation is in progress.
        if (busy)
        {
            e.Cancel = true;
            return;
        }
        timer.Stop();
        agendaTimer.Stop();
        if (client is not null) SaveState();
        client?.Dispose();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        tray?.Dispose();
        tray = null;
        base.OnClosed(e);
    }
}
