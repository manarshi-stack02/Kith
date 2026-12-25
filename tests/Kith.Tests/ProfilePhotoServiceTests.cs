using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Kith.Services;

namespace Kith.Tests;

public sealed class ProfilePhotoServiceTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "Kith.ProfilePhoto.Tests",
        Guid.NewGuid().ToString("N"));

    private readonly ProfilePhotoService _service = new();

    public ProfilePhotoServiceTests()
    {
        Directory.CreateDirectory(_directory);
    }

    [Theory]
    [InlineData("photo.jpg")]
    [InlineData("photo.jpeg")]
    [InlineData("photo.PNG")]
    [InlineData("photo.webp")]
    [InlineData("photo.BMP")]
    public void IsSupportedImageFile_AcceptsSupportedExtensionsCaseInsensitively(string fileName)
    {
        var path = Path.Combine(_directory, fileName);
        File.WriteAllBytes(path, [1, 2, 3]);

        Assert.True(_service.IsSupportedImageFile(path));
    }

    [Fact]
    public void TryGetFirstSupportedImagePath_SkipsUnsupportedAndMissingPaths()
    {
        var text = Path.Combine(_directory, "notes.txt");
        var image = Path.Combine(_directory, "profile.PNG");
        File.WriteAllText(text, "not an image");
        File.WriteAllBytes(image, [1, 2, 3]);

        var selected = _service.TryGetFirstSupportedImagePath(
            [Path.Combine(_directory, "folder"), text, image]);

        Assert.Equal(Path.GetFullPath(image), selected);
    }

    [Fact]
    public void ProcessImageBytesToBase64_CenterCropsWideImageTo160Square()
    {
        var bytes = CreatePng(400, 200, transparent: false);
        var base64 = _service.ProcessImageBytesToBase64(bytes);

        Assert.True(base64.Length <= ProfilePhotoService.MaxBase64Length);
        var decoded = Assert.IsType<BitmapImage>(_service.DecodeBase64ToImage(base64));
        Assert.Equal(160, decoded.PixelWidth);
        Assert.Equal(160, decoded.PixelHeight);
        var jpegBytes = Convert.FromBase64String(base64);
        Assert.Equal(0xFF, jpegBytes[0]);
        Assert.Equal(0xD8, jpegBytes[1]);
    }

    [Fact]
    public void ProcessImageBytesToBase64_CompositesTransparentPngIntoJpeg()
    {
        var bytes = CreatePng(64, 64, transparent: true);
        var base64 = _service.ProcessImageBytesToBase64(bytes);

        Assert.True(base64.Length <= ProfilePhotoService.MaxBase64Length);
        var decoded = _service.DecodeBase64ToImage(base64);
        Assert.NotNull(decoded);
        Assert.Equal(160, decoded!.PixelWidth);
        Assert.Equal(160, decoded.PixelHeight);
    }

    [Fact]
    public void DecodeBase64ToImage_ReturnsFrozenBitmapAndHandlesInvalidInput()
    {
        var base64 = _service.ProcessImageBytesToBase64(CreatePng(160, 160, transparent: false));
        var image = _service.DecodeBase64ToImage(base64);

        Assert.NotNull(image);
        Assert.True(image!.IsFrozen);
        Assert.Equal(160, image.PixelWidth);
        Assert.Null(_service.DecodeBase64ToImage(null));
        Assert.Null(_service.DecodeBase64ToImage(string.Empty));
        Assert.Null(_service.DecodeBase64ToImage("this-is-not-base64"));
    }

    private static byte[] CreatePng(int width, int height, bool transparent)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            var color = transparent
                ? Color.FromArgb(0, 255, 0, 0)
                : Color.FromRgb(180, 80, 60);
            context.DrawRectangle(new SolidColorBrush(color), null, new Rect(0, 0, width, height));

            if (transparent)
                context.DrawRectangle(
                    new SolidColorBrush(Color.FromArgb(255, 30, 120, 80)),
                    null,
                    new Rect(width / 4d, height / 4d, width / 2d, height / 2d));
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }
}
