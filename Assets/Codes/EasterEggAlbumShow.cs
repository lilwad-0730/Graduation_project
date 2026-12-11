using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// ★1211 彩蛋「自動播映版」：打開後整段自己演完（約 47 秒），玩家不用按任何鍵。
/// 光點炸開又收回中心聚成光 → 喀嚓變出第一張 → 照片一張張飛進來顯影、看過的退到上下兩排 → 光點聚成大「20」＋祝賀詞＋煙火 → 淡出回遊戲。
/// 好看的部分（光暈、流光、煙火、彩帶）在 EasterEggAlbumShowFx.cs。
/// Esc／手把返回鍵可以提早結束（展場備用，畫面上不提示）。
/// 水下的彩蛋紙開的是「按鍵翻頁」相簿；這個版本只從玻璃館的隱藏光球進來（OpenShow）。
/// </summary>
public partial class EasterEggAlbum
{
    private const float PhotoStart = 1.8f;      // 前面這段是聚光轉場（EasterEggAlbumShowFx.cs 的 UpdateOpening）
    private const float PhotoEach = 3.6f;
    private const float FormSeconds = 3.2f;     // 照片收好 → 「20」聚完
    private const float CelebrateSeconds = 12f;  // 「20」亮起後停多久
    // 中間那張照片（算相紙白框，不算透明留白）最大可以到多少：畫面是 1920×1080
    private const float FrontMaxW = 1560f, FrontMaxH = 1025f;
    // 退到上下兩排時的大小
    private const float RestMaxW = 280f, RestMaxH = 205f;
    private const string MusicPath = "Sfx/EasterEgg_MusicBox";
    private const string HandFont = "Fonts/ChenYuluoyan-2.0-Thin";

    private static readonly Color Gold = new Color(1f, 0.82f, 0.48f, 1f);
    private static readonly Color Cream = new Color(0.97f, 0.93f, 0.84f, 1f);
    private static readonly Color Undeveloped = new Color(0.20f, 0.15f, 0.11f, 1f);

    // 看過的照片停的位置（x, y, 傾斜角）：上下各四張，中間留給「20」和祝賀詞
    private static readonly Vector3[] Spots =
    {
        new Vector3(-690f, 385f, -6f), new Vector3(690f, -392f, 5f), new Vector3(690f, 385f, 6f), new Vector3(-690f, -392f, -5f),
        new Vector3(-232f, 400f, 2.5f), new Vector3(232f, -405f, -2f), new Vector3(232f, 400f, -3f), new Vector3(-232f, -405f, 3f),
    };

    private class Mote { public Image img; public Vector2 pos; public float speed, size, phase, alpha; }
    private class Spark { public Image img; public Vector2 pos, vel; public float age, life, size; public Color color; }
    private class Dot { public Image img; public Vector2 from, to; public float delay, size, phase; }

    private readonly List<Mote> _motes = new List<Mote>();
    private readonly List<Spark> _sparks = new List<Spark>();
    private readonly List<Dot> _dots = new List<Dot>();
    private readonly List<Image> _photos = new List<Image>();
    private readonly List<float> _restScale = new List<float>();

    // 每張圖檔裡相紙佔整張圖的比例（寬, 高）：圖檔四周有透明留白，照比例放大才能真的撐滿
    private static readonly Vector2[] FrameFill =
    {
        new Vector2(0.669f, 0.946f), new Vector2(0.941f, 0.824f), new Vector2(0.948f, 0.905f), new Vector2(0.626f, 0.946f),
        new Vector2(0.873f, 0.601f), new Vector2(0.525f, 0.834f), new Vector2(0.756f, 0.834f), new Vector2(0.755f, 0.834f),
    };
    private readonly List<KeyValuePair<AudioSource, float>> _ducked = new List<KeyValuePair<AudioSource, float>>();
    private readonly List<Object> _made = new List<Object>();   // 自己生的貼圖／字型，結束要丟掉

    private Sprite _dotSprite, _glowSprite;
    private RectTransform _moteLayer, _photoLayer, _dotLayer, _sparkLayer;
    private Image _halo, _ring, _flash;
    private TextMeshProUGUI _celebrate;
    private AudioSource _music;
    private PlayerMovement _showPlayer;
    private float _showPrevScale = 1f;
    private bool _showActive;

