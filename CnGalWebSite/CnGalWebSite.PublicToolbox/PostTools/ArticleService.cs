using CnGalWebSite.Core.Services;
using CnGalWebSite.DataModel.Helper;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Articles;
using CnGalWebSite.PublicToolbox.Models;
using CnGalWebSite.Helper.Extensions;

using CnGalWebSite.PublicToolbox.DataRepositories;
using CnGalWebSite.PublicToolbox.Helpers;
using HtmlAgilityPack;
using Markdig;
using Markdig.Extensions.Figures;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Json;
using System.Text;
using System.Threading.Tasks;

namespace CnGalWebSite.PublicToolbox.PostTools
{
    public class ArticleService:IArticleService
    {
        private static readonly MarkdownPipeline DefaultMarkdownPipeline = new MarkdownPipelineBuilder()
            .UseAdvancedExtensions()
            .UseSoftlineBreakAsHardlineBreak()
            .Build();

        private readonly IHttpService _httpService;
        private readonly IImageService _imageService;
        private readonly IRepository<RepostArticleModel> _outlinkArticleRepository;
        private readonly ILogger<ArticleService> _logger;

        public event Action<KeyValuePair<OutputLevel, string>> ProgressUpdate;

        public ArticleService(IHttpService httpService, IRepository<RepostArticleModel> outlinkArticleRepository, IImageService imageService, ILogger<ArticleService> logger)
        {
            _httpService = httpService;
            _outlinkArticleRepository = outlinkArticleRepository;
            _imageService = imageService;
            _logger = logger;
        }

        public async Task ProcArticle(RepostArticleModel model, IEnumerable<string> articles, IEnumerable<string> games)
        {
            OnProgressUpdate(model, OutputLevel.Infor, $"开始处理链接 {model.Url}");

            var tempArticle = _outlinkArticleRepository.GetAll().FirstOrDefault(s => s.Url == model.Url);
            if (tempArticle != null)
            {
                if (tempArticle.PostTime != null)
                {
                    OnProgressUpdate(model, OutputLevel.Dager, $"-> 链接 {model.Url} 已于 {tempArticle.PostTime} 提交审核[Id:{tempArticle.Id}]");
                    return;
                }
                //复制数据
                tempArticle.Title = string.IsNullOrWhiteSpace(model.Title) ? tempArticle.Title : model.Title;
                tempArticle.IsCreatedByCurrentUser = model.IsCreatedByCurrentUser;
                model.SynchronizationProperties(tempArticle);
            }
            else
            {
                try
                {
                    OnProgressUpdate(model, OutputLevel.Infor, $"获取文章内容");
                    await GetArticleContext(model);
                    await _outlinkArticleRepository.InsertAsync(model);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "获取链接内容失败 {Link}", model.Url);
                    OnProgressUpdate(model, OutputLevel.Dager, "获取文章失败，请检查链接格式或联系管理员");
                    return;
                }

                
            }
            if (articles.Any(s => s == model.Title))
            {
                OnProgressUpdate(model, OutputLevel.Dager, $"与现有文章《{model.Title}》重名，请自定义标题");
                return;
            }

            model.CompleteTaskCount++;
            OnProgressUpdate(model, OutputLevel.Infor, $"裁剪主图");

            await CutImage(model);
            model.CompleteTaskCount++;

            CreateArticleViewModel article = null;
            try
            {
                OnProgressUpdate(model, OutputLevel.Infor, $"生成文章");
                 article = GenerateArticle(model, games);
                model.CompleteTaskCount++;
            }
            catch(Exception ex)
            {
                _logger.LogError(ex, "生成文章失败 {Link}", model.Url);
                OnProgressUpdate(model, OutputLevel.Dager, "生成文章失败，原因：" + ex.Message);
                return;
            }
          

            OnProgressUpdate(model, OutputLevel.Infor, $"提交审核");

