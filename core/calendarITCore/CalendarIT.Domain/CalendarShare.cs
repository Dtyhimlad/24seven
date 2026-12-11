namespace CalendarIT.Domain;

/// <summary>A grant to an existing account; ownership remains on Calendar.</summary>
public sealed class CalendarShare
{
    public Guid CalendarId { get; set; }
    public Guid UserId { get; set; }
    public bool CanEdit { get; set; }
}
