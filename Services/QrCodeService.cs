using Kith.Models;
using QRCoder;

namespace Kith.Services;

/// <summary>Creates camera-friendly QR PNG images for contact sharing.</summary>
public sealed class QrCodeService
{
    private static readonly byte[] DarkEspresso = [0x1C, 0x19, 0x17];
    private static readonly byte[] PureWhite = [0xFF, 0xFF, 0xFF];

    private readonly VCardService _vCardService;

    public QrCodeService(VCardService? vCardService = null)
    {
        _vCardService = vCardService ?? new VCardService();
    }

    public byte[] GenerateContactQrPng(Contact contact, int pixelsPerModule = 8)
    {
        ArgumentNullException.ThrowIfNull(contact);
        if (pixelsPerModule is < 1 or > 32)
            throw new ArgumentOutOfRangeException(
                nameof(pixelsPerModule),
                "Pixels per module must be between 1 and 32.");

        var payload = _vCardService.BuildQrVCardPayload(contact);

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(
            payload,
            QRCodeGenerator.ECCLevel.M);

        var png = new PngByteQRCode(data);
        return png.GetGraphic(
            pixelsPerModule,
            DarkEspresso,
            PureWhite,
            drawQuietZones: true);
    }
}
