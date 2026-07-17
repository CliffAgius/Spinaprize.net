using Spinaprize.Web.Models;
using Spinaprize.Web.Services;

namespace Spinaprize.Web.Tests;

public sealed class SpinaprizeEventServiceTests
{
    [Fact]
    public void CreateEvent_GeneratesManualCodeAndStoresMeetupDetails()
    {
        var service = new SpinaprizeEventService();

        var meetupEvent = service.CreateEvent(new CreateMeetupEventRequest(
            "MAUIDay Cologne",
            new DateOnly(2026, 10, 23),
            "Cologne",
            "data:image/png;base64,abc"));

        Assert.Equal("MAUIDay Cologne", meetupEvent.Name);
        Assert.Equal("Cologne", meetupEvent.Location);
        Assert.Matches("^\\d{6}$", meetupEvent.ManualCode);
        Assert.False(string.IsNullOrWhiteSpace(meetupEvent.ManagerKey));
        Assert.Matches("^\\d{8}$", meetupEvent.OrganizerRecoveryCode);
        Assert.Equal(WheelNameDisplayMode.Initials, meetupEvent.WheelNameDisplayMode);
        Assert.False(meetupEvent.AllowRepeatWinners);
        Assert.False(meetupEvent.DrawSettingsReviewed);
        Assert.Equal(meetupEvent.ManualCode, service.GetEvent(meetupEvent.ManagerKey)?.ManualCode);
        Assert.True(service.IsManagerKeyValid(meetupEvent.ManagerKey));
        Assert.False(service.IsManagerKeyValid("not-the-manager"));
    }

    [Fact]
    public void CreateEvent_AllowsMultipleConcurrentEventsFromDifferentOrganizers()
    {
        var service = new SpinaprizeEventService();
        var first = service.CreateEvent(new CreateMeetupEventRequest("MAUIDay Cologne", new DateOnly(2026, 10, 23), "Cologne", LogoDataUrl: null));
        var second = service.CreateEvent(new CreateMeetupEventRequest("Another meetup", new DateOnly(2026, 11, 1), "Amsterdam", LogoDataUrl: null));

        Assert.NotEqual(first.ManagerKey, second.ManagerKey);
        Assert.NotNull(service.GetEvent(first.ManagerKey));
        Assert.NotNull(service.GetEvent(second.ManagerKey));
    }

    [Fact]
    public void GetManagerKeyForRecovery_RequiresOrganizerRecoveryCodeAndMeetupName()
    {
        var service = new SpinaprizeEventService();
        var meetupEvent = service.CreateEvent(new CreateMeetupEventRequest(
            "MAUIDay Cologne",
            new DateOnly(2026, 10, 23),
            "Cologne",
            LogoDataUrl: null));

        var recoveredKey = service.GetManagerKeyForRecovery(
            $"{meetupEvent.OrganizerRecoveryCode![..4]} {meetupEvent.OrganizerRecoveryCode[4..]}",
            "  MAUIDay   Cologne  ");

        Assert.Equal(meetupEvent.ManagerKey, recoveredKey);
        Assert.Null(service.GetManagerKeyForRecovery(meetupEvent.ManualCode, meetupEvent.Name));
        Assert.Null(service.GetManagerKeyForRecovery(meetupEvent.OrganizerRecoveryCode, "Wrong meetup"));
        Assert.Null(service.GetManagerKeyForRecovery("00000000", meetupEvent.Name));
    }

