namespace Spinaprize.Web.Models;

public sealed record MeetupEvent(
    Guid Id,
    string Name,
    DateOnly Date,
    string Location,
    string? LogoDataUrl,
    string ManualCode,
    string ManagerKey,
    string? OrganizerRecoveryCode,
    WheelNameDisplayMode WheelNameDisplayMode,
    bool AllowRepeatWinners,
    bool DrawSettingsReviewed,
    IReadOnlyList<Prize> Prizes,
    IReadOnlyList<Attendee> Attendees,
    IReadOnlyList<PrizeWinner> Winners)
{
    public Prize? NextPrize =>
        Prizes.FirstOrDefault(prize => Winners.All(winner => winner.Prize.Id != prize.Id));

    public IReadOnlyList<Attendee> EligibleAttendees =>
        AllowRepeatWinners
            ? Attendees.ToArray()
            : Attendees
                .Where(attendee => Winners.All(winner => winner.Attendee.Id != attendee.Id))
                .ToArray();

    public bool HasStartedDrawing => Winners.Count > 0;

    public bool AllPrizesDrawn => Prizes.Count > 0 && NextPrize is null;
}
