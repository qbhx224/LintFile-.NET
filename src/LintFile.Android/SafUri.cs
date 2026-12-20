// Modified from io.github.lumkit.io (LintFile, LGPL v2.1), original author: lumkit.
// Modified by qbhx224 on 2026-08-06. See NOTICE.md.

using Android.App;
using Android.Content;
using Android.OS;
using Android.Provider;
using Uri = Android.Net.Uri;
using AndroidEnvironment = Android.OS.Environment;

namespace LintFile.IO.Android;

/// <summary>
/// SAF(Storage Access Framework)路径与 Uri 工具,移植自 Kotlin 版 saf.kt。
/// </summary>
public static class SafUri
{
    public static string AndroidPath =>
        System.IO.Path.Combine(AndroidEnvironment.ExternalStorageDirectory?.AbsolutePath ?? "/storage/emulated/0", "Android");

    public static string VolumeRootPath =>
        (AndroidEnvironment.ExternalStorageDirectory?.AbsolutePath ?? "/storage/emulated/0") + "/";

    public static void CheckPath(string path)
    {
        if (!PathLogic.StripHiddenChar(path).StartsWith(AndroidPath, StringComparison.Ordinal))
            throw new InvalidOperationException($"Invalid path! Please ensure the path is under {AndroidPath}.");
    }

    /// <summary>
    /// 提取路径所属卷根,如 /storage/emulated/0、/storage/XXXX-XXXX。
    /// </summary>
    public static string? VolumeRoot(string path)
    {
        var pure = PathLogic.StripHiddenChar(path);
        if (!pure.StartsWith("/storage/", StringComparison.Ordinal)) return null;
        var idx = pure.IndexOf('/', "/storage/".Length);
        return idx < 0 ? pure : pure.Substring(0, idx);
    }

    /// <summary>
    /// 计算 SAF 授权根(树)的绝对路径:
    /// 优先定位到 /Android/data/&lt;包名&gt;,其次 /Android,最后卷根。
    /// </summary>
    public static string AuthorityRootPath(string path)
    {
        var pure = PathLogic.StripHiddenChar(path);
        var root = VolumeRoot(pure);
        if (root == null) return pure;
        var packageName = LintFileAndroid.Context?.PackageName ?? string.Empty;
        var marker = $"/Android/data/{packageName}";
        var markerIdx = pure.IndexOf(marker, StringComparison.Ordinal);
        if (markerIdx >= 0) return pure.Substring(0, markerIdx + marker.Length);
        var androidIdx = pure.IndexOf("/Android", StringComparison.Ordinal);
        if (androidIdx >= 0)
        {
            var afterMarker = androidIdx + "/Android".Length;
            if (afterMarker < pure.Length && pure[afterMarker] != '/') return root;
            var end = pure.IndexOf('/', androidIdx + "/Android".Length);
            return end < 0 ? pure : pure.Substring(0, end);
        }
        return root;
    }

    /// <summary>
    /// 路径相对授权根的剩余部分。
    /// </summary>
    public static string PrimaryChildPath(string path)
    {
        var pure = PathLogic.StripHiddenChar(path);
        var root = AuthorityRootPath(pure);
        return pure switch
        {
            _ when pure == root => string.Empty,
            _ when pure.StartsWith(root + "/", StringComparison.Ordinal) => pure.Substring(root.Length),
            _ => pure
        };
    }

    /// <summary>
    /// 绝对路径映射为 DocumentsProvider 的 document id,
    /// 主卷使用 primary: 前缀,SD 卡等使用卷 id 前缀。
    /// </summary>
    public static string FolderId(string path, bool hide = true)
    {
        var pure = PathLogic.StripHiddenChar(path);
        var root = VolumeRoot(pure)
            ?? throw new InvalidOperationException("Invalid path! Please ensure the path is under /storage.");
        var relative = pure.Substring(root.Length).TrimStart('/');
        var prefix = root == AndroidEnvironment.ExternalStorageDirectory?.AbsolutePath
            ? "primary"
            : root.Substring(root.LastIndexOf('/') + 1);
        var child = hide
            ? LintFileConfiguration.PathPolicy.Normalize(relative)
            : PathLogic.StripHiddenChar(relative);
        return prefix + ":" + child;
    }

    public static Uri Uri(string path, bool hide = true) =>
        new global::Android.Net.Uri.Builder()
            .Scheme("content")
            .Authority("com.android.externalstorage.documents")
            .AppendPath("tree")
            .AppendPath(FolderId(path, hide))
            .Build();

    public static Uri DocumentUri(string path, bool hide = true) =>
        new global::Android.Net.Uri.Builder()
            .Scheme("content")
            .Authority("com.android.externalstorage.documents")
            .AppendPath("tree")
            .AppendPath(FolderId(path, hide))
            .AppendPath("document")
            .AppendPath(FolderId(path, hide))
            .Build();

