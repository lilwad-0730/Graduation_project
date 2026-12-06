using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ★0905 硬撐的「表現」（不是代價）：按住 ⬇/S 石化時，畫面邊緣慢慢結一層淡淡的霜；放開就退掉。
/// Celeste 第四章的呼吸：撐＝閉氣、放開＝吐氣。純表現，不影響任何判定；沒有閉氣上限。
/// ★1206 被動石化（風暴盒裡僵住）改成「石化計數器」：每被風石化一次，畫面就多結一個角的霜，而且會一直留著；
///   第 1 次＝1 個角、第 2 次＝2 個、第 3 次＝3 個、第 4 次＝四角全滿，然後重生（PlayerPetrification.maxPetrifyCount 預設 4）；
///   重生後計數歸零，四角的霜一起退掉。被動石化不再亮起全螢幕的霜（全螢幕那層只給按住 S 的硬撐）。
/// 顏色：硬撐的全螢幕霜維持骨白；風石化的四角霜依美術要求（★1206）改成明顯的冰藍底霧＋白色冰晶紋路（霜紋程序化生成），
///   四角塊也加大、外緣用長尾柔化，不再有方塊邊界；中央畫面維持乾淨。
/// 由 DesertBeatDirector 自動生成；Canvas 排序 500，壓在提示條（9000）與文字卡（10000）底下。
/// ★1206 合併（Claude）：保留荒原死亡套件（DesertDeathKit 資料夾）要用的三個入口 Suppressed、ResetForDeath、BeginDeathCover，
///   照四角計數版改寫；霜的樣子、四角的順序與次數全部照上面 ★1206 的做法，不改。
/// </summary>
[DisallowMultipleComponent]
public class BraceFrostFX : MonoBehaviour
{
    public enum Corner { TopLeft, TopRight, BottomRight, BottomLeft }

    [Range(0f, 1f)] public float maxAlpha = 0.5f;
    [Tooltip("按住幾秒結到最深")]
    public float rampSeconds = 2.2f;
    [Tooltip("放開幾秒退乾淨")]
    public float releaseSeconds = 0.45f;
    public Color frostColor = new Color(0.93f, 0.90f, 0.86f, 1f);
    public int canvasSortOrder = 500;

    [Header("★1206 被動石化計數：四角結霜")]
    [Tooltip("四角霜的顏色（乘在貼圖上）：冰藍底霧＋白色冰晶紋路，跟硬撐的骨白全螢幕霜區隔（★1206 美術要求更藍）；冰紋的白上限就是這個顏色")]
    public Color cornerFrostColor = new Color(0.66f, 0.84f, 1.00f, 1f);
    [Tooltip("第 1、2、3、4 次被風石化依序結霜的角落（預設從左上順時針）")]
    public Corner[] cornerOrder = { Corner.TopLeft, Corner.TopRight, Corner.BottomRight, Corner.BottomLeft };
    [Tooltip("每個角落霜塊的邊長，占螢幕高度的比例（寬高相同，所以 16:9 也是角落一塊、不會變條狀；★1206 加大到 0.62，外緣長尾柔化，同側上下兩塊在 16:9 可能輕微重疊）")]
    [Range(0.15f, 1f)] public float cornerSizeFraction = 0.62f;
    [Tooltip("四角霜最大不透明度（★1206 外緣變柔後整體看起來較淡，所以從 0.6 提到 0.7）")]
    [Range(0f, 1f)] public float cornerMaxAlpha = 0.7f;
    [Tooltip("一個角結滿要幾秒（要比 DeathSequence 的 0.5 秒短，第 4 角才看得到）")]
    public float cornerGrowSeconds = 0.4f;
    [Tooltip("重生後一個角退乾淨要幾秒")]
    public float cornerClearSeconds = 0.45f;
    [Tooltip("剛被石化（還僵著）時，最新那個角的亮度倍率；石化結束後慢慢回到 1")]
    public float newestCornerBoost = 1.15f;