            model.Id = await SubmitArticle(article);
            if (model.Id == 0)
            {
                _logger.LogError("提交文章审核失败 {Link}", model.Url);
                OnProgressUpdate(model, OutputLevel.Dager, "提交文章审核失败");
                return;
            }

            model.PostTime = DateTime.Now.ToCstTime();
            await _outlinkArticleRepository.SaveAsync();

            model.CompleteTaskCount++;
            OnProgressUpdate(model, OutputLevel.Infor, $"成功处理 {model.Url}");

        }

        public async Task CutImage(RepostArticleModel model)
        {
            if (string.IsNullOrWhiteSpace(model.Image) == false && model.IsCutImage == false)
            {
                model.Image = await _imageService.GetImage(model.Image, 460, 215);
                model.IsCutImage = model.Image.Contains("image.cngal");
                if (model.IsCutImage)
                {
                    OnProgressUpdate(model, OutputLevel.Infor, "成功裁剪主图");
                }
                else
                {
                    OnProgressUpdate(model, OutputLevel.Warning, "裁剪主图失败，请在提交完成后手动修正");
                }
            }
        }



        protected void OnProgressUpdate(RepostArticleModel model, OutputLevel level, string infor)
        {
            if (level == OutputLevel.Dager)
            {
                model.Error = infor;
            }
            ProgressUpdate?.Invoke(new KeyValuePair<OutputLevel, string>(level, infor));
        }


        private static string ReadArticleMarkdown(HtmlNode body, string platform)
        {
            var html = body?.InnerHtml;
            var markdown = string.IsNullOrWhiteSpace(html) ? null : new ReverseMarkdown.Converter().Convert(html);
            if (string.IsNullOrWhiteSpace(markdown))
            {
                throw new InvalidDataException($"无法获取{platform}文章正文，请检查链接或页面是否需要登录");
            }

            return markdown;
        }

        private async Task ProcZhiHuArticleFromHtmlAsync(RepostArticleModel model, string html)
        {
            var document = new HtmlDocument();
            document.LoadHtml(html ?? string.Empty);
            var main = document.GetElementbyId("root")?.Descendants().FirstOrDefault(node => node.HasClass("App-main"));
            var article = main?.Descendants("article").FirstOrDefault()
                ?? main?.ChildNodes.FirstOrDefault(node => node.NodeType == HtmlNodeType.Element)?.ChildNodes.MaxBy(node => node.InnerText.Length);

            // 兼容旧版专栏中没有正文类名的嵌套结构。
            var body = article?.Descendants().FirstOrDefault(node => node.HasClass("Post-RichTextContainer"))
                ?? article?.ChildNodes
                    .Where(node => node.Name is "div" or "section" && !node.HasClass("Post-Header"))
                    .MaxBy(node => node.InnerText.Length)
                    ?.ChildNodes.LastOrDefault(node => node.NodeType == HtmlNodeType.Element)
                    ?.ChildNodes.LastOrDefault(node => node.NodeType == HtmlNodeType.Element);
            var markdown = ReadArticleMarkdown(body, "知乎");
            var title = article.Descendants("h1").FirstOrDefault()?.InnerText;
            var author = article.Descendants().FirstOrDefault(node => node.HasClass("AuthorInfo-head"))?.InnerText;
            foreach (var node in article.ChildNodes)
            {
                var text = node.InnerText.Trim();
                if (!text.StartsWith("发布于 ") && !text.StartsWith("编辑于 ")) continue;
                var time = text[4..];
                if (DateTime.TryParseExact(time, "yyyy-MM-dd HH:mm", null, System.Globalization.DateTimeStyles.None, out var published))
                {
                    model.PublishTime = published;
                    break;
                }
            }

            model.MainPage = await ProgressImage(model, markdown);
            if (string.IsNullOrWhiteSpace(model.Title))
            {
                model.Title = string.IsNullOrWhiteSpace(title) ? model.MainPage.Abbreviate(10) : title;
            }
            model.OriginalAuthor = ToolHelper.MidStrEx(model.MainPage, "原作者：", "\r").Replace("*", "").Split("丨").FirstOrDefault()?.Trim();
            if (string.IsNullOrWhiteSpace(model.OriginalAuthor))
            {
                model.OriginalAuthor = author;
            }
            model.Image = model.MainPage.GetImageLinks().FirstOrDefault();
        }

