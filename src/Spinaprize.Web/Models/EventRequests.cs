namespace Spinaprize.Web.Models;

public sealed record CreateMeetupEventRequest(
    string Name,
    DateOnly Date,
    string Location,
    string? LogoDataUrl);

public sealed record AddPrizeRequest(
    string Name,
    string SponsorName,
    string? SponsorLogoDataUrl,
    string? SponsorWebsiteUrl);

public sealed record RegisterAttendeeRequest(
    string ManualCode,
    string Name,
    string EmailAddress,
    bool PhotoConsentAccepted);

public enum RegistrationStatus
{
    Registered,
    AlreadyRegistered,
    EventNotFound,
    ConsentRequired,
    InvalidDetails
}

public sealed record AttendeeRegistrationResult(
    RegistrationStatus Status,
    string Message,
    Attendee? Attendee = null,
    MeetupEvent? MeetupEvent = null)
{
    public bool Succeeded => Status is RegistrationStatus.Registered or RegistrationStatus.AlreadyRegistered;
}
