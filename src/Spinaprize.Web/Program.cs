using Microsoft.AspNetCore.HttpOverrides;
using Spinaprize.Web.Components;
using Spinaprize.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddSingleton<SpinaprizeEventService>();
builder.Services.AddSingleton<QrCodeService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ManagerAccessState>();

var app = builder.Build();

// Configure the HTTP request pipeline.
// Trust proxy headers from Cloudflare / Azure front-end
var forwardedHeadersOptions = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
};
forwardedHeadersOptions.KnownIPNetworks.Clear();
forwardedHeadersOptions.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedHeadersOptions);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAntiforgery();

app.MapGet("/manager/access/{key}/{target?}", (
    string key,
    string? target,
    SpinaprizeEventService events,
    HttpContext context) =>
{
    if (!events.IsManagerKeyValid(key))
    {
        return Results.Redirect("/");
    }

    context.Response.Cookies.Append(
        ManagerAccessState.CookieName,
        key,
        new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            MaxAge = TimeSpan.FromDays(14),
            SameSite = SameSiteMode.Lax,
            Secure = true, // Always require HTTPS
            Path = "/" // Ensure cookie is available for all paths
        });

    var route = target switch
    {
        "share" => "share",
        "settings" => "settings",
        "wheel" => "wheel",
        "report" => "report",
        _ => "prizes"
    };

    return Results.Redirect($"/manager/{route}");
});

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
