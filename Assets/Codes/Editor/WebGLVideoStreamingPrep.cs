#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Video;

/// <summary>
/// ★1205 網頁版建置時，把場景用到的影片（VideoClip）複製一份到 StreamingAssets/Videos，建置完再刪掉。
/// 配合 WebGLVideoFallback（執行時改用網址播放），解決網頁版主選單背景全黑（WebGL 不支援 VideoClip）。
///
///   ・只在建置目標是 WebGL 時動作；電腦版建置完全不碰。
///   ・只複製「建置清單裡的場景」直接用到的影片，目前就是主選單那支 UI video source.mp4（約 18 MB）。
///   ・只複製 .mp4（瀏覽器能播的 H.264）；其他格式略過並印警告。
///   ・複製出來的檔案記在 Library/WebGLVideoPrep.txt，建置結束就刪掉（連同 .meta、空資料夾），專案不會多一份重複檔案。
///   ・萬一建置中途失敗沒清到，下一次編輯器重新載入腳本時會自動清掉殘留。
/// </summary>
public class WebGLVideoStreamingPrep : IPreprocessBuildWithReport, IPostprocessBuildWithReport
{
    public int callbackOrder { get { return 0; } }

    private const string ListFile = "Library/WebGLVideoPrep.txt";
    private const string VideosDir = "Assets/StreamingAssets/Videos";

    public void OnPreprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.WebGL) return;
        Cleanup();   // 先清上次的殘留

        var clips = new HashSet<string>();
        foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
        {
            if (!s.enabled) continue;
            foreach (string dep in AssetDatabase.GetDependencies(s.path, true))
                if (AssetDatabase.GetMainAssetTypeAtPath(dep) == typeof(VideoClip)) clips.Add(dep);
        }

        var created = new List<string>();
        bool createdDir = !Directory.Exists("Assets/StreamingAssets");
        foreach (string src in clips)
        {
            if (!src.ToLower().EndsWith(".mp4"))
            {
                Debug.LogWarning("【網頁版影片】" + src + " 不是 mp4，網頁版可能播不出來（請轉成 H.264 mp4）");
                continue;
            }
            string name = WebGLVideoFallback.SafeFileName(Path.GetFileNameWithoutExtension(src));
            string dst = VideosDir + "/" + name;
            Directory.CreateDirectory(VideosDir);
            if (File.Exists(dst)) continue;   // 已經有就不動（也不記，建置完不刪）
            File.Copy(src, dst);
            created.Add(dst);
            Debug.Log("【網頁版影片】複製 " + src + " → " + dst + "（建置完會刪掉）");
        }
        if (created.Count > 0)
        {
            if (createdDir) created.Insert(0, "#dir");
            File.WriteAllLines(ListFile, created.ToArray());
            AssetDatabase.Refresh();
        }
    }

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.WebGL) return;
        Cleanup();
    }

    [InitializeOnLoadMethod]
    private static void CleanLeftover()
    {
        if (!BuildPipeline.isBuildingPlayer) EditorApplication.delayCall += Cleanup;
    }

    private static void Cleanup()
    {
        if (!File.Exists(ListFile)) return;
        bool removeDir = false;
        foreach (string line in File.ReadAllLines(ListFile))
        {
            if (line == "#dir") { removeDir = true; continue; }
            if (string.IsNullOrEmpty(line)) continue;
            AssetDatabase.DeleteAsset(line);
        }
        if (Directory.Exists(VideosDir) && Directory.GetFileSystemEntries(VideosDir).Length == 0) AssetDatabase.DeleteAsset(VideosDir);
        if (removeDir && Directory.Exists("Assets/StreamingAssets") && Directory.GetFileSystemEntries("Assets/StreamingAssets").Length == 0)
            AssetDatabase.DeleteAsset("Assets/StreamingAssets");
        File.Delete(ListFile);
        AssetDatabase.Refresh();
    }
}
#endif
