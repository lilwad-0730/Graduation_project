using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// ★1207 荒原被鳥打死：鳥群吞沒（取代原本「掉出畫面」）。
///
///  ★1207c 編排（全部用不受暫停影響的時間，約 5.4 秒）：
///   命中  0.25 秒  鏡頭往前頂一下，炸開一團黑羽毛
///   包圍  3.40 秒  烏鴉越來越多（一開始幾隻，後面成群湧入），在她上下左右各種角度的軌道上繞，
///                  最後結成一顆黑色的鳥繭把她包住；中途幾隻大鳥貼著鏡頭呼嘯掠過
///   靜止  0.50 秒  鳥繭慢下來、牠們一起轉頭看向鏡頭，叫聲突然收住
///   吞沒  1.25 秒  「另一批」鳥從畫面外四面八方正面撲向鏡頭，一波比一波大，蓋滿畫面轉成深色。
///                  包圍她的那批一直留在原地，不會自己飛走（才不露餡）
///   轉場全黑之後把控制權還給 PlayerRespawnSystem：它照原本的流程漸黑、清狀態、傳送、淡入，這裡不碰。
///
///  ★ 這些鳥全部是臨時生出來的「純外觀」：用同一個 crow.FBX 與 birdAnimatorController
///    （Resources/BirdSwarm/CrowSwarmVisual），沒有 IndividualBirdEnemy、沒有碰撞框、沒有剛體、沒有 IResettable。
///    場景裡原本的鳥只被「讀」一下大小和叫聲，位置、狀態、攻擊排程一律不寫；
///    牠們照舊在重生黑幕時由 ResetToInitialState／BirdAttackScheduler 自己重置。演完整批銷毀。
///
///  為什麼不會跟別的系統打架：
///   ・鏡頭推近沿用 EmotionFramingFX 的做法：只在「這台鏡頭要畫畫面的前一刻」縮小 orthographicSize、畫完立刻還原，
///     所有鏡頭腳本（追蹤、邊界、Cinemachine）看到的都是原本的數字。乘上 MotionComfort.Scale（動態強度）。
///   ・黑幕用自己的 Canvas（sortingOrder 998，比重生黑幕 999 低），重生黑幕到全黑之後呼叫 Release() 才收掉，沒有閃爍。
///   ・任何一種意外（重生被看門狗強制收尾、場景切換、出錯、超時）都會自己收乾淨：鳥、羽毛、黑幕、聲音壓低、手把震動全部還原。
///   ・找不到鳥的預製物、鏡頭不是正交、已經有一個在演，TryBegin 回傳 false，呼叫端照舊走「掉出畫面」。
///  關掉：BirdSwarmDeath.Enabled = false，或 PlayerRespawnSystem 的 birdDeathSwarm 取消打勾。
/// </summary>
public class BirdSwarmDeath : MonoBehaviour
{
    public static bool Enabled = true;

    // ── 時間軸（秒）──────────────────────────────
    public static float PunchSeconds = 0.25f;
    public static float VortexSeconds = 3.4f;      // 包圍
    public static float TurnSeconds = 0.5f;        // 靜止
    public static float DiveSeconds = 1.25f;       // 吞沒
    public static float EntrySpan = 2.6f;          // 包圍的鳥在這段時間內陸續進場（越後面越密）
    public static float EntryFly = 0.9f;           // 每隻從畫面外飛到定位花多久

    // ── 鳥群 ─────────────────────────────────────
    public static int RingBirdCount = 66;          // 包圍她的
    public static int CoverBirdCount = 34;         // 撲鏡頭的（另一批）
    public static int GiantBirdCount = 8;          // 撲鏡頭裡最後蓋滿畫面的
    public static int FlybyBirdCount = 4;          // 中途貼鏡頭掠過的
    public static float WebGLCountScale = 0.6f;    // 網頁版鳥數打折（瀏覽器算骨架動畫比較吃力）
    public static float DefaultBirdScale = 21f;
    public static float BirdUnitWidth = 0.19f;     // 預製物在 scale=1 時鳥大約多大（世界單位）
    public static float RingRadius = 7.0f;         // 鳥繭的半徑（鏡頭 OrthoSize 17 為基準）
    public static float SpinStart = 1.9f;
    public static float SpinAccel = 0.85f;
    public static float DivePitch = 28f;           // 撲鏡頭時鳥身仰起幾度（露出翅膀與腹部）

