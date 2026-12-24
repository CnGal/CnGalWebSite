
using Live2DTest.DataRepositories;
using CnGalWebSite.Kanban.Models;
using CnGalWebSite.Kanban.Services.Settings;
using CnGalWebSite.Kanban.Services.UserDatas;
using Microsoft.Extensions.Configuration;
using Microsoft.JSInterop;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CnGalWebSite.Kanban.Extensions;

namespace CnGalWebSite.Kanban.Services.Core
{
    public class Live2DService : ILive2DService, IDisposable
    {
        private readonly IJSRuntime _jSRuntime;
        private readonly IRepository<ClothesModel> _clothesRepository;
        private readonly IRepository<ExpressionModel> _expressionRepository;
        private readonly IRepository<MotionGroupModel> _motionGroupRepository;
        private readonly IRepository<StockingsModel> _strockingsRepository;
        private readonly IRepository<ShoesModel> _shoesRepository;

        private readonly ISettingService _settingService;
        private readonly IUserDataService _userDataService;
        private DotNetObjectReference<Live2DService> objRef;
        private readonly IConfiguration _configuration;

        string kanbanImage;

        public event Action Live2DInitialized;
        public event Action<string> KanbanImageGenerated;

        public Live2DService(IJSRuntime jSRuntime, IRepository<ClothesModel> clothesRepository, ISettingService settingService, IUserDataService userDataService, IRepository<ExpressionModel> expressionRepository, IRepository<MotionGroupModel> motionGroupRepository,
             IConfiguration configuration, IRepository<ShoesModel> shoesRepository, IRepository<StockingsModel> strockingsRepository)
        {
            _jSRuntime = jSRuntime;
            _clothesRepository = clothesRepository;
            _settingService = settingService;
            _userDataService = userDataService;
            _expressionRepository = expressionRepository;
            _configuration = configuration;
            _motionGroupRepository = motionGroupRepository;
            _shoesRepository = shoesRepository;
            _strockingsRepository = strockingsRepository;
        }

        /// <summary>
        /// 初始化
        /// </summary>
        /// <returns></returns>
        public async Task<bool> TryInitAsync()
        {
            objRef ??= DotNetObjectReference.Create(this);
            if (await InvokeLive2DAsync("initKanbanLive2D", objRef, "cngal形象", 0, _configuration["Live2D_ResourcesPath"]))
                return true;

            await ReleaseLive2DAsync();
            return false;
        }

        [JSInvokable]
        public async Task Live2dInitCallback()
        {


            //获取模型数据
            await _clothesRepository.LoadAsync();
            await _expressionRepository.LoadAsync();
            await _motionGroupRepository.LoadAsync();
            await _strockingsRepository.LoadAsync();
            await _shoesRepository.LoadAsync();

            //读取用户数据
            await _userDataService.LoadAsync();

            //加载UI相关设置
            await _settingService.LoadAsync();

            //设置上次的衣服
            await SetClothes(_userDataService.UserData.Clothes.ClothesName);
            await SetShoes(_userDataService.UserData.Clothes.ShoesName);
            await SetStockings(_userDataService.UserData.Clothes.StockingsName);
            //触发事件
            Live2DInitialized?.Invoke();
        }

        /// <summary>
        /// 设置动作
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public async Task SetMotion(string group, int index)
        {
            await InvokeLive2DAsync("switchLiv2DMotion", group, index);
        }

        /// <summary>
        /// 清空动作
        /// </summary>
        /// <returns></returns>
        public async Task CleanMotion()
        {
            await InvokeLive2DAsync("switchLiv2DMotion", "Idle");
        }


        /// <summary>
        /// 设置表情
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public async Task SetExpression(string name)
        {
            await InvokeLive2DAsync("switchLiv2DExpression", name);
        }

        /// <summary>
        /// 清空表情
        /// </summary>
        /// <returns></returns>
        public async Task CleanExpression()
        {
            await InvokeLive2DAsync("switchLiv2DExpression");
        }

        /// <summary>
        /// 设置衣服
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public async Task SetClothes(string name)
        {
            if (name == null)
            {
                return;
            }

            _userDataService.UserData.Clothes.ClothesName = name;
            await _userDataService.SaveAsync();


            if (name.EndsWith('0'))
            {
                await InvokeLive2DAsync("switchLiv2DClothes");
            }
            else
            {
                await InvokeLive2DAsync("switchLiv2DClothes", name);
            }
        }

        /// <summary>
        /// 设置丝袜
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public async Task SetStockings(string name)
        {
            if (name == null)
            {
                return;
            }

            _userDataService.UserData.Clothes.StockingsName = name;
            await _userDataService.SaveAsync();

            if (name.EndsWith('0'))
            {
                await InvokeLive2DAsync("switchLiv2DStockings");
            }
            else
            {
                await InvokeLive2DAsync("switchLiv2DStockings", name);
            }
        }

