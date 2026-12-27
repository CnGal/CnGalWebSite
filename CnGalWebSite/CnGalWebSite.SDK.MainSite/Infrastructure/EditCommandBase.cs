using System.Net;
using System.Net.Http.Json;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Base;
using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.SDK.MainSite.Models;
using Microsoft.Extensions.Logging;

namespace CnGalWebSite.SDK.MainSite.Infrastructure;

public abstract class EditCommandBase(HttpClient http, PublicDataCache cache, EditLayout layout, string domainCode)
    : CommandServiceBase(http, cache)
{
    private bool Valid(IReadOnlyList<EditSectionState>? states, bool statesOnly) =>
        states?.Count == layout.Sections.Count && layout.Sections.All(part =>
            states.Count(s => s.Operation == part.Operation) == 1 &&
            states.Any(s => s.Operation == part.Operation && s.State is EditState.Normal or EditState.Preview or EditState.Locked
                && (statesOnly || !string.IsNullOrWhiteSpace(s.Revision))));

    protected async Task<SdkResult<TView>> ReadEditorAsync<T, TView>(long id, long? reEditId, bool statesOnly,
        Func<EditFormResponse<T>, TView> map, CancellationToken token) where T : BaseEditModel
    {
        token.ThrowIfCancellationRequested();
        var path = $"api/{layout.Domain}/GetEditForm/{id}" +
            (reEditId.HasValue ? $"?reEditId={reEditId}" : "") +
            (statesOnly ? (reEditId.HasValue ? "&" : "?") + "statesOnly=true" : "");
        var code = domainCode + "_EDIT_QUERY";
        SdkResult<TView> result;
        try
        {
            var form = await GetFromJsonAsync<EditFormResponse<T>>(path, token);
            token.ThrowIfCancellationRequested();
            if (form is null)
                result = SdkResult<TView>.Fail(code + "_EMPTY_RESPONSE", "接口未返回编辑数据", 200);
            else if (!Enum.IsDefined(form.Mode) || form.Mode == EditMode.ResumeCreation && string.IsNullOrEmpty(form.GroupRevision) ||
                !Valid(form.Sections, statesOnly) || !statesOnly &&
                (form.Data?.Id != id || layout.Sections.Any(s => s.Get(form.Data)?.Id != id) ||
                 form.Recovery?.RecordId != reEditId || form.Warnings == null ||
                 form.Recovery is { } recovery && (recovery.Parts == null || recovery.Targets is not { Count: > 0 } ||
                    recovery.Targets.Distinct().Count() != recovery.Targets.Count ||
                    recovery.Targets.Any(o => !layout.Sections.Any(s => s.Operation == o)) ||
                    form.Mode == EditMode.ResumeCreation && (recovery.MainRecordId is not > 0 || !recovery.Targets.Contains(layout.Main)) ||
                    form.Mode == EditMode.Existing && (recovery.MainRecordId != null || recovery.Targets.Count != 1) ||
                    layout.Sections.Any(s => s.Read(recovery.Parts) is { } value &&
                        (value.Id != id || !recovery.Targets.Contains(s.Operation) ||
                         form.Sections.Any(state => state.Operation == s.Operation && state.State == EditState.Locked))))))
                result = SdkResult<TView>.Fail(code + "_INVALID_RESPONSE", "编辑数据不完整或服务版本不匹配，请重新加载。");
            else return SdkResult<TView>.Ok(map(form));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            result = SdkResult<TView>.Fail(code + "_NOT_FOUND", "对象或记录不可用，也可能是服务版本不匹配。", 404);
        }
        catch (Exception ex) { result = SdkFailure.FromException<TView>(ex, code + "_EXCEPTION", "无法读取编辑数据。"); }
        Logger.LogWarning("获取编辑表单失败。Path={Path}; StatusCode={StatusCode}; ErrorCode={ErrorCode}; BaseAddress={BaseAddress}",
            path, result.Error?.StatusCode, result.Error?.Code, HttpClient.BaseAddress);
        return result;
    }

    protected async Task<SdkResult<long>> SubmitSectionsAsync(BaseEditModel data, EditSubmission? submission, CancellationToken token)
    {
        if (submission == null || !Enum.IsDefined(submission.Mode) || !Valid(submission.Sections, false))
            return SdkResult<long>.Fail("INCOMPLETE_EDIT", "分区状态不完整，请重新加载。");
        var states = submission.Sections.ToDictionary(s => s.Operation);
        var parts = layout.Sections.Where(s => submission.Allowed.Contains(s.Operation) &&
            states[s.Operation].State != EditState.Locked).ToArray();
        if (parts.Length == 0) return SdkResult<long>.Fail("NO_SECTIONS", "没有可提交的分区。");
        if (data.Id <= 0 || parts.Any(p => p.Get(data)?.Id != data.Id))
            return SdkResult<long>.Fail("INVALID_TARGET", "分区对象不匹配，请重新加载。");

        if (submission.Mode == EditMode.ResumeCreation)
        {
            var request = new ResumeCreationRequest { Parts = new(), GroupRevision = submission.GroupRevision, Note = data.Note };
            foreach (var part in parts)
            {
                part.Write(request.Parts, part.Get(data));
                request.Revisions[part.Operation] = states[part.Operation].Revision;
            }
            try
            {
                var result = await PostAsJsonAsync<ResumeCreationRequest, Result>(
                    $"api/{layout.Domain}/ResumeCreation/{data.Id}", request, token);
                var confirmed = result?.Successful == true &&
                    parts.All(p => result.Outcomes?.GetValueOrDefault(p.Operation) is "Unchanged" or "Pending" or "Applied");
                submission.Results = parts.Select(p => new SectionOutcome(p.Operation,
                    confirmed ? result!.Outcomes[p.Operation] : null,
                    result?.Successful == false ? result.Code : confirmed ? null : "UNCERTAIN", result?.Error)).ToList();
            }
            catch (Exception ex)
            {
                var failure = WriteFailure(ex, "未能确认创建申请，请重新加载。");
                submission.Results = parts.Select(p => new SectionOutcome(p.Operation, null, "UNCERTAIN", failure.Error?.Message)).ToList();
            }
        }
        else
        {
            // 附加信息生效时可能补写词条关联，避免它抢先改变本批关联请求的版本。
            Task<SectionOutcome> SendPartAsync(EditSection p) =>
                SendAsync(p, p.Get(data), states[p.Operation].Revision, token);
            var links = parts.FirstOrDefault(p => p.Operation == Operation.EstablishRelevances);
            var linkWrite = links == null ? null : SendPartAsync(links);
            // 先保存主要信息，标签校验才能使用本次编辑后的词条类型。
            var main = parts.FirstOrDefault(p => p.Operation == Operation.EstablishMain);
            var mainWrite = main == null ? null : SendPartAsync(main);
            // 主要信息已保存而标签重试时，标签分区仍可能保留旧类型。优先使用编辑器对当前基线的判断。
            var mainTypeChanged = submission.MainTypeChanged ??
                (data is EstablishEntryViewModel entry && entry.Main.Type != entry.Tags.Type);
            submission.Results = await Task.WhenAll(parts.Select(async p =>
            {
                if (mainWrite != null)
                {
                    if (p == main) return await mainWrite;
                    if (p.Operation == Operation.EstablishTags)
                    {
                        var mainResult = await mainWrite;
                        if (mainTypeChanged && !mainResult.Successful)
                            return new(p.Operation, null, "MAIN_FAILED", "主要信息未提交成功，暂未提交标签。");
                    }
                }
                if (linkWrite != null)
                {
                    if (p == links) return await linkWrite;
                    if (p.Operation == Operation.EstablishAddInfor) await linkWrite;
                }
                return await SendPartAsync(p);
            }));
        }
        var failed = submission.Results.Where(r => !r.Successful).ToArray();
        if (failed.Length == 0) return SdkResult<long>.Ok(data.Id);
        var errors = submission.Mode == EditMode.ResumeCreation &&
            failed.Select(r => r.Error).Distinct().Count() == 1 && !string.IsNullOrWhiteSpace(failed[0].Error)
            ? new[] { failed[0].Error! }
            : failed.Select(r => $"{layout[r.Operation].Label} {(r.Error ?? "未能确认提交结果，请刷新状态。").TrimEnd('。')}").Distinct().ToArray();
        return SdkResult<long>.Fail(domainCode + "_EDIT_PARTIAL_FAILED",
            errors.Length == 1 ? errors[0] : string.Join("；", errors));
    }

    private static SdkResult<Result> WriteFailure(Exception ex, string fallback) =>
        ex is HttpRequestException { StatusCode: >= HttpStatusCode.InternalServerError } http
            ? SdkResult<Result>.Fail("EDIT_WRITE_HTTP_FAILED", "服务器处理出错，未能确认保存结果。请保留草稿，刷新状态后再试。", (int)http.StatusCode)
            : SdkFailure.FromException<Result>(ex, "EDIT_WRITE_EXCEPTION", fallback);

    private async Task<SectionOutcome> SendAsync(EditSection part, BaseEditModel value, string version, CancellationToken token)
    {
        var path = $"api/{layout.Domain}/{part.Action}";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = JsonContent.Create(value, part.ModelType, options: SdkJsonSerializerOptions.Default)
            };
            request.Headers.IfMatch.Add(new($"\"{version}\""));
            using var response = await HttpClient.SendAsync(request, token);
            var result = await ReadResponseAsync<Result>(response, token);
            return result == null || result.Successful && result.Outcome is not ("Unchanged" or "Pending" or "Applied")
                ? new(part.Operation, null, "UNCERTAIN", "未能确认提交结果，请刷新状态。")
                : new(part.Operation, result.Successful ? result.Outcome : null, result.Code, result.Error);
        }
        catch (Exception ex)
        {
            var error = WriteFailure(ex, "未能确认提交结果，请刷新状态。").Error!;
            Logger.LogWarning("分区提交失败。Path={Path}; StatusCode={StatusCode}; ErrorCode={ErrorCode}; BaseAddress={BaseAddress}",
                path, error.StatusCode, error.Code, HttpClient.BaseAddress);
            return new(part.Operation, null, "UNCERTAIN", error.Message);
        }
        finally { PublicCache.Invalidate(); }
    }
}
