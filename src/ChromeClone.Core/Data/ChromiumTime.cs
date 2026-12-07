namespace ChromeClone.Core.Data;

/// <summary>
/// Chromium 时间戳换算：自 1601-01-01 UTC 起的微秒数，用于 Edge/Chrome 的 History 与
/// Bookmarks 文件。纯函数、零第三方依赖，供 Data 层导入器与单测共用。
/// 换算基准已用真机 Edge 样本验证（13441101487909843 → 2026-12-07T07:18:07Z）。
/// </summary>
public static class ChromiumTime
{
    private static readonly DateTime Epoch1601Utc = new(1601, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Chromium 微秒时间戳 → UTC <see cref="DateTime"/>（1 微秒 = 10 ticks）。</summary>
    public static DateTime FromChromiumMicroseconds(long chromiumMicroseconds)
        => Epoch1601Utc.AddTicks(chromiumMicroseconds * 10L);

    /// <summary><see cref="DateTime"/> → Chromium 微秒时间戳（非 UTC 种类先转 UTC）。</summary>
    public static long ToChromiumMicroseconds(DateTime value)
    {
        var utc = value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
        return (utc - Epoch1601Utc).Ticks / 10L;
    }
}
