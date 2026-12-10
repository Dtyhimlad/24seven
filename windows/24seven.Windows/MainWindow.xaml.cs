using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace TwentyFourSeven.Windows;

public partial class MainWindow : Window
{
    private ServerClient? client;
    private bool busy;
    private readonly DispatcherTimer timer = new();
    private SyncProfile? confirmed;
    private sealed record SyncProfile(Guid CalendarId, string CalendarName, string FolderKey, int FromDays, int ToDays, bool Details, bool PickedFolder);

    public MainWindow()
    {
        InitializeComponent();
        FromDate.SelectedDate = DateTime.Today.AddDays(-30);
        ToDate.SelectedDate = DateTime.Today.AddMonths(6);
        timer.Tick += AutoTick;
    }

    private void SetBusy(bool value)
    {
        busy = value;
        ConnectButton.IsEnabled = !value && client is null;
        DisconnectButton.IsEnabled = !value && client is not null;
        ImportButton.IsEnabled = !value && client is not null && !timer.IsEnabled;
        StartAutoButton.IsEnabled = !value && !timer.IsEnabled && client is not null && confirmed is { PickedFolder: false };
        StopAutoButton.IsEnabled = timer.IsEnabled;
        Interval.IsEnabled = !value && !timer.IsEnabled;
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
            Status.Text = "Connecting…";
            pending = new ServerClient(ServerAddress.Text);
            var password = Password.Password;
            Password.Clear();
            await pending.LoginAsync(Email.Text.Trim(), password);
            var calendars = await pending.CalendarsAsync();
            client = pending;
            pending = null;
            Destination.ItemsSource = calendars;
            // Do not auto-select a destination; prevent accidental imports to Personal.
            Destination.SelectedIndex = -1;
            Status.Text = calendars.Count == 0 ? "No owned writable calendars found. Create one on the web first." : "Connected. Select a destination calendar.";
        }
        catch (Exception ex)
        {
            Status.Text = ex.Message;
            if (pending is not null)
            {
                try { await pending.SignOutAsync(); } catch { /* local session will be discarded */ }
                pending.Dispose();
            }
        }
        finally { Password.Clear(); SetBusy(false); }
    }

    private async void Disconnect_Click(object sender, RoutedEventArgs e)
    {
        if (busy || client is null) return;
        StopAuto();
        confirmed = null;
        SetBusy(true);
        try { await client.SignOutAsync(); Status.Text = "Signed out."; }
        catch { Status.Text = "Local session cleared. Server logout could not be confirmed."; }
        finally
        {
            client.Dispose();
            client = null;
            Destination.ItemsSource = null;
            SetBusy(false);
        }
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        if (busy || client is null || timer.IsEnabled) return;
        if (Destination.SelectedItem is not CalendarOption destination)
        {
            Status.Text = "Select the destination calendar.";
            return;
        }
        if (FromDate.SelectedDate is not { } from || ToDate.SelectedDate is not { } to
            || to.Date < from.Date || (to.Date - from.Date).TotalDays > 366)
        {
            Status.Text = "Select an ordered date range of at most 367 days (inclusive).";
            return;
        }
        var pick = SelectFolder.IsChecked == true;
        var details = FullDetails.IsChecked == true;
        SetBusy(true);
        byte[]? data = null;
        try
        {
            Status.Text = "Exporting from Outlook…";
            var exported = await OutlookExporter.ExportAsync(from, to, pick, details);
            if (exported is null) { Status.Text = "Export cancelled."; return; }
            data = exported.Data;
            var message = $"Source: {exported.FolderName}\nRange: {from:d} – {to:d}\nDestination: {destination.Name}\nServer: {ServerAddress.Text}\nSize: {data.Length:N0} bytes\n\n"
                + (details ? "Non-private appointment descriptions and locations may be included. " : "Subjects and availability will be included. ")
                + "Private appointments may appear as busy slots. Send to your server for a preview (no database changes)?";
            if (MessageBox.Show(this, message, "Confirm Outlook preview", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                Status.Text = "Sync cancelled; nothing sent.";
                return;
            }
            var preview = await client.SyncOutlookAsync(destination.Id, exported.FolderKey, data, preview: true);
            if (MessageBox.Show(this, Summary(preview) + "\n\nApply these changes? Missing events are not deleted.", "Apply Outlook sync", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                Status.Text = "Preview only; nothing saved.";
                return;
            }
            var result = await client.SyncOutlookAsync(destination.Id, exported.FolderKey, data, preview: false);
            confirmed = new SyncProfile(destination.Id, destination.Name, exported.FolderKey,
                (from.Date - DateTime.Today).Days, (to.Date - DateTime.Today).Days, details, pick);
            Log(Summary(result));
        }
        catch (Exception ex) { Status.Text = ex.Message; }
        finally
        {
            if (data is not null) Array.Clear(data);
            SetBusy(false);
        }
    }

    private static string Summary(OutlookSyncResult result) =>
        $"Created: {result.Created}; updated: {result.Updated}; unchanged: {result.Unchanged}; skipped: {result.Skipped}.";

    private void Log(string text)
    {
        Status.Text = text;
        History.Items.Insert(0, $"{DateTime.Now:g} — {text}");
        while (History.Items.Count > 100) History.Items.RemoveAt(History.Items.Count - 1);
    }

    private void StartAuto_Click(object sender, RoutedEventArgs e)
    {
        if (busy || client is null || confirmed is not { PickedFolder: false } profile) return;
        if (Interval.SelectedItem is not ComboBoxItem item || !int.TryParse(item.Tag?.ToString(), out var minutes)) return;
        if (MessageBox.Show(this, $"Synchronize the confirmed Outlook default folder to {profile.CalendarName} every {minutes} minutes while this app is open? The same rolling date offsets and privacy settings will be used. No Outlook writes or automatic deletions.",
            "Enable automatic sync", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        timer.Interval = TimeSpan.FromMinutes(minutes);
        timer.Start();
        SetBusy(false);
        Log($"Automatic sync enabled: {profile.CalendarName}, every {minutes} minutes.");
    }

    private void StopAuto_Click(object sender, RoutedEventArgs e)
    {
        StopAuto();
        Log("Automatic sync stopped. An already-running request may finish.");
    }

    private void StopAuto()
    {
        timer.Stop();
        SetBusy(busy);
    }

    private async void AutoTick(object? sender, EventArgs e)
    {
        if (!timer.IsEnabled || busy || client is null || confirmed is not { } profile) return;
        SetBusy(true);
        byte[]? data = null;
        try
        {
            var today = DateTime.Today;
            var exported = await OutlookExporter.ExportAsync(today.AddDays(profile.FromDays), today.AddDays(profile.ToDays), false, profile.Details);
            if (exported is null) throw new InvalidOperationException("Outlook did not return a calendar.");
            data = exported.Data;
            if (!timer.IsEnabled) return;
            if (exported.FolderKey != profile.FolderKey)
                throw new InvalidOperationException("The Outlook folder changed. Confirm a new manual sync.");
            var result = await client.SyncOutlookAsync(profile.CalendarId, profile.FolderKey, data, preview: false);
            Log("Automatic sync: " + Summary(result));
        }
        catch (Exception ex)
        {
            StopAuto();
            Log("Automatic sync stopped: " + ex.Message);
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
        client?.Dispose();
        base.OnClosing(e);
    }
}
