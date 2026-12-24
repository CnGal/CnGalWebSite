using Microsoft.AspNetCore.Components;
using System;
using CnGalWebSite.MainSite.Shared.Services.KanbanModels;
using Microsoft.Extensions.Configuration;
using Microsoft.JSInterop;

namespace CnGalWebSite.MainSite.Shared.Services;

public class KanbanLive2DService : IKanbanLive2DService, IAsyncDisposable
{
    private readonly IJSRuntime _jsRuntime;
    private readonly IConfiguration _configuration;
    private readonly IKanbanSettingService _settingService;
    private IJSObjectReference? _module;
    private IJSObjectReference? _controller;
    private ElementReference _owner;
    private long _generation;
    private DotNetObjectReference<KanbanLive2DService>? _objRef;
    private string? _kanbanImage;

    public KanbanSettingModel Kanban { get; } = new();
    public ButtonSettingModel Button { get; } = new();
    public DialogBoxSettingModel DialogBox { get; } = new();
    public ChatCardSettingModel Chat { get; } = new();
    public KanbanUserDataModel UserData { get; } = new();

    public event Action? Live2DInitialized;
    public event Action<string>? KanbanImageGenerated;
    public event Action<string>? CustomEventTriggered;
    public event Action<int>? MouseOverTriggered;

    public async Task ConfigureHoverAsync(IReadOnlyList<KanbanHoverTarget> targets)
    {
        if (_controller is not null && _objRef is not null)
            await InvokeControllerAsync("initMouseOverEvent", _objRef, targets);
    }

    [JSInvokable] public void TriggerMouseOverEventAsync(int index) => MouseOverTriggered?.Invoke(index);

    private const string ModulePath = "/_content/CnGalWebSite.MainSite.Shared/Components/Features/Kanban/KanbanRoot.razor.js";

    public KanbanLive2DService(IJSRuntime jsRuntime, IConfiguration configuration, IKanbanSettingService settingService)
    {
        _jsRuntime = jsRuntime;
        _configuration = configuration;
        _settingService = settingService;
    }

    public async Task InitAsync(string modelDir, int modelIndex, ElementReference root)
    {
        var generation = ++_generation;
        _owner = root;
        await DisposeCurrentAsync();
        if (generation != _generation) return;

        IJSObjectReference? module = null;
        IJSObjectReference? controller = null;
        try
        {
            module = await _jsRuntime.InvokeAsync<IJSObjectReference>("import", ModulePath);
            if (generation != _generation) return;
            controller = await module.InvokeAsync<IJSObjectReference>("create", root);
            if (generation != _generation) return;

            // 初始化过程中 JS 可能立即回调 .NET，需要先移交控制器的所有权。
            _module = module;
            _controller = controller;
            module = controller = null;
            _objRef = DotNetObjectReference.Create(this);
            var resourcesPath = _configuration["Live2D_ResourcesPath"] ?? string.Empty;
            await _controller.InvokeVoidAsync("initKanbanLive2D", _objRef, modelDir, modelIndex, resourcesPath);
        }
        catch (Exception ex) when (generation != _generation && ex is JSException or JSDisconnectedException or ObjectDisposedException or OperationCanceledException)
        {
            // 页面已被替换，旧实例的异步初始化不再影响当前页面。
        }
        catch
        {
            if (generation == _generation) await ReleaseLive2D();
            throw;
        }
        finally
        {
            await DisposeReferencesAsync(controller, module);
        }
    }

    private async Task<bool> InvokeControllerAsync(string method, params object?[] args)
    {
        var controller = _controller;
        if (controller is null) return false;
        try
        {
            await controller.InvokeVoidAsync(method, args);
            return true;
        }
        catch (JSDisconnectedException) { return false; }
        catch (ObjectDisposedException) when (controller != _controller) { return false; }
        catch (Exception ex) when (ex is JSException or OperationCanceledException)
        {
            Console.Error.WriteLine($"Live2D {method}: {ex.Message}");
            return false;
        }
    }

    public Task InitResizeAsync() => _objRef is null
        ? Task.CompletedTask
        : InvokeControllerAsync("initKanbanResizeAction", _objRef);

    public Task SetModelAsync(int index) => InvokeControllerAsync("switchLiv2DModel", index);
    public Task SetExpression(string name) => InvokeControllerAsync("switchLiv2DExpression", name);
    public Task CleanExpression() => InvokeControllerAsync("switchLiv2DExpression");

    public async Task SetClothes(string name)
    {
        if (name is null || _controller is null) return;
        UserData.ClothesName = name;
        await InvokeControllerAsync("switchLiv2DClothes", name.EndsWith('0') ? [] : [name]);
    }

    public async Task SetStockings(string name)
    {
        if (name is null || _controller is null) return;
        UserData.StockingsName = name;
        await InvokeControllerAsync("switchLiv2DStockings", name.EndsWith('0') ? [] : [name]);
    }

    public async Task SetShoes(string name)
    {
        if (name is null || _controller is null) return;
        UserData.ShoesName = name;
        await InvokeControllerAsync("switchLiv2DShoes", name.EndsWith('0') ? [] : [name]);
    }