    [Fact]
    public void RegisterAttendee_RequiresMatchingCodeAndUniqueEmail()
    {
        var service = CreateReadyService(out var meetupEvent);

        var wrongCode = service.RegisterAttendee(new RegisterAttendeeRequest(
            "000000",
            "Ada Lovelace",
            "ada@example.com",
            PhotoConsentAccepted: true));

        var noConsent = service.RegisterAttendee(new RegisterAttendeeRequest(
            meetupEvent.ManualCode,
            "Ada Lovelace",
            "ada@example.com",
            PhotoConsentAccepted: false));

        var registered = service.RegisterAttendee(new RegisterAttendeeRequest(
            meetupEvent.ManualCode,
            "Grace Hopper",
            "grace@example.com",
            PhotoConsentAccepted: true));

        var duplicate = service.RegisterAttendee(new RegisterAttendeeRequest(
            meetupEvent.ManualCode,
            "Ada Lovelace",
            "ADA@example.com",
            PhotoConsentAccepted: true));

        Assert.Equal(RegistrationStatus.EventNotFound, wrongCode.Status);
        Assert.Equal(RegistrationStatus.Registered, noConsent.Status);
        Assert.False(noConsent.Attendee!.PhotoConsentAccepted);
        Assert.Equal(RegistrationStatus.Registered, registered.Status);
        Assert.Equal(RegistrationStatus.AlreadyRegistered, duplicate.Status);
        Assert.Contains("email address is already entered", duplicate.Message);
        Assert.Equal(noConsent.Attendee.Id, duplicate.Attendee!.Id);
        Assert.Equal(2, service.GetEvent(meetupEvent.ManagerKey)!.Attendees.Count);
    }

    [Fact]
    public void RegisterAttendee_AcceptsManualCodeWithSpacesOrDashes()
    {
        var service = CreateReadyService(out var meetupEvent);
        var formattedCode = $"{meetupEvent.ManualCode[..3]}-{meetupEvent.ManualCode[3..]}";

        var registered = service.RegisterAttendee(new RegisterAttendeeRequest(
            formattedCode,
            "Ada Lovelace",
            "ada@example.com",
            PhotoConsentAccepted: true));

        Assert.Equal(RegistrationStatus.Registered, registered.Status);
        Assert.Equal(meetupEvent.Id, service.GetEventByManualCode($"{meetupEvent.ManualCode[..3]} {meetupEvent.ManualCode[3..]}")?.Id);
    }

    [Fact]
    public void ImportAttendeesFromCsv_AddsRowsAndSkipsDuplicatesAndInvalidRows()
    {
        var service = CreateReadyService(out var meetupEvent);
        service.RegisterAttendee(new RegisterAttendeeRequest(meetupEvent.ManualCode, "Existing Person", "existing@example.com", PhotoConsentAccepted: true));

        const string csv = """
Name,Email
Ada Lovelace,ada@example.com
Duplicate Existing,existing@example.com
Grace Hopper,grace@example.com
Missing Email,
""";

        var result = service.ImportAttendeesFromCsv(meetupEvent.ManagerKey, csv);
        var attendees = service.GetEvent(meetupEvent.ManagerKey)!.Attendees;

        Assert.Equal(2, result.AddedCount);
        Assert.Equal(1, result.DuplicateCount);
        Assert.Equal(1, result.InvalidCount);
        Assert.Contains(attendees, attendee => attendee.Name == "Ada Lovelace" && attendee.EmailAddress == "ada@example.com");
        Assert.Contains(attendees, attendee => attendee.Name == "Grace Hopper" && attendee.EmailAddress == "grace@example.com");
    }

    [Fact]
    public void ImportAttendeesFromCsv_SupportsTwoColumnRowsWithoutHeader()
    {
        var service = CreateReadyService(out var meetupEvent);
        const string csv = """
Ada Lovelace,ada@example.com
Grace Hopper,grace@example.com
""";

        var result = service.ImportAttendeesFromCsv(meetupEvent.ManagerKey, csv);

        Assert.Equal(2, result.AddedCount);
        Assert.Equal(0, result.DuplicateCount);
        Assert.Equal(0, result.InvalidCount);
    }

