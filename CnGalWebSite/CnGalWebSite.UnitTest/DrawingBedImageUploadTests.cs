using System.Buffers.Binary;
using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using CnGalWebSite.DrawingBed.Configuration;
using CnGalWebSite.DrawingBed.Helper.Services;
using CnGalWebSite.DrawingBed.Models.DataModels;
using CnGalWebSite.DrawingBed.Models.ViewModels;
using CnGalWebSite.DrawingBed.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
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
using VipsImage = NetVips.Image;

namespace CnGalWebSite.UnitTest;

[TestFixture]
public class DrawingBedImageUploadTests
{
    private string _root = null!;

    private static readonly FFmpegOptions DefaultFfmpegOptions = new ConfigurationBuilder()
        .AddJsonFile("Fixtures/DrawingBed/appsettings.json").Build()
        .GetRequiredSection(FFmpegOptions.SectionName).Get<FFmpegOptions>()!;

    [Test]
    public void DefaultAudioConfigurationUsesSystemFfmpeg()
    {
        var path = FfmpegAudioTranscoder.ResolveFfmpegPath(DefaultFfmpegOptions.Path, isLinuxOverride: true);
        Assert.That(path, Is.EqualTo(File.Exists("/usr/bin/ffmpeg") ? "/usr/bin/ffmpeg" : "ffmpeg"));
    }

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

    // 大标签用例：xFFmpeg.NET 7.1.3 读取此类文件的信息时会一直卡住
    [TestCase(0)]
    [TestCase(200_000)]
    public async Task AudioDurationIsReadFromConvertedFile(int commentLength)
    {
        var ffmpeg = FfmpegAudioTranscoder.ResolveFfmpegPath(DefaultFfmpegOptions.Path);
        var ffprobe = FfmpegAudioTranscoder.ResolveFfprobePath(ffmpeg);
        if (!IsInstalled(ffmpeg) || !IsInstalled(ffprobe))
        {
            Assert.Ignore("需要安装 ffmpeg 和 ffprobe");
        }

        var (result, uploadedPath) = await UploadAsync("audio.wav", SilentWav(15, commentLength), UploadFileType.Audio)
            .WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Multiple(() =>
        {
            Assert.That(result.Uploaded, Is.True);
            Assert.That(Path.GetExtension(uploadedPath), Is.EqualTo(".mp3"));
            Assert.That(result.Duration!.Value.TotalSeconds, Is.EqualTo(15).Within(0.2));
            Assert.That(Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories), Is.Empty);
        });

