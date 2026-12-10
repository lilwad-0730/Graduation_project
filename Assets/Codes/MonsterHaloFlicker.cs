using UnityEngine;

/// <summary>
/// ★1210 書頭怪身旁紅光「太圓滑、太假」：讓光暈像煙霧一樣一直在變形、明暗不定。
/// 掛在 Shadow_HaloGlowSprite（底層光暈）上，底下的 wisps 子物件是第二層煙霧（不同的雜訊貼圖）。
///
/// ★1210b 一定要以「鏡頭」為準擺方向（實測：怪物物件朝她轉了 ±90°，光暈是它的子物件，平面跟著轉成側面對鏡頭；
///   再繞本地 Z 轉，等於繞世界 X 翻滾，從鏡頭看就是一條直直的紅色光柱，像套了游泳圈）：
///   ・光暈：每幀把世界旋轉設成「正面朝鏡頭」，只在畫面平面上轉；大小照身體實際高度（不吃物件 20 多倍的縮放）；
///     深度放到身體後面，只從輪廓旁邊透出來
///   ・粒子：每幀把世界旋轉擺正（本地 Z＝世界上、本地 Y＝鏡頭方向），噴出範圍照身體的寬高
///   ・兩層各自用 Perlin 雜訊做呼吸、閃爍，點光源亮度也不規則起伏
/// 跟 ShadowMonsterController 不打架：它設的顏色、大小、亮度當作「基準值」，這裡每幀只在基準值上乘倍率；
///   偵測到它改過（淡入淡出、懲罰時變大）就重新記成新的基準。
/// ★1210c 實測「動得太劇烈、像貼在身上的動圖」：轉動、呼吸、閃爍都放慢放小；位置改成平滑跟著身體中心（不再每幀黏在會晃的骨頭上）；
///   另外加「紅霧」粒子：大片煙霧從身體周圍慢慢往外飄、變大、變淡，留在世界上，怪物跑過去會在身後留一條霧。
/// 排在 MonsterGlowAnchor（3000）之後：它先把位置釘在骨頭上，這裡再改成平滑後的位置，並管旋轉、大小、深度、明暗、紅霧。
/// </summary>
[DefaultExecutionOrder(3100)]
[DisallowMultipleComponent]
public class MonsterHaloFlicker : MonoBehaviour
{
    [Tooltip("第二層煙霧")]
    public SpriteRenderer wisps;
    [Tooltip("跟著起伏的點光源（留空＝不動光源）")]
    public Light haloLight;
    [Tooltip("餘燼粒子（留空＝不動粒子）")]
    public ParticleSystem embers;
    [Tooltip("★1210c 往周圍散發的紅霧（留空＝沒有）")]
    public ParticleSystem mist;
    [Tooltip("用來量大小的身體（留空＝自動找頂點最多的 SkinnedMeshRenderer）")]
    public Renderer body;

    [Tooltip("★1210e 跟著怪物移動的那層紅光（兩層光暈貼圖）要不要畫。預設關：只留持續散發的紅霧和留在世界上的餘燼。\n" +
             "關掉只是不畫（forceRenderingOff），淡入淡出、紅霧和光源照常運作")]
    public bool showBodyGlow = false;

    [Header("大小與位置（以鏡頭為準）")]
    [Tooltip("光暈直徑＝身體高度的幾倍")]
    public float sizeToBody = 1.3f;
    [Tooltip("光暈放在身體後面多遠（公尺，沿鏡頭方向）")]
    public float depthBehind = 2f;
    [Range(0f, 1f), Tooltip("光暈整體透明度倍率（光暈現在是正面朝鏡頭、整片看得到，原本的 0.75 太重）")]
    public float alphaScale = 0.4f;   // ★1210c 有紅霧之後，貼身的光暈再淡一點
    [Tooltip("餘燼的噴出範圍＝身體寬、高的幾倍")]
    public Vector2 emberSpread = new Vector2(0.55f, 0.5f);
    [Tooltip("★1210c 光暈跟著身體移動的平滑秒數：0＝死黏在身上（跑步動畫一晃就跟著晃，像貼紙）；越大越像霧慢慢跟上")]
    public float followSmooth = 0.35f;

    [Header("★1210c 紅霧")]
    [Tooltip("紅霧從身體周圍哪個範圍冒出來＝身體寬、高的幾倍")]
    public Vector2 mistSpread = new Vector2(0.45f, 0.45f);
    [Tooltip("每團霧的大小＝身體高度的幾倍（最小～最大）")]
    public Vector2 mistSizeToBody = new Vector2(0.3f, 0.55f);
    [Range(0f, 1f), Tooltip("紅霧的透明度")]
    public float mistAlpha = 0.45f;   // ★1210f 原本 0.3，太透明