    [Fact]
    public void DrawNextWinner_DrawsNextPrizeForEligibleAttendee()
    {
        var service = CreateReadyService(out var meetupEvent);
        service.RegisterAttendee(new RegisterAttendeeRequest(meetupEvent.ManualCode, "Ada Lovelace", "ada@example.com", true));
        service.RegisterAttendee(new RegisterAttendeeRequest(meetupEvent.ManualCode, "Grace Hopper", "grace@example.com", true));

        var firstWinner = service.DrawNextWinner(meetupEvent.ManagerKey);
        var secondWinner = service.DrawNextWinner(meetupEvent.ManagerKey);
        var noMoreEligibleAttendees = service.DrawNextWinner(meetupEvent.ManagerKey);

        Assert.NotNull(firstWinner);
        Assert.NotNull(secondWinner);
        Assert.Null(noMoreEligibleAttendees);
        Assert.NotEqual(firstWinner.Attendee.Id, secondWinner.Attendee.Id);
        Assert.Equal(["Sticker pack", "Book"], service.GetEvent(meetupEvent.ManagerKey)!.Winners.Select(winner => winner.Prize.Name));
    }

    [Fact]
    public void DrawNextWinner_DefaultsToSingleWinPerAttendee()
    {
        var service = CreateReadyService(out var meetupEvent);
        service.RegisterAttendee(new RegisterAttendeeRequest(meetupEvent.ManualCode, "Ada Lovelace", "ada@example.com", true));

        var firstWinner = service.DrawNextWinner(meetupEvent.ManagerKey);
        var noMoreEligibleAttendees = service.DrawNextWinner(meetupEvent.ManagerKey);

        Assert.NotNull(firstWinner);
        Assert.Null(noMoreEligibleAttendees);
        Assert.Single(service.GetEvent(meetupEvent.ManagerKey)!.Winners);
    }

    [Fact]
    public void DrawNextWinner_AllowsRepeatWinnersWhenEnabled()
    {
        var service = CreateReadyService(out var meetupEvent);
        service.SetAllowRepeatWinners(meetupEvent.ManagerKey, true);
        service.RegisterAttendee(new RegisterAttendeeRequest(meetupEvent.ManualCode, "Ada Lovelace", "ada@example.com", true));

        var firstWinner = service.DrawNextWinner(meetupEvent.ManagerKey);
        var secondWinner = service.DrawNextWinner(meetupEvent.ManagerKey);

        Assert.NotNull(firstWinner);
        Assert.NotNull(secondWinner);
        Assert.Equal(firstWinner.Attendee.Id, secondWinner.Attendee.Id);
        Assert.Equal(["Sticker pack", "Book"], service.GetEvent(meetupEvent.ManagerKey)!.Winners.Select(winner => winner.Prize.Name));
    }

    [Fact]
    public void MarkWinnerNotPresent_RemovesWinnerAndAttendeeAndReturnsPrizeToWheel()
    {
        var service = CreateReadyService(out var meetupEvent);
        service.RegisterAttendee(new RegisterAttendeeRequest(meetupEvent.ManualCode, "Ada Lovelace", "ada@example.com", true));
        service.RegisterAttendee(new RegisterAttendeeRequest(meetupEvent.ManualCode, "Grace Hopper", "grace@example.com", true));
        var winner = service.DrawNextWinner(meetupEvent.ManagerKey)!;

        var marked = service.MarkWinnerNotPresent(meetupEvent.ManagerKey, winner.Id);
        var updatedEvent = service.GetEvent(meetupEvent.ManagerKey)!;

        Assert.True(marked);
        Assert.DoesNotContain(updatedEvent.Attendees, attendee => attendee.Id == winner.Attendee.Id);
        Assert.DoesNotContain(updatedEvent.Winners, draw => draw.Id == winner.Id);
        Assert.Equal("Sticker pack", updatedEvent.NextPrize!.Name);
    }

    [Fact]
    public void MarkWinnerNotPresent_ReturnsFalseWhenWinnerNotFound()
    {
        var service = CreateReadyService(out var meetupEvent);

        var marked = service.MarkWinnerNotPresent(meetupEvent.ManagerKey, Guid.NewGuid());

        Assert.False(marked);
        Assert.Empty(service.GetEvent(meetupEvent.ManagerKey)!.Winners);
    }

