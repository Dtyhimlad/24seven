using System.Windows;

namespace TwentyFourSeven.Windows;

public partial class MainWindow : Window
{
    private ServerClient? client;
    private bool busy;

    public MainWindow()
    {
        InitializeComponent();
        FromDate.SelectedDate = DateTime.Today.AddDays(-30);
        ToDate.SelectedDate = DateTime.Today.AddMonths(6);
    }

    private void SetBusy(bool value)
    {
        busy = value;
        ConnectButton.IsEnabled = !value && client is null;
        DisconnectButton.IsEnabled = !value && client is not null;
        ImportButton.IsEnabled = !value && client is not null;
        ServerAddress.IsEnabled = !value && client is null;
        Email.IsEnabled = !value && client is null;
        Password.IsEnabled = !value && client is null;
        Destination.IsEnabled = !value;
        FromDate.IsEnabled = !value;
        ToDate.IsEnabled = !value;
        SelectFolder.IsEnabled = !value;
        FullDetails.IsEnabled = !value;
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
        if (busy || client is null) return;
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
                + "Private appointments may appear as busy slots. Existing UIDs are skipped; this is not update sync. Send now?";
            if (MessageBox.Show(this, message, "Confirm Outlook import", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                Status.Text = "Import cancelled; nothing sent.";
                return;
            }
            var result = await client.ImportAsync(destination.Id, data);
            Status.Text = $"Imported: {result.Imported}; skipped: {result.Skipped}. Outlook was not modified.";
        }
        catch (Exception ex) { Status.Text = ex.Message; }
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
        client?.Dispose();
        base.OnClosing(e);
    }
}
