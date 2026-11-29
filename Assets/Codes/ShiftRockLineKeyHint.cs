using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// ★1129 棉花堡方塊石頭（ShiftPushRock）上方的「按住 Shift 抓石頭」線條畫動畫
/// （取代貼紙風的 WorldKeyPrompt 方塊石頭提示；照翊安的 CrateLineKeyHint／BoulderLineKeyHint 做法，畫面共用 LineKeyHintView）。
///
///   ・三個小箭頭往下流進 SHIFT 鍵 → 鍵按下去（壓扁、柔光閃一下）→ 彈回，一圈約 1.2 秒。
///   ・放在石頭頂上方（用碰撞框），石頭被拖著走時跟著它；玩家走到附近才淡入，離開淡出。
///   ・她抓著石頭、已經按住 Shift（手把 X）、播過場時很快收起來；放手後（還在附近）會再出現。
///   ・石頭不用按 Shift 就能推（requireShift 關掉）＝不用教，不出現。
///   ・鍵鼠顯示 SHIFT 鍵帽；手把顯示 X 圓鈕（依 InputPrompt.IsPad 即時切換）。
///   ・線色：素材是奶白色，可用 inkColor 染色（useInk）；棉花堡背景亮，預設染成深色線（跟廢墟巨石提示一樣的做法）。
///
/// 不用手掛：場景載入時自動裝（場景裡有 ShiftPushRock 才裝）。
/// 總開關：ShiftRockLineKeyHint.Enabled＝false → 這個提示不出現，WorldKeyPromptDirector 會恢復貼紙方塊石頭提示。
/// 素材：Assets/Resources/Hints/CrateKey_Shift_up／_down、CrateKey_X_up／_down，小箭頭共用 CandleKey_chevron.png
/// </summary>
public class ShiftRockLineKeyHint : MonoBehaviour
{
    /// <summary>總開關。</summary>
    public static bool Enabled = true;

    /// <summary>這顆方塊石頭是不是由這個線條畫動畫負責（WorldKeyPromptDirector 用它避免重複提示）。</summary>
    public static bool Handles(ShiftPushRock rock)
    {
        return Enabled && rock != null;
    }

    // 奶白素材的平均色（CrateKey／CandleKey 系列 PNG 實測 232,224,210），拿來換算染色
    private static readonly Color CreamArt = new Color(232f / 255f, 224f / 255f, 210f / 255f, 1f);

    // ── 可調參數 ──
    [Header("大小與位置")]
    [Tooltip("鍵盤 SHIFT 鍵圖在世界裡的寬度（公尺）")]
    public float keyWidth = 2.0f;
    [Tooltip("手把 X 圓鈕在世界裡的寬度（公尺）")]
    public float padKeyWidth = 1.15f;
    [Tooltip("三個小箭頭的寬度（公尺）")]
    public float chevronWidth = 0.5f;
    [Tooltip("提示底部離石頭頂（碰撞框最上緣）多高（公尺）")]
    public float lift = 0.9f;

    [Header("出現／消失")]
    [Tooltip("玩家左右離石頭多近才開始淡入（公尺）；到這個距離的 70% 內完全出現")]
    public float range = 7f;
    [Tooltip("玩家跟石頭上下差超過這麼多就不出現（不同層）")]
    public float verticalRange = 4.5f;
    [Tooltip("淡入淡出秒數")]
    public float fadeSeconds = 0.35f;
    [Tooltip("抓著石頭、按住 Shift、過場時收起來的秒數（要很快）")]
    public float hideSeconds = 0.12f;
    [Tooltip("打勾＝她已經按住 Shift（或手把 X）就先收起來，放開又在附近會再出現")]
    public bool hideWhileKeyHeld = true;

    [Header("動畫（一圈秒數，跟鏡箱提示一樣）")]
    public float cycleSeconds = 1.2f;
    public float pressAt = 0.78f;
    public float pressSeconds = 0.18f;
    public Vector2 pressSquash = new Vector2(1.04f, 0.94f);
    public float bobAmplitude = 0.05f;

    [Header("線色")]
    [Tooltip("打勾＝把奶白線染成 inkColor（亮背景用）；取消＝維持奶白線（暗背景用）")]
    public bool useInk = true;
    public Color inkColor = new Color(40f / 255f, 34f / 255f, 50f / 255f, 1f);

    [Header("柔光（調成 0 就沒有光暈）")]
    public Color glowColor = new Color(1f, 0.97f, 0.9f, 1f);
    [Range(0f, 1f)] public float glowIdle = 0.38f;
    [Range(0f, 1f)] public float glowPress = 0.62f;
    public float glowScale = 2.0f;

    [Header("圖層（跟鏡箱／燭火／巨石提示同一層級）")]
    public int sortingOrder = 9400;

    private class Item
    {
        public ShiftPushRock rock;
        public Collider col;
        public LineKeyHintView view;
    }

    private readonly List<Item> _items = new List<Item>();
    private readonly HashSet<ShiftPushRock> _known = new HashSet<ShiftPushRock>();
    private PlayerMovement _pm;
    private float _nextLookup;

    // ═══════════════════════════ 啟動 ═══════════════════════════

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Install(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        Install(scene);
    }

    private static void Install(Scene scene)
    {
        if (!Enabled || !scene.IsValid()) return;
        bool has = false;
        foreach (ShiftPushRock r in FindObjectsByType<ShiftPushRock>(FindObjectsInactive.Include))
            if (r != null && r.gameObject.scene == scene) { has = true; break; }
        if (!has) return;
        foreach (ShiftRockLineKeyHint d in FindObjectsByType<ShiftRockLineKeyHint>(FindObjectsInactive.Include))
            if (d.gameObject.scene == scene) return;
        GameObject host = new GameObject("[方塊石頭按鍵線條畫]");
        SceneManager.MoveGameObjectToScene(host, scene);
        ShiftRockLineKeyHint h = host.AddComponent<ShiftRockLineKeyHint>();
        h.StartCoroutine(h.Run());
    }

    private IEnumerator Run()
    {
        yield return new WaitForSecondsRealtime(0.6f);
        Scan();
        yield return new WaitForSecondsRealtime(4f);
        Scan();
        yield return new WaitForSecondsRealtime(10f);
        Scan();
    }

    private void Scan()
    {
        if (!Enabled) return;
        int n = 0;
        foreach (ShiftPushRock r in FindObjectsByType<ShiftPushRock>(FindObjectsInactive.Exclude))
        {
            if (r == null || !_known.Add(r)) continue;
            Item it = new Item();
            it.rock = r;
            it.col = r.GetComponent<Collider>();
            it.view = new LineKeyHintView(transform, "[方塊石頭提示]", "CrateKey_Shift", "CrateKey_X", "【方塊石頭按鍵提示】", Random.Range(0f, cycleSeconds));
            _items.Add(it);
            n++;
        }
        if (n > 0) Debug.Log("【方塊石頭按鍵提示】★1129 " + gameObject.scene.name + "：" + n + " 顆方塊石頭上方裝了按 Shift 線條畫動畫");
    }

    // ═══════════════════════════ 每幀 ═══════════════════════════

    private Vector3 Anchor(Item it)
    {
        Transform t = it.rock.transform;
        if (it.col != null && it.col.enabled)
        {
            Bounds b = it.col.bounds;
            return new Vector3(b.center.x, b.max.y + lift, t.position.z - 0.5f);
        }
        return new Vector3(t.position.x, t.position.y + 1.5f + lift, t.position.z - 0.5f);
    }

    private static bool IsGrabbed(ShiftPushRock r)
    {
        Transform p = r.transform.parent;
        return p != null && p.GetComponentInParent<PlayerMovement>() != null;
    }

    private static bool GrabKeyHeld()
    {
        return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) || PadInput.GrabHeld;
    }

    private void LateUpdate()
    {
        if (!Enabled)
        {
            foreach (Item it in _items) it.view.SetAll();
            return;
        }

        if (_pm == null && Time.unscaledTime >= _nextLookup)
        {
            _nextLookup = Time.unscaledTime + 0.5f;
            _pm = FindAnyObjectByType<PlayerMovement>();
        }

        bool pad = InputPrompt.IsPad;
        bool cutscene = PlayerMovement.IsHardCutsceneLocked || (_pm != null && _pm.isCutsceneFrozen);
        bool keyHeld = hideWhileKeyHeld && GrabKeyHeld();
        Camera cam = Camera.main;

        for (int i = _items.Count - 1; i >= 0; i--)
        {
            Item it = _items[i];
            if (it.rock == null)
            {
                it.view.Destroy();
                _items.RemoveAt(i);
                continue;
            }
            UpdateItem(it, pad, cutscene, keyHeld, cam);
        }
    }

    private void UpdateItem(Item it, bool pad, bool cutscene, bool keyHeld, Camera cam)
    {
        ShiftPushRock r = it.rock;

        // 要不要出現：玩家近、她沒在抓石頭、沒按著 Shift、石頭真的要按 Shift 才推得動、沒在過場
        bool hide = !r.gameObject.activeInHierarchy || !r.NeedsShift || IsGrabbed(r) || keyHeld || cutscene;
        float want = 0f;
        if (!hide && _pm != null)
        {
            Vector3 rp = r.transform.position;
            Vector3 pp = _pm.transform.position;
            float dx = Mathf.Abs(pp.x - rp.x);
            float dy = Mathf.Abs(pp.y - rp.y);
            if (dy <= verticalRange)
                want = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(range * 0.7f, range, dx));
        }

        if (!it.view.UpdatePresence(want, hide, fadeSeconds, hideSeconds)) return;
        it.view.Draw(MakeStyle(pad), pad, Anchor(it), cam);
    }

    private LineKeyHintView.Style MakeStyle(bool pad)
    {
        LineKeyHintView.Style st = new LineKeyHintView.Style();
        st.keyWidth = pad ? padKeyWidth : keyWidth;
        st.chevronWidth = chevronWidth;
        st.cycleSeconds = cycleSeconds;
        st.pressAt = pressAt;
        st.pressSeconds = pressSeconds;
        st.pressSquash = pressSquash;
        st.bobAmplitude = bobAmplitude;
        st.glowColor = glowColor;
        st.glowIdle = glowIdle;
        st.glowPress = glowPress;
        st.glowScale = glowScale;
        st.sortingOrder = sortingOrder;
        if (useInk)
        {
            st.useTint = true;
            st.tint = new Color(
                Mathf.Clamp01(inkColor.r / CreamArt.r),
                Mathf.Clamp01(inkColor.g / CreamArt.g),
                Mathf.Clamp01(inkColor.b / CreamArt.b),
                1f);
        }
        return st;
    }
}
