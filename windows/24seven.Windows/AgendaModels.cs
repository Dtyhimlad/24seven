namespace TwentyFourSeven.Windows;

internal sealed record Appointment(Guid Id, Guid CalendarId, string Title, string? Description,
    string? Location, DateTimeOffset Start, DateTimeOffset? End, bool AllDay, bool Recurring, string? InvitationStatus,
    Guid? CategoryId, string? Recurrence, string? TimeZone, string? OrganizerEmail,
    IReadOnlyList<AgendaGuest>? Attendees, Guid? SeriesMasterId, DateTimeOffset? RecurrenceId,
    bool OutlookManaged, IReadOnlyList<AgendaReminder>? Reminders);
internal sealed record AgendaGuest(string Email, string? Name);
internal sealed record AgendaReminder(int MinutesBefore, string Channel);
internal sealed record AgendaTask(Guid Id, Guid CalendarId, string Title, string? Notes,
    DateTimeOffset? Due, bool DueAllDay, string Status, string? TimeZone, string? Priority, Guid? ParentId, int SortOrder, DateTimeOffset UpdatedAt, IReadOnlyList<AgendaReminder>? Reminders);
internal sealed record AgendaRow(string Calendar, string Title, string When, string? Location, string? Description,
    Guid CalendarId, DateTime SortDate, Appointment Source);
internal sealed record TaskRow(string Calendar, string Title, string When, string Status, string? Notes,
    Guid CalendarId, AgendaTask Source);
internal sealed record NewAppointment(Guid CalendarId, string Title, string? Description, string? Location,
    DateTimeOffset Start, DateTimeOffset End, bool AllDay);
internal sealed record TaskDraft(Guid CalendarId, string Title, string? Notes, DateTimeOffset? Due, bool DueAllDay);

internal static class AgendaDates
{
    // All-day dates are calendar dates, not instants to convert to the PC's timezone.
    public static DateTime Display(DateTimeOffset value, bool allDay) =>
        allDay ? value.UtcDateTime.Date : value.LocalDateTime;

    public static string Label(DateTimeOffset value, bool allDay) =>
        Display(value, allDay).ToString(allDay ? "dd/MM/yyyy" : BrandTheme.Use24HourClock ? "dd/MM/yyyy HH:mm" : "dd/MM/yyyy h:mm tt", System.Globalization.CultureInfo.GetCultureInfo("pt-PT"));

    public static DateTimeOffset AtLocal(DateTime date, TimeSpan time)
    {
        var local = DateTime.SpecifyKind(date.Date + time, DateTimeKind.Unspecified);
        var zone = TimeZoneInfo.Local;
        if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local))
            throw new ArgumentException("Choose a time outside the daylight-saving transition.");
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
}
