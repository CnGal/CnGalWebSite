using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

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

    internal static async Task<Result> PrepareAsync(EditAddInforViewModel model, IQueryable<string> entries)
    {
        var exact = await FindPaddedNamesAsync((model.Staffs ?? []).Select(s => s.Name), entries);
        model.Booking.LotteryName = model.Booking.LotteryName?.Trim();
        foreach (var goal in model.Booking.Goals)
        {
            goal.Name = goal.Name?.Trim();
        }
        foreach (var staff in model.Staffs ?? [])
        {
            staff.Name = exact.Contains(staff.Name) ? staff.Name : staff.Name?.Trim();
        }
        return model.Validate();
    }

    internal static async Task PrepareAsync(EditRelevancesViewModel model, IQueryable<string> entries,
        IQueryable<string> articles, IQueryable<string> videos)
    {
        await PrepareReferencesAsync(entries, model.Games, model.Groups, model.staffs, model.Roles);
        await PrepareReferencesAsync(articles, model.articles, model.news);
        await PrepareReferencesAsync(videos, model.videos);
        model.others.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));
        foreach (var link in model.others)
        {
            link.DisplayName = link.DisplayName.Trim();
        }
    }

    internal static async Task<Result> PrepareAsync(EditEntryTagViewModel model, IQueryable<string> tags)
    {
        model.Tags ??= [];
        await PrepareReferencesAsync(tags, model.Tags);
        return model.Validate();
    }

    private static async Task PrepareReferencesAsync(IQueryable<string> names, params List<RelevancesModel>[] groups)
    {
        var exact = await FindPaddedNamesAsync(groups.SelectMany(g => g).Select(s => s.DisplayName), names);
        foreach (var group in groups)
        {
            group.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));
            foreach (var item in group.Where(s => !exact.Contains(s.DisplayName)))
            {
                item.DisplayName = item.DisplayName.Trim();
            }
        }
    }

    // Ask the database only about ambiguous spellings, then compare the stored names ordinally.
    private static async Task<HashSet<string>> FindPaddedNamesAsync(IEnumerable<string> input, IQueryable<string> names)
    {
        var padded = input.Where(s => !string.IsNullOrWhiteSpace(s) && s != s.Trim()).Distinct().ToArray();
        return padded.Length == 0 ? [] : (await names.Where(s => padded.Contains(s)).ToListAsync()).ToHashSet();
    }
}
