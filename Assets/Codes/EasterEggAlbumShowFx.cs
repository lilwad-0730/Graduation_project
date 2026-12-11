using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// ★1211 彩蛋播映版的華麗特效：照片的柔光底色／金色光暈／流光／星芒，壓軸的煙火、彩帶、放射光。
/// 流程和時間點在 EasterEggAlbumShow.cs；這裡只負責好看。煙火時間跟配樂裡的煙火聲是對好的。
/// </summary>
public partial class EasterEggAlbum
{
    // 煙火表：x＝幾秒炸開（相對「20」亮起），y,z＝位置，w＝大小
    private static readonly Vector4[] Shells =
    {
        new Vector4(0.15f, -640f, 150f, 1.15f), new Vector4(0.35f, 640f, 170f, 1.15f),
        new Vector4(1.45f, -330f, 330f, 0.85f), new Vector4(2.20f, 610f, -70f, 1.00f),
        new Vector4(3.00f, -710f, -110f, 1.00f), new Vector4(3.70f, 370f, 330f, 0.95f),
        new Vector4(4.50f, -520f, 250f, 1.20f), new Vector4(5.20f, 730f, 220f, 1.05f),
        new Vector4(6.10f, 0f, 370f, 1.35f),
        new Vector4(7.00f, -770f, 60f, 1.00f), new Vector4(7.15f, 770f, 40f, 1.00f),
        new Vector4(8.10f, -310f, 350f, 1.00f), new Vector4(8.35f, 310f, 350f, 1.00f),
        new Vector4(9.30f, -580f, 210f, 1.35f), new Vector4(9.45f, 580f, 210f, 1.35f), new Vector4(9.60f, 0f, 320f, 1.55f),
        new Vector4(10.00f, -810f, -160f, 0.90f), new Vector4(10.15f, 810f, -160f, 0.90f),
    };

    private static readonly Color[] FireColors =
    {
        new Color(1.00f, 0.76f, 0.30f), new Color(1.00f, 0.46f, 0.55f), new Color(0.48f, 0.74f, 1.00f),
        new Color(1.00f, 0.60f, 0.28f), new Color(0.74f, 0.56f, 1.00f), new Color(1.00f, 0.90f, 0.62f),
    };

    private const float RocketSeconds = 0.75f;

    private class Fire { public Image img; public Vector2 pos, vel; public float age, life, thick, drag, gravity, phase; public Color color; public bool glow, twinkle; }
    private class Rocket { public Image img; public Vector2 from, to; public float age; public int shell; }
    private class Paper { public Image img; public Vector2 pos; public float fall, spin, flip, phase; }
    private class Glint { public Image img; public float phase, speed, size; }
    private class PhotoDeco { public Image glow; public RectTransform shine; public Image shineImg; public Vector2 frame; public RawImage ambient; public List<Glint> glints = new List<Glint>(); }

    private readonly List<Fire> _fires = new List<Fire>();
    private readonly Stack<Image> _firePool = new Stack<Image>();
    private readonly List<Rocket> _rockets = new List<Rocket>();
    private readonly List<Paper> _papers = new List<Paper>();
    private readonly List<Glint> _starGlints = new List<Glint>();
    private readonly List<PhotoDeco> _deco = new List<PhotoDeco>();

    private Material _add;
    private Sprite _starSprite;
    private RectTransform _ambientLayer, _fireLayer, _paperLayer;
    private Image _rays, _textGlow;

    private void PrepareFx()
    {
        Shader sh = Resources.Load<Shader>("Shaders/EggAdditive");
        if (sh != null && sh.isSupported)
        {
            _add = new Material(sh);
            _made.Add(_add);
        }
        _starSprite = Star(96);
    }

    private void BuildAmbient() { _ambientLayer = NewLayer("Ambient"); }

    private void BuildRays()
    {
        _rays = NewSprite("Rays", transform, Rays(512), new Vector2(1900f, 1900f));
        _rays.rectTransform.anchoredPosition = new Vector2(0f, 45f);
        _rays.material = _add;
        _rays.color = Color.clear;
    }

    private void BuildFireLayer() { _fireLayer = NewLayer("Fireworks"); }