    [Fact]
    public void UpdatePrize_UpdatesPrizeDetailsBeforeDrawStarts()
    {
        var service = CreateReadyService(out var meetupEvent);
        var originalPrize = service.GetEvent(meetupEvent.ManagerKey)!.Prizes[0];

        var updated = service.UpdatePrize(
            meetupEvent.ManagerKey,
            originalPrize.Id,
            new UpdatePrizeRequest("Laptop", "Northwind", "data:image/png;base64,abc", "https://northwind.example"));

        var updatedPrize = service.GetEvent(meetupEvent.ManagerKey)!.Prizes[0];
        Assert.True(updated);
        Assert.Equal("Laptop", updatedPrize.Name);
        Assert.Equal("Northwind", updatedPrize.SponsorName);
        Assert.Equal("data:image/png;base64,abc", updatedPrize.SponsorLogoDataUrl);
        Assert.Equal("https://northwind.example", updatedPrize.SponsorWebsiteUrl);
    }

    [Fact]
    public void AddPrize_NormalizesSponsorWebsiteWithoutScheme()
    {
        var service = CreateReadyService(out var meetupEvent);

        service.AddPrize(meetupEvent.ManagerKey, new AddPrizeRequest("Headphones", "Northwind", null, "northwind.example/deals"));

        var addedPrize = service.GetEvent(meetupEvent.ManagerKey)!.Prizes[^1];
        Assert.Equal("https://northwind.example/deals", addedPrize.SponsorWebsiteUrl);
    }

    [Fact]
    public void UpdatePrize_NormalizesSponsorWebsiteWithoutScheme()
    {
        var service = CreateReadyService(out var meetupEvent);
        var originalPrize = service.GetEvent(meetupEvent.ManagerKey)!.Prizes[0];

        var updated = service.UpdatePrize(
            meetupEvent.ManagerKey,
            originalPrize.Id,
            new UpdatePrizeRequest("Laptop", "Northwind", null, "northwind.example"));

        var updatedPrize = service.GetEvent(meetupEvent.ManagerKey)!.Prizes[0];
        Assert.True(updated);
        Assert.Equal("https://northwind.example", updatedPrize.SponsorWebsiteUrl);
    }

    [Fact]
    public void AddPrize_ThrowsForInvalidSponsorWebsite()
    {
        var service = CreateReadyService(out var meetupEvent);

        var action = () => service.AddPrize(
            meetupEvent.ManagerKey,
            new AddPrizeRequest("Headphones", "Northwind", null, "not a website"));

        Assert.Throws<ArgumentException>(action);
    }

    [Fact]
    public void UpdatePrize_ReturnsFalseAfterDrawStarts()
    {
        var service = CreateReadyService(out var meetupEvent);
        service.RegisterAttendee(new RegisterAttendeeRequest(meetupEvent.ManualCode, "Ada Lovelace", "ada@example.com", true));
        _ = service.DrawNextWinner(meetupEvent.ManagerKey);

        var prize = service.GetEvent(meetupEvent.ManagerKey)!.Prizes[0];
        var updated = service.UpdatePrize(
            meetupEvent.ManagerKey,
            prize.Id,
            new UpdatePrizeRequest("Updated", "Contoso", null, null));

        Assert.False(updated);
        Assert.Equal("Sticker pack", service.GetEvent(meetupEvent.ManagerKey)!.Prizes[0].Name);
    }

    [Fact]
    public void MovePrize_ReordersPrizeLineupBeforeDrawStarts()
    {
        var service = CreateReadyService(out var meetupEvent);
        var secondPrizeId = service.GetEvent(meetupEvent.ManagerKey)!.Prizes[1].Id;

        var moved = service.MovePrize(meetupEvent.ManagerKey, secondPrizeId, -1);

        Assert.True(moved);
        Assert.Equal(["Book", "Sticker pack"], service.GetEvent(meetupEvent.ManagerKey)!.Prizes.Select(prize => prize.Name));
    }