        private async Task ProcBilibiliArticleFromHtmlAsync(RepostArticleModel model, string html)
        {
            var document = new HtmlDocument();
            document.LoadHtml(html ?? string.Empty);
            var markdown = ReadArticleMarkdown(document.GetElementbyId("read-article-holder"), "哔哩哔哩");
            var detail = document.GetElementbyId("app")?.Descendants().FirstOrDefault(node => node.HasClass("article-detail"));
            var title = detail?.Descendants().FirstOrDefault(node => node.HasClass("inner-title"))?.InnerText;
            var author = detail?.Descendants().FirstOrDefault(node => node.HasClass("up-info"))?.InnerText;
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(author))
            {
                OnProgressUpdate(model, OutputLevel.Warning, "获取标题或作者失败");
            }

            var time = detail?.Descendants().FirstOrDefault(node => node.HasClass("publish-text"))?.InnerText;
            if (DateTime.TryParse(time, out var published))
            {
                model.PublishTime = published;
            }
            else
            {
                OnProgressUpdate(model, OutputLevel.Warning, "获取时间失败");
            }

            model.MainPage = await ProgressImage(model, markdown);
            if (string.IsNullOrWhiteSpace(model.Title))
            {
                model.Title = string.IsNullOrWhiteSpace(title) ? model.MainPage.Abbreviate(10) : title;
            }
            model.OriginalAuthor = author;
            model.Image = model.MainPage.GetImageLinks().FirstOrDefault();
        }

        public async Task<string> ProgressImage(RepostArticleModel model,string text)
        {

                var figures = text.Split("</figure>");

                model.TotalTaskCount += figures.Count();

                foreach (var item in figures)
                {
                    var textTemp = item.Split("<figure");
                    if (textTemp.Length > 1)
                    {
                        //获取图片链接
                        var image = ToolHelper.MidStrEx(textTemp[1], "data-original=\"", "\">").Split('@').FirstOrDefault();
                        if (string.IsNullOrWhiteSpace(image))
                        {
                            image = ToolHelper.MidStrEx(textTemp[1], "data-src=\"", "\"").Split('@').FirstOrDefault();
                        }
                        if (string.IsNullOrWhiteSpace(image))
                        {
                            image = ToolHelper.MidStrEx(textTemp[1], "<img src=\"", "\"").Split('@').FirstOrDefault();
                        }
                        if (string.IsNullOrWhiteSpace(image))
                        {
                            continue;
                        }

                    //获取注释
                    var figcaption = textTemp[1].MidStrEx("<figcaption", ">");
                        var figure = textTemp[1].MidStrEx($"<figcaption{figcaption}>", "</figcaption>");

                        OnProgressUpdate(model, OutputLevel.Infor, $"获取图片 {image}");

                        var newImage = await _imageService.GetImage(image);

                        //替换
                        text = text.Replace("<figure" + ToolHelper.MidStrEx(text, "<figure", "</figure>") + "</figure>", $"\n![{figure??""}]({newImage})\n");
                    }

                    model.CompleteTaskCount++;
                }

            
           
            return text;
        }


        private async Task GetArticleContext(RepostArticleModel model)
        {

            if (model.Url.Contains("zhuanlan.zhihu.com"))
            {
                var html = await HtmlHelper.GetHtmlAsync(model.Url);
                await ProcZhiHuArticleFromHtmlAsync(model, html);
            }
            else if (model.Url.Contains("www.bilibili.com"))
            {
                model.Url = model.Url.Split('?').FirstOrDefault();
                var html = await HtmlHelper.GetHtmlAsync(model.Url);
                await ProcBilibiliArticleFromHtmlAsync(model, html);
            }
            else
            {
                throw new Exception("链接格式不正确或不支持该平台");
            }
        }

        private async Task<long> SubmitArticle(CreateArticleViewModel model)
        {
            try
            {

                var result = await _httpService.PostAsync<CreateArticleViewModel, Result>(ToolHelper.WebApiPath + "api/articles/create", model);
                //判断结果
                if (result.Successful == false)
                {
                    throw new Exception(result.Error);
                }
                _logger.LogInformation($"[7] 已提交{model.Main.Type.GetDisplayName()}《{model.Main.Name}》审核[Id:{result.Error}]");
                return long.Parse(result.Error);

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "提交文章审核失败");
                return 0;
            }
        }

        private CreateArticleViewModel GenerateArticle(RepostArticleModel model,IEnumerable<string> games)
        {
            if(string.IsNullOrWhiteSpace(model.MainPage))
            {
                throw new Exception("文章内容不能为空");
            }
            if (string.IsNullOrWhiteSpace(model.Title))
            {
                throw new Exception("文章标题不能为空");
            }

            var article = new CreateArticleViewModel
            {
                Name = model.Title,
                Main = new EditArticleMainViewModel
                {
                    Name = model.Title,
                    DisplayName = model.Title,
                    MainPicture = model.Image,
                    PubishTime = model.PublishTime.Year < 2000 ? DateTime.Now.ToCstTime() : model.PublishTime,
                    RealNewsTime = model.PublishTime,
                    OriginalLink = model.Url,
                    BriefIntroduction = GetArticleBriefIntroduction(model.MainPage, 50),
                    OriginalAuthor = string.IsNullOrWhiteSpace(model.OriginalAuthor) ? model.UserName : model.OriginalAuthor,
                    Type = model.Type,
                },
                MainPage = new EditArticleMainPageViewModel
                {
                    Context = model.MainPage,
                }
            };

            var entries = games.ToList();
            entries.RemoveAll(s => s == "幻觉" || s == "画师" || s == "她" || s == "人间");

            //查找关联词条
            foreach (var item in entries)
            {
                if (model.MainPage.Contains(item))
                {
                    article.Relevances.Games.Add(new DataModel.ViewModel.RelevancesModel
                    {
                        DisplayName = item,
                    });
                }

            }
            foreach (var item in entries)
            {

                if (model.Title.Contains(item))
                {
                    article.Relevances.Games.Add(new DataModel.ViewModel.RelevancesModel
                    {
                        DisplayName = item
                    });
                }
            }
            return article;
        }

        private string GetArticleBriefIntroduction(string mainPage, int maxLength)
        {
            var title = "";
            var pipeline = DefaultMarkdownPipeline;
            title = Markdown.ToPlainText(mainPage, pipeline);
            if (title.Split(": ").Length > 1)
            {
                title = title.Split(": ")[1];
            }

            //去除 图片 
            do
            {
                var midStr = ToolHelper.MidStrEx(title, "[", "]");
                title = title.Replace($"[{midStr}]", "");

            } while (string.IsNullOrWhiteSpace(ToolHelper.MidStrEx(title, "[", "]")) == false);
            //去除 话题
            do
            {
                var midStr = ToolHelper.MidStrEx(title, "#", "#");
                title = title.Replace($"#{midStr}#", "");

            } while (string.IsNullOrWhiteSpace(ToolHelper.MidStrEx(title, "#", "#")) == false);

            var result= title.Abbreviate(maxLength).Replace("\n", "").Replace("\r", "").Replace("image", "");

            //处理国G寄事特有的格式
            if (result.Contains("原作者："))
            {
                var link = result.MidStrEx("原作者：", "游戏链接：");
                var game = result.MidStrEx("游戏链接：", "》");

                if (string.IsNullOrWhiteSpace(game) == false && game.Length < 20)
                {
                    result = result.Replace($"原作者：{link}游戏链接：{game}》", "");
                }
                else
                {
                    result = result.Replace($"原作者：{link}游戏链接：", "");
                }
            }

            return result;
        }
    }
}
