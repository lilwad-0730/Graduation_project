using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;

/// <summary>
/// ★1205 網頁版（WebGL）影片修正：主選單背景全黑的原因。
///
/// 問題：Unity 的 WebGL 不支援「影片檔案（VideoClip）」當 VideoPlayer 的來源，只能用網址（URL）播放。
///       主選單的背景影片（UI video source.mp4）是 VideoClip，電腦版正常、網頁版整層黑的（按鈕、UI 都正常）。
/// 做法：場景載入後，如果是 WebGL，把每個「來源是 VideoClip」的 VideoPlayer 改成網址播放，
///       網址指向建置時複製進 StreamingAssets/Videos 的同一支 mp4（複製由 Editor/WebGLVideoStreamingPrep 在建置前後自動處理，
///       專案裡不會多一份 18 MB 的重複檔案）。檔名空格換成底線，避免網址編碼問題。
///       只動 WebGL；電腦版與編輯器完全不受影響。其他讀不到影片的情況只記一筆 log，不會讓遊戲卡住。
///
/// 測試：編輯器裡把 ForceInEditor 設 true（並先把影片複製到 StreamingAssets/Videos）可以模擬網頁版流程。
/// 關掉：WebGLVideoFallback.Enabled = false。
/// </summary>
public static class WebGLVideoFallback
{
    public static bool Enabled = true;
    /// <summary>測試用：編輯器也走網址流程。</summary>
    public static bool ForceInEditor = false;

    private static bool Active
    {
        get { return Enabled && (Application.platform == RuntimePlatform.WebGLPlayer || ForceInEditor); }
    }

    /// <summary>影片檔名在 StreamingAssets/Videos 裡的樣子（空格換底線）。Editor 的複製腳本也用這個，兩邊一定對得上。</summary>
    public static string SafeFileName(string clipName)
    {
        return (clipName ?? "").Replace(' ', '_') + ".mp4";
    }

    private static readonly HashSet<int> Handled = new HashSet<int>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Handled.Clear();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (!Active) return;
        Fix();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!Active) return;
        Fix();
    }

    private static void Fix()
    {
        foreach (VideoPlayer vp in Object.FindObjectsByType<VideoPlayer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (vp == null || vp.source != VideoSource.VideoClip || vp.clip == null) continue;
            if (!Handled.Add(vp.GetInstanceID())) continue;

            string clipName = vp.clip.name;
            string url = Application.streamingAssetsPath + "/Videos/" + SafeFileName(clipName);
            bool wasLooping = vp.isLooping;
            bool wantPlay = vp.playOnAwake || vp.isPlaying;

            vp.Stop();
            vp.source = VideoSource.Url;
            vp.url = url;
            vp.isLooping = wasLooping;
            vp.errorReceived += OnError;
            if (wantPlay && vp.gameObject.activeInHierarchy && vp.enabled) vp.Play();
            Debug.Log("【網頁版影片】" + vp.gameObject.name + "：WebGL 不支援 VideoClip，改用網址播放 " + url);
        }
    }

    private static void OnError(VideoPlayer source, string message)
    {
        Debug.LogWarning("【網頁版影片】" + (source != null ? source.gameObject.name : "?") + " 播放失敗：" + message + "（遊戲照常進行，只是這段背景影片沒有畫面）");
    }
}
