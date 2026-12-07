using UnityEngine;

/// <summary>
/// 《我你他》可翻頁繪本。
///
/// 場景裡只要一個空物件掛上這支，其餘（底頁、翻頁網格、攝影機）Awake 時自己長出來。
/// 圖片放 Assets/Resources/Pages/，檔名開頭三位數編號決定順序（001_ 002_ …）。
///
/// 操作
///   下一頁：點畫面右半 / → / D / Space / 滾輪往下
///   上一頁：點畫面左半 / ← / A / 滾輪往上
///   手動掀頁：從右緣往左拖，放開時依進度決定翻過去或彈回來
///   回到第一頁：Home
/// </summary>
[DisallowMultipleComponent]
public class PageBook : MonoBehaviour
{
    [Header("頁面")]
    [Tooltip("留空的話，從 Resources/<資料夾> 依檔名排序自動載入")]
    public Texture2D[] pages;
    public string resourcesFolder = "Pages";

    [Header("尺寸")]
    public float pageWidth = 16f;
    public float pageHeight = 9f;
    [Tooltip("畫面四周留的邊，0 = 頁面剛好貼滿")]
    [Range(0f, 0.4f)] public float margin = 0.06f;
    [Tooltip("★1018 滿版：頁面蓋滿整個畫面（比例不同時裁掉超出的部分），不留邊、不露底色。打開時忽略 margin")]
    public bool fillScreen = true;

    [Header("翻頁")]
    public float turnSeconds = 0.9f;
    [Tooltip("放開手時超過這個進度就翻過去，否則彈回來")]
    [Range(0.1f, 0.9f)] public float releaseThreshold = 0.35f;
    public bool allowDrag = true;
    [Tooltip("翻到最後一頁之後再翻，回到第一頁")]
    public bool loopAtEnd = false;

    [Header("外觀")]
    [Tooltip("找不到會依序退回 Universal Render Pipeline/Unlit → Unlit/Texture")]
    public string shaderName = "Sprites/Default";
    public Color background = new Color(0.043f, 0.047f, 0.086f, 1f); // #0B0C16 夜空
    [Tooltip("翻頁過程中，底下那一頁被壓暗到多少")]
    [Range(0f, 1f)] public float underShade = 0.62f;

    // ── 對外
    public int Index { get { return index; } }
    public int PageCount { get { return pages != null ? pages.Length : 0; } }
    public bool IsBusy { get { return mode != Mode.Idle; } }
    public System.Action<int> OnPageChanged;   // 翻完，帶新頁碼
    public System.Action<int> OnTurnStarted;   // 開始翻，帶 +1 / -1

    /// <summary>往前翻的下限頁（0 起算）。結局模式由 EndCredits 設成結尾漫畫第一頁；平常 0＝不限制。</summary>
    [System.NonSerialized] public int minPage = 0;
    /// <summary>★1023 往前翻的上限（0 起算，含）；-1＝不限。主選單的「故事到目前為止」用：她走到哪一章，書就開到哪一頁。</summary>
    [System.NonSerialized] public int maxPage = -1;

    // ★1125 播放時要跳過的頁（用頁面檔名，不含副檔名）。
    //   圖檔還留在 Resources/Pages，頁碼不會位移（StoryCardZoneHook、結局插卡、故事進度都用寫死的頁碼）；
    //   只是翻頁（章節轉場、結局、自由翻）時直接略過。要恢復這一頁：從清單拿掉即可。
    public static readonly System.Collections.Generic.HashSet<string> SkippedPages =
        new System.Collections.Generic.HashSet<string> { "044_掉-3" };

    /// <summary>★1125 這一頁是不是要跳過的。</summary>
    public bool IsSkipped(int i)
    {
        if (pages == null || i < 0 || i >= pages.Length || pages[i] == null) return false;
        return SkippedPages.Contains(pages[i].name);
    }

    /// <summary>★1125 從 from 往 dir（+1/-1）走一步，遇到跳過的頁繼續走。回傳可能超出範圍（&lt;0 或 ≥ 頁數）＝那個方向沒有可顯示的頁。</summary>
    public int StepFrom(int from, int dir)
    {
        int n = pages != null ? pages.Length : 0;
        int j = from + (dir >= 0 ? 1 : -1);
        while (j >= 0 && j < n && IsSkipped(j)) j += (dir >= 0 ? 1 : -1);
        return j;
    }

