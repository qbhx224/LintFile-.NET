// Modified from io.github.lumkit.io (LintFile, LGPL v2.1), original author: lumkit.
// Modified by qbhx224 on 2026-08-06. See NOTICE.md.

using System.Globalization;

namespace LintFile.IO;

/// <summary>
/// shell 命令输出解析器,移植自 Kotlin 版 io.kt。
/// </summary>
public static class LsParsers
{
    /// <summary>
    /// 解析 stat 输出的秒级时间戳为毫秒。解析失败返回 0。
    /// </summary>
    public static long ParseStatSecondsToMillis(string? s) =>
        long.TryParse(s?.Trim(), out var seconds) ? seconds * 1000 : 0;

    /// <summary>
    /// 解析 stat 输出的字节数。解析失败返回 0。
    /// </summary>
    public static long ParseStatSize(string? s) =>
        long.TryParse(s?.Trim(), out var size) ? size : 0;

    /// <summary>
    /// 解析 ls -a 输出,过滤 "."、".." 与空行。
    /// </summary>
    public static string[] ParseLsOutput(string? s) =>
        (s ?? string.Empty).Split('\n')
            .Where(line => line.Length > 0 && line != "." && line != "..")
            .ToArray();

    /// <summary>
    /// 解析 `ls -la` 输出为文件条目数组。
    /// 基于 Android toybox 实测格式:&lt;权限&gt; &lt;链接数&gt; &lt;属主&gt; &lt;属组&gt; &lt;大小&gt; &lt;日期&gt; &lt;时间&gt; &lt;名称&gt;。
    /// 防御性兼容:时间列为纯年份时按日期解析(00:00)。
    /// </summary>
    public static LintFileInfo[] ParseLsLaOutput(string? s)
    {
        var result = new List<LintFileInfo>();
        foreach (var line in (s ?? string.Empty).Split('\n'))
        {
            var info = ParseLsLaLine(line);
            if (info != null) result.Add(info);
        }
        return result.ToArray();
    }

    public static LintFileInfo? ParseLsLaLine(string? line)
    {
        if (line == null) return null;
        var parts = line.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 8) return null;
        var type = parts[0][0];
        if (type != 'd' && type != '-' && type != 'l') return null;
        if (!long.TryParse(parts[4], out var size)) return null;
        var name = string.Join(" ", parts.Skip(7)).Trim();
        if (name.Length == 0 || name == "." || name == "..") return null;
        if (type == 'l')
        {
            var arrow = name.IndexOf(" -> ", StringComparison.Ordinal);
            if (arrow >= 0) name = name.Substring(0, arrow).Trim();
        }
        return new LintFileInfo(
            Name: name,
            Size: size,
            LastModified: ParseLsDate(parts[5], parts.Length > 6 ? parts[6] : string.Empty),
            IsDirectory: type == 'd',
            IsFile: type == '-');
    }

    private static long ParseLsDate(string date, string timeOrYear)
    {
        try
        {
            if (timeOrYear.Length == 4 && timeOrYear.All(char.IsDigit))
            {
                var dt = DateTime.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                return ToLocalUnixMillis(dt);
            }
            var full = DateTime.ParseExact(date + " " + timeOrYear, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            return ToLocalUnixMillis(full);
        }
        catch (FormatException)
        {
            return 0;
        }
    }

    /// <summary>
    /// 按本地时区解析(与 Java SimpleDateFormat 行为一致),返回 Unix 毫秒。
    /// </summary>
    private static long ToLocalUnixMillis(DateTime dt) =>
        new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Unspecified)).ToUnixTimeMilliseconds();
}
