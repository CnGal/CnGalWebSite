using NetVips;
using System.Buffers.Binary;
using System.Text;

namespace CnGalWebSite.DrawingBed.Services;

/// <summary>
/// ImageSharp 不支持 AVIF，由 libvips 解码后重新编码为 WebP
/// </summary>
internal static class AvifImageConverter
{
    private const int MaxWebpDimension = 16383;
    private const int WebpQuality = 85;
    private const int MaxFileTypeBoxBytes = 4096;
    // 接近像素上限的图片解码需约 800 MB 内存，逐张处理以避免并发时超出容器限制
    private static readonly SemaphoreSlim ConversionLock = new(1, 1);

    /// <summary>
    /// 根据 ISO BMFF 的 ftyp 数据块判断是否为 AVIF，动图会被拒绝
    /// </summary>
    public static async Task<bool> IsAvifAsync(string source, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(source);
        var buffer = new byte[MaxFileTypeBoxBytes];
        var read = await stream.ReadAtLeastAsync(buffer, buffer.Length, false, cancellationToken);
        if (read < 16 || Encoding.ASCII.GetString(buffer, 4, 4) != "ftyp")
            return false;

        ulong size = BinaryPrimitives.ReadUInt32BigEndian(buffer);
        var headerSize = 8;
        if (size == 1) // 实际长度存放在随后的 64 位字段中
        {
            size = BinaryPrimitives.ReadUInt64BigEndian(buffer.AsSpan(headerSize));
            headerSize = 16;
        }
        var end = (int)Math.Min(size, (ulong)read);
        var brands = new List<string>();
        for (var offset = headerSize; offset + 4 <= end; offset += 4)
        {
            if (offset != headerSize + 4) // 跳过次版本号
                brands.Add(Encoding.ASCII.GetString(buffer, offset, 4));
        }
        if (brands.Contains("avis"))
            throw new InvalidDataException("暂不支持 AVIF 动图，请转换为 GIF 或 WebP");
        if (!brands.Contains("avif"))
            return false;
        if (size > MaxFileTypeBoxBytes) // 未读取的部分可能包含动图标记
            throw new InvalidDataException("图片文件头超出限制");
        return true;
    }

    /// <summary>
    /// 将 AVIF 静态图转换为 8 位 sRGB WebP，保留透明通道、应用旋转信息并去除元数据
    /// </summary>
    public static async Task<string> ConvertToWebpAsync(string source, CancellationToken cancellationToken)
    {
        await ConversionLock.WaitAsync(cancellationToken);
        try
        {
            return ConvertToWebp(source, cancellationToken);
        }
        finally
        {
            ConversionLock.Release();
        }
    }

    private static string ConvertToWebp(string source, CancellationToken cancellationToken)
    {
        NativeLibrary.EnsureInitialized();
        var destination = Path.Combine(Path.GetDirectoryName(source), Guid.NewGuid().ToString("N") + ".webp");
        try
        {
            // 此处只读取文件头，尺寸检查通过后才会解码像素
            using var image = Image.Heifload(source, access: Enums.Access.Sequential);
            UploadFilePolicy.ValidateDimensions(image.Width, image.Height, 1);
            if (image.Width > MaxWebpDimension || image.Height > MaxWebpDimension)
                throw new InvalidDataException($"AVIF 图片单边不能超过 {MaxWebpDimension} 像素");
            using var converted = image.Contains("icc-profile-data")
                ? image.IccTransform("srgb", embedded: true, depth: 8)
                : image.Colourspace(Enums.Interpretation.Srgb);
            // 直接编码解码后的像素，不会带入原始文件中附加的内容
            converted.Webpsave(destination, q: WebpQuality, keep: Enums.ForeignKeep.None);
            // libvips 转换过程不响应取消，完成后再检查，避免继续上传
            cancellationToken.ThrowIfCancellationRequested();
            return destination;
        }
        catch (Exception ex)
        {
            File.Delete(destination);
            if (ex is VipsException)
                throw new InvalidDataException("AVIF 图片无法解码，文件可能已损坏", ex);
            throw;
        }
    }

    /// <summary>
    /// 仅在转换 AVIF 时初始化 libvips，原生库不可用时不影响其他格式上传
    /// </summary>
    private static class NativeLibrary
    {
        static NativeLibrary()
        {
            // 上传内容不可信，只开放 HEIF 容器加载器
            Operation.Block("VipsForeignLoad", true);
            Operation.Block("VipsForeignLoadHeif", false);
            // 图片不会重复处理，关闭缓存并限制线程数以控制内存占用
            Cache.Max = 0;
            NetVips.NetVips.Concurrency = 1;
        }

        public static void EnsureInitialized()
        {
        }
    }
}