    private PlayerPetrification _pet;
    private RawImage _img;
    private Texture2D _tex;
    private float _level = 0f;
    private float _nextFind = 0f;

    private const int CornerCount = 4;
    private RawImage[] _corner = new RawImage[CornerCount];   // 依 cornerOrder 的順序（第 i 次石化對應 _corner[i]）
    private float[] _cLevel = new float[CornerCount];
    private Texture2D _cornerTex;
    private float _newestBoost = 1f;
    private int _lastW = -1, _lastH = -1;

    // ★1206 合併：荒原死亡套件用
    private static BraceFrostFX s_inst;
    private Canvas _canvas;
    /// <summary>荒原死亡套件：兩個世界裡整層不畫（硬撐的霜、四個角）。</summary>
    public static bool Suppressed;

    public static BraceFrostFX Install()
    {
        BraceFrostFX existing = FindFirstObjectByType<BraceFrostFX>();
        if (existing != null) return existing;
        GameObject go = new GameObject("BraceFrostFX (自動生成)");
        return go.AddComponent<BraceFrostFX>();
    }

    private void Awake()
    {
        s_inst = this;
        Canvas canvas = gameObject.AddComponent<Canvas>();
        _canvas = canvas;
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = canvasSortOrder;
        gameObject.AddComponent<CanvasScaler>();

        GameObject imgGo = new GameObject("Frost");
        imgGo.transform.SetParent(transform, false);
        _img = imgGo.AddComponent<RawImage>();
        _img.raycastTarget = false;
        _tex = BuildVignette(256);
        _img.texture = _tex;
        _img.color = new Color(frostColor.r, frostColor.g, frostColor.b, 0f);

        RectTransform rt = _img.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        // ★1206 四個角落的霜：同一張貼圖（亮在左下角），用 uvRect 翻轉給其他三個角
        _cornerTex = BuildCornerFrost(CornerTexSize);   // ★1206 512²：冰晶紋路需要解析度
        for (int i = 0; i < CornerCount; i++)
        {
            Corner c = (cornerOrder != null && i < cornerOrder.Length) ? cornerOrder[i] : (Corner)i;
            GameObject cg = new GameObject("CornerFrost_" + c);
            cg.transform.SetParent(transform, false);
            RawImage ri = cg.AddComponent<RawImage>();
            ri.raycastTarget = false;
            ri.texture = _cornerTex;
            ri.color = new Color(cornerFrostColor.r, cornerFrostColor.g, cornerFrostColor.b, 0f);

            bool right = c == Corner.TopRight || c == Corner.BottomRight;
            bool top = c == Corner.TopLeft || c == Corner.TopRight;
            // 貼圖 (0,0) 在 RawImage 左下；寬度給負值＝左右翻、高度給負值＝上下翻
            ri.uvRect = new Rect(right ? 1f : 0f, top ? 1f : 0f, right ? -1f : 1f, top ? -1f : 1f);

            RectTransform crt = ri.rectTransform;
            Vector2 anchor = new Vector2(right ? 1f : 0f, top ? 1f : 0f);
            crt.anchorMin = anchor;
            crt.anchorMax = anchor;
            crt.pivot = anchor;
            crt.anchoredPosition = Vector2.zero;
            _corner[i] = ri;
        }
        UpdateCornerSize();
    }

    private void UpdateCornerSize()
    {
        _lastW = Screen.width; _lastH = Screen.height;
        Canvas canvas = GetComponent<Canvas>();
        float scale = (canvas != null && canvas.scaleFactor > 0.01f) ? canvas.scaleFactor : 1f;
        float side = Screen.height * cornerSizeFraction / scale;
        for (int i = 0; i < CornerCount; i++)
            if (_corner[i] != null) _corner[i].rectTransform.sizeDelta = new Vector2(side, side);
    }

