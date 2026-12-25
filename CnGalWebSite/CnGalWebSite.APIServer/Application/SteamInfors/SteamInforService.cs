using CnGalWebSite.APIServer.Configuration;
using CnGalWebSite.Core.Configuration;
using CnGalWebSite.APIServer.DataReositories;
using CnGalWebSite.DataModel.Helper;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel.Steam;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

using Newtonsoft.Json.Linq;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;

namespace CnGalWebSite.APIServer.Application.SteamInfors
{
    public class SteamInforService : ISteamInforService
    {
        private readonly IRepository<StoreInfo, long> _storeInfoRepository;
        private readonly IRepository<ApplicationUser, string> _userRepository;
        private readonly IRepository<PlayedGame, long> _playedGameRepository;
        private readonly IRepository<Entry, int> _entryRepository;
        private readonly IRepository<SteamUserInfor, long> _steamUserInforRepository;
        private readonly IOptions<SteamOptions> _steamOptions;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<SteamInforService> _logger;
        private readonly IMemoryCache _cache;

        private sealed record BatchCursor(DateTime LastUpdate, string UserId);

        public SteamInforService(IRepository<StoreInfo, long> storeInfoRepository, IRepository<ApplicationUser, string> userRepository, IRepository<Entry, int> entryRepository,
        IOptions<SteamOptions> steamOptions, IRepository<PlayedGame, long> playedGameRepository, IRepository<SteamUserInfor, long> steamUserInforRepository, ILogger<SteamInforService> logger,
        IHttpClientFactory httpClientFactory, IMemoryCache cache)
        {
            _storeInfoRepository = storeInfoRepository;
            _userRepository = userRepository;
            _steamOptions = steamOptions;
            _playedGameRepository = playedGameRepository;
            _httpClientFactory = httpClientFactory;
            _steamUserInforRepository = steamUserInforRepository;
            _entryRepository = entryRepository;
            _logger = logger;
            _cache = cache;
        }

        private HttpClient CreateExternalReadClient() => _httpClientFactory.CreateClient(ApiHttpClients.ExternalRead);

        public async Task BatchUpdateUserSteamInfo(int max)
        {
            if (max <= 0)
            {
                return;
            }

            var now = DateTime.Now.ToCstTime();
            var pending = _userRepository.GetAll()
                .Where(s => !string.IsNullOrWhiteSpace(s.SteamId) && now > s.LastUpdateSteamInfoTime.AddDays(7));
            // 失败用户保留原成功时间。按稳定顺序轮转，避免私密库存一直占满下一批。
            if (_cache.Get<BatchCursor>(typeof(BatchCursor)) is { } cursor)
            {
                pending = pending.Where(s => s.LastUpdateSteamInfoTime > cursor.LastUpdate ||
                    (s.LastUpdateSteamInfoTime == cursor.LastUpdate && string.Compare(s.Id, cursor.UserId) > 0));
            }

            var users = await pending.OrderBy(s => s.LastUpdateSteamInfoTime).ThenBy(s => s.Id).Take(max).ToListAsync();
            var next = users.Count == max ? new BatchCursor(users[^1].LastUpdateSteamInfoTime, users[^1].Id) : null;

            foreach (var item in users)
            {
                var re = await UpdateUserSteam(item);
                if (re)
                {
                    _logger.LogInformation("成功更新用户 - {name}({id}) 的Steam信息", item.UserName, item.Id);
                }
                else
                {
                    _logger.LogError("更新用户 - {name}({id}) 的Steam信息失败", item.UserName, item.Id);
                }
            }

            if (next == null)
            {
                _cache.Remove(typeof(BatchCursor));
            }
            else
            {
                _cache.Set(typeof(BatchCursor), next);
            }
        }

        /// <summary>
        /// 更新用户Steam信息
        /// </summary>
        /// <param name="user"></param>
        /// <returns></returns>
        public async Task<bool> UpdateUserSteam(ApplicationUser user)
        {
            var snapshot = await FetchSteamAsync(user.SteamId);
            if (snapshot == null) return false;
            await ApplySteamAsync(user, snapshot);
            return true;
        }

