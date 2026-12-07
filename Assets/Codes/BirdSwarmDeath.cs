using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// ★1207 荒原被鳥打死：鳥群吞沒（取代原本「掉出畫面」）。
///
///  演出（全部用不受暫停影響的時間）：
///   0.00～0.15 秒  命中那一拍：鏡頭往前頂一下
///   0.15～1.50 秒  包圍：十幾隻烏鴉從畫面四周飛進來繞著她盤旋，圈子越縮越小、越轉越快；
///                  鏡頭慢慢推近、畫面四周漸暗、叫聲與振翅越來越密、手把震動一路加強
///   1.50～2.35 秒  覆蓋：幾隻鳥撲向鏡頭、放大到蓋住整個畫面，同時畫面轉成深色（覆蓋本身就是轉場）
///   轉場全黑之後把控制權還給 PlayerRespawnSystem：它照原本的流程漸黑、清狀態、傳送、淡入，這裡不碰。
///
///  鳥跟遊戲內的一模一樣：用同一個 crow.FBX 與 birdAnimatorController（Resources/BirdSwarm/CrowSwarmVisual），
///  材質、大小、叫聲、振翅聲都從場景裡活著的鳥身上抄（IndividualBirdEnemy），抄不到才用預設。
///
///  為什麼不會跟別的系統打架：
///   ・鳥是純演出：沒有碰撞框、沒有任何 AI／IResettable 腳本，不會觸發 DeathZone、存檔點，也不會被重置機制碰到。
///   ・鏡頭推近沿用 EmotionFramingFX 的做法：只在「這台鏡頭要畫畫面的前一刻」縮小 orthographicSize、畫完立刻還原，
///     所有鏡頭腳本（追蹤、邊界、Cinemachine）看到的都是原本的數字。乘上 MotionComfort.Scale（動態強度）。
///   ・黑幕用自己的 Canvas（sortingOrder 998，比重生黑幕 999 低），重生黑幕到全黑之後呼叫 Release() 才收掉，沒有閃爍。
///   ・任何一種意外（重生被看門狗強制收尾、場景切換、出錯、超時 8 秒）都會自己收乾淨：鳥、黑幕、聲音壓低、手把震動全部還原。
///   ・找不到鳥的預製物、鏡頭不是正交、已經有一個在演，TryBegin 回傳 false，呼叫端照舊走「掉出畫面」。
///  關掉：BirdSwarmDeath.Enabled = false，或 PlayerRespawnSystem 的 birdDeathSwarm 取消打勾。
/// </summary>
public class BirdSwarmDeath : MonoBehaviour
{
    public static bool Enabled = true;

    // ── 時間軸（秒）──────────────────────────────
    public static float PunchSeconds = 0.25f;      // 命中那一拍
    public static float SurroundSeconds = 2.4f;    // 包圍（鳥分批飛來，慢慢圍緊）
    public static float CoverSeconds = 1.2f;       // 覆蓋
    public static float EntrySpread = 1.1f;        // 鳥進場的先後差（秒）：第一隻最早、最後一隻最晚，才有「陸續飛來、慢慢圍上」的感覺

    // ── 鳥群 ─────────────────────────────────────
    public static int BirdCount = 16;              // 盤旋的鳥數（含撲向鏡頭的）
    public static int CoverBirdCount = 6;          // 其中幾隻會撲向鏡頭
    public static float DefaultBirdScale = 21f;    // 找不到場景裡的鳥時用（荒原的烏鴉縮放中位數約 21）
    public static float BirdUnitWidth = 0.19f;     // 預製物在 scale=1 時鳥大約多寬（世界單位，實測側面約 0.19），算「撲向鏡頭要放多大」用

    // ── 鏡頭與畫面 ───────────────────────────────
    public static float ZoomPunch = 0.94f;         // 命中那一拍視野縮到幾倍
    public static float ZoomSurround = 0.80f;      // 包圍結束時
    public static float ZoomCover = 0.70f;         // 覆蓋結束時
    public static float VignetteMax = 0.88f;       // 四周暗角最暗的不透明度

    // ── 手把震動（持續）────────────────────────────
    public static float RumbleLowStart = 0.10f, RumbleLowEnd = 0.60f;
    public static float RumbleHighStart = 0.05f, RumbleHighEnd = 0.50f;
    private const string RumbleKey = "birdSwarm";

    // ── 聲音 ─────────────────────────────────────
    public static float DuckLevel = 0.40f;         // 演出期間其他聲音壓到幾倍
    public static float CallVolume = 0.9f;
    public static float FlapVolume = 0.8f;

    private const float MaxLifetime = 8f;          // 保險：不管發生什麼，這麼久之後自己收掉

    public static BirdSwarmDeath Current { get; private set; }

