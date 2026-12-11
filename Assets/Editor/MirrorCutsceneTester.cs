using UnityEditor;
using UnityEngine;

/// <summary>
/// ★1211 驗收用：播放中把主角放到鏡牆前、直接開始鏡牆演出（不用從頭玩到這裡）。驗收完可以刪掉這個檔。
/// </summary>
public static class MirrorCutsceneTester
{
    static float _startOffset = -0.6f;

    [MenuItem("Tools/★1211 測試/鏡牆演出（從怪物觸發區開始，播放中才有用）")]
    public static void RunFromMonsterZone()
    {
        _startOffset = -1.9f;   // 觸發區在 x≈-46.9，鏡牆演出觸發點在 -45.04：先踩過怪物觸發區，跟實際玩的順序一樣
        Run();
        _startOffset = -0.6f;
    }

    [MenuItem("Tools/★1211 測試/鏡牆演出（播放中才有用）")]
    public static void Run()
    {
        if (!EditorApplication.isPlaying) { Debug.LogWarning("【鏡牆測試】要先按播放"); return; }
        PlayerMovement pm = Object.FindFirstObjectByType<PlayerMovement>();
        MirrorWallAbsorbCutscene cut = Object.FindFirstObjectByType<MirrorWallAbsorbCutscene>();
        if (pm == null || cut == null) { Debug.LogError("【鏡牆測試】找不到主角或鏡牆演出"); return; }
        Collider pc = pm.GetComponent<Collider>();
        float feetOff = pc != null ? pm.transform.position.y - pc.bounds.min.y : 1.5f;
        float x = cut.transform.position.x + _startOffset;
        float floor = float.NegativeInfinity;
        foreach (RaycastHit h in Physics.RaycastAll(new Vector3(x, -30f, 0f), Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore))
            if (!h.collider.transform.IsChildOf(pm.transform)) floor = Mathf.Max(floor, h.point.y);   // 最高的那個才是她腳下
        if (float.IsNegativeInfinity(floor)) floor = -39.3f;
        pm.WarpTo(new Vector3(x, floor + feetOff + 0.02f, pm.transform.position.z));
        cut.StartCutscene();
        Debug.Log($"【鏡牆測試】主角放在 x={x:F2} 地板 {floor:F2}，演出開始");
    }

    static float _pauseAtWeight = -1f;
    static float _pauseAtX = float.NaN;

    [MenuItem("Tools/★1211 測試/手完全貼上鏡子時暫停")]
    public static void PauseOnTouch() { _pauseAtWeight = 0.97f; Hook(); }

    [MenuItem("Tools/★1211 測試/手剛碰到鏡子時暫停")]
    public static void PauseOnFirstTouch() { _pauseAtWeight = 0.15f; Hook(); }

    [MenuItem("Tools/★1211 測試/走到一半時暫停")]
    public static void PauseMidWalk()
    {
        MirrorWallAbsorbCutscene cut = Object.FindFirstObjectByType<MirrorWallAbsorbCutscene>();
        _pauseAtX = cut != null ? cut.transform.position.x + 0.9f : float.NaN;
        Hook();
    }

    static bool _pauseOnShatter, _sawReflection;
    static float _shatterExtraDelay;

    [MenuItem("Tools/★1211 測試/鏡子碎的瞬間暫停")]
    public static void PauseOnShatter() { _pauseOnShatter = true; _sawReflection = false; _shatterExtraDelay = 0f; Hook(); }

    [MenuItem("Tools/★1211 測試/鏡子碎後 0.4 秒暫停")]
    public static void PauseAfterShatter() { _pauseOnShatter = true; _sawReflection = false; _shatterExtraDelay = 0.4f; Hook(); }

    static void Hook() { EditorApplication.update -= Watch; EditorApplication.update += Watch; }

    static void Watch()
    {
        if (!EditorApplication.isPlaying) { EditorApplication.update -= Watch; return; }
        if (_pauseOnShatter)
        {
            bool has = GameObject.Find("★1211_鏡中倒影") != null;
            if (has) _sawReflection = true;
            else if (_sawReflection)
            {
                if (_shatterExtraDelay > 0f) { _shatterExtraDelay -= Time.unscaledDeltaTime * Mathf.Max(0.01f, Time.timeScale); }
                else
                {
                    Time.timeScale = 0f; _pauseOnShatter = false;
                    Debug.Log("【鏡牆測試】鏡子碎了，已暫停");
                }
            }
        }
        if (_pauseAtWeight > 0f)
        {
            MirrorTouchIK ik = Object.FindFirstObjectByType<MirrorTouchIK>();
            if (ik != null && ik.AppliedWeight >= _pauseAtWeight)
            {
                Time.timeScale = 0f; _pauseAtWeight = -1f;
                Debug.Log("【鏡牆測試】手貼上鏡子（權重 " + ik.AppliedWeight.ToString("F2") + "），已暫停");
            }
        }
        if (!float.IsNaN(_pauseAtX))
        {
            PlayerMovement pm = Object.FindFirstObjectByType<PlayerMovement>();
            if (pm != null && pm.transform.position.x >= _pauseAtX)
            {
                Time.timeScale = 0f; _pauseAtX = float.NaN;
                Debug.Log("【鏡牆測試】走到 x=" + pm.transform.position.x.ToString("F2") + "，已暫停");
            }
        }
    }

    [MenuItem("Tools/★1211 測試/時間 x3")]
    public static void Fast() { Time.timeScale = 3f; }

    [MenuItem("Tools/★1211 測試/時間 x1")]
    public static void Normal() { Time.timeScale = 1f; }

    [MenuItem("Tools/★1211 測試/時間 x0.2")]
    public static void Slow() { Time.timeScale = 0.2f; }

    [MenuItem("Tools/★1211 測試/暫停時間")]
    public static void Freeze() { Time.timeScale = 0f; }
}