    public Task SetMotion(string group, int index) => InvokeControllerAsync("switchLiv2DMotion", group, index);
    public Task CleanMotion() => InvokeControllerAsync("switchLiv2DMotion", "Idle");

    public Task StartKanbanImageGeneration() => TryStartImageGenerationAsync();

    private Task<bool> TryStartImageGenerationAsync()
    {
        if (_objRef is null) return Task.FromResult(false);
        var (x, y, width, height) = Kanban.GetCircleKanbanImageSize();
        return InvokeControllerAsync("startKanbanImageGeneration", _objRef, x, y, height, width);
    }

    public async Task<string?> GetKanbanImageGeneration()
    {
        _kanbanImage = null;
        if (!await TryStartImageGenerationAsync()) return null;

        for (var i = 0; i < 100; i++)
        {
            if (!string.IsNullOrWhiteSpace(_kanbanImage))
            {
                return _kanbanImage;
            }

            await Task.Delay(100);
        }

        return null;
    }

    public async Task CommitDialogBoxPositionAsync()
    {
        var controller = _controller;
        if (controller is null) return;
        DialogBoxPositionResult? position;
        try
        {
            position = await controller.InvokeAsync<DialogBoxPositionResult?>("getCurrentDialogBoxPosition");
        }
        catch (ObjectDisposedException) when (controller != _controller) { return; }
        catch (Exception ex) when (ex is JSDisconnectedException or JSException or OperationCanceledException)
        {
            Console.Error.WriteLine($"无法读取对话框位置：{ex.Message}");
            return;
        }

        if (position is not null && controller == _controller)
            await SetDialogBoxPosition(position.Left, position.Bottom, position.Top);
    }

    public Task ReleaseLive2D(ElementReference? owner = null)
    {
        if (owner.HasValue && owner.Value.Id != _owner.Id) return Task.CompletedTask;
        ++_generation;
        return DisposeCurrentAsync();
    }

    private async Task DisposeCurrentAsync()
    {
        var controller = _controller;
        var module = _module;
        var objRef = _objRef;
        _controller = null;
        _module = null;
        _objRef = null;
        try
        {
            await DisposeReferencesAsync(controller, module);
        }
        finally
        {
            objRef?.Dispose();
        }
    }

    private static async Task DisposeReferencesAsync(IJSObjectReference? controller, IJSObjectReference? module)
    {
        try
        {
            await using var moduleRef = module;
            await using var controllerRef = controller;
            if (controller is not null) await controller.InvokeVoidAsync("dispose");
        }
        catch (JSDisconnectedException) { }
        catch (OperationCanceledException) { }
        catch (JSException ex) { Console.Error.WriteLine($"Live2D dispose: {ex.Message}"); }
    }

    [JSInvokable]
    public void Live2dInitCallback()
    {
        Live2DInitialized?.Invoke();
    }

    [JSInvokable]
    public async Task SetKanbanPosition(int left, int top)
    {
        Kanban.Position.Left = left;
        Kanban.Position.Top = top;

        _settingService.Kanban.Position.Left = left;
        _settingService.Kanban.Position.Top = top;
        await _settingService.SaveAsync();
    }

    [JSInvokable]
    public async Task SetKanbanSize(int width, int height)
    {
        Kanban.Size.Width = width;
        Kanban.Size.Height = height;

        _settingService.Kanban.Size.Width = width;
        _settingService.Kanban.Size.Height = height;
        await _settingService.SaveAsync();
    }

    [JSInvokable]
    public void SetButtonGroupPosition(int left, int bottom)
    {
        Button.Position.Left = left;
        Button.Position.Bottom = bottom;
    }

    [JSInvokable]
    public async Task SetDialogBoxPosition(int left, int bottom, int top)
    {
        DialogBox.Position.Left = left;
        DialogBox.Position.Bottom = bottom;
        DialogBox.Position.Top = top;

        _settingService.DialogBox.Position.Left = left;
        _settingService.DialogBox.Position.Bottom = bottom;
        _settingService.DialogBox.Position.Top = top;
        await _settingService.SaveAsync();
    }

    [JSInvokable]
    public void SetChatCardPosition(int left, int bottom)
    {
        Chat.Position.Left = left;
        Chat.Position.Bottom = bottom;
    }

    [JSInvokable]
    public async Task OnKanbanImageGenerated(string url)
    {
        if (_kanbanImage is not null)
        {
            try
            {
                await _jsRuntime.InvokeVoidAsync("URL.revokeObjectURL", _kanbanImage);
            }
            catch (Exception ex) when (ex is JSDisconnectedException or JSException or OperationCanceledException)
            {
                Console.Error.WriteLine($"释放看板娘图像失败：{ex.Message}");
            }
        }

        _kanbanImage = url;
        KanbanImageGenerated?.Invoke(url);
    }

    [JSInvokable]
    public void CheckKanbanPositionAsync()
    {
    }

    [JSInvokable]
    public void TriggerCustomEventAsync(string eventName)
    {
        CustomEventTriggered?.Invoke(eventName);
    }

    public async ValueTask DisposeAsync() => await ReleaseLive2D();

    private sealed class DialogBoxPositionResult
    {
        public int Left { get; set; }

        public int Bottom { get; set; }

        public int Top { get; set; }
    }
}
