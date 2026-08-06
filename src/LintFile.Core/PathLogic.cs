// Modified from io.github.lumkit.io (LintFile, LGPL v2.1), original author: lumkit.
// Modified by qbhx224 on 2026-08-06. See NOTICE.md.

using System.Collections.Concurrent;

namespace LintFile.IO;

/// <summary>
/// 路径处理纯逻辑工具,无平台依赖。
/// 移植自 Kotlin 版 LintFile 的 io.kt。
/// </summary>
public static class PathLogic
{
    public const char Separator = '/';

    private const char AltSeparator = '\\';

    /// <summary>
    /// 用于绕过 /Android/data 拦截的零宽连接符。
    /// </summary>
    public const string ZeroWidthJoiner = "\u200D";

    private static readonly ConcurrentDictionary<string, bool> DisguiseProbeCache = new();

    /// <summary>
    /// 剥离路径中用于绕过 /Android/data 拦截的零宽连接符,得到真实路径。
    /// </summary>
    public static string StripHiddenChar(string path) =>
        path.Replace(ZeroWidthJoiner, string.Empty, StringComparison.Ordinal);

    /// <summary>
    /// POSIX shell 单引号参数转义,杜绝命令注入。
    /// </summary>
    public static string EscapeShellArg(string arg) =>
        "'" + arg.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    /// <summary>
    /// /Android 路径应用零宽连接符伪装后的形态。
    /// </summary>
    public static string DisguisedOf(string pure) =>
        pure.Replace("Android", "Android" + ZeroWidthJoiner, StringComparison.Ordinal);

    /// <summary>
    /// 定位路径所属的"锁定子树"根目录:
    /// /Android/data/&lt;包名&gt; 或 /Android/obb。非锁定区域返回 null。
    /// </summary>
    public static string? LockedSubtreeRoot(string path)
    {
        var androidIdx = path.IndexOf("/Android", StringComparison.Ordinal);
        if (androidIdx < 0) return null;
        var basePath = path.Substring(0, androidIdx + "/Android".Length);
        foreach (var suffix in new[] { "/data", "/obb" })
        {
            var subtree = basePath + suffix;
            if (!path.StartsWith(subtree + "/", StringComparison.Ordinal)) continue;
            if (suffix == "/obb") return subtree;
            var rest = path.Substring(subtree.Length + 1);
            if (rest.Length == 0) return subtree;
            var first = rest.IndexOf('/');
            return first < 0 ? subtree + "/" + rest : subtree + "/" + rest.Substring(0, first);
        }
        return null;
    }

    /// <summary>
    /// 判定 /Android 子树是否可通过零宽连接符伪装路径绕过拦截。
    /// 以伪装后的锁定子树根目录能否成功列出为准(比 canRead 探测更可靠),
    /// 结果按子树缓存;非锁定区域回退到对目标文件本身的 canRead 探测。
    /// </summary>
    public static bool CanUseDisguisedSubtree(string pure)
    {
        var root = LockedSubtreeRoot(pure);
        if (root != null)
        {
            return DisguiseProbeCache.GetOrAdd(root, r =>
            {
                var disguisedRoot = DisguisedOf(r);
                return Directory.Exists(disguisedRoot) && CanList(disguisedRoot);
            });
        }
        return CanRead(DisguisedOf(pure));
    }

    public static void ClearCaches()
    {
        DisguiseProbeCache.Clear();
    }

    /// <summary>
    /// 判断路径是否位于外部存储的 /Android 目录下。
    /// </summary>
    public static bool IsUnderAndroidDir(string path, string externalStorageRoot)
    {
        var pure = StripHiddenChar(path);
        var android = externalStorageRoot.TrimEnd(Separator) + "/Android";
        return pure == android || pure.StartsWith(android + "/", StringComparison.Ordinal);
    }

    /// <summary>
    /// 目录能否被成功列出(模拟 java.io.File.list() != null)。
    /// </summary>
    private static bool CanList(string dir)
    {
        if (!Directory.Exists(dir)) return false;
        try
        {
            foreach (var _ in Directory.EnumerateFileSystemEntries(dir)) break;
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 近似 java.io.File.canRead():文件或目录存在且可读。
    /// </summary>
    public static bool CanRead(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                foreach (var _ in Directory.EnumerateFileSystemEntries(path)) break;
                return true;
            }
            if (File.Exists(path))
            {
                using var fs = File.OpenRead(path);
                return true;
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 模拟 java.io.File.name:取最后一个分隔符之后的段,尾部分隔符先去掉。
    /// 同时识别 / 与 \。
    /// </summary>
    public static string JavaFileName(string path)
    {
        if (string.IsNullOrEmpty(path)) return string.Empty;
        var trimmed = path.TrimEnd(Separator, AltSeparator);
        if (trimmed.Length == 0) return string.Empty;
        var idx = trimmed.LastIndexOfAny(new[] { Separator, AltSeparator });
        return idx < 0 ? trimmed : trimmed.Substring(idx + 1);
    }

    /// <summary>
    /// 模拟 java.io.File.getParent():返回父目录路径,无父目录时返回 null。
    /// 同时识别 / 与 \。
    /// </summary>
    public static string? JavaParent(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        var s = path.TrimEnd(Separator, AltSeparator);
        if (s.Length == 0) return null;
        var idx = s.LastIndexOfAny(new[] { Separator, AltSeparator });
        if (idx < 0) return null;
        return idx == 0 ? "/" : s.Substring(0, idx);
    }

    /// <summary>
    /// 模拟 java.io.File(parent, child):child 为绝对路径时直接返回 child,否则拼接。
    /// </summary>
    public static string JavaResolve(string parent, string child)
    {
        if (child.Length == 0) return parent;
        if (IsAbsolute(child)) return child;
        var basePath = parent.TrimEnd(Separator, AltSeparator);
        return basePath.Length == 0 ? child : basePath + "/" + child;
    }

    private static bool IsAbsolute(string path) =>
        path.StartsWith("/", StringComparison.Ordinal) ||
        (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && (path[2] == '\\' || path[2] == '/'));
}
