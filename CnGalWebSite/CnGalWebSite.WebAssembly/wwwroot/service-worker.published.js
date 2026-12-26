// 发布时 SDK 会把资源清单版本写入此文件，保留更新通知即可。
// 启动资源已由 Blazor 加载，不再额外预缓存未压缩的副本。
self.addEventListener('activate', event => {
    event.waitUntil(clearLegacyCaches());
});

async function clearLegacyCaches() {
    const keys = await caches.keys();
    await Promise.all(keys
        .filter(key => /^offline-cache-[A-Za-z0-9+/]{8}$/.test(key))
        .map(key => caches.delete(key)));
}
