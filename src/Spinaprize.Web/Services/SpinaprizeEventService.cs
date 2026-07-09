using System.Security.Cryptography;
using System.Text.Json;
using Spinaprize.Web.Models;

namespace Spinaprize.Web.Services;

public sealed class SpinaprizeEventService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly object syncRoot = new();
    private readonly string? storagePath;
    private ActiveMeetupEvent? currentEvent;

    public event EventHandler? EventChanged;

    public SpinaprizeEventService()
    {
    }

    public SpinaprizeEventService(IHostEnvironment environment)
        : this(Path.Combine(environment.ContentRootPath, "App_Data", "spinaprize-event.json"))
    {
    }

    public SpinaprizeEventService(string? storagePath)
    {
        this.storagePath = storagePath;
        currentEvent = LoadEvent(storagePath);
    }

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
            return ManualCodesMatch(currentEvent?.ManualCode, manualCode)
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
            return ManagerKeysMatch(currentEvent?.ManagerKey, managerKey);
        }
    }

    public string? GetManagerKeyForRecovery(string? organizerRecoveryCode, string? eventName)
    {
        if (string.IsNullOrWhiteSpace(organizerRecoveryCode) || string.IsNullOrWhiteSpace(eventName))
        {
            return null;
        }

        lock (syncRoot)
        {
            if (currentEvent is null
                || !OrganizerRecoveryCodesMatch(currentEvent.OrganizerRecoveryCode, organizerRecoveryCode)
                || !EventNamesMatch(currentEvent.Name, eventName))
            {
                return null;
            }

            return currentEvent.ManagerKey;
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
            GenerateManagerKey(),
            GenerateOrganizerRecoveryCode());

        MeetupEvent snapshot;
        lock (syncRoot)
        {
            if (currentEvent is not null)
            {
                throw new InvalidOperationException("Close the active meetup event before creating another draw.");
            }

            currentEvent = activeEvent;
            SaveCurrentEvent();
            snapshot = currentEvent.ToSnapshot();
        }

        NotifyEventChanged();
        return snapshot;
    }

    public Prize AddPrize(AddPrizeRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Name);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.SponsorName);

        Prize prize;
        lock (syncRoot)
        {
            var activeEvent = currentEvent ?? throw new InvalidOperationException("Create a meetup event before adding prizes.");
            prize = new Prize(
                Guid.NewGuid(),
                request.Name.Trim(),
                request.SponsorName.Trim(),
                string.IsNullOrWhiteSpace(request.SponsorLogoDataUrl) ? null : request.SponsorLogoDataUrl,
                string.IsNullOrWhiteSpace(request.SponsorWebsiteUrl) ? null : request.SponsorWebsiteUrl.Trim());

            activeEvent.Prizes.Add(prize);
            SaveCurrentEvent();
        }

        NotifyEventChanged();
        return prize;
    }

    public bool RemovePrize(Guid prizeId)
    {
        var removed = false;
        lock (syncRoot)
        {
            if (currentEvent is null || currentEvent.Winners.Any(winner => winner.Prize.Id == prizeId))
            {
                return false;
            }

            removed = currentEvent.Prizes.RemoveAll(prize => prize.Id == prizeId) > 0;
            if (removed)
            {
                SaveCurrentEvent();
            }
        }

        if (removed)
        {
            NotifyEventChanged();
        }

        return removed;
    }

    public MeetupEvent? SetWheelNameDisplayMode(WheelNameDisplayMode displayMode)
    {
        MeetupEvent? snapshot;
        lock (syncRoot)
        {
            if (currentEvent is null)
            {
                return null;
            }

            currentEvent.WheelNameDisplayMode = displayMode;
            SaveCurrentEvent();
            snapshot = currentEvent.ToSnapshot();
        }

        NotifyEventChanged();
        return snapshot;
    }

    public MeetupEvent? SetAllowRepeatWinners(bool allowRepeatWinners)
    {
        MeetupEvent? snapshot;
        var changed = false;
        lock (syncRoot)
        {
            if (currentEvent is null)
            {
                return null;
            }

            changed = currentEvent.AllowRepeatWinners != allowRepeatWinners;
            currentEvent.AllowRepeatWinners = allowRepeatWinners;
            if (changed)
            {
                SaveCurrentEvent();
            }

            snapshot = currentEvent.ToSnapshot();
        }

        if (changed)
        {
            NotifyEventChanged();
        }

        return snapshot;
    }

    public MeetupEvent? MarkDrawSettingsReviewed()
    {
        MeetupEvent? snapshot;
        var changed = false;
        lock (syncRoot)
        {
            if (currentEvent is null)
            {
                return null;
            }

            changed = !currentEvent.DrawSettingsReviewed;
            currentEvent.DrawSettingsReviewed = true;
            if (changed)
            {
                SaveCurrentEvent();
            }

            snapshot = currentEvent.ToSnapshot();
        }

        if (changed)
        {
            NotifyEventChanged();
        }

        return snapshot;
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

        AttendeeRegistrationResult result;
        var registeredNewAttendee = false;
        lock (syncRoot)
        {
            if (currentEvent is null || !ManualCodesMatch(currentEvent.ManualCode, request.ManualCode))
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
                    "That email address is already entered for this prize draw.",
                    existingAttendee,
                    currentEvent.ToSnapshot());
            }

            var attendee = new Attendee(Guid.NewGuid(), name, emailAddress, DateTimeOffset.UtcNow, true);
            currentEvent.Attendees.Add(attendee);
            SaveCurrentEvent();
            registeredNewAttendee = true;

            result = new AttendeeRegistrationResult(
                RegistrationStatus.Registered,
                "You are in the draw. Good luck!",
                attendee,
                currentEvent.ToSnapshot());
        }

        if (registeredNewAttendee)
        {
            NotifyEventChanged();
        }

        return result;
    }

    public PrizeWinner? DrawNextWinner()
    {
        PrizeWinner? winner;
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
            winner = new PrizeWinner(Guid.NewGuid(), nextPrize, attendee, DateTimeOffset.UtcNow);
            currentEvent.Winners.Add(winner);
            SaveCurrentEvent();
        }

        NotifyEventChanged();
        return winner;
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
        var hadEvent = false;
        lock (syncRoot)
        {
            hadEvent = currentEvent is not null;
            currentEvent = null;
            DeleteStoredEvent();
        }

        if (hadEvent)
        {
            NotifyEventChanged();
        }
    }

    public static string NormalizeManualCode(string? manualCode) =>
        string.IsNullOrWhiteSpace(manualCode)
            ? string.Empty
            : string.Concat(manualCode.Where(character => character is >= '0' and <= '9'));

    private static bool ManualCodesMatch(string? storedCode, string submittedCode) =>
        !string.IsNullOrWhiteSpace(storedCode)
        && string.Equals(NormalizeManualCode(storedCode), NormalizeManualCode(submittedCode), StringComparison.Ordinal);

    private static bool ManagerKeysMatch(string? storedKey, string submittedKey) =>
        !string.IsNullOrWhiteSpace(storedKey)
        && string.Equals(storedKey, submittedKey.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool OrganizerRecoveryCodesMatch(string? storedCode, string submittedCode) =>
        !string.IsNullOrWhiteSpace(storedCode)
        && string.Equals(NormalizeManualCode(storedCode), NormalizeManualCode(submittedCode), StringComparison.Ordinal);

    private static bool EventNamesMatch(string storedName, string submittedName) =>
        string.Equals(NormalizeEventName(storedName), NormalizeEventName(submittedName), StringComparison.OrdinalIgnoreCase);

    private static string NormalizeEventName(string value) =>
        string.Join(' ', value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    private static string GenerateManualCode() =>
        RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    private static string GenerateManagerKey() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();

    private static string GenerateOrganizerRecoveryCode() =>
        RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8");

    private static ActiveMeetupEvent? LoadEvent(string? storagePath)
    {
        if (string.IsNullOrWhiteSpace(storagePath) || !File.Exists(storagePath))
        {
            return null;
        }

        try
        {
            using var source = File.OpenRead(storagePath);
            var snapshot = JsonSerializer.Deserialize<MeetupEvent>(source, JsonOptions)
                ?? throw new InvalidOperationException($"The stored Spinaprize event at '{storagePath}' is empty.");

            return ActiveMeetupEvent.FromSnapshot(snapshot);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"The stored Spinaprize event at '{storagePath}' could not be read.", exception);
        }
    }

    private void SaveCurrentEvent()
    {
        if (storagePath is null || currentEvent is null)
        {
            return;
        }

        var directory = Path.GetDirectoryName(storagePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = $"{storagePath}.tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(currentEvent.ToSnapshot(), JsonOptions));
        File.Move(temporaryPath, storagePath, overwrite: true);
    }

    private void DeleteStoredEvent()
    {
        if (storagePath is not null && File.Exists(storagePath))
        {
            File.Delete(storagePath);
        }
    }

    private void NotifyEventChanged() =>
        EventChanged?.Invoke(this, EventArgs.Empty);

    private static Prize? GetNextPrize(ActiveMeetupEvent activeEvent) =>
        activeEvent.Prizes.FirstOrDefault(prize =>
            activeEvent.Winners.All(winner => winner.Prize.Id != prize.Id));

    private static IReadOnlyList<Attendee> GetEligibleAttendees(ActiveMeetupEvent activeEvent) =>
        activeEvent.AllowRepeatWinners
            ? activeEvent.Attendees.ToArray()
            : activeEvent.Attendees
                .Where(attendee => activeEvent.Winners.All(winner => winner.Attendee.Id != attendee.Id))
                .ToArray();

    private sealed class ActiveMeetupEvent(
        Guid id,
        string name,
        DateOnly date,
        string location,
        string? logoDataUrl,
        string manualCode,
        string managerKey,
        string organizerRecoveryCode)
    {
        public Guid Id { get; } = id;

        public string Name { get; } = name;

        public DateOnly Date { get; } = date;

        public string Location { get; } = location;

        public string? LogoDataUrl { get; } = logoDataUrl;

        public string ManualCode { get; } = manualCode;

        public string ManagerKey { get; } = managerKey;

        public string OrganizerRecoveryCode { get; } = organizerRecoveryCode;

        public WheelNameDisplayMode WheelNameDisplayMode { get; set; } = WheelNameDisplayMode.Initials;

        public bool AllowRepeatWinners { get; set; }

        public bool DrawSettingsReviewed { get; set; }

        public List<Prize> Prizes { get; } = [];

        public List<Attendee> Attendees { get; } = [];

        public List<PrizeWinner> Winners { get; } = [];

        public static ActiveMeetupEvent FromSnapshot(MeetupEvent snapshot)
        {
            var activeEvent = new ActiveMeetupEvent(
                snapshot.Id,
                snapshot.Name,
                snapshot.Date,
                snapshot.Location,
                snapshot.LogoDataUrl,
                snapshot.ManualCode,
                snapshot.ManagerKey,
                string.IsNullOrWhiteSpace(snapshot.OrganizerRecoveryCode)
                    ? GenerateOrganizerRecoveryCode()
                    : snapshot.OrganizerRecoveryCode)
            {
                WheelNameDisplayMode = snapshot.WheelNameDisplayMode,
                AllowRepeatWinners = snapshot.AllowRepeatWinners,
                DrawSettingsReviewed = snapshot.DrawSettingsReviewed
            };

            activeEvent.Prizes.AddRange(snapshot.Prizes);
            activeEvent.Attendees.AddRange(snapshot.Attendees);
            activeEvent.Winners.AddRange(snapshot.Winners);

            return activeEvent;
        }

        public MeetupEvent ToSnapshot() =>
            new(
                Id,
                Name,
                Date,
                Location,
                LogoDataUrl,
                ManualCode,
                ManagerKey,
                OrganizerRecoveryCode,
                WheelNameDisplayMode,
                AllowRepeatWinners,
                DrawSettingsReviewed,
                Prizes.ToArray(),
                Attendees.ToArray(),
                Winners.ToArray());
    }
}