    private IEnumerator RunShow(PlayerMovement pm)
    {
        IsPlaying = true;
        _showActive = true;
        _showPlayer = pm;
        _showPrevScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;
        if (pm != null) pm.isCutsceneFrozen = true;
        try
        {
            BuildShow();
            Debug.Log("【彩蛋】自動播映開始，照片 " + _photos.Count + " 張");

            float gatherAt = PhotoStart + _photos.Count * PhotoEach;
            float flashAt = gatherAt + FormSeconds;
            float endAt = flashAt + CelebrateSeconds;
            float t = 0f, prev = -1f;
            Burst(Vector2.zero, 110, 950f, 2.2f);
            PadRumble.Play(0.45f, 0.35f, 0.5f);

            while (t < endAt)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                t += dt;
                if (t > 1f && (Input.GetKeyDown(KeyCode.Escape) || PadInput.MenuBackDown)) break;

                Time.timeScale = 0f;
                _root.alpha = Smooth(0f, 0.9f, t);
                float duck = 1f - Smooth(0f, 1.2f, t);
                foreach (var d in _ducked) if (d.Key != null) d.Key.volume = d.Value * duck;

                UpdatePhotos(t, gatherAt, flashAt);
                UpdateTwenty(t, gatherAt, flashAt);

                if (Crossed(prev, t, flashAt))
                {
                    Burst(new Vector2(0f, 45f), 160, 1300f, 2.6f);
                    PadRumble.Play(0.7f, 0.6f, 0.7f);
                }

                UpdateMotes(t, dt);
                UpdateSparks(dt);
                UpdateFx(prev, t, dt, gatherAt, flashAt);
                prev = t;
                yield return null;
            }

            float startAlpha = _root.alpha;
            float musicVol = _music != null ? _music.volume : 0f;
            for (float f = 0f; f < 1.3f; f += Mathf.Min(Time.unscaledDeltaTime, 0.05f))
            {
                float k = Smooth(0f, 1.3f, f);
                Time.timeScale = 0f;
                _root.alpha = startAlpha * (1f - k);
                if (_music != null) _music.volume = musicVol * (1f - k);
                foreach (var d in _ducked) if (d.Key != null) d.Key.volume = d.Value * k;
                UpdateSparks(Time.unscaledDeltaTime);
                UpdateFires(Mathf.Min(Time.unscaledDeltaTime, 0.05f));
                yield return null;
            }
        }
        finally
        {
            EndShow();
            Destroy(gameObject);
        }
    }

    /// <summary>不管是正常演完、中途跳過、還是換場景被砍掉，時間、操作、音量都要還回去。</summary>
    private void EndShow()
    {
        if (!_showActive) return;
        _showActive = false;
        Time.timeScale = _showPrevScale;
        if (_showPlayer != null) _showPlayer.isCutsceneFrozen = false;
        foreach (var d in _ducked) if (d.Key != null) d.Key.volume = d.Value;
        _ducked.Clear();
        IsPlaying = false;
    }

    private void OnDestroy()
    {
        EndShow();
        foreach (Object o in _made) if (o != null) Destroy(o);
        _made.Clear();
    }

    // ───────────────────────── 畫面 ─────────────────────────

    private void BuildShow()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10050;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        _root = gameObject.AddComponent<CanvasGroup>();
        _root.alpha = 0f;

        _dotSprite = Radial(64, 2.4f, 0.35f);
        _glowSprite = Radial(128, 2.2f, 0f);

        PrepareFx();

        Image bg = NewUI<Image>("Backdrop", transform);
        Stretch(bg.rectTransform);
        bg.sprite = Backdrop();
        BuildAmbient();

        _halo = NewSprite("Halo", transform, _glowSprite, new Vector2(1900f, 1300f));
        _halo.color = new Color(1f, 0.70f, 0.38f, 0.10f);

        BuildRays();
        _moteLayer = NewLayer("Motes");
        _photoLayer = NewLayer("Photos");
        BuildFireLayer();   // 煙火蓋在照片上面、「20」和字的下面
        _ring = NewSprite("TwentyGlow", transform, _glowSprite, new Vector2(1100f, 760f));
        _ring.rectTransform.anchoredPosition = new Vector2(0f, 45f);
        _ring.color = Color.clear;
        _dotLayer = NewLayer("Twenty");
        _sparkLayer = NewLayer("Sparks");

        for (int i = 0; i < 150; i++)
        {
            Mote m = new Mote
            {
                pos = new Vector2(Random.Range(-1000f, 1000f), Random.Range(-580f, 580f)),
                speed = Random.Range(7f, 30f),
                size = Random.value < 0.08f ? Random.Range(26f, 60f) : Random.Range(4f, 13f),
                phase = Random.Range(0f, 6.28f),
            };
            m.alpha = m.size > 20f ? Random.Range(0.05f, 0.12f) : Random.Range(0.25f, 0.7f);
            m.img = NewSprite("m", _moteLayer, m.size > 20f ? _glowSprite : _dotSprite, Vector2.one * m.size);
            _motes.Add(m);
        }

        for (int i = 1; i <= Spots.Length; i++)
        {
            Sprite s = LoadSprite(PhotoPath + i);
            if (s == null) break;
            Vector2 fill = FrameFill[i - 1];
            float aspect = s.rect.width / s.rect.height;
            float h = Mathf.Min(FrontMaxH / fill.y, FrontMaxW / (fill.x * aspect));
            Vector2 size = new Vector2(h * aspect, h);
            Image p = NewSprite("Photo" + i, _photoLayer, s, size);
            _restScale.Add(Mathf.Min(RestMaxH / (size.y * fill.y), RestMaxW / (size.x * fill.x)));
            p.gameObject.SetActive(false);
            _photos.Add(p);
        }

        BuildPhotoDeco();
        BuildTwenty();
        BuildFinaleTop();

        Font src = Resources.Load<Font>(HandFont);
        TMP_FontAsset font = null;
        if (src != null)
        {
            font = TMP_FontAsset.CreateFontAsset(src, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            _made.Add(font);
        }
        if (font == null) font = LoadFont();

        _celebrate = ShowText("Celebrate", font, LastPageText, 92f, new Vector2(0f, -215f));
        StyleCelebrate();
        BuildOpening();

        _flash = NewUI<Image>("Flash", transform);
        Stretch(_flash.rectTransform);
        _flash.color = Color.clear;

        foreach (AudioSource a in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
            if (a.isPlaying) _ducked.Add(new KeyValuePair<AudioSource, float>(a, a.volume));

        AudioClip clip = Resources.Load<AudioClip>(MusicPath);
        if (clip != null)
        {
            _music = gameObject.AddComponent<AudioSource>();
            _music.clip = clip;
            _music.spatialBlend = 0f;
            _music.ignoreListenerPause = true;
            _music.Play();
        }
    }

    private void UpdatePhotos(float t, float gatherAt, float flashAt)
    {
        float party = Smooth(flashAt - 0.2f, flashAt + 0.6f, t);
        for (int i = 0; i < _photos.Count; i++)
        {
            Image p = _photos[i];
            float u = t - (PhotoStart + i * PhotoEach);
            if (u < 0f) continue;
            if (!p.gameObject.activeSelf) p.gameObject.SetActive(true);

            float side = i % 2 == 0 ? -1f : 1f;
            float enter = EaseOut(Mathf.Clamp01(u / 1.15f));
            Vector2 pos = Vector2.Lerp(new Vector2(side * 760f, -140f), new Vector2(0f, 6f), enter);
            float scale = Mathf.Lerp(0.46f, 0.985f, enter) + 0.03f * Mathf.Clamp01(u / PhotoEach);
            float rot = Mathf.Lerp(side * 17f, side * -0.8f, enter);
            if (i == 0)   // 第一張從聚光的中心長出來，不是從旁邊飛進來
            {
                pos = new Vector2(0f, 6f);
                scale = Mathf.Lerp(0.08f, 0.985f, enter) + 0.03f * Mathf.Clamp01(u / PhotoEach);
                rot = Mathf.Lerp(-9f, 0.8f, enter);
            }
            float alpha = Smooth(0f, 0.45f, u);
            float develop = Smooth(0.35f, 1.9f, u);
            Color c = Color.Lerp(Undeveloped, Color.white, develop);

            float leave = Smooth(PhotoEach - 0.6f, PhotoEach + 0.45f, u);   // 下一張進場前就先讓開
            if (leave > 0f)
            {
                Vector3 spot = Spots[i];
                float bob = Mathf.Sin(t * 0.8f + i * 1.7f) * 7f;
                pos = Vector2.Lerp(pos, new Vector2(spot.x, spot.y + bob), leave);
                scale = Mathf.Lerp(scale, _restScale[i] * (1f + 0.05f * party), leave);
                rot = Mathf.Lerp(rot, spot.z, leave);
                float dim = Mathf.Lerp(0.50f, 1f, Mathf.Max(party, Smooth(gatherAt, gatherAt + 1.2f, t) * 0.4f));
                c = Color.Lerp(c, new Color(dim, dim, dim, 1f), leave);
            }
            c.a = alpha;
            p.color = c;
            RectTransform r = p.rectTransform;
            r.anchoredPosition = pos;
            r.localScale = Vector3.one * scale;
            r.localRotation = Quaternion.Euler(0f, 0f, rot);
        }
    }

    private void BuildTwenty()
    {
        List<Vector2> pts = new List<Vector2>();
        // 「2」：上面一個弧、斜下來、底下一橫
        Vector2 c2 = new Vector2(-150f, 105f);
        const float R = 105f;
        List<Vector2> two = new List<Vector2>();
        for (int i = 0; i <= 40; i++)
        {
            float ang = Mathf.Lerp(168f, -38f, i / 40f) * Mathf.Deg2Rad;
            two.Add(c2 + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * R);
        }
        two.Add(new Vector2(-258f, -125f));
        two.Add(new Vector2(-38f, -125f));
        Sample(two, 9f, pts);
        // 「0」
        List<Vector2> zero = new List<Vector2>();
        for (int i = 0; i <= 72; i++)
        {
            float ang = i / 72f * Mathf.PI * 2f;
            zero.Add(new Vector2(150f + Mathf.Cos(ang) * 112f, 42f + Mathf.Sin(ang) * 170f));
        }
        Sample(zero, 9f, pts);

        foreach (Vector2 pt in pts)
        {
            for (int k = 0; k < 3; k++)
            {
                float ang = Random.Range(0f, 6.28f);
                Dot d = new Dot
                {
                    to = pt + new Vector2(0f, 45f) + Random.insideUnitCircle * (k == 0 ? 3f : 15f),
                    from = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * Random.Range(700f, 1250f),
                    delay = Random.Range(0f, 1.1f),
                    size = k == 0 ? Random.Range(15f, 21f) : Random.Range(7f, 13f),
                    phase = Random.Range(0f, 6.28f),
                };
                d.img = NewSprite("d", _dotLayer, _dotSprite, Vector2.one * d.size);
                d.img.color = Color.clear;
                _dots.Add(d);
            }
        }
    }

    private static void Sample(List<Vector2> line, float step, List<Vector2> into)
    {
        float carry = 0f;
        for (int i = 1; i < line.Count; i++)
        {
            float len = Vector2.Distance(line[i - 1], line[i]);
            if (len <= 0f) continue;
            float at = carry;
            while (at < len)
            {
                into.Add(Vector2.Lerp(line[i - 1], line[i], at / len));
                at += step;
            }
            carry = at - len;
        }
    }

    private void UpdateTwenty(float t, float gatherAt, float flashAt)
    {
        float lit = Smooth(flashAt - 0.1f, flashAt + 0.3f, t);
        foreach (Dot d in _dots)
        {
            float k = Mathf.Clamp01((t - (gatherAt + 0.7f) - d.delay) / 1.4f);
            if (k <= 0f) continue;
            float e = k * k * (3f - 2f * k);
            Vector2 pos = Vector2.Lerp(d.from, d.to, e);
            Vector2 swirl = new Vector2(-(d.to.y - d.from.y), d.to.x - d.from.x).normalized;
            pos += swirl * Mathf.Sin(e * Mathf.PI) * 150f;
            pos += new Vector2(Mathf.Sin(t * 2.1f + d.phase), Mathf.Cos(t * 1.7f + d.phase)) * 1.8f * e;
            float twinkle = 0.78f + 0.22f * Mathf.Sin(t * 5f + d.phase * 3f);
            Color c = Color.Lerp(Gold, new Color(1f, 0.95f, 0.80f, 1f), lit * (0.5f + 0.5f * Mathf.Sin(d.phase + t * 2f)));
            c.a = Mathf.Clamp01(k * 3f) * twinkle;
            d.img.color = c;
            d.img.rectTransform.anchoredPosition = pos;
            d.img.rectTransform.sizeDelta = Vector2.one * d.size * (1f + 0.15f * lit);
        }

        float formed = Smooth(gatherAt + 1.4f, flashAt, t);
        float pulse = 1f + 0.06f * Mathf.Sin(t * 2.2f);
        _ring.color = new Color(1f, 0.72f, 0.34f, (0.12f * formed + 0.16f * lit) * pulse);
        _halo.color = new Color(1f, 0.70f, 0.38f, 0.10f + 0.10f * lit);

        float since = t - flashAt;
        _flash.color = new Color(1f, 0.92f, 0.74f, since < 0f ? 0f : 0.20f * Mathf.Clamp01(since / 0.08f) * (1f - Mathf.Clamp01((since - 0.08f) / 0.6f)));

        float a = Smooth(flashAt + 0.35f, flashAt + 1.5f, t);
        _celebrate.color = new Color(Cream.r, Cream.g, Cream.b, a);
        _celebrate.rectTransform.anchoredPosition = new Vector2(0f, -215f - 26f * (1f - EaseOut(a)));
    }

    private void UpdateMotes(float t, float dt)
    {
        foreach (Mote m in _motes)
        {
            m.pos.y += m.speed * dt;
            if (m.pos.y > 590f) { m.pos.y = -590f; m.pos.x = Random.Range(-1000f, 1000f); }
            m.img.rectTransform.anchoredPosition = m.pos + new Vector2(Mathf.Sin(t * 0.5f + m.phase) * 14f, 0f);
            m.img.color = new Color(Gold.r, Gold.g, Gold.b, m.alpha * (0.65f + 0.35f * Mathf.Sin(t * 1.9f + m.phase)));
        }
    }

    private void Burst(Vector2 at, int count, float speed, float life)
    {
        for (int i = 0; i < count; i++)
        {
            float ang = Random.Range(0f, 6.28f);
            Spark s = new Spark
            {
                pos = at,
                vel = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * speed * Mathf.Sqrt(Random.Range(0.04f, 1f)),
                life = life * Random.Range(0.6f, 1.15f),
                size = Random.Range(6f, 17f),
                color = Color.Lerp(Gold, Cream, Random.value),
            };
            s.img = NewSprite("s", _sparkLayer, _dotSprite, Vector2.one * s.size);
            s.img.rectTransform.anchoredPosition = at;
            _sparks.Add(s);
        }
    }

    private void UpdateSparks(float dt)
    {
        for (int i = _sparks.Count - 1; i >= 0; i--)
        {
            Spark s = _sparks[i];
            s.age += dt;
            if (s.age >= s.life) { Destroy(s.img.gameObject); _sparks.RemoveAt(i); continue; }
            s.vel *= Mathf.Exp(-2.1f * dt);
            s.vel.y -= 55f * dt;
            s.pos += s.vel * dt;
            float k = s.age / s.life;
            s.img.rectTransform.anchoredPosition = s.pos;
            s.img.color = new Color(s.color.r, s.color.g, s.color.b, 1f - k * k);
        }
    }

    // ───────────────────────── 小工具 ─────────────────────────

    private RectTransform NewLayer(string n)
    {
        GameObject go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(transform, false);
        Stretch((RectTransform)go.transform);
        return (RectTransform)go.transform;
    }

    private static Image NewSprite(string n, Transform parent, Sprite s, Vector2 size)
    {
        Image img = NewUI<Image>(n, parent);
        img.sprite = s;
        img.rectTransform.sizeDelta = size;
        return img;
    }

    private TextMeshProUGUI ShowText(string n, TMP_FontAsset font, string text, float size, Vector2 pos)
    {
        TextMeshProUGUI t = NewUI<TextMeshProUGUI>(n, transform);
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.characterSpacing = 6f;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.color = Color.clear;
        t.rectTransform.sizeDelta = new Vector2(1860f, 150f);
        t.rectTransform.anchoredPosition = pos;
        return t;
    }

    /// <summary>圓形柔光點。core＝中心實心的比例，power 越大邊緣越柔。</summary>
    private Sprite Radial(int size, float power, float core)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        float half = (size - 1) * 0.5f;
        Color[] px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                float a = d <= core ? 1f : Mathf.Pow(Mathf.Clamp01(1f - (d - core) / (1f - core)), power);
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        tex.SetPixels(px);
        tex.Apply();
        _made.Add(tex);
        Sprite s = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        _made.Add(s);
        return s;
    }

    /// <summary>深夜暖色底：中間偏暖棕、四周沉到近黑；加一點雜點避免色階。</summary>
    private Sprite Backdrop()
    {
        const int W = 320, H = 180;
        Texture2D tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        Color inner = new Color(0.165f, 0.110f, 0.115f, 1f);
        Color outer = new Color(0.030f, 0.024f, 0.045f, 1f);
        Color[] px = new Color[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float dx = (x / (W - 1f) - 0.5f) * 1.7f;
                float dy = (y / (H - 1f) - 0.52f) * 1.9f;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy)));
                Color c = Color.Lerp(inner, outer, k);
                float n = (Random.value - 0.5f) / 255f * 1.5f;
                px[y * W + x] = new Color(c.r + n, c.g + n, c.b + n, 1f);
            }
        tex.SetPixels(px);
        tex.Apply();
        _made.Add(tex);
        Sprite s = Sprite.Create(tex, new Rect(0f, 0f, W, H), new Vector2(0.5f, 0.5f), 100f);
        _made.Add(s);
        return s;
    }

    private static bool Crossed(float prev, float now, float mark) { return prev < mark && now >= mark; }
    private static float Smooth(float a, float b, float t) { float k = Mathf.Clamp01((t - a) / (b - a)); return k * k * (3f - 2f * k); }
    private static float EaseOut(float k) { return 1f - Mathf.Pow(1f - k, 3f); }
}
