using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace CnGalWebSite.UnitTest;

[TestFixture, Explicit("Run local MainSite on 15225 with ImageApi pointing to local DrawingBed.")]
public class ImageUploadBrowserTests
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task FavoriteFolderCoverShowsDrawingBedRejection(bool recognizableImage)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var page = await browser.NewPageAsync();
        await page.RouteAsync("**/*", route => new Uri(route.Request.Url).IsLoopback
            ? route.ContinueAsync() : route.AbortAsync());
        await page.GotoAsync("http://127.0.0.1:15225/favoritefolders/create");
        await page.Locator("input[type=file]").SetInputFilesAsync(new FilePayload
        {
            Name = "cover.jpg",
            MimeType = "image/jpeg",
            Buffer = recognizableImage
                ? Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGMQCfgAAAHQAVVSFiZuAAAAAElFTkSuQmCC")
                : "not an image"u8.ToArray()
        });
        await page.GetByRole(AriaRole.Button, new() { Name = "直接上传" }).ClickAsync();
        var detail = page.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Alert);
        await Expect(detail).ToBeVisibleAsync();
        await Expect(detail).ToContainTextAsync(recognizableImage
            ? "图片内容与扩展名不匹配。实际格式为 PNG，请使用 .png 扩展名"
            : "上传失败，请检查文件是否有效");
    }
}
