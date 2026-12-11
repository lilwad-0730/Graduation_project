using UnityEditor;
using UnityEngine;

/// <summary>★1211 驗收用：水下播放中直接撿彩蛋紙、翻下一張。驗收完可以刪掉這個檔。</summary>
public static class EasterEggTester
{
    [MenuItem("Tools/★1211 測試/彩蛋相簿：撿彩蛋紙（水下播放中）")]
    public static void Pick()
    {
        if (!EditorApplication.isPlaying) { Debug.LogWarning("【彩蛋測試】要先按播放"); return; }
        foreach (CollectibleNote n in Object.FindObjectsByType<CollectibleNote>())
            if (EasterEggAlbum.IsEggNote(n)) { n.CollectItem(); Debug.Log("【彩蛋測試】撿了 " + n.name); return; }
        Debug.LogError("【彩蛋測試】場景裡找不到彩蛋紙");
    }

    [MenuItem("Tools/★1211 測試/彩蛋相簿：下一張")]
    public static void Next() { EasterEggAlbum.Next(); }

    // 截圖工具走鏡頭渲染、拍不到 Overlay 畫布：驗收截圖時暫時改成掛在主鏡頭上
    [MenuItem("Tools/★1211 測試/彩蛋相簿：改成鏡頭畫布（截圖用）")]
    public static void ToCameraCanvas()
    {
        GameObject go = GameObject.Find("EasterEggAlbum");
        Canvas c = go != null ? go.GetComponent<Canvas>() : null;
        if (c == null || Camera.main == null) { Debug.LogWarning("【彩蛋測試】相簿沒開"); return; }
        c.renderMode = RenderMode.ScreenSpaceCamera;
        c.worldCamera = Camera.main;
        c.planeDistance = Camera.main.nearClipPlane + 0.05f;
        Debug.Log("【彩蛋測試】相簿改成鏡頭畫布");
    }
}
