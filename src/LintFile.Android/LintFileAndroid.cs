// Modified from io.github.lumkit.io (LintFile, LGPL v2.1), original author: lumkit.
// Modified by qbhx224 on 2026-08-06. See NOTICE.md.

using System.Collections.Concurrent;
using Android.Content;
using Android.OS;
using Uri = Android.Net.Uri;
using AndroidEnvironment = Android.OS.Environment;

namespace LintFile.IO.Android;

/// <summary>
/// Android 端初始化入口。
/// 用法:
///   LintFileAndroid.Init(Application.Context, new LintFileConfig { IoModel = IoModel.Shizuku });
/// </summary>
public static class LintFileAndroid
{
    public static Context? Context { get; private set; }

    public static bool IsInitialized => Context != null;

    /// <summary>
    /// 强制使用 SAF 模式(获得 SAF 授权后自动置为 true)。
    /// </summary>
    public static bool UseSaf { get; set; }

    /// <summary>
    /// SAF 授权树 URI,由 TakePersistableUriPermission 在授权成功后记录。
    /// </summary>
    public static Uri? SafTreeUri { get; internal set; }

    public static void Init(Context context, LintFileConfig? config = null)
    {
        Context = context.ApplicationContext;
        LintFileConfiguration.Init(
            config,
            pathPolicy: new AndroidPathPolicy(),
            shellExecutorFactory: () => new ShizukuShellExecutor(),
            safFileFactory: path => new SafFile(path));
        ShizukuBridge.AddRequestPermissionResultListener();
    }

    public static void Destroy()
    {
        ShizukuBridge.RemoveRequestPermissionResultListener();
        Context = null;
        UseSaf = false;
        SafTreeUri = null;
        LintFileConfiguration.Destroy();
    }
}

/// <summary>
/// Android 完整路径策略:Android 11+ 对 /Android 子树应用零宽连接符伪装,
/// 并按需判定是否需要走 SAF。移植自 Kotlin 版 io.kt 的 pathNormalize/isSafDir。
/// </summary>
public sealed class AndroidPathPolicy : IPathPolicy
{
    private static readonly ConcurrentDictionary<string, bool> SafAccessCache = new();

    public string Normalize(string path)
    {
        var pure = PathLogic.StripHiddenChar(path);
        if (Build.VERSION.SdkInt < BuildVersionCodes.R) return pure;
        if (!IsUnderAndroidDir(pure)) return pure;
        return PathLogic.CanUseDisguisedSubtree(pure) ? PathLogic.DisguisedOf(pure) : pure;
    }

    public bool IsSafDir(string path)
    {
        var pure = PathLogic.StripHiddenChar(path);
        if (!IsUnderAndroidDir(pure)) return false;
        if (LintFileAndroid.UseSaf) return true;
        if (Build.VERSION.SdkInt < BuildVersionCodes.R) return false;
        // 零宽连接符绕过可用时,普通文件系统即可访问,无需 SAF
        if (PathLogic.CanUseDisguisedSubtree(pure)) return false;
        var root = PathLogic.LockedSubtreeRoot(pure);
        if (root != null)
        {
            // FUSE 对锁定子树的拦截策略统一,按子树根缓存探测结果
            return !SafAccessCache.GetOrAdd(root, r => PathLogic.CanRead(r) && CanWrite(r));
        }
        return !(PathLogic.CanRead(pure) && CanWrite(pure));
    }

    private static bool IsUnderAndroidDir(string pure)
    {
        var root = AndroidEnvironment.ExternalStorageDirectory?.AbsolutePath ?? "/storage/emulated/0";
        return PathLogic.IsUnderAndroidDir(pure, root);
    }

    private static bool CanWrite(string path)
    {
        try
        {
            if (Directory.Exists(path))
                return (new DirectoryInfo(path).Attributes & FileAttributes.ReadOnly) == 0;
            if (File.Exists(path))
                return (new FileInfo(path).Attributes & FileAttributes.ReadOnly) == 0;
            return false;
        }
        catch
        {
            return false;
        }
    }
}
