using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// ★1205 展示模式（給發表會／展場用：展示的時候沒辦法讓人整個遊戲玩完，所以要能跳關、能無敵）。
///
/// 跟 TesterMode（測試檔）的差別：TesterMode 是「組員測試」，會連錄影、截圖、一堆 log 都開；
/// 展示模式只開「跳關、無敵、F2～F10 傳送快捷鍵」，不開錄影（不然展示時按到 R 就開始錄影塞滿硬碟）。
///
/// 平常完全看不到、也不會有任何快捷鍵。解鎖方式（任一種）：
///   1. 打開遊戲中的齒輪設定面板，用鍵盤打 demo 四個字母（3 秒內打完）。
///   2. 網頁版：網址後面加 ?demo=1，一進去就是展示模式。
///   3. 遊戲旁邊的測試檔（WoNiTa_TESTER.txt）裡寫一行 demo=1。
/// 解鎖後：
///   ・畫面左下角有一行小字「展示模式已開啟」，操作的人一眼知道現在是開著的。
///   ・齒輪設定面板打開時，右邊會多一個「展示選單」：跳關（棉花堡／廢墟／荒原／水下／玻璃館／結局漫畫）、無敵開關、關閉展示模式。
///   ・F2～F10 傳送快捷鍵、F3／Ctrl+G 無敵可以用（原本只有測試模式才有）。
///   ・展示期間「不寫存檔」（ProgressSave 關掉），跳關不會污染玩家的存檔；關閉展示模式就還原。
/// 只有這次執行有效：關掉遊戲再開就自動鎖回去（網址／測試檔解鎖的除外，那是每次都會開）。
///
/// 全部是執行時用程式長出來的畫面，不改隊友的設定 prefab、不改任何場景。
/// </summary>
public static class DemoMode
{
    public const string UnlockWord = "demo";

    public static bool Unlocked { get; private set; }
    private static bool _savedProgressEnabled = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { Unlocked = false; _savedProgressEnabled = true; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (UnityEngine.Object.FindFirstObjectByType<DemoModeHost>() != null) return;
        GameObject go = new GameObject("★1205_DemoModeHost");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<DemoModeHost>();

        string url = null;
        try { url = Application.absoluteURL; } catch { }
        if (!string.IsNullOrEmpty(url) && (url.Contains("demo=1") || url.Contains("demo=true"))) Unlock("網址 ?demo=1");
        else if (TesterMode.Option("demo") == "1") Unlock("測試檔 demo=1");
    }

    public static void Unlock(string how)
    {
        if (Unlocked) return;
        Unlocked = true;
        _savedProgressEnabled = ProgressSave.Enabled;
        ProgressSave.Enabled = false;   // 展示跳關不要寫進玩家存檔
        TesterKeys.EnsureInstalled();   // F2～F10 傳送快捷鍵
        Debug.LogWarning("【展示模式】已開啟（" + how + "）：可跳關、無敵、F2～F10 快捷鍵；展示期間不寫存檔。");
    }

    private static int _gearClicks;
    private static float _lastGearClick = -99f;

    /// <summary>★1205 右上角齒輪連點 5 下（每下間隔 1.5 秒內）＝開／關展示模式，跟在設定面板打 demo 一樣。</summary>
    public static void GearClicked()
    {
        float now = Time.unscaledTime;
        _gearClicks = (now - _lastGearClick <= 1.5f) ? _gearClicks + 1 : 1;
        _lastGearClick = now;
        if (_gearClicks < 5) return;
        _gearClicks = 0;
        if (Unlocked) Lock(); else Unlock("連點齒輪五下");
    }

    public static void Lock()
    {
        if (!Unlocked) return;
        Unlocked = false;
        ProgressSave.Enabled = _savedProgressEnabled;
        PlayerPetrification.IsGodMode = false;
        StoryProgress.ReloadFromStore();   // 展示期間繪本進度只改了記憶體，這裡還原成玩家真正的進度
        Debug.LogWarning("【展示模式】已關閉，存檔與無敵還原。");
    }
}

/// <summary>展示模式的常駐小物件：偵測解鎖、畫左下角提示、設定面板打開時畫展示選單。</summary>
public class DemoModeHost : MonoBehaviour
{
    private struct Level { public string label, scene; }
    private static readonly Level[] Levels =
    {
        new Level { label = "棉花堡", scene = "CottonCastle" },
        new Level { label = "廢墟", scene = "Ruined" },
        new Level { label = "荒原", scene = "desert" },
        new Level { label = "水下", scene = "underwater" },
        new Level { label = "玻璃館", scene = "dark glasses" },
    };

    private GameObject _setting;          // 遊戲中的齒輪設定面板（SETTING）
    private float _nextFind;
    private string _typed = "";
    private float _lastTypeTime;

    private GameObject _uiRoot, _panel, _badge;
    private TMP_Text _godLabel;
    private TMP_FontAsset _font;