    /// <summary>畫面已經完全被蓋住（可以接著漸黑重生了）。</summary>
    public bool Covered { get; private set; }
    /// <summary>演出中途出錯：已經直接蓋黑，呼叫端照常往下走就好。</summary>
    public bool Failed { get; private set; }
    /// <summary>目前套用的視野係數（驗收／除錯用，1＝沒縮）。</summary>
    public static float CurrentZoomFactor = 1f;

    private class Bird
    {
        public Transform t;
        public Animator an;
        public float a0;        // 起始角度
        public float dir;       // 轉向 ±1
        public float rF;        // 半徑倍率
        public float zPhase;    // 前後景的相位
        public float enterDelay;   // 這隻鳥晚多久才進場（秒）
        public float flapMul;   // 振翅速度個體差
        public float baseScale;
        public bool cover;      // 會撲向鏡頭
        public float coverDelay;   // 0～0.3：撲出去的先後
        public Vector2 coverViewport;   // 撲到畫面的哪裡（視口座標 0～1）
        public float coverFinalScale;
        public Vector3 coverFrom;
        public float coverFromScale;
        public bool coverCaptured;
        public Vector3 prevPos;
        public int faceSign;
    }

    private readonly List<Bird> _birds = new List<Bird>();
    private Transform _target;
    private Camera _cam;
    private Color _coverColor = Color.black;

    private Canvas _canvas;
    private Image _vignette;
    private Image _cover;
    private Texture2D _vignetteTex;
    private Sprite _vignetteSprite;

    private AudioSource[] _voices;
    private int _voiceIdx;
    private AudioClip _callClip, _flapClip;
    private float _nextCall, _nextFlap;

    private float _age;
    private bool _released;
    private float _savedDuck = 1f;
    private bool _duckApplied;

    // 鏡頭縮放（render 前縮、render 後還原）
    private float _zoomFactor = 1f;
    private float _camSaved, _camApplied;
    private bool _camTouched;

    private float _totalSeconds => PunchSeconds + SurroundSeconds + CoverSeconds;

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
        //   外觀：預製物用的就是 crow.FBX 的預設材質（URP Lit、灰 0.5），跟場景裡鳥身上的一模一樣，所以不抄材質
        //   （注意：IndividualBirdEnemy 底下 GetComponentInChildren<Renderer> 會先抓到「敵意眼睛」的 Sprite 材質，抄了鳥會變成白色剪影）。
        //   大小：取場景裡有身體的鳥（SkinnedMeshRenderer）縮放的中位數，實測約 21。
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

        Vector3 center = TargetCenter();
        float halfH = cam.orthographicSize;
        float halfW = halfH * cam.aspect;

        int n = Mathf.Max(4, BirdCount);
        int coverN = Mathf.Clamp(CoverBirdCount, 1, n);
        for (int i = 0; i < n; i++)
        {
            GameObject g = Instantiate(prefab, transform);
            g.name = "SwarmCrow_" + i;
            Bird b = new Bird();
            b.t = g.transform;
            b.an = g.GetComponent<Animator>();
            b.a0 = (i / (float)n) * Mathf.PI * 2f + Random.Range(-0.25f, 0.25f);
            b.dir = (i % 2 == 0) ? 1f : -1f;
            b.rF = Random.Range(0.75f, 1.25f);
            b.zPhase = Random.Range(0f, Mathf.PI * 2f);
            // 撲鏡頭的那幾隻不要最晚進場（不然覆蓋時它們還在畫面外），其餘平均分散在 0～EntrySpread 秒
            b.enterDelay = b.cover ? Random.Range(0f, EntrySpread * 0.4f) : Random.Range(0f, EntrySpread);
            b.flapMul = Random.Range(0.9f, 1.3f);
            b.baseScale = scale * Random.Range(0.9f, 1.15f);
            b.cover = i >= n - coverN;   // 最後幾隻負責撲鏡頭
            b.coverDelay = Random.Range(0f, 0.3f);
            b.coverViewport = new Vector2(Random.Range(0.25f, 0.75f), Random.Range(0.3f, 0.7f));
            b.coverFinalScale = (halfW * 2f * Random.Range(0.8f, 1.5f)) / Mathf.Max(0.01f, BirdUnitWidth);
            b.faceSign = 0;
            b.t.localScale = Vector3.zero;   // 先縮成 0，進場時再放大，避免在畫面中間突然冒出來
            if (b.an != null)
            {
                b.an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                AnimStateResolver.SetFlying(b.an, true);
                AnimStateResolver.PlaySafe(b.an, "flying", Random.value);
                b.an.speed = 1.2f * b.flapMul;
            }
            b.prevPos = center;
            _birds.Add(b);
        }

        BuildOverlay();
        BuildVoices();

