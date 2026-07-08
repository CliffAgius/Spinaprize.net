namespace Spinaprize.Web.Services;

public sealed class ManagerAccessState
{
    public const string CookieName = "spinaprize-manager-key";

    public ManagerAccessState(IHttpContextAccessor httpContextAccessor)
    {
        ManagerKey = httpContextAccessor.HttpContext?.Request.Cookies.TryGetValue(CookieName, out var key) == true
            ? key
            : null;
    }

    public string? ManagerKey { get; }

    public bool HasManagerAccess(SpinaprizeEventService events) =>
        events.IsManagerKeyValid(ManagerKey);
}
