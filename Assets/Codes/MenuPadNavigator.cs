using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>★1205 現在在主選單的哪一頁（首頁／設定頁／製作名單頁）。CameraFocusOnClick 移鏡頭時會通知這裡。</summary>
public static class MenuPage
{
    public enum Kind { Main, Settings, Credits }
    public static Kind Current = Kind.Main;
    /// <summary>最近一次換頁的那一幀。換頁當幀的按鍵（例如在首頁按 A 進設定）不能同時被新的一頁吃掉。</summary>
    public static int ChangedFrame = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() { Current = Kind.Main; ChangedFrame = -1; }

    public static void OnFocus(string objName)
    {
        string n = (objName ?? "").ToLowerInvariant();
        Kind k = Current;
        if (n.Contains("back")) k = Kind.Main;            // 先判斷 back：設定頁的返回鍵名字裡也有 setting
        else if (n.Contains("setting")) k = Kind.Settings;
        else if (n.Contains("credits")) k = Kind.Credits;
        if (k != Current) { Current = k; ChangedFrame = Time.frameCount; }
    }
}

/// <summary>
/// ★1205 主選單的手把（也順便支援鍵盤方向鍵）操作＋操作提示。
///
///  首頁：上下選、A 確定（MainMenuController 處理），這裡只負責在「選中的那一項」旁邊貼「A 確定」。
///  設定頁：左邊三個分頁、右邊內容（音量三條滑桿／畫面的全螢幕視窗與解析度）、右下「返回菜單」。
///         ・上下左右移動焦點（滑桿上左右＝調整音量）　・A 進入／選擇／確定　・X（或 B、Start）返回　・LB／RB 切分頁
///  名單頁：搖桿或十字鍵上下捲動、X 返回。
///
///  提示只在「正在用手把」時顯示（InputPrompt.IsPad），用滑鼠鍵盤時完全不出現。
///  提示的樣子：奶油色圓鈕（跟遊戲裡的手把提示同一套素材）＋同選單字型的小字，貼在要操作的按鈕旁邊；
///  新加的提示與焦點框一律偏灰（跟選單按鈕的灰白框同色系），紅色只留給原本的選中／滑過效果。
/// </summary>
public sealed class MenuPadNavigator : MonoBehaviour
{
    private MainMenuController _main;
    public void Init(MainMenuController m) { _main = m; }

    // 新加的提示（圓鈕、字）一律偏灰，跟主選單按鈕的灰白框同色系；紅色只留給原本的選中／滑過效果
    internal static readonly Color HintGray = new Color(0.7f, 0.7f, 0.69f, 0.95f);
    internal static readonly Color GlyphGray = new Color(0.62f, 0.62f, 0.62f, 1f);
    // 焦點外框：跟主選單按鈕那圈灰白虛線框同色系，不搶眼
    internal static readonly Color FrameGray = new Color(0.78f, 0.78f, 0.77f, 0.9f);
    private const int HintOrder = 900;

    // ───────────── 提示小元件：圓鈕＋文字 ─────────────
    internal sealed class Hint
    {
        private readonly SpriteRenderer _glyph;
        private readonly TMP_Text _text;
        private readonly float _scale;
        private const float Gap = 0.12f;

        public Hint(TMP_Text template, Sprite glyph, float glyphHeight, string label, Transform glyphParent = null)
        {
            GameObject g = new GameObject("PadHintGlyph");
            _glyph = g.AddComponent<SpriteRenderer>();
            _glyph.sprite = glyph;
            _glyph.sortingOrder = HintOrder;
            _glyph.color = GlyphGray;
            _scale = glyphHeight / Mathf.Max(0.001f, glyph.bounds.size.y);
            g.transform.localScale = Vector3.one * _scale;
            if (glyphParent != null)   // ★1205 遊戲內設定選單：圓鈕要掛在 SETTING 底下，才會被疊層一起畫出來
            {
                g.transform.SetParent(glyphParent, false);
                g.transform.localScale = Vector3.one * _scale;
                _scale *= Mathf.Max(0.0001f, glyphParent.lossyScale.x);
            }

            GameObject t = new GameObject("PadHintText", typeof(RectTransform));
            t.transform.SetParent(template.transform.parent, false);
            t.transform.localScale = template.transform.localScale;
            t.transform.rotation = template.transform.rotation;
            _text = t.AddComponent<TextMeshProUGUI>();
            _text.font = template.font;
            _text.fontSharedMaterial = template.fontSharedMaterial;
            _text.fontSize = template.fontSize * 0.8f;
            _text.enableAutoSizing = false;
            _text.enableWordWrapping = false;
            _text.overflowMode = TextOverflowModes.Overflow;
            _text.alignment = TextAlignmentOptions.MidlineLeft;
            _text.color = HintGray;
            _text.raycastTarget = false;
            _text.text = label;
            RectTransform rt = _text.rectTransform;
            rt.pivot = new Vector2(0f, 0.5f);
            rt.sizeDelta = new Vector2(400f, Mathf.Max(40f, _text.fontSize * 1.6f));
            _z = template.transform.position.z;
            Show(false);
        }