        static bool IsInstalled(string tool)
        {
            if (Path.IsPathRooted(tool))
            {
                return File.Exists(tool);
            }

            var executable = OperatingSystem.IsWindows() ? Path.ChangeExtension(tool, ".exe") : tool;
            return (Environment.GetEnvironmentVariable("PATH") ?? "")
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
                .Any(dir => File.Exists(Path.Combine(dir, executable)));
        }
    }

    [TestCase("cover.png")]
    [TestCase("cover.avif")]
    public async Task AvifBecomesWebpAndKeepsTransparency(string fileName)
    {
        using var opaque = (VipsImage.Black(64, 32, bands: 3) + new double[] { 200, 30, 60 }).Cast(NetVips.Enums.BandFormat.Uchar);
        using var alpha = (VipsImage.Black(32, 32) + 255).Cast(NetVips.Enums.BandFormat.Uchar).Join(VipsImage.Black(32, 32), NetVips.Enums.Direction.Horizontal);
        using var source = opaque.Copy(interpretation: NetVips.Enums.Interpretation.Srgb).Bandjoin(alpha);

        var (result, uploadedPath, uploaded) = await UploadWithContentAsync(fileName, Avif(source));

        using var image = Image.Load<Rgba32>(uploaded);
        Assert.Multiple(() =>
        {
            Assert.That(result.Uploaded, Is.True);
            Assert.That(Path.GetExtension(uploadedPath), Is.EqualTo(".webp"));
            Assert.That(image.Metadata.DecodedImageFormat!.Name, Is.EqualTo("Webp").IgnoreCase);
            Assert.That(image.Metadata.GetWebpMetadata().FileFormat, Is.EqualTo(WebpFileFormatType.Lossy));
            Assert.That((image.Width, image.Height), Is.EqualTo((64, 32)));
            Assert.That(image[8, 16].A, Is.EqualTo(255));
            Assert.That((int)image[8, 16].R, Is.EqualTo(200).Within(8));
            Assert.That(image[56, 16].A, Is.Zero);
            Assert.That(Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories), Is.Empty);
        });
    }

    [Test]
    public async Task HighBitDepthAvifIsConvertedToEightBit()
    {
        using var source = (VipsImage.Black(32, 32, bands: 3) + new double[] { 200, 30, 60 }).Cast(NetVips.Enums.BandFormat.Uchar)
            .Copy(interpretation: NetVips.Enums.Interpretation.Srgb);

        var (_, _, uploaded) = await UploadWithContentAsync("cover.avif", Avif(source, 10));

        using var image = Image.Load<Rgba32>(uploaded);
        Assert.That((int)image[16, 16].R, Is.EqualTo(200).Within(8));
        Assert.That((int)image[16, 16].G, Is.EqualTo(30).Within(8));
    }

    [Test]
    public async Task AvifRotationIsApplied()
    {
        using var source = VipsImage.Black(64, 32, bands: 3).Copy(interpretation: NetVips.Enums.Interpretation.Srgb)
            .Mutate(image => image.Set(NetVips.GValue.GIntType, "orientation", 6));

        var (_, _, uploaded) = await UploadWithContentAsync("cover.avif", Avif(source));

        var info = Image.Identify(uploaded);
        Assert.That((info.Width, info.Height), Is.EqualTo((32, 64)));
    }

    [Test]
    public async Task AvifWithExtendedSizeHeaderIsConverted()
    {
        using var source = VipsImage.Black(64, 32, bands: 3).Copy(interpretation: NetVips.Enums.Interpretation.Srgb);
        var content = Avif(source);
        // 改用 64 位长度字段，并去掉末尾两个兼容标记以保持总长度，避免影响后续数据的偏移
        var size = BinaryPrimitives.ReadInt32BigEndian(content);
        var brands = content[8..(size - 8)];
        Assert.That(brands, Has.Length.GreaterThanOrEqualTo(8));
        BinaryPrimitives.WriteUInt32BigEndian(content, 1);
        BinaryPrimitives.WriteUInt64BigEndian(content.AsSpan(8), (ulong)size);
        brands.CopyTo(content, 16);

        var (_, uploadedPath, _) = await UploadWithContentAsync("cover.avif", content);

        Assert.That(Path.GetExtension(uploadedPath), Is.EqualTo(".webp"));
    }

    [Test]
    public async Task CancellationWhileWaitingForAvifConversionLeavesNoOutput()
    {
        var source = await SaveAvifAsync();
        using var cancellation = new CancellationTokenSource();
        var conversionLock = (SemaphoreSlim)ConverterType.GetField("ConversionLock", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        await conversionLock.WaitAsync();
        try
        {
            // 直接调用转换步骤，确保取消发生在排队阶段而不是读取文件头时
            var convert = ConverterType.GetMethod("ConvertToWebpAsync")!.CreateDelegate<Func<string, CancellationToken, Task<string>>>();
            var conversion = convert(source, cancellation.Token);
            Assert.That(conversion.IsCompleted, Is.False);
            await cancellation.CancelAsync();

            Assert.That(async () => await conversion.WaitAsync(TimeSpan.FromSeconds(5)), Throws.InstanceOf<OperationCanceledException>());
        }
        finally
        {
            conversionLock.Release();
        }
        Assert.That(Directory.EnumerateFiles(_root), Is.EqualTo(new[] { source }));
    }

    [Test]
    public async Task CancellationDuringAvifConversionLeavesNoOutput()
    {
        var source = await SaveAvifAsync();
        // 直接调用转换步骤：它只在编码完成后检查取消，传入已取消的令牌即可稳定覆盖该检查
        var convert = ConverterType.GetMethod("ConvertToWebp", BindingFlags.NonPublic | BindingFlags.Static)!
            .CreateDelegate<Func<string, CancellationToken, string>>();

        Assert.That(() => convert(source, new CancellationToken(true)), Throws.InstanceOf<OperationCanceledException>());
        Assert.That(Directory.EnumerateFiles(_root), Is.EqualTo(new[] { source }));
    }

    [Test]
    public async Task OtherFormatsDoNotDependOnLibvips()
    {
        var source = Path.Combine(_root, "source.upload");
        await File.WriteAllBytesAsync(source, Encode("JPEG"));
        // 在独立上下文中加载图床程序集并禁用 NetVips，模拟原生库不可用
        var context = new WithoutNetVipsContext();
        var policy = context.LoadFromAssemblyPath(typeof(UploadFilePolicy).Assembly.Location).GetType(typeof(UploadFilePolicy).FullName!)!;
        var normalize = policy.GetMethod(nameof(UploadFilePolicy.NormalizeImageAsync))!
            .CreateDelegate<Func<string, CancellationToken, Task<string>>>();

        Assert.That(Path.GetExtension(await normalize(source, default)), Is.EqualTo(".jpg"));

        await File.WriteAllBytesAsync(source, Avif(VipsImage.Black(8, 8)));
        Assert.That(async () => await normalize(source, default), Throws.Exception, "NetVips 应已被禁用");
    }

    [Test]
    public async Task JpegCommentResemblingFileTypeBoxIsAccepted()
    {
        // 注释段长度 0x6674 与内容开头 "yp" 恰好组成 "ftyp"
        var comment = new byte[2 + 0x6674];
        new byte[] { 0xFF, 0xFE }.CopyTo(comment, 0);
        "ftyp"u8.CopyTo(comment.AsSpan(2));
        var jpeg = Encode("JPEG");

        var (_, uploadedPath) = await UploadAsync("cover.jpg", [.. jpeg[..2], .. comment, .. jpeg[2..]]);

        Assert.That(Path.GetExtension(uploadedPath), Is.EqualTo(".jpg"));
    }

    [Test]
    public void OversizedFileTypeBoxIsRejected()
    {
        // 动图标记位于读取范围之外
        var content = new byte[8192];
        BinaryPrimitives.WriteUInt32BigEndian(content, 8192);
        "ftypavif"u8.CopyTo(content.AsSpan(4));
        "avis"u8.CopyTo(content.AsSpan(8188));

        AssertRejected(content, "图片文件头超出限制");
    }

    [Test]
    public void OversizedAvifIsRejectedBeforeDecoding()
    {
        using var source = VipsImage.Black(64, 32, bands: 3).Copy(interpretation: NetVips.Enums.Interpretation.Srgb);
        var content = Avif(source);
        // 直接放大 ispe 声明的宽高，像素数据仍为 64×32
        var offset = content.AsSpan().IndexOf("ispe"u8) + 8;
        BinaryPrimitives.WriteUInt32BigEndian(content.AsSpan(offset), 8000);
        BinaryPrimitives.WriteUInt32BigEndian(content.AsSpan(offset + 4), 8000);

        AssertRejected(content, "图片尺寸或动画帧数超出限制");
    }

    [Test]
    public void CorruptedAvifIsRejected()
    {
        using var source = VipsImage.Gaussnoise(64, 64).Cast(NetVips.Enums.BandFormat.Uchar);
        var content = Avif(source);
        AssertRejected(content[..(content.Length / 2)], "AVIF 图片无法解码，文件可能已损坏");
    }

    [Test]
    public void AnimatedAvifIsRejected() =>
        AssertRejected([0, 0, 0, 24, .. "ftypavis"u8, 0, 0, 0, 0, .. "avifmif1"u8], "暂不支持 AVIF 动图，请转换为 GIF 或 WebP");

    [Test]
    public void HeicIsNotTreatedAsAvif() =>
        Assert.ThrowsAsync<UnknownImageFormatException>(() =>
            UploadAsync("cover.png", [0, 0, 0, 24, .. "ftypheic"u8, 0, 0, 0, 0, .. "mif1heic"u8]));

    [Test]
    public async Task CropImageByRectCropsExpectedQuadrant()
    {
        using var source = new Image<Rgba32>(40, 20);
        for (var y = 0; y < 20; y++)
        {
            for (var x = 0; x < 40; x++)
            {
                source[x, y] = (x < 20, y < 10) switch
                {
                    (true, true) => new Rgba32(255, 0, 0, 255),
                    (false, true) => new Rgba32(0, 255, 0, 255),
                    (true, false) => new Rgba32(0, 0, 255, 255),
                    (false, false) => new Rgba32(255, 255, 0, 255)
                };
            }
        }

        using var ms = new MemoryStream();
        source.Save(ms, new PngEncoder());

        var (result, _, uploaded) = await UploadWithContentAsync(
            "quadrants.png", ms.ToArray(), cropX: 0.5, cropY: 0.5, cropW: 0.5, cropH: 0.5);

        using var cropped = Image.Load<Rgba32>(uploaded);
        Assert.Multiple(() =>
        {
            Assert.That(result.Uploaded, Is.True);
            Assert.That((cropped.Width, cropped.Height), Is.EqualTo((20, 10)));
            Assert.That(cropped[10, 5], Is.EqualTo(new Rgba32(255, 255, 0, 255)));
        });
    }

    [Test]
    public async Task CropImageByRectClampsBoundaryCoordinates()
    {
        var (result, _, uploaded) = await UploadWithContentAsync(
            "edge.png", Encode("PNG"), cropX: 0.9999, cropY: 0.9999, cropW: 0.5, cropH: 0.5);

        using var cropped = Image.Load<Rgba32>(uploaded);
        Assert.Multiple(() =>
        {
            Assert.That(result.Uploaded, Is.True);
            Assert.That(cropped.Width, Is.GreaterThanOrEqualTo(1));
            Assert.That(cropped.Height, Is.GreaterThanOrEqualTo(1));
        });
    }

    [Test]
    public async Task CropImageByRectPreservesAnimatedGifFrames()
    {
        using var gif = new Image<Rgba32>(20, 20, new Rgba32(255, 0, 0, 255));
        using var frame2 = new Image<Rgba32>(20, 20, new Rgba32(0, 255, 0, 255));
        using var frame3 = new Image<Rgba32>(20, 20, new Rgba32(0, 0, 255, 255));
        gif.Frames.AddFrame(frame2.Frames.RootFrame);
        gif.Frames.AddFrame(frame3.Frames.RootFrame);
        using var ms = new MemoryStream();
        gif.Save(ms, new GifEncoder());

        var (result, uploadedPath, uploaded) = await UploadWithContentAsync(
            "anim.gif", ms.ToArray(), cropX: 0.25, cropY: 0.25, cropW: 0.5, cropH: 0.5);

        using var cropped = Image.Load<Rgba32>(uploaded);
        Assert.Multiple(() =>
        {
            Assert.That(result.Uploaded, Is.True);
            Assert.That(Path.GetExtension(uploadedPath), Is.EqualTo(".gif"));
            Assert.That(cropped.Frames.Count, Is.EqualTo(3));
            Assert.That((cropped.Width, cropped.Height), Is.EqualTo((10, 10)));
        });
    }

    [Test]
    public void FileUploadServiceBuildUploadUriUsesInvariantCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            var uriWithoutCrop = FileUploadService.BuildUploadUri("https://img.example/", ImageAspectType._4_1A2, gallery: true);
            var uriWithCrop = FileUploadService.BuildUploadUri(
                "https://img.example/", ImageAspectType._16_9, gallery: false,
                new ImageCropRect(0.125, 0.25, 0.5, 0.75));

            Assert.Multiple(() =>
            {
                Assert.That(uriWithoutCrop, Is.EqualTo("https://img.example/api/files/Upload?x=4&y=1.2&gallery=True"));
                Assert.That(uriWithCrop, Is.EqualTo("https://img.example/api/files/Upload?x=460&y=215&gallery=False&cropX=0.125&cropY=0.25&cropW=0.5&cropH=0.75"));
            });
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static Type ConverterType =>
        typeof(UploadFilePolicy).Assembly.GetType("CnGalWebSite.DrawingBed.Services.AvifImageConverter")!;

    private async Task<string> SaveAvifAsync()
    {
        using var image = VipsImage.Black(64, 32, bands: 3).Copy(interpretation: NetVips.Enums.Interpretation.Srgb);
        var path = Path.Combine(_root, "source.upload");
        await File.WriteAllBytesAsync(path, Avif(image));
        return path;
    }

    private sealed class WithoutNetVipsContext() : AssemblyLoadContext(nameof(WithoutNetVipsContext))
    {
        protected override Assembly? Load(AssemblyName assemblyName) =>
            assemblyName.Name == "NetVips" ? throw new FileNotFoundException("NetVips 已禁用") : null;
    }

    private void AssertRejected(byte[] content, string message)
    {
        var exception = Assert.ThrowsAsync<InvalidDataException>(() => UploadAsync("cover.png", content));
        Assert.That(exception!.Message, Is.EqualTo(message));
        Assert.That(Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories), Is.Empty);
    }

    private static byte[] Avif(VipsImage image, int bitdepth = 8) =>
        image.HeifsaveBuffer(q: 90, bitdepth: bitdepth, compression: NetVips.Enums.ForeignHeifCompression.Av1);

    private static byte[] SilentWav(int seconds, int commentLength)
    {
        const int sampleRate = 8000;
        var dataSize = sampleRate * 2 * seconds;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + 20 + commentLength + dataSize);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(sampleRate);
        writer.Write(sampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("LIST"u8);
        writer.Write(12 + commentLength);
        writer.Write("INFOICMT"u8);
        writer.Write(commentLength);
        writer.Write(Enumerable.Repeat((byte)'x', commentLength).ToArray());
        writer.Write("data"u8);
        writer.Write(dataSize);
        writer.Write(new byte[dataSize]);
        return stream.ToArray();
    }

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
        var (result, uploadedPath, _) = await UploadWithContentAsync(fileName, content, type);
        return (result, uploadedPath);
    }

    private async Task<(UploadResult Result, string UploadedPath, byte[] Uploaded)> UploadWithContentAsync(string fileName,
        byte[] content, UploadFileType type = UploadFileType.Image,
        double x = 0, double y = 0, double cropX = 0, double cropY = 0, double cropW = 0, double cropH = 0)
    {
        var uploadedPath = "";
        byte[] uploaded = [];
        var environment = Stub<IWebHostEnvironment>((method, _) => method == "get_ContentRootPath" ? _root : null);
        var upload = Stub<IUploadService>((_, args) =>
        {
            uploadedPath = (string)args![0]!;
            uploaded = File.ReadAllBytes(uploadedPath);
            return Task.FromResult("https://image.example/" + Path.GetFileName(uploadedPath));
        });
        var record = Stub<IRecordService>((method, _) => method == "Get" ? Task.FromResult<string>(null!) : Task.CompletedTask);
        var transcoder = new FfmpegAudioTranscoder(Options.Create(DefaultFfmpegOptions), NullLogger<FfmpegAudioTranscoder>.Instance);
        var service = new FileService(Stub<IHttpClientFactory>((_, _) => null), environment,
            transcoder, NullLogger<FileService>.Instance, upload, record);
        using var stream = new MemoryStream(content);
        var file = new FormFile(stream, 0, content.Length, "files", fileName);
        return (await service.UploadFormFile(file, false, x: x, y: y, type: type, cropX: cropX, cropY: cropY, cropW: cropW, cropH: cropH), uploadedPath, uploaded);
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
