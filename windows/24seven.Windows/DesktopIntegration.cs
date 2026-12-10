using System.IO;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace TwentyFourSeven.Windows;

/// <summary>Optional local-user desktop integrations. No service, scheduled task, or elevated access.</summary>
internal sealed class TrayIntegration : IDisposable
{
    private readonly Forms.NotifyIcon icon;
    private readonly Forms.ContextMenuStrip menu;
    private readonly Forms.ToolStripMenuItem stop;

    public TrayIntegration(Action show, Action stopSync, Action exit)
    {
        menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir 24seven", null, (_, _) => show());
        stop = new Forms.ToolStripMenuItem("Parar sincronização Outlook", null, (_, _) => stopSync());
        menu.Items.Add(stop);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => exit());
        icon = new Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = "24seven",
            ContextMenuStrip = menu,
            Visible = false,
        };
        icon.DoubleClick += (_, _) => show();
    }

    public void SetState(bool enabled, bool syncing)
    {
        stop.Enabled = syncing;
        icon.Text = syncing ? "24seven — sincronização Outlook ativa" : "24seven";
        icon.Visible = enabled;
    }

    public void Notify(string message)
    {
        if (!icon.Visible) return;
        icon.ShowBalloonTip(5000, "24seven", message, Forms.ToolTipIcon.Info);
    }

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
        menu.Dispose();
    }
}

internal static class WindowsStartup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "24seven.Windows";

    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string;
        }
    }

    public static void SetEnabled(bool enabled)
    {
        if (!enabled)
        {
            using var existing = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            existing?.DeleteValue(ValueName, throwOnMissingValue: false);
            return;
        }

        var executable = Environment.ProcessPath;
        if (executable is null || !File.Exists(executable) ||
            !string.Equals(Path.GetFileName(executable), "24seven.Windows.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("O arranque automático requer o executável 24seven.Windows.exe.");
        // The value runs only this installed executable, without credentials or calendar arguments.
        using var key = Registry.CurrentUser.CreateSubKey(RunKey)
            ?? throw new InvalidOperationException("Não foi possível abrir as definições de arranque do Windows.");
        key.SetValue(ValueName, "\"" + executable + "\"", RegistryValueKind.String);
    }
}
