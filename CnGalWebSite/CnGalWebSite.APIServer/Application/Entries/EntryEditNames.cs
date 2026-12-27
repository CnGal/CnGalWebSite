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
        var resolved = await FindPaddedNamesAsync((model.Staffs ?? []).Select(s => s.Name), entries);
        foreach (var goal in model.Booking.Goals)
        {
            goal.Name = goal.Name?.Trim();
        }
        foreach (var staff in model.Staffs ?? [])
        {
            if (staff.Name != null)
            {
                staff.Name = resolved.GetValueOrDefault(staff.Name, staff.Name.Trim());
            }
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

    internal static async Task PrepareReferencesAsync(IQueryable<string> names, params List<RelevancesModel>[] groups)
    {
        var resolved = await FindPaddedNamesAsync(groups.SelectMany(g => g).Select(s => s.DisplayName), names);
        foreach (var group in groups)
        {
            group.RemoveAll(s => string.IsNullOrWhiteSpace(s.DisplayName));
            foreach (var item in group)
            {
                item.DisplayName = resolved.GetValueOrDefault(item.DisplayName, item.DisplayName.Trim());
            }
        }
    }

    internal static async Task<Dictionary<string, string>> FindPaddedNamesAsync(IEnumerable<string> input, IQueryable<string> names)
    {
        var padded = input.Where(s => !string.IsNullOrWhiteSpace(s) && s != s.Trim()).Distinct().ToArray();
        var resolved = new Dictionary<string, string>();
        if (padded.Length == 0)
        {
            return resolved;
        }

        var candidates = padded.Concat(padded.Select(s => s.Trim())).Distinct().ToArray();
        var stored = (await names.Where(s => candidates.Contains(s)).ToListAsync()).ToHashSet();
        foreach (var raw in padded)
        {
            var trimmed = raw.Trim();
            if (stored.Contains(raw))
            {
                resolved[raw] = raw;
            }
            else if (stored.Contains(trimmed) || stored.Count == 0)
            {
                resolved[raw] = trimmed;
            }
            else
            {
                // Only the database can associate a non-ordinal match with the submitted spelling.
                resolved[raw] = await names.Where(s => s == raw || s == trimmed)
                    .OrderByDescending(s => s == raw).FirstOrDefaultAsync() ?? trimmed;
            }
        }
        return resolved;
    }
}
