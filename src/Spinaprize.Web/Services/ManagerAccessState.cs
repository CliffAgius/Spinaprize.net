using Microsoft.AspNetCore.Components;

namespace Spinaprize.Web.Services;

public sealed class ManagerAccessState : IDisposable
{
    public const string CookieName = "spinaprize-manager-key";
    private const string PersistenceKey = "spinaprize-manager-key";

    private readonly PersistingComponentStateSubscription _subscription;

    public ManagerAccessState(IHttpContextAccessor httpContextAccessor, PersistentComponentState persistentState)
    {
        // During interactive rendering the HTTP context is null; restore from state persisted during SSR prerender.
        if (persistentState.TryTakeFromJson<string?>(PersistenceKey, out var persistedKey))
        {
            ManagerKey = persistedKey;
        }
        else
        {
            ManagerKey = httpContextAccessor.HttpContext?.Request.Cookies.TryGetValue(CookieName, out var key) == true
                ? key
                : null;
        }

        // Register to persist the key from SSR prerender into the interactive circuit HTML snapshot.
        _subscription = persistentState.RegisterOnPersisting(() =>
        {
            persistentState.PersistAsJson(PersistenceKey, ManagerKey);
            return Task.CompletedTask;
        });
    }

    public string? ManagerKey { get; }

    public bool HasManagerAccess(SpinaprizeEventService events) =>
        events.IsManagerKeyValid(ManagerKey);

    public void Dispose() => _subscription.Dispose();
}