        /// <summary>
        /// 设置鞋子
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public async Task SetShoes(string name)
        {
            if (name == null)
            {
                return;
            }

            _userDataService.UserData.Clothes.ShoesName = name;
            await _userDataService.SaveAsync();



            if (name.EndsWith('0'))
            {
                await InvokeLive2DAsync("switchLiv2DShoes");
            }
            else
            {
                await InvokeLive2DAsync("switchLiv2DShoes", name);
            }
        }

        /// <summary>
        /// 设置模型
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public async Task SetModelAsync(int index)
        {
            await InvokeLive2DAsync("switchLiv2DModel", index);
        }


        /// <summary>
        /// 设置看板娘坐标
        /// </summary>
        /// <param name="left"></param>
        /// <param name="top"></param>
        /// <returns></returns>
        [JSInvokable]
        public async Task SetKanbanPosition(int left, int top)
        {
            _settingService.Setting.Kanban.Position.Left = left;
            _settingService.Setting.Kanban.Position.Top = top;

            await _settingService.SaveAsync();
        }

        /// <summary>
        /// 设置按钮组坐标
        /// </summary>
        /// <param name="left"></param>
        /// <param name="top"></param>
        /// <returns></returns>
        [JSInvokable]
        public async Task SetButtonGroupPosition(int left, int bottom)
        {
            _settingService.Setting.Button.Position.Left = left;
            _settingService.Setting.Button.Position.Bottom = bottom;

            await _settingService.SaveAsync();
        }

        /// <summary>
        /// 设置对话框坐标
        /// </summary>
        /// <param name="left"></param>
        /// <param name="bottom"></param>
        /// <returns></returns>
        [JSInvokable]
        public async Task SetDialogBoxPosition(int left, int bottom)
        {
            _settingService.Setting.DialogBox.Position.Left = left;
            _settingService.Setting.DialogBox.Position.Bottom = bottom;

            await _settingService.SaveAsync();
        }

        /// <summary>
        /// 设置聊天框坐标
        /// </summary>
        /// <param name="left"></param>
        /// <param name="bottom"></param>
        /// <returns></returns>
        [JSInvokable]
        public async Task SetChatCardPosition(int left, int bottom)
        {
            _settingService.Setting.Chat.Position.Left = left;
            _settingService.Setting.Chat.Position.Bottom = bottom;

            await _settingService.SaveAsync();
        }

        /// <summary>
        /// 开始生成看板娘图片
        /// </summary>
        /// <returns></returns>
        public Task StartKanbanImageGeneration() => TryStartImageGenerationAsync();

        private async Task<bool> TryStartImageGenerationAsync()
        {
            var size = _settingService.Setting.Kanban.GetCircleKanbanImageSize();
            return await InvokeLive2DAsync("startKanbanImageGeneration", objRef, size.x, size.y, size.height, size.width);
        }


        /// <summary>
        /// 获取看板娘图片
        /// </summary>
        /// <returns></returns>
        public async Task<string> GetKanbanImageGeneration()
        {
            kanbanImage = null;
            if (!await TryStartImageGenerationAsync()) return null;
            for (int i = 0; i < 100; i++)
            {
                if (string.IsNullOrWhiteSpace(kanbanImage) == false)
                {
                    return kanbanImage;
                }
                await Task.Delay(100);
            }
            return null;
        }


        /// <summary>
        /// 看板娘生成图片成功回调
        /// </summary>
        /// <param name="url"></param>
        [JSInvokable]
        public void OnKanbanImageGenerated(string url)
        {
            kanbanImage = url;
            KanbanImageGenerated?.Invoke(url);
        }

        public async Task ReleaseLive2DAsync()
        {
            var reference = objRef;
            if (reference == null) return;
            objRef = null;
            try
            {
                await InvokeLive2DAsync("window.releaseLive2d");
            }
            finally
            {
                reference.Dispose();
            }
        }

        /// <summary>
        /// 检查看板娘位置是否正确
        /// </summary>
        /// <returns></returns>
        [JSInvokable]
        public async Task CheckKanbanPositionAsync()
        {
            await _settingService.SaveAsync();
        }

        private async Task<bool> InvokeLive2DAsync(string method, params object[] args)
        {
            try
            {
                await _jSRuntime.InvokeVoidAsync(method, args);
                return true;
            }
            catch (JSDisconnectedException) { return false; }
            catch (Exception ex) when (ex is JSException or OperationCanceledException)
            {
                Console.Error.WriteLine($"Live2D {method}: {ex.Message}");
                return false;
            }
        }

        public void Dispose()
        {
            objRef?.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}
