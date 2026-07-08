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
        Assert.Equal(WheelNameDisplayMode.Initials, meetupEvent.WheelNameDisplayMode);
        Assert.Equal(meetupEvent.ManualCode, service.GetEvent()?.ManualCode);
        Assert.True(service.IsManagerKeyValid(meetupEvent.ManagerKey));
        Assert.False(service.IsManagerKeyValid("not-the-manager"));
    }

    [Fact]
    public void RegisterAttendee_RequiresMatchingCodeAndPhotoConsent()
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
            "Ada Lovelace",
            "ada@example.com",
            PhotoConsentAccepted: true));

        var duplicate = service.RegisterAttendee(new RegisterAttendeeRequest(
            meetupEvent.ManualCode,
            "Ada Lovelace",
            "ADA@example.com",
            PhotoConsentAccepted: true));

        Assert.Equal(RegistrationStatus.EventNotFound, wrongCode.Status);
        Assert.Equal(RegistrationStatus.ConsentRequired, noConsent.Status);
        Assert.Equal(RegistrationStatus.Registered, registered.Status);
        Assert.Equal(RegistrationStatus.AlreadyRegistered, duplicate.Status);
        Assert.Single(service.GetEvent()!.Attendees);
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
    public void SetWheelNameDisplayMode_UpdatesActiveEventDisplayMode()
    {
        var service = CreateReadyService(out _);

        var updatedEvent = service.SetWheelNameDisplayMode(WheelNameDisplayMode.FullName);

        Assert.Equal(WheelNameDisplayMode.FullName, updatedEvent!.WheelNameDisplayMode);
        Assert.Equal(WheelNameDisplayMode.FullName, service.GetEvent()!.WheelNameDisplayMode);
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