    // ── 羽毛 ─────────────────────────────────────
    public static int FeatherBurst = 26;           // 命中那一下
    public static float FeatherRate = 22f;         // 包圍期間每秒掉幾根
    public static int FeatherMax = 110;

    // ── 鏡頭與畫面 ───────────────────────────────
    public static float ZoomPunch = 0.94f;
    public static float ZoomVortex = 0.62f;
    public static float ZoomTurn = 0.57f;
    public static float ZoomDive = 0.54f;
    public static float VignetteMax = 0.88f;
    public static float CocoonLift = 1.4f;         // 鳥繭中心比她高一點（她貼著地面，下面沒那麼多畫面）
    public static float DarkenTo = 0.16f;          // 貼近鏡頭的鳥壓到多暗（1＝原色）：黑剪影比較有壓迫感，也看不出模型的稜角

    // ── 手把震動（持續）────────────────────────────
    public static float RumbleLowStart = 0.10f, RumbleLowEnd = 0.60f;
    public static float RumbleHighStart = 0.05f, RumbleHighEnd = 0.50f;
    private const string RumbleKey = "birdSwarm";

    // ── 聲音 ─────────────────────────────────────
    public static float DuckLevel = 0.40f;
    public static float CallVolume = 0.9f;
    public static float FlapVolume = 0.8f;

    private const float MaxLifetime = 10f;
    private const int SpawnPerFrame = 5;           // 分幾幀生出來，死掉那一刻才不會頓一下

    public static BirdSwarmDeath Current { get; private set; }

    /// <summary>畫面已經完全被蓋住（可以接著漸黑重生了）。</summary>
    public bool Covered { get; private set; }
    /// <summary>演出中途出錯：已經直接蓋黑，呼叫端照常往下走就好。</summary>
    public bool Failed { get; private set; }
    /// <summary>目前套用的視野係數（驗收／除錯用，1＝沒縮）。</summary>
    public static float CurrentZoomFactor = 1f;

    public static float TotalSeconds { get { return PunchSeconds + VortexSeconds + TurnSeconds + DiveSeconds; } }

    private enum Role { Ring, Cover, Flyby }

    private class Bird
    {
        public Role role;
        public Transform holder;   // 永遠對齊鏡頭：大小放在這層，貼近鏡頭時只壓扁前後那一軸，避免被近裁面切掉
        public Transform body;     // 烏鴉本體，只管朝向
        public Animator an;
        public float flapMul;
        public float baseScale;
        // 包圍
        public Quaternion orbit;   // 軌道平面
        public float a0, rF, spinMul, enterDelay, phase;
        // 撲鏡頭／掠過
        public float delay;        // Cover：吞沒段的出發比例（0～1）；Flyby：出發秒數
        public Vector2 from, to;   // 視口座標
        public float fromScale, toScale;
        public float yaw, pitch, roll;
        public Renderer[] skins;
    }

    private class Feather
    {
        public Transform t;
        public SpriteRenderer sr;
        public Vector3 vel;
        public float spin, sway, age, life;
    }

    private readonly List<Bird> _plan = new List<Bird>();     // 還沒生出來的
    private readonly List<Bird> _birds = new List<Bird>();    // 已經生出來的
    private readonly List<Feather> _feathers = new List<Feather>();
    private int _planNext;

