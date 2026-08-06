// Modified from io.github.lumkit.io (LintFile, LGPL v2.1), original author: lumkit.
// Modified by qbhx224 on 2026-08-06. See NOTICE.md.

namespace LintFile.IO;

/// <summary>
/// shell 命令构建器。
/// </summary>
public static class ShellCommands
{
    /// <summary>
    /// 构建与 java.io.File.Delete 语义一致的删除命令:
    /// 仅删除文件或空目录;目录非空或路径不存在时返回失败。
    /// 严禁使用 rm -rf(会递归清空整个目录树,造成数据丢失)。
    /// </summary>
    public static string BuildDeleteCommand(string path)
    {
        var arg = PathLogic.EscapeShellArg(path);
        return $"[ -e {arg} ] && (rm -f {arg} || rmdir {arg}) && echo 1 || echo 0";
    }

    /// <summary>
    /// 构建递归删除命令:删除文件或整个目录树。
    /// 与 <see cref="BuildDeleteCommand"/> 不同,这是显式的递归删除 API,请谨慎调用。
    /// </summary>
    public static string BuildDeleteRecursivelyCommand(string path)
    {
        var arg = PathLogic.EscapeShellArg(path);
        return $"[ -e {arg} ] && rm -rf {arg} && echo 1 || echo 0";
    }
}