        private readonly float _z;

        public void Show(bool on)
        {
            if (_glyph != null && _glyph.gameObject.activeSelf != on) _glyph.gameObject.SetActive(on);
            if (_text != null && _text.gameObject.activeSelf != on) _text.gameObject.SetActive(on);
        }

        /// <summary>貼在 anchorX：anchorIsRight＝這個點是整組提示的右端，否則是左端。</summary>
        public void Place(float anchorX, float y, bool anchorIsRight)
        {
            if (_glyph == null || _text == null) return;
            float tw = _text.GetPreferredValues(_text.text).x * Mathf.Abs(_text.transform.lossyScale.x);
            float gw = _glyph.sprite.bounds.size.x * _scale;
            float w = gw + Gap + tw;
            float left = anchorIsRight ? anchorX - w : anchorX;
            _glyph.transform.position = new Vector3(left + gw * 0.5f, y + 0.03f, _z);
            _text.transform.position = new Vector3(left + gw + Gap, y, _z);
        }

        public void Destroy()
        {
            if (_glyph != null) Object.Destroy(_glyph.gameObject);
            if (_text != null) Object.Destroy(_text.gameObject);
        }
    }

    internal static Sprite Crop(string sheet, Rect r)
    {
        PromptSheets.Sheet sh = PromptSheets.Get(sheet);
        if (sh == null || sh.frames == null || sh.frames.Length == 0) return null;
        return Sprite.Create(sh.frames[0].texture, r, new Vector2(0.5f, 0.5f), PromptSheets.PixelsPerUnit);
    }

    // ───────────── 焦點框（細細的奶油色外框）─────────────
    private GameObject _outline;
    private SpriteRenderer _fill;
    private static Sprite _px;
    private const int FillOrder = 49;   // 在背景(48)之上、按鈕/滑桿/文字(50~60)之下，所以字和拉桿都會壓在灰塊上面

    private void BuildOutline()
    {
        if (_px == null)
        {
            Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            t.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
            t.Apply();
            _px = Sprite.Create(t, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);   // 1 單位大
        }
        _outline = new GameObject("PadFocusFill");
        _fill = _outline.AddComponent<SpriteRenderer>();
        _fill.sprite = _px;
        _fill.color = FrameGray;
        _fill.sortingOrder = FillOrder;
        _outline.SetActive(false);
    }

    /// <summary>★1205 選中＝整個按鈕／整列墊一塊淺灰色塊（原本的紅框不動）。</summary>
    private void ShowOutline(Bounds b) { ShowOutline(b, FillOrder); }
    private void ShowOutline(Bounds b, int order)
    {
        if (_outline == null) return;
        _outline.transform.position = new Vector3(b.center.x, b.center.y, 0f);
        _outline.transform.localScale = new Vector3(b.size.x, b.size.y, 1f);
        _fill.sortingOrder = order;
        float a = 0.03f + 0.005f * Mathf.Sin(Time.unscaledTime * 3f);   // 很輕的呼吸
        Color c = FrameGray; c.a = a; _fill.color = c;
        if (!_outline.activeSelf) _outline.SetActive(true);
    }

    private void HideOutline() { if (_outline != null && _outline.activeSelf) _outline.SetActive(false); }

    // ───────────── 找場景物件 ─────────────
    private Hint _hMainOk, _hSetBack, _hSetAdjust, _hSetPick, _hSetEnter, _hSetOk, _hCredBack, _hCredScroll;
    private SettingsCategorySwitcher _switcher;
    private CameraFocusOnClick _setBackFocus, _credBackFocus;
        private Collider2D _setBackCol, _credBackCol;
    private ScrollRect _credScroll;
    private readonly List<SettingsCategoryTab> _tabs = new List<SettingsCategoryTab>();
    private readonly List<Node> _all = new List<Node>();
    private readonly List<Node> _content = new List<Node>();
    private bool _built;

