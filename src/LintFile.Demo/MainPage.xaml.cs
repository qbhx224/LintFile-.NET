using System.Text;
using LintFile.IO;
using LintFile.IO.Android;
using AndroidApplication = global::Android.App.Application;

namespace LintFile.Demo;

public partial class MainPage : ContentPage
{
    private readonly StringBuilder _log = new();

    public MainPage()
    {
        InitializeComponent();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        ShizukuBridge.PermissionRequestResult += OnShizukuPermissionResult;
        if (!LintFileAndroid.IsInitialized)
        {
            LintFileAndroid.Init(AndroidApplication.Context, new LintFileConfig());
            Log($"自动初始化,模式 = {LintFileConfiguration.Config.IoModel}");
        }
        TryGuideAllFilesAccess();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        ShizukuBridge.PermissionRequestResult -= OnShizukuPermissionResult;
    }

    private void OnShizukuPermissionResult(int requestCode, int resultCode) =>
        Dispatcher.Dispatch(() =>
            Log($"授权结果回调: requestCode={requestCode}, result={resultCode} (granted={ShizukuBridge.CheckPermission()})"));

    /// <summary>
    /// 首次启动引导申请"所有文件访问权限"(仅 NORMAL 模式需要,SHIZUKU 的 shell 自带全部权限)。
    /// 跳转系统设置页,授权返回后进入 NORMAL 模式即可访问整个共享存储。
    /// </summary>
    private void TryGuideAllFilesAccess()
    {
        const string guideKey = "guide_all_files_access_done";
        if (Preferences.Default.Get(guideKey, false)) return;
        if (!LintFileAndroid.IsInitialized) return;
        if (LintFileConfiguration.Config.IoModel == IoModel.Shizuku) return;

        Preferences.Default.Set(guideKey, true);
        if (LintFilePermissions.HasAllFilesAccess)
        {
            Log("已获得所有文件访问权限");
            return;
        }
        var sdkInt = global::Android.OS.Build.VERSION.SdkInt;
        Log($"引导申请所有文件访问权限(Android {sdkInt}) ...");
        LintFilePermissions.RequestAllFilesAccess(Platform.CurrentActivity!);
    }

    private void Log(string line)
    {
        _log.AppendLine($"[{DateTime.Now:HH:mm:ss}] {line}");
        Output.Text = _log.ToString();
        global::Android.Util.Log.Info("LintFileDemo", line);
    }

    private async void OnNormalModeClicked(object? sender, EventArgs e) =>
        await SwitchModel(IoModel.Normal);

    private async void OnShizukuModeClicked(object? sender, EventArgs e) =>
        await SwitchModel(IoModel.Shizuku);

    private async Task SwitchModel(IoModel model)
    {
        NormalModeBtn.IsEnabled = false;
        ShizukuModeBtn.IsEnabled = false;
        try
        {
            LintFileAndroid.Destroy();
            LintFileAndroid.Init(AndroidApplication.Context, new LintFileConfig { IoModel = model });
            Log($"已切换模式 = {LintFileConfiguration.Config.IoModel}");
        }
        catch (Exception e)
        {
            Log($"切换失败: {e}");
        }
        finally
        {
            NormalModeBtn.IsEnabled = true;
            ShizukuModeBtn.IsEnabled = true;
        }
    }

    private IoModel CurrentModel =>
        LintFileAndroid.IsInitialized && LintFileConfiguration.Config.IoModel == IoModel.Shizuku
            ? IoModel.Shizuku
            : IoModel.Normal;

    private async void OnShizukuCheckClicked(object? sender, EventArgs e)
    {
        Log($"Shizuku available = {ShizukuBridge.IsShizukuAvailable()} " +
            $"(permission = {ShizukuBridge.CheckPermission()}, binder = {ShizukuBridge.PingBinder()})");
        if (!ShizukuBridge.CheckPermission())
        {
            Log($"请求 Shizuku 权限: {ShizukuBridge.RequestPermission()} —— 请在弹出的系统弹窗中授权,然后重新点击本按钮");
        }
    }

    private async void OnListSdcardClicked(object? sender, EventArgs e) =>
        await RunInModel(async () =>
        {
            var dir = LintFiles.File("/sdcard");
            Log($"path = {dir.Path}, exists = {dir.Exists()}, isDir = {dir.IsDirectory()}");
            var names = dir.List();
            Log($"list 共 {names.Length} 项: {string.Join(", ", names.Take(20))}{(names.Length > 20 ? " ..." : "")}");
        });

