using System.Security.Cryptography;
using Spinaprize.Web.Models;

namespace Spinaprize.Web.Services;

public sealed class SpinaprizeEventService
{
    private readonly object syncRoot = new();
    private ActiveMeetupEvent? currentEvent;

    public MeetupEvent? GetEvent()
    {
        lock (syncRoot)
        {
            return currentEvent?.ToSnapshot();
        }
    }

    public MeetupEvent? GetEventByManualCode(string? manualCode)
    {
        if (string.IsNullOrWhiteSpace(manualCode))
        {
            return null;
        }

        lock (syncRoot)
        {
            return CodesMatch(currentEvent?.ManualCode, manualCode)
                ? currentEvent?.ToSnapshot()
                : null;
        }
    }

    public bool IsManagerKeyValid(string? managerKey)
    {
        if (string.IsNullOrWhiteSpace(managerKey))
        {
            return false;
        }

        lock (syncRoot)
        {
            return CodesMatch(currentEvent?.ManagerKey, managerKey);
        }
    }

    public MeetupEvent CreateEvent(CreateMeetupEventRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Name);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Location);

        var activeEvent = new ActiveMeetupEvent(
            Guid.NewGuid(),
            request.Name.Trim(),
            request.Date,
            request.Location.Trim(),
            string.IsNullOrWhiteSpace(request.LogoDataUrl) ? null : request.LogoDataUrl,
            GenerateManualCode(),
            GenerateManagerKey());

        lock (syncRoot)
        {
            currentEvent = activeEvent;
            return currentEvent.ToSnapshot();
        }
    }

    public Prize AddPrize(AddPrizeRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Name);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.SponsorName);

        lock (syncRoot)
        {
            var activeEvent = currentEvent ?? throw new InvalidOperationException("Create a meetup event before adding prizes.");
            var prize = new Prize(
                Guid.NewGuid(),
                request.Name.Trim(),
                request.SponsorName.Trim(),
                string.IsNullOrWhiteSpace(request.SponsorLogoDataUrl) ? null : request.SponsorLogoDataUrl,
                string.IsNullOrWhiteSpace(request.SponsorWebsiteUrl) ? null : request.SponsorWebsiteUrl.Trim());

            activeEvent.Prizes.Add(prize);
            return prize;
        }
    }

    public bool RemovePrize(Guid prizeId)
    {
        lock (syncRoot)
        {
            if (currentEvent is null || currentEvent.Winners.Any(winner => winner.Prize.Id == prizeId))
            {
                return false;
            }

            return currentEvent.Prizes.RemoveAll(prize => prize.Id == prizeId) > 0;
        }
    }

    public MeetupEvent? SetWheelNameDisplayMode(WheelNameDisplayMode displayMode)
    {
        lock (syncRoot)
        {
            if (currentEvent is null)
            {
                return null;
            }

            currentEvent.WheelNameDisplayMode = displayMode;
            return currentEvent.ToSnapshot();
        }
    }

    public AttendeeRegistrationResult RegisterAttendee(RegisterAttendeeRequest request)
    {
        if (!request.PhotoConsentAccepted)
        {
            return new AttendeeRegistrationResult(
                RegistrationStatus.ConsentRequired,
                "Please accept the event photo consent before entering the draw.");
        }

        var name = request.Name.Trim();
        var emailAddress = request.EmailAddress.Trim();

        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(emailAddress))
        {
            return new AttendeeRegistrationResult(
                RegistrationStatus.InvalidDetails,
                "Enter both your name and email address to join the draw.");
        }

        lock (syncRoot)
        {
            if (currentEvent is null || !CodesMatch(currentEvent.ManualCode, request.ManualCode))
            {
                return new AttendeeRegistrationResult(
                    RegistrationStatus.EventNotFound,
                    "We could not find an open meetup with that six-digit code.");
            }

            var existingAttendee = currentEvent.Attendees.FirstOrDefault(attendee =>
                string.Equals(attendee.EmailAddress, emailAddress, StringComparison.OrdinalIgnoreCase));

            if (existingAttendee is not null)
            {
                return new AttendeeRegistrationResult(
                    RegistrationStatus.AlreadyRegistered,
                    "You are already entered for this prize draw.",
                    existingAttendee,
                    currentEvent.ToSnapshot());
            }

            var attendee = new Attendee(Guid.NewGuid(), name, emailAddress, DateTimeOffset.UtcNow, true);
            currentEvent.Attendees.Add(attendee);

            return new AttendeeRegistrationResult(
                RegistrationStatus.Registered,
                "You are in the draw. Good luck!",
                attendee,
                currentEvent.ToSnapshot());
        }
    }

    public PrizeWinner? DrawNextWinner()
    {
        lock (syncRoot)
        {
            if (currentEvent is null)
            {
                return null;
            }

            var nextPrize = GetNextPrize(currentEvent);
            var eligibleAttendees = GetEligibleAttendees(currentEvent);

            if (nextPrize is null || eligibleAttendees.Count == 0)
            {
                return null;
            }

            var attendee = eligibleAttendees[RandomNumberGenerator.GetInt32(eligibleAttendees.Count)];
            var winner = new PrizeWinner(Guid.NewGuid(), nextPrize, attendee, DateTimeOffset.UtcNow);
            currentEvent.Winners.Add(winner);

            return winner;
        }
    }

    public PrizeWinner? GetWinner(Guid winnerId)
    {
        lock (syncRoot)
        {
            return currentEvent?.Winners.FirstOrDefault(winner => winner.Id == winnerId);
        }
    }

    public void CloseEvent()
    {
        lock (syncRoot)
        {
            currentEvent = null;
        }
    }

    private static bool CodesMatch(string? storedCode, string submittedCode) =>
        string.Equals(storedCode, submittedCode.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string GenerateManualCode() =>
        RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    private static string GenerateManagerKey() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();

    private static Prize? GetNextPrize(ActiveMeetupEvent activeEvent) =>
        activeEvent.Prizes.FirstOrDefault(prize =>
            activeEvent.Winners.All(winner => winner.Prize.Id != prize.Id));

    private static IReadOnlyList<Attendee> GetEligibleAttendees(ActiveMeetupEvent activeEvent) =>
        activeEvent.Attendees
            .Where(attendee => activeEvent.Winners.All(winner => winner.Attendee.Id != attendee.Id))
            .ToArray();

    private sealed class ActiveMeetupEvent(
        Guid id,
        string name,
        DateOnly date,
        string location,
        string? logoDataUrl,
        string manualCode,
        string managerKey)
    {
        public Guid Id { get; } = id;

        public string Name { get; } = name;

        public DateOnly Date { get; } = date;

        public string Location { get; } = location;

        public string? LogoDataUrl { get; } = logoDataUrl;

        public string ManualCode { get; } = manualCode;

        public string ManagerKey { get; } = managerKey;

        public WheelNameDisplayMode WheelNameDisplayMode { get; set; } = WheelNameDisplayMode.Initials;

        public List<Prize> Prizes { get; } = [];

        public List<Attendee> Attendees { get; } = [];

        public List<PrizeWinner> Winners { get; } = [];

        public MeetupEvent ToSnapshot() =>
            new(
                Id,
                Name,
                Date,
                Location,
                LogoDataUrl,
                ManualCode,
                ManagerKey,
                WheelNameDisplayMode,
                Prizes.ToArray(),
                Attendees.ToArray(),
                Winners.ToArray());
    }
}