    private void Update()
    {
        if (_pet == null && Time.time >= _nextFind)
        {
            _pet = FindFirstObjectByType<PlayerPetrification>();
            _nextFind = Time.time + 1f;
        }

        if (_canvas != null && _canvas.enabled == Suppressed) _canvas.enabled = !Suppressed;   // ★1206 合併：兩個世界裡整層不畫

        bool active = false, passive = false;
        int frosted = 0;
        if (_pet != null)
        {
            active = _pet.IsBracing;
            passive = _pet.isPetrified && !_pet.IsBracing;
            frosted = Mathf.Clamp(_pet.currentPetrifyCount, 0, CornerCount);
        }

        // 全螢幕那層：只給按住 S 的硬撐（★1206 被動石化不再亮它）
        float target = active ? 1f : 0f;
        float speed = active ? 1f / Mathf.Max(0.05f, rampSeconds) : 1f / Mathf.Max(0.05f, releaseSeconds);
        _level = Mathf.MoveTowards(_level, target, Time.deltaTime * speed);

        if (_img != null)
        {
            float a = maxAlpha * _level * _level;
            _img.color = new Color(frostColor.r, frostColor.g, frostColor.b, Mathf.Clamp01(a));
        }

        // ★1206 四角計數：第 i 次石化 → 第 i 個角結霜並留著；計數歸零（重生）→ 一起退掉
        if (Screen.width != _lastW || Screen.height != _lastH) UpdateCornerSize();
        _newestBoost = Mathf.MoveTowards(_newestBoost, passive ? newestCornerBoost : 1f, Time.deltaTime * 0.5f);
        float grow = Time.deltaTime / Mathf.Max(0.05f, cornerGrowSeconds);
        float clear = Time.deltaTime / Mathf.Max(0.05f, cornerClearSeconds);
        for (int i = 0; i < CornerCount; i++)
        {
            if (_corner[i] == null) continue;
            bool lit = i < frosted;
            _cLevel[i] = Mathf.MoveTowards(_cLevel[i], lit ? 1f : 0f, lit ? grow : clear);
            float l = _cLevel[i];
            float smooth = l * l * (3f - 2f * l);
            float ca = cornerMaxAlpha * smooth * (i == frosted - 1 ? _newestBoost : 1f);
            _corner[i].color = new Color(cornerFrostColor.r, cornerFrostColor.g, cornerFrostColor.b, Mathf.Clamp01(ca));
        }
    }

    /// <summary>★1206 合併（荒原死亡套件用）：四角計數版沒有「整片霜蓋滿、只剩黑色的她」那一段，回 -1；
    /// 死亡套件就停一下，直接接滿屏的霜。</summary>
    public static float BeginDeathCover() { return -1f; }

    /// <summary>★1206 合併（荒原死亡套件用）：滿屏的霜底下把硬撐的霜、四個角一次清掉。
    /// 之後照石化次數重新算（重生或進兩個世界時次數歸零，四個角就不會再亮）。</summary>
    public static void ResetForDeath()
    {
        BraceFrostFX f = s_inst;
        if (f == null) return;
        f._level = 0f;
        f._newestBoost = 1f;
        if (f._img != null) f._img.color = new Color(f.frostColor.r, f.frostColor.g, f.frostColor.b, 0f);
        for (int i = 0; i < CornerCount; i++)
        {
            f._cLevel[i] = 0f;
            if (f._corner[i] != null) f._corner[i].color = new Color(f.cornerFrostColor.r, f.cornerFrostColor.g, f.cornerFrostColor.b, 0f);
        }
    }

    // ★1206 角落霜貼圖的程序化生成（確定性、不用外部素材；所有像素尺寸常數都是照 512 調的）
    private const int CornerTexSize = 512;

