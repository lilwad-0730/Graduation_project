using UnityEngine;

/// <summary>
/// ★1207 水下育兒物品（collect_objects：奶瓶、音樂盒、搖鈴）融進水裡，不要像貼在畫面上的貼圖。
/// 原本是全亮的粉彩圖、不受水下光線影響、完全靜止，在深藍的水裡很突兀。這支不換圖、不動場景，執行時加上：
///   1. 水色染色：圖乘上一層水的藍綠色（像隔著水看），亮度、彩度都往場景靠。
///   2. 柔光：身後一圈很淡的暖色光暈，慢慢呼吸（是「回憶的東西」，要看得出來，但不是硬邊貼紙）。
///   3. 漂浮：上下浮沉＋輕輕左右擺，每個物品節奏錯開。
///   4. 水面光紋：亮度隨時間微微閃動，像水面折射下來的光。
/// 由 UnderwaterNurseryItem.Awake 自動加上（在它記下原本顏色之前，所以撿起淡出、重生還原都用染過色的顏色）。
/// 撿起後停止所有效果（撿起動畫照原本的）；光暈跟著圖一起縮小、淡出。
/// </summary>
[DisallowMultipleComponent]
public class UnderwaterItemLook : MonoBehaviour
{
    [Header("水色染色（乘在圖上）")]
    public Color waterTint = new Color(0.74f, 0.84f, 0.97f, 1f);

    [Header("柔光")]
    public bool glow = true;
    public Color glowColor = new Color(1f, 0.93f, 0.80f, 0.30f);
    [Tooltip("光暈直徑＝圖高的幾倍")]
    public float glowSize = 1.35f;
    [Tooltip("光暈呼吸幅度（透明度 ±）與週期（秒）")]
    public float glowPulse = 0.25f;
    public float glowPeriod = 3.4f;

    [Header("漂浮")]
    [Tooltip("上下浮沉幅度（米）與週期（秒）")]
    public float bobAmplitude = 0.12f;
    public float bobPeriod = 3.2f;
    [Tooltip("左右擺動角度（度）與週期（秒）")]
    public float swayDegrees = 3.5f;
    public float swayPeriod = 4.6f;

    [Header("水面光紋")]
    [Tooltip("亮度閃動幅度（±），0＝關")]
    public float causticAmount = 0.07f;
    public float causticSpeed = 0.9f;

    private SpriteRenderer _sr;
    private UnderwaterNurseryItem _item;
    private Vector3 _basePos;
    private Quaternion _baseRot;
    private Color _baseColor;
    private float _phase;
    private SpriteRenderer _glow;
    private Color _lastSet;

    private static Sprite _glowSprite;

    private void Awake()
    {
        _sr = GetComponent<SpriteRenderer>();
        _item = GetComponent<UnderwaterNurseryItem>();
        _basePos = transform.position;
        _baseRot = transform.rotation;
        _phase = Random.value * 100f;
        if (_sr == null) return;

        Color c = _sr.color;
        _baseColor = new Color(c.r * waterTint.r, c.g * waterTint.g, c.b * waterTint.b, c.a);
        _sr.color = _baseColor;
        _lastSet = _baseColor;
        if (glow) BuildGlow();
    }

    private void BuildGlow()
    {
        if (_glowSprite == null) _glowSprite = MakeGlowSprite();
        GameObject g = new GameObject("[UnderwaterGlow]");
        g.transform.SetParent(transform, false);
        g.transform.localPosition = _sr.sprite != null ? (Vector3)_sr.sprite.bounds.center : Vector3.zero;
        _glow = g.AddComponent<SpriteRenderer>();
        _glow.sprite = _glowSprite;
        _glow.sortingLayerID = _sr.sortingLayerID;
        _glow.sortingOrder = _sr.sortingOrder - 1;
        _glow.color = glowColor;
        // 光暈直徑＝圖高 × glowSize（_glowSprite 是 1 單位大）
        float h = _sr.sprite != null ? _sr.sprite.bounds.size.y : 1f;
        g.transform.localScale = Vector3.one * (h * glowSize);
    }

    private static Sprite MakeGlowSprite()
    {
        const int n = 128;
        Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "UnderwaterItemGlow" };
        Color32[] px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - r);
                a = a * a * (3f - 2f * a);   // 柔邊
                a *= a;                       // 中間亮、外圈很快變淡
                px[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        t.SetPixels32(px);
        t.Apply(false, true);
        return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
    }

    private bool Collected => _item != null && _item.IsCollected;

    private void LateUpdate()
    {
        if (_sr == null) return;
        float time = Time.time + _phase;

        if (Collected)
        {
            // 撿起動畫由 UnderwaterNurseryItem 負責；光暈跟著圖的透明度一起淡出
            if (_glow != null) { Color gc = glowColor; gc.a *= _baseColor.a > 0f ? _sr.color.a / _baseColor.a : 0f; _glow.color = gc; }
            return;
        }

        // 重生時 UnderwaterNurseryItem 會把顏色設回它記下的（染過色的）顏色；如果有人改成別的顏色，就以新的為準
        if (_sr.color != _lastSet) _baseColor = _sr.color;

        float bob = Mathf.Sin(time * Mathf.PI * 2f / Mathf.Max(0.1f, bobPeriod)) * bobAmplitude;
        float drift = Mathf.Sin(time * Mathf.PI * 2f / Mathf.Max(0.1f, bobPeriod * 1.7f)) * bobAmplitude * 0.35f;
        float sway = Mathf.Sin(time * Mathf.PI * 2f / Mathf.Max(0.1f, swayPeriod)) * swayDegrees;
        transform.SetPositionAndRotation(_basePos + new Vector3(drift, bob, 0f), _baseRot * Quaternion.Euler(0f, 0f, sway));

        float k = 1f + causticAmount * (Mathf.PerlinNoise(time * causticSpeed, _phase) * 2f - 1f);
        Color c = new Color(Mathf.Clamp01(_baseColor.r * k), Mathf.Clamp01(_baseColor.g * k), Mathf.Clamp01(_baseColor.b * k), _baseColor.a);
        _sr.color = c;
        _lastSet = c;

        if (_glow != null)
        {
            float p = 1f + glowPulse * Mathf.Sin(time * Mathf.PI * 2f / Mathf.Max(0.1f, glowPeriod));
            Color gc = glowColor;
            gc.a = Mathf.Clamp01(glowColor.a * p);
            _glow.color = gc;
        }
    }
}