    [Header("旋轉（度／秒，畫面平面上）")]
    public float baseSpin = 1.2f;    // ★1210c 原本 5／−13，在遊戲裡轉得太明顯，像動圖
    public float wispSpin = -3f;

    [Header("呼吸（大小起伏）")]
    [Range(0f, 0.4f)] public float baseBreath = 0.035f;   // ★1210c 呼吸、閃爍都減半、放慢
    [Range(0f, 0.4f)] public float wispBreath = 0.06f;
    public float breathSpeed = 0.12f;

    [Header("閃爍（透明度起伏）")]
    [Range(0f, 1f)] public float baseFlicker = 0.1f;
    [Range(0f, 1f)] public float wispFlicker = 0.2f;
    [Range(0f, 1f), Tooltip("第二層的基礎透明度（相對於底層）")]
    public float wispAlpha = 0.6f;
    public float flickerSpeed = 0.35f;

    [Header("光源")]
    [Range(0f, 1f)] public float lightFlicker = 0.12f;

    private SpriteRenderer _sr;
    private Color _baseColor, _written;
    private Vector3 _baseScale, _writtenScale, _firstBaseScale;
    private float _baseIntensity, _writtenIntensity;
    private bool _inited;
    private float _seed;
    private float _nextBodyLookup;
    private Vector3 _follow, _followVel;   // ★1210c 平滑跟隨的位置
    private bool _hasFollow;
    private float _maxBaseAlpha = 0.01f;

    private void Awake()
    {
        _sr = GetComponent<SpriteRenderer>();
        _seed = Random.Range(0f, 100f);
    }