    /// <summary>
    /// 授权根对应的 tree+document 复合 URI,用于 SAF 授权选择器的初始定位。
    /// </summary>
    public static Uri DocumentUriForPermissions(string path, bool hide = true)
    {
        var rootPath = AuthorityRootPath(path);
        var id = FolderId(rootPath, hide);
        return new global::Android.Net.Uri.Builder()
            .Scheme("content")
            .Authority("com.android.externalstorage.documents")
            .AppendPath("tree")
            .AppendPath(id)
            .AppendPath("document")
            .AppendPath(id)
            .Build();
    }

    /// <summary>
    /// 构造访问指定路径所需的 tree+document 复合 URI。
    /// tree 段使用授权根,document 段使用完整目标路径。
    /// </summary>
    public static Uri DocumentReallyUri(string path, bool hide = false)
    {
        var treeDocId = FolderId(AuthorityRootPath(path), hide: false);
        var docId = FolderId(path, hide);
        return new global::Android.Net.Uri.Builder()
            .Scheme("content")
            .Authority("com.android.externalstorage.documents")
            .AppendPath("tree")
            .AppendPath(treeDocId)
            .AppendPath("document")
            .AppendPath(docId)
            .Build();
    }

    public static Uri DocumentFileUri(string path, bool tree = true, bool hide = true) =>
        DocumentsContract.BuildTreeDocumentUri("com.android.externalstorage.documents", FolderId(path, hide));

    public static void RequestAccessPermission(Activity activity, int requestCode, string path)
    {
        var intent = new Intent(Intent.ActionOpenDocumentTree);
        intent.SetFlags(
            ActivityFlags.GrantReadUriPermission
            | ActivityFlags.GrantWriteUriPermission
            | ActivityFlags.GrantPersistableUriPermission
            | ActivityFlags.GrantPrefixUriPermission);
        intent.PutExtra("android.provider.extra.INITIAL_URI", DocumentUriForPermissions(path));
        intent.PutExtra("pn", LintFileAndroid.Context?.PackageName);
        activity.StartActivityForResult(intent, requestCode);
    }

    public static void TakePersistableUriPermission(
        Activity activity, int yourCode, int requestCode, Result resultCode, Intent? data)
    {
        if (resultCode == Result.Ok && yourCode == requestCode && data?.Data != null)
        {
            var uri = data.Data!;
            var flags = data.Flags
                & (ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
            activity.ContentResolver!.TakePersistableUriPermission(uri, flags);
            LintFileAndroid.SafTreeUri = uri;
            LintFileAndroid.UseSaf = true;
        }
    }

    /// <summary>
    /// 判断当前 uri 是否已被持久化授权覆盖。
    /// 通过比较 document id 前缀判断,目标属于任一已授权树即视为已授权。
    /// </summary>
    public static bool IsInPersistedUriPermissions(Uri uri)
    {
        var context = LintFileAndroid.Context;
        if (context == null) return false;
        var mine = uri.ToString()!.Replace("%E2%80%8D", "", StringComparison.Ordinal);
        var mineDoc = LastDocSegment(mine);
        var permissions = context.ContentResolver?.PersistedUriPermissions;
        if (permissions == null) return false;
        foreach (var perm in permissions)
        {
            var theirs = perm.Uri.ToString()!.Replace("%E2%80%8D", "", StringComparison.Ordinal);
            var theirDoc = LastDocSegment(theirs);
            if ((mineDoc == theirDoc
                 || mineDoc.StartsWith(theirDoc + "%2F", StringComparison.Ordinal)
                 || mineDoc.StartsWith(theirDoc + "/", StringComparison.Ordinal))
                && (perm.IsReadPermission || perm.IsWritePermission))
                return true;
        }
        return false;
    }

    private static string LastDocSegment(string uri)
    {
        var docIdx = uri.LastIndexOf("/document/", StringComparison.Ordinal);
        if (docIdx >= 0) return uri.Substring(docIdx + "/document/".Length);
        var treeIdx = uri.LastIndexOf("/tree/", StringComparison.Ordinal);
        return treeIdx >= 0 ? uri.Substring(treeIdx + "/tree/".Length) : uri;
    }

    /// <summary>
    /// 将 document uri 或 tree uri 解析为绝对路径,支持 primary 与 SD 卡卷。
    /// </summary>
    public static string AbsolutePath(Uri uri)
    {
        var decoded = global::Android.Net.Uri.Decode(uri.ToString()!)!;
        var docId = LastDocSegment(decoded);
        var colon = docId.IndexOf(':');
        if (colon <= 0) return decoded;
        var volumeId = docId.Substring(0, colon);
        var relative = docId.Substring(colon + 1);
        var externalRoot = AndroidEnvironment.ExternalStorageDirectory?.AbsolutePath ?? "/storage/emulated/0";
        var root = volumeId == "primary"
            ? externalRoot
            : System.IO.Path.Combine(
                System.IO.Path.GetDirectoryName(externalRoot) ?? "/storage", volumeId);
        return System.IO.Path.Combine(root, relative);
    }
}