    private void BuildPhotoDeco()
    {
        Sprite frameGlow = FrameGlow(128);
        Sprite stripe = Stripe(64);
        for (int i = 0; i < _photos.Count; i++)
        {
            Image photo = _photos[i];
            Vector2 fill = FrameFill[i];
            Vector2 frame = Vector2.Scale(photo.rectTransform.sizeDelta, fill);
            PhotoDeco d = new PhotoDeco { frame = frame };

            // 這張照片的顏色糊成一大片，當它出場時的底色
            RenderTexture soft = Blurred(photo.sprite.texture);
            GameObject go = new GameObject("amb", typeof(RectTransform));
            go.transform.SetParent(_ambientLayer, false);
            d.ambient = go.AddComponent<RawImage>();
            d.ambient.raycastTarget = false;
            d.ambient.texture = soft;
            Stretch(d.ambient.rectTransform);
            d.ambient.color = Color.clear;

            d.glow = NewSprite("glow" + i, _photoLayer, frameGlow, frame * 1.22f);
            d.glow.material = _add;
            d.glow.color = Color.clear;
            d.glow.transform.SetSiblingIndex(photo.transform.GetSiblingIndex());

            GameObject clip = new GameObject("clip", typeof(RectTransform), typeof(RectMask2D));
            clip.transform.SetParent(photo.transform, false);
            ((RectTransform)clip.transform).sizeDelta = frame * 0.992f;
            d.shineImg = NewSprite("shine", clip.transform, stripe, new Vector2(frame.x * 0.34f, frame.y * 1.7f));
            d.shineImg.material = _add;
            d.shineImg.color = Color.clear;
            d.shine = d.shineImg.rectTransform;
            d.shine.localRotation = Quaternion.Euler(0f, 0f, -22f);

            for (int k = 0; k < 9; k++)
            {
                // 沿著相紙邊緣撒星芒
                float side = Random.value;
                Vector2 at = side < 0.5f
                    ? new Vector2(Random.Range(-0.5f, 0.5f) * frame.x, (side < 0.25f ? 0.5f : -0.5f) * frame.y)
                    : new Vector2((side < 0.75f ? 0.5f : -0.5f) * frame.x, Random.Range(-0.5f, 0.5f) * frame.y);
                Glint g = new Glint { phase = Random.Range(0f, 6.28f), speed = Random.Range(2.2f, 3.8f), size = Random.Range(50f, 120f) };
                g.img = NewSprite("glint", photo.transform, _starSprite, Vector2.one * g.size);
                g.img.material = _add;
                g.img.color = Color.clear;
                g.img.rectTransform.anchoredPosition = at;
                d.glints.Add(g);
            }
            _deco.Add(d);
        }
    }

    private void BuildFinaleTop()
    {
        // 「20」上面的星芒
        for (int i = 0; i < 18 && _dots.Count > 0; i++)
        {
            Glint g = new Glint { phase = Random.Range(0f, 6.28f), speed = Random.Range(1.8f, 3.6f), size = Random.Range(45f, 105f) };
            g.img = NewSprite("star", _dotLayer, _starSprite, Vector2.one * g.size);
            g.img.material = _add;
            g.img.color = Color.clear;
            g.img.rectTransform.anchoredPosition = _dots[Random.Range(0, _dots.Count)].to;
            _starGlints.Add(g);
        }

        _paperLayer = NewLayer("Confetti");
        Color[] paper = { new Color(1f, 0.80f, 0.36f), new Color(0.98f, 0.92f, 0.76f), new Color(0.96f, 0.62f, 0.60f), new Color(0.86f, 0.66f, 0.28f) };
        for (int i = 0; i < 170; i++)
        {
            Paper p = new Paper
            {
                pos = new Vector2(Random.Range(-980f, 980f), Random.Range(560f, 1750f)),
                fall = Random.Range(130f, 250f),
                spin = Random.Range(-160f, 160f),
                flip = Random.Range(2.5f, 7f),
                phase = Random.Range(0f, 6.28f),
            };
            p.img = NewUI<Image>("c", _paperLayer);
            p.img.rectTransform.sizeDelta = new Vector2(Random.Range(7f, 12f), Random.Range(13f, 24f));
            p.img.rectTransform.anchoredPosition = p.pos;
            p.img.color = paper[i % paper.Length];
            p.img.enabled = false;
            _papers.Add(p);
        }

        _textGlow = NewSprite("TextGlow", transform, _glowSprite, new Vector2(1750f, 260f));
        _textGlow.rectTransform.anchoredPosition = new Vector2(0f, -215f);
        _textGlow.color = Color.clear;
    }

    // ───────── 開場轉場：光點炸開 → 打轉收回中心 → 喀嚓，第一張照片從光裡出來 ─────────

    private class Swirl { public Image img; public float angle, radius, delay, size; }
    private readonly List<Swirl> _swirls = new List<Swirl>();
    private Image _core, _coreStar, _wave, _snap;

    private void BuildOpening()
    {
        for (int i = 0; i < 130; i++)
        {
            Swirl s = new Swirl { angle = Random.Range(0f, 6.28f), radius = Random.Range(260f, 900f), delay = Random.Range(0f, 0.45f), size = Random.Range(7f, 18f) };
            s.img = NewSprite("sw", transform, _dotSprite, Vector2.one * s.size);
            s.img.material = _add;
            s.img.color = Color.clear;
            _swirls.Add(s);
        }
        _core = NewSprite("core", transform, _glowSprite, Vector2.one * 10f);
        _core.material = _add;
        _core.color = Color.clear;
        _coreStar = NewSprite("coreStar", transform, _starSprite, Vector2.one * 10f);
        _coreStar.material = _add;
        _coreStar.color = Color.clear;
        _wave = NewSprite("wave", transform, Paint(256, (u, v) =>
        {
            float d = (Mathf.Sqrt(u * u + v * v) - 0.86f) / 0.055f;
            return Mathf.Exp(-d * d);
        }), Vector2.one * 10f);
        _wave.material = _add;
        _wave.color = Color.clear;
        _snap = NewUI<Image>("snap", transform);
        Stretch(_snap.rectTransform);
        _snap.color = Color.clear;
    }

