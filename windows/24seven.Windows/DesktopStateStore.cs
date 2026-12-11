using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace TwentyFourSeven.Windows;

internal sealed record DesktopState(string Server, string Email, Tokens? Session, int IntervalIndex,
    bool IncludeDetails, bool ChooseFolder, List<string> History, bool MinimizeToTray = false,
    SyncProfile? ResumeProfile = null, bool DesktopReminders = false);

internal sealed record SyncProfile(Guid CalendarId, string CalendarName, string FolderKey,
    int FromDays, int ToDays, bool Details, bool PickedFolder);

/// <summary>Opt-in local state protected by the current Windows user's DPAPI key.
/// Never stores the password, calendar content or the source export.</summary>
internal static class DesktopStateStore
{
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "24seven");
    private static readonly string FilePath = Path.Combine(DirectoryPath, "desktop-state.dat");

    public static DesktopState? Load()
    {
        if (!File.Exists(FilePath)) return null;
        var encrypted = File.ReadAllBytes(FilePath);
        var plain = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
        try { return JsonSerializer.Deserialize<DesktopState>(plain); }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    public static void Save(DesktopState state)
    {
        Directory.CreateDirectory(DirectoryPath);
        var plain = JsonSerializer.SerializeToUtf8Bytes(state);
        var temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var encrypted = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(temporary, encrypted);
            File.Move(temporary, FilePath, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public static void Clear()
    {
        if (File.Exists(FilePath)) File.Delete(FilePath);
    }
}
