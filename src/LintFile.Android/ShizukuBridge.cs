// Modified from io.github.lumkit.io (LintFile, LGPL v2.1), original author: lumkit.
// Modified by qbhx224 on 2026-08-06. See NOTICE.md.

using Android.Content.PM;
using Rikka.Shizuku;

namespace LintFile.IO.Android;

/// <summary>
/// rikka.shizuku.Shizuku 桥接。
/// 优先使用绑定生成的 <see cref="Shizuku"/> 类(Java.Interop 标准路径,引用管理正确)。
/// 注意:newProcess 在 Shizuku 13.1.5 起为 private,必须走 java.lang.reflect 反射。
/// </summary>
public static class ShizukuBridge
{
    public const int RequestCode = 0x000001;

    private static ShizukuPermissionListener? _listener;
    private static bool _listenerRegistered;
    private static string? _extraEnvPath;
    private static string _defaultEnvPath = "";

    /// <summary>
    /// Shizuku 权限申请结果回调(requestCode, resultCode),结果到达后需重新调用 Use() 确认。
    /// </summary>
    public static event Action<int, int>? PermissionRequestResult;

    /// <summary>
    /// Shizuku.checkSelfPermission():是否已授予权限。
    /// </summary>
    public static bool CheckPermission()
    {
        try
        {
            return Shizuku.CheckSelfPermission() == (int)Permission.Granted;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Shizuku.pingBinder():Shizuku 服务是否可达。
    /// </summary>
    public static bool PingBinder()
    {
        try
        {
            return Shizuku.PingBinder();
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static bool IsShizukuAvailable()
    {
        try
        {
            return PingBinder() && CheckPermission();
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Shizuku.requestPermission(int):发起权限申请,结果通过
    /// <see cref="PermissionRequestResult"/> 回调或轮询 <see cref="CheckPermission"/> 确认。
    /// </summary>
    public static bool RequestPermission()
    {
        try
        {
            Shizuku.RequestPermission(RequestCode);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// 注册权限结果监听器(去重),授权结果到达时触发 <see cref="PermissionRequestResult"/>。
    /// </summary>
    public static void AddRequestPermissionResultListener()
    {
        if (_listenerRegistered) return;
        _listener = new ShizukuPermissionListener((code, result) => PermissionRequestResult?.Invoke(code, result));
        try
        {
            Shizuku.AddRequestPermissionResultListener(_listener);
            _listenerRegistered = true;
        }
        catch (Exception)
        {
            // Shizuku 不可用时忽略,后续请求权限会失败并由调用方重试
        }
    }

    /// <summary>
    /// 移除权限结果监听器。
    /// </summary>
    public static void RemoveRequestPermissionResultListener()
    {
        if (!_listenerRegistered) return;
        try
        {
            if (_listener != null)
                Shizuku.RemoveRequestPermissionResultListener(_listener);
        }
        catch (Exception)
        {
        }
        _listener = null;
        _listenerRegistered = false;
    }

    /// <summary>
    /// 设置附加 PATH(默认 null,即不注入)。
    /// 设置后远程进程的环境变量为 PATH=&lt;sh 默认 PATH&gt;:&lt;extraEnvPath&gt;。
    /// </summary>
    public static void SetExtraEnvPath(string? extraEnvPath) => _extraEnvPath = extraEnvPath;

    /// <summary>
    /// 构造远程进程 PATH 环境变量,未设置额外路径时返回 null。
    /// </summary>
    internal static string? GetEnvPath()
    {
        if (string.IsNullOrWhiteSpace(_extraEnvPath)) return null;
        if (_defaultEnvPath.Length == 0)
        {
            _defaultEnvPath = TryReadDefaultPath()
                ?? "/sbin:/system/sbin:/system/bin:/system/xbin:/odm/bin:/vendor/bin:/vendor/xbin";
        }
        return $"PATH={_defaultEnvPath}:{_extraEnvPath}";
    }

    private static string? TryReadDefaultPath()
    {
        try
        {
            var process = new Java.Lang.ProcessBuilder("sh").Start();
            try
            {
                process.OutputStream.Write(System.Text.Encoding.UTF8.GetBytes("echo $PATH\n"));
                process.OutputStream.Flush();
                process.OutputStream.Close();
                var buffer = new byte[16384];
                var length = process.InputStream.Read(buffer, 0, buffer.Length);
                var path = System.Text.Encoding.UTF8.GetString(buffer, 0, Math.Max(length, 0)).Trim();
                return path.Length > 0 ? path : null;
            }
            finally
            {
                process.InputStream.Close();
                process.Destroy();
            }
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 通过反射调用 Shizuku.newProcess(cmd, env, dir) 启动一次性远程进程。
    ///
    /// Shizuku 13.1.0 中该方法为 public,13.1.5 起改为 private(并计划在 API 14 移除),
    /// 若方法在未来的 Shizuku API 中完全移除,会抛出带明确信息的 IOException。
    /// </summary>
    public static Java.Lang.Process NewProcess(params string[] cmd)
    {
        try
        {
            var cls = Java.Lang.Class.ForName("rikka.shizuku.Shizuku");
            // String[] 与 String 的 Class 均通过 ForName 获取(Class.FromType 不支持非 Java 类型)
            var stringArrayClass = Java.Lang.Class.ForName("[Ljava.lang.String;");
            var stringClass = Java.Lang.Class.ForName("java.lang.String");
            var method = cls.GetDeclaredMethod(
                "newProcess",
                stringArrayClass,
                stringArrayClass,
                stringClass);
            method.Accessible = true;
            // 用绑定 API 构建 String[] 参数
            var cmdArray = Java.Lang.Reflect.Array.NewInstance(stringClass, cmd.Length);
            for (var i = 0; i < cmd.Length; i++)
                Java.Lang.Reflect.Array.Set(cmdArray, i, new Java.Lang.String(cmd[i]));
            var env = GetEnvPath();
            Java.Lang.Object? envArray = null;
            if (env != null)
            {
                envArray = Java.Lang.Reflect.Array.NewInstance(stringClass, 1);
                Java.Lang.Reflect.Array.Set(envArray, 0, new Java.Lang.String(env));
            }
            var result = method.Invoke(null,
                new Java.Lang.Object?[] { cmdArray, envArray, null });
            return (Java.Lang.Process)result!;
        }
        catch (Exception e)
        {
            throw new IOException(
                "Cannot start Shizuku process: Shizuku.newProcess is unavailable in the current Shizuku API version", e);
        }
    }

    /// <summary>
    /// Shizuku.OnRequestPermissionResultListener 的 C# 实现。
    /// </summary>
    internal sealed class ShizukuPermissionListener : Java.Lang.Object, Shizuku.IOnRequestPermissionResultListener
    {
        private readonly Action<int, int> _callback;

        public ShizukuPermissionListener(Action<int, int> callback) => _callback = callback;

        public void OnRequestPermissionResult(int requestCode, int resultCode) =>
            _callback(requestCode, resultCode);
    }
}
