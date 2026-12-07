using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// ★1205 遊戲內設定選單（按 Start／右上齒輪開的那個）的手把操作。由 InGameSettingsPad 在選單第一次打開時掛到 SETTING 上。
///
///  操作跟主選單的設定頁一樣：十字鍵／左搖桿移動焦點、滑桿上左右調音量、A 進入／選擇／確定、LB／RB 切分頁、X／B／Start 關掉選單。
///  底下一排兩顆按鈕（返回菜單、返回遊戲）：左右切換，A 確定。
///  選中的項目後面墊一層很淡的灰；提示（圓鈕＋字）偏灰。全部只在「正在用手把」時才出現，滑鼠鍵盤不受影響。
///
///  這個選單是被畫到螢幕最上層的疊層（SettingsPopupOverlayPresenter 每幀把 SETTING 底下的圖和字複製過去），
///  所以灰塊、提示都做成 SETTING 的子物件，疊層會一起畫，不用動疊層本身。
/// </summary>
public sealed class InGameSettingsNav : MonoBehaviour
{
    private SettingsCategorySwitcher _switcher;
    private readonly List<SettingsCategoryTab> _tabs = new List<SettingsCategoryTab>();
    private readonly List<Node> _all = new List<Node>();
    private readonly List<Node> _content = new List<Node>();
    private BackToMainMenuButton _toMenu;
    private SettingsPopupButton _close;
    private Collider2D _toMenuCol, _closeCol;

    private MenuPadNavigator.Hint _hClose, _hAdjust, _hPick, _hEnter, _hOk;
    private SpriteRenderer _fill;
    private static Sprite _px;
    private bool _built;

    private sealed class Node { public IWorldVolumeSlider slider; public DisplaySettingsOption option; public Transform t; }

    private enum Zone { Tab, Content, Back }
    private Zone _zone = Zone.Tab;
    private int _idx;
    private int _backIdx;   // 0＝返回菜單、1＝返回遊戲
    private bool _kbTouched;
    private int _openFrame;
    private SettingsCategorySwitcher.Category _builtCat = (SettingsCategorySwitcher.Category)(-1);

    private struct Rep { public int last; public float next; }
    private Rep _rx, _ry;

    private static TMP_Text FindText(Transform root, string trimmedLower)
    {
        foreach (TMP_Text t in root.GetComponentsInChildren<TMP_Text>(true))
            if (t.gameObject.name.Trim().ToLowerInvariant() == trimmedLower) return t;
        return null;
    }

    private void Awake()
    {
        _switcher = GetComponent<SettingsCategorySwitcher>();
        if (_switcher == null) return;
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

        _toMenu = GetComponentInChildren<BackToMainMenuButton>(true);
        if (_toMenu != null) _toMenuCol = _toMenu.GetComponent<Collider2D>();
        foreach (SettingsPopupButton b in GetComponentsInChildren<SettingsPopupButton>(true)) { _close = b; _closeCol = b.GetComponent<Collider2D>(); break; }

        // 灰塊
        if (_px == null)
        {
            Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            t.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
            t.Apply();
            _px = Sprite.Create(t, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
        }
        GameObject f = new GameObject("PadFocusFill");
        f.transform.SetParent(transform, false);
        _fill = f.AddComponent<SpriteRenderer>();
        _fill.sprite = _px;
        _fill.sortingOrder = 49;   // 在底圖(48)之上、按鈕／滑桿／文字(50 以上)之下
        f.SetActive(false);

        // 提示
        Sprite a = MenuPadNavigator.Crop("btn_A", new Rect(52, 38, 88, 80));
        Sprite x = MenuPadNavigator.Crop("btn_X", new Rect(52, 38, 88, 80));
        Sprite stick = MenuPadNavigator.Crop("stick_right", new Rect(50, 36, 116, 102));
        TMP_Text tmpl = FindText(transform, "text_setting_ui (back)");
        if (a == null || x == null || stick == null || tmpl == null) { Debug.LogWarning("【手把選單】遊戲內設定找不到提示素材，不顯示提示。"); _built = true; return; }
        _hClose = new MenuPadNavigator.Hint(tmpl, x, 0.42f, "返回", transform);
        _hAdjust = new MenuPadNavigator.Hint(tmpl, stick, 0.46f, "調整", transform);
        _hPick = new MenuPadNavigator.Hint(tmpl, a, 0.42f, "選擇", transform);
        _hEnter = new MenuPadNavigator.Hint(tmpl, a, 0.42f, "進入", transform);
        _hOk = new MenuPadNavigator.Hint(tmpl, a, 0.42f, "確定", transform);
        _built = true;
    }

    private void OnEnable()
    {
        _openFrame = Time.frameCount;
        _zone = Zone.Tab; _idx = 0; _backIdx = 1; _kbTouched = false;
        _builtCat = (SettingsCategorySwitcher.Category)(-1);
        _rx.last = DirX(); _ry.last = DirY(); _rx.next = _ry.next = Time.unscaledTime + 0.4f;
    }

    private void OnDisable() { HideAll(); }

    // ───────────── 輸入 ─────────────
    private static int Sign(float v) { return v > 0.5f ? 1 : (v < -0.5f ? -1 : 0); }
    private static int DirX()
    {
        int p = Sign(PadInput.MenuAxisX);
        if (p != 0) return p;
        return (Input.GetKey(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);
    }
    private static int DirY()
    {
        int p = Sign(PadInput.MenuAxisY);
        if (p != 0) return p;
        return (Input.GetKey(KeyCode.UpArrow) ? 1 : 0) - (Input.GetKey(KeyCode.DownArrow) ? 1 : 0);
    }
    private static int Step(ref Rep r, int dir, float delay, float rate)
    {
        if (dir == 0) { r.last = 0; return 0; }
        float now = Time.unscaledTime;
        if (dir != r.last) { r.last = dir; r.next = now + delay; return dir; }
        if (now >= r.next) { r.next = now + rate; return dir; }
        return 0;
    }

    private bool Active { get { return InputPrompt.IsPad || _kbTouched; } }

    private void Update()
    {
        if (!_built || _switcher == null) return;
        if (!PadInput.Connected) { HideAll(); return; }   // 沒接手把：完全不動
        if (_switcher.CurrentCategory != _builtCat) RebuildContent();
        bool fresh = Time.frameCount <= _openFrame;
        if (!fresh)
        {
            int dx = Step(ref _rx, DirX(), 0.35f, 0.06f);
            int dy = Step(ref _ry, DirY(), 0.4f, 0.16f);
            bool confirm = PadInput.MenuConfirmDown || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
            int tabStep = PadInput.MenuTabStep;
            if (dx != 0 || dy != 0 || confirm) { if (!InputPrompt.IsPad) _kbTouched = true; }
            if (tabStep != 0) SwitchCategory((int)_switcher.CurrentCategory + tabStep);
            else if (dx != 0 || dy != 0)
            {
                // ★1207 手把震動：焦點真的換位置才「喀」一下（滑桿調音量另外在 Move 裡震）
                Zone zBefore = _zone; int iBefore = _idx, bBefore = _backIdx;
                Move(dx, dy);
                if (zBefore != _zone || iBefore != _idx || bBefore != _backIdx) PadRumble.PlayUIPad(PadRumble.Settings.uiMove);
            }
            else if (confirm) Confirm();
        }
        UpdateVisuals();
    }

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
        PadRumble.PlayUIPad(PadRumble.Settings.uiMove);   // ★1207 手把震動：切分頁
    }

    private void Move(int dx, int dy)
    {
        int cat = (int)_switcher.CurrentCategory;
        if (_zone == Zone.Tab)
        {
            if (dy != 0)
            {
                int ni = cat - dy;
                if (ni < 0) return;
                if (ni > 2) { _zone = Zone.Back; return; }
                SwitchCategory(ni);
            }
            else if (dx > 0 && _content.Count > 0) { _zone = Zone.Content; _idx = 0; }
        }
        else if (_zone == Zone.Content)
        {
            if (_content.Count == 0) { _zone = Zone.Tab; return; }
            Node cur = _content[_idx];
            if (dx != 0 && cur.slider != null) { cur.slider.SetFromPad(Mathf.Clamp01(cur.slider.Value + dx * 0.05f)); PadRumble.PlayUIPad(PadRumble.Settings.uiSliderTick); return; }   // ★1207 手把震動：滑桿每一格
            Vector2 dir = dx != 0 ? new Vector2(dx, 0f) : new Vector2(0f, dy);
            int n = Neighbor(_idx, dir);
            if (n >= 0) _idx = n;
            else if (dy > 0 || dx < 0) _zone = Zone.Tab;
            else if (dy < 0) _zone = Zone.Back;
        }
        else
        {
            if (dx != 0) { _backIdx = dx < 0 ? 0 : 1; return; }
            if (dy > 0) { if (_content.Count > 0) { _zone = Zone.Content; _idx = _content.Count - 1; } else _zone = Zone.Tab; }
        }
    }

    private void Confirm()
    {
        if (_zone == Zone.Back)
        {
            if (_backIdx == 0) { if (_toMenu != null) { PadRumble.PlayUIPad(PadRumble.Settings.uiConfirm); _toMenu.BackToMenu(); } }   // ★1207 手把震動
            else if (_close != null) { PadRumble.PlayUIPad(PadRumble.Settings.uiBack); _close.SetPopupVisible(false); }
            return;
        }
        if (_zone == Zone.Tab) { if (_content.Count > 0) { _zone = Zone.Content; _idx = 0; } return; }
        if (_zone == Zone.Content && _idx < _content.Count)
        {
            DisplaySettingsOption o = _content[_idx].option;
            if (o == null) return;
            DisplaySettingsController c = o.GetComponentInParent<DisplaySettingsController>();
            if (c != null) { c.SelectOption(o); PadRumble.PlayUIPad(PadRumble.Settings.uiConfirm); }   // ★1207 手把震動：確定
        }
    }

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

    // ───────────── 畫面 ─────────────
    private static Bounds BoundsOf(Transform t)
    {
        Collider2D c = t.GetComponent<Collider2D>();
        if (c != null && c.enabled && c.bounds.size.x > 0.05f) return c.bounds;
        SpriteRenderer sr = t.GetComponent<SpriteRenderer>();
        if (sr != null) return sr.bounds;
        return new Bounds(t.position, new Vector3(1f, 0.5f, 0f));
    }

    /// <summary>滑桿那一列：把左邊名稱和右邊數字一起圈進去（寬度跟著 SETTING 目前的縮放）。</summary>
    private Bounds NodeBounds(Node n)
    {
        Bounds b = BoundsOf(n.t);
        if (n.slider != null)
        {
            float s = Mathf.Max(0.0001f, transform.lossyScale.x);
            float cy = b.center.y;
            float l = b.min.x - 1.55f * s, r = b.max.x + 1.1f * s;
            b = new Bounds(new Vector3((l + r) * 0.5f, cy, b.center.z), new Vector3(r - l, 0.7f * s, 0f));
        }
        return b;
    }

    private static Bounds Grow(Bounds b, float m) { b.Expand(new Vector3(m * 2f, m * 2f, 0f)); return b; }

    private void ShowFill(Bounds b)
    {
        if (_fill == null) return;
        Vector3 ps = transform.lossyScale;
        _fill.transform.position = new Vector3(b.center.x, b.center.y, transform.position.z);
        _fill.transform.localScale = new Vector3(b.size.x / Mathf.Max(0.0001f, ps.x), b.size.y / Mathf.Max(0.0001f, ps.y), 1f);
        Color c = MenuPadNavigator.FrameGray; c.a = 0.06f + 0.01f * Mathf.Sin(Time.unscaledTime * 3f);
        _fill.color = c;
        if (!_fill.gameObject.activeSelf) _fill.gameObject.SetActive(true);
    }

    private void HideAll()
    {
        if (_fill != null && _fill.gameObject.activeSelf) _fill.gameObject.SetActive(false);
        if (_hClose != null) _hClose.Show(false);
        if (_hAdjust != null) _hAdjust.Show(false);
        if (_hPick != null) _hPick.Show(false);
        if (_hEnter != null) _hEnter.Show(false);
        if (_hOk != null) _hOk.Show(false);
    }

    private void UpdateVisuals()
    {
        bool pad = InputPrompt.IsPad;
        HideAll();
        float s = Mathf.Max(0.0001f, transform.lossyScale.x);

        if (Active)
        {
            if (_zone == Zone.Back)
            {
                Collider2D col = _backIdx == 0 ? _toMenuCol : _closeCol;
                if (col != null) ShowFill(Grow(col.bounds, 0.05f * s));
            }
            else if (_zone == Zone.Tab)
            {
                int ci = (int)_switcher.CurrentCategory;
                if (ci >= 0 && ci < _tabs.Count) ShowFill(Grow(BoundsOf(_tabs[ci].transform), 0.04f * s));
            }
            else if (_idx < _content.Count) ShowFill(Grow(NodeBounds(_content[_idx]), 0.04f * s));
        }

        if (pad && _closeCol != null)
        {
            Bounds bb = _closeCol.bounds;
            float y = bb.center.y;
            if (_hClose != null) { _hClose.Place(bb.min.x - 0.12f * s, y, true); _hClose.Show(true); }
            MenuPadNavigator.Hint ctx = null;
            if (_zone == Zone.Back) ctx = _hOk;
            else if (_zone == Zone.Tab) ctx = _content.Count > 0 ? _hEnter : null;
            else if (_idx < _content.Count) ctx = _content[_idx].slider != null ? _hAdjust : _hPick;
            if (ctx != null) { ctx.Place(bb.min.x - 2.1f * s, y, true); ctx.Show(true); }
        }
    }
}
