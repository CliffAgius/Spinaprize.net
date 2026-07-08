namespace Spinaprize.Web.Models;

public sealed record Prize(
    Guid Id,
    string Name,
    string SponsorName,
    string? SponsorLogoDataUrl,
    string? SponsorWebsiteUrl);
