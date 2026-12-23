using System.Reflection;
using CnGalWebSite.DrawingBed.Configuration;
using CnGalWebSite.DrawingBed.Models.DataModels;
using CnGalWebSite.DrawingBed.Models.ViewModels;
using CnGalWebSite.DrawingBed.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Bmp;
using SixLabors.ImageSharp.Formats.Gif;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.PixelFormats;

namespace CnGalWebSite.UnitTest;

[TestFixture]
public class DrawingBedImageUploadTests
{
    private string _root = null!;

    [SetUp]
    public void SetUp() => _root = Directory.CreateTempSubdirectory("drawingbed-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_root, true);

    [TestCase("cover.png", "JPEG", ".jpg")]
    [TestCase("cover.png", "WEBP", ".webp")]
    [TestCase("cover.jpg", "PNG", ".png")]
    [TestCase("cover.jpg", "GIF", ".gif")]
    [TestCase("cover.webp", "BMP", ".bmp")]
    [TestCase("cover.jfif", "JPEG", ".jpg")]
    [TestCase("cover", "PNG", ".png")]
    public async Task ImageUsesDetectedFormatInsteadOfFileName(string fileName, string format, string expected)
    {
        var (result, uploadedPath) = await UploadAsync(fileName, Encode(format));

        Assert.Multiple(() =>
        {
            Assert.That(result.Uploaded, Is.True);
            Assert.That(Path.GetExtension(uploadedPath), Is.EqualTo(expected));
            Assert.That(Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories), Is.Empty);
        });
    }

    [TestCase("cover.png", "<html><script>alert(1)</script></html>")]
    [TestCase("cover.jpg", "not an image")]
    public void NonImageContentIsRejected(string fileName, string content)
    {
        Assert.ThrowsAsync<UnknownImageFormatException>(() => UploadAsync(fileName, System.Text.Encoding.UTF8.GetBytes(content)));
        Assert.That(Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories), Is.Empty);
    }

    [Test]
    public void AudioStillRequiresAllowedExtension() =>
        Assert.ThrowsAsync<InvalidDataException>(() => UploadAsync("audio.exe", [0], UploadFileType.Audio));

    private static byte[] Encode(string format)
    {
        using var image = new Image<Rgba32>(8, 6, new Rgba32(200, 30, 60));
        using var stream = new MemoryStream();
        IImageEncoder encoder = format switch
        {
            "JPEG" => new JpegEncoder(),
            "WEBP" => new WebpEncoder(),
            "PNG" => new PngEncoder(),
            "GIF" => new GifEncoder(),
            _ => new BmpEncoder()
        };
        image.Save(stream, encoder);
        return stream.ToArray();
    }

    private async Task<(UploadResult Result, string UploadedPath)> UploadAsync(string fileName, byte[] content,
        UploadFileType type = UploadFileType.Image)
    {
        var uploadedPath = "";
        var environment = Stub<IWebHostEnvironment>((method, _) => method == "get_ContentRootPath" ? _root : null);
        var upload = Stub<IUploadService>((_, args) =>
        {
            uploadedPath = (string)args![0]!;
            return Task.FromResult("https://image.example/" + Path.GetFileName(uploadedPath));
        });
        var record = Stub<IRecordService>((method, _) => method == "Get" ? Task.FromResult<string>(null!) : Task.CompletedTask);
        var service = new FileService(Stub<IHttpClientFactory>((_, _) => null), environment,
            Options.Create(new FFmpegOptions()), NullLogger<FileService>.Instance, upload, record);
        using var stream = new MemoryStream(content);
        var file = new FormFile(stream, 0, content.Length, "files", fileName);
        return (await service.UploadFormFile(file, false, type: type), uploadedPath);
    }

    private static T Stub<T>(Func<string, object?[]?, object?> handler) where T : class
    {
        var proxy = DispatchProxy.Create<T, StubProxy>();
        ((StubProxy)(object)proxy).Handler = handler;
        return proxy;
    }

    public class StubProxy : DispatchProxy
    {
        public Func<string, object?[]?, object?> Handler { get; set; } = null!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Handler(targetMethod!.Name, args);
    }
}
