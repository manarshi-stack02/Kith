using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Kith.Services;

/// <summary>
/// Normalizes profile images for compact, reliable storage inside an Excel
/// cell. All image operations use WPF imaging codecs and remain offline.
/// </summary>
public sealed class ProfilePhotoService
{
    public const int MaxBase64Length = 28_000;

    private static readonly HashSet<string> SupportedExtensions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".webp", ".bmp"
        };

    private static readonly Color BackgroundColor = Color.FromRgb(0xF5, 0xF0, 0xEB);

    public bool IsSupportedImageFile(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return false;

        try
        {
            return File.Exists(filePath) &&
                   SupportedExtensions.Contains(Path.GetExtension(filePath));
        }
        catch
        {
            return false;
        }
    }

    public string? TryGetFirstSupportedImagePath(IEnumerable<string>? paths)
    {
        if (paths is null)
            return null;

        foreach (var candidate in paths)
        {
            try
            {
                if (IsSupportedImageFile(candidate))
                    return Path.GetFullPath(candidate!);
            }
            catch
            {
                // Ignore malformed, inaccessible or unsupported drop entries.
            }
        }

        return null;
    }

    public string ProcessImageFileToBase64(string imageFilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imageFilePath);

        if (!IsSupportedImageFile(imageFilePath))
        {
            throw new InvalidDataException(
                "Choose a JPG, JPEG, PNG, WebP or BMP image file.");
        }

        try
        {
            return ProcessImageBytesToBase64(File.ReadAllBytes(imageFilePath));
        }
        catch (InvalidDataException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new InvalidDataException(
                "Kith could not read this photo. Try another JPG, PNG, WebP or BMP image.",
                ex);
        }
    }

    public string ProcessImageBytesToBase64(byte[] rawBytes)
    {
        ArgumentNullException.ThrowIfNull(rawBytes);
        if (rawBytes.Length == 0)
            throw new InvalidDataException("The selected photo is empty.");

        try
        {
            BitmapSource decoded;
            using (var input = new MemoryStream(rawBytes, writable: false))
            {
                var frame = BitmapFrame.Create(
                    input,
                    BitmapCreateOptions.PreservePixelFormat,
                    BitmapCacheOption.OnLoad);

                if (frame.PixelWidth <= 0 || frame.PixelHeight <= 0 ||
                    (long)frame.PixelWidth * frame.PixelHeight > 80_000_000)
                {
                    throw new InvalidDataException(
                        "This photo has invalid or excessively large dimensions.");
                }

                decoded = ApplyExifOrientation(frame);
                if (decoded.CanFreeze)
                    decoded.Freeze();
            }

            var square = CenterCrop(decoded);
            foreach (var quality in new[] { 80, 70, 60, 50 })
            {
                var encoded = EncodeJpeg(square, 160, quality);
                var base64 = Convert.ToBase64String(encoded);
                if (base64.Length <= MaxBase64Length)
                    return base64;
            }

            var reduced = EncodeJpeg(square, 128, 65);
            var reducedBase64 = Convert.ToBase64String(reduced);
            if (reducedBase64.Length <= MaxBase64Length)
                return reducedBase64;

            // A deliberately conservative last-resort fallback guarantees
            // the Excel-cell limit even for unusually noisy source images.
            foreach (var size in new[] { 96, 80, 64 })
            {
                var fallback = Convert.ToBase64String(EncodeJpeg(square, size, 45));
                if (fallback.Length <= MaxBase64Length)
                    return fallback;
            }

            throw new InvalidDataException(
                "This photo could not be compressed to fit safely inside the Excel contact record. Choose a smaller image.");
        }
        catch (InvalidDataException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new InvalidDataException(
                "Kith could not decode this image. The file may be damaged or use an unsupported image codec.",
                ex);
        }
    }

    public BitmapImage? DecodeBase64ToImage(string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64))
            return null;

        try
        {
            var bytes = Convert.FromBase64String(base64);
            if (bytes.Length == 0)
                return null;

            using var stream = new MemoryStream(bytes, writable: false);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    private static BitmapSource ApplyExifOrientation(BitmapFrame frame)
    {
        var orientation = 1;
        try
        {
            if (frame.Metadata is BitmapMetadata metadata &&
                metadata.ContainsQuery("/app1/ifd/{ushort=274}"))
            {
                orientation = Convert.ToInt32(
                    metadata.GetQuery("/app1/ifd/{ushort=274}"),
                    System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        catch
        {
            // EXIF metadata is optional; treat malformed orientation as normal.
        }

        Transform? transform = orientation switch
        {
            2 => new ScaleTransform(-1, 1, frame.PixelWidth / 2d, frame.PixelHeight / 2d),
            3 => new RotateTransform(180),
            4 => new ScaleTransform(1, -1, frame.PixelWidth / 2d, frame.PixelHeight / 2d),
            5 => BuildExifTransform(90, flipX: true),
            6 => new RotateTransform(90),
            7 => BuildExifTransform(270, flipX: true),
            8 => new RotateTransform(270),
            _ => null
        };

        if (transform is null)
            return frame;

        var transformed = new TransformedBitmap(frame, transform);
        if (transformed.CanFreeze)
            transformed.Freeze();
        return transformed;
    }

    private static TransformGroup BuildExifTransform(double angle, bool flipX)
    {
        var group = new TransformGroup();
        group.Children.Add(new RotateTransform(angle));
        if (flipX)
            group.Children.Add(new ScaleTransform(-1, 1));
        group.Freeze();
        return group;
    }

    private static CroppedBitmap CenterCrop(BitmapSource source)
    {
        var side = Math.Min(source.PixelWidth, source.PixelHeight);
        var left = (source.PixelWidth - side) / 2;
        var top = (source.PixelHeight - side) / 2;
        var crop = new CroppedBitmap(
            source,
            new Int32Rect(left, top, side, side));
        crop.Freeze();
        return crop;
    }

    private static byte[] EncodeJpeg(BitmapSource source, int targetSize, int quality)
    {
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);

        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(
                new SolidColorBrush(BackgroundColor),
                null,
                new Rect(0, 0, targetSize, targetSize));
            context.DrawImage(
                source,
                new Rect(0, 0, targetSize, targetSize));
        }

        var rendered = new RenderTargetBitmap(
            targetSize,
            targetSize,
            96,
            96,
            PixelFormats.Pbgra32);
        rendered.Render(visual);
        rendered.Freeze();

        var encoder = new JpegBitmapEncoder { QualityLevel = quality };
        encoder.Frames.Add(BitmapFrame.Create(rendered));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }
}
