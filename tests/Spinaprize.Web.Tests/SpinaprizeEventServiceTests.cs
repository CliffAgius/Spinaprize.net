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
        Assert.Equal(meetupEvent.ManualCode, service.GetEvent()?.ManualCode);
        Assert.True(service.IsManagerKeyValid(meetupEvent.ManagerKey));
        Assert.False(service.IsManagerKeyValid("not-the-manager"));
    }

    [Fact]
    public void CreateEvent_RequiresClosingActiveEventBeforeStartingAnother()
    {
        var service = new SpinaprizeEventService();
        service.CreateEvent(new CreateMeetupEventRequest(
            "MAUIDay Cologne",
            new DateOnly(2026, 10, 23),
            "Cologne",
            LogoDataUrl: null));

        var exception = Assert.Throws<InvalidOperationException>(() => service.CreateEvent(new CreateMeetupEventRequest(
            "Another meetup",
            new DateOnly(2026, 11, 1),
            "Amsterdam",
            LogoDataUrl: null)));

        Assert.Contains("Close the active meetup event", exception.Message);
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
        Assert.Equal(2, service.GetEvent()!.Attendees.Count);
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
    public void DrawNextWinner_DrawsNextPrizeForEligibleAttendee()
    {
        var service = CreateReadyService(out var meetupEvent);
        service.RegisterAttendee(new RegisterAttendeeRequest(meetupEvent.ManualCode, "Ada Lovelace", "ada@example.com", true));
        service.RegisterAttendee(new RegisterAttendeeRequest(meetupEvent.ManualCode, "Grace Hopper", "grace@example.com", true));

        var firstWinner = service.DrawNextWinner();
        var secondWinner = service.DrawNextWinner();
        var noMoreEligibleAttendees = service.DrawNextWinner();

        Assert.NotNull(firstWinner);
        Assert.NotNull(secondWinner);
        Assert.Null(noMoreEligibleAttendees);
        Assert.NotEqual(firstWinner.Attendee.Id, secondWinner.Attendee.Id);
        Assert.Equal(["Sticker pack", "Book"], service.GetEvent()!.Winners.Select(winner => winner.Prize.Name));
    }

    [Fact]
    public void DrawNextWinner_DefaultsToSingleWinPerAttendee()
    {
        var service = CreateReadyService(out var meetupEvent);
        service.RegisterAttendee(new RegisterAttendeeRequest(meetupEvent.ManualCode, "Ada Lovelace", "ada@example.com", true));

        var firstWinner = service.DrawNextWinner();
        var noMoreEligibleAttendees = service.DrawNextWinner();

        Assert.NotNull(firstWinner);
        Assert.Null(noMoreEligibleAttendees);
        Assert.Single(service.GetEvent()!.Winners);
    }

    [Fact]
    public void DrawNextWinner_AllowsRepeatWinnersWhenEnabled()
    {
        var service = CreateReadyService(out var meetupEvent);
        service.SetAllowRepeatWinners(true);
        service.RegisterAttendee(new RegisterAttendeeRequest(meetupEvent.ManualCode, "Ada Lovelace", "ada@example.com", true));

        var firstWinner = service.DrawNextWinner();
        var secondWinner = service.DrawNextWinner();

        Assert.NotNull(firstWinner);
        Assert.NotNull(secondWinner);
        Assert.Equal(firstWinner.Attendee.Id, secondWinner.Attendee.Id);
        Assert.Equal(["Sticker pack", "Book"], service.GetEvent()!.Winners.Select(winner => winner.Prize.Name));
    }

    [Fact]
    public void SetWheelNameDisplayMode_UpdatesActiveEventDisplayMode()
    {
        var service = CreateReadyService(out _);

        var updatedEvent = service.SetWheelNameDisplayMode(WheelNameDisplayMode.FullName);

        Assert.Equal(WheelNameDisplayMode.FullName, updatedEvent!.WheelNameDisplayMode);
        Assert.Equal(WheelNameDisplayMode.FullName, service.GetEvent()!.WheelNameDisplayMode);
    }

    [Fact]
    public void SetAllowRepeatWinners_UpdatesActiveEventEligibilityMode()
    {
        var service = CreateReadyService(out _);

        var updatedEvent = service.SetAllowRepeatWinners(true);

        Assert.True(updatedEvent!.AllowRepeatWinners);
        Assert.True(service.GetEvent()!.AllowRepeatWinners);
    }

    [Fact]
    public void MarkDrawSettingsReviewed_PersistsWizardProgress()
    {
        var service = CreateReadyService(out _);

        var updatedEvent = service.MarkDrawSettingsReviewed();

        Assert.True(updatedEvent!.DrawSettingsReviewed);
        Assert.True(service.GetEvent()!.DrawSettingsReviewed);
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
        var service = CreateReadyService(out _);

        service.CloseEvent();

        Assert.Null(service.GetEvent());
    }

    [Fact]
    public void PersistentService_RestoresActiveEventAndDeletesStorageOnClose()
    {
        var storagePath = Path.Combine(Path.GetTempPath(), $"spinaprize-{Guid.NewGuid():N}.json");

        try
        {
            var service = new SpinaprizeEventService(storagePath);
            var meetupEvent = service.CreateEvent(new CreateMeetupEventRequest(
                "MAUIDay Cologne",
                new DateOnly(2026, 10, 23),
                "Cologne",
                LogoDataUrl: null));
            service.AddPrize(new AddPrizeRequest("Sticker pack", "Contoso", null, "https://example.com"));
            service.RegisterAttendee(new RegisterAttendeeRequest(meetupEvent.ManualCode, "Ada Lovelace", "ada@example.com", true));
            service.SetAllowRepeatWinners(true);
            service.MarkDrawSettingsReviewed();
            service.DrawNextWinner();

            var restoredService = new SpinaprizeEventService(storagePath);
            var restoredEvent = restoredService.GetEvent();

            Assert.NotNull(restoredEvent);
            Assert.Equal(meetupEvent.Id, restoredEvent.Id);
            Assert.Single(restoredEvent.Prizes);
            Assert.Single(restoredEvent.Attendees);
            Assert.Single(restoredEvent.Winners);
            Assert.True(restoredEvent.AllowRepeatWinners);
            Assert.True(restoredEvent.DrawSettingsReviewed);
            Assert.True(restoredService.IsManagerKeyValid(meetupEvent.ManagerKey));

            restoredService.CloseEvent();

            Assert.False(File.Exists(storagePath));
        }
        finally
        {
            if (File.Exists(storagePath))
            {
                File.Delete(storagePath);
            }
        }
    }

    private static SpinaprizeEventService CreateReadyService(out MeetupEvent meetupEvent)
    {
        var service = new SpinaprizeEventService();
        meetupEvent = service.CreateEvent(new CreateMeetupEventRequest(
            "MAUIDay Cologne",
            new DateOnly(2026, 10, 23),
            "Cologne",
            LogoDataUrl: null));

        service.AddPrize(new AddPrizeRequest("Sticker pack", "Contoso", null, "https://example.com"));
        service.AddPrize(new AddPrizeRequest("Book", "Fabrikam", null, "https://fabrikam.example"));

        return service;
    }
}