    public bool SettingsOpen { get { return _setting != null && _setting.activeInHierarchy; } }

    private void Update()
    {
        if (_setting == null && Time.unscaledTime >= _nextFind)
        {
            _nextFind = Time.unscaledTime + 0.5f;
            FindSetting();
        }

        bool open = SettingsOpen;

        // 設定面板開著：偵測鍵盤打 demo（沒開＝打開、已開＝關掉）
        if (open)
        {
            string s = Input.inputString;
            if (!string.IsNullOrEmpty(s))
            {
                if (Time.unscaledTime - _lastTypeTime > 3f) _typed = "";
                _lastTypeTime = Time.unscaledTime;
                _typed += s.ToLowerInvariant();
                if (_typed.Length > 16) _typed = _typed.Substring(_typed.Length - 16);
                if (_typed.EndsWith(DemoMode.UnlockWord))
                {
                    _typed = "";
                    if (DemoMode.Unlocked) DemoMode.Lock();   // 再打一次 demo＝關掉
                    else DemoMode.Unlock("設定面板打 demo");
                }
            }
        }
        else if (!open) _typed = "";

        if (DemoMode.Unlocked)
        {
            if (_uiRoot == null) BuildUi();
            if (_badge != null && !_badge.activeSelf) _badge.SetActive(true);
            bool show = open;
            if (_panel != null && _panel.activeSelf != show) _panel.SetActive(show);
            if (show && _godLabel != null) _godLabel.text = "無敵：" + (PlayerPetrification.IsGodMode ? "開" : "關");
        }
        else if (_uiRoot != null)
        {
            if (_badge != null && _badge.activeSelf) _badge.SetActive(false);
            if (_panel != null && _panel.activeSelf) _panel.SetActive(false);
        }
    }

    private void FindSetting()
    {
        foreach (PauseGameWhileActive p in FindObjectsByType<PauseGameWhileActive>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (p == null) continue;
            if (p.gameObject.name == "SETTING") { _setting = p.gameObject; return; }
        }
    }

    // ── 畫面 ──────────────────────────────────────────────

