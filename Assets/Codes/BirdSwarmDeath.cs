using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// ★1207 荒原被鳥打死：鳥群吞沒（取代原本「掉出畫面」）。
///
///  ★1207b 重新編排（全部用不受暫停影響的時間，約 5.1 秒）：
///   命中  0.25 秒  鏡頭往前頂一下
///   盤旋  3.20 秒  二十幾隻烏鴉陸續飛來，分三層高度繞著她轉成一個立體的鳥漩渦：
///                  從她前面掠過時大、繞到背後時小，圈子越收越緊、越轉越快
///   蓄勢  0.55 秒  鳥圈猛然張開、全部轉頭面向鏡頭，叫聲突然收住（暴風雨前的一拍）
///   俯衝  1.10 秒  正面朝鏡頭撲來，分批掠過畫面邊緣，最後幾隻放大蓋住整個畫面、轉成深色
///   轉場全黑之後把控制權還給 PlayerRespawnSystem：它照原本的流程漸黑、清狀態、傳送、淡入，這裡不碰。
///
///  鳥跟遊戲內的一模一樣：用同一個 crow.FBX 與 birdAnimatorController（Resources/BirdSwarm/CrowSwarmVisual），
///  大小、叫聲、振翅聲從場景裡活著的鳥身上抄（IndividualBirdEnemy），抄不到才用預設。
///
///  為什麼不會跟別的系統打架：
///   ・鳥是純演出：沒有碰撞框、沒有任何 AI／IResettable 腳本，不會觸發 DeathZone、存檔點，也不會被重置機制碰到。
///   ・鏡頭推近沿用 EmotionFramingFX 的做法：只在「這台鏡頭要畫畫面的前一刻」縮小 orthographicSize、畫完立刻還原，
///     所有鏡頭腳本（追蹤、邊界、Cinemachine）看到的都是原本的數字。乘上 MotionComfort.Scale（動態強度）。
///   ・黑幕用自己的 Canvas（sortingOrder 998，比重生黑幕 999 低），重生黑幕到全黑之後呼叫 Release() 才收掉，沒有閃爍。
///   ・任何一種意外（重生被看門狗強制收尾、場景切換、出錯、超時）都會自己收乾淨：鳥、黑幕、聲音壓低、手把震動全部還原。
///   ・找不到鳥的預製物、鏡頭不是正交、已經有一個在演，TryBegin 回傳 false，呼叫端照舊走「掉出畫面」。
///  關掉：BirdSwarmDeath.Enabled = false，或 PlayerRespawnSystem 的 birdDeathSwarm 取消打勾。
/// </summary>
public class BirdSwarmDeath : MonoBehaviour
{
    public static bool Enabled = true;

    // ── 時間軸（秒）──────────────────────────────
    public static float PunchSeconds = 0.25f;      // 命中那一拍
    public static float VortexSeconds = 3.2f;      // 盤旋
    public static float TurnSeconds = 0.55f;       // 蓄勢：張開、轉頭面向鏡頭
    public static float DiveSeconds = 1.1f;        // 俯衝蓋住畫面
    public static float EntrySpread = 1.2f;        // 鳥進場的先後差
    public static float EntryFly = 1.1f;           // 每隻從畫面外飛到定位花多久

    // ── 鳥群 ─────────────────────────────────────
    public static int BirdCount = 28;
    public static int HeroBirdCount = 6;           // 最後蓋住畫面的那幾隻
    public static float DefaultBirdScale = 21f;    // 找不到場景裡的鳥時用（荒原的烏鴉縮放中位數約 21）
    public static float BirdUnitWidth = 0.19f;     // 預製物在 scale=1 時鳥大約多大（世界單位）
    public static float RingRadius = 6.0f;         // 漩渦收緊後的半徑（鏡頭 OrthoSize 17 為基準）
    public static float SpinStart = 2.0f;          // 起始轉速（弧度/秒）
    public static float SpinAccel = 0.9f;          // 轉速增加量
    public static float DivePitch = 28f;           // 俯衝時鳥身仰起幾度（露出翅膀與腹部，正面才不會只剩一條線）