        _savedDuck = AudioManager.ExternalDuckTarget;
        AudioManager.ExternalDuckTarget = Mathf.Min(_savedDuck, DuckLevel);
        _duckApplied = true;

        RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        RenderPipelineManager.endCameraRendering += OnEndCamera;
        Debug.Log($"【鳥群吞沒】開始：{n} 隻（{coverN} 隻撲鏡頭），鳥大小 {scale:F1}，共約 {_totalSeconds:F2} 秒");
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
        _voices = new AudioSource[3];
        for (int i = 0; i < _voices.Length; i++)
        {
            AudioSource a = gameObject.AddComponent<AudioSource>();
            a.playOnAwake = false;
            a.loop = false;
            a.spatialBlend = 0f;   // 2D：圍著她的聲音，不隨位置衰減
            a.pitch = 0.85f + 0.15f * i;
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
        float tSur = Mathf.Clamp01((t - PunchSeconds) / Mathf.Max(0.01f, SurroundSeconds));
        float tCov = Mathf.Clamp01((t - PunchSeconds - SurroundSeconds) / Mathf.Max(0.01f, CoverSeconds));
        bool inCover = t >= PunchSeconds + SurroundSeconds;

        // ── 鏡頭視野係數 ──
        float punchK = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / Mathf.Max(0.01f, PunchSeconds)));
        float f;
        if (t < PunchSeconds) f = Mathf.Lerp(1f, ZoomPunch, punchK);
        else if (!inCover) f = Mathf.Lerp(ZoomPunch, ZoomSurround, Smooth(tSur));
        else f = Mathf.Lerp(ZoomSurround, ZoomCover, Smooth(tCov));
        _zoomFactor = 1f - (1f - f) * MotionComfort.Scale;   // 動態強度為 0 就完全不推近

        // ── 暗角與覆蓋 ──
        float vig = Mathf.Clamp01(Smooth(Mathf.Clamp01((t - PunchSeconds * 0.5f) / (PunchSeconds + SurroundSeconds + CoverSeconds * 0.4f))));
        if (_vignette != null) _vignette.color = new Color(1f, 1f, 1f, vig * VignetteMax);
        float cov = inCover ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, tCov)) : 0f;
        if (_cover != null) _cover.color = new Color(_coverColor.r, _coverColor.g, _coverColor.b, cov);

        // ── 鳥 ──
        Vector3 center = TargetCenter();
        float halfH = _cam.orthographicSize;
        float halfW = halfH * _cam.aspect;
        float k = halfH / 17f;   // 以荒原正常取景（OrthoSize 17）為基準的尺度
        Vector3 camPos = _cam.transform.position;
        float dxOff = Mathf.Abs(center.x - camPos.x), dyOff = Mathf.Abs(center.y - camPos.y);
        float xr0 = (halfW + dxOff) * 1.55f + 3f, yr0 = (halfH + dyOff) * 1.55f + 3f;
        float xr1 = 4.6f * k, yr1 = 2.8f * k;   // 鳥約 3～4 單位寬，跟她差不多大：圈縮到這裡就會把她圍住、互相疊在一起
        float tt = Mathf.Max(0f, t - PunchSeconds);
        float spin = 1.3f * tt + 0.5f * 1.5f * tt * tt;   // 越轉越快（加速度放小一點，配合拉長的節奏）
        float flap = 1.2f + 1.4f * Smooth(Mathf.Clamp01(tt / (SurroundSeconds + CoverSeconds)));
        float sink = inCover ? Smooth(tCov) : 0f;
        Vector3 camRight = _cam.transform.right, camUp = _cam.transform.up;
        float camZ = camPos.z;

        float dt = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
        for (int i = 0; i < _birds.Count; i++)
        {
            Bird b = _birds[i];
            if (b.t == null) continue;

            // 每隻鳥各自的進場進度：晚進場的鳥從畫面外慢慢飛進來，所以是「陸續被圍上」而不是一次到位
            float entry = Mathf.Clamp(b.enterDelay, 0f, SurroundSeconds * 0.6f);
            float tLocal = t - PunchSeconds - entry;
            float e = Smooth(Mathf.Clamp01(tLocal / Mathf.Max(0.05f, SurroundSeconds - entry)));
            float shrink = Mathf.Lerp(1f, 0.55f, sink);   // 覆蓋期間，沒撲鏡頭的鳥再縮圈
            float xr = Mathf.Lerp(xr0, xr1, e) * b.rF * shrink;
            float yr = Mathf.Lerp(yr0, yr1, e) * b.rF * shrink;
            float th = b.a0 + b.dir * spin;
            float bob = Mathf.Sin(th * 1.7f + b.zPhase) * 0.4f * k;
            Vector3 pos = new Vector3(center.x + xr * Mathf.Cos(th), center.y + yr * Mathf.Sin(th) + bob, center.z + 2.4f * Mathf.Sin(th + b.zPhase));
            float sc = b.baseScale * Mathf.Lerp(0.001f, 1f, Mathf.Clamp01(tLocal / 0.25f)) * Mathf.Lerp(1f, 1.25f, e);   // 進場放大、越靠近越大

            if (b.cover && inCover)
            {
                if (!b.coverCaptured)
                {
                    b.coverCaptured = true;
                    b.coverFrom = pos;
                    b.coverFromScale = sc;
                }
                float ck = Smooth(Mathf.Clamp01((tCov - b.coverDelay) / Mathf.Max(0.05f, 1f - b.coverDelay)));
                Vector3 vp = _cam.ViewportToWorldPoint(new Vector3(b.coverViewport.x, b.coverViewport.y, 3f));   // 鏡頭前方 3 公尺
                Vector3 camFront = new Vector3(vp.x, vp.y, camZ + 3f);
                pos = Vector3.Lerp(b.coverFrom, camFront, ck);
                sc = Mathf.Exp(Mathf.Lerp(Mathf.Log(Mathf.Max(0.01f, b.coverFromScale)), Mathf.Log(Mathf.Max(0.02f, b.coverFinalScale)), ck));
            }

            // 朝向：沿飛行方向，只左右翻面（不經過正面，避免變薄片；跟 IndividualBirdEnemy 同一套）
            Vector3 vel = (pos - b.prevPos) / dt;
            b.prevPos = pos;
            if (vel.sqrMagnitude > 0.0001f && sc > 0.05f)
            {
                float x = Vector3.Dot(vel.normalized, camRight);
                float y = Vector3.Dot(vel.normalized, camUp);
                int sgn = Mathf.Abs(x) < 0.08f ? b.faceSign : (x >= 0f ? 1 : -1);
                if (sgn == 0) sgn = 1;
                Vector3 side = camRight * (sgn * Mathf.Max(Mathf.Abs(x), 0.35f)) + camUp * y;
                Quaternion target = Quaternion.LookRotation(side.normalized, Vector3.up);
                b.t.rotation = (sgn != b.faceSign) ? target : Quaternion.Slerp(b.t.rotation, target, Mathf.Clamp01(dt * 14f));
                b.faceSign = sgn;
            }

            b.t.position = pos;
            b.t.localScale = Vector3.one * sc;
            if (b.an != null) b.an.speed = flap * b.flapMul;
        }

        UpdateSound(t, tSur, inCover);
        UpdateRumble(t);

        if (inCover && tCov >= 1f && !Covered)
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

    private void UpdateSound(float t, float tSur, bool inCover)
    {
        if (_voices == null) return;
        float vol = AudioManager.ScaleSfx(1f);

        // 叫聲：越來越密
        if (_callClip != null && t >= _nextCall)
        {
            float density = Mathf.Clamp01((t - PunchSeconds) / (SurroundSeconds + CoverSeconds));
            AudioSource v = _voices[_voiceIdx++ % _voices.Length];
            v.PlayOneShot(_callClip, Mathf.Clamp01(CallVolume * vol * Mathf.Lerp(0.5f, 1f, density)));
            _nextCall = t + Mathf.Lerp(0.34f, 0.10f, density) * Random.Range(0.8f, 1.25f);
        }
        // 振翅：越來越密、越來越響；覆蓋時連續大聲
        if (_flapClip != null && t >= _nextFlap)
        {
            float density = Mathf.Clamp01((t - PunchSeconds) / (SurroundSeconds + CoverSeconds));
            AudioSource v = _voices[_voiceIdx++ % _voices.Length];
            float loud = inCover ? 1f : Mathf.Lerp(0.35f, 0.85f, density);
            v.PlayOneShot(_flapClip, Mathf.Clamp01(FlapVolume * vol * loud));
            _nextFlap = t + Mathf.Lerp(0.30f, 0.09f, density) * Random.Range(0.85f, 1.15f);
        }
    }

    // ───────────────── 手把震動 ─────────────────

    private void UpdateRumble(float t)
    {
        float k = Smooth(Mathf.Clamp01((t - PunchSeconds) / (SurroundSeconds + CoverSeconds)));
        float flutter = 0.75f + 0.25f * Mathf.Sin(t * 2f * Mathf.PI * 7f);   // 翅膀拍動的顫動
        float lo = Mathf.Lerp(RumbleLowStart, RumbleLowEnd, k) * flutter;
        float hi = Mathf.Lerp(RumbleHighStart, RumbleHighEnd, k) * flutter;
        PadRumble.SetContinuous(RumbleKey, lo, hi);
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
        foreach (Bird b in _birds) if (b.t != null) b.t.gameObject.SetActive(false);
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
