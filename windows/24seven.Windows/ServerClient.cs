using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace TwentyFourSeven.Windows;

internal sealed record Tokens(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken, DateTimeOffset RefreshTokenExpiresAt);
internal sealed record CalendarOption(Guid Id, string Name, string? AccessRole, object? Subscription, Guid? DefaultCategoryId = null)
{
    public bool Owned => AccessRole is null or "owner";
    public bool Writable => Subscription is null && (Owned || AccessRole == "editor");
    public string Label => Name + (Subscription is not null ? " (subscrição)" : AccessRole switch
    {
        "reader" => " (partilhado, leitura)",
        "editor" => " (partilhado, edição)",
        _ => "",
    });
}
internal sealed record DesktopDueReminder(Guid ReminderId, DateTimeOffset OccurrenceStartUtc, string Title, string? Location, bool AllDay, DateTimeOffset? SnoozedUntil);
internal sealed record DesktopDueResponse(IReadOnlyList<DesktopDueReminder> Items);
internal sealed record OutlookSyncResult(int Created, int Updated, int Unchanged, int Skipped, bool Preview);

internal sealed class ServerClient : IDisposable
{
    private readonly HttpClient http;
    private Tokens? tokens;
    public Tokens? Session => tokens;
    public event Action? SessionChanged;

    public ServerClient(string address)
    {
        if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo)
            || uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            throw new ArgumentException("Introduza o endereço HTTPS base do servidor 24seven.");