    // ── 鏡頭與畫面 ───────────────────────────────
    public static float ZoomPunch = 0.94f;
    public static float ZoomVortex = 0.80f;        // 盤旋結束
    public static float ZoomTurn = 0.86f;          // 蓄勢時稍微退開
    public static float ZoomDive = 0.70f;
    public static float VignetteMax = 0.88f;

    // ── 手把震動（持續）────────────────────────────
    public static float RumbleLowStart = 0.10f, RumbleLowEnd = 0.60f;
    public static float RumbleHighStart = 0.05f, RumbleHighEnd = 0.50f;
    private const string RumbleKey = "birdSwarm";

    // ── 聲音 ─────────────────────────────────────
    public static float DuckLevel = 0.40f;
    public static float CallVolume = 0.9f;
    public static float FlapVolume = 0.8f;

    private const float MaxLifetime = 10f;         // 保險：不管發生什麼，這麼久之後自己收掉

    public static BirdSwarmDeath Current { get; private set; }

    /// <summary>畫面已經完全被蓋住（可以接著漸黑重生了）。</summary>
    public bool Covered { get; private set; }
    /// <summary>演出中途出錯：已經直接蓋黑，呼叫端照常往下走就好。</summary>
    public bool Failed { get; private set; }
    /// <summary>目前套用的視野係數（驗收／除錯用，1＝沒縮）。</summary>
    public static float CurrentZoomFactor = 1f;

    public static float TotalSeconds { get { return PunchSeconds + VortexSeconds + TurnSeconds + DiveSeconds; } }

    private class Bird
    {
        public Transform holder;   // 永遠對齊鏡頭：大小放在這層，俯衝時可以只壓扁「朝鏡頭」那一軸，避免被近裁面切掉
        public Transform body;     // 烏鴉本體，只管朝向
        public Animator an;
        public float a0;           // 在圈上的起始角度
        public int ring;           // 0 低、1 中、2 高
        public float rF;           // 半徑個體差
        public float phase;
        public float enterDelay;
        public float flapMul;
        public float baseScale;
        public bool hero;
        public float diveDelay;    // 俯衝出發先後（0～1 的比例）
        public Vector2 diveViewport;
        public float diveFinalScale;
        public float diveYaw;
        public bool diveCaptured;
        public Vector3 diveFrom;
        public float diveFromScale;
    }

    private readonly List<Bird> _birds = new List<Bird>();
    private Transform _target;
    private Camera _cam;
    private Color _coverColor = Color.black;
    private Vector3 _center;

    private Canvas _canvas;
    private Image _vignette;
    private Image _cover;
    private Texture2D _vignetteTex;
    private Sprite _vignetteSprite;

    private AudioSource[] _voices;
    private int _voiceIdx;
    private AudioClip _callClip, _flapClip;
    private float _nextCall, _nextFlap;
    private bool _diveBurstPlayed;

    private float _age;
    private bool _released;
    private float _savedDuck = 1f;
    private bool _duckApplied;

    private float _zoomFactor = 1f;
    private float _camSaved, _camApplied;
    private bool _camTouched;

    // ───────────────── 對外 ─────────────────

    /// <summary>
    /// 開始演出。成功回傳 true（swarm 是新建的演出），呼叫端要等 swarm.Covered 或 swarm.Failed；
    /// 回傳 false 代表沒辦法演（沒預製物、不是正交鏡頭…），呼叫端照舊走「掉出畫面」。
    /// coverColor 請傳重生黑幕的顏色，這樣接上重生黑幕時顏色是連續的。
    /// </summary>
    public static bool TryBegin(Transform target, Color coverColor, out BirdSwarmDeath swarm)
    {
        swarm = null;
        if (!Enabled || Current != null || target == null) return false;
        Camera cam = Camera.main;
        if (cam == null || !cam.orthographic) return false;
        GameObject prefab = Resources.Load<GameObject>("BirdSwarm/CrowSwarmVisual");
        if (prefab == null) { Debug.LogWarning("【鳥群吞沒】找不到 Resources/BirdSwarm/CrowSwarmVisual，改走掉出畫面"); return false; }

        GameObject go = new GameObject("[鳥群吞沒]");
        BirdSwarmDeath s = go.AddComponent<BirdSwarmDeath>();
        bool ok = false;
        try { ok = s.Init(prefab, target, cam, coverColor); }
        catch (System.Exception e) { Debug.LogWarning("【鳥群吞沒】開始失敗，改走掉出畫面：" + e.GetType().Name + "：" + e.Message); }
        if (!ok) { Destroy(go); return false; }
        swarm = s;
        return true;
    }