    [Fact]
    public void MovePrize_ReturnsFalseWhenTargetPositionIsOutOfRange()
    {
        var service = CreateReadyService(out var meetupEvent);
        var prizes = service.GetEvent(meetupEvent.ManagerKey)!.Prizes;

        var firstPrizeUp = service.MovePrize(meetupEvent.ManagerKey, prizes[0].Id, -1);
        var lastPrizeDown = service.MovePrize(meetupEvent.ManagerKey, prizes[^1].Id, 1);

        Assert.False(firstPrizeUp);
        Assert.False(lastPrizeDown);
        Assert.Equal(["Sticker pack", "Book"], service.GetEvent(meetupEvent.ManagerKey)!.Prizes.Select(prize => prize.Name));
    }

    [Fact]
    public void MovePrize_ReturnsFalseAfterDrawStarts()
    {
        var service = CreateReadyService(out var meetupEvent);
        service.RegisterAttendee(new RegisterAttendeeRequest(meetupEvent.ManualCode, "Ada Lovelace", "ada@example.com", true));
        _ = service.DrawNextWinner(meetupEvent.ManagerKey);

        var secondPrizeId = service.GetEvent(meetupEvent.ManagerKey)!.Prizes[1].Id;
        var moved = service.MovePrize(meetupEvent.ManagerKey, secondPrizeId, -1);

        Assert.False(moved);
        Assert.Equal(["Sticker pack", "Book"], service.GetEvent(meetupEvent.ManagerKey)!.Prizes.Select(prize => prize.Name));
    }

    [Fact]
    public void MovePrizeToIndex_ReordersPrizeLineupBeforeDrawStarts()
    {
        var service = CreateReadyService(out var meetupEvent);
        var firstPrizeId = service.GetEvent(meetupEvent.ManagerKey)!.Prizes[0].Id;

        var moved = service.MovePrizeToIndex(meetupEvent.ManagerKey, firstPrizeId, 1);

        Assert.True(moved);
        Assert.Equal(["Book", "Sticker pack"], service.GetEvent(meetupEvent.ManagerKey)!.Prizes.Select(prize => prize.Name));
    }

    [Fact]
    public void MovePrizeToIndex_ReturnsFalseForOutOfRangeTarget()
    {
        var service = CreateReadyService(out var meetupEvent);
        var firstPrizeId = service.GetEvent(meetupEvent.ManagerKey)!.Prizes[0].Id;

        var moved = service.MovePrizeToIndex(meetupEvent.ManagerKey, firstPrizeId, 3);

        Assert.False(moved);
        Assert.Equal(["Sticker pack", "Book"], service.GetEvent(meetupEvent.ManagerKey)!.Prizes.Select(prize => prize.Name));
    }

    [Fact]
    public void MovePrizeToIndex_ReturnsFalseAfterDrawStarts()
    {
        var service = CreateReadyService(out var meetupEvent);
        service.RegisterAttendee(new RegisterAttendeeRequest(meetupEvent.ManualCode, "Ada Lovelace", "ada@example.com", true));
        _ = service.DrawNextWinner(meetupEvent.ManagerKey);
        var firstPrizeId = service.GetEvent(meetupEvent.ManagerKey)!.Prizes[0].Id;

        var moved = service.MovePrizeToIndex(meetupEvent.ManagerKey, firstPrizeId, 1);

        Assert.False(moved);
        Assert.Equal(["Sticker pack", "Book"], service.GetEvent(meetupEvent.ManagerKey)!.Prizes.Select(prize => prize.Name));
    }

    [Fact]
    public void RemovePrize_ReturnsFalseAfterDrawStarts()
    {
        var service = CreateReadyService(out var meetupEvent);
        service.RegisterAttendee(new RegisterAttendeeRequest(meetupEvent.ManualCode, "Ada Lovelace", "ada@example.com", true));
        _ = service.DrawNextWinner(meetupEvent.ManagerKey);

        var secondPrizeId = service.GetEvent(meetupEvent.ManagerKey)!.Prizes[1].Id;
        var removed = service.RemovePrize(meetupEvent.ManagerKey, secondPrizeId);

        Assert.False(removed);
        Assert.Equal(2, service.GetEvent(meetupEvent.ManagerKey)!.Prizes.Count);
    }

