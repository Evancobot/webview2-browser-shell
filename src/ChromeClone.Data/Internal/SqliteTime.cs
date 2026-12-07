namespace ChromeClone.Data.Internal;

/// <summary>
/// 仓储内部时间存储：统一用 Unix 毫秒（INTEGER）往返 <see cref="DateTimeOffset"/>。
/// 注意这与 Chromium 的 1601 微秒纪元不同——后者只在导入边界用
/// <c>ChromeClone.Core.Data.ChromiumTime</c> 换算，落我方库后一律用本助手的 Unix 毫秒。
/// </summary>
internal static class SqliteTime
{
    public static long ToUnixMilliseconds(DateTimeOffset value) => value.ToUniversalTime().ToUnixTimeMilliseconds();

    public static DateTimeOffset FromUnixMilliseconds(long milliseconds)
        => DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
}
