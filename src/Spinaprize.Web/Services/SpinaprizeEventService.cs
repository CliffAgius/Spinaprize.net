using System.Security.Cryptography;
using System.Text;
using Spinaprize.Web.Models;

namespace Spinaprize.Web.Services;

public sealed class SpinaprizeEventService
{
    private readonly object syncRoot = new();
    private readonly Dictionary<string, ActiveMeetupEvent> events = new(StringComparer.OrdinalIgnoreCase);

    public event EventHandler? EventChanged;

    public MeetupEvent? GetEvent(string? managerKey)
    {
        if (string.IsNullOrWhiteSpace(managerKey))
        {
            return null;
        }

        lock (syncRoot)
        {
            return events.TryGetValue(managerKey, out var activeEvent)
                ? activeEvent.ToSnapshot()
                : null;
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
            return events.Values
                .FirstOrDefault(e => ManualCodesMatch(e.ManualCode, manualCode))
                ?.ToSnapshot();
        }
    }

    public MeetupEvent? GetEventForWinner(Guid winnerId)
    {
        lock (syncRoot)
        {
            return events.Values
                .FirstOrDefault(e => e.Winners.Any(w => w.Id == winnerId))
                ?.ToSnapshot();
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
            return events.ContainsKey(managerKey);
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
            return events.Values
                .FirstOrDefault(e =>
                    OrganizerRecoveryCodesMatch(e.OrganizerRecoveryCode, organizerRecoveryCode)
                    && EventNamesMatch(e.Name, eventName))
                ?.ManagerKey;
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
            events[activeEvent.ManagerKey] = activeEvent;
            snapshot = activeEvent.ToSnapshot();
        }

        NotifyEventChanged();
        return snapshot;
    }