    /// <summary>重生黑幕已經全黑，可以收掉鳥與黑幕。可重複呼叫。</summary>
    public void Release()
    {
        if (_released) return;
        _released = true;
        Destroy(gameObject);
    }

    // ───────────────── 初始化 ─────────────────

    private bool Init(GameObject prefab, Transform target, Camera cam, Color coverColor)
    {
        _target = target;
        _cam = cam;
        _coverColor = new Color(coverColor.r, coverColor.g, coverColor.b, 1f);
        Current = this;

        // 從場景裡活著的鳥抄大小、叫聲、振翅聲。
        //   外觀不抄：預製物用的就是 crow.FBX 的預設材質，跟場景裡鳥身上的一樣
        //   （IndividualBirdEnemy 底下 GetComponentInChildren<Renderer> 會先抓到「敵意眼睛」的 Sprite 材質，抄了鳥會變白色剪影）。
        float scale = DefaultBirdScale;
        IndividualBirdEnemy[] all = FindObjectsByType<IndividualBirdEnemy>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        List<float> scales = new List<float>();
        foreach (IndividualBirdEnemy tpl in all)
        {
            if (tpl == null) continue;
            if (_callClip == null) _callClip = tpl.warningClip;
            if (_flapClip == null) _flapClip = tpl.flapClip;
            if (tpl.GetComponentInChildren<SkinnedMeshRenderer>(true) == null) continue;
            float ls = tpl.transform.lossyScale.x;
            if (ls > 8f && ls < 40f) scales.Add(ls);
        }
        if (scales.Count > 0) { scales.Sort(); scale = scales[scales.Count / 2]; }

        _center = TargetCenter();
        float halfW = cam.orthographicSize * cam.aspect;

        int n = Mathf.Max(6, BirdCount);
        int heroN = Mathf.Clamp(HeroBirdCount, 1, n);
        for (int i = 0; i < n; i++)
        {
            Bird b = new Bird();
            GameObject h = new GameObject("SwarmCrow_" + i);
            h.transform.SetParent(transform, false);
            b.holder = h.transform;
            b.holder.localScale = Vector3.zero;   // 進場時才放大，避免在畫面中間突然冒出來

            GameObject g = Instantiate(prefab, b.holder);
            b.body = g.transform;
            b.body.localPosition = Vector3.zero;
            b.body.localScale = Vector3.one;
            b.an = g.GetComponent<Animator>();

            b.hero = i >= n - heroN;
            b.ring = i % 3;
            b.a0 = (i / (float)n) * Mathf.PI * 2f * 3f + Random.Range(-0.35f, 0.35f);   // 三層各自繞滿一圈
            b.rF = Random.Range(0.82f, 1.18f);
            b.phase = Random.Range(0f, Mathf.PI * 2f);
            b.enterDelay = (i / (float)n) * EntrySpread;   // 一隻接一隻飛進來
            b.flapMul = Random.Range(0.9f, 1.25f);
            b.baseScale = scale * Random.Range(0.85f, 1.15f);

            if (b.hero)
            {
                // 最後出發、停在畫面中段、放到比畫面還大
                int hi = i - (n - heroN);
                b.diveDelay = 0.22f + 0.20f * (hi / (float)Mathf.Max(1, heroN - 1));
                b.diveViewport = new Vector2(0.2f + 0.6f * ((hi * 0.618f) % 1f), 0.3f + 0.4f * ((hi * 0.38f) % 1f));
                b.diveFinalScale = (halfW * 2f * Random.Range(0.9f, 1.5f)) / Mathf.Max(0.01f, BirdUnitWidth);
            }
            else
            {
                // 其他的分批從畫面邊緣掠過去
                b.diveDelay = Random.Range(0f, 0.38f);
                float ang = (i / (float)Mathf.Max(1, n - heroN)) * Mathf.PI * 2f + Random.Range(-0.2f, 0.2f);
                b.diveViewport = new Vector2(0.5f + Mathf.Cos(ang) * 0.72f, 0.5f + Mathf.Sin(ang) * 0.72f);
                b.diveFinalScale = b.baseScale * Random.Range(4f, 7f);
            }
            b.diveYaw = Random.Range(-14f, 14f);

            if (b.an != null)
            {
                b.an.applyRootMotion = false;
                b.an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                AnimStateResolver.SetFlying(b.an, true);
                AnimStateResolver.PlaySafe(b.an, "flying", Random.value);
                b.an.speed = 1.2f * b.flapMul;
            }
            foreach (SkinnedMeshRenderer smr in g.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.updateWhenOffscreen = true;
            _birds.Add(b);
        }

        BuildOverlay();
        BuildVoices();

        _savedDuck = AudioManager.ExternalDuckTarget;
        AudioManager.ExternalDuckTarget = Mathf.Min(_savedDuck, DuckLevel);
        _duckApplied = true;

        RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        RenderPipelineManager.endCameraRendering += OnEndCamera;
        Debug.Log($"【鳥群吞沒】開始：{n} 隻（{heroN} 隻蓋畫面），鳥大小 {scale:F1}，共約 {TotalSeconds:F2} 秒");
        return true;
    }

    private void BuildOverlay()
    {
        GameObject cg = new GameObject("SwarmCanvas");
        cg.transform.SetParent(transform, false);
        _canvas = cg.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 998;   // 比重生黑幕（999）低

        // 暗角：中間透明、四周黑
        const int N = 128;
        _vignetteTex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        _vignetteTex.wrapMode = TextureWrapMode.Clamp;
        _vignetteTex.filterMode = FilterMode.Bilinear;
        Color32[] px = new Color32[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.30f, 1.30f, d));
                px[y * N + x] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(a * 255f));
            }
        _vignetteTex.SetPixels32(px);
        _vignetteTex.Apply(false, true);
        _vignetteSprite = Sprite.Create(_vignetteTex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);

        _vignette = MakeFullImage(cg.transform, "Vignette");
        _vignette.sprite = _vignetteSprite;
        _vignette.color = new Color(1f, 1f, 1f, 0f);

        _cover = MakeFullImage(cg.transform, "Cover");
        _cover.color = new Color(_coverColor.r, _coverColor.g, _coverColor.b, 0f);
    }

    private static Image MakeFullImage(Transform parent, string name)
    {
        GameObject g = new GameObject(name);
        g.transform.SetParent(parent, false);
        Image im = g.AddComponent<Image>();
        im.raycastTarget = false;
        RectTransform rt = im.rectTransform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        return im;
    }

    private void BuildVoices()
    {
        _voices = new AudioSource[4];
        for (int i = 0; i < _voices.Length; i++)
        {
            AudioSource a = gameObject.AddComponent<AudioSource>();
            a.playOnAwake = false;
            a.loop = false;
            a.spatialBlend = 0f;   // 2D：圍著她的聲音，不隨位置衰減
            a.pitch = 0.8f + 0.13f * i;
            _voices[i] = a;
        }
        _nextCall = PunchSeconds;
        _nextFlap = PunchSeconds;
    }

    // ───────────────── 每幀 ─────────────────

    private void Update()
    {
        _age += Time.unscaledDeltaTime;

        // 重生被看門狗強制收尾／被別的流程取消：自己收乾淨，不能留黑幕
        if (_age > 0.5f && !PlayerRespawnSystem.IsAnyRespawning) { Release(); return; }
        if (_age > MaxLifetime) { Release(); return; }
        if (_target == null || _cam == null) { FailSafe("目標或鏡頭不見了"); return; }

        try { Step(); }
        catch (System.Exception e) { FailSafe(e.GetType().Name + "：" + e.Message); }
    }

    private void Step()
    {
        float t = _age;
        float vortexStart = PunchSeconds;
        float turnStart = vortexStart + VortexSeconds;
        float diveStart = turnStart + TurnSeconds;

        float tVor = Mathf.Clamp01((t - vortexStart) / Mathf.Max(0.01f, VortexSeconds));
        float tTurn = Mathf.Clamp01((t - turnStart) / Mathf.Max(0.01f, TurnSeconds));
        float tDive = Mathf.Clamp01((t - diveStart) / Mathf.Max(0.01f, DiveSeconds));
        bool inDive = t >= diveStart;

        // ── 鏡頭視野係數 ──
        float f;
        if (t < vortexStart) f = Mathf.Lerp(1f, ZoomPunch, Smooth(t / Mathf.Max(0.01f, PunchSeconds)));
        else if (t < turnStart) f = Mathf.Lerp(ZoomPunch, ZoomVortex, Smooth(tVor));
        else if (!inDive) f = Mathf.Lerp(ZoomVortex, ZoomTurn, Smooth(tTurn));
        else f = Mathf.Lerp(ZoomTurn, ZoomDive, tDive * tDive);
        _zoomFactor = 1f - (1f - f) * MotionComfort.Scale;   // 動態強度為 0 就完全不推近

        // ── 暗角與覆蓋 ──
        float vig = Smooth((t - PunchSeconds * 0.5f) / (VortexSeconds + TurnSeconds));
        if (_vignette != null) _vignette.color = new Color(1f, 1f, 1f, vig * VignetteMax);
        float cov = inDive ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, tDive)) : 0f;
        if (_cover != null) _cover.color = new Color(_coverColor.r, _coverColor.g, _coverColor.b, cov);

        // ── 鳥 ──
        // 她在空中被打到還會往下掉，漩渦中心平順地跟著
        _center = Vector3.Lerp(_center, TargetCenter(), Mathf.Clamp01(Time.unscaledDeltaTime * 6f));

        float halfH = _cam.orthographicSize;
        float halfW = halfH * _cam.aspect;
        float k = halfH / 17f;   // 以荒原正常取景（OrthoSize 17）為基準的尺度
        Vector3 right = _cam.transform.right, up = _cam.transform.up, fwd = _cam.transform.forward;
        Quaternion camRot = _cam.transform.rotation;

        // 轉了多少：盤旋時越轉越快，蓄勢時很快慢下來
        float tv = Mathf.Clamp(t - vortexStart, 0f, VortexSeconds);
        float spin = SpinStart * tv + 0.5f * SpinAccel * tv * tv;
        if (t > turnStart)
        {
            float endSpeed = SpinStart + SpinAccel * VortexSeconds;
            spin += endSpeed * TurnSeconds * 0.5f * (1f - (1f - tTurn) * (1f - tTurn));
        }
        float tighten = Smooth(tVor);
        float flare = Smooth(tTurn * 1.4f);   // 蓄勢：圈子猛然張開

        for (int i = 0; i < _birds.Count; i++)
        {
            Bird b = _birds[i];
            if (b.holder == null || b.body == null) continue;

            // 圈上的位置：x＝左右，depth＝前後（正的＝在她前面、靠近鏡頭）
            float tLocal = t - vortexStart - b.enterDelay;
            float arrive = Smooth(tLocal / Mathf.Max(0.05f, EntryFly));
            float ringMul = b.ring == 0 ? 1.15f : (b.ring == 1 ? 1.45f : 0.9f);
            float ringY = b.ring == 0 ? -1.4f : (b.ring == 1 ? 1.0f : 3.6f);
            float r = RingRadius * k * ringMul * b.rF * Mathf.Lerp(1.45f, 0.82f, tighten) * Mathf.Lerp(1f, 1.55f, flare);
            r += (1f - arrive) * (halfW * 1.6f);   // 還沒到定位的從畫面外盤進來

            float th = b.a0 + spin * (b.ring == 1 ? 0.85f : 1f);
            float cs = Mathf.Cos(th), sn = Mathf.Sin(th);
            float x = r * cs;
            float depth = -r * sn;
            float tilt = -0.28f;   // 圈子斜一點：繞到前面的低、繞到背後的高，才看得出是立體的
            float y = ringY * k * Mathf.Lerp(1f, 1.35f, flare) + tilt * depth
                      + Mathf.Sin(t * 3.1f + b.phase) * 0.45f * k
                      + (1f - arrive) * halfH * 0.7f * (b.ring == 0 ? -1f : 1f);
            float near = Mathf.Clamp(-sn, -1f, 1f);
            Vector3 pos = _center + right * x + up * y - fwd * (near * 2.4f);
            float sc = b.baseScale * (1f + 0.34f * near) * Mathf.Clamp01(tLocal / 0.2f);   // 正交鏡頭沒有透視，用大小做遠近

            // 朝向：沿圓圈切線飛（會自然轉過側面、背面、正面），身體往圈內側傾
            Vector3 vel = right * (-sn) + up * (tilt * -cs) - fwd * (-cs);
            Vector3 bankUp = (up - right * (cs * 0.4f)).normalized;
            Quaternion rot = Quaternion.LookRotation(vel.normalized, bankUp);

            // 俯衝姿勢：頭朝鏡頭、身體仰起露出翅膀
            Quaternion face = Quaternion.LookRotation(-fwd, up) * Quaternion.Euler(-DivePitch, b.diveYaw, 0f);
            if (t > turnStart) rot = Quaternion.Slerp(rot, face, Smooth(tTurn * 1.25f));

            float squash = 1f;
            if (inDive)
            {
                float dk = Mathf.Clamp01((tDive - b.diveDelay) / Mathf.Max(0.05f, 1f - b.diveDelay));
                if (!b.diveCaptured)
                {
                    b.diveCaptured = true;
                    b.diveFrom = pos;
                    b.diveFromScale = Mathf.Max(0.01f, sc);
                }
                if (dk > 0f)
                {
                    float move = dk * dk * (3f - 2f * dk);
                    float grow = Mathf.Pow(dk, 2.2f);   // 越靠近放大得越快，才有「衝到臉上」的感覺
                    // 目標點用視口座標；畫面實際取景比 Update 看到的小（render 前才縮），先換算
                    Vector2 vp = new Vector2(0.5f, 0.5f) + (b.diveViewport - new Vector2(0.5f, 0.5f)) * _zoomFactor;
                    Vector3 end = _cam.ViewportToWorldPoint(new Vector3(vp.x, vp.y, _cam.nearClipPlane + 4f));
                    pos = Vector3.Lerp(b.diveFrom, end, move);
                    sc = Mathf.Exp(Mathf.Lerp(Mathf.Log(b.diveFromScale), Mathf.Log(Mathf.Max(0.02f, b.diveFinalScale)), grow));
                }
                else
                {
                    pos = b.diveFrom;   // 還沒輪到的先懸停面向鏡頭
                    sc = b.diveFromScale;
                }
                squash = Mathf.Min(1f, 4f / Mathf.Max(0.01f, sc * BirdUnitWidth));   // 前後厚度最多約 4 公尺，不會被近裁面切掉
            }

            b.holder.SetPositionAndRotation(pos, camRot);
            b.holder.localScale = new Vector3(sc, sc, sc * squash);
            b.body.localPosition = Vector3.zero;
            b.body.localRotation = Quaternion.Inverse(camRot) * rot;

            if (b.an != null)
            {
                float flap = inDive ? 2.6f : (t > turnStart ? 2.2f : Mathf.Lerp(1.2f, 2.0f, tighten));
                b.an.speed = flap * b.flapMul;
            }
        }

        UpdateSound(t, turnStart, diveStart);
        UpdateRumble(t, turnStart, diveStart);

        if (inDive && tDive >= 1f && !Covered)
        {
            Covered = true;
            if (_cover != null) _cover.color = new Color(_coverColor.r, _coverColor.g, _coverColor.b, 1f);
            Debug.Log("【鳥群吞沒】畫面已被蓋住，交回重生流程");
        }
    }

    private static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

    private Vector3 TargetCenter()
    {
        bool has = false;
        Bounds b = new Bounds(_target.position, Vector3.zero);
        foreach (Renderer r in _target.GetComponentsInChildren<Renderer>())
        {
            if (r == null || !r.enabled || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
        }
        return has ? b.center : _target.position;
    }

    // ───────────────── 聲音 ─────────────────

    private void UpdateSound(float t, float turnStart, float diveStart)
    {
        if (_voices == null) return;
        float vol = AudioManager.ScaleSfx(1f);
        bool hush = t >= turnStart && t < diveStart;   // 蓄勢那一拍：叫聲收住
        float density = Mathf.Clamp01((t - PunchSeconds) / Mathf.Max(0.01f, VortexSeconds));

        // 俯衝開始：一次齊叫
        if (t >= diveStart && !_diveBurstPlayed)
        {
            _diveBurstPlayed = true;
            if (_callClip != null)
                foreach (AudioSource a in _voices) a.PlayOneShot(_callClip, Mathf.Clamp01(CallVolume * vol));
        }

        if (_callClip != null && !hush && t >= _nextCall)
        {
            AudioSource v = _voices[_voiceIdx++ % _voices.Length];
            v.PlayOneShot(_callClip, Mathf.Clamp01(CallVolume * vol * Mathf.Lerp(0.45f, 1f, density)));
            _nextCall = t + Mathf.Lerp(0.45f, 0.12f, density) * Random.Range(0.8f, 1.25f);
        }
        if (_flapClip != null && t >= _nextFlap)
        {
            AudioSource v = _voices[_voiceIdx++ % _voices.Length];
            float loud = t >= diveStart ? 1f : (hush ? 0.35f : Mathf.Lerp(0.3f, 0.85f, density));
            v.PlayOneShot(_flapClip, Mathf.Clamp01(FlapVolume * vol * loud));
            _nextFlap = t + (hush ? 0.22f : Mathf.Lerp(0.34f, 0.09f, density)) * Random.Range(0.85f, 1.15f);
        }
    }

    // ───────────────── 手把震動 ─────────────────

    private void UpdateRumble(float t, float turnStart, float diveStart)
    {
        float k = Smooth((t - PunchSeconds) / Mathf.Max(0.01f, VortexSeconds));
        if (t >= diveStart) k = 1f;
        else if (t >= turnStart) k = 0.15f;   // 蓄勢時幾乎停住，俯衝才有衝擊
        float flutter = 0.75f + 0.25f * Mathf.Sin(t * 2f * Mathf.PI * 7f);
        PadRumble.SetContinuous(RumbleKey,
            Mathf.Lerp(RumbleLowStart, RumbleLowEnd, k) * flutter,
            Mathf.Lerp(RumbleHighStart, RumbleHighEnd, k) * flutter);
    }

    // ───────────────── 鏡頭縮放（render 前縮、render 後還原）─────────────────

    private void OnBeginCamera(ScriptableRenderContext ctx, Camera cam)
    {
        if (_zoomFactor >= 0.9999f) { CurrentZoomFactor = 1f; return; }
        if (cam == null || cam != _cam || !cam.orthographic) return;
        _camSaved = cam.orthographicSize;
        _camApplied = _camSaved * _zoomFactor;
        cam.orthographicSize = _camApplied;
        _camTouched = true;
        CurrentZoomFactor = _zoomFactor;
    }

    private void OnEndCamera(ScriptableRenderContext ctx, Camera cam)
    {
        if (_camTouched && cam == _cam) RestoreCamera();
    }

    private void RestoreCamera()
    {
        // 只有當它還是我們設的值才還原，避免蓋掉別人在這中間改的數字
        if (_camTouched && _cam != null && Mathf.Approximately(_cam.orthographicSize, _camApplied)) _cam.orthographicSize = _camSaved;
        _camTouched = false;
    }

    // ───────────────── 失敗與收尾 ─────────────────

    private void FailSafe(string why)
    {
        if (Failed) return;
        Failed = true;
        Debug.LogWarning("【鳥群吞沒】出錯，直接蓋黑交回重生流程：" + why);
        if (_cover != null) _cover.color = new Color(_coverColor.r, _coverColor.g, _coverColor.b, 1f);
        foreach (Bird b in _birds) if (b.holder != null) b.holder.gameObject.SetActive(false);
        Covered = true;
    }

    private void OnDestroy()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        RenderPipelineManager.endCameraRendering -= OnEndCamera;
        RestoreCamera();
        CurrentZoomFactor = 1f;
        PadRumble.ClearContinuous(RumbleKey);
        if (_duckApplied)
        {
            // 只有目前還是我們設的值才還原，別人（旁白、落地安靜）後來改的不動
            if (Mathf.Approximately(AudioManager.ExternalDuckTarget, Mathf.Min(_savedDuck, DuckLevel))) AudioManager.ExternalDuckTarget = _savedDuck;
            _duckApplied = false;
        }
        if (_vignetteSprite != null) Destroy(_vignetteSprite);
        if (_vignetteTex != null) Destroy(_vignetteTex);
        if (Current == this) Current = null;
    }
}
