using CnGalWebSite.DataModel.Sorting;

using CnGalWebSite.APIServer.Application.Articles.Dtos;
using CnGalWebSite.APIServer.Application.Helper;
using CnGalWebSite.APIServer.Application.Users;
using CnGalWebSite.APIServer.DataReositories;

using CnGalWebSite.DataModel.ExamineModel.Articles;
using CnGalWebSite.DataModel.ExamineModel.Entries;
using CnGalWebSite.DataModel.ExamineModel.Shared;
using CnGalWebSite.DataModel.Helper;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Admin;
using CnGalWebSite.DataModel.ViewModel.Articles;
using CnGalWebSite.DataModel.ViewModel.Search;
using Markdig;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace CnGalWebSite.APIServer.Application.Articles
{
    public class ArticleService : IArticleService
    {
        private static readonly CnGalWebSite.Core.Services.Query.SortMap<Article, ArticleSortField> ListSorting =
            new CnGalWebSite.Core.Services.Query.SortMap<Article, ArticleSortField>(ArticleSortField.Id, ArticleSortField.Id)
            .Add(ArticleSortField.Id, s => s.Id)
            .Add(ArticleSortField.Name, s => s.Name)
            .Add(ArticleSortField.IsHidden, s => s.IsHidden)
            .Add(ArticleSortField.CanComment, s => s.CanComment ?? true)
            .Add(ArticleSortField.Priority, s => s.Priority)
            .Add(ArticleSortField.Type, s => s.Type)
            .Add(ArticleSortField.CreateTime, s => s.CreateTime)
            .Add(ArticleSortField.LastEditTime, s => s.LastEditTime);

        private readonly IRepository<Article, long> _articleRepository;
        private readonly IRepository<Examine, long> _examineRepository;
        private readonly IRepository<Entry, int> _entryRepository;
        private readonly IRepository<Video, int> _videoRepository;
        private readonly IAppHelper _appHelper;
        private readonly IUserService _userService;

        public ArticleService(IAppHelper appHelper, IRepository<Article, long> articleRepository, IRepository<Entry, int> entryRepository, IRepository<Examine, long> examineRepository, IRepository<Video, int> videoRepository,
            IUserService userService)
        {
            _articleRepository = articleRepository;
            _appHelper = appHelper;
            _entryRepository = entryRepository;
            _examineRepository = examineRepository;
            _videoRepository = videoRepository;
            _userService = userService;
        }

        public async Task<ArticleInforTipViewModel> GetPublicSummaryAsync(long id, CancellationToken cancellationToken = default)
        {
            var article = await _articleRepository.GetAll().AsNoTracking()
                .Where(s => s.Id == id && !s.IsHidden && !string.IsNullOrWhiteSpace(s.Name))
                .Select(s => new Article
                {
                    Id = s.Id, Name = s.Name, DisplayName = s.DisplayName, Type = s.Type,
                    CreateUserId = s.CreateUserId, MainPicture = s.MainPicture, BriefIntroduction = s.BriefIntroduction,
                    LastEditTime = s.LastEditTime, ReaderCount = s.ReaderCount, ThumbsUpCount = s.ThumbsUpCount,
                    CommentCount = s.CommentCount, OriginalLink = s.OriginalLink
                })
                .FirstOrDefaultAsync(cancellationToken);
            return article == null ? null : _appHelper.GetArticleInforTipViewModel(article);
        }

        public async Task<PagedResultDto<Article>> GetPaginatedResult(GetArticleInput input)
        {
            var query = _articleRepository.GetAll().AsNoTracking().Where(s => s.IsHidden != true && string.IsNullOrWhiteSpace(s.Name) == false);
            //判断是否是条件筛选
            if (!string.IsNullOrWhiteSpace(input.ScreeningConditions))
            {
                switch (input.ScreeningConditions)
                {
                    case "感想":
                        query = query.Where(s => s.Type == ArticleType.Tought);
                        break;
                    case "访谈":
                        query = query.Where(s => s.Type == ArticleType.Interview);
                        break;
                    case "攻略":
                        query = query.Where(s => s.Type == ArticleType.Strategy);
                        break;
                    case "动态":
                        query = query.Where(s => s.Type == ArticleType.News);
                        break;
                    case "评测":
                        query = query.Where(s => s.Type == ArticleType.Evaluation);
                        break;
                    case "周边":
                        query = query.Where(s => s.Type == ArticleType.Peripheral);
                        break;
                    case "杂谈":
                        query = query.Where(s => s.Type == ArticleType.None);
                        break;
                    case "二创":
                        query = query.Where(s => s.Type == ArticleType.Fan);
                        break;
                    case "公告":
                        query = query.Where(s => s.Type == ArticleType.Notice);
                        break;
                }
            }
            //判断输入的查询名称是否为空
            if (!string.IsNullOrWhiteSpace(input.FilterText))
            {

                query = query.Where(s => s.Name.Contains(input.FilterText)
                  || s.MainPage.Contains(input.FilterText)
                  || s.BriefIntroduction.Contains(input.FilterText));
            }
            //统计查询数据的总条数
            var count = query.Count();
            //根据需求进行排序，然后进行分页逻辑的计算
            query = ListSorting.Apply(query, input.Sorts).Skip((input.CurrentPage - 1) * input.MaxResultCount).Take(input.MaxResultCount);

            //将结果转换为List集合 加载到内存中
            List<Article> models = null;
            if (count != 0)
            {
                models = await query.AsNoTracking().Include(s => s.Examines).ToListAsync();
            }
            else
            {
                models = new List<Article>();
            }


            var dtos = new PagedResultDto<Article>
            {
                TotalCount = count,
                CurrentPage = input.CurrentPage,
                MaxResultCount = input.MaxResultCount,
                Data = models,
                FilterText = input.FilterText,

                ScreeningConditions = input.ScreeningConditions
            };

            return dtos;
        }

        public async Task<PagedResultDto<ArticleInforTipViewModel>> GetPaginatedResult(PagedSortedAndFilterInput<ArticleSortField> input)
        {
            var query = _articleRepository.GetAll().AsNoTracking().Where(s => s.IsHidden != true && string.IsNullOrWhiteSpace(s.Name) == false);
            //判断是否是条件筛选
            if (!string.IsNullOrWhiteSpace(input.ScreeningConditions))
            {
                switch (input.ScreeningConditions)
                {
                    case "感想":
                        query = query.Where(s => s.Type == ArticleType.Tought);
                        break;
                    case "访谈":
                        query = query.Where(s => s.Type == ArticleType.Interview);
                        break;
                    case "攻略":
                        query = query.Where(s => s.Type == ArticleType.Strategy);
                        break;
                    case "动态":
                        query = query.Where(s => s.Type == ArticleType.News);
                        break;
                    case "评测":
                        query = query.Where(s => s.Type == ArticleType.Evaluation);
                        break;
                    case "周边":
                        query = query.Where(s => s.Type == ArticleType.Peripheral);
                        break;
                    case "杂谈":
                        query = query.Where(s => s.Type == ArticleType.None);
                        break;
                    case "二创":
                        query = query.Where(s => s.Type == ArticleType.Fan);
                        break;
                    case "公告":
                        query = query.Where(s => s.Type == ArticleType.Notice);
                        break;
                }
            }
            //判断输入的查询名称是否为空
            if (!string.IsNullOrWhiteSpace(input.FilterText))
            {
                query = query.Where(s => s.CreateUserId == input.FilterText);
            }
            //统计查询数据的总条数
            var count = query.Count();
            //根据需求进行排序，然后进行分页逻辑的计算
            //这个特殊方法中当前页数解释为起始位
            query = ListSorting.Apply(query, input.Sorts).Skip(input.CurrentPage).Take(input.MaxResultCount);

            //将结果转换为List集合 加载到内存中
            List<Article> models = null;
            if (count != 0)
            {
                models = await query.AsNoTracking().Include(s => s.CreateUser).ToListAsync();
            }
            else
            {
                models = new List<Article>();
            }

            var dtos = new List<ArticleInforTipViewModel>();
            foreach (var item in models)
            {
                dtos.Add(_appHelper.GetArticleInforTipViewModel(item));
            }

            var dtos_ = new PagedResultDto<ArticleInforTipViewModel>
            {
                TotalCount = count,
                CurrentPage = input.CurrentPage,
                MaxResultCount = input.MaxResultCount,
                Data = dtos,
                FilterText = input.FilterText,

                ScreeningConditions = input.ScreeningConditions
            };
            return dtos_;
        }

        public async Task<List<long>> GetArticleIdsFromNames(List<string> names)
        {
            //判断关联是否存在
            var entryId = new List<long>();

            foreach (var item in names)
            {
                var infor = await _articleRepository.GetAll().AsNoTracking().Where(s => s.Name == item).Select(s => s.Id).FirstOrDefaultAsync();
                if (infor <= 0)
                {
                    throw new Exception("文章 " + item + " 不存在");
                }
                else
                {
                    entryId.Add(infor);
                }
            }
            //删除重复数据
            entryId = entryId.Distinct().ToList();

            return entryId;
        }

        public void UpdateArticleDataMain(Article article, ExamineMain examine)
        {
            ToolHelper.ModifyDataAccordingToEditingRecord(article, examine.Items);

            //更新最后编辑时间
            article.LastEditTime = DateTime.Now.ToCstTime();

        }

        public void UpdateArticleDataMain(Article article, ArticleMain_1_0 examine)
        {
            article.Name = examine.Name;
            article.DisplayName = examine.DisplayName;
            article.BriefIntroduction = examine.BriefIntroduction;
            article.MainPicture = examine.MainPicture;
            article.BackgroundPicture = examine.BackgroundPicture;
            article.Type = examine.Type;
            article.OriginalLink = examine.OriginalLink;
            article.OriginalAuthor = examine.OriginalAuthor;
            article.PubishTime = examine.PubishTime;
            article.RealNewsTime = examine.RealNewsTime;
            article.SmallBackgroundPicture = examine.SmallBackgroundPicture;
            article.NewsType = examine.NewsType;

            //更新最后编辑时间
            article.LastEditTime = DateTime.Now.ToCstTime();

        }

        public async Task UpdateArticleDataRelevances(Article article, ArticleRelevances examine)
        {
            UpdateArticleDataOutlinks(article, examine);
            await UpdateArticleDataRelatedArticlesAsync(article, examine);
            await UpdateArticleDataRelatedEntries(article, examine);
            await UpdateArticleDataRelatedVideos(article, examine);
        }

        public void UpdateArticleDataOutlinks(Article article, ArticleRelevances examine)
        {
            //序列化相关性列表
            //先读取词条信息
            var relevances = article.Outlinks;

            foreach (var item in examine.Relevances.Where(s => s.Type == RelevancesType.Outlink))
            {
                var isAdd = false;

                //遍历信息列表寻找关键词
                foreach (var infor in relevances)
                {

                    if (infor.Name == item.DisplayName)
                    {
                        //查看是否为删除操作
                        if (item.IsDelete == true)
                        {
                            relevances.Remove(infor);
                            isAdd = true;
                            break;
                        }
                        else
                        {
                            infor.BriefIntroduction = item.DisplayValue;
                            infor.Name = item.DisplayName;
                            infor.Link = item.Link;
                            isAdd = true;
                            break;
                        }
                    }
                }
                if (isAdd == false && item.IsDelete == false)
                {
                    //没有找到关键词 则新建关键词
                    var temp = new Outlink
                    {
                        Name = item.DisplayName,
                        BriefIntroduction = item.DisplayValue,
                        Link = item.Link
                    };
                    relevances.Add(temp);
                }
            }

            //更新最后编辑时间
            article.LastEditTime = DateTime.Now.ToCstTime();

        }

        public async Task UpdateArticleDataRelatedArticlesAsync(Article article, ArticleRelevances examine)
        {

            //序列化相关性列表 From
            //先读取周边信息
            var relevances = article.ArticleRelationFromArticleNavigation;

            foreach (var item in examine.Relevances.Where(s => s.Type == RelevancesType.Article))
            {
                var isAdd = false;

                //遍历信息列表寻找关键词
                foreach (var infor in relevances)
                {

                    if (infor.ToArticle.ToString() == item.DisplayName)
                    {
                        //查看是否为删除操作
                        if (item.IsDelete == true)
                        {
                            relevances.Remove(infor);
                        }
                        isAdd = true;
                        break;
                    }
                }
                if (isAdd == false && item.IsDelete == false)
                {
                    //查找文章
                    var articleNew = await _articleRepository.FirstOrDefaultAsync(s => s.Id.ToString() == item.DisplayName);
                    if (articleNew != null)
                    {
                        relevances.Add(new ArticleRelation
                        {
                            FromArticle = article.Id,
                            FromArticleNavigation = article,
                            ToArticle = articleNew.Id,
                            ToArticleNavigation = articleNew
                        });
                    }
                }
            }
            article.ArticleRelationFromArticleNavigation = relevances;



            //更新最后编辑时间
            article.LastEditTime = DateTime.Now.ToCstTime();
        }

        public async Task UpdateArticleDataRelatedEntries(Article article, ArticleRelevances examine)
        {
            //序列化相关性列表
            //先读取词条信息
            var relevances = article.Entries;

            foreach (var item in examine.Relevances.Where(s => s.Type == RelevancesType.Entry))
            {
                var isAdd = false;

                //遍历信息列表寻找关键词
                foreach (var infor in relevances)
                {

                    if (infor.Id.ToString() == item.DisplayName)
                    {
                        //查看是否为删除操作
                        if (item.IsDelete == true)
                        {
                            relevances.Remove(infor);
                        }
                        isAdd = true;
                        break;
                    }
                }
                if (isAdd == false && item.IsDelete == false)
                {
                    //没有找到关键词 则新建关键词
                    var entry = await _entryRepository.FirstOrDefaultAsync(s => s.Id.ToString() == item.DisplayName);
                    if (entry != null)
                    {
                        relevances.Add(entry);
                    }

                }
            }

            //更新最后编辑时间
            article.LastEditTime = DateTime.Now.ToCstTime();
        }

        public async Task UpdateArticleDataRelatedVideos(Article article, ArticleRelevances examine)
        {
            //序列化相关性列表
            //先读取词条信息
            var relevances = article.Videos;

            foreach (var item in examine.Relevances.Where(s => s.Type == RelevancesType.Video))
            {
                var isAdd = false;

                //遍历信息列表寻找关键词
                foreach (var infor in relevances)
                {

                    if (infor.Id.ToString() == item.DisplayName)
                    {
                        //查看是否为删除操作
                        if (item.IsDelete == true)
                        {
                            relevances.Remove(infor);
                        }
                        isAdd = true;
                        break;
                    }
                }
                if (isAdd == false && item.IsDelete == false)
                {
                    //没有找到关键词 则新建关键词
                    var video = await _videoRepository.FirstOrDefaultAsync(s => s.Id.ToString() == item.DisplayName);
                    if (video != null)
                    {
                        relevances.Add(video);
                    }

                }
            }

            //更新最后编辑时间
            article.LastEditTime = DateTime.Now.ToCstTime();
        }

        public void UpdateArticleDataMainPage(Article article, string examine)
        {
            article.MainPage = examine;
            //如果主图为空 则提取主图

            //更新最后编辑时间
            article.LastEditTime = DateTime.Now.ToCstTime();

        }

        public async Task UpdateArticleData(Article article, Examine examine)
        {
            switch (examine.Operation)
            {
                case Operation.EditArticleMain:
                    ExamineMain examineMain = null;
                    using (TextReader str = new StringReader(examine.Context))
                    {
                        var serializer = new JsonSerializer();
                        examineMain = (ExamineMain)serializer.Deserialize(str, typeof(ExamineMain));
                    }

                    UpdateArticleDataMain(article, examineMain);
                    break;
                case Operation.EditArticleRelevanes:
                    ArticleRelevances articleRelecances = null;
                    using (TextReader str = new StringReader(examine.Context))
                    {
                        var serializer = new JsonSerializer();
                        articleRelecances = (ArticleRelevances)serializer.Deserialize(str, typeof(ArticleRelevances));
                    }

                    await UpdateArticleDataRelevances(article, articleRelecances);
                    break;
                case Operation.EditArticleMainPage:
                    UpdateArticleDataMainPage(article, examine.Context);
                    break;
            }
        }

        public async Task<NewsModel> GetNewsModelAsync(Article article)
        {
            var model = new NewsModel
            {
                Title = string.IsNullOrWhiteSpace(article.DisplayName) ? article.Name : article.DisplayName,
                BriefIntroduction = article.BriefIntroduction,
                Link = article.OriginalLink ?? ("/articles/index/" + article.Id),
                HappenedTime = article.RealNewsTime ?? article.PubishTime,
                NewsType = article.NewsType ?? "动态",
                ArticleId = article.Id
            };

            var infor1 = article.Entries.FirstOrDefault(s => s.Type == EntryType.ProductionGroup);
            if (infor1 == null)
            {
                infor1 = article.Entries.FirstOrDefault(s => s.Type == EntryType.Staff);
                if (infor1 == null)
                {
                    infor1 = article.Entries.FirstOrDefault(s => s.Type == EntryType.Game);
                    if (infor1 == null)
                    {
                        infor1 = article.Entries.FirstOrDefault(s => s.Type == EntryType.Role);
                    }
                }
            }
            if (infor1 != null)
            {
                var group = await _entryRepository.FirstOrDefaultAsync(s => s.Name == infor1.Name);
                if (group != null)
                {
                    model.Image = string.IsNullOrWhiteSpace(group.Thumbnail) ? _appHelper.GetImagePath(article.CreateUser.PhotoPath, "user.png") : _appHelper.GetImagePath(group.Thumbnail, "user.png");
                    model.GroupName = group.DisplayName ?? group.Name;
                    model.GroupId = group.Id;
                }
                else
                {
                    model.Image = _appHelper.GetImagePath(article.CreateUser?.PhotoPath, "user.png");
                    model.GroupName = article.CreateUser?.UserName;
                    model.UserId = article.CreateUser?.Id;
                }
            }
            else
            {
                model.Image = _appHelper.GetImagePath(article.CreateUser?.PhotoPath, "user.png");
                model.GroupName = article.CreateUser?.UserName;
                model.UserId = article.CreateUser?.Id;
            }

            return model;
        }

        public ArticleViewModel GetArticleViewModelAsync(Article article, bool renderMarkdown = true)
        {
            //建立视图模型
            var model = new ArticleViewModel
            {
                Id = article.Id,
                Name = article.Name ,
                DisplayName=article.DisplayName,
                Type = article.Type,
                MainPage = article.MainPage,
                PubishTime = article.RealNewsTime ?? article.PubishTime,
                RealNewsTime = article.RealNewsTime,
                NewsType = article.NewsType,
                IsCreatedByCurrentUser = article.IsCreatedByCurrentUser,
                OriginalLink = article.OriginalLink,
                OriginalAuthor = article.OriginalAuthor,
                CreateTime = article.CreateTime,
                ThumbsUpCount = article.ThumbsUps?.Count ?? 0,
                ReaderCount = article.ReaderCount,
                LastEditTime = article.LastEditTime,
                CanComment = article.CanComment ?? true,
                BriefIntroduction = article.BriefIntroduction,
                IsHidden = article.IsHidden,
            };

            //初始化图片
            model.MainPicture = _appHelper.GetImagePath(article.MainPicture, "");
            model.BackgroundPicture = _appHelper.GetImagePath(article.BackgroundPicture, "");
            model.SmallBackgroundPicture = _appHelper.GetImagePath(article.SmallBackgroundPicture, "");

            //初始化主页Html代码

            model.MainPage = renderMarkdown ? _appHelper.MarkdownToHtml(article.MainPage) : article.MainPage;



            //读取词条信息
            var relevances = new List<RelevancesViewModel>();

            foreach (var item in article.Entries.Where(s => s.IsHidden == false))
            {
                model.RelatedEntries.Add(_appHelper.GetEntryInforTipViewModel(item));
            }
            foreach (var item in article.Videos.Where(s => s.IsHidden == false))
            {
                model.RelatedVideos.Add(_appHelper.GetVideoInforTipViewModel(item));
            }
            foreach (var item in article.ArticleRelationFromArticleNavigation.Where(s => s.ToArticleNavigation.IsHidden==false).Select(s=>s.ToArticleNavigation))
            {
                model.RelatedArticles.Add(_appHelper.GetArticleInforTipViewModel(item));
            }
            foreach (var item in article.Outlinks)
            {
                model.RelatedOutlinks.Add(new RelevancesKeyValueModel
                {
                    DisplayName = item.Name,
                    DisplayValue = item.BriefIntroduction,
                    Link = item.Link,
                });
            }

            return model;
        }

        public List<KeyValuePair<object, Operation>> ExaminesCompletion(Article currentArticle, Article newArticle, bool isCreating = false)
        {
            var examines = new List<KeyValuePair<object, Operation>>();
            //第一部分 主要信息

            //添加修改记录
            //新建审核数据对象
            var examineMain = new ExamineMain
            {
                Items = ToolHelper.GetEditingRecordFromContrastData(currentArticle, newArticle, includeDefaultEnums: isCreating)

            };
            if (examineMain.Items.Count > 0)
            {
                examines.Add(new KeyValuePair<object, Operation>(examineMain, Operation.EditArticleMain));

            }



            //第二部分 关联信息
            //创建审核数据模型
            var articleRelevances = new ArticleRelevances();

            //处理关联文章

            //遍历当前数据 打上删除标签
            foreach (var item in currentArticle.ArticleRelationFromArticleNavigation.Select(s => s.ToArticleNavigation))
            {
                articleRelevances.Relevances.Add(new EditRecordRelevancesAloneModel
                {
                    DisplayName = item.Id.ToString(),
                    DisplayValue = item.Name,
                    Type = RelevancesType.Article,
                    IsDelete = true,
                });
            }

            //再遍历视图 对应修改

            //添加新建项目
            foreach (var item in newArticle.ArticleRelationFromArticleNavigation)
            {
                var temp = articleRelevances.Relevances.FirstOrDefault(s => s.Type == RelevancesType.Article && s.DisplayName == item.ToArticle.ToString());
                if (temp != null)
                {
                    articleRelevances.Relevances.Remove(temp);
                }
                else
                {
                    articleRelevances.Relevances.Add(new EditRecordRelevancesAloneModel
                    {
                        DisplayName = item.ToArticle.ToString(),
                        DisplayValue = item.ToArticleNavigation.Name,
                        Type = RelevancesType.Article,
                        IsDelete = false
                    });
                }
            }

            //处理关联词条
            //遍历当前数据 打上删除标签
            foreach (var item in currentArticle.Entries)
            {
                articleRelevances.Relevances.Add(new EditRecordRelevancesAloneModel
                {
                    DisplayName = item.Id.ToString(),
                    DisplayValue = item.Name,
                    Type = RelevancesType.Entry,
                    IsDelete = true,
                });
            }

            //再遍历视图 对应修改

            //添加新建项目
            foreach (var item in newArticle.Entries)
            {
                var temp = articleRelevances.Relevances.FirstOrDefault(s => s.Type == RelevancesType.Entry && s.DisplayName == item.Id.ToString());
                if (temp != null)
                {
                    articleRelevances.Relevances.Remove(temp);
                }
                else
                {
                    articleRelevances.Relevances.Add(new  EditRecordRelevancesAloneModel
                    {
                        DisplayName = item.Id.ToString(),
                        DisplayValue = item.Name,
                        Type = RelevancesType.Entry,
                        IsDelete = false
                    });
                }
            }
            //处理关联视频
            //遍历当前数据 打上删除标签
            foreach (var item in currentArticle.Videos)
            {
                articleRelevances.Relevances.Add(new EditRecordRelevancesAloneModel
                {
                    DisplayName = item.Id.ToString(),
                    DisplayValue = item.Name,
                    Type = RelevancesType.Video,
                    IsDelete = true,
                });
            }

            //再遍历视图 对应修改

            //添加新建项目
            foreach (var item in newArticle.Videos)
            {
                var temp = articleRelevances.Relevances.FirstOrDefault(s => s.Type == RelevancesType.Video && s.DisplayName == item.Id.ToString());
                if (temp != null)
                {
                    articleRelevances.Relevances.Remove(temp);
                }
                else
                {
                    articleRelevances.Relevances.Add(new EditRecordRelevancesAloneModel
                    {
                        DisplayName = item.Id.ToString(),
                        DisplayValue = item.Name,
                        Type = RelevancesType.Video,
                        IsDelete = false
                    });
                }
            }

            //处理外部链接

            //遍历当前外部链接 打上删除标签
            foreach (var item in currentArticle.Outlinks)
            {
                articleRelevances.Relevances.Add(new EditRecordRelevancesAloneModel
                {
                    DisplayName = item.Name,
                    DisplayValue = item.BriefIntroduction,
                    IsDelete = true,
                    Type = RelevancesType.Outlink,
                    Link = item.Link
                });
            }


            //循环查找外部链接是否相同
            foreach (var infor in newArticle.Outlinks)
            {
                var isSame = false;
                foreach (var item in articleRelevances.Relevances.Where(s => s.Type == RelevancesType.Outlink))
                {
                    if (item.DisplayName == infor.Name)
                    {
                        if (item.DisplayValue != infor.BriefIntroduction || item.Link != infor.Link)
                        {
                            item.DisplayValue = infor.BriefIntroduction;
                            item.IsDelete = false;
                            item.Link = infor.Link;
                        }
                        else
                        {
                            articleRelevances.Relevances.Remove(item);
                            isSame = true;
                        }
                        break;

                    }
                }
                if (isSame == false)
                {
                    articleRelevances.Relevances.Add(new EditRecordRelevancesAloneModel
                    {
                        DisplayName = infor.Name,
                        DisplayValue = infor.BriefIntroduction,
                        Link = infor.Link,
                        Type = RelevancesType.Outlink,
                        IsDelete = false
                    });
                }
            }

            if (articleRelevances.Relevances.Count != 0)
            {
                examines.Add(new KeyValuePair<object, Operation>(articleRelevances, Operation.EditArticleRelevanes));
            }

            //第三部分 主页
            if (newArticle.MainPage != currentArticle.MainPage)
            {
                //序列化
                var resulte = newArticle.MainPage;
                examines.Add(new KeyValuePair<object, Operation>(resulte, Operation.EditArticleMainPage));
            }
            return examines;
        }

        public List<ArticleViewModel> ConcompareAndGenerateModel(Article currentArticle, Article newArticle)
        {
            var model = new List<ArticleViewModel>
            {
                GetArticleViewModelAsync(currentArticle),
                GetArticleViewModelAsync(newArticle)
            };

            return model;
        }

        public async Task<ArticleEditState> GetArticleEditState(ApplicationUser user, long id)
        {
            var model = new ArticleEditState();
            //获取该词条的各部分编辑状态
            //读取审核信息
            List<Examine> examineQuery = null;
            if (user != null)
            {
                examineQuery = await _examineRepository.GetAll().AsNoTracking()
                               .Where(s => s.ArticleId == id && s.ApplicationUserId == user.Id && s.IsPassed == null
                               && (s.Operation == Operation.EditArticleMain || s.Operation == Operation.EditArticleMainPage || s.Operation == Operation.EditArticleRelevanes))
                               .Select(s => new Examine
                               {
                                   Operation = s.Operation
                               })
                               .ToListAsync();
            }

            if (user != null)
            {
                if (examineQuery.Any(s => s.Operation == Operation.EditArticleMain))
                {
                    model.MainState = EditState.Preview;
                }
                if (examineQuery.Any(s => s.Operation == Operation.EditArticleMainPage))
                {
                    model.MainPageState = EditState.Preview;
                }
                if (examineQuery.Any(s => s.Operation == Operation.EditArticleRelevanes))
                {
                    model.RelevancesState = EditState.Preview;
                }

            }
            //获取各部分状态
            var examiningList = new List<Operation>();
            if (user != null)
            {
                examiningList = await _examineRepository.GetAll().Where(s => s.ArticleId == id && s.ApplicationUserId != user.Id && s.IsPassed == null).Select(s => s.Operation).ToListAsync();

            }
            if (user != null)
            {
                if (model.MainState != EditState.Preview)
                {
                    if (examiningList.Any(s => s == Operation.EditArticleMain))
                    {
                        model.MainState = EditState.Locked;
                    }
                    else
                    {
                        model.MainState = EditState.Normal;
                    }
                }
                if (model.MainPageState != EditState.Preview)
                {

                    if (examiningList.Any(s => s == Operation.EditArticleMainPage))
                    {
                        model.MainPageState = EditState.Locked;
                    }
                    else
                    {
                        model.MainPageState = EditState.Normal;
                    }
                }
                if (model.RelevancesState != EditState.Preview)
                {
                    if (examiningList.Any(s => s == Operation.EditArticleRelevanes))
                    {
                        model.RelevancesState = EditState.Locked;
                    }
                    else
                    {
                        model.RelevancesState = EditState.Normal;
                    }
                }

            }

            return model;
        }


        public void SetDataFromEditArticleMainViewModel(Article newArticle, EditArticleMainViewModel model)
        {

            newArticle.Name = model.Name;
            newArticle.BriefIntroduction = model.BriefIntroduction;
            newArticle.MainPicture = model.MainPicture;
            newArticle.BackgroundPicture = model.BackgroundPicture;
            newArticle.Type = model.Type;
            newArticle.OriginalAuthor = model.OriginalAuthor;
            newArticle.OriginalLink = model.OriginalLink;
            newArticle.PubishTime = model.PubishTime;
            newArticle.RealNewsTime = model.RealNewsTime;
            newArticle.DisplayName = model.DisplayName;
            newArticle.NewsType = model.NewsType;
            newArticle.SmallBackgroundPicture = model.SmallBackgroundPicture;
            newArticle.IsCreatedByCurrentUser=model.IsCreatedByCurrentUser;
        }
        public void SetDataFromEditArticleMainPageViewModel(Article newArticle, EditArticleMainPageViewModel model)
        {
            newArticle.MainPage = model.Context;
        }
        public void SetDataFromEditArticleRelevancesViewModel(Article newArticle, EditArticleRelevancesViewModel model, List<Entry> entries, List<Article> articles, List<Video> videos)
        {
            newArticle.Outlinks.Clear();
            newArticle.Entries = entries;
            newArticle.Videos = videos;
            newArticle.ArticleRelationFromArticleNavigation = articles.Select(s => new ArticleRelation
            {
                ToArticle = s.Id,
                ToArticleNavigation = s
            }).ToList();

            foreach (var item in model.Others)
            {
                newArticle.Outlinks.Add(new Outlink
                {
                    Name = item.DisplayName,
                    BriefIntroduction = item.DisPlayValue,
                    Link = item.Link,
                });
            }

        }

        public async Task<bool> CanUserEditArticleAsync(ApplicationUser user, long articleId)
        {
            //读取当前文章的审核信息 获取最后编辑记录和作者
            //判断当前用户是否有权限编辑
            if (_userService.CheckCurrentUserRole("Admin") == true)
            {
                return true;
            }
            var sum = await _examineRepository.GetAll().CountAsync(s => s.ArticleId == articleId && s.IsPassed != false && s.ApplicationUserId == user.Id);
            return sum > 0;
        }
    }
}