    /// <summary>
    /// 角落霜塊（★1206 美術要求：冰藍底霧＋白色冰晶紋路，像窗玻璃上的霜從角落長出來）。
    /// 貼圖的左下角（u=v=0）是角落，半徑 r 以貼圖邊長為 1；只畫這一張，其他三角用 RawImage.uvRect 的負寬／負高翻出來。
    /// 組成：①冰藍霧（柔和放射）②脊狀多層噪聲的細冰紋（ridged fbm）③從角落長出的羊齒狀冰枝（含側枝）④稀疏亮點。
    /// 外緣用長尾平滑淡出（r 0.30→0.95，再平方），r≥0.95 一定全透明，所以貼圖邊緣沒有方塊切邊。
    /// 注意：RGB 會再乘 RawImage.color（cornerFrostColor），所以「白」的上限就是 cornerFrostColor 本身。
    /// </summary>
    private static Texture2D BuildCornerFrost(int size)
    {
        const int S = CornerTexSize;
        Texture2D tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
        tex.name = "Procedural_FrostCorner";
        tex.hideFlags = HideFlags.HideAndDontSave;
        tex.wrapMode = TextureWrapMode.Clamp;

        // 冰枝與亮點先畫在兩張浮點圖上（取最大值合成）
        float[] spikes = new float[S * S];
        float[] spark = new float[S * S];
        uint rng = unchecked(1206u * 2654435761u);

        // 羊齒狀冰枝：從角落往外、略微彎曲，沿途長出 ±50~70 度的側枝（最多兩層）
        const int spikeCount = 11;
        for (int i = 0; i < spikeCount; i++)
        {
            float th = (i + RngRange(ref rng, 0.1f, 0.9f)) / spikeCount * (Mathf.PI * 0.5f);
            float len = S * RngRange(ref rng, 0.45f, 0.85f);
            float w = RngRange(ref rng, 1.5f, 2.1f);
            float inten = RngRange(ref rng, 0.8f, 1.0f);
            GrowFrostBranch(spikes, ref rng, 0f, 0f, th, len, w, inten, 0);
        }

        // 稀疏亮點：偏向角落、越遠越稀；少數幾顆帶小十字閃光
        int placed = 0, tries = 0;
        while (placed < 150 && tries < 2000)
        {
            tries++;
            float px = RngRange(ref rng, 0f, S), py = RngRange(ref rng, 0f, S);
            float pr = Mathf.Sqrt(px * px + py * py) / S;
            if (pr > 0.8f || RngNext(ref rng) > Mathf.Pow(1f - pr / 0.8f, 0.8f)) continue;
            float sz = RngRange(ref rng, 0.9f, 1.6f), br = RngRange(ref rng, 0.6f, 1.0f);
            DrawFrostSeg(spark, S, px, py, px, py, sz, br);
            if (br > 0.9f)
            {
                DrawFrostSeg(spark, S, px - 3f, py, px + 3f, py, 0.6f, br * 0.7f);
                DrawFrostSeg(spark, S, px, py - 3f, px, py + 3f, 0.6f, br * 0.7f);
            }
            placed++;
        }

        Color32[] px32 = new Color32[S * S];
        for (int y = 0; y < S; y++)
        {
            float v = (y + 0.5f) / S;      // 0＝底（角落）
            for (int x = 0; x < S; x++)
            {
                float u = (x + 0.5f) / S;   // 0＝左（角落）
                // 輕微扭曲座標，讓外緣與紋路不是死板的圓
                float wu = u + FrostNoise(u * 3f + 11.3f, v * 3f + 5.7f, 1) * 0.05f;
                float wv = v + FrostNoise(u * 3f + 31.1f, v * 3f + 17.9f, 2) * 0.05f;
                float r = Mathf.Sqrt(wu * wu + wv * wv);
                float f = 1f - FrostSmoothStep(0.30f, 0.95f, r);
                float fade = f * f;                 // r≥0.95 → 0；扭曲最多 ±0.035，貼圖邊（u 或 v＝1）必定 r≥0.965 → 全透明
                int idx = y * S + x;
                if (fade <= 0f)
                {
                    px32[idx] = new Color32(179, 224, 255, 0);
                    continue;
                }
                float inner = 1f - FrostSmoothStep(0f, 0.5f, r);

                // ① 冰藍底霧
                float nl = Mathf.Clamp01(0.5f + FrostNoise(u * 4f + 3.3f, v * 4f + 9.1f, 3) * 0.9f);
                float haze = 0.30f + 0.16f * nl;

                // ② 脊狀細冰紋（3 層 ridged noise，指數 7 讓線很細）
                float veins = 0f, amp = 1f, tot = 0f, freq = 6f;
                for (int o = 0; o < 3; o++)
                {
                    float g = FrostNoise(wu * freq + 7.7f * o, wv * freq + 3.1f * o, 10 + o);
                    float ridge = Mathf.Clamp01(1f - Mathf.Abs(g) * 2.4f);
                    veins += amp * Mathf.Pow(ridge, 7f);
                    tot += amp;
                    amp *= 0.55f; freq *= 2.1f;
                }
                veins = Mathf.Clamp01(veins / tot * 1.7f) * (1f - FrostSmoothStep(0.35f, 0.85f, r));

                // 合成：霧＋冰紋＋冰枝＋亮點，整體乘上放射長尾
                float a = Mathf.Clamp01(haze + veins * 0.60f + spikes[idx] * 1.0f + spark[idx] * 0.9f) * fade;
                // 冰紋／冰枝／亮點往白推，霧留冰藍
                float white = Mathf.Clamp01(veins * 1.1f + spikes[idx] * 1.3f + spark[idx] * 1.5f + 0.25f * inner * inner);
                float rr = 0.70f + (1f - 0.70f) * white;
                float gg = 0.88f + (1f - 0.88f) * white;
                px32[idx] = new Color32(
                    (byte)Mathf.RoundToInt(255f * rr),
                    (byte)Mathf.RoundToInt(255f * gg),
                    255,
                    (byte)Mathf.RoundToInt(255f * a));
            }
        }
        tex.SetPixels32(px32);
        tex.Apply();
        return tex;
    }

