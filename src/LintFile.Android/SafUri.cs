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
/// SAF(Storage Access Framework)璺緞涓?Uri 宸ュ叿,绉绘鑷?Kotlin 鐗?saf.kt銆?/// </summary>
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
    /// 鎻愬彇璺緞鎵€灞炲嵎鏍?濡?/storage/emulated/0銆?storage/XXXX-XXXX銆?    /// </summary>
    public static string? VolumeRoot(string path)
    {
        var pure = PathLogic.StripHiddenChar(path);
        if (!pure.StartsWith("/storage/", StringComparison.Ordinal)) return null;
        var idx = pure.IndexOf('/', "/storage/".Length);
        return idx < 0 ? pure : pure.Substring(0, idx);
    }

    /// <summary>
    /// 璁＄畻 SAF 鎺堟潈鏍?鏍?鐨勭粷瀵硅矾寰?
    /// 浼樺厛瀹氫綅鍒?/Android/data/&lt;鍖呭悕&gt;,鍏舵 /Android,鏈€鍚庡嵎鏍广€?    /// </summary>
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
            var end = pure.IndexOf('/', androidIdx + "/Android".Length);
            return end < 0 ? pure : pure.Substring(0, end);
        }
        return root;
    }

    /// <summary>
    /// 璺緞鐩稿鎺堟潈鏍圭殑鍓╀綑閮ㄥ垎銆?    /// </summary>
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
    /// 缁濆璺緞鏄犲皠涓?DocumentsProvider 鐨?document id,
    /// 涓诲嵎浣跨敤 primary: 鍓嶇紑,SD 鍗＄瓑浣跨敤鍗?id 鍓嶇紑銆?    /// </summary>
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
    /// 鎺堟潈鏍瑰搴旂殑 tree+document 澶嶅悎 URI,鐢ㄤ簬 SAF 鎺堟潈閫夋嫨鍣ㄧ殑鍒濆瀹氫綅銆?    /// </summary>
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
    /// 鏋勯€犺闂寚瀹氳矾寰勬墍闇€鐨?tree+document 澶嶅悎 URI銆?    /// tree 娈典娇鐢ㄦ巿鏉冩牴,document 娈典娇鐢ㄥ畬鏁寸洰鏍囪矾寰勩€?    /// </summary>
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
    /// 鍒ゆ柇褰撳墠 uri 鏄惁宸茶鎸佷箙鍖栨巿鏉冭鐩栥€?    /// 閫氳繃姣旇緝 document id 鍓嶇紑鍒ゆ柇,鐩爣灞炰簬浠讳竴宸叉巿鏉冩爲鍗宠涓哄凡鎺堟潈銆?    /// </summary>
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
            if (mineDoc.StartsWith(theirDoc, StringComparison.Ordinal)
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
    /// 灏?document uri 鎴?tree uri 瑙ｆ瀽涓虹粷瀵硅矾寰?鏀寔 primary 涓?SD 鍗″嵎銆?    /// </summary>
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