    private sealed class Node
    {
        public IWorldVolumeSlider slider;
        public DisplaySettingsOption option;
        public Transform t;
    }

    private static TMP_Text FindText(string trimmedLower)
    {
        foreach (TMP_Text t in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.gameObject.name.Trim().ToLowerInvariant() == trimmedLower) return t;
        return null;
    }

    private void Start()
    {
        BuildOutline();
        _switcher = FindFirstObjectByType<SettingsCategorySwitcher>(FindObjectsInactive.Include);
        if (_switcher != null)
        {
            _tabs.AddRange(_switcher.GetComponentsInChildren<SettingsCategoryTab>(true));
            _tabs.Sort((a, b) => ((int)a.Category).CompareTo((int)b.Category));
            List<Node> sliders = new List<Node>();
            foreach (MonoBehaviour m in _switcher.GetComponentsInChildren<MonoBehaviour>(true))
            {
                IWorldVolumeSlider s = m as IWorldVolumeSlider;
                if (s != null) sliders.Add(new Node { slider = s, t = m.transform });
            }
            sliders.Sort((a, b) => b.t.position.y.CompareTo(a.t.position.y));
            _all.AddRange(sliders);
            List<Node> opts = new List<Node>();
            foreach (DisplaySettingsOption o in _switcher.GetComponentsInChildren<DisplaySettingsOption>(true)) opts.Add(new Node { option = o, t = o.transform });
            opts.Sort((a, b) =>
            {
                int c = Mathf.Abs(a.t.position.y - b.t.position.y) < 0.3f ? 0 : b.t.position.y.CompareTo(a.t.position.y);
                return c != 0 ? c : a.t.position.x.CompareTo(b.t.position.x);
            });
            _all.AddRange(opts);
        }
        foreach (CameraFocusOnClick f in FindObjectsByType<CameraFocusOnClick>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            string n = f.gameObject.name.ToLowerInvariant();
            if (!n.Contains("back")) continue;
            if (n.Contains("setting")) { _setBackFocus = f; _setBackCol = f.GetComponent<Collider2D>(); }
            else if (n.Contains("credits")) { _credBackFocus = f; _credBackCol = f.GetComponent<Collider2D>(); }
        }
        CreditsScrollableTextController cs = FindFirstObjectByType<CreditsScrollableTextController>(FindObjectsInactive.Include);
        if (cs != null) _credScroll = cs.GetComponent<ScrollRect>();

        Sprite a = Crop("btn_A", new Rect(52, 38, 88, 80));
        Sprite x = Crop("btn_X", new Rect(52, 38, 88, 80));
        Sprite stick = Crop("stick_right", new Rect(50, 36, 116, 102));
        TMP_Text mainT = FindText("text_start");
        TMP_Text setT = FindText("text_setting_ui (back)");
        TMP_Text credT = FindText("text_credits_ui  (back)".Trim());
        if (a == null || x == null || stick == null) { Debug.LogWarning("【手把選單】找不到按鍵圖（Resources/Prompts），不會顯示提示。"); return; }
        if (mainT != null) _hMainOk = new Hint(mainT, a, 0.55f, "確定");
        if (setT != null)
        {
            _hSetBack = new Hint(setT, x, 0.42f, "返回");
            _hSetAdjust = new Hint(setT, stick, 0.46f, "調整");
            _hSetPick = new Hint(setT, a, 0.42f, "選擇");
            _hSetEnter = new Hint(setT, a, 0.42f, "進入");
            _hSetOk = new Hint(setT, a, 0.42f, "確定");
        }
        if (credT != null)
        {
            _hCredBack = new Hint(credT, x, 0.42f, "返回");
            _hCredScroll = new Hint(credT, stick, 0.46f, "捲動");
        }
        _built = true;
    }

    // ───────────── 狀態 ─────────────
    private enum Zone { Tab, Content, Back }
    private Zone _zone = Zone.Tab;
    private int _idx;
    private bool _kbTouched;
    private MenuPage.Kind _shown = MenuPage.Kind.Main;
    private SettingsCategorySwitcher.Category _builtCat = (SettingsCategorySwitcher.Category)(-1);

    private struct Rep { public int last; public float next; }
    private Rep _rx, _ry;

