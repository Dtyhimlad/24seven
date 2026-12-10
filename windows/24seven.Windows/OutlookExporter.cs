using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;

namespace TwentyFourSeven.Windows;

internal sealed record OutlookExport(string FolderName, string FolderKey, byte[] Data);

internal static class OutlookExporter
{
    private const int MaxBytes = 10 * 1024 * 1024;

    // Outlook's automation object model is COM/STA. Do not run this on a thread-pool MTA.
    // The operation is initiated interactively; Outlook may show a folder/profile prompt.
    public static Task<OutlookExport?> ExportAsync(DateTime start, DateTime end, bool chooseFolder, bool fullDetails)
    {
        var completion = new TaskCompletionSource<OutlookExport?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { completion.SetResult(Export(start, end, chooseFolder, fullDetails)); }
            catch (Exception ex) { completion.SetException(ex); }
        }) { IsBackground = true, Name = "Outlook calendar export" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }

    private static OutlookExport? Export(DateTime start, DateTime end, bool chooseFolder, bool fullDetails)
    {
        var type = Type.GetTypeFromProgID("Outlook.Application")
            ?? throw new InvalidOperationException("O Outlook clássico não está instalado ou registado. O novo Outlook não é suportado por este importador.");
        object? app = null, session = null, folder = null, exporter = null;
        var path = Path.Combine(Path.GetTempPath(), $"24seven-{Guid.NewGuid():N}.ics");
        try
        {
            app = Activator.CreateInstance(type) ?? throw new InvalidOperationException("Não foi possível iniciar o Outlook.");
            session = ((dynamic)app).GetNamespace("MAPI");
            folder = chooseFolder ? ((dynamic)session).PickFolder() : ((dynamic)session).GetDefaultFolder(9); // olFolderCalendar
            if (folder is null) return null;
            if ((int)((dynamic)folder).DefaultItemType != 1) // olAppointmentItem
                throw new InvalidOperationException("Selecione uma pasta de calendário do Outlook.");

            string name = ((dynamic)folder).Name;
            string storeId = ((dynamic)folder).StoreID;
            string entryId = ((dynamic)folder).EntryID;
            if (string.IsNullOrWhiteSpace(storeId) || string.IsNullOrWhiteSpace(entryId))
                throw new InvalidOperationException("O Outlook não forneceu um identificador estável da pasta.");
            var folderKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(storeId + ":" + entryId)));
            exporter = ((dynamic)folder).GetCalendarExporter();
            dynamic calendar = exporter;
            calendar.IncludeWholeCalendar = false;
            calendar.StartDate = start.Date;
            calendar.EndDate = end.Date;
            calendar.CalendarDetail = fullDetails ? 2 : 1; // olFullDetails / olFreeBusyAndSubject
            calendar.IncludeAttachments = false;
            calendar.IncludePrivateDetails = false;
            calendar.RestrictToWorkingHours = false;
            calendar.SaveAsICal(path);

            if (new FileInfo(path).Length > MaxBytes)
                throw new InvalidOperationException("A exportação excede o limite de 10 MB. Selecione um intervalo de datas menor.");
            return new OutlookExport(name, folderKey, File.ReadAllBytes(path));
        }
        catch (COMException ex)
        {
            throw new InvalidOperationException($"A exportação Outlook falhou (0x{ex.HResult:X8}). Abra o Outlook clássico com o perfil local e tente novamente.", ex);
        }
        finally
        {
            Release(exporter);
            Release(folder);
            Release(session);
            Release(app); // never call Outlook.Quit or modify the profile
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static void Release(object? value)
    {
        if (value is not null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }
}