    [Fact]
    public void SetWheelNameDisplayMode_UpdatesActiveEventDisplayMode()
    {
        var service = CreateReadyService(out var meetupEvent);

        var updatedEvent = service.SetWheelNameDisplayMode(meetupEvent.ManagerKey, WheelNameDisplayMode.FullName);

        Assert.Equal(WheelNameDisplayMode.FullName, updatedEvent!.WheelNameDisplayMode);
        Assert.Equal(WheelNameDisplayMode.FullName, service.GetEvent(meetupEvent.ManagerKey)!.WheelNameDisplayMode);
    }

    [Fact]
    public void SetAllowRepeatWinners_UpdatesActiveEventEligibilityMode()
    {
        var service = CreateReadyService(out var meetupEvent);

        var updatedEvent = service.SetAllowRepeatWinners(meetupEvent.ManagerKey, true);

        Assert.True(updatedEvent!.AllowRepeatWinners);
        Assert.True(service.GetEvent(meetupEvent.ManagerKey)!.AllowRepeatWinners);
    }

    [Fact]
    public void MarkDrawSettingsReviewed_PersistsWizardProgress()
    {
        var service = CreateReadyService(out var meetupEvent);

        var updatedEvent = service.MarkDrawSettingsReviewed(meetupEvent.ManagerKey);

        Assert.True(updatedEvent!.DrawSettingsReviewed);
        Assert.True(service.GetEvent(meetupEvent.ManagerKey)!.DrawSettingsReviewed);
    }

    [Fact]
    public void EventChanged_FiresWhenAttendeeRegisters()
    {
        var service = CreateReadyService(out var meetupEvent);
        var changeCount = 0;
        service.EventChanged += (_, _) => changeCount++;

        service.RegisterAttendee(new RegisterAttendeeRequest(meetupEvent.ManualCode, "Ada Lovelace", "ada@example.com", true));
        service.RegisterAttendee(new RegisterAttendeeRequest(meetupEvent.ManualCode, "Ada Lovelace", "ADA@example.com", true));

        Assert.Equal(1, changeCount);
    }

    [Fact]
    public void Attendee_ReturnsWheelDisplayNameForSelectedMode()
    {
        var attendee = new Attendee(Guid.NewGuid(), "Ada Lovelace", "ada@example.com", DateTimeOffset.UtcNow, true);

        Assert.Equal("AL", attendee.GetWheelDisplayName(WheelNameDisplayMode.Initials));
        Assert.Equal("Ada", attendee.GetWheelDisplayName(WheelNameDisplayMode.FirstName));
        Assert.Equal("Ada Lovelace", attendee.GetWheelDisplayName(WheelNameDisplayMode.FullName));
    }

    [Fact]
    public void CloseEvent_DeletesActiveEventData()
    {
        var service = CreateReadyService(out var meetupEvent);

        service.CloseEvent(meetupEvent.ManagerKey);

        Assert.Null(service.GetEvent(meetupEvent.ManagerKey));
    }

    private static SpinaprizeEventService CreateReadyService(out MeetupEvent meetupEvent)
    {
        var service = new SpinaprizeEventService();
        meetupEvent = service.CreateEvent(new CreateMeetupEventRequest(
            "MAUIDay Cologne",
            new DateOnly(2026, 10, 23),
            "Cologne",
            LogoDataUrl: null));

        service.AddPrize(meetupEvent.ManagerKey, new AddPrizeRequest("Sticker pack", "Contoso", null, "https://example.com"));
        service.AddPrize(meetupEvent.ManagerKey, new AddPrizeRequest("Book", "Fabrikam", null, "https://fabrikam.example"));

        return service;
    }
}
