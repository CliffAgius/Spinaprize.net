namespace Spinaprize.Web.Models;

public sealed record Attendee(
    Guid Id,
    string Name,
    string EmailAddress,
    DateTimeOffset RegisteredAt,
    bool PhotoConsentAccepted)
{
    public string Initials
    {
        get
        {
            var parts = Name
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Take(2)
                .Select(part => char.ToUpperInvariant(part[0]));

            var initials = string.Concat(parts);
            return string.IsNullOrWhiteSpace(initials) ? "?" : initials;
        }
    }

    public string FirstName =>
        Name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault() ?? Name;

    public string GetWheelDisplayName(WheelNameDisplayMode displayMode) =>
        displayMode switch
        {
            WheelNameDisplayMode.FirstName => FirstName,
            WheelNameDisplayMode.FullName => Name,
            _ => Initials
        };
}
