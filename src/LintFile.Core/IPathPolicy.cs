// Modified from io.github.lumkit.io (LintFile, LGPL v2.1), original author: lumkit.
// Modified by qbhx224 on 2026-08-06. See NOTICE.md.

namespace LintFile.IO;

/// <summary>
/// 路径策略:决定路径如何规范化(如 Android 零宽连接符伪装)以及是否需要走 SAF。
/// Core 默认实现只做幂等剥离;Android 端注入完整实现。
/// </summary>
public interface IPathPolicy
{
    string Normalize(string path);

    bool IsSafDir(string path);
}

/// <summary>
/// 默认路径策略:仅剥离零宽连接符(幂等),不使用 SAF。
/// </summary>
public sealed class CorePathPolicy : IPathPolicy
{
    public static readonly CorePathPolicy Instance = new();

    public string Normalize(string path) => PathLogic.StripHiddenChar(path);

    public bool IsSafDir(string path) => false;
}
