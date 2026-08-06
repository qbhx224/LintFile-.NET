// Modified from io.github.lumkit.io (LintFile, LGPL v2.1), original author: lumkit.
// Modified by qbhx224 on 2026-08-06. See NOTICE.md.

using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidEnvironment = Android.OS.Environment;
using Uri = Android.Net.Uri;
using ProviderSettings = Android.Provider.Settings;

namespace LintFile.IO.Android;

/// <summary>
/// 文件权限安全作用域,移植自 Kotlin 版 permissions.kt 的 use()。
/// </summary>
public static class LintFilePermissions
{
    /// <summary>
    /// 是否已获得"所有文件访问权限"(Android 11+)。
    /// Android 16 起该权限改为安装时授予,运行期跳转设置页不再生效。
    /// </summary>
    public static bool HasAllFilesAccess =>
        Build.VERSION.SdkInt < BuildVersionCodes.R || AndroidEnvironment.IsExternalStorageManager;

    /// <summary>
    /// 跳转系统设置页申请"所有文件访问权限"(Android 11+,低版本直接返回 true)。
    /// 注意:Android 16 起运行期跳转不再生效,需在安装时勾选;
    /// 返回后请通过 <see cref="HasAllFilesAccess"/> 或重新调用 Use() 确认结果。
    /// </summary>
    public static bool RequestAllFilesAccess(Activity activity)
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.R) return true;
        if (HasAllFilesAccess) return true;
        try
        {
            var intent = new Intent(ProviderSettings.ActionManageAppAllFilesAccessPermission);
            intent.SetData(Uri.Parse("package:" + activity.PackageName));
            activity.StartActivity(intent);
            return true;
        }
        catch (Exception)
        {
            // 部分 ROM 不支持该 Action,退回应用详情页
            try
            {
                activity.StartActivity(new Intent(ProviderSettings.ActionApplicationDetailsSettings,
                    Uri.Parse("package:" + activity.PackageName)));
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
    /// <summary>
    /// 判断路径是否位于应用专属目录(无需任何存储权限即可读写)。
    /// </summary>
    public static bool IsAppSpecificDir(this LintFile file)
    {
        var context = LintFileAndroid.Context;
        if (context == null) return false;
        var pure = PathLogic.StripHiddenChar(file.Path);
        var dirs = new[]
        {
            context.FilesDir?.AbsolutePath,
            context.CacheDir?.AbsolutePath,
            context.GetExternalFilesDir(null)?.AbsolutePath,
            context.ExternalCacheDir?.AbsolutePath
        };
        return dirs.Where(d => d != null)
            .Any(d => pure.StartsWith(d!, StringComparison.Ordinal));
    }

    /// <summary>
    /// 文件权限安全作用域。
    /// </summary>
    /// <param name="onRequestPermission">需要申请权限时的回调,通过 PermissionType 区分权限类型。
    /// 申请完成后需重新调用本函数以重试。</param>
    /// <param name="granted">权限已满足时的回调。</param>
    public static void Use(this LintFile file,
        Action<PermissionType>? onRequestPermission = null,
        Action<LintFile>? granted = null)
    {
        onRequestPermission ??= _ => { };
        granted ??= _ => { };

        if (LintFileConfiguration.Config.IoModel == IoModel.Shizuku)
        {
            if (ShizukuBridge.CheckPermission() && ShizukuBridge.PingBinder())
                granted(file);
            else
                onRequestPermission(PermissionType.Shizuku);
            return;
        }

        if (LintFileConfiguration.PathPolicy.IsSafDir(file.Path))
        {
            if (SafUri.IsInPersistedUriPermissions(SafUri.Uri(file.Path, hide: false)))
                granted(file);
            else
                onRequestPermission(PermissionType.StorageAccessFramework);
            return;
        }

        var context = LintFileAndroid.Context;
        if (context == null)
        {
            onRequestPermission(PermissionType.ExternalStorage);
            return;
        }

        if (file.IsAppSpecificDir())
        {
            granted(file);
        }
        else if (Build.VERSION.SdkInt >= BuildVersionCodes.R)
        {
            if (AndroidEnvironment.IsExternalStorageManager)
                granted(file);
            else
                onRequestPermission(PermissionType.ManageStorage);
        }
        else
        {
            if (context.CheckSelfPermission(global::Android.Manifest.Permission.WriteExternalStorage)
                == Permission.Granted)
                granted(file);
            else
                onRequestPermission(PermissionType.ExternalStorage);
        }
    }
}
