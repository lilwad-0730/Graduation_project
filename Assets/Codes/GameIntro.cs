using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// ★1211 打開遊戲時的開場動畫（約 13 秒，不能跳過）：
///   全黑 →「建議打開聲音」→ 一顆光球從黑暗裡飄進來 → 停下來收成「言」下面的金色圓圈、盪出漣漪
///   →「言」的四條線像聲音一樣由下往上傳出去 →「育」的手臂張開、抱住寶寶輕輕搖
///   →「我」先亮、「一直都在」一個字一個字跟上 → 一道光掃過 LOGO → 淡入主選單。
///
/// LOGO 拆好的圖層在 Resources/IntroLogo。配樂 Resources/Sfx/Intro_Opening.wav 的時間點跟下面的常數對齊。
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
    const float OrbIn = 3.2f, Land = 5.0f;
    const float BarsIn = 5.55f, BarGap = 0.25f;
    const float ArmsIn = 6.7f, BodyIn = 6.95f, BabyIn = 7.4f;
    const float MeIn = 8.25f, WordsIn = 8.8f, WordGap = 0.2f, EnglishIn = 9.8f;
    const float SweepIn = 10.25f, SweepLen = 0.95f;
    const float EndAt = 11.9f, EndFade = 1.5f;

    const float LogoScale = 0.56f;                       // 圖層原始像素 → 畫面（1920×1080）
    static readonly Vector2 LogoCenter = new Vector2(0f, 10f);

    // 每個圖層：檔名、中心位置、大小（LOGO 原圖的像素，裁圖時量出來的）
    static readonly string[] Names = { "ring", "bar4", "bar3", "bar2", "bar1", "arms", "body", "baby", "w0", "w1", "w2", "w3", "w4", "en" };
    static readonly Vector4[] Rects =
    {
        new Vector4(372.2f, -17f, 307, 303),
        new Vector4(372.2f, 188.5f, 437, 94), new Vector4(372.2f, 285f, 437, 93), new Vector4(379.2f, 384.5f, 685, 106), new Vector4(372.7f, 477.5f, 394, 98),
        new Vector4(-401.8f, 473.5f, 627, 240), new Vector4(-388.3f, 43.5f, 546, 434), new Vector4(-393.3f, 326.5f, 342, 150),
        new Vector4(-403.3f, -370f, 152, 151), new Vector4(-207.8f, -370f, 149, 151), new Vector4(-10.3f, -370f, 150, 151), new Vector4(188.2f, -370f, 145, 151), new Vector4(385.2f, -370f, 151, 151),
        new Vector4(0f, -558f, 1125, 110),
    };

    class Part { public Image img; public RectTransform r, shine; public Image shineImg; public Vector2 home; }

    float _t, _fadeFrom = -1f;
    CanvasGroup _group, _stage;                          // _stage = 黑底以外的所有東西
    RectTransform _stageRect;
    Image _glow, _core, _wave, _wave2, _meGlow;
    TMP_Text _tip, _tip2;
    AudioSource _audio;
    Material _add;
    readonly Dictionary<string, Part> _logo = new Dictionary<string, Part>();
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

        if (_fadeFrom < 0f && _t >= EndAt) _fadeFrom = _t;
        float fade = _fadeFrom < 0f ? 0f : Mathf.Clamp01((_t - _fadeFrom) / EndFade);

        HandleOtherAudio(fade);
        Animate();
        // 先讓大 LOGO 淡掉，再把黑幕拉開，才不會跟主選單的 LOGO 疊在一起
        _stage.alpha = 1f - Smooth(fade / 0.45f);
        _stageRect.localScale = Vector3.one * (1f + 0.05f * Smooth(fade / 0.45f));
        _group.alpha = 1f - Smooth((fade - 0.4f) / 0.6f);

        // 淡完、而且沒有鍵按著，才把輸入還給主選單（不然按著的那一下會順便按到「開始」）
        if (fade >= 1f && !AnyHeld()) Destroy(gameObject);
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
    static float EaseOut(float u) { return 1f - Mathf.Pow(1f - Mathf.Clamp01(u), 3f); }
    float Ramp(float from, float seconds) { return Smooth((_t - from) / seconds); }

    void Animate()
    {
        float tip = Ramp(TipIn, 0.9f) * (1f - Ramp(TipOut - 0.7f, 0.7f));
        SetAlpha(_tip, tip);
        SetAlpha(_tip2, Ramp(TipIn + 0.5f, 0.9f) * (1f - Ramp(TipOut - 0.7f, 0.7f)) * 0.8f);

        AnimateOrb();
        AnimateYan();
        AnimateYu();
        AnimateWords();
        AnimateSweep();

        for (int i = 0; i < _motes.Count; i++)
        {
            float life = Mathf.Repeat(_t * (0.07f + (i % 5) * 0.012f) + i * 0.137f, 1f);
            float x = Mathf.Repeat(i * 0.618034f, 1f) * 1900f - 950f + Mathf.Sin(_t * 0.7f + i) * 30f;
            _motes[i].anchoredPosition = new Vector2(x, -560f + life * 900f);
            _motes[i].GetComponent<Image>().color = new Color(1f, 0.74f, 0.42f, Mathf.Sin(life * Mathf.PI) * 0.40f * Ramp(1.5f, 2.5f));
        }
    }

    /// <summary>光球從左下飄進來，停在「言」下面，收成金色圓圈。</summary>
    void AnimateOrb()
    {
        Vector2 ringAt = _logo["ring"].home;
        float fly = Ramp(OrbIn, Land - OrbIn);
        Vector2 a = new Vector2(-820f, -300f), b = new Vector2(-80f, -470f);
        Vector2 pos = Vector2.Lerp(Vector2.Lerp(a, b, fly), Vector2.Lerp(b, ringAt, fly), fly);
        pos += new Vector2(Mathf.Sin(_t * 2.3f) * 16f, Mathf.Sin(_t * 3.1f) * 12f) * (1f - fly);
        float seen = Ramp(OrbIn, 0.9f);
        float landed = Ramp(Land, 0.5f);
        float flare = Mathf.Exp(-Mathf.Pow((_t - Land - 0.08f) / 0.22f, 2f));
        float breathe = 1f + Mathf.Sin(_t * 2f) * 0.06f;

        _glow.rectTransform.anchoredPosition = pos;
        _core.rectTransform.anchoredPosition = pos;
        _glow.rectTransform.sizeDelta = Vector2.one * (Mathf.Lerp(230f + 120f * fly, 430f, landed) * breathe + 520f * flare);
        _core.rectTransform.sizeDelta = Vector2.one * ((36f + 30f * fly) * breathe + 120f * flare);
        _glow.color = new Color(1f, 0.70f, 0.34f, seen * Mathf.Lerp(0.45f, 0.20f, landed) + 0.2f * flare);
        _core.color = new Color(1f, 0.93f, 0.78f, seen * (1f - Ramp(Land, 0.3f)));

        // 圓圈：從光球裡撐開、收到定位
        Part ring = _logo["ring"];
        float k = Mathf.Clamp01((_t - Land + 0.05f) / 0.65f);
        float back = 1f + 2.2f * Mathf.Pow(k - 1f, 3f) + 1.2f * Mathf.Pow(k - 1f, 2f);
        ring.r.localScale = Vector3.one * Mathf.Lerp(0.2f, 1f, back);
        ring.img.color = new Color(1f, 1f, 1f, Mathf.Clamp01(k * 3f));

        Ripple(_wave, ringAt, Land + 0.05f, 1.4f, 1100f, 0.55f);
        Ripple(_wave2, ringAt, Land + 0.35f, 1.5f, 800f, 0.30f);
    }

    void Ripple(Image img, Vector2 at, float start, float len, float size, float alpha)
    {
        float k = (_t - start) / len;
        if (k <= 0f || k >= 1f) { img.color = Color.clear; return; }
        img.rectTransform.anchoredPosition = at;
        img.rectTransform.sizeDelta = Vector2.one * Mathf.Lerp(150f, size, EaseOut(k));
        img.color = new Color(1f, 0.84f, 0.52f, alpha * (1f - k) * (1f - k));
    }

    /// <summary>「言」的四條線：從圓圈往上一條一條傳出去。</summary>
    void AnimateYan()
    {
        Vector2 ringAt = _logo["ring"].home;
        string[] bars = { "bar4", "bar3", "bar2", "bar1" };
        for (int i = 0; i < bars.Length; i++)
        {
            Part p = _logo[bars[i]];
            float k = Mathf.Clamp01((_t - (BarsIn + i * BarGap)) / 0.6f);
            float e = EaseOut(k);
            p.r.anchoredPosition = Vector2.Lerp(new Vector2(p.home.x, ringAt.y + 55f), p.home, e);
            p.r.localScale = new Vector3(Mathf.Lerp(0.15f, 1f, e) * (1f + 0.05f * Mathf.Sin(k * Mathf.PI)), 1f, 1f);
            p.img.color = new Color(1f, 1f, 1f, Mathf.Clamp01(k * 2.2f));
        }
    }

    /// <summary>「育」：手臂張開落下來，身體浮上來，最後寶寶出現在懷裡，輕輕搖兩下。</summary>
    void AnimateYu()
    {
        Part arms = _logo["arms"], body = _logo["body"], baby = _logo["baby"];

        float a = EaseOut((_t - ArmsIn) / 0.8f);
        arms.r.anchoredPosition = arms.home + new Vector2(0f, 34f * (1f - a));
        arms.r.localScale = new Vector3(Mathf.Lerp(0.72f, 1f, a), 1f, 1f);
        arms.img.color = new Color(1f, 1f, 1f, Ramp(ArmsIn, 0.6f));

        float b = EaseOut((_t - BodyIn) / 0.8f);
        body.r.anchoredPosition = body.home + new Vector2(0f, -30f * (1f - b));
        body.img.color = new Color(1f, 1f, 1f, Ramp(BodyIn, 0.7f));

        float since = Mathf.Max(0f, _t - BabyIn);
        float rock = Mathf.Sin(since * 4.6f) * 9f * Mathf.Exp(-since * 1.15f);
        float c = EaseOut((_t - BabyIn) / 0.7f);
        baby.r.localRotation = Quaternion.Euler(0f, 0f, rock);
        baby.r.anchoredPosition = baby.home + new Vector2(rock * 0.9f, 18f * (1f - c));
        baby.r.localScale = Vector3.one * Mathf.Lerp(0.75f, 1f, c);
        baby.img.color = new Color(1f, 1f, 1f, Ramp(BabyIn, 0.6f));
    }

    void AnimateWords()
    {
        for (int i = 0; i < 5; i++)
        {
            Part p = _logo["w" + i];
            float start = i == 0 ? MeIn : WordsIn + (i - 1) * WordGap;
            float k = Ramp(start, 0.55f);
            p.r.anchoredPosition = p.home + new Vector2(0f, -16f * (1f - EaseOut((_t - start) / 0.55f)));
            p.r.localScale = Vector3.one * (i == 0 ? 1f + 0.22f * Mathf.Exp(-Mathf.Pow((_t - MeIn - 0.3f) / 0.22f, 2f)) : 1f);
            p.img.color = new Color(1f, 1f, 1f, k);
        }
        // 「我」亮起來的那一下，背後有一點暖光
        float glow = Mathf.Exp(-Mathf.Pow((_t - MeIn - 0.35f) / 0.45f, 2f));
        _meGlow.rectTransform.anchoredPosition = _logo["w0"].home;
        _meGlow.color = new Color(1f, 0.72f, 0.34f, 0.40f * glow * Ramp(MeIn - 0.1f, 0.3f));

        Part en = _logo["en"];
        en.img.color = new Color(1f, 1f, 1f, Ramp(EnglishIn, 0.9f));
        en.r.localScale = new Vector3(Mathf.Lerp(1.07f, 1f, EaseOut((_t - EnglishIn) / 1.6f)), 1f, 1f);
    }

    /// <summary>一道光從左掃到右，只亮在字上面。</summary>
    void AnimateSweep()
    {
        float k = Mathf.Clamp01((_t - SweepIn) / SweepLen);
        float x = Mathf.Lerp(-720f, 720f, Smooth(k));
        float a = Mathf.Sin(k * Mathf.PI);
        foreach (Part p in _logo.Values)
        {
            if (p.shine == null) continue;
            p.shine.anchoredPosition = new Vector2(x - p.r.anchoredPosition.x + p.r.anchoredPosition.y * 0.25f, 0f);
            p.shineImg.color = new Color(1f, 0.98f, 0.92f, a);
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

        Shader sh = Resources.Load<Shader>("Shaders/EggAdditive");   // 發光疊加用
        if (sh != null && sh.isSupported)
        {
            _add = new Material(sh);
            _temp.Add(_add);
        }

        Image black = NewImage("black", null);
        black.color = new Color(0.014f, 0.016f, 0.032f, 1f);
        black.raycastTarget = true;
        RectTransform r = black.rectTransform;
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.sizeDelta = Vector2.zero;

        GameObject stage = new GameObject("stage", typeof(RectTransform));
        stage.transform.SetParent(transform, false);
        _stage = stage.AddComponent<CanvasGroup>();
        _stageRect = (RectTransform)stage.transform;
        _stageRect.anchorMin = Vector2.zero;
        _stageRect.anchorMax = Vector2.one;
        _stageRect.sizeDelta = Vector2.zero;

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
        _meGlow = NewImage("meGlow", soft);
        _meGlow.rectTransform.sizeDelta = Vector2.one * 300f;
        Sprite ripple = RippleSprite();
        _wave = NewImage("wave", ripple);
        _wave2 = NewImage("wave2", ripple);
        _glow.color = _meGlow.color = _wave.color = _wave2.color = Color.clear;

        Sprite stripe = StripeSprite();
        for (int i = 0; i < Names.Length; i++)
        {
            Sprite s = Resources.Load<Sprite>("IntroLogo/" + Names[i]);
            if (s == null) throw new System.Exception("找不到 LOGO 圖層 " + Names[i]);
            Part p = new Part { img = NewImage(Names[i], s) };
            p.r = p.img.rectTransform;
            p.home = new Vector2(Rects[i].x, Rects[i].y) * LogoScale + LogoCenter;
            p.r.sizeDelta = new Vector2(Rects[i].z, Rects[i].w) * LogoScale;
            p.r.anchoredPosition = p.home;
            p.img.color = Color.clear;
            if (_add != null && Names[i] != "en")
            {
                p.img.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                GameObject go = new GameObject("shine");
                go.transform.SetParent(p.r, false);
                p.shineImg = go.AddComponent<Image>();
                p.shineImg.sprite = stripe;
                p.shineImg.material = _add;
                p.shineImg.raycastTarget = false;
                p.shineImg.color = Color.clear;
                p.shine = p.shineImg.rectTransform;
                p.shine.sizeDelta = new Vector2(190f, 700f);
                p.shine.localRotation = Quaternion.Euler(0f, 0f, -18f);
            }
            _logo[Names[i]] = p;
        }

        _core = NewImage("core", dot);
        _core.color = Color.clear;

        // 提示字要好讀：用霞鶩文楷（字型放在 Assets/Fonts，靠這個 prefab 帶進來）
        GameObject holder = Resources.Load<GameObject>("Fonts/IntroTipFont");
        TMP_Text held = holder != null ? holder.GetComponent<TMP_Text>() : null;
        TMP_FontAsset readable = held != null && held.font != null ? held.font : TMP_Settings.defaultFontAsset;
        Color paper = new Color(0.93f, 0.89f, 0.81f, 0f);
        _tip = NewText(readable, "建議打開聲音", 76f, paper, new Vector2(0f, 40f));
        _tip2 = NewText(readable, "本作品包含產後憂鬱相關的情緒內容", 44f, paper, new Vector2(0f, -70f));
        _tip.characterSpacing = 8f;
        _tip2.characterSpacing = 4f;
    }

    Image NewImage(string name, Sprite sprite)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(_stageRect != null ? _stageRect : transform, false);
        Image img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.raycastTarget = false;
        return img;
    }

    TMP_Text NewText(TMP_FontAsset font, string text, float size, Color color, Vector2 pos)
    {
        GameObject go = new GameObject("text");
        go.transform.SetParent(_stageRect, false);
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

    delegate float AlphaAt(float x, float y);   // x, y 都是 -1～1

    Sprite Paint(int size, AlphaAt alpha)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        Color[] px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f) / size * 2f - 1f, ny = (y + 0.5f) / size * 2f - 1f;
                px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha(nx, ny)));
            }
        tex.SetPixels(px);
        tex.Apply();
        Sprite sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        _temp.Add(tex);
        _temp.Add(sp);
        return sp;
    }

    Sprite RadialSprite(float falloff)
    {
        return Paint(128, (x, y) => Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y)), falloff));
    }

    Sprite RippleSprite()
    {
        return Paint(256, (x, y) =>
        {
            float d = (Mathf.Sqrt(x * x + y * y) - 0.88f) / 0.04f;
            return Mathf.Exp(-d * d);
        });
    }

    Sprite StripeSprite()
    {
        return Paint(64, (x, y) => Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(x)), 2f));
    }
}