    public Prize AddPrize(string? managerKey, AddPrizeRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Name);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.SponsorName);

        Prize prize;
        lock (syncRoot)
        {
            var activeEvent = GetActiveEvent(managerKey);
            prize = new Prize(
                Guid.NewGuid(),
                request.Name.Trim(),
                request.SponsorName.Trim(),
                string.IsNullOrWhiteSpace(request.SponsorLogoDataUrl) ? null : request.SponsorLogoDataUrl,
                NormalizeSponsorWebsiteUrl(request.SponsorWebsiteUrl));

            activeEvent.Prizes.Add(prize);
        }

        NotifyEventChanged();
        return prize;
    }

    public bool RemovePrize(string? managerKey, Guid prizeId)
    {
        var removed = false;
        lock (syncRoot)
        {
            var activeEvent = GetActiveEvent(managerKey);
            if (activeEvent.Winners.Count > 0)
            {
                return false;
            }

            removed = activeEvent.Prizes.RemoveAll(prize => prize.Id == prizeId) > 0;
        }

        if (removed)
        {
            NotifyEventChanged();
        }

        return removed;
    }

    public bool UpdatePrize(string? managerKey, Guid prizeId, UpdatePrizeRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Name);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.SponsorName);

        var updated = false;
        lock (syncRoot)
        {
            var activeEvent = GetActiveEvent(managerKey);
            if (activeEvent.Winners.Count > 0)
            {
                return false;
            }

            var prizeIndex = activeEvent.Prizes.FindIndex(prize => prize.Id == prizeId);
            if (prizeIndex < 0)
            {
                return false;
            }

            activeEvent.Prizes[prizeIndex] = new Prize(
                prizeId,
                request.Name.Trim(),
                request.SponsorName.Trim(),
                string.IsNullOrWhiteSpace(request.SponsorLogoDataUrl) ? null : request.SponsorLogoDataUrl,
                NormalizeSponsorWebsiteUrl(request.SponsorWebsiteUrl));
            updated = true;
        }

        if (updated)
        {
            NotifyEventChanged();
        }

        return updated;
    }

    public bool MovePrize(string? managerKey, Guid prizeId, int direction)
    {
        if (direction is not -1 and not 1)
        {
            throw new ArgumentOutOfRangeException(nameof(direction), "Direction must be -1 (up) or 1 (down).");
        }

        var moved = false;
        lock (syncRoot)
        {
            var activeEvent = GetActiveEvent(managerKey);
            if (activeEvent.Winners.Count > 0)
            {
                return false;
            }

            var currentIndex = activeEvent.Prizes.FindIndex(prize => prize.Id == prizeId);
            if (currentIndex < 0)
            {
                return false;
            }

            var targetIndex = currentIndex + direction;
            if (targetIndex < 0 || targetIndex >= activeEvent.Prizes.Count)
            {
                return false;
            }

            (activeEvent.Prizes[currentIndex], activeEvent.Prizes[targetIndex]) =
                (activeEvent.Prizes[targetIndex], activeEvent.Prizes[currentIndex]);
            moved = true;
        }

        if (moved)
        {
            NotifyEventChanged();
        }

        return moved;
    }

    public bool MovePrizeToIndex(string? managerKey, Guid prizeId, int targetIndex)
    {
        var moved = false;
        lock (syncRoot)
        {
            var activeEvent = GetActiveEvent(managerKey);
            if (activeEvent.Winners.Count > 0)
            {
                return false;
            }

            if (targetIndex < 0 || targetIndex >= activeEvent.Prizes.Count)
            {
                return false;
            }

            var currentIndex = activeEvent.Prizes.FindIndex(prize => prize.Id == prizeId);
            if (currentIndex < 0 || currentIndex == targetIndex)
            {
                return false;
            }

            var prize = activeEvent.Prizes[currentIndex];
            activeEvent.Prizes.RemoveAt(currentIndex);
            activeEvent.Prizes.Insert(targetIndex, prize);
            moved = true;
        }

        if (moved)
        {
            NotifyEventChanged();
        }

        return moved;
    }

    public MeetupEvent? SetWheelNameDisplayMode(string? managerKey, WheelNameDisplayMode displayMode)
    {
        MeetupEvent? snapshot;
        lock (syncRoot)
        {
            var activeEvent = GetActiveEvent(managerKey);
            activeEvent.WheelNameDisplayMode = displayMode;
            snapshot = activeEvent.ToSnapshot();
        }

        NotifyEventChanged();
        return snapshot;
    }

    public MeetupEvent? SetAllowRepeatWinners(string? managerKey, bool allowRepeatWinners)
    {
        MeetupEvent? snapshot;
        var changed = false;
        lock (syncRoot)
        {
            var activeEvent = GetActiveEvent(managerKey);
            changed = activeEvent.AllowRepeatWinners != allowRepeatWinners;
            activeEvent.AllowRepeatWinners = allowRepeatWinners;
            snapshot = activeEvent.ToSnapshot();
        }

        if (changed)
        {
            NotifyEventChanged();
        }

        return snapshot;
    }

    public MeetupEvent? MarkDrawSettingsReviewed(string? managerKey)
    {
        MeetupEvent? snapshot;
        var changed = false;
        lock (syncRoot)
        {
            var activeEvent = GetActiveEvent(managerKey);
            changed = !activeEvent.DrawSettingsReviewed;
            activeEvent.DrawSettingsReviewed = true;
            snapshot = activeEvent.ToSnapshot();
        }

        if (changed)
        {
            NotifyEventChanged();
        }

        return snapshot;
    }

    public AttendeeRegistrationResult RegisterAttendee(RegisterAttendeeRequest request)
    {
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
            var activeEvent = events.Values
                .FirstOrDefault(e => ManualCodesMatch(e.ManualCode, request.ManualCode));

            if (activeEvent is null)
            {
                return new AttendeeRegistrationResult(
                    RegistrationStatus.EventNotFound,
                    "We could not find an open meetup with that six-digit code.");
            }

            var existingAttendee = activeEvent.Attendees.FirstOrDefault(attendee =>
                string.Equals(attendee.EmailAddress, emailAddress, StringComparison.OrdinalIgnoreCase));

            if (existingAttendee is not null)
            {
                return new AttendeeRegistrationResult(
                    RegistrationStatus.AlreadyRegistered,
                    "That email address is already entered for this prize draw.",
                    existingAttendee,
                    activeEvent.ToSnapshot());
            }

            var attendee = new Attendee(Guid.NewGuid(), name, emailAddress, DateTimeOffset.UtcNow, request.PhotoConsentAccepted);
            activeEvent.Attendees.Add(attendee);
            registeredNewAttendee = true;

            result = new AttendeeRegistrationResult(
                RegistrationStatus.Registered,
                "You are in the draw. Good luck!",
                attendee,
                activeEvent.ToSnapshot());
        }

        if (registeredNewAttendee)
        {
            NotifyEventChanged();
        }

        return result;
    }

    public AttendeeCsvImportResult ImportAttendeesFromCsv(string? managerKey, string csvContent)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(csvContent);

        var addedCount = 0;
        var duplicateCount = 0;
        var invalidCount = 0;

        lock (syncRoot)
        {
            var activeEvent = GetActiveEvent(managerKey);
            var knownEmails = new HashSet<string>(
                activeEvent.Attendees.Select(attendee => attendee.EmailAddress),
                StringComparer.OrdinalIgnoreCase);

            var rows = ParseCsvRows(csvContent).ToArray();
            if (rows.Length == 0)
            {
                throw new ArgumentException("CSV file did not contain any rows.", nameof(csvContent));
            }

            var startIndex = 0;
            if (TryGetHeaderIndexes(rows[0], out var headerNameIndex, out var headerEmailIndex))
            {
                startIndex = 1;

                for (var rowIndex = startIndex; rowIndex < rows.Length; rowIndex++)
                {
                    if (!TryBuildAttendee(rows[rowIndex], headerNameIndex, headerEmailIndex, out var name, out var emailAddress))
                    {
                        invalidCount++;
                        continue;
                    }

                    if (!knownEmails.Add(emailAddress))
                    {
                        duplicateCount++;
                        continue;
                    }

                    activeEvent.Attendees.Add(new Attendee(Guid.NewGuid(), name, emailAddress, DateTimeOffset.UtcNow, PhotoConsentAccepted: false));
                    addedCount++;
                }
            }
            else
            {
                for (var rowIndex = 0; rowIndex < rows.Length; rowIndex++)
                {
                    if (!TryBuildAttendee(rows[rowIndex], 0, 1, out var name, out var emailAddress))
                    {
                        invalidCount++;
                        continue;
                    }

                    if (!knownEmails.Add(emailAddress))
                    {
                        duplicateCount++;
                        continue;
                    }

                    activeEvent.Attendees.Add(new Attendee(Guid.NewGuid(), name, emailAddress, DateTimeOffset.UtcNow, PhotoConsentAccepted: false));
                    addedCount++;
                }
            }
        }

        if (addedCount > 0)
        {
            NotifyEventChanged();
        }

        return new AttendeeCsvImportResult(addedCount, duplicateCount, invalidCount);
    }

    public PrizeWinner? DrawNextWinner(string? managerKey)
    {
        PrizeWinner? winner;
        lock (syncRoot)
        {
            var activeEvent = GetActiveEvent(managerKey);

            var nextPrize = GetNextPrize(activeEvent);
            var eligibleAttendees = GetEligibleAttendees(activeEvent);

            if (nextPrize is null || eligibleAttendees.Count == 0)
            {
                return null;
            }

            var attendee = eligibleAttendees[RandomNumberGenerator.GetInt32(eligibleAttendees.Count)];
            winner = new PrizeWinner(Guid.NewGuid(), nextPrize, attendee, DateTimeOffset.UtcNow);
            activeEvent.Winners.Add(winner);
        }

        NotifyEventChanged();
        return winner;
    }

    public PrizeWinner? GetWinner(Guid winnerId)
    {
        lock (syncRoot)
        {
            return events.Values
                .SelectMany(e => e.Winners)
                .FirstOrDefault(w => w.Id == winnerId);
        }
    }

    public bool MarkWinnerNotPresent(string? managerKey, Guid winnerId)
    {
        var removed = false;
        lock (syncRoot)
        {
            var activeEvent = GetActiveEvent(managerKey);
            var winner = activeEvent.Winners.FirstOrDefault(w => w.Id == winnerId);
            if (winner is null)
            {
                return false;
            }

            var removedWinner = activeEvent.Winners.RemoveAll(w => w.Id == winnerId) > 0;
            var removedAttendee = activeEvent.Attendees.RemoveAll(attendee => attendee.Id == winner.Attendee.Id) > 0;
            removed = removedWinner || removedAttendee;
        }

        if (removed)
        {
            NotifyEventChanged();
        }

        return removed;
    }

    public void CloseEvent(string? managerKey)
    {
        if (string.IsNullOrWhiteSpace(managerKey))
        {
            return;
        }

        bool removed;
        lock (syncRoot)
        {
            removed = events.Remove(managerKey);
        }

        if (removed)
        {
            NotifyEventChanged();
        }
    }

    public static string NormalizeManualCode(string? manualCode) =>
        string.IsNullOrWhiteSpace(manualCode)
            ? string.Empty
            : string.Concat(manualCode.Where(character => character is >= '0' and <= '9'));

    private ActiveMeetupEvent GetActiveEvent(string? managerKey)
    {
        if (string.IsNullOrWhiteSpace(managerKey) || !events.TryGetValue(managerKey, out var activeEvent))
        {
            throw new InvalidOperationException("No active event found for this manager key.");
        }

        return activeEvent;
    }

    private static bool ManualCodesMatch(string? storedCode, string submittedCode) =>
        !string.IsNullOrWhiteSpace(storedCode)
        && string.Equals(NormalizeManualCode(storedCode), NormalizeManualCode(submittedCode), StringComparison.Ordinal);

    private static bool OrganizerRecoveryCodesMatch(string? storedCode, string submittedCode) =>
        !string.IsNullOrWhiteSpace(storedCode)
        && string.Equals(NormalizeManualCode(storedCode), NormalizeManualCode(submittedCode), StringComparison.Ordinal);

    private static bool EventNamesMatch(string storedName, string submittedName) =>
        string.Equals(NormalizeEventName(storedName), NormalizeEventName(submittedName), StringComparison.OrdinalIgnoreCase);

    private static string NormalizeEventName(string name) =>
        string.Concat(name.Where(c => !char.IsWhiteSpace(c)));

    private static IEnumerable<string[]> ParseCsvRows(string csvContent)
    {
        using var reader = new StringReader(csvContent);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (TryParseCsvLine(line, out var columns))
            {
                yield return columns;
            }
            else
            {
                yield return [];
            }
        }
    }

    private static bool TryGetHeaderIndexes(string[] row, out int nameIndex, out int emailIndex)
    {
        nameIndex = -1;
        emailIndex = -1;

        for (var index = 0; index < row.Length; index++)
        {
            var normalized = row[index].Trim().Replace(" ", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
            if (normalized is "name" or "fullname" or "attendee")
            {
                nameIndex = index;
            }
            else if (normalized is "email" or "emailaddress" or "emailaddr")
            {
                emailIndex = index;
            }
        }

        return nameIndex >= 0 && emailIndex >= 0;
    }

    private static bool TryBuildAttendee(string[] row, int nameIndex, int emailIndex, out string name, out string emailAddress)
    {
        name = string.Empty;
        emailAddress = string.Empty;

        if (row.Length <= Math.Max(nameIndex, emailIndex))
        {
            return false;
        }

        name = row[nameIndex].Trim();
        emailAddress = row[emailIndex].Trim();
        return !string.IsNullOrWhiteSpace(name)
            && !string.IsNullOrWhiteSpace(emailAddress)
            && IsLikelyEmailAddress(emailAddress);
    }

    private static bool IsLikelyEmailAddress(string emailAddress)
    {
        var atIndex = emailAddress.IndexOf('@');
        if (atIndex <= 0 || atIndex == emailAddress.Length - 1)
        {
            return false;
        }

        var dotAfterAt = emailAddress.IndexOf('.', atIndex + 2);
        return dotAfterAt > atIndex + 1 && dotAfterAt < emailAddress.Length - 1;
    }

    private static bool TryParseCsvLine(string line, out string[] columns)
    {
        columns = [];
        var values = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;

        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];

            if (character == '"')
            {
                if (inQuotes && index + 1 < line.Length && line[index + 1] == '"')
                {
                    current.Append('"');
                    index++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }

                continue;
            }

            if (character == ',' && !inQuotes)
            {
                values.Add(current.ToString());
                current.Clear();
                continue;
            }

            current.Append(character);
        }

        if (inQuotes)
        {
            return false;
        }

        values.Add(current.ToString());
        columns = values.ToArray();
        return true;
    }

    private static string? NormalizeSponsorWebsiteUrl(string? sponsorWebsiteUrl)
    {
        if (string.IsNullOrWhiteSpace(sponsorWebsiteUrl))
        {
            return null;
        }

        var candidateUrl = sponsorWebsiteUrl.Trim();
        if (!candidateUrl.Contains("://", StringComparison.Ordinal))
        {
            candidateUrl = $"https://{candidateUrl}";
        }

        var isValidHttpUrl = Uri.TryCreate(candidateUrl, UriKind.Absolute, out var parsedUri)
            && parsedUri is not null
            && (string.Equals(parsedUri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                || string.Equals(parsedUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            && !string.IsNullOrWhiteSpace(parsedUri.Host);

        if (!isValidHttpUrl)
        {
            throw new ArgumentException("Sponsor website URL must be a valid web address.", nameof(sponsorWebsiteUrl));
        }

        return candidateUrl;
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

    private static string GenerateManualCode() =>
        RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    private static string GenerateManagerKey() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    private static string GenerateOrganizerRecoveryCode() =>
        RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8");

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