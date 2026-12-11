using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// ★1211 打開遊戲時的開場動畫（約 10 秒，任意鍵可跳過）：
///   全黑 →「建議打開聲音」→ 一顆光球從黑暗裡飄進來、亮開 → 手寫「育言／我一直都在」→ 淡入主選單。
///
/// 只在「遊戲一打開就是主選單」時播一次；從關卡回主選單不會再播。
/// 蓋在主選單上面，播放期間主選單不收輸入（Blocking），音樂先靜音、淡出時才接上。
/// 關掉：把下面的 Enabled 改成 false。
/// </summary>
public class GameIntro : MonoBehaviour
{
    const bool Enabled = true;

    /// <summary>開場還在畫面上：主選單看到這個是 true 就先不處理按鍵和點擊。</summary>
    public static bool Blocking { get; private set; }

    const float TipIn = 0.5f, TipOut = 3.1f;
    const float OrbIn = 3.4f, Flare = 5.7f;
    const float TitleIn = 5.9f, SubIn = 6.9f;
    const float EndAt = 9.4f, EndFade = 1.2f, SkipFade = 0.5f;

    float _t, _fadeFrom = -1f, _fadeLen = EndFade;
    CanvasGroup _group;
    Image _glow, _core;
    TMP_Text _tip, _tip2, _title, _sub;
    AudioSource _audio;
    readonly List<RectTransform> _motes = new List<RectTransform>();
    readonly Dictionary<AudioSource, float> _others = new Dictionary<AudioSource, float>();
    readonly List<Object> _temp = new List<Object>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Blocking = false;
        if (!Enabled || SceneManager.GetActiveScene().name != "MainMenuScene") return;
        Blocking = true;
        new GameObject("[開場動畫]").AddComponent<GameIntro>();
    }

    void Start()
    {
        try { Build(); }
        catch (System.Exception e)
        {
            Debug.LogWarning("【開場動畫】建立失敗，直接進主選單：" + e);
            Destroy(gameObject);
            return;
        }
        AudioClip clip = Resources.Load<AudioClip>("Sfx/Intro_Opening");
        if (clip != null)
        {
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.clip = clip;
            _audio.spatialBlend = 0f;
            _audio.ignoreListenerPause = true;
            _audio.Play();
        }
    }

    void Update()
    {
        if (_group == null) return;
        _t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);   // 剛打開時第一幀很長，不能讓開場直接跳掉一段

        if (_fadeFrom < 0f)
        {
            if (_t > 0.4f && AnyPressed()) { _fadeFrom = _t; _fadeLen = SkipFade; }
            else if (_t >= EndAt) _fadeFrom = _t;
        }
        float fade = _fadeFrom < 0f ? 0f : Mathf.Clamp01((_t - _fadeFrom) / _fadeLen);

        HandleOtherAudio(fade);
        Animate();
        _group.alpha = 1f - Smooth(fade);
        if (_audio != null && _fadeFrom >= 0f && _fadeLen == SkipFade) _audio.volume = 1f - fade;

        // 淡完、而且跳過用的那顆鍵放開了，才把輸入還給主選單（不然跳過那一下會順便按到「開始」）
        if (fade >= 1f && !AnyHeld()) Destroy(gameObject);
    }

    static bool AnyPressed()
    {
        if (Input.anyKeyDown) return true;
        Gamepad p = Gamepad.current;
        return p != null && (p.buttonSouth.wasPressedThisFrame || p.buttonEast.wasPressedThisFrame || p.buttonWest.wasPressedThisFrame
                             || p.buttonNorth.wasPressedThisFrame || p.startButton.wasPressedThisFrame);
    }

    static bool AnyHeld()
    {
        if (Input.anyKey) return true;
        Gamepad p = Gamepad.current;
        return p != null && (p.buttonSouth.isPressed || p.buttonEast.isPressed || p.buttonWest.isPressed || p.buttonNorth.isPressed || p.startButton.isPressed);
    }

    /// <summary>主選單的音樂已經在背後開始放：開場期間靜音，淡出時跟著畫面淡入。</summary>
    void HandleOtherAudio(float fade)
    {
        foreach (AudioSource a in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
            if (a != _audio && !_others.ContainsKey(a) && !a.mute) _others.Add(a, a.volume);
        foreach (KeyValuePair<AudioSource, float> kv in _others)
        {
            if (kv.Key == null) continue;
            kv.Key.mute = _fadeFrom < 0f;
            if (_fadeFrom >= 0f) kv.Key.volume = kv.Value * fade;
        }
    }

    void OnDestroy()
    {
        foreach (KeyValuePair<AudioSource, float> kv in _others)
            if (kv.Key != null) { kv.Key.mute = false; kv.Key.volume = kv.Value; }
        foreach (Object o in _temp) if (o != null) Destroy(o);
        Blocking = false;
    }

    // ── 動畫 ──

    static float Smooth(float u) { return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u)); }
    float Ramp(float from, float seconds) { return Smooth((_t - from) / seconds); }

    void Animate()
    {
        float tip = Ramp(TipIn, 0.9f) * (1f - Ramp(TipOut - 0.7f, 0.7f));
        SetAlpha(_tip, tip);
        SetAlpha(_tip2, Ramp(TipIn + 0.5f, 0.9f) * (1f - Ramp(TipOut - 0.7f, 0.7f)) * 0.8f);

        // 光球：從左下的黑暗裡飄上來，停在標題上方；亮開一下，再安靜地呼吸
        float fly = Ramp(OrbIn, Flare - OrbIn);
        Vector2 a = new Vector2(-760f, -330f), b = new Vector2(-120f, -260f), c = new Vector2(0f, 285f);
        Vector2 pos = Vector2.Lerp(Vector2.Lerp(a, b, fly), Vector2.Lerp(b, c, fly), fly);
        pos += new Vector2(Mathf.Sin(_t * 2.3f) * 16f, Mathf.Sin(_t * 3.1f) * 12f) * (1f - fly * 0.7f);
        float flare = Mathf.Exp(-Mathf.Pow((_t - Flare - 0.15f) / 0.38f, 2f));
        float breathe = 1f + Mathf.Sin(_t * 2f) * 0.07f;
        float seen = Ramp(OrbIn, 1.2f);
        _glow.rectTransform.anchoredPosition = pos;
        _core.rectTransform.anchoredPosition = pos;
        _glow.rectTransform.sizeDelta = Vector2.one * ((220f + 260f * fly) * breathe + 850f * flare);
        _core.rectTransform.sizeDelta = Vector2.one * ((34f + 20f * fly) * breathe + 60f * flare);
        _glow.color = new Color(1f, 0.67f, 0.32f, seen * (0.42f + 0.1f * flare));
        _core.color = new Color(1f, 0.93f, 0.78f, seen);

        float title = Ramp(TitleIn, 1.4f);
        SetAlpha(_title, title);
        _title.rectTransform.anchoredPosition = new Vector2(0f, -45f - 22f * (1f - title));
        _title.characterSpacing = Mathf.Lerp(34f, 12f, Smooth((_t - TitleIn) / 2.6f));
        SetAlpha(_sub, Ramp(SubIn, 1.2f));

        for (int i = 0; i < _motes.Count; i++)
        {
            float life = Mathf.Repeat(_t * (0.07f + (i % 5) * 0.012f) + i * 0.137f, 1f);
            float x = Mathf.Repeat(i * 0.618034f, 1f) * 1900f - 950f + Mathf.Sin(_t * 0.7f + i) * 30f;
            _motes[i].anchoredPosition = new Vector2(x, -560f + life * 900f);
            _motes[i].GetComponent<Image>().color = new Color(1f, 0.74f, 0.42f, Mathf.Sin(life * Mathf.PI) * 0.45f * Ramp(1.5f, 2.5f));
        }
    }

    static void SetAlpha(TMP_Text t, float a) { Color c = t.color; c.a = a; t.color = c; }

    // ── 建畫面 ──

    void Build()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        gameObject.AddComponent<GraphicRaycaster>();   // 擋住滑鼠點到後面的按鈕
        _group = gameObject.AddComponent<CanvasGroup>();

        Image black = NewImage("black", null);
        black.color = new Color(0.012f, 0.011f, 0.01f, 1f);
        black.raycastTarget = true;
        RectTransform r = black.rectTransform;
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.sizeDelta = Vector2.zero;

        Sprite soft = RadialSprite(2.4f);
        Sprite dot = RadialSprite(0.7f);
        for (int i = 0; i < 26; i++)
        {
            Image m = NewImage("mote", dot);
            m.color = Color.clear;
            m.rectTransform.sizeDelta = Vector2.one * (5f + (i % 4) * 2.5f);
            _motes.Add(m.rectTransform);
        }
        _glow = NewImage("glow", soft);
        _core = NewImage("core", dot);
        _glow.color = _core.color = Color.clear;

        Font src = Resources.Load<Font>("Fonts/ChenYuluoyan-2.0-Thin");
        TMP_FontAsset font = src != null
            ? TMP_FontAsset.CreateFontAsset(src, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true)
            : TMP_Settings.defaultFontAsset;

        Color paper = new Color(0.93f, 0.89f, 0.81f, 0f);
        // 提示字要好讀：用霞鶩文楷（字型放在 Assets/Fonts，靠這個 prefab 帶進來）；標題維持手寫體
        GameObject holder = Resources.Load<GameObject>("Fonts/IntroTipFont");
        TMP_Text held = holder != null ? holder.GetComponent<TMP_Text>() : null;
        TMP_FontAsset readable = held != null && held.font != null ? held.font : font;
        _tip = NewText(readable, "建議打開聲音", 76f, paper, new Vector2(0f, 40f));
        _tip2 = NewText(readable, "本作品包含產後憂鬱相關的情緒內容", 44f, paper, new Vector2(0f, -70f));
        _tip.characterSpacing = 8f;
        _tip2.characterSpacing = 4f;
        _title = NewText(font, "育言", 270f, paper, new Vector2(0f, -45f));
        _sub = NewText(font, "我一直都在", 84f, paper, new Vector2(0f, -265f));
        _sub.characterSpacing = 28f;
    }

    Image NewImage(string name, Sprite sprite)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(transform, false);
        Image img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.raycastTarget = false;
        return img;
    }

    TMP_Text NewText(TMP_FontAsset font, string text, float size, Color color, Vector2 pos)
    {
        GameObject go = new GameObject("text");
        go.transform.SetParent(transform, false);
        TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.raycastTarget = false;
        t.rectTransform.sizeDelta = new Vector2(1800f, size * 1.5f);
        t.rectTransform.anchoredPosition = pos;
        return t;
    }

    Sprite RadialSprite(float falloff)
    {
        const int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        Color[] px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f) / size * 2f - 1f, ny = (y + 0.5f) / size * 2f - 1f;
                float a = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(nx * nx + ny * ny)), falloff);
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        tex.SetPixels(px);
        tex.Apply();
        Sprite sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        _temp.Add(tex);
        _temp.Add(sp);
        return sp;
    }
}