    /// <summary>★1125 往後翻會停在哪一頁（已略過跳過的頁）；超出頁數＝目前已是最後一頁。</summary>
    public int NextShownIndex() { return StepFrom(index, +1); }

    enum Mode { Idle, Turning, Dragging }

    Mode mode = Mode.Idle;
    int index;
    int toIdx;              // 翻成功之後會停在哪一頁
    bool commitAtOne;       // 往後翻 = t 到 1 才算成功；往前翻 = t 到 0 才算成功
    float t;                // 0 = 攤平, 1 = 完全捲走
    float target;           // 動畫正朝哪個值走

    Camera cam;
    Transform underT, curlT;
    MeshRenderer underMR, curlMR;
    PageCurl curl;
    Material underMat, curlMat;

    static readonly int ID_MainTex = Shader.PropertyToID("_MainTex");
    static readonly int ID_BaseMap = Shader.PropertyToID("_BaseMap");
    static readonly int ID_Color = Shader.PropertyToID("_Color");
    static readonly int ID_BaseColor = Shader.PropertyToID("_BaseColor");

    // ───────────────────────────────────────── 建立

    void Awake()
    {
        LoadPagesIfNeeded();
        BuildRig();
        index = 0;
        ShowIdle();
        Debug.Log("[PageBook] 載入 " + PageCount + " 頁");
#if !ENABLE_LEGACY_INPUT_MANAGER
        Debug.LogWarning("[PageBook] 這個專案關掉了舊版 Input。到 Project Settings → Player → " +
                         "Active Input Handling 改成 Both，鍵盤滑鼠才會有反應。");
#endif
    }

    void Start()
    {
        if (BookTransitionManager.isChapterMode)
        {
            GoTo(BookTransitionManager.chapterStartPage);
            var exhibit = GetComponent<ExhibitMode>();
            if (exhibit != null) exhibit.enableAutoPlay = false;
        }
    }

    void LoadPagesIfNeeded()
    {
        if (pages != null && pages.Length > 0) return;
        var found = Resources.LoadAll<Texture2D>(resourcesFolder);

        // 只收「三位數編號_」開頭的檔案。
        // 資料夾裡混進別的圖也不會被當成多出來的頁。
        if (found != null && found.Length > 0)
        {
            var keep = new System.Collections.Generic.List<Texture2D>();
            foreach (var t in found)
            {
                string n = t != null ? t.name : null;
                if (n != null && n.Length >= 4 && n[3] == '_' &&
                    char.IsDigit(n[0]) && char.IsDigit(n[1]) && char.IsDigit(n[2]))
                    keep.Add(t);
            }
            if (keep.Count < found.Length)
                Debug.LogWarning("[PageBook] 略過 " + (found.Length - keep.Count) +
                                 " 個沒有三位數編號的檔案");
            found = keep.ToArray();
        }

        if (found == null || found.Length == 0)
        {
            Debug.LogError("[PageBook] Resources/" + resourcesFolder + " 裡沒有圖。" +
                           "把頁面放進 Assets/Resources/" + resourcesFolder + "/，檔名用 001_ 002_ … 開頭。");
            pages = new Texture2D[0];
            return;
        }
        System.Array.Sort(found, (a, b) => string.CompareOrdinal(a.name, b.name));
        pages = found;
    }

    Shader PickShader()
    {
        Shader s = Shader.Find(shaderName);
        if (s == null) s = Shader.Find("Universal Render Pipeline/Unlit");
        if (s == null) s = Shader.Find("Unlit/Texture");
        if (s == null) s = Shader.Find("Sprites/Default");
        if (s == null)
            Debug.LogError("[PageBook] 找不到可用的 shader，頁面會是粉紅色。到 Inspector 的 Shader Name 填一個專案裡有的。");
        return s;
    }

    void SetTex(Material m, Texture2D tex)
    {
        if (m.HasProperty(ID_MainTex)) m.SetTexture(ID_MainTex, tex);
        if (m.HasProperty(ID_BaseMap)) m.SetTexture(ID_BaseMap, tex);
    }

    void SetTint(Material m, float g)
    {
        Color c = new Color(g, g, g, 1f);
        if (m.HasProperty(ID_Color)) m.SetColor(ID_Color, c);
        if (m.HasProperty(ID_BaseColor)) m.SetColor(ID_BaseColor, c);
    }

    void BuildRig()
    {
        Shader sh = PickShader();
        underMat = new Material(sh) { name = "Page_Under" };
        curlMat = new Material(sh) { name = "Page_Curl" };
        underMat.renderQueue = 3000;
        curlMat.renderQueue = 3010;

        var under = new GameObject("UnderPage");
        underT = under.transform;
        underT.SetParent(transform, false);
        underT.localPosition = new Vector3(-pageWidth * 0.5f, 0f, 0.02f);
        under.AddComponent<MeshFilter>().sharedMesh = Quad(pageWidth, pageHeight);
        underMR = under.AddComponent<MeshRenderer>();
        underMR.sharedMaterial = underMat;
        underMR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        underMR.receiveShadows = false;

        var cp = new GameObject("TurningPage");
        curlT = cp.transform;
        curlT.SetParent(transform, false);
        curlT.localPosition = new Vector3(-pageWidth * 0.5f, 0f, 0f);
        cp.AddComponent<MeshFilter>();
        curlMR = cp.AddComponent<MeshRenderer>();
        curlMR.sharedMaterial = curlMat;
        curlMR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        curlMR.receiveShadows = false;
        curl = cp.AddComponent<PageCurl>();
        curl.width = pageWidth;
        curl.height = pageHeight;
        curl.EnsureMesh();

        cam = Camera.main;
        if (cam == null)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            cam = go.AddComponent<Camera>();
            go.AddComponent<AudioListener>();
        }
        cam.orthographic = true;
        cam.transform.position = new Vector3(0f, 0f, -10f);
        cam.transform.rotation = Quaternion.identity;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = background;
        FitCamera();
    }

    static Mesh Quad(float w, float h)
    {
        var m = new Mesh { name = "PageQuad" };
        m.vertices = new[]
        {
            new Vector3(0f, -h * 0.5f, 0f), new Vector3(w, -h * 0.5f, 0f),
            new Vector3(0f,  h * 0.5f, 0f), new Vector3(w,  h * 0.5f, 0f)
        };
        m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
        m.triangles = new[] { 0, 2, 1, 1, 2, 3 };
        m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
        m.RecalculateBounds();
        return m;
    }

    public void FitCamera()
    {
        if (cam == null) return;
        float k = fillScreen ? 1f : 1f + margin;
        float byH = pageHeight * 0.5f * k;
        float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
        float byW = (pageWidth * 0.5f * k) / Mathf.Max(0.0001f, aspect);
        // 滿版：取小的（頁面蓋滿畫面、多的裁掉）；不滿版：取大的（整頁塞進畫面、四周留底色）
        cam.orthographicSize = fillScreen ? Mathf.Min(byH, byW) : Mathf.Max(byH, byW);
    }

    // ───────────────────────────────────────── 顯示

    Texture2D Page(int i)
    {
        if (pages == null || pages.Length == 0) return null;
        return pages[Mathf.Clamp(i, 0, pages.Length - 1)];
    }

    void ShowIdle()
    {
        mode = Mode.Idle;
        SetTex(underMat, Page(index));
        SetTint(underMat, 1f);
        curlMR.enabled = false;
    }

    void ApplyFold(float t01)
    {
        t01 = Mathf.Clamp01(t01);
        curl.SetFold(Mathf.Lerp(curl.FlatFold, curl.GoneFold, t01));
        SetTint(underMat, Mathf.Lerp(underShade, 1f, Mathf.SmoothStep(0f, 1f, t01)));
    }

    // ───────────────────────────────────────── 翻頁

    bool Prepare(int dir)
    {
        if (mode != Mode.Idle) return false;
        if (pages == null || pages.Length < 2) return false;

        if (dir > 0)
        {
            int nextIdx = StepFrom(index, +1);   // ★1125 略過跳過的頁
            bool last = nextIdx >= pages.Length;
            if (maxPage >= 0 && (index >= maxPage || nextIdx > maxPage) && !BookTransitionManager.isChapterMode) return false;   // ★1023 還沒玩到的章節不給翻
            if (BookTransitionManager.isChapterMode && BookTransitionManager.chapterEndPage >= 0)
            {
                if (index >= BookTransitionManager.chapterEndPage || nextIdx > BookTransitionManager.chapterEndPage)
                {
                    BookTransitionManager.CompleteChapterAndLoadNext();
                    return false;
                }
            }
            if (last)
            {
                if (BookTransitionManager.isChapterMode)
                {
                    BookTransitionManager.CompleteChapterAndLoadNext();
                    return false;
                }
                if (!loopAtEnd) return false;
            }
            toIdx = last ? Mathf.Max(0, StepFrom(-1, +1)) : nextIdx;
            SetTex(curlMat, Page(index));
            SetTex(underMat, Page(toIdx));
            commitAtOne = true;
            t = 0f;
        }
        else
        {
            int backStop = Mathf.Max(0, minPage);
            if (BookTransitionManager.isChapterMode && !BookTransitionManager.allowFlipBackBeforeChapter) backStop = Mathf.Max(backStop, BookTransitionManager.chapterStartPage);   // ★1021 允許往回翻時不擋
            if (index <= backStop) return false;   // 結局／章節轉場：最多翻回本段第一頁
            toIdx = StepFrom(index, -1);   // ★1125 往回也略過跳過的頁
            if (toIdx < backStop || toIdx < 0) return false;
            SetTex(curlMat, Page(toIdx));
            SetTex(underMat, Page(index));
            commitAtOne = false;
            t = 1f;
        }

        curlMR.enabled = true;
        ApplyFold(t);
        if (OnTurnStarted != null) OnTurnStarted(dir);
        return true;
    }

    public void Next()
    {
        if (!Prepare(+1)) return;
        target = 1f; mode = Mode.Turning;
    }

    public void Prev()
    {
        if (!Prepare(-1)) return;
        target = 0f; mode = Mode.Turning;
    }

    public void GoTo(int i, bool animate = false)
    {
        int lowest = Mathf.Max(0, minPage);
        if (BookTransitionManager.isChapterMode && !BookTransitionManager.allowFlipBackBeforeChapter) lowest = Mathf.Max(lowest, BookTransitionManager.chapterStartPage);   // ★1021
        int highest = Mathf.Max(0, PageCount - 1);
        if (maxPage >= 0 && !BookTransitionManager.isChapterMode) highest = Mathf.Min(highest, Mathf.Max(0, maxPage));   // ★1023
        i = Mathf.Clamp(i, lowest, highest);   // Home 在結局／章節模式只回到本段第一頁
        if (IsSkipped(i))   // ★1125 目標是跳過的頁：先往後找下一張可顯示的，範圍內沒有再往前找
        {
            int j = i;
            while (j <= highest && IsSkipped(j)) j++;
            if (j > highest)
            {
                j = i;
                while (j >= lowest && IsSkipped(j)) j--;
            }
            if (j >= lowest && j <= highest) i = j;
        }
        if (i == index) return;
        if (animate) { if (i > index) Next(); else Prev(); return; }
        index = i;
        ShowIdle();
        if (OnPageChanged != null) OnPageChanged(index);
    }

    void Settle()
    {
        bool committed = (target >= 0.5f) == commitAtOne;
        if (committed) index = toIdx;
        ShowIdle();
        if (committed && OnPageChanged != null) OnPageChanged(index);
    }

    // ───────────────────────────────────────── 每幀

    void Update()
    {
        FitCamera();
        HandleInput();

        if (mode == Mode.Turning)
        {
            // 緩停：離目標越近走得越慢。
            // 不用 SmoothStep 重新映射，是為了讓「放開手」那一瞬間不會跳格 —— 拖曳時 t 就是實際位置。
            float remain = Mathf.Abs(target - t);
            float k = Mathf.Lerp(0.30f, 1f, Mathf.Clamp01(remain * 2.4f));
            float step = k * Time.unscaledDeltaTime / Mathf.Max(0.05f, turnSeconds);
            t = Mathf.MoveTowards(t, target, Mathf.Max(step, Time.unscaledDeltaTime * 0.12f));
            ApplyFold(t);
            if (Mathf.Abs(t - target) < 1e-4f) { t = target; Settle(); }
        }
    }

    // ★1208 手把翻頁。Root Cause：這支原本只讀鍵盤滑鼠，掉落漫畫（荒原→水下）、結局繪本用手把完全翻不了。
    private float _padReadyAt = -1f;
    private int _padDir;

    /// <summary>A／Y／RB／右＝下一頁，LB／左＝上一頁。主選單的「故事到目前為止」由 StoryBookReader 自己管（還有返回鍵），這裡不重複吃。</summary>
    private void HandlePad()
    {
        if (StoryBookReader.Alive || !PadInput.Connected) return;
        float ax = PadInput.MenuAxisX;
        int dir = ax > 0.5f ? 1 : (ax < -0.5f ? -1 : 0);
        // 剛進場 0.6 秒不吃：玩家轉場前按住的方向、連打的跳不會一進來就翻掉
        if (_padReadyAt < 0f) _padReadyAt = Time.unscaledTime + 0.6f;
        if (Time.unscaledTime < _padReadyAt || Time.timeScale == 0f && FindAnyObjectByType<SettingsPopupOverlayPresenter>() != null)
        {
            _padDir = dir;
            return;
        }
        bool next = (dir == 1 && _padDir != 1) || PadInput.MenuTabStep > 0 || PadInput.MenuConfirmDown;
        bool prev = (dir == -1 && _padDir != -1) || PadInput.MenuTabStep < 0;
        _padDir = dir;
        if (next) Next(); else if (prev) Prev();
    }

    void HandleInput()
    {
        HandlePad();
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D) ||
            Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.PageDown)) Next();
        if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A) ||
            Input.GetKeyDown(KeyCode.PageUp)) Prev();
        if (Input.GetKeyDown(KeyCode.Home)) GoTo(0);

        float wheel = Input.mouseScrollDelta.y;
        if (Mathf.Abs(wheel) > 0.01f) { if (wheel < 0f) Next(); else Prev(); }

        if (Input.GetMouseButtonDown(0) && mode == Mode.Idle)
        {
            float lx = LocalX(Input.mousePosition);
            bool right = lx > pageWidth * 0.5f;

            if (allowDrag && right && lx > pageWidth * 0.66f)
            {
                if (Prepare(+1)) { mode = Mode.Dragging; target = 1f; }
            }
            else if (allowDrag && !right && lx < pageWidth * 0.34f && index > 0)
            {
                if (Prepare(-1)) { mode = Mode.Dragging; target = 0f; }
            }
            else
            {
                if (right) Next(); else Prev();
            }
        }

        if (mode == Mode.Dragging)
        {
            if (Input.GetMouseButton(0))
            {
                float lx = Mathf.Clamp(LocalX(Input.mousePosition), curl.GoneFold, curl.FlatFold);
                t = Mathf.InverseLerp(curl.FlatFold, curl.GoneFold, lx);
                ApplyFold(t);
            }
            else
            {
                bool forward = commitAtOne;
                bool commit = forward ? (t >= releaseThreshold) : (t <= 1f - releaseThreshold);
                target = commit ? (forward ? 1f : 0f) : (forward ? 0f : 1f);
                mode = Mode.Turning;
            }
        }
#endif
    }

    float LocalX(Vector3 screen)
    {
        Vector3 w = cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -cam.transform.position.z));
        return curlT.InverseTransformPoint(w).x;
    }

    void OnGUI()
    {
        if (BookTransitionManager.isChapterMode)
        {
            bool isAtChapterEnd = (BookTransitionManager.chapterEndPage >= 0 && index >= BookTransitionManager.chapterEndPage) || (index >= PageCount - 1);
            if (isAtChapterEnd)
            {
                float btnW = 180f;
                float btnH = 44f;
                float pad = 24f;
                Rect rect = new Rect(Screen.width - btnW - pad, Screen.height - btnH - pad, btnW, btnH);
                if (GUI.Button(rect, "進入下一關 ➔"))
                {
                    BookTransitionManager.CompleteChapterAndLoadNext();
                }
            }
        }
    }
}
