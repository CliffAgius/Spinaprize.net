using QRCoder;

namespace Spinaprize.Web.Services;

public sealed class QrCodeService
{
    public string GenerateSvg(string payload)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q);
        var qrCode = new SvgQRCode(data);

        return qrCode.GetGraphic(8, "#512BD4", "#FFFFFF", drawQuietZones: true);
    }
}