    private void UpdateOpening(float t)
    {
        if (_core == null || t > PhotoStart + 1.6f) { if (_core != null && _core.enabled) HideOpening(); return; }

        foreach (Swirl s in _swirls)
        {
            float k = Mathf.Clamp01((t - 0.2f - s.delay) / (PhotoStart - 0.25f - s.delay));
            float pull = k * k;
            float r = s.radius * (1f - pull);
            float a = s.angle + pull * 4.2f;
            float tail = 1f + 3.5f * k * (1f - pull);
            RectTransform rt = s.img.rectTransform;
            rt.anchoredPosition = new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.72f) * r;
            rt.sizeDelta = new Vector2(s.size * tail, s.size);
            rt.localRotation = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg + 112f);
            float alpha = k <= 0f || k >= 1f ? 0f : Mathf.Clamp01(k * 4f);
            s.img.color = new Color(1f, 0.84f, 0.52f, alpha);
        }

        float grow = Smooth(0.45f, PhotoStart, t);
        float after = Mathf.Clamp01((t - PhotoStart) / 0.7f);
        _core.rectTransform.sizeDelta = Vector2.one * (40f + 620f * grow * grow + 900f * EaseOut(after));
        _core.color = new Color(1f, 0.80f, 0.46f, grow * (1f - after));
        _coreStar.rectTransform.sizeDelta = Vector2.one * (60f + 720f * grow * grow);
        _coreStar.rectTransform.localRotation = Quaternion.Euler(0f, 0f, t * 70f);
        _coreStar.color = new Color(1f, 0.95f, 0.80f, grow * (1f - Mathf.Clamp01(after * 2f)));

        float w = Mathf.Clamp01((t - PhotoStart) / 1.0f);
        _wave.rectTransform.sizeDelta = Vector2.one * Mathf.Lerp(120f, 2600f, EaseOut(w));
        _wave.color = new Color(1f, 0.88f, 0.60f, t < PhotoStart ? 0f : 0.75f * (1f - w) * (1f - w));

        float since = t - PhotoStart;
        _snap.color = new Color(1f, 0.95f, 0.82f, since < 0f ? 0f : 0.24f * (1f - Mathf.Clamp01(since / 0.35f)));
    }

    private void HideOpening()
    {
        foreach (Swirl s in _swirls) s.img.enabled = false;
        _core.enabled = _coreStar.enabled = _wave.enabled = _snap.enabled = false;
    }

    private void StyleCelebrate()
    {
        // 祝賀詞有教授的名字，要一眼看得清楚：用霞鶩文楷（跟開場提示同一個）
        GameObject holder = Resources.Load<GameObject>("Fonts/IntroTipFont");
        TMP_Text held = holder != null ? holder.GetComponent<TMP_Text>() : null;
        if (held != null && held.font != null) _celebrate.font = held.font;
        _celebrate.fontSize = 76f;
        _celebrate.enableVertexGradient = true;
        Color top = Color.white, bottom = new Color(1f, 0.82f, 0.50f, 1f);
        _celebrate.colorGradient = new VertexGradient(top, top, bottom, bottom);
        Material m = _celebrate.fontMaterial;
        m.SetFloat(ShaderUtilities.ID_FaceDilate, 0.06f);
        _made.Add(m);
    }

    private void UpdateFx(float prev, float t, float dt, float gatherAt, float flashAt)
    {
        float party = Smooth(flashAt - 0.2f, flashAt + 0.6f, t);

        for (int i = 0; i < _deco.Count; i++)
        {
            PhotoDeco d = _deco[i];
            Image photo = _photos[i];
            float u = t - (PhotoStart + i * PhotoEach);
            if (u < 0f) continue;
            float leave = Smooth(PhotoEach - 0.6f, PhotoEach + 0.45f, u);
            float front = Smooth(0.45f, 1.5f, u) * (1f - leave);

            d.ambient.color = new Color(1f, 0.90f, 0.82f, 0.30f * Smooth(0f, 1.1f, u) * (1f - Smooth(PhotoEach - 0.2f, PhotoEach + 0.9f, u)));

            RectTransform r = photo.rectTransform, g = d.glow.rectTransform;
            g.anchoredPosition = r.anchoredPosition;
            g.localScale = r.localScale;
            g.localRotation = r.localRotation;
            float breathe = 0.9f + 0.1f * Mathf.Sin(t * 2.4f + i);
            d.glow.color = new Color(1f, 0.76f, 0.40f, Mathf.Max(front * 0.55f, party * 0.45f) * breathe);

            // 顯影完掃過一道光
            float sweep = Mathf.Clamp01((u - 1.65f) / 0.95f);
            d.shine.anchoredPosition = new Vector2(Mathf.Lerp(-0.8f, 0.8f, sweep * sweep * (3f - 2f * sweep)) * d.frame.x, 0f);
            d.shineImg.color = new Color(1f, 0.96f, 0.86f, 0.42f * Mathf.Sin(sweep * Mathf.PI) * (1f - leave));

            foreach (Glint s in d.glints)
            {
                float pulse = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * s.speed + s.phase)), 6f);
                s.img.color = new Color(1f, 0.92f, 0.70f, pulse * front);
                s.img.rectTransform.localRotation = Quaternion.Euler(0f, 0f, t * 25f + s.phase * 20f);
                s.img.rectTransform.localScale = Vector3.one * (0.6f + 0.4f * pulse);
            }
        }

        float lit = Smooth(flashAt - 0.1f, flashAt + 0.8f, t);
        _rays.color = new Color(1f, 0.76f, 0.38f, 0.12f * lit * (0.9f + 0.1f * Mathf.Sin(t * 1.6f)));
        _rays.rectTransform.localRotation = Quaternion.Euler(0f, 0f, t * 5f);
        _textGlow.color = new Color(1f, 0.70f, 0.32f, 0.17f * Smooth(flashAt + 0.4f, flashAt + 1.6f, t));
        foreach (Glint s in _starGlints)
        {
            float pulse = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * s.speed + s.phase)), 8f);
            s.img.color = new Color(1f, 0.95f, 0.78f, pulse * lit);
            s.img.rectTransform.localScale = Vector3.one * (0.5f + 0.6f * pulse);
        }

        for (int i = 0; i < Shells.Length; i++)
            if (Crossed(prev, t, flashAt + Shells[i].x - RocketSeconds)) Launch(i);
        UpdateRockets(dt);
        UpdateFires(dt);
        UpdateOpening(t);
        if (t >= flashAt) UpdatePapers(t, dt);
    }

    private void Launch(int shell)
    {
        Vector4 s = Shells[shell];
        Rocket r = new Rocket { shell = shell, to = new Vector2(s.y, s.z), from = new Vector2(s.y * 0.82f, -580f) };
        r.img = NewFire();
        _rockets.Add(r);
    }

    private void UpdateRockets(float dt)
    {
        for (int i = _rockets.Count - 1; i >= 0; i--)
        {
            Rocket r = _rockets[i];
            r.age += dt;
            float k = Mathf.Clamp01(r.age / RocketSeconds);
            Vector2 pos = Vector2.Lerp(r.from, r.to, 1f - (1f - k) * (1f - k));
            RectTransform rt = r.img.rectTransform;
            Vector2 dir = r.to - r.from;
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(Mathf.Lerp(60f, 18f, k), 9f);
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            r.img.color = new Color(1f, 0.90f, 0.66f, 1f);

            Fire tail = AddFire(pos, new Vector2(Random.Range(-35f, 35f), Random.Range(-90f, -20f)), Random.Range(0.25f, 0.55f), Random.Range(4f, 8f), new Color(1f, 0.70f, 0.30f));
            tail.drag = 1f;

            if (k >= 1f)
            {
                Release(r.img);
                _rockets.RemoveAt(i);
                Explode(r.shell);
            }
        }
    }

    private void Explode(int shell)
    {
        Vector4 s = Shells[shell];
        Vector2 at = new Vector2(s.y, s.z);
        float power = s.w;
        Color main = FireColors[shell % FireColors.Length];
        Color second = FireColors[(shell + 5) % FireColors.Length];

        Fire glow = AddFire(at, Vector2.zero, 0.9f, 760f * power, main);
        glow.glow = true;

        int outer = Mathf.RoundToInt(96 * power);
        for (int i = 0; i < outer; i++)
        {
            float ang = (i + Random.Range(-0.3f, 0.3f)) / outer * Mathf.PI * 2f;
            Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            Fire f = AddFire(at, dir * 1000f * power * Random.Range(0.86f, 1.02f), Random.Range(1.9f, 2.7f), Random.Range(12f, 18f) * Mathf.Sqrt(power), main);
            f.twinkle = i % 3 == 0;
        }
        int inner = Mathf.RoundToInt(52 * power);
        for (int i = 0; i < inner; i++)
        {
            float ang = Random.Range(0f, Mathf.PI * 2f);
            Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            Fire f = AddFire(at, dir * 1000f * power * Random.Range(0.18f, 0.62f), Random.Range(1.3f, 2.8f), Random.Range(9f, 15f), second);
            f.twinkle = true;
        }
        if (power >= 1.3f) PadRumble.Play(0.3f, 0.45f, 0.25f);
    }

    private Fire AddFire(Vector2 pos, Vector2 vel, float life, float thick, Color color)
    {
        Fire f = new Fire { img = NewFire(), pos = pos, vel = vel, life = life, thick = thick, color = color, drag = 2.5f, gravity = 85f, phase = Random.Range(0f, 6.28f) };
        f.img.rectTransform.anchoredPosition = pos;
        f.img.rectTransform.localRotation = Quaternion.identity;
        f.img.color = Color.clear;
        _fires.Add(f);
        return f;
    }

    private Image NewFire()
    {
        if (_firePool.Count > 0)
        {
            Image i = _firePool.Pop();
            i.enabled = true;
            i.sprite = _dotSprite;
            return i;
        }
        Image img = NewSprite("f", _fireLayer, _dotSprite, Vector2.one * 8f);
        img.material = _add;
        return img;
    }

    private void Release(Image img)
    {
        img.enabled = false;
        _firePool.Push(img);
    }

    private void UpdateFires(float dt)
    {
        for (int i = _fires.Count - 1; i >= 0; i--)
        {
            Fire f = _fires[i];
            f.age += dt;
            if (f.age >= f.life) { Release(f.img); _fires.RemoveAt(i); continue; }
            float k = f.age / f.life;
            RectTransform r = f.img.rectTransform;
            if (f.glow)
            {
                f.img.sprite = _glowSprite;
                r.sizeDelta = Vector2.one * f.thick * (0.5f + 0.8f * EaseOut(k));
                f.img.color = new Color(f.color.r, f.color.g, f.color.b, 0.45f * (1f - k) * (1f - k));
                continue;
            }
            f.vel *= Mathf.Exp(-f.drag * dt);
            f.vel.y -= f.gravity * dt;
            f.pos += f.vel * dt;
            float speed = f.vel.magnitude;
            r.anchoredPosition = f.pos;
            r.sizeDelta = new Vector2(Mathf.Max(f.thick, speed * 0.085f), f.thick * (1f - 0.4f * k));
            r.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(f.vel.y, f.vel.x) * Mathf.Rad2Deg);
            Color c = Color.Lerp(Color.white, f.color, Mathf.Clamp01(k * 4.5f));
            c.a = 1f - k * k * k;
            if (f.twinkle && k > 0.5f && Mathf.Sin(f.age * 34f + f.phase) < 0f) c.a *= 0.15f;
            f.img.color = c;
        }
    }

    private void UpdatePapers(float t, float dt)
    {
        foreach (Paper p in _papers)
        {
            p.pos.y -= p.fall * dt;
            bool seen = p.pos.y < 570f && p.pos.y > -580f;
            p.img.enabled = seen;
            if (!seen) continue;
            RectTransform r = p.img.rectTransform;
            r.anchoredPosition = p.pos + new Vector2(Mathf.Sin(t * 1.7f + p.phase) * 34f, 0f);
            r.localRotation = Quaternion.Euler(0f, 0f, p.phase * 57f + p.spin * t);
            float turn = Mathf.Cos(t * p.flip + p.phase);
            r.localScale = new Vector3(1f, Mathf.Max(0.12f, Mathf.Abs(turn)), 1f);
        }
    }

    // ───────────────────────── 貼圖 ─────────────────────────

    private delegate float AlphaAt(float u, float v);   // u, v 都是 -1～1

    private Sprite Paint(int size, AlphaAt alpha)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        Color[] px = new Color[size * size];
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha((x - half) / half, (y - half) / half)));
        tex.SetPixels(px);
        tex.Apply();
        _made.Add(tex);
        Sprite s = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        _made.Add(s);
        return s;
    }

    private Sprite Star(int size)
    {
        return Paint(size, (u, v) =>
        {
            float core = Mathf.Exp(-(u * u + v * v) * 38f);
            float h = Mathf.Exp(-Mathf.Abs(v) * 26f) * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(u)), 2.2f);
            float w = Mathf.Exp(-Mathf.Abs(u) * 26f) * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(v)), 2.2f);
            return core + h + w;
        });
    }

    private Sprite Rays(int size)
    {
        return Paint(size, (u, v) =>
        {
            float r = Mathf.Sqrt(u * u + v * v);
            if (r >= 1f) return 0f;
            float a = Mathf.Atan2(v, u);
            float beam = 0.75f * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(a * 14f)), 3f) + 0.55f * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(a * 9f + 1.3f)), 6f);
            return beam * Mathf.Clamp01((r - 0.06f) / 0.2f) * Mathf.Pow(1f - r, 1.5f) * 1.5f;
        });
    }

    private Sprite FrameGlow(int size)
    {
        return Paint(size, (u, v) =>
        {
            float dx = Mathf.Max(Mathf.Abs(u) - 0.79f, 0f) / 0.21f;
            float dy = Mathf.Max(Mathf.Abs(v) - 0.79f, 0f) / 0.21f;
            float k = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
            return k * k;
        });
    }

    private Sprite Stripe(int size)
    {
        return Paint(size, (u, v) => Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(u)), 2.5f));
    }

    private RenderTexture Blurred(Texture src)
    {
        RenderTexture active = RenderTexture.active;
        RenderTexture a = RenderTexture.GetTemporary(128, 96, 0);
        RenderTexture b = RenderTexture.GetTemporary(32, 24, 0);
        RenderTexture c = new RenderTexture(8, 6, 0) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        a.filterMode = b.filterMode = FilterMode.Bilinear;
        Graphics.Blit(src, a, new Vector2(0.5f, 0.45f), new Vector2(0.25f, 0.28f));   // 只取中間的畫面，避開白框
        Graphics.Blit(a, b);
        Graphics.Blit(b, c);
        RenderTexture.active = active;
        RenderTexture.ReleaseTemporary(a);
        RenderTexture.ReleaseTemporary(b);
        _made.Add(c);
        return c;
    }
}