    private async void OnListAndroidDataClicked(object? sender, EventArgs e) =>
        await RunInModel(async () =>
        {
            var dir = LintFiles.File("/storage/emulated/0/Android/data");
            Log($"path = {dir.Path}, exists = {dir.Exists()}, isDir = {dir.IsDirectory()}");
            var infos = dir.ListFilesWithAttributes();
            Log($"listFilesWithAttributes 共 {infos.Length} 项(一次调用):");
            foreach (var info in infos.Take(20))
                Log($"  {info.Name,-30} {(info.IsDirectory ? "DIR " : "FILE")} {info.Size,10} bytes  {info.LastModified}");
        });

    private async void OnPrivateRoundTripClicked(object? sender, EventArgs e) =>
        await RunInModel(RunCrudTest);

    /// <summary>
    /// 完整 CRUD 测试:mkdirs / create+write+read / list / rename / delete / deleteRecursively。
    /// NORMAL 与 SHIZUKU 模式均指向 app 自身 /Android/data/&lt;pkg&gt;/files(伪装路径由 LintFiles 自动处理)。
    /// </summary>
    private async Task RunCrudTest()
    {
        var model = LintFileConfiguration.Config.IoModel;
        var baseDir = AndroidApplication.Context.GetExternalFilesDir(null)!.AbsolutePath;
        Log($"=== CRUD 测试 [{model}] 根目录 ===");
        Log($"baseDir = {baseDir}");

        // 1. mkdirs
        var sub = LintFiles.File(PathLogic.JavaResolve(baseDir, "crud-test"));
        Log($"mkdirs = {sub.Mkdirs()}, isDirectory = {sub.IsDirectory()}");

        // 2. create + write + read
        var file = LintFiles.File(PathLogic.JavaResolve(sub.Path, "a.txt"));
        Log($"createNewFile = {file.CreateNewFile()}");
        using (var s = file.OpenOutputStream())
        using (var w = new StreamWriter(s))
            w.Write("crud-" + DateTime.Now.Ticks);
        Log($"length = {file.Length()}");
        using (var s = file.OpenInputStream())
        using (var r = new StreamReader(s))
            Log($"read = {r.ReadToEnd()}");

        // 3. list + 批量属性
        var names = sub.List();
        Log($"list = {string.Join(",", names)}");
        var infos = sub.ListFilesWithAttributes();
        Log($"listFilesWithAttributes = {infos.Length} 项: {string.Join(",", infos.Select(i => i.Name))}");

        // 4. rename
        var renamed = LintFiles.File(PathLogic.JavaResolve(sub.Path, "b.txt"));
        Log($"renameTo = {file.RenameTo(renamed.Path)}, exists(new) = {renamed.Exists()}, exists(old) = {file.Exists()}");

        // 5. delete(空目录语义)
        Log($"delete(file) = {renamed.Delete()}, exists = {renamed.Exists()}");

        // 6. deleteRecursively
        Log($"deleteRecursively(dir) = {sub.DeleteRecursively()}, exists = {sub.Exists()}");
    }

    private async void OnUseDemoClicked(object? sender, EventArgs e)
    {
        if (!LintFileAndroid.IsInitialized) return;
        var file = LintFiles.File("/sdcard/Android/data/com.example.test/files/a.txt");
        file.Use(
            onRequestPermission: type => Log($"use(): 需要权限 {type} —— 请在应用权限设置中授权后重新点击"),
            granted: f => Log($"use(): 权限已就绪,可操作 {f.Path}"));
    }

    /// <summary>
    /// 确保已初始化并处于目标模式,然后执行操作。
    /// </summary>
    private async Task RunInModel(Func<Task> action)
    {
        if (!LintFileAndroid.IsInitialized)
            LintFileAndroid.Init(AndroidApplication.Context, new LintFileConfig { IoModel = CurrentModel });
        if (LintFileConfiguration.Config.IoModel != CurrentModel)
        {
            LintFileAndroid.Destroy();
            LintFileAndroid.Init(AndroidApplication.Context, new LintFileConfig { IoModel = CurrentModel });
            Log($"已切换模式 = {LintFileConfiguration.Config.IoModel}");
        }
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            Log($"异常: {ex.GetType().Name}: {ex.Message}");
            if (ex.InnerException != null) Log($"  原因: {ex.InnerException.Message}");
        }
    }
}