    // ---- 角落霜貼圖用的小工具（確定性：自帶雜湊與 xorshift，不依賴 UnityEngine.Random 狀態）----

    private static float RngNext(ref uint s)
    {
        s ^= s << 13; s ^= s >> 17; s ^= s << 5;
        return (s & 0xFFFFFFu) / 16777216f;
    }

    private static float RngRange(ref uint s, float a, float b) { return a + (b - a) * RngNext(ref s); }

    private static float FrostSmoothStep(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    private static uint FrostHash(int xi, int yi, int seed)
    {
        unchecked
        {
            uint h = ((uint)xi * 0x27d4eb2du) ^ ((uint)yi * 0x165667b1u) ^ ((uint)seed * 0x9e3779b1u);
            h ^= h >> 15; h *= 0x85ebca6bu; h ^= h >> 13; h *= 0xc2b2ae35u; h ^= h >> 16;
            return h;
        }
    }

    /// <summary>2D 梯度噪聲，值域約 -0.7～0.7（自己實作，確定性、不走原生呼叫）。</summary>
    private static float FrostNoise(float x, float y, int seed)
    {
        int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
        float fx = x - ix, fy = y - iy;
        float n00 = FrostGrad(ix, iy, seed, fx, fy);
        float n10 = FrostGrad(ix + 1, iy, seed, fx - 1f, fy);
        float n01 = FrostGrad(ix, iy + 1, seed, fx, fy - 1f);
        float n11 = FrostGrad(ix + 1, iy + 1, seed, fx - 1f, fy - 1f);
        float sx = fx * fx * fx * (fx * (fx * 6f - 15f) + 10f);
        float sy = fy * fy * fy * (fy * (fy * 6f - 15f) + 10f);
        return (n00 + (n10 - n00) * sx) * (1f - sy) + (n01 + (n11 - n01) * sx) * sy;
    }

    private static float FrostGrad(int ix, int iy, int seed, float dx, float dy)
    {
        float ang = (FrostHash(ix, iy, seed) & 0xFFFFFFu) / 16777216f * (Mathf.PI * 2f);
        return Mathf.Cos(ang) * dx + Mathf.Sin(ang) * dy;
    }

    /// <summary>在浮點圖上畫一段高斯膠囊線（取最大值合成）。w＝線寬（像素），inten＝強度。</summary>
    private static void DrawFrostSeg(float[] buf, int S, float x0, float y0, float x1, float y1, float w, float inten)
    {
        int pad = (int)(w * 3f) + 2;
        int xa = Mathf.Max(0, (int)Mathf.Min(x0, x1) - pad), xb = Mathf.Min(S - 1, (int)Mathf.Max(x0, x1) + pad);
        int ya = Mathf.Max(0, (int)Mathf.Min(y0, y1) - pad), yb = Mathf.Min(S - 1, (int)Mathf.Max(y0, y1) + pad);
        if (xa > xb || ya > yb) return;
        float dx = x1 - x0, dy = y1 - y0;
        float l2 = dx * dx + dy * dy;
        float inv = 1f / (w * w);
        for (int y = ya; y <= yb; y++)
        {
            float fy = y + 0.5f;
            for (int x = xa; x <= xb; x++)
            {
                float fx = x + 0.5f;
                float t = l2 > 1e-6f ? Mathf.Clamp01(((fx - x0) * dx + (fy - y0) * dy) / l2) : 0f;
                float ex = fx - (x0 + dx * t), ey = fy - (y0 + dy * t);
                float val = inten * Mathf.Exp(-(ex * ex + ey * ey) * inv);
                int i = y * S + x;
                if (val > buf[i]) buf[i] = val;
            }
        }
    }

    /// <summary>從 (x,y) 沿 theta 長出一條冰枝（漸細、漸弱、略彎），途中隨機長側枝（depth 0 主枝、1 側枝、2 小枝）。</summary>
    private static void GrowFrostBranch(float[] buf, ref uint rng, float x, float y, float theta, float length, float w, float inten, int depth)
    {
        const int S = CornerTexSize;
        const float step = 5f;
        int n = (int)(length / step);
        for (int i = 0; i < n; i++)
        {
            float s = i / (float)Mathf.Max(1, n);
            float taper = 1f - 0.75f * s;
            theta += (RngNext(ref rng) - 0.5f) * 0.16f;
            float nx = x + Mathf.Cos(theta) * step, ny = y + Mathf.Sin(theta) * step;
            if (Mathf.Sqrt(nx * nx + ny * ny) > 0.93f * S) break;
            DrawFrostSeg(buf, S, x, y, nx, ny, w * (0.55f + 0.45f * taper), inten * (0.4f + 0.6f * taper));
            if (depth < 2 && s > 0.06f && s < 0.9f && RngNext(ref rng) < (depth == 0 ? 0.20f : 0.12f))
            {
                float side = RngNext(ref rng) < 0.5f ? 1f : -1f;
                float bt = theta + side * RngRange(ref rng, 0.85f, 1.2f);
                float bl = length * RngRange(ref rng, 0.16f, 0.34f) * (1f - 0.6f * s);
                GrowFrostBranch(buf, ref rng, nx, ny, bt, bl, w * 0.72f, inten * 0.8f, depth + 1);
            }
            x = nx; y = ny;
        }
    }

    /// <summary>邊緣結霜：中央透明，往四角越來越白，加一點不規則的霜紋。</summary>
    private static Texture2D BuildVignette(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "Procedural_FrostVignette";
        tex.hideFlags = HideFlags.HideAndDontSave;
        tex.wrapMode = TextureWrapMode.Clamp;
        Color32[] px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = (y + 0.5f) / size * 2f - 1f;
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v) / 1.4142f;          // 0＝中心，1＝角落
                float edge = Mathf.Clamp01((r - 0.38f) / 0.62f);
                float a = Mathf.Pow(edge, 1.7f);
                float frost = Mathf.PerlinNoise(u * 6.3f + 3.1f, v * 6.3f + 7.7f);   // 霜紋
                a *= 0.75f + 0.5f * frost;
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(a)));
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    private void OnDestroy()
    {
        if (s_inst == this) s_inst = null;
        Suppressed = false;
        if (_tex != null) Destroy(_tex);
        if (_cornerTex != null) Destroy(_cornerTex);
    }
}
