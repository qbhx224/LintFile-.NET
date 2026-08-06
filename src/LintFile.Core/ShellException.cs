// Modified from io.github.lumkit.io (LintFile, LGPL v2.1), original author: lumkit.
// Modified by qbhx224 on 2026-08-06. See NOTICE.md.

namespace LintFile.IO;

/// <summary>
/// Shell 命令执行失败时抛出。
/// </summary>
public sealed class ShellException : IOException
{
    public ShellException(string message) : base(message)
    {
    }

    public ShellException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