    private TMP_FontAsset PickFont()
    {
        TMP_FontAsset best = null;
        foreach (TMP_FontAsset f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
        {
            if (f == null) continue;
            if (f.name.Contains("GenSen")) return f;
            if (best == null && (f.name.Contains("Msjh") || f.name.Contains("WenKai") || f.name.Contains("GenWan"))) best = f;
        }
        return best != null ? best : TMP_Settings.defaultFontAsset;
    }

    private void BuildUi()
    {
        _font = PickFont();

        _uiRoot = new GameObject("★展示模式UI");
        _uiRoot.transform.SetParent(transform, false);
        Canvas canvas = _uiRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32767;   // 設定面板的畫面上限也是這個，後建的蓋在上面
        CanvasScaler cs = _uiRoot.AddComponent<CanvasScaler>();
        cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        cs.referenceResolution = new Vector2(1920, 1080);
        cs.matchWidthOrHeight = 0.5f;
        _uiRoot.AddComponent<GraphicRaycaster>();

        if (FindFirstObjectByType<EventSystem>() == null)
        {
            GameObject es = new GameObject("★展示模式EventSystem");
            es.transform.SetParent(transform, false);
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        // 左下角小提示
        _badge = new GameObject("badge");
        _badge.transform.SetParent(_uiRoot.transform, false);
        TMP_Text bt = _badge.AddComponent<TextMeshProUGUI>();
        bt.font = _font; bt.fontSize = 24; bt.color = new Color(1f, 0.85f, 0.4f, 0.75f);
        bt.alignment = TextAlignmentOptions.BottomLeft; bt.raycastTarget = false;
        bt.text = "DEMO　展示模式已開啟";
        RectTransform br = bt.rectTransform;
        br.anchorMin = br.anchorMax = new Vector2(0f, 0f); br.pivot = new Vector2(0f, 0f);
        br.anchoredPosition = new Vector2(18f, 14f); br.sizeDelta = new Vector2(520f, 40f);

        // 右邊展示選單（設定面板打開時才顯示）
        _panel = new GameObject("panel");
        _panel.transform.SetParent(_uiRoot.transform, false);
        Image bg = _panel.AddComponent<Image>();
        bg.color = new Color(0.08f, 0.07f, 0.12f, 0.92f);
        RectTransform pr = bg.rectTransform;
        pr.anchorMin = pr.anchorMax = new Vector2(1f, 0.5f); pr.pivot = new Vector2(1f, 0.5f);
        float rowH = 58f, gap = 8f;
        int rows = Levels.Length + 1 /*結局*/ + 1 /*無敵*/ + 1 /*關閉*/;
        float h = 70f + rows * (rowH + gap) + 80f;
        pr.sizeDelta = new Vector2(220f, h); pr.anchoredPosition = new Vector2(-6f, 0f);   // 16:9 時設定面板兩側各留 12.5%（240px），這個選單剛好放在右邊那條空白

        float y = -14f;
        MakeLabel(_panel.transform, "展示選單", 28, new Vector2(0f, y), new Vector2(204f, 40f), FontStyles.Bold, new Color(1f, 0.85f, 0.4f, 1f));
        y -= 56f;
        foreach (Level lv in Levels)
        {
            Level l = lv;
            MakeButton(_panel.transform, "跳 " + l.label, new Vector2(0f, y), new Vector2(196f, rowH), () => GoLevel(l.scene));
            y -= rowH + gap;
        }
        MakeButton(_panel.transform, "跳 結局漫畫", new Vector2(0f, y), new Vector2(196f, rowH), GoEnding);
        y -= rowH + gap;
        Button god = MakeButton(_panel.transform, "無敵：關", new Vector2(0f, y), new Vector2(196f, rowH), () => { PlayerPetrification.IsGodMode = !PlayerPetrification.IsGodMode; });
        _godLabel = god.GetComponentInChildren<TMP_Text>();
        y -= rowH + gap;
        MakeButton(_panel.transform, "關閉展示模式", new Vector2(0f, y), new Vector2(196f, rowH), () => { DemoMode.Lock(); });
        y -= rowH + gap;
        MakeLabel(_panel.transform, "F7／F8 傳送\nF9 出口　F10 結局", 18, new Vector2(0f, y - 4f), new Vector2(204f, 50f), FontStyles.Normal, new Color(0.8f, 0.78f, 0.85f, 1f));

        _panel.SetActive(false);
        _badge.SetActive(DemoMode.Unlocked);
    }

    private TMP_Text MakeLabel(Transform parent, string text, float size, Vector2 pos, Vector2 sizeDelta, FontStyles style, Color color)
    {
        GameObject go = new GameObject("label");
        go.transform.SetParent(parent, false);
        TMP_Text t = go.AddComponent<TextMeshProUGUI>();
        t.font = _font; t.fontSize = size; t.fontStyle = style; t.color = color; t.text = text;
        t.alignment = TextAlignmentOptions.Top; t.raycastTarget = false;
        RectTransform r = t.rectTransform;
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 1f); r.pivot = new Vector2(0.5f, 1f);
        r.anchoredPosition = pos; r.sizeDelta = sizeDelta;
        return t;
    }

    private Button MakeButton(Transform parent, string label, Vector2 pos, Vector2 size, Action onClick)
    {
        GameObject go = new GameObject("btn_" + label);
        go.transform.SetParent(parent, false);
        Image img = go.AddComponent<Image>();
        img.color = new Color(0.22f, 0.2f, 0.3f, 1f);
        Button b = go.AddComponent<Button>();
        ColorBlock cb = b.colors;
        cb.normalColor = Color.white; cb.highlightedColor = new Color(1.25f, 1.15f, 0.9f, 1f); cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        b.colors = cb; b.targetGraphic = img;
        b.onClick.AddListener(() => onClick());
        RectTransform r = img.rectTransform;
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 1f); r.pivot = new Vector2(0.5f, 1f);
        r.anchoredPosition = pos; r.sizeDelta = size;

        GameObject tg = new GameObject("text");
        tg.transform.SetParent(go.transform, false);
        TMP_Text t = tg.AddComponent<TextMeshProUGUI>();
        t.font = _font; t.fontSize = 24; t.color = Color.white; t.text = label;
        t.alignment = TextAlignmentOptions.Center; t.raycastTarget = false;
        RectTransform tr = t.rectTransform;
        tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = tr.offsetMax = Vector2.zero;
        return b;
    }

    // ── 動作 ──────────────────────────────────────────────

    private void CloseSettings()
    {
        if (_setting != null) _setting.SetActive(false);   // PauseGameWhileActive 會把 timeScale 還回去
        Time.timeScale = 1f;
    }

    private void GoLevel(string scene)
    {
        if (!Application.CanStreamedLevelBeLoaded(scene))
        {
            Debug.LogWarning("【展示模式】打包清單裡找不到場景「" + scene + "」，跳關取消");
            return;
        }
        Debug.LogWarning("【展示模式】跳到「" + scene + "」");
        CloseSettings();
        GameFlow.StartNewRun();   // 新的一輪：上一輪留下來的狀態統一清掉（跟按「開始遊戲」一樣）
        SceneLoader.Load(scene);
    }

    private void GoEnding()
    {
        if (!Application.CanStreamedLevelBeLoaded("Book"))
        {
            Debug.LogWarning("【展示模式】找不到 Book 場景，沒辦法進結局漫畫");
            return;
        }
        Debug.LogWarning("【展示模式】直接進結局漫畫");
        CloseSettings();
        BookTransitionManager.isChapterMode = false;
        EndCredits.EndingMode = true;
        SceneManager.LoadScene("Book");   // 跟 F10 同一條路
    }
}
