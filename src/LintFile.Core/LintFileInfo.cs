// Modified from io.github.lumkit.io (LintFile, LGPL v2.1), original author: lumkit.
// Modified by qbhx224 on 2026-08-06. See NOTICE.md.

namespace LintFile.IO;

/// <summary>
/// 批量列目录时的文件条目信息。
/// </summary>
public sealed record LintFileInfo(
    string Name,
    long Size,
    long LastModified,
    bool IsDirectory,
    bool IsFile);