    private GameObject _prefab;
    private Transform _target;
    private Camera _cam;
    private Color _coverColor = Color.black;
    private Vector3 _center;
    private float _featherDebt;
    private Texture2D _featherTex;
    private Sprite _featherSprite;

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
    private Vector3 _pan;                      // 畫的那一刻鏡頭往她偏多少
    private Vector3 _camPosSaved, _camPosApplied;
    private MaterialPropertyBlock _mpb;        // 只改演出鳥自己的顏色，不動共用材質（場景的鳥不受影響）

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
        _prefab = prefab;
        _target = target;
        _cam = cam;
        _coverColor = new Color(coverColor.r, coverColor.g, coverColor.b, 1f);
        Current = this;

        // 場景裡的鳥只「讀」大小、叫聲、振翅聲，什麼都不寫。
        //   外觀不抄：預製物用的就是 crow.FBX 的預設材質
        //   （IndividualBirdEnemy 底下 GetComponentInChildren<Renderer> 會先抓到「敵意眼睛」的 Sprite 材質，抄了鳥會變白色剪影）。
        float scale = DefaultBirdScale;
        IndividualBirdEnemy[] all = FindObjectsByType<IndividualBirdEnemy>(FindObjectsInactive.Include);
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

        _center = TargetCenter() + cam.transform.up * (CocoonLift * cam.orthographicSize / 17f);
        _mpb = new MaterialPropertyBlock();
        PlanBirds(scale);
        BuildFeatherSprite();
        BuildOverlay();
        BuildVoices();
        SpawnFeathers(FeatherBurst, true);

        _savedDuck = AudioManager.ExternalDuckTarget;
        AudioManager.ExternalDuckTarget = Mathf.Min(_savedDuck, DuckLevel);
        _duckApplied = true;

        RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        RenderPipelineManager.endCameraRendering += OnEndCamera;
        Debug.Log($"【鳥群吞沒】開始：共 {_plan.Count} 隻臨時演出鳥，鳥大小 {scale:F1}，約 {TotalSeconds:F2} 秒");
        return true;
    }

    /// <summary>先排好每一隻的角色與路線，實際的物件之後分批生。</summary>
    private void PlanBirds(float scale)
    {
        float countScale = Application.platform == RuntimePlatform.WebGLPlayer ? WebGLCountScale : 1f;
        int ringN = Mathf.Max(8, Mathf.RoundToInt(RingBirdCount * countScale));
        int coverN = Mathf.Max(6, Mathf.RoundToInt(CoverBirdCount * countScale));
        int giantN = Mathf.Clamp(GiantBirdCount, 1, coverN);
        float halfW = _cam.orthographicSize * _cam.aspect;

        // 中途掠過鏡頭的大鳥（先生，才來得及出場）
        for (int i = 0; i < FlybyBirdCount; i++)
        {
            Bird b = NewBird(Role.Flyby, scale);
            bool leftToRight = i % 2 == 0;
            float y = i % 2 == 0 ? Random.Range(0.62f, 0.85f) : Random.Range(0.15f, 0.38f);
            b.from = new Vector2(leftToRight ? -0.3f : 1.3f, y);
            b.to = new Vector2(leftToRight ? 1.3f : -0.3f, y + Random.Range(-0.18f, 0.18f));
            b.delay = PunchSeconds + 1.1f + i * 0.62f;
            b.fromScale = b.toScale = b.baseScale * Random.Range(3.6f, 5.2f);
            _plan.Add(b);
        }

        // 包圍她的：時間越後面進場越密（越來越多）
        for (int i = 0; i < ringN; i++)
        {
            Bird b = NewBird(Role.Ring, scale);
            b.enterDelay = EntrySpan * Mathf.Sqrt(i / (float)ringN);
            // 軌道平面：一部分接近水平、一部分斜的、一部分幾乎直立 → 上下左右都有鳥經過
            int kind = i % 3;
            float roll = kind == 0 ? Random.Range(-20f, 20f)
                       : kind == 1 ? Random.Range(30f, 60f) * (i % 2 == 0 ? 1f : -1f)
                       : Random.Range(70f, 90f) * (i % 2 == 0 ? 1f : -1f);
            b.orbit = Quaternion.Euler(Random.Range(-28f, 28f), 0f, roll);
            b.a0 = Random.Range(0f, Mathf.PI * 2f);
            b.rF = Random.Range(0.45f, 1.3f);   // 有內層有外層，才像一團而不是一圈
            b.spinMul = Random.Range(0.8f, 1.2f);
            b.phase = Random.Range(0f, Mathf.PI * 2f);
            b.baseScale *= Random.Range(0.85f, 1.1f);
            b.yaw = Random.Range(-35f, 35f);
            _plan.Add(b);
        }

        // 撲鏡頭的另一批：全部從畫面外進來
        for (int i = 0; i < coverN; i++)
        {
            Bird b = NewBird(Role.Cover, scale);
            float ang = i * 2.399963f + Random.Range(-0.2f, 0.2f);   // 黃金角：方向平均分散
            Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            b.from = new Vector2(0.5f, 0.5f) + dir * Random.Range(0.85f, 1.05f);
            // 每隻姿勢都不一樣（俯仰、側傾、偏頭），不然像同一張圖蓋很多次
            b.yaw = -dir.x * 30f + Random.Range(-22f, 22f);
            b.pitch = DivePitch + Random.Range(-18f, 34f);
            b.roll = dir.x * 25f + Random.Range(-38f, 38f);
            bool giant = i >= coverN - giantN;
            if (giant)
            {
                // 最後一波：排成 4×2 的落點，保證整個畫面都蓋得到
                int g = i - (coverN - giantN);
                b.delay = 0.34f + 0.18f * (g / (float)Mathf.Max(1, giantN - 1));
                b.to = new Vector2(0.14f + 0.24f * (g % 4), (g / 4) % 2 == 0 ? 0.3f : 0.72f);
                b.fromScale = b.baseScale * 3f;
                b.toScale = (halfW * 2f * Random.Range(0.75f, 1.1f)) / Mathf.Max(0.01f, BirdUnitWidth);
            }
            else
            {
                b.delay = 0.42f * (i / (float)Mathf.Max(1, coverN - giantN));
                b.to = new Vector2(Random.Range(0.08f, 0.92f), Random.Range(0.08f, 0.92f));
                b.fromScale = b.baseScale * 1.6f;
                b.toScale = b.baseScale * Random.Range(5f, 9f);
            }
            _plan.Add(b);
        }
    }

    private static Bird NewBird(Role role, float scale)
    {
        Bird b = new Bird();
        b.role = role;
        b.baseScale = scale;
        b.flapMul = Random.Range(0.85f, 1.3f);
        return b;
    }

    private void SpawnPending()
    {
        // 順序是：掠過 → 包圍（照進場先後）→ 撲鏡頭。包圍的鳥輪到牠進場才生；撲鏡頭的提早慢慢備好。
        int made = 0;
        while (_planNext < _plan.Count && made < SpawnPerFrame)
        {
            Bird b = _plan[_planNext];
            if (b.role == Role.Ring && _age - PunchSeconds < b.enterDelay) break;
            Spawn(b, _planNext);
            _planNext++;
            made++;
        }
    }

    private void Spawn(Bird b, int index)
    {
        GameObject h = new GameObject("SwarmCrow_" + index);
        h.transform.SetParent(transform, false);
        b.holder = h.transform;
        b.holder.localScale = Vector3.zero;

        GameObject g = Instantiate(_prefab, b.holder);
        b.body = g.transform;
        b.body.localPosition = Vector3.zero;
        b.body.localScale = Vector3.one;
        b.an = g.GetComponent<Animator>();
        if (b.an != null)
        {
            b.an.applyRootMotion = false;
            b.an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            AnimStateResolver.SetFlying(b.an, true);
            AnimStateResolver.PlaySafe(b.an, "flying", Random.value);
            b.an.speed = 1.2f * b.flapMul;
        }
        foreach (SkinnedMeshRenderer smr in g.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            smr.shadowCastingMode = ShadowCastingMode.Off;
            if (b.role != Role.Ring) smr.updateWhenOffscreen = true;
        }
        b.skins = g.GetComponentsInChildren<Renderer>(true);
        _birds.Add(b);
    }

    // ───────────────── 羽毛 ─────────────────

    private void BuildFeatherSprite()
    {
        const int W = 24, H = 72;
        _featherTex = new Texture2D(W, H, TextureFormat.RGBA32, false);
        _featherTex.wrapMode = TextureWrapMode.Clamp;
        Color32[] px = new Color32[W * H];
        for (int y = 0; y < H; y++)
        {
            float v = y / (float)(H - 1);
            float half = Mathf.Sin(Mathf.Pow(v, 0.8f) * Mathf.PI) * 0.8f;   // 兩頭尖
            for (int x = 0; x < W; x++)
            {
                float u = (x + 0.5f) / W * 2f - 1f - (v - 0.5f) * (v - 0.5f) * 0.8f;   // 稍微彎
                float a = Mathf.Clamp01((half - Mathf.Abs(u)) * 5f);
                if (Mathf.Abs(u) < 0.07f && v < 0.85f) a = Mathf.Max(a, 0.9f);          // 羽軸
                px[y * W + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }
        _featherTex.SetPixels32(px);
        _featherTex.Apply(false, true);
        _featherSprite = Sprite.Create(_featherTex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 36f);
    }

    private void SpawnFeathers(int count, bool burst)
    {
        for (int i = 0; i < count && _feathers.Count < FeatherMax; i++)
        {
            GameObject g = new GameObject("Feather");
            g.transform.SetParent(transform, false);
            Feather f = new Feather();
            f.t = g.transform;
            f.sr = g.AddComponent<SpriteRenderer>();
            f.sr.sprite = _featherSprite;
            f.sr.sortingOrder = 500;
            float shade = Random.Range(0.05f, 0.16f);
            f.sr.color = new Color(shade, shade, shade * 1.15f, 0.95f);
            Vector2 d = Random.insideUnitCircle;
            f.t.position = _center + new Vector3(d.x * (burst ? 1.2f : 9f), d.y * (burst ? 1.2f : 6f), -3f - Random.value);
            f.t.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            float size = Random.Range(0.3f, 0.7f);
            f.t.localScale = new Vector3(size * 0.7f, size, 1f);   // 細一點才像羽毛、不像樹葉
            f.vel = burst ? new Vector3(d.x, d.y + 0.35f, 0f) * Random.Range(8f, 18f)
                          : new Vector3(Random.Range(-2f, 2f), Random.Range(-1.5f, 0.8f), 0f);
            f.spin = Random.Range(-180f, 180f);
            f.sway = Random.Range(0f, Mathf.PI * 2f);
            f.life = Random.Range(1.8f, 3.6f);
            _feathers.Add(f);
        }
    }

    private void UpdateFeathers(float dt)
    {
        for (int i = _feathers.Count - 1; i >= 0; i--)
        {
            Feather f = _feathers[i];
            f.age += dt;
            if (f.age >= f.life || f.t == null)
            {
                if (f.t != null) Destroy(f.t.gameObject);
                _feathers.RemoveAt(i);
                continue;
            }
            f.vel *= Mathf.Exp(-2.4f * dt);          // 空氣阻力：炸開後很快慢下來
            f.vel.y -= 3.2f * dt;                    // 慢慢往下飄
            f.t.position += (f.vel + new Vector3(Mathf.Sin(f.age * 4f + f.sway) * 1.6f, 0f, 0f)) * dt;
            f.t.Rotate(0f, 0f, f.spin * dt);
            Color c = f.sr.color;
            c.a = 0.95f * Mathf.Clamp01((f.life - f.age) / 0.5f);
            f.sr.color = c;
        }
    }

    // ───────────────── 畫面與聲音準備 ─────────────────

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
            a.spatialBlend = 0f;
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
        float dt = Time.unscaledDeltaTime;
        float vortexStart = PunchSeconds;
        float turnStart = vortexStart + VortexSeconds;
        float diveStart = turnStart + TurnSeconds;

        float tVor = Mathf.Clamp01((t - vortexStart) / Mathf.Max(0.01f, VortexSeconds));
        float tTurn = Mathf.Clamp01((t - turnStart) / Mathf.Max(0.01f, TurnSeconds));
        float tDive = Mathf.Clamp01((t - diveStart) / Mathf.Max(0.01f, DiveSeconds));
        bool inDive = t >= diveStart;

        // ── 鏡頭視野係數 ──
        float zf;
        if (t < vortexStart) zf = Mathf.Lerp(1f, ZoomPunch, Smooth(t / Mathf.Max(0.01f, PunchSeconds)));
        else if (t < turnStart) zf = Mathf.Lerp(ZoomPunch, ZoomVortex, Smooth(tVor));
        else if (!inDive) zf = Mathf.Lerp(ZoomVortex, ZoomTurn, Smooth(tTurn));
        else zf = Mathf.Lerp(ZoomTurn, ZoomDive, tDive * tDive);
        _zoomFactor = 1f - (1f - zf) * MotionComfort.Scale;   // 動態強度為 0 就完全不推近

        // 推近的同時往她那邊偏。偏移量限制在「原本畫面範圍」裡面，所以不會拍到場景外面
        {
            float h = _cam.orthographicSize, w = h * _cam.aspect, room = Mathf.Max(0f, 1f - _zoomFactor);
            Vector3 to = _center - _cam.transform.position;
            float px = Mathf.Clamp(Vector3.Dot(to, _cam.transform.right), -w * room, w * room);
            float py = Mathf.Clamp(Vector3.Dot(to, _cam.transform.up), -h * room, h * room);
            _pan = _cam.transform.right * px + _cam.transform.up * py;
        }

        // ── 暗角與覆蓋 ──
        float vig = Smooth((t - PunchSeconds * 0.5f) / (VortexSeconds + TurnSeconds));
        if (_vignette != null) _vignette.color = new Color(1f, 1f, 1f, vig * VignetteMax);
        float cov = inDive ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.68f, 1f, tDive)) : 0f;
        if (_cover != null) _cover.color = new Color(_coverColor.r, _coverColor.g, _coverColor.b, cov);

        SpawnPending();

        // 她在空中被打到還會往下掉，鳥繭中心平順地跟著
        _center = Vector3.Lerp(_center, TargetCenter() + _cam.transform.up * (CocoonLift * _cam.orthographicSize / 17f), Mathf.Clamp01(dt * 6f));

        if (t < turnStart && t > vortexStart)
        {
            _featherDebt += FeatherRate * dt * Mathf.Lerp(0.4f, 1.4f, tVor);
            int n = Mathf.FloorToInt(_featherDebt);
            if (n > 0) { _featherDebt -= n; SpawnFeathers(n, false); }
        }
        UpdateFeathers(dt);

        float halfH = _cam.orthographicSize;
        float halfW = halfH * _cam.aspect;
        float k = halfH / 17f;   // 以荒原正常取景（OrthoSize 17）為基準的尺度
        Vector3 right = _cam.transform.right, up = _cam.transform.up, fwd = _cam.transform.forward;
        Quaternion camRot = _cam.transform.rotation;

        // 轉了多少：包圍時越轉越快，靜止時很快慢下來，吞沒時維持慢速
        float tv = Mathf.Clamp(t - vortexStart, 0f, VortexSeconds);
        float spin = SpinStart * tv + 0.5f * SpinAccel * tv * tv;
        if (t > turnStart)
        {
            float endSpeed = SpinStart + SpinAccel * VortexSeconds;
            spin += endSpeed * TurnSeconds * 0.4f * (1f - (1f - tTurn) * (1f - tTurn));
        }
        if (inDive) spin += (t - diveStart) * 0.9f;
        float tighten = Smooth(tVor);

        for (int i = 0; i < _birds.Count; i++)
        {
            Bird b = _birds[i];
            if (b.holder == null || b.body == null) continue;

            Vector3 pos;
            Quaternion rot;
            float sc;
            float squash = 1f;
            float flap = Mathf.Lerp(1.2f, 2.1f, tighten);

            if (b.role == Role.Ring)
            {
                float tLocal = t - vortexStart - b.enterDelay;
                float arrive = Smooth(tLocal / Mathf.Max(0.05f, EntryFly));
                float r = RingRadius * k * b.rF * Mathf.Lerp(1.5f, 0.9f, tighten) * (1f - 0.18f * Smooth(tTurn));
                r += (1f - arrive) * (halfW * 1.7f);   // 還沒到定位的從畫面外盤進來

                float th = b.a0 + spin * b.spinMul;
                float cs = Mathf.Cos(th), sn = Mathf.Sin(th);
                // 鳥繭座標：x＝右、y＝上、z＝朝鏡頭
                Vector3 local = b.orbit * new Vector3(cs, 0f, sn);
                Vector3 tangent = b.orbit * new Vector3(-sn, 0f, cs);
                float near = Mathf.Clamp(local.z, -1f, 1f);
                Vector3 offset = right * (local.x * r * 1.15f) + up * (local.y * r * 0.95f + Mathf.Sin(t * 3.1f + b.phase) * 0.4f * k);
                pos = _center + offset - fwd * (1.6f + near * 2.2f);
                sc = b.baseScale * (1f + 0.32f * near) * Mathf.Clamp01(tLocal / 0.2f);   // 正交鏡頭沒有透視，用大小做遠近

                Vector3 vel = right * tangent.x + up * tangent.y - fwd * tangent.z;
                Vector3 inward = -(right * local.x + up * local.y);
                Vector3 bankUp = (up + inward * 0.45f).normalized;
                rot = Quaternion.LookRotation(vel.normalized, bankUp);

                // 靜止那一拍：一起轉頭看鏡頭
                if (t > turnStart)
                {
                    Quaternion look = Quaternion.LookRotation(-fwd, up) * Quaternion.Euler(-12f, b.yaw, 0f);
                    rot = Quaternion.Slerp(rot, look, Smooth(tTurn * 1.5f) * 0.85f);
                    flap = inDive ? 1.8f : 0.9f;
                }
            }
            else if (b.role == Role.Cover)
            {
                float dk = inDive ? Mathf.Clamp01((tDive - b.delay) / Mathf.Max(0.05f, 1f - b.delay)) : 0f;
                if (dk <= 0f) { b.holder.localScale = Vector3.zero; continue; }
                float move = 1f - (1f - dk) * (1f - dk);
                float grow = Mathf.Pow(dk, 1.9f);   // 越靠近放大得越快
                pos = ViewportPoint(Vector2.Lerp(b.from, b.to, move), 4f + (b.delay % 0.1f) * 8f);
                sc = Mathf.Exp(Mathf.Lerp(Mathf.Log(Mathf.Max(0.01f, b.fromScale)), Mathf.Log(Mathf.Max(0.02f, b.toScale)), grow));
                rot = Quaternion.LookRotation(-fwd, up) * Quaternion.Euler(-b.pitch, b.yaw * (1f - dk * 0.4f), b.roll);
                squash = DepthSquash(sc);
                Darken(b, Mathf.Lerp(0.55f, DarkenTo, dk));
                flap = 2.7f;
            }
            else
            {
                float fk = (t - b.delay) / 0.62f;
                if (fk <= 0f || fk >= 1f) { b.holder.localScale = Vector3.zero; continue; }
                Vector2 vp = Vector2.Lerp(b.from, b.to, fk);
                vp.y += Mathf.Sin(fk * Mathf.PI) * -0.08f;
                pos = ViewportPoint(vp, 5f);
                sc = b.toScale;
                Vector3 vel = right * ((b.to.x - b.from.x) * halfW) + up * ((b.to.y - b.from.y) * halfH) - fwd * (halfW * 0.35f);
                rot = Quaternion.LookRotation(vel.normalized, up);
                squash = DepthSquash(sc);
                Darken(b, 0.35f);
                flap = 2.4f;
            }

            b.holder.SetPositionAndRotation(pos, camRot);
            b.holder.localScale = new Vector3(sc, sc, sc * squash);
            b.body.localPosition = Vector3.zero;
            b.body.localRotation = Quaternion.Inverse(camRot) * rot;
            if (b.an != null) b.an.speed = flap * b.flapMul;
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

    /// <summary>視口座標換成鏡頭正前方的世界座標。畫面實際取景比 Update 看到的小（render 前才縮），這裡先換算。</summary>
    private Vector3 ViewportPoint(Vector2 vp, float beyondNear)
    {
        Vector2 half = new Vector2(0.5f, 0.5f);
        Vector2 v = half + (vp - half) * _zoomFactor;
        return _cam.ViewportToWorldPoint(new Vector3(v.x, v.y, _cam.nearClipPlane + beyondNear)) + _pan;
    }

    /// <summary>把這隻演出鳥壓暗（k＝原色的幾倍）。用 PropertyBlock，只影響這一隻。</summary>
    private void Darken(Bird b, float k)
    {
        if (b.skins == null) return;
        foreach (Renderer r in b.skins)
        {
            if (r == null || r.sharedMaterial == null || !r.sharedMaterial.HasProperty("_BaseColor")) continue;
            Color c = r.sharedMaterial.GetColor("_BaseColor");
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor("_BaseColor", new Color(c.r * k, c.g * k, c.b * k, c.a));
            _mpb.SetFloat("_Smoothness", 0.5f * k);   // 暗的鳥不要反光
            r.SetPropertyBlock(_mpb);
        }
    }

    /// <summary>很大的鳥把前後厚度壓在約 4 公尺內（正交鏡頭看不出差別），才不會被近裁面切掉。</summary>
    private static float DepthSquash(float scale)
    {
        return Mathf.Min(1f, 4f / Mathf.Max(0.01f, scale * BirdUnitWidth));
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
        bool hush = t >= turnStart && t < diveStart;   // 靜止那一拍：叫聲收住
        float density = Mathf.Clamp01((t - PunchSeconds) / Mathf.Max(0.01f, VortexSeconds));

        // 吞沒開始：一次齊叫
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
            _nextCall = t + Mathf.Lerp(0.45f, 0.11f, density) * Random.Range(0.8f, 1.25f);
        }
        if (_flapClip != null && !hush && t >= _nextFlap)
        {
            AudioSource v = _voices[_voiceIdx++ % _voices.Length];
            float loud = t >= diveStart ? 1f : Mathf.Lerp(0.3f, 0.85f, density);
            v.PlayOneShot(_flapClip, Mathf.Clamp01(FlapVolume * vol * loud));
            _nextFlap = t + Mathf.Lerp(0.34f, 0.08f, density) * Random.Range(0.85f, 1.15f);
        }
    }

    // ───────────────── 手把震動 ─────────────────

    private void UpdateRumble(float t, float turnStart, float diveStart)
    {
        float k = Smooth((t - PunchSeconds) / Mathf.Max(0.01f, VortexSeconds));
        if (t >= diveStart) k = 1f;
        else if (t >= turnStart) k = 0.1f;   // 靜止時幾乎停住，吞沒才有衝擊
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
        _camPosSaved = cam.transform.position;
        _camPosApplied = _camPosSaved + _pan;
        cam.transform.position = _camPosApplied;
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
        if (_camTouched && _cam != null && (_cam.transform.position - _camPosApplied).sqrMagnitude < 0.0001f) _cam.transform.position = _camPosSaved;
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
        if (_featherSprite != null) Destroy(_featherSprite);
        if (_featherTex != null) Destroy(_featherTex);
        if (Current == this) Current = null;
    }
}