        // 先完成所有远程读取，不在用户资料事务内等待 Steam，也不提前持久化部分结果。
        public async Task<SteamSyncSnapshot> FetchSteamAsync(string ids, CancellationToken cancellationToken = default)
        {
            var steamIds = (ids ?? string.Empty)
                .Split([',', '，', '、'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Distinct().ToArray();
            if (steamIds.Length == 0)
            {
                return null;
            }

            // 只有全部账号都返回完整库存时，才可以根据差集移除游戏归属。
            var playTimes = new Dictionary<string, int>();
            var steam = _steamOptions.GetOptional(SteamOptions.SectionName);
            using var client = CreateExternalReadClient();
            foreach (var item in steamIds)
            {
                try
                {
                    var jsonContent = await client.GetStringAsync(steam.BaseAddress + "IPlayerService/GetOwnedGames/v1/?key=" + steam.ApiToken + "&steamid=" + Uri.EscapeDataString(item) + "&skip_unvetted_apps=0&include_played_free_games=1", cancellationToken);
                    var response = JObject.Parse(jsonContent)["response"];
                    if (response?["game_count"]?.Type != JTokenType.Integer)
                    {
                        _logger.LogWarning("Steam 未返回可用的游戏库存，保留原有归属");
                        return null;
                    }
                    var inventory = response.ToObject<UserSteamResponseJson>();
                    if (inventory.games == null || inventory.game_count != inventory.games.Count)
                    {
                        _logger.LogWarning("Steam 游戏库存不完整，保留原有归属");
                        return null;
                    }
                    var seen = new HashSet<int>();
                    foreach (var game in inventory.games)
                    {
                        if (game == null || game.appid <= 0 || !seen.Add(game.appid))
                        {
                            _logger.LogWarning("Steam 游戏库存包含无效或重复的应用，保留原有归属");
                            return null;
                        }
                        // 多个账号拥有同一游戏时，沿用第一个账号的时长。
                        playTimes.TryAdd(game.appid.ToString(), game.playtime_forever);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception ex) when (ex is not ConfigurationException)
                {
                    _logger.LogError(ex, "获取用户Steam游戏列表失败");
                    return null;
                }
            }

            var profiles = new List<SteamUserInfor>();
            foreach (var item in steamIds)
            {
                if (await FetchSteamProfileAsync(item, cancellationToken) is { } profile)
                    profiles.Add(profile);
            }
            return new(ids, playTimes, profiles);
        }

        public async Task ApplySteamAsync(ApplicationUser user, SteamSyncSnapshot snapshot)
        {
            if (user.SteamId != snapshot.SteamIds) throw new InvalidOperationException("Steam 绑定与同步数据不匹配");
            foreach (var profile in snapshot.Profiles)
                await SaveSteamProfileAsync(profile);

            var now = DateTime.Now.ToCstTime();
            var playTimes = snapshot.PlayTimes;
            var appids = playTimes.Keys.ToArray();
            var owned = await _entryRepository.GetAll().AsNoTracking()
                .Where(e => !string.IsNullOrWhiteSpace(e.Name) && !e.IsHidden)
                .Select(e => new
                {
                    EntryId = e.Id,
                    SteamId = e.Releases.Where(r => r.PublishPlatformType == PublishPlatformType.Steam
                            && r.Type == GameReleaseType.Official && appids.Contains(r.Link))
                        .Select(r => r.Link).FirstOrDefault()
                })
                .Where(e => e.SteamId != null)
                .ToDictionaryAsync(e => e.EntryId, e => e.SteamId);

            // 仓储共用当前请求的跟踪上下文，归属、时长和同步时间一起保存。
            var userGames = await _playedGameRepository.GetAll().Where(g => g.ApplicationUserId == user.Id).ToListAsync();
            foreach (var item in userGames)
            {
                if (item.EntryId is int entryId && owned.TryGetValue(entryId, out var steamId))
                {
                    item.IsInSteam = true;
                    item.PlayDuration = playTimes[steamId];
                    if (item.Type == PlayedGameType.UnPlayed && item.PlayDuration > 0)
                    {
                        item.Type = PlayedGameType.Played;
                    }
                }
                else
                {
                    item.IsInSteam = false;
                }
            }

            var existing = userGames.Select(g => g.EntryId).ToHashSet();
            foreach (var (entryId, steamId) in owned)
            {
                if (existing.Contains(entryId))
                {
                    continue;
                }

                var duration = playTimes[steamId];
                user.PlayedGames ??= new List<PlayedGame>();
                user.PlayedGames.Add(new PlayedGame
                {
                    IsInSteam = true,
                    PlayDuration = duration,
                    EntryId = entryId,
                    Type = duration > 0 ? PlayedGameType.Played : PlayedGameType.UnPlayed,
                    ApplicationUserId = user.Id,
                    ShowPublicly = true,
                    LastEditTime = now,
                    ScoreTime = now
                });
            }

            user.LastUpdateSteamInfoTime = DateTime.Now.ToCstTime();
            await _userRepository.UpdateAsync(user);
        }

        public async Task<List<SteamUserInforModel>> GetSteamUserInfors(List<string> steamids, ApplicationUser user)
        {
            var steams = await _steamUserInforRepository.GetAllListAsync(s => steamids.Contains(s.SteamId));

            foreach (var item in steamids)
            {
                //不存在则获取
                if (steams.Any(s => s.SteamId == item) == false)
                {
                    var temp = await UpdateSteamUserInfor(item);
                    if (temp != null)
                    {
                        steams.Add(temp);
                    }
                }
            }

            var model = new List<SteamUserInforModel>();

            var gameIds = user == null ? new List<int>() : await _playedGameRepository.GetAll().AsNoTracking().Where(s => s.ApplicationUserId == user.Id && s.IsInSteam && s.EntryId != null).Select(s => s.EntryId.Value).ToListAsync();

            foreach (var item in steams)
            {
                //计算总价格
                var price = gameIds.Any() ? await _storeInfoRepository.GetAll().AsNoTracking().Where(s => s.PlatformType == PublishPlatformType.Steam && s.OriginalPrice != null && s.OriginalPrice > 0 && s.EntryId != null && gameIds.Contains(s.EntryId.Value)).SumAsync(s => s.OriginalPrice.Value) : 0;

                model.Add(new SteamUserInforModel
                {

                    SteamId = item.SteamId,
                    Image = item.Image,
                    Name = item.Name,
                    Price = price
                });
            }

            return model;
        }

        public async Task<SteamUserInfor> UpdateSteamUserInfor(string steamId)
        {
            var profile = await FetchSteamProfileAsync(steamId, CancellationToken.None);
            return profile == null ? null : await SaveSteamProfileAsync(profile);
        }

        private async Task<SteamUserInfor> FetchSteamProfileAsync(string steamId, CancellationToken cancellationToken)
        {
            var steamUser = new SteamUserInforJson();
            try
            {
                var steam = _steamOptions.GetOptional(SteamOptions.SectionName);
                using var client = CreateExternalReadClient();
                var jsonContent = await client.GetStringAsync(steam.BaseAddress + "ISteamUser/GetPlayerSummaries/v2/?key=" + steam.ApiToken + "&steamids=" + Uri.EscapeDataString(steamId), cancellationToken);
                var obj = JObject.Parse(jsonContent);
                steamUser = obj.ToObject<SteamUserInforJson>();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                return null;
            }
            if (steamUser?.response?.players is not { Count: > 0 } || steamUser.response.players[0] == null)
            {
                return null;
            }

            var player = steamUser.response.players[0];
            return new SteamUserInfor
            {
                SteamId = steamId,
                Name = player.personaname,
                Image = player.avatarfull?.Replace("steamcdn-a.akamaihd.net", "cdn.cloudflare.steamstatic.com")
            };
        }

        private async Task<SteamUserInfor> SaveSteamProfileAsync(SteamUserInfor profile)
        {
            var user = await _steamUserInforRepository.FirstOrDefaultAsync(s => s.SteamId == profile.SteamId)
                ?? new SteamUserInfor { SteamId = profile.SteamId };
            user.Name = profile.Name;
            user.Image = profile.Image;
            _ = user.Id == 0 ? await _steamUserInforRepository.InsertAsync(user) : await _steamUserInforRepository.UpdateAsync(user);
            return user;
        }

        /// <summary>
        /// 检查多个steamid愿望单是否有目标游戏
        /// </summary>
        /// <param name="user"></param>
        /// <param name="gameId"></param>
        /// <returns></returns>
        public async Task<bool> CheckUserWishlist(ApplicationUser user, string gameId)
        {
            if (string.IsNullOrWhiteSpace(user.SteamId))
            {
                return false;
            }
            var ids = user.SteamId.Replace("，", ",").Replace("、", ",").Split(',', StringSplitOptions.RemoveEmptyEntries);
            foreach (var id in ids)
            {
                if (await CheckGameInWishlistSteam(id.Trim(), gameId))
                {
                    return true;
                }
            }
            return false;

        }

        /// <summary>
        /// 检查单个用户的愿望单中是否有目标游戏
        /// </summary>
        /// <param name="userId"></param>
        /// <param name="gameId"></param>
        /// <returns></returns>
        public async Task<bool> CheckGameInWishlistSteam(string userId, string gameId)
        {
            try
            {
                var jsonContent = await CreateExternalReadClient().GetStringAsync($"https://api.steampowered.com/IWishlistService/GetWishlist/v1/?steamid={Uri.EscapeDataString(userId)}");
                if (jsonContent.Contains($"\"appid\":{gameId},"))
                {
                    return true;
                }
                else
                {
                    return false;
                }

            }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                throw new Exception("获取愿望单失败，请设置Steam个人资料公开", ex);
            }
        }

        /// <summary>
        /// 检查用户库存中是否包含目标游戏
        /// </summary>
        /// <param name="user"></param>
        /// <param name="gameId"></param>
        /// <returns></returns>
        public async Task<bool> CheckUserOwnedGame(ApplicationUser user, string gameId)
        {
            if (string.IsNullOrWhiteSpace(user.SteamId))
            {
                return false;
            }
            var ids = user.SteamId.Replace("，", ",").Replace("、", ",").Split(',', StringSplitOptions.RemoveEmptyEntries);
            foreach (var id in ids)
            {
                if (await CheckGameInOwnedGamesSteam(id.Trim(), gameId))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 检查单个用户库存中是否包含目标游戏
        /// </summary>
        /// <param name="userId"></param>
        /// <param name="gameId"></param>
        /// <returns></returns>
        public async Task<bool> CheckGameInOwnedGamesSteam(string userId, string gameId)
        {
            try
            {
                var steam = _steamOptions.GetOptional(SteamOptions.SectionName);
                var url = steam.BaseAddress + "IPlayerService/GetOwnedGames/v1/?key=" + steam.ApiToken
                    + "&steamid=" + Uri.EscapeDataString(userId) + "&appids_filter[0]=" + Uri.EscapeDataString(gameId) + "&skip_unvetted_apps=0&include_played_free_games=1";
                var jsonContent = await CreateExternalReadClient().GetStringAsync(url);
                var obj = JObject.Parse(jsonContent);
                var games = obj["response"]?["games"] as JArray;
                if (games == null)
                {
                    return false;
                }
                return games.Any(s => s["appid"]?.ToString() == gameId);
            }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                throw new Exception("获取Steam库存失败，请设置Steam个人资料公开", ex);
            }
        }
    }

}
