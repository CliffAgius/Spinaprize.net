using Microsoft.AspNetCore.Components.Forms;

namespace Spinaprize.Web.Services;

public static class BrowserFileReader
{
    public const long MaxLogoBytes = 1_500_000;

    public static async Task<string> ToDataUrlAsync(IBrowserFile file, long maxBytes = MaxLogoBytes)
    {
        await using var source = file.OpenReadStream(maxBytes);
        using var target = new MemoryStream();

        await source.CopyToAsync(target);

        return $"data:{file.ContentType};base64,{Convert.ToBase64String(target.ToArray())}";
    }
}
