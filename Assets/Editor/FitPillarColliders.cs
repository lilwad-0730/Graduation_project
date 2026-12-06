using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// ★1206 把荒原岩柱（掛 WindShelter 的物件）的碰撞箱改成貼著圖片輪廓的「分段方塊」。
/// 圖片從上到下切成 slices 段，每段用那幾列不透明像素的左右邊界（取中位數，避開零星突出的碎石）做一個 BoxCollider。
/// 最上面一段的頂＝圖片最上緣的不透明像素，站上去腳就踩在看得到的石頭上。
/// 選單：Tools/Desert/Fit Pillar Colliders
/// </summary>
public static class FitPillarColliders
{
    const int Slices = 5;
    const byte AlphaCut = 128;

    [MenuItem("Tools/Desert/Fit Pillar Colliders")]
    public static void Run()
    {
        var log = new System.Text.StringBuilder();
        int done = 0;
        foreach (WindShelter ws in Object.FindObjectsByType<WindShelter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            SpriteRenderer sr = ws.GetComponent<SpriteRenderer>();
            if (sr == null || sr.sprite == null) { log.AppendLine($"跳過 {ws.name}：沒有 SpriteRenderer"); continue; }
            List<Rect> boxes = ComputeBoxes(sr.sprite, out string err);
            if (boxes == null) { log.AppendLine($"跳過 {ws.name}：{err}"); continue; }
            boxes = TrunkAndTop(boxes);

            GameObject go = ws.gameObject;
            BoxCollider[] old = go.GetComponents<BoxCollider>();
            float zSize = old.Length > 0 ? old[0].size.z : 0.2f;
            PhysicsMaterial mat = null;   // ★1206 原本就沒設；別沿用 old[0].sharedMaterial（編輯器讀過 collider.material 會變成內嵌的複製品）

            for (int i = 0; i < boxes.Count; i++)
            {
                BoxCollider bc = i < old.Length ? old[i] : Undo.AddComponent<BoxCollider>(go);
                Undo.RecordObject(bc, "Fit pillar collider");
                Rect r = boxes[i];
                float cx = r.center.x * (sr.flipX ? -1f : 1f);
                float cy = r.center.y * (sr.flipY ? -1f : 1f);
                bc.center = new Vector3(cx, cy, 0f);
                bc.size = new Vector3(r.width, r.height, zSize);
                bc.isTrigger = false;
                bc.sharedMaterial = mat;
                bc.enabled = true;
            }
            for (int i = boxes.Count; i < old.Length; i++) Undo.DestroyObjectImmediate(old[i]);

            log.AppendLine($"{ws.name} ({sr.sprite.name}, flipX={sr.flipX})：{old.Length} 個 → {boxes.Count} 個碰撞箱");
            done++;
        }
        EditorSceneManager.MarkAllScenesDirty();
        Debug.Log($"🪨【岩柱碰撞箱】完成 {done} 根\n{log}");
    }

    /// <summary>回傳每段方塊（sprite 本地座標，單位＝公尺，未翻轉）。</summary>
    static List<Rect> ComputeBoxes(Sprite sp, out string err) => ComputeBoxes(sp, Slices, out err);

    /// <summary>
    /// ★1206b 分段方塊會在側邊留下一階一階的小平台，主角的碰撞框比身體寬很多（約 2 m），
    /// 框邊搭到小平台就站得住，畫面上像飄在石柱旁邊。改成兩塊：
    ///   主幹＝底部到柱頂那段下緣，寬度取下面幾段裡「共同重疊」的部分（最窄處），側面一條直線、沒有平台；
    ///   柱頂＝最上面一段原樣（站上去腳踩在看得到的石頭上）。
    /// 輸入 boxes 由下往上排。
    /// </summary>
    static List<Rect> TrunkAndTop(List<Rect> boxes)
    {
        if (boxes == null || boxes.Count < 2) return boxes;
        Rect top = boxes[boxes.Count - 1];
        float xmin = float.NegativeInfinity, xmax = float.PositiveInfinity;
        for (int i = 0; i < boxes.Count - 1; i++) { xmin = Mathf.Max(xmin, boxes[i].xMin); xmax = Mathf.Min(xmax, boxes[i].xMax); }
        // 下面幾段左右完全沒有重疊（歪得很厲害）時，退回用柱頂那段的左右
        if (xmax - xmin < top.width * 0.4f) { xmin = top.xMin; xmax = top.xMax; }
        // 主幹不比柱頂寬：柱頂下緣兩側不會多出一階踩得到的小平台
        float cxmin = Mathf.Max(xmin, top.xMin), cxmax = Mathf.Min(xmax, top.xMax);
        if (cxmax - cxmin >= top.width * 0.4f) { xmin = cxmin; xmax = cxmax; }
        Rect trunk = Rect.MinMaxRect(xmin, boxes[0].yMin, xmax, top.yMin);
        return new List<Rect> { trunk, top };
    }

    /// <summary>★1206 可指定切幾段，給 BuildRockPillar3D 量輪廓用（原本固定 5 段的版本照舊）。</summary>
    internal static List<Rect> ComputeBoxes(Sprite sp, int slices, out string err)
    {
        err = null;
        string path = AssetDatabase.GetAssetPath(sp.texture);
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) { err = "找不到圖檔"; return null; }
        var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!src.LoadImage(File.ReadAllBytes(path))) { err = "讀不了圖檔"; return null; }

        // sprite.rect 是匯入後貼圖的像素座標；原圖可能比匯入的大（maxSize 縮小過）
        float s = (float)src.width / sp.texture.width;
        Rect rect = sp.rect;
        int x0 = Mathf.RoundToInt(rect.x * s), y0 = Mathf.RoundToInt(rect.y * s);
        int w = Mathf.RoundToInt(rect.width * s), h = Mathf.RoundToInt(rect.height * s);
        Color32[] px = src.GetPixels32();
        int W = src.width;
        Object.DestroyImmediate(src);

        // 每一列（由下往上）的不透明左右邊界
        int[] left = new int[h], right = new int[h];
        int bottom = -1, top = -1;
        for (int y = 0; y < h; y++)
        {
            left[y] = -1; right[y] = -1;
            int row = (y0 + y) * W + x0;
            for (int x = 0; x < w; x++)
            {
                if (px[row + x].a < AlphaCut) continue;
                if (left[y] < 0) left[y] = x;
                right[y] = x;
            }
            if (left[y] >= 0) { if (bottom < 0) bottom = y; top = y; }
        }
        if (bottom < 0) { err = "圖片全透明"; return null; }

        float ppu = sp.pixelsPerUnit * s;          // 原圖像素 → 公尺
        Vector2 pivot = sp.pivot * s;              // 原圖像素（相對 rect 左下）
        var boxes = new List<Rect>();
        int span = top - bottom + 1;
        for (int k = 0; k < slices; k++)
        {
            int a = bottom + span * k / slices;
            int b = bottom + span * (k + 1) / slices - 1;
            var ls = new List<int>(); var rs = new List<int>();
            for (int y = a; y <= b; y++) if (left[y] >= 0) { ls.Add(left[y]); rs.Add(right[y]); }
            if (ls.Count == 0) continue;
            ls.Sort(); rs.Sort();
            int L = ls[ls.Count / 2], R = rs[rs.Count / 2] + 1;
            float xmin = (L - pivot.x) / ppu, xmax = (R - pivot.x) / ppu;
            float ymin = (a - pivot.y) / ppu, ymax = (b + 1 - pivot.y) / ppu;
            boxes.Add(Rect.MinMaxRect(xmin, ymin, xmax, ymax));
        }
        return boxes;
    }
}