    private void FindBody()
    {
        Transform root = transform.parent != null ? transform.parent : transform;
        int best = -1;
        foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (smr == null || smr.sharedMesh == null) continue;
            int n = smr.sharedMesh.vertexCount;
            if (n > best) { best = n; body = smr; }
        }
    }

    private void LateUpdate()
    {
        if (_sr == null) return;
        float t = Time.time;

        // 基準值：第一次、或 ShadowMonsterController 改過之後重新記
        if (!_inited || _sr.color != _written) _baseColor = _sr.color;
        if (!_inited || transform.localScale != _writtenScale) _baseScale = transform.localScale;
        if (!_inited) _firstBaseScale = _baseScale;
        if (haloLight != null && (!_inited || !Mathf.Approximately(haloLight.intensity, _writtenIntensity))) _baseIntensity = haloLight.intensity;
        _inited = true;

        if (body == null && Time.unscaledTime >= _nextBodyLookup) { _nextBodyLookup = Time.unscaledTime + 0.5f; FindBody(); }
        Camera cam = Camera.main;
        Vector3 camFwd = cam != null ? cam.transform.forward : Vector3.forward;
        Bounds bb = body != null ? body.bounds : new Bounds(transform.position, Vector3.one * 10f);
        float bodyH = Mathf.Max(1f, bb.size.y);
        Vector3 camRight = cam != null ? cam.transform.right : Vector3.right;
        float bodyW = Mathf.Max(1f, Vector3.Dot(bb.size, new Vector3(Mathf.Abs(camRight.x), Mathf.Abs(camRight.y), Mathf.Abs(camRight.z))));   // 畫面上看到的寬度

        // 懲罰時變大：ShadowMonsterController 改的是本地縮放，換算成倍率
        float grow = _firstBaseScale.x > 0.0001f ? _baseScale.x / _firstBaseScale.x : 1f;

        // ── 底層光暈：正面朝鏡頭、只在畫面上轉；大小照身體；放到身體後面 ──
        transform.rotation = Quaternion.LookRotation(camFwd, Vector3.up) * Quaternion.Euler(0f, 0f, t * baseSpin);
        float spriteUnit = _sr.sprite != null ? Mathf.Max(0.01f, _sr.sprite.bounds.size.y) : 1.28f;
        float parentScale = transform.parent != null ? Mathf.Max(0.0001f, Mathf.Abs(transform.parent.lossyScale.y)) : 1f;
        float bBreath = 1f + baseBreath * (Mathf.PerlinNoise(_seed, t * breathSpeed) * 2f - 1f);
        float local = bodyH * sizeToBody * grow / (spriteUnit * parentScale) * bBreath;
        _writtenScale = new Vector3(local, local, local);
        transform.localScale = _writtenScale;

        // ★1210c 位置：平滑地跟著身體中心（不是每幀死黏在骨頭上，跑步動畫上下晃時光暈不跟著抖）；
        //   瞬移（重生、重新擺位）時直接跳過去，不拖一條長長的滑動
        float depth = Vector3.Dot(bb.extents, new Vector3(Mathf.Abs(camFwd.x), Mathf.Abs(camFwd.y), Mathf.Abs(camFwd.z)));
        Vector3 target = bb.center;
        bool jumped = !_hasFollow || (target - _follow).magnitude > bodyH * 1.5f;
        if (jumped || followSmooth <= 0f) { _follow = target; _followVel = Vector3.zero; }
        else _follow = Vector3.SmoothDamp(_follow, target, ref _followVel, followSmooth);
        _hasFollow = true;
        Vector3 behind = _follow + camFwd * (Vector3.Dot(bb.center - _follow, camFwd) + depth + Mathf.Max(0f, depthBehind));
        transform.position = behind;   // 畫面上的位置＝平滑後的身體中心；深度＝身體後面

        float bFlick = 1f - baseFlicker * Mathf.PerlinNoise(_seed + 10f, t * flickerSpeed);
        _written = new Color(_baseColor.r, _baseColor.g, _baseColor.b, _baseColor.a * alphaScale * bFlick);
        _sr.color = _written;
        _sr.forceRenderingOff = !showBodyGlow;   // ★1210e 不用 enabled：enabled 是 ShadowMonsterController 拿來表示「怪物看得見」的，紅霧也看它

        // ── 第二層：反方向轉、呼吸和閃爍都比較大，跟底層錯開 ──
        if (wisps != null)
        {
            Transform w = wisps.transform;
            w.localRotation = Quaternion.Euler(0f, 0f, t * (wispSpin - baseSpin));   // 抵銷底層的轉動再反轉
            float wb = 1f + wispBreath * (Mathf.PerlinNoise(_seed + 20f, t * breathSpeed * 1.3f) * 2f - 1f);
            w.localScale = Vector3.one * 0.9f * wb;
            w.localPosition = new Vector3(0f, 0f, -0.001f);
            float wf = 1f - wispFlicker * Mathf.PerlinNoise(_seed + 30f, t * flickerSpeed * 1.4f);
            wisps.color = new Color(_baseColor.r, _baseColor.g * 0.85f, _baseColor.b * 0.85f, _baseColor.a * alphaScale * wispAlpha * wf);
            wisps.enabled = _sr.enabled;
            wisps.forceRenderingOff = !showBodyGlow;   // ★1210e
        }

        // ── 餘燼：世界方向擺正（本地 Z＝上、本地 Y＝朝鏡頭），噴出範圍照身體寬高 ──
        if (embers != null)
        {
            embers.transform.rotation = Quaternion.LookRotation(Vector3.up, -camFwd);
            var shape = embers.shape;
            float r = Mathf.Max(0.01f, shape.radius);
            shape.scale = new Vector3(bodyW * emberSpread.x / r, 0.3f, bodyH * emberSpread.y / r);
        }

        // ── ★1210c 紅霧：發射點在身體中心（不平滑，霧從身體冒出來），範圍照身體寬高；粒子留在世界上自己飄散 ──
        if (mist != null)
        {
            _maxBaseAlpha = Mathf.Max(_maxBaseAlpha, _baseColor.a);
            bool visible = _sr.enabled && _baseColor.a > 0.01f;
            if (!visible)
            {
                if (mist.isPlaying || mist.particleCount > 0) mist.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            else
            {
                if (jumped) mist.Clear();
                mist.transform.SetPositionAndRotation(bb.center, Quaternion.LookRotation(camFwd, Vector3.up));
                var ms = mist.shape;
                float mr = Mathf.Max(0.01f, ms.radius);
                ms.scale = new Vector3(bodyW * mistSpread.x / mr, bodyH * mistSpread.y / mr, Mathf.Max(0.5f, depth * 0.3f) / mr);
                var mm = mist.main;
                mm.startSize = new ParticleSystem.MinMaxCurve(bodyH * mistSizeToBody.x * grow, bodyH * mistSizeToBody.y * grow);
                Color mc = mm.startColor.color;
                mc.a = mistAlpha * Mathf.Clamp01(_baseColor.a / _maxBaseAlpha);
                mm.startColor = mc;
                if (!mist.isPlaying) mist.Play();
            }
        }

        // ── 光源：不規則起伏（兩個頻率疊在一起，偶爾會暗一下）──
        if (haloLight != null)
        {
            float n = Mathf.PerlinNoise(_seed + 40f, t * flickerSpeed * 1.7f) * 0.7f + Mathf.PerlinNoise(_seed + 50f, t * flickerSpeed * 4.1f) * 0.3f;
            _writtenIntensity = _baseIntensity * (1f - lightFlicker * n);
            haloLight.intensity = _writtenIntensity;
        }
    }
}
