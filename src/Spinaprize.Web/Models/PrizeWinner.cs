namespace Spinaprize.Web.Models;

public sealed record PrizeWinner(
    Guid Id,
    Prize Prize,
    Attendee Attendee,
    DateTimeOffset DrawnAt);
