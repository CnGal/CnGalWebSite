using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using System.Collections.Generic;

namespace CnGalWebSite.APIServer.Application.Entries;

// 在提交边界处理名称，不改动简介、备注、正文或名称内部的空格。
internal static class EntryEditNames
{
    internal static Result Prepare(EditMainViewModel model)
    {
        model.Name = model.Name?.Trim();
        model.DisplayName = model.DisplayName?.Trim();
        return model.Validate();
    }

    internal static Result Prepare(EditAddInforViewModel model)
    {
        model.Booking.LotteryName = model.Booking.LotteryName?.Trim();
        foreach (var goal in model.Booking.Goals)
        {
            goal.Name = goal.Name?.Trim();
        }
        foreach (var staff in model.Staffs ?? [])
        {
            staff.Name = staff.Name?.Trim();
        }
        return model.Validate();
    }

    internal static void Prepare(EditRelevancesViewModel model)
    {
        foreach (var group in new[] { model.Games, model.Groups, model.staffs, model.Roles, model.articles, model.news, model.videos, model.others })
        {
            TrimNames(group);
        }
    }

    internal static Result Prepare(EditEntryTagViewModel model)
    {
        model.Tags ??= [];
        TrimNames(model.Tags);
        return model.Validate();
    }

    private static void TrimNames(List<RelevancesModel> items)
    {
        items.RemoveAll(item => string.IsNullOrWhiteSpace(item.DisplayName));
        foreach (var item in items)
        {
            item.DisplayName = item.DisplayName.Trim();
        }
    }
}