        // Do not forward credentials or calendar content to a redirected host.
        http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = uri,
            Timeout = TimeSpan.FromSeconds(90),
        };
    }

    public async Task LoginAsync(string email, string password)
    {
        using var response = await http.PostAsJsonAsync("api/auth/login", new { email, password });
        Check(response);
        tokens = await response.Content.ReadFromJsonAsync<Tokens>()
            ?? throw new InvalidOperationException("O servidor não devolveu uma sessão.");
        SessionChanged?.Invoke();
    }

    public async Task ResumeAsync(Tokens saved)
    {
        if (saved.RefreshTokenExpiresAt <= DateTimeOffset.UtcNow)
            throw new InvalidOperationException("A sessão memorizada expirou. Ligue novamente.");
        tokens = saved;
        await EnsureSessionAsync();
    }

    public async Task<IReadOnlyList<CalendarOption>> CalendarsAsync()
    {
        await EnsureSessionAsync();
        using var request = Authorized(HttpMethod.Get, "api/calendars");
        using var response = await http.SendAsync(request);
        Check(response);
        var calendars = await response.Content.ReadFromJsonAsync<List<CalendarOption>>() ?? [];
        return calendars;
    }

    public async Task<IReadOnlyList<Appointment>> EventsAsync(DateTimeOffset from, DateTimeOffset to)
    {
        await EnsureSessionAsync();
        var url = $"api/events?from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}";
        using var request = Authorized(HttpMethod.Get, url);
        using var response = await http.SendAsync(request);
        Check(response);
        return await response.Content.ReadFromJsonAsync<List<Appointment>>() ?? [];
    }

    public async Task<IReadOnlyList<AgendaTask>> TasksAsync(bool includeDone = false)
    {
        await EnsureSessionAsync();
        using var request = Authorized(HttpMethod.Get, "api/tasks?includeDone=" + (includeDone ? "true" : "false"));
        using var response = await http.SendAsync(request);
        Check(response);
        return await response.Content.ReadFromJsonAsync<List<AgendaTask>>() ?? [];
    }

    public async Task CreateAppointmentAsync(NewAppointment appointment)
    {
        await EnsureSessionAsync();
        using var request = Authorized(HttpMethod.Post, "api/events");
        request.Content = JsonContent.Create(appointment);
        using var response = await http.SendAsync(request);
        Check(response);
    }

    public Task<DesktopDueResponse> DueRemindersAsync(DateTimeOffset since) => ReadAsync<DesktopDueResponse>("api/reminders/due?sinceUtc=" + Uri.EscapeDataString(since.ToString("O")));

    public Task<ProfileAppearance> AppearanceAsync() => ReadAsync<ProfileAppearance>("api/profile");
    public async Task<IReadOnlyList<DesktopCategory>> CategoriesAsync() =>
        await ReadAsync<List<DesktopCategory>>("api/categories");

    public Task<Appointment> AppointmentAsync(Guid id) => ReadAsync<Appointment>($"api/events/{id:D}");
    public Task<AgendaTask> TaskAsync(Guid id) => ReadAsync<AgendaTask>($"api/tasks/{id:D}");

    private async Task<T> ReadAsync<T>(string path) where T : class
    {
        await EnsureSessionAsync();
        using var request = Authorized(HttpMethod.Get, path);
        using var response = await http.SendAsync(request);
        Check(response);
        return await response.Content.ReadFromJsonAsync<T>() ?? throw new InvalidOperationException("O servidor não devolveu o recurso.");
    }

    private async Task WriteAsync(HttpMethod method, string path, object? body = null)
    {
        await EnsureSessionAsync();
        using var request = Authorized(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request);
        Check(response);
    }

    public Task UpdateAppointmentAsync(Appointment original, NewAppointment edit) =>
        WriteAsync(HttpMethod.Put, $"api/events/{original.Id:D}", new
        {
            edit.Title, edit.Description, edit.Location, edit.Start, edit.End, edit.AllDay,
            original.CategoryId, original.Recurrence, original.TimeZone
            // No attendee or reminder field: preserve both on the server.
        });

    public Task DeleteAppointmentAsync(Guid id) => WriteAsync(HttpMethod.Delete, $"api/events/{id:D}");

    public Task CreateTaskAsync(TaskDraft draft) => WriteAsync(HttpMethod.Post, "api/tasks", draft);

    public Task UpdateTaskAsync(AgendaTask original, TaskDraft draft) =>
        WriteAsync(HttpMethod.Put, $"api/tasks/{original.Id:D}", new
        {
            draft.Title, draft.Notes, draft.Due, draft.DueAllDay,
            original.Priority, original.ParentId, original.SortOrder, original.TimeZone
        });

    public Task SetTaskDoneAsync(Guid id, bool done) => WriteAsync(HttpMethod.Put, $"api/tasks/{id:D}/done", new { done });
    public Task DeleteTaskAsync(Guid id) => WriteAsync(HttpMethod.Delete, $"api/tasks/{id:D}");

    public async Task<OutlookSyncResult> SyncOutlookAsync(Guid calendarId, string folderKey, byte[] ics, bool preview)
    {
        await EnsureSessionAsync();
        using var request = Authorized(HttpMethod.Post, $"api/calendars/{calendarId:D}/outlook?folderKey={Uri.EscapeDataString(folderKey)}&preview={(preview ? "true" : "false")}");
        request.Content = new ByteArrayContent(ics);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("text/calendar");
        using var response = await http.SendAsync(request);
        Check(response);
        return await response.Content.ReadFromJsonAsync<OutlookSyncResult>()
            ?? throw new InvalidOperationException("O servidor não devolveu o resultado da sincronização.");
    }

    public async Task SignOutAsync()
    {
        var current = tokens;
        tokens = null;
        if (current is null) return;
        using var response = await http.PostAsJsonAsync("api/auth/logout", new { refreshToken = current.RefreshToken });
        Check(response);
    }

    private async Task EnsureSessionAsync()
    {
        if (tokens is null) throw new InvalidOperationException("Ligue primeiro ao servidor.");
        if (tokens.AccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1)) return;
        using var response = await http.PostAsJsonAsync("api/auth/refresh", new { refreshToken = tokens.RefreshToken });
        Check(response);
        tokens = await response.Content.ReadFromJsonAsync<Tokens>()
            ?? throw new InvalidOperationException("O servidor não devolveu uma sessão.");
        SessionChanged?.Invoke();
    }

    private HttpRequestMessage Authorized(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);
        return request;
    }

    private static void Check(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new InvalidOperationException("A autenticação falhou ou a sessão expirou. Ligue novamente.");
        throw new HttpRequestException($"O servidor devolveu HTTP {(int)response.StatusCode}.");
    }

    public void Dispose()
    {
        tokens = null;
        http.Dispose();
    }
}