    private static int Step(ref Rep r, int dir, float delay, float rate)
    {
        if (dir == 0) { r.last = 0; return 0; }
        float now = Time.unscaledTime;
        if (dir != r.last) { r.last = dir; r.next = now + delay; return dir; }
        if (now >= r.next) { r.next = now + rate; return dir; }
        return 0;
    }

    private static int Sign(float v) { return v > 0.5f ? 1 : (v < -0.5f ? -1 : 0); }
    private static int DirX()
    {
        int p = Sign(PadInput.MenuAxisX);
        if (p != 0) return p;
        return (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A) ? 1 : 0);
    }
    private static int DirY()
    {
        int p = Sign(PadInput.MenuAxisY);
        if (p != 0) return p;
        return (Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S) ? 1 : 0);
    }
    private static bool ConfirmDown() { return PadInput.MenuConfirmDown || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space); }
    private static bool BackDown() { return PadInput.MenuBackDown || Input.GetKeyDown(KeyCode.Escape); }

    private void OnEnterPage(MenuPage.Kind page)
    {
        _kbTouched = false;
        _zone = page == MenuPage.Kind.Credits ? Zone.Back : Zone.Tab;
        _idx = 0;
        // 搖桿還推著（從首頁帶進來的）不算新的一下
        _rx.last = DirX(); _ry.last = DirY(); _rx.next = _ry.next = Time.unscaledTime + 0.4f;
        _builtCat = (SettingsCategorySwitcher.Category)(-1);
    }

    private void Update()
    {
        if (!_built || GameIntro.Blocking) return;
        MenuPage.Kind page = MenuPage.Current;
        if (page != _shown)
        {
            _shown = page;
            OnEnterPage(page);
        }

        bool fresh = Time.frameCount <= MenuPage.ChangedFrame;
        if (!InputPrompt.IsPad && (Mathf.Abs(Input.GetAxisRaw("Mouse X")) > 0.01f || Mathf.Abs(Input.GetAxisRaw("Mouse Y")) > 0.01f)) _kbTouched = false;

        if (page == MenuPage.Kind.Settings && _switcher != null) TickSettings(fresh);
        else if (page == MenuPage.Kind.Credits) TickCredits(fresh);

        UpdateVisuals(page);
    }

    private bool Active { get { return InputPrompt.IsPad || _kbTouched; } }

    private void Sfx() { if (_main != null) _main.PlaySelectSfx(); PadRumble.PlayUIPad(PadRumble.Settings.uiMove); }   // ★1207 手把震動：選單移動

    private void GoBack()
    {
        CameraFocusOnClick f = MenuPage.Current == MenuPage.Kind.Settings ? _setBackFocus : _credBackFocus;
        if (f == null) return;
        if (_main != null) _main.PlayConfirmSfx();
        PadRumble.PlayUIPad(PadRumble.Settings.uiBack);   // ★1207 手把震動：返回
        f.Focus();
    }

    // ───────────── 設定頁 ─────────────
    private void RebuildContent()
    {
        _content.Clear();
        _builtCat = _switcher.CurrentCategory;
        foreach (Node n in _all)
        {
            bool isSlider = n.slider != null;
            if (_builtCat == SettingsCategorySwitcher.Category.Volume && isSlider) _content.Add(n);
            else if (_builtCat == SettingsCategorySwitcher.Category.Windows && !isSlider) _content.Add(n);
        }
        if (_idx >= _content.Count) _idx = Mathf.Max(0, _content.Count - 1);
        if (_zone == Zone.Content && _content.Count == 0) _zone = Zone.Tab;
    }

    private void SwitchCategory(int i)
    {
        i = Mathf.Clamp(i, 0, 2);
        if (i == (int)_switcher.CurrentCategory) return;
        _switcher.ShowCategory((SettingsCategorySwitcher.Category)i);
        RebuildContent();
        Sfx();
    }

    private void TickSettings(bool fresh)
    {
        if (_switcher.CurrentCategory != _builtCat) RebuildContent();
        if (fresh) return;

        int dx = Step(ref _rx, DirX(), 0.35f, 0.06f);
        int dy = Step(ref _ry, DirY(), 0.4f, 0.16f);
        bool confirm = ConfirmDown();
        bool back = BackDown();
        int tabStep = PadInput.MenuTabStep;
        bool kbNav = Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.RightArrow)
                     || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.D)
                     || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space);
        if (kbNav) _kbTouched = true;

        if (back) { GoBack(); return; }
        if (tabStep != 0) { SwitchCategory((int)_switcher.CurrentCategory + tabStep); return; }
        if (dx != 0 || dy != 0) { Move(dx, dy); return; }
        if (confirm) Confirm();
    }

    private void Move(int dx, int dy)
    {
        int cat = (int)_switcher.CurrentCategory;
        if (_zone == Zone.Tab)
        {
            if (dy != 0)
            {
                int ni = cat - dy;   // 往上＝前一個分頁
                if (ni < 0) return;
                if (ni > 2) { _zone = Zone.Back; Sfx(); return; }
                SwitchCategory(ni);
            }
            else if (dx > 0 && _content.Count > 0) { _zone = Zone.Content; _idx = 0; Sfx(); }
        }
        else if (_zone == Zone.Content)
        {
            if (_content.Count == 0) { _zone = Zone.Tab; return; }
            Node cur = _content[_idx];
            if (dx != 0 && cur.slider != null)
            {
                cur.slider.SetFromPad(Mathf.Clamp01(cur.slider.Value + dx * 0.05f));
                PadRumble.PlayUIPad(PadRumble.Settings.uiSliderTick);   // ★1207 手把震動：滑桿每一格
                return;
            }
            Vector2 dir = dx != 0 ? new Vector2(dx, 0f) : new Vector2(0f, dy);
            int n = Neighbor(_idx, dir);
            if (n >= 0) { _idx = n; Sfx(); }
            else if (dy > 0 || dx < 0) { _zone = Zone.Tab; Sfx(); }    // 上到頂、往左離開 → 回分頁欄
            else if (dy < 0) { _zone = Zone.Back; Sfx(); }              // 下到底 → 返回鈕
        }
        else
        {
            if (dy > 0 || dx < 0)
            {
                if (_content.Count > 0) { _zone = Zone.Content; _idx = _content.Count - 1; } else _zone = Zone.Tab;
                Sfx();
            }
        }
    }

    private void Confirm()
    {
        if (_zone == Zone.Back) { GoBack(); return; }
        if (_zone == Zone.Tab) { if (_content.Count > 0) { _zone = Zone.Content; _idx = 0; Sfx(); } return; }
        if (_zone == Zone.Content && _idx < _content.Count)
        {
            DisplaySettingsOption o = _content[_idx].option;
            if (o == null) return;
            DisplaySettingsController c = o.GetComponentInParent<DisplaySettingsController>();
            if (c != null) { c.SelectOption(o); if (_main != null) _main.PlayConfirmSfx(); PadRumble.PlayUIPad(PadRumble.Settings.uiConfirm); }   // ★1207 手把震動：確定
        }
    }

    /// <summary>內容區裡往某個方向最近的那一個（左右要大致同一排才算）。找不到回 -1。</summary>
    private int Neighbor(int from, Vector2 dir)
    {
        Vector2 c0 = NodeBounds(_content[from]).center;
        int best = -1; float bestScore = float.MaxValue;
        for (int i = 0; i < _content.Count; i++)
        {
            if (i == from) continue;
            Vector2 d = (Vector2)NodeBounds(_content[i]).center - c0;
            float along = Vector2.Dot(d, dir);
            if (along < 0.05f) continue;
            float perp = Mathf.Abs(Vector2.Dot(d, new Vector2(-dir.y, dir.x)));
            if (dir.y == 0f && perp > 0.5f) continue;
            float score = along + perp * 2.5f;
            if (score < bestScore) { bestScore = score; best = i; }
        }
        return best;
    }

    private static Bounds BoundsOf(Transform t)
    {
        Collider2D c = t.GetComponent<Collider2D>();
        if (c != null && c.enabled && c.bounds.size.x > 0.05f) return c.bounds;
        SpriteRenderer sr = t.GetComponent<SpriteRenderer>();
        if (sr != null) return sr.bounds;
        return new Bounds(t.position, new Vector3(1f, 0.5f, 0f));
    }

    /// <summary>滑桿的框要把左邊的名稱和右邊的數字一起圈進去。</summary>
    private static Bounds NodeBounds(Node n)
    {
        Bounds b = BoundsOf(n.t);
        if (n.slider != null)
        {
            float cy = b.center.y;
            float l = b.min.x - 1.55f, r = b.max.x + 1.1f;
            b = new Bounds(new Vector3((l + r) * 0.5f, cy, b.center.z), new Vector3(r - l, 0.7f, 0f));
        }
        return b;
    }

    // ───────────── 名單頁 ─────────────
    private void TickCredits(bool fresh)
    {
        if (fresh) return;
        if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.S)) _kbTouched = true;
        if (BackDown()) { GoBack(); return; }
        if (ConfirmDown() && Active) { GoBack(); return; }

        if (_credScroll == null || _credScroll.content == null || _credScroll.viewport == null) return;
        float ay = PadInput.MenuAxisY;
        if (Mathf.Abs(ay) < 0.2f) ay = (Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S) ? 1f : 0f);
        if (Mathf.Abs(ay) < 0.2f) return;
        float range = Mathf.Max(1f, _credScroll.content.rect.height - _credScroll.viewport.rect.height);
        float v = _credScroll.verticalNormalizedPosition + ay * 650f * Time.unscaledDeltaTime / range;
        _credScroll.verticalNormalizedPosition = Mathf.Clamp01(v);
    }

    // ───────────── 畫面：焦點框、紅框、提示 ─────────────
    private void HideAllHints()
    {
        if (_hMainOk != null) _hMainOk.Show(false);
        if (_hSetBack != null) _hSetBack.Show(false);
        if (_hSetAdjust != null) _hSetAdjust.Show(false);
        if (_hSetPick != null) _hSetPick.Show(false);
        if (_hSetEnter != null) _hSetEnter.Show(false);
        if (_hSetOk != null) _hSetOk.Show(false);
        if (_hCredBack != null) _hCredBack.Show(false);
        if (_hCredScroll != null) _hCredScroll.Show(false);
    }

    private void UpdateVisuals(MenuPage.Kind page)
    {
        bool pad = InputPrompt.IsPad;
        HideAllHints();
        HideOutline();

        if (page == MenuPage.Kind.Main)
        {
            Bounds b;
            if (pad && _hMainOk != null && _main != null && _main.TryGetSelectedBounds(out b))
            {
                _hMainOk.Place(b.max.x + 0.2f, b.center.y, false);
                _hMainOk.Show(true);
            }
            return;
        }

        if (page == MenuPage.Kind.Settings)
        {
            bool onBack = Active && _zone == Zone.Back;
            if (onBack && _setBackCol != null) ShowOutline(Grow(_setBackCol.bounds, 0.05f));
            if (Active && !onBack)
            {
                if (_zone == Zone.Tab && _switcher != null)
                {
                    int ci = (int)_switcher.CurrentCategory;
                    if (ci >= 0 && ci < _tabs.Count) ShowOutline(Grow(BoundsOf(_tabs[ci].transform), 0.04f));
                }
                else if (_zone == Zone.Content && _idx < _content.Count) ShowOutline(Grow(NodeBounds(_content[_idx]), 0.04f));
            }
            if (pad && _setBackCol != null)
            {
                Bounds bb = _setBackCol.bounds;
                float y = bb.center.y;
                if (_hSetBack != null) { _hSetBack.Place(bb.min.x - 0.12f, y, true); _hSetBack.Show(true); }
                // 目前焦點的操作提示：貼在「返回」提示的左邊，同一條水平線
                Hint ctx = null;
                if (_zone == Zone.Back) ctx = _hSetOk;
                else if (_zone == Zone.Tab) ctx = _content.Count > 0 ? _hSetEnter : null;
                else if (_zone == Zone.Content && _idx < _content.Count) ctx = _content[_idx].slider != null ? _hSetAdjust : _hSetPick;
                if (ctx != null) { ctx.Place(bb.min.x - 2.1f, y, true); ctx.Show(true); }
            }
            return;
        }

        // 名單頁
        if (Active && _credBackCol != null) ShowOutline(Grow(_credBackCol.bounds, 0.05f));
        if (pad && _credBackCol != null)
        {
            Bounds bb = _credBackCol.bounds;
            if (_hCredBack != null) { _hCredBack.Place(bb.min.x - 0.12f, bb.center.y, true); _hCredBack.Show(true); }
            if (_hCredScroll != null) { _hCredScroll.Place(bb.min.x - 2.1f, bb.center.y, true); _hCredScroll.Show(true); }
        }
    }

    private static Bounds Grow(Bounds b, float m) { b.Expand(new Vector3(m * 2f, m * 2f, 0f)); return b; }

    private void OnDestroy()
    {
        if (_outline != null) Destroy(_outline);
        Hint[] hs = { _hMainOk, _hSetBack, _hSetAdjust, _hSetPick, _hSetEnter, _hSetOk, _hCredBack, _hCredScroll };
        foreach (Hint h in hs) if (h != null) h.Destroy();
    }
}
