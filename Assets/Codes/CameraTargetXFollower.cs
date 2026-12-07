using System.Collections.Generic;
using UnityEngine;
using Unity.Cinemachine;

/// <summary>
/// 業界標準：常駐 Mario-style 橫向捲軸相機控制器 + 垂直高速墜落 Falling Mode + 暫時性 Camera Override 系統
/// 1. 【常駐核心】：永遠存在，負責 Player X 軸跟隨、Y 軸鎖定在背景世界中心、正交尺寸自動貼合背景高度、整條背景世界左右邊界 Clamp。
/// 2. 【自適應背景世界 (Background World)】：自動辨識同層整排相連背景的總 Bounds，不寫死單張大小，動態計算 Center Y、Height 與 OrthoSize。
/// 3. 【Falling Mode (垂直高速墜落模式)】：進入 FallingBackground 時，X 軸鎖定在通道中心 (玩家左右移動相機 X 不晃動)，Y 軸高速垂直緊隨玩家，離開時立即無縫還原 Mario Mode！
/// 4. 【暫時性 Override 支援】：劇情/特寫時可暫時讓出控制權 (SetCameraOverride)，結束時 (ClearCameraOverride) 瞬間無縫無痛還原 Mario 鏡頭！
/// </summary>
[ExecuteAlways]
[DefaultExecutionOrder(-100)]
public class CameraTargetXFollower : MonoBehaviour
{
    public static CameraTargetXFollower Instance { get; private set; }

    public enum CameraMode
    {
        Mario,              // 正常橫向捲軸模式 (X跟隨Player, Y鎖死背景中心)
        Falling,            // 垂直高速墜落模式 (X鎖定FallingBackground中心, Y高速跟隨Player)
        CinematicOverride   // 暫時性劇情特寫覆寫
    }

    public enum BackgroundZone
    {
        None,
        UpperCastle,
        Sky,
        Ruins,
        Desert
    }

    [Header("跟隨目標")]
    [Tooltip("水平跟隨的目標 (通常為 Player)")]
    public Transform targetToFollow;

    [Header("Cinemachine 鏡頭指定")]
    [Tooltip("要控制的主要遊戲鏡頭。指定後不會改動其他過場或特殊用途的虛擬鏡頭。")]
    public CinemachineCamera cameraToControl;

    [Tooltip("未指定主要鏡頭時，是否將所有 Cinemachine 鏡頭改為追蹤此目標（舊場景相容用）。")]
    public bool retargetAllCinemachineCameras = true;

    [Header("🏰 城堡高空層 (最上層) 背景貼合設定")]
    public float upperZoneThresholdY = 25.0f;
    public float upperZoneFixedY = 46.3f;
    public float upperZoneOrthoSize = 16.42f;

    [Header("☁️ 棉花堡 (天空層) 背景貼合設定")]
    public float skyZoneFixedY = 4.58f;
    public float skyZoneOrthoSize = 15.0f;

    [Header("🏛️ 廢墟層 背景貼合設定")]
    public float ruinedZoneThresholdY = -60f;
    public float ruinedZoneFixedY = -120.7f;
    public float ruinedZoneOrthoSize = 11.1f;

    [Header("🏜️ 荒原沙漠 專用設定")]
    public bool isDesertScene = false;
    public float desertFixedY = 5.29f;
    public float desertOrthoSize = 17.0f;

    [Header("平滑過渡設定")]
    public float transitionSpeed = 8.0f;
    public bool useGradualZoneTransition = false;

    [Header("🛡️ 整排背景世界邊界 Clamp 防護")]
    public bool enableHorizontalBoundaryClamp = true;

    [Tooltip("邊界再往內縮幾個單位：背景圖邊緣常有透明留白，寬螢幕下鏡頭貼到邊界會露出一條底色（荒原左側藍條）")]
    public float boundaryInsetX = 3f;

    /// <summary>手動指定的一層左右邊界背景圖（每幀即時讀取實際 Renderer 邊界）</summary>
    [System.Serializable]
    public class ZoneBoundaryBackgrounds
    {
        [Tooltip("這一層「最左邊」那張背景圖的 Renderer (例如廢墟層的 Ruin_Background_1)")]
        public Renderer leftMost;

        [Tooltip("這一層「最右邊」那張背景圖的 Renderer (例如廢墟層的 Ruin_Background_Mountain)")]
        public Renderer rightMost;

        public bool IsValid => leftMost != null && rightMost != null;
    }

    [Header("🎯 手動指定左右邊界背景圖 (最推薦，優先於自動搜尋)")]
    [Tooltip("指定後，鏡頭左右邊界每幀直接讀取這兩張背景圖「當下的實際 Renderer 邊界」。\n" +
             "因為是即時讀取，背景被 ParallaxGroup 移動時邊界會跟著一起移動，永遠對齊，結構上不可能再破圖。\n" +
             "留空則沿用原本的自動搜尋 + 快取邊界（背景會動的區域就有對不齊的風險）。")]
    public ZoneBoundaryBackgrounds upperZoneBoundaryBackgrounds = new ZoneBoundaryBackgrounds();
    public ZoneBoundaryBackgrounds skyZoneBoundaryBackgrounds = new ZoneBoundaryBackgrounds();
    public ZoneBoundaryBackgrounds ruinsZoneBoundaryBackgrounds = new ZoneBoundaryBackgrounds();
    public ZoneBoundaryBackgrounds desertZoneBoundaryBackgrounds = new ZoneBoundaryBackgrounds();

    [Header("⛰️ 垂直跟隨特例 (由 MountainCameraZone 觸發，勿手動勾選)")]
    [Tooltip("目前是否有垂直跟隨區生效。開啟時 Y 軸改為跟隨玩家並夾在下方指定範圍內，關閉時平滑回到該層的固定 Y")]
    public bool verticalFollowActive = false;
    public float verticalFollowMinY = 0f;
    public float verticalFollowMaxY = 0f;
    public float verticalFollowSpeed = 8f;
    public float verticalFollowYOffset = 0f;

    [Header("🕳️ Falling Mode (垂直高速墜落模式)")]
    [Tooltip("當前運行的相機模式")]
    public CameraMode currentMode = CameraMode.Mario;

    [Tooltip("Falling Mode 下相機相對於玩家的 Y 軸偏移量 (正數往上，負數往下，預設 0)")]
    public float fallingCameraYOffset = 0f;

    [Tooltip("Falling Mode 下 Y 軸垂直追隨基礎速度 (高速墜落時會自動加速跟隨)")]
    public float fallingFollowSpeed = 18f;

    [Tooltip("★1114 Falling Mode 鏡頭大小倍率（1＝剛好塞滿通道寬度）。只能 ≤1（拉近），拉遠會露出通道兩側。\n" +
             "廢墟雲層墜落由 RuinsFallCinematics 在墜落中改這個值做鏡頭節奏，平常保持 1")]
    [Range(0.4f, 1f)] public float fallingOrthoScale = 1f;

    [Tooltip("★1006 從 Mario 模式切進 Falling 模式時，主角要比墜落通道頂端低多少（米）才算真的掉進去。"
           + "棉花堡第二個金色台階下方的地面和往廢墟的墜落通道（FALLING/connect_0 (1)）頂端重疊，"
           + "原本走在那段地上鏡頭就被切成墜落畫面。已經在墜落中則照原本的範圍（頂端上方 1 米）判定。")]
    public float fallingEntryDepth = 4f;

    [Header("🪨 巨石重量回饋（只在 Mario 模式、只影響 Y）")]
    [Tooltip("玩家真正在推巨石時，鏡頭額外往下沉一點。關掉＝完全回到修改前的行為")]
    public bool enableBoulderCameraWeightFeedback = true;

    [Tooltip("最大下沉量 (世界單位)。保守值 0.6：廢墟層的 orthoSize 是 11.1，0.6 約是半個畫面高的 5%")]
    [Range(0f, 3f)]
    public float boulderCameraDownOffset = 0.6f;

    [Tooltip("下沉的平滑速度 (越大越快沉下去)")]
    [Range(0.1f, 20f)]
    public float boulderCameraSinkSpeed = 2.5f;

    [Tooltip("放手後恢復的平滑速度 (建議比下沉快一點，收得乾淨)")]
    [Range(0.1f, 20f)]
    public float boulderCameraRecoverSpeed = 4f;

    [Tooltip("巨石水平速度要大於這個值才算『真的在被推動』(公尺/秒)。\n" +
             "用來排除『玩家貼著石頭但石頭其實沒動』的情況，避免原地頂著就下沉")]
    [Range(0f, 5f)]
    public float boulderCameraMinSpeed = 0.6f;

    // 目前已套用的下沉量（恆 ≤ 0），每幀只推進一次
    private float _boulderWeightOffsetY = 0f;
    private int _boulderWeightFrame = -1;

    [Header("🎬 暫時性 Camera Override 狀態 (劇情/特寫用)")]
    /// <summary>
    /// 環境視線偏移（例如廢墟山坡上鏡頭往坡上看，由 RuinsSlopeAmbience 設定、自己做平滑）。
    /// 只疊在一般跟隨模式上，X 仍經過背景邊界夾制、Y 仍受垂直跟隨區上下界限制；
    /// 過場（CinematicOverride）、墜落等模式完全不受影響。
    /// </summary>
    public static Vector2 AmbientLookOffset;
    /// <summary>★1115 落地衝擊的鏡頭晃動量（RuinsHeavyLandingFX 寫、這裡疊在最後；平常 0）。</summary>
    public static Vector2 ImpactShakeOffset;

    // ★1027 廢墟背景板是階梯狀的（山坡左邊的背景比較矮）：這一幀鏡頭中心最高能到哪，畫面上緣才不會超出背景圖。
    //   float.MaxValue＝不限制。只限制上方，下方照舊（推巨石的鏡頭下沉不受影響）。
    private float _panelTopCapY = float.MaxValue;

    public bool isOverridden = false;
    public Transform overrideTarget;
    public float overrideOrthoSize = -1f;

    // 快取的整排背景世界合併邊界 (Compound Row Bounds)
    private float _upperMinX = float.MinValue;
    private float _upperMaxX = float.MaxValue;
    private float _upperMinY = float.MinValue;
    private float _upperMaxY = float.MaxValue;
    private float _skyMinX = float.MinValue;
    private float _skyMaxX = float.MaxValue;
    private float _skyMinY = float.MinValue;
    private float _skyMaxY = float.MaxValue;
    private float _ruinMinX = float.MinValue;
    private float _ruinMaxX = float.MaxValue;
    private float _ruinMinY = float.MinValue;
    private float _ruinMaxY = float.MaxValue;
    private float _desertMinX = float.MinValue;
    private float _desertMaxX = float.MaxValue;
    // ★1207 荒原背景掛 ParallaxBackground（0.35），會跟著鏡頭左右移動；上面兩個數字只是「計算當下」的照片。
    //   重生時鏡頭從很遠的地方跳回來、背景還沒跟上就算，邊界會整排歪掉（實測 [-209 ~ 153.4]，正常約 [-17 ~ 346]），
    //   之後光球從 waypoints_3（x≈150）飛往 x≈270 時鏡頭卡在 x≈120。所以另外記住「最左／最右是哪張圖」，夾邊界時每幀即時讀。
    private Component _desertLeftBg, _desertRightBg;
    private float _desertMinY = float.MinValue;
    private float _desertMaxY = float.MaxValue;

    // 快取的 FallingBackground 邊界清單
    private List<Bounds> _fallingBoundsList = new List<Bounds>();

    private float currentTargetY = 4.58f;
    private float currentOrthoSize = 15.0f;
    private Vector3 _lastPlayerPos;
    private bool _hasLastPlayerPos = false;
    private BackgroundZone _lastZone = BackgroundZone.None;
    private CinemachineCamera _vcam;
    private Camera _mainCam;
    private ParallaxGroup _ruinsParallaxGroup;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoEnsureInScene()
    {
        string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.ToLower();
        if (sceneName.Contains("samplescene") || sceneName.Contains("cottoncastle") || sceneName.Contains("ruin") || sceneName.Contains("desert"))   // ★1019 CottonCastle＝棉花堡獨立場景
        {
            GameObject followerObj = GameObject.Find("CameraFollowTarget");
            CameraTargetXFollower follower;
            if (followerObj == null)
            {
                followerObj = new GameObject("CameraFollowTarget");
                follower = followerObj.AddComponent<CameraTargetXFollower>();

                if (sceneName.Contains("desert"))
                {
                    follower.isDesertScene = true;
                    follower.desertFixedY = 5.29f;
                    follower.desertOrthoSize = 17f;
                }
                else
                {
                    follower.isDesertScene = false;
                    follower.upperZoneThresholdY = 25.0f;
                    follower.upperZoneFixedY = 46.3f;
                    follower.upperZoneOrthoSize = 16.42f;
                    follower.skyZoneFixedY = 4.58f;
                    follower.skyZoneOrthoSize = 15.0f;
                    follower.ruinedZoneFixedY = -120.7f;
                    follower.ruinedZoneOrthoSize = 11.1f;
                    follower.ruinedZoneThresholdY = -60f;
                    follower.useGradualZoneTransition = false;
                }
            }
            else
            {
                follower = followerObj.GetComponent<CameraTargetXFollower>();
                if (follower == null) follower = followerObj.AddComponent<CameraTargetXFollower>();
                if (!sceneName.Contains("desert"))
                {
                    follower.upperZoneThresholdY = 25.0f;
                    follower.upperZoneFixedY = 46.3f;
                    follower.upperZoneOrthoSize = 16.42f;
                    follower.skyZoneFixedY = 4.58f;
                    follower.skyZoneOrthoSize = 15.0f;
                    follower.ruinedZoneFixedY = -120.7f;
                    follower.ruinedZoneOrthoSize = 11.1f;
                    follower.ruinedZoneThresholdY = -60f;
                    follower.useGradualZoneTransition = false;
                }
            }

            follower.RetargetCinemachineCameras();
        }
    }

    void Awake()
    {
        Instance = this;
        string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.ToLower();
        if (sceneName.Contains("desert"))
        {
            isDesertScene = true;
        }
        else
        {
            isDesertScene = false;
        }
    }

    void Start()
    {
        Instance = this;
        _mainCam = Camera.main;
        _vcam = cameraToControl != null
            ? cameraToControl
            : Object.FindFirstObjectByType<CinemachineCamera>();

        FindTarget();
        CalculateUnifiedBackgroundBounds();
        RetargetCinemachineCameras();
        ApplyImmediatePosition();
    }

    void OnEnable()
    {
        Instance = this;
        FindTarget();
        CalculateUnifiedBackgroundBounds();
        ApplyImmediatePosition();
    }

    #region 🎬 暫時性 Camera Override API (支援劇情/特寫無縫切換與還原)

    public static void SetCameraOverride(Transform customFocusTarget, float? customOrthoSize = null)
    {
        if (Instance == null) Instance = Object.FindFirstObjectByType<CameraTargetXFollower>();
        if (Instance == null) return;

        Instance.RefreshRuinPanels();
        Instance.isOverridden = true;
        Instance.overrideTarget = customFocusTarget;
        Instance.overrideOrthoSize = customOrthoSize ?? -1f;
        Instance.BeginOverrideFollowTuning();   // ★1028 特寫期間鏡頭不延遲
        Debug.Log($"🎬【Camera Override 啟用】聚焦目標: {customFocusTarget?.name}");
    }

    /// <summary>
    /// ★1011 帶過渡的 Override：鏡頭從現在的位置與大小，用 seconds 秒慢慢移到特寫目標（不是瞬間切過去）。
    /// 風暴轉場「鏡頭漸漸放大到玩家身上」用這個。
    /// </summary>
    public static void SetCameraOverrideSmooth(Transform customFocusTarget, float customOrthoSize, float seconds)
    {
        if (Instance == null) Instance = Object.FindFirstObjectByType<CameraTargetXFollower>();
        if (Instance == null) return;

        Vector3 fromPos = Instance.transform.position;
        float fromOrtho = Instance.CurrentOrtho();
        SetCameraOverride(customFocusTarget, customOrthoSize);
        Instance.BeginBlend(fromPos, fromOrtho, seconds);
    }

    /// <summary>
    /// ★1011 帶過渡的還原：鏡頭從特寫的位置與大小，用 seconds 秒慢慢回到玩家身上（不是瞬間切過去）。
    /// </summary>
    public static void ClearCameraOverrideSmooth(float seconds)
    {
        if (Instance == null) Instance = Object.FindFirstObjectByType<CameraTargetXFollower>();
        if (Instance == null) return;

        Vector3 fromPos = Instance.transform.position;
        float fromOrtho = Instance.CurrentOrtho();
        ClearCameraOverride();   // 裡面會瞬間對齊玩家，下面馬上把鏡頭放回特寫的位置，再慢慢過去

        // 距離很遠（例如光球飛到 P14 再回玩家，上百米）時拉長時間，鏡頭掃過去的速度不超過 blendMaxSpeed
        float dist = Vector2.Distance(fromPos, Instance.transform.position);
        float dur = Mathf.Min(blendMaxSeconds, Mathf.Max(seconds, dist / Mathf.Max(1f, blendMaxSpeed)));
        Instance.BeginBlend(fromPos, fromOrtho, dur);
    }

    // ── ★1011 鏡頭過渡（疊在原本各模式算出來的位置與大小上，從舊的位置慢慢混到新的）──
    /// <summary>過渡時鏡頭移動速度上限（米／秒）。距離遠就自動拉長過渡時間。</summary>
    public static float blendMaxSpeed = 45f;
    /// <summary>過渡時間上限（秒）。</summary>
    public static float blendMaxSeconds = 3f;

    private bool _blendActive;
    private float _blendElapsed;
    private float _blendDuration;
    private Vector3 _blendFromPos;
    private float _blendFromOrtho;
    private int _blendLastFrame = -1;
    private float _appliedOrtho = -1f;

    /// <summary>★1028 鏡頭還在過渡中（例如特寫結束後慢慢回到玩家身上）。</summary>
    public static bool IsBlending => Instance != null && Instance._blendActive;

    private float CurrentOrtho()
    {
        if (_mainCam == null) _mainCam = Camera.main;
        if (_mainCam != null && _mainCam.orthographic) return _mainCam.orthographicSize;
        return _appliedOrtho > 0f ? _appliedOrtho : currentOrthoSize;
    }

    [Header("★1012 鏡頭模式切換／墜落")]
    [Tooltip("鏡頭模式切換時，從舊畫面慢慢混到新畫面的最短秒數（0＝瞬間切）")]
    public float modeSwitchBlendSeconds = 0.6f;
    [Tooltip("墜落模式 Y 軸跟隨的平滑時間（秒）。越小越緊跟；高速下掉時鏡頭會落後約 速度×這個值 公尺")]
    public float fallingSmoothTime = 0.08f;

    private float _fallCamVel;
    private int _fallCamFrame = -1;

    [Tooltip("模式切換前後鏡頭距離超過這個值（公尺）就當成傳送／跳關，直接切，不混。混的話鏡頭會從舊地方慢慢掃過去，看起來像畫面亂跳")]
    public float modeSwitchBlendMaxDistance = 18f;

    private void BeginModeSwitchBlend(Vector3 fromPos, float fromOrtho)
    {
        if (modeSwitchBlendSeconds <= 0.01f) return;
        float dist = Vector2.Distance(fromPos, transform.position);
        if (dist > modeSwitchBlendMaxDistance) return;   // ★1012 傳送（例如跳崖白霧轉場搬到 100 多米外）要直接切過去
        float dur = Mathf.Min(blendMaxSeconds, Mathf.Max(modeSwitchBlendSeconds, dist / Mathf.Max(1f, blendMaxSpeed)));
        BeginBlend(fromPos, fromOrtho, dur);
    }

    private void BeginBlend(Vector3 fromPos, float fromOrtho, float seconds)
    {
        if (seconds <= 0.01f) { _blendActive = false; return; }
        _blendActive = true;
        _blendElapsed = 0f;
        _blendDuration = seconds;
        _blendFromPos = fromPos;
        _blendFromOrtho = fromOrtho;
        _blendLastFrame = Time.frameCount;   // 呼叫的這一幀不計時間，從舊位置開始

        // 剛才 Override／還原會把鏡頭瞬間對齊到新位置，這裡馬上放回舊位置，下一幀起才慢慢混過去
        transform.position = new Vector3(fromPos.x, fromPos.y, transform.position.z);
        RawApplyOrtho(fromOrtho);
        if (_mainCam == null) _mainCam = Camera.main;
        if (_mainCam != null)
            _mainCam.transform.position = new Vector3(fromPos.x, fromPos.y, _mainCam.transform.position.z);
        if (_vcam != null) _vcam.PreviousStateIsValid = false;
    }

    private void StepBlend()
    {
        if (!_blendActive) return;
        if (_blendLastFrame != Time.frameCount)
        {
            _blendLastFrame = Time.frameCount;
            _blendElapsed += Time.unscaledDeltaTime;
        }
        float k = Mathf.Clamp01(_blendElapsed / Mathf.Max(0.01f, _blendDuration));
        float e = k * k * (3f - 2f * k);   // SmoothStep：起步與收尾都柔和
        Vector3 target = transform.position;
        float ortho = Mathf.Lerp(_blendFromOrtho, _appliedOrtho > 0f ? _appliedOrtho : currentOrthoSize, e);
        float bx = Mathf.Lerp(_blendFromPos.x, target.x, e);
        float by = Mathf.Lerp(_blendFromPos.y, target.y, e);
        // ★過渡中途的位置不是「兩端點各自夾過」就保證安全（背景面板高低不同，中間可能露出背景外面＝破圖）。
        //   每一幀都用目前的大小與位置再夾一次背景範圍。
        if (enableHorizontalBoundaryClamp && k < 1f)
        {
            Vector3 mid = new Vector3(bx, by, 0f);
            ortho = FitOrthoToBackground(ortho, mid);
            bx = GetClampedX(bx, ortho, by);
            by = GetClampedY(by, ortho, new Vector3(bx, by, 0f));
        }
        transform.position = new Vector3(bx, by, target.z);
        RawApplyOrtho(ortho);
        if (k >= 1f) _blendActive = false;
    }

    public static void ClearCameraOverride()
    {
        if (Instance == null) Instance = Object.FindFirstObjectByType<CameraTargetXFollower>();
        if (Instance == null) return;

        ReacquireCamera();
        Debug.Log("🎬【Camera Override 結束】已無縫還原為常駐相機模式！");
    }

    #endregion

    #region ⛰️ 垂直跟隨特例 API (供 MountainCameraZone 這類特別高的背景區呼叫)

    /// <summary>
    /// 啟用垂直跟隨：Y 軸改為跟隨玩家，並夾在 minY ~ maxY 之間（X 軸維持原本的 Mario 跟隨與邊界 Clamp）。
    /// </summary>
    public static void EnableVerticalFollow(float minY, float maxY, float followSpeed, float yOffset)
    {
        if (Instance == null) Instance = Object.FindFirstObjectByType<CameraTargetXFollower>();
        if (Instance == null) return;

        // ★0920 只有「狀態真的變了」才寫 Log。
        //   MountainCameraZone 的 boundaryBackground 有指定時會每幀呼叫這支函式重新套邊界（背景會被
        //   Parallax 移動，邊界必須每幀跟上），原本無條件 Debug.Log 於是變成每幀一行：
        //   實測單場 193,397 行、wonita_debug.log 撐到 42 MB，Editor 每行還要收 stack trace，
        //   所有效能與物理量測都被這個污染。相機行為完全不動，只擋重複訊息。
        bool stateChanged = !Instance.verticalFollowActive
                            || Mathf.Abs(Instance.verticalFollowMinY - minY) > 0.5f
                            || Mathf.Abs(Instance.verticalFollowMaxY - maxY) > 0.5f;

        Instance.verticalFollowActive = true;
        Instance.verticalFollowMinY = minY;
        Instance.verticalFollowMaxY = maxY;
        Instance.verticalFollowSpeed = followSpeed > 0.01f ? followSpeed : 8f;
        Instance.verticalFollowYOffset = yOffset;

        if (stateChanged)
        {
            Debug.Log($"⛰️【垂直跟隨啟用】鏡頭改為上下跟隨玩家，範圍 Y: [{minY:F1} ~ {maxY:F1}]");
        }
    }

    /// <summary>關閉垂直跟隨，鏡頭 Y 平滑回到該層原本的固定高度。</summary>
    public static void DisableVerticalFollow()
    {
        if (Instance == null) Instance = Object.FindFirstObjectByType<CameraTargetXFollower>();
        if (Instance == null) return;
        if (!Instance.verticalFollowActive) return;

        Instance.verticalFollowActive = false;
        Debug.Log("⛰️【垂直跟隨關閉】鏡頭 Y 平滑回到本層固定高度。");
    }

    #endregion

    void FindTarget()
    {
        if (targetToFollow == null)
        {
            GameObject player = GameObject.FindWithTag("Player");
            if (player == null) player = GameObject.Find("Player");
            if (player != null) targetToFollow = player.transform;
        }
    }

    public void CalculateUnifiedBackgroundBounds()
    {
        float uMinX = float.MaxValue, uMaxX = float.MinValue;
        float sMinX = float.MaxValue, sMaxX = float.MinValue;
        float rMinX = float.MaxValue, rMaxX = float.MinValue;
        float dMinX = float.MaxValue, dMaxX = float.MinValue;
        float uMinY = float.MaxValue, uMaxY = float.MinValue;
        float sMinY = float.MaxValue, sMaxY = float.MinValue;
        float rMinY = float.MaxValue, rMaxY = float.MinValue;
        float dMinY = float.MaxValue, dMaxY = float.MinValue;
        Component dLeft = null, dRight = null;

        _fallingBoundsList.Clear();

        SpriteRenderer[] srs = Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None);
        foreach (var sr in srs)
        {
            if (sr == null || !sr.enabled) continue;
            string n = sr.gameObject.name.ToLower();
            string t = sr.gameObject.tag;

            if (t == "FallingBackground" || n.Contains("falling") || n.Contains("connect_"))
            {
                Bounds fb = sr.bounds;
                if (fb.size.x > 0.5f && fb.size.y > 0.5f) _fallingBoundsList.Add(fb);
            }

            bool isVisualBg = (t == "Background" || t == "RuinedBackground" || n.Contains("background") || n.Contains("sky") || n.Contains("split"))
                              && t != "Floor" && t != "Ground" && !n.Contains("ground") && !n.Contains("floor") && !n.Contains("furniture");

            if (isVisualBg)
            {
                Bounds b = sr.bounds;
                if (b.size.x < 0.5f || b.size.y < 0.5f) continue;

                if (isDesertScene)
                {
                    if (b.min.x < dMinX) { dMinX = b.min.x; dLeft = sr; }
                    if (b.max.x > dMaxX) { dMaxX = b.max.x; dRight = sr; }
                    dMinY = Mathf.Min(dMinY, b.min.y);
                    dMaxY = Mathf.Max(dMaxY, b.max.y);
                }
                else
                {
                    if (b.center.y >= upperZoneThresholdY)
                    {
                        uMinX = Mathf.Min(uMinX, b.min.x);
                        uMaxX = Mathf.Max(uMaxX, b.max.x);
                        uMinY = Mathf.Min(uMinY, b.min.y);
                        uMaxY = Mathf.Max(uMaxY, b.max.y);
                    }
                    else if (b.center.y > ruinedZoneThresholdY)
                    {
                        sMinX = Mathf.Min(sMinX, b.min.x);
                        sMaxX = Mathf.Max(sMaxX, b.max.x);
                        sMinY = Mathf.Min(sMinY, b.min.y);
                        sMaxY = Mathf.Max(sMaxY, b.max.y);
                    }
                    else
                    {
                        rMinX = Mathf.Min(rMinX, b.min.x);
                        rMaxX = Mathf.Max(rMaxX, b.max.x);
                        rMinY = Mathf.Min(rMinY, b.min.y);
                        rMaxY = Mathf.Max(rMaxY, b.max.y);
                    }
                }
            }
        }

        Collider[] cols = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None);
        foreach (var c in cols)
        {
            if (c == null || !c.enabled) continue;
            string n = c.gameObject.name.ToLower();
            string t = c.gameObject.tag;

            if (t == "FallingBackground" || n.Contains("falling") || n.Contains("connect_"))
            {
                Bounds fb = c.bounds;
                if (fb.size.x > 0.5f && fb.size.y > 0.5f) _fallingBoundsList.Add(fb);
            }

            if (t == "Background" || t == "RuinedBackground" || t == "CameraBoundary" || n.Contains("background"))
            {
                Bounds b = c.bounds;
                if (b.size.x < 0.5f || b.size.y < 0.5f) continue;

                if (isDesertScene)
                {
                    if (b.min.x < dMinX) { dMinX = b.min.x; dLeft = c; }
                    if (b.max.x > dMaxX) { dMaxX = b.max.x; dRight = c; }
                    dMinY = Mathf.Min(dMinY, b.min.y);
                    dMaxY = Mathf.Max(dMaxY, b.max.y);
                }
                else
                {
                    if (b.center.y >= upperZoneThresholdY)
                    {
                        uMinX = Mathf.Min(uMinX, b.min.x);
                        uMaxX = Mathf.Max(uMaxX, b.max.x);
                        uMinY = Mathf.Min(uMinY, b.min.y);
                        uMaxY = Mathf.Max(uMaxY, b.max.y);
                    }
                    else if (b.center.y > ruinedZoneThresholdY)
                    {
                        sMinX = Mathf.Min(sMinX, b.min.x);
                        sMaxX = Mathf.Max(sMaxX, b.max.x);
                        sMinY = Mathf.Min(sMinY, b.min.y);
                        sMaxY = Mathf.Max(sMaxY, b.max.y);
                    }
                    else
                    {
                        rMinX = Mathf.Min(rMinX, b.min.x);
                        rMaxX = Mathf.Max(rMaxX, b.max.x);
                        rMinY = Mathf.Min(rMinY, b.min.y);
                        rMaxY = Mathf.Max(rMaxY, b.max.y);
                    }
                }
            }
        }

        if (uMinX < uMaxX) { _upperMinX = uMinX; _upperMaxX = uMaxX; }
        if (sMinX < sMaxX) { _skyMinX = sMinX; _skyMaxX = sMaxX; }
        if (rMinX < rMaxX) { _ruinMinX = rMinX; _ruinMaxX = rMaxX; }
        if (dMinX < dMaxX) { _desertMinX = dMinX; _desertMaxX = dMaxX; _desertLeftBg = dLeft; _desertRightBg = dRight; }
        if (uMinY < uMaxY) { _upperMinY = uMinY; _upperMaxY = uMaxY; }
        if (sMinY < sMaxY) { _skyMinY = sMinY; _skyMaxY = sMaxY; }
        if (rMinY < rMaxY) { _ruinMinY = rMinY; _ruinMaxY = rMaxY; }
        if (dMinY < dMaxY) { _desertMinY = dMinY; _desertMaxY = dMaxY; }

        Debug.Log($"【相機邊界自動合併】\n" +
                  $" - 城堡高空層整排邊界 X: [{_upperMinX:F1} ~ {_upperMaxX:F1}]\n" +
                  $" - 天空層整排邊界 X: [{_skyMinX:F1} ~ {_skyMaxX:F1}]\n" +
                  $" - 廢墟層整排邊界 X: [{_ruinMinX:F1} ~ {_ruinMaxX:F1}]\n" +
                  $" - 荒原層整排邊界 X: [{_desertMinX:F1} ~ {_desertMaxX:F1}]\n" +
                  $" - 快取 FallingBackground 數量: {_fallingBoundsList.Count}");
    }

    public BackgroundZone GetCurrentZone(float playerY)
    {
        if (isDesertScene) return BackgroundZone.Desert;
        if (playerY >= upperZoneThresholdY) return BackgroundZone.UpperCastle;
        if (playerY > ruinedZoneThresholdY) return BackgroundZone.Sky;
        return BackgroundZone.Ruins;
    }

    void Update()
    {
        UpdatePosition();
    }

    void LateUpdate()
    {
        UpdatePosition();
    }

    private void ApplyImmediatePosition()
    {
        if (targetToFollow == null) FindTarget();
        if (targetToFollow == null) return;

        Bounds? activeFB = GetActiveFallingBounds(targetToFollow.position);
        if (activeFB.HasValue)
        {
            currentMode = CameraMode.Falling;
            ApplyFallingModePosition(activeFB.Value, targetToFollow.position, true);
        }
        else
        {
            currentMode = CameraMode.Mario;
            BackgroundZone currentZone = GetCurrentZone(targetToFollow.position.y);
            _lastZone = currentZone;
            ReinitializeCameraForZone(currentZone, targetToFollow.position);
        }
    }

    public Bounds? GetActiveFallingBounds(Vector3 playerPos)
    {
        if (_fallingBoundsList == null || _fallingBoundsList.Count == 0) return null;
        // ★1006 要真的掉進通道（低於頂端 fallingEntryDepth）才切進墜落模式；已在墜落模式中照原本的寬容（頂端上方 1 米）
        bool alreadyFalling = currentMode == CameraMode.Falling;
        // ★1120 她已經在固定速度墜落（廢墟開場從通道頂端上方就開始掉）：還沒碰到通道也算墜落模式，
        //   鏡頭直接停在通道最上面那張圖裡等她掉進來，不要照到上面沒有背景的天空（藍屏）
        bool scriptedFall = PlayerInControlledFall();
        Bounds? above = null;
        for (int i = 0; i < _fallingBoundsList.Count; i++)
        {
            Bounds b = _fallingBoundsList[i];
            float topY = alreadyFalling ? b.max.y + 1f : b.max.y - fallingEntryDepth;
            bool inColumn = playerPos.x >= b.min.x - 3f && playerPos.x <= b.max.x + 3f;
            if (inColumn && playerPos.y >= b.min.y - 1f && playerPos.y <= topY)
            {
                return b;
            }
            if (scriptedFall && inColumn && playerPos.y > topY && (!above.HasValue || b.max.y > above.Value.max.y)) above = b;
        }
        return above;
    }

    [Header("★1120 廢墟墜落：鏡頭最高只到這張圖的上緣")]
    [Tooltip("墜落中鏡頭畫面的上緣不會超過這個物件（圖）的上緣，不會照到上面沒有背景圖的藍色天空。留空＝不鎖")]
    public string fallCameraTopLockName = "connect_0 (1)";
    private float _fallTopLockY = float.PositiveInfinity;
    private bool _fallTopLockSearched;
    private PlayerMovement _followPm;

    private bool PlayerInControlledFall()
    {
        if (_followPm == null) _followPm = FindAnyObjectByType<PlayerMovement>();
        return _followPm != null && _followPm.IsInControlledFall;
    }

    /// <summary>鎖鏡頭上緣的高度：那張圖（SpriteRenderer）的上緣；沒有圖就用碰撞框。找不到＝不鎖。</summary>
    private float FallTopLockY()
    {
        if (_fallTopLockSearched) return _fallTopLockY;
        _fallTopLockSearched = true;
        if (string.IsNullOrEmpty(fallCameraTopLockName)) return _fallTopLockY;
        GameObject go = GameObject.Find(fallCameraTopLockName);
        if (go == null) return _fallTopLockY;
        Renderer r = go.GetComponent<Renderer>();
        Collider c = go.GetComponent<Collider>();
        if (r != null) _fallTopLockY = r.bounds.max.y;
        else if (c != null) _fallTopLockY = c.bounds.max.y;
        Debug.Log($"【墜落鏡頭】★1120 畫面上緣鎖在 '{fallCameraTopLockName}' 的上緣 y={_fallTopLockY:F2}");
        return _fallTopLockY;
    }

    public void ReinitializeCameraForZone(BackgroundZone zone, Vector3 playerPos)
    {
        switch (zone)
        {
            case BackgroundZone.UpperCastle:
                currentTargetY = upperZoneFixedY;
                currentOrthoSize = upperZoneOrthoSize;
                break;
            case BackgroundZone.Sky:
                currentTargetY = skyZoneFixedY;
                currentOrthoSize = skyZoneOrthoSize;
                break;
            case BackgroundZone.Ruins:
                currentTargetY = ruinedZoneFixedY;
                currentOrthoSize = ruinedZoneOrthoSize;
                break;
            case BackgroundZone.Desert:
                currentTargetY = desertFixedY;
                currentOrthoSize = desertOrthoSize;
                break;
        }

        CalculateUnifiedBackgroundBounds();

        float clampedX = GetClampedX(playerPos.x, currentOrthoSize, playerPos.y);
        transform.position = new Vector3(clampedX, currentTargetY, 0f);
        _lastPlayerPos = playerPos;
        _hasLastPlayerPos = true;

        ApplyOrthoSize(currentOrthoSize);

        RetargetCinemachineCameras();
        if (_vcam != null)
        {
            _vcam.PreviousStateIsValid = false;
        }

        if (_mainCam != null)
        {
            _mainCam.transform.position = new Vector3(clampedX, currentTargetY, _mainCam.transform.position.z);
        }

        var confiner = Object.FindFirstObjectByType<CinemachineCameraConfiner3D>();
        if (confiner != null)
        {
            confiner.CacheBoundaries();
        }

        Debug.Log($"🎯【Camera 區域切換 Setup 完成】當前區域: {zone}, 固定 Y: {currentTargetY}, OrthoSize: {currentOrthoSize}");
    }

    public void ReacquireMarioCamera(Vector3 playerPos)
    {
        currentMode = CameraMode.Mario;
        BackgroundZone currentZone = GetCurrentZone(playerPos.y);
        _lastZone = currentZone;
        ReinitializeCameraForZone(currentZone, playerPos);
        Debug.Log("🎮【恢復 Mario Mode】已無縫切換回 Mario 橫向相機模式！");
    }

    public static void ReacquireCamera()
    {
        if (Instance == null) Instance = Object.FindFirstObjectByType<CameraTargetXFollower>();
        if (Instance == null) return;

        Instance.isOverridden = false;
        Instance.overrideTarget = null;
        Instance.overrideOrthoSize = -1f;

        if (Instance.targetToFollow != null)
        {
            Vector3 pPos = Instance.targetToFollow.position;
            Bounds? activeFB = Instance.GetActiveFallingBounds(pPos);
            if (activeFB.HasValue)
            {
                Instance.currentMode = CameraMode.Falling;
                if (Instance._vcam != null) Instance._vcam.PreviousStateIsValid = false;
                Instance.ApplyFallingModePosition(activeFB.Value, pPos, true);
            }
            else
            {
                Instance.ReacquireMarioCamera(pPos);
            }
        }
    }

    void UpdatePosition()
    {
        UpdatePositionCore();
        StepBlend();   // ★1011 有鏡頭過渡時，把算好的位置與大小從舊的慢慢混過去
        // ★1115 落地衝擊的鏡頭晃動：疊在最後（過渡之後），每次都是從頭重算位置所以不會累加；平常是 0，沒有任何影響
        if (ImpactShakeOffset.sqrMagnitude > 0.000001f) transform.position += new Vector3(ImpactShakeOffset.x, ImpactShakeOffset.y, 0f);
        // ★1028 特寫結束、還原的過渡也走完了，才把鏡頭阻尼還回去（還原途中維持 0，鏡頭不會拖在後面）
        if (_overrideFollowTuned && !isOverridden && !_blendActive) EndOverrideFollowTuning();
    }

    // ── ★1028 特寫時讓目標真的在畫面正中央 ──────────────────────────
    // 鏡頭是 CinemachineFollow 跟著這個物件：畫面中心＝這個物件的位置＋FollowOffset，而且有 PositionDamping。
    // 荒原平常設 FollowOffset x＝-3、阻尼 1（7/28「調整荒漠鏡頭移動模式」，平常跟玩家用的，保留）。
    // 特寫時：位置扣掉 FollowOffset（畫面中心＝特寫目標），阻尼暫時歸零（光球飛的時候鏡頭不落後）。
    // 另外 Main Camera 上的 SimpleCameraBounds（荒原、水下有）每幀最後會把 Y 鎖在背景正中央、把大小拉回背景高度，
    // 會蓋掉特寫的位置與大小；特寫期間把它旁路（這裡自己的 GetClampedX/Y 已經會夾背景範圍，不會破圖）。
    private CinemachineFollow _overrideFollow;
    private Vector3 _savedFollowDamping;
    private bool _overrideFollowTuned;
    private bool _savedFollowDampingValid;
    private bool _prevSimpleBoundsBypass;

    private CinemachineFollow GetControlledFollow()
    {
        if (cameraToControl != null) _vcam = cameraToControl;
        else if (_vcam == null) _vcam = Object.FindFirstObjectByType<CinemachineCamera>();
        return _vcam != null ? _vcam.GetComponent<CinemachineFollow>() : null;
    }

    private void BeginOverrideFollowTuning()
    {
        if (_overrideFollowTuned) return;
        _overrideFollowTuned = true;

        _prevSimpleBoundsBypass = SimpleCameraBounds.isBypassed;
        SimpleCameraBounds.isBypassed = true;

        _overrideFollow = GetControlledFollow();
        _savedFollowDampingValid = false;
        if (_overrideFollow != null)
        {
            Unity.Cinemachine.TargetTracking.TrackerSettings ts = _overrideFollow.TrackerSettings;
            _savedFollowDamping = ts.PositionDamping;
            _savedFollowDampingValid = true;
            ts.PositionDamping = Vector3.zero;
            _overrideFollow.TrackerSettings = ts;
        }
    }

    private void EndOverrideFollowTuning()
    {
        if (!_overrideFollowTuned) return;
        if (_overrideFollow != null && _savedFollowDampingValid)
        {
            Unity.Cinemachine.TargetTracking.TrackerSettings ts = _overrideFollow.TrackerSettings;
            ts.PositionDamping = _savedFollowDamping;
            _overrideFollow.TrackerSettings = ts;
        }
        SimpleCameraBounds.isBypassed = _prevSimpleBoundsBypass;
        _overrideFollow = null;
        _savedFollowDampingValid = false;
        _overrideFollowTuned = false;
    }

    /// <summary>CinemachineFollow 的 XY 偏移（畫面中心相對這個物件的位置）；沒有就是 0。</summary>
    private Vector2 GetFollowOffsetXY()
    {
        CinemachineFollow f = _overrideFollow != null ? _overrideFollow : GetControlledFollow();
        return f != null ? new Vector2(f.FollowOffset.x, f.FollowOffset.y) : Vector2.zero;
    }

    private void OnDisable()
    {
        EndOverrideFollowTuning();   // 換場景／停用時把阻尼還回去
    }

    void UpdatePositionCore()
    {
        if (targetToFollow == null)
        {
            FindTarget();
            if (targetToFollow == null) return;
        }

        Vector3 playerPos = targetToFollow.position;
        float playerY = playerPos.y;

        Bounds? activeFallingBounds = GetActiveFallingBounds(playerPos);
        CameraMode targetMode;

        if (isOverridden && overrideTarget != null)
        {
            targetMode = CameraMode.CinematicOverride;
        }
        else if (activeFallingBounds.HasValue)
        {
            targetMode = CameraMode.Falling;
        }
        else
        {
            targetMode = CameraMode.Mario;
        }

        if (targetMode != currentMode)
        {
            currentMode = targetMode;

            // ★1012 鏡頭模式切換（例如墜落通道 → 廢墟）原本是瞬間對齊，畫面會跳一下。
            //   記下切換前的位置與大小，切換完再用 BeginBlend 慢慢混過去（混的過程每幀都夾背景範圍，不會破圖）。
            Vector3 switchFromPos = transform.position;
            float switchFromOrtho = CurrentOrtho();

            if (targetMode == CameraMode.Mario)
            {
                ReacquireMarioCamera(playerPos);
                BeginModeSwitchBlend(switchFromPos, switchFromOrtho);
                return;
            }
            else if (targetMode == CameraMode.Falling)
            {
                if (_vcam != null) _vcam.PreviousStateIsValid = false;
                ApplyFallingModePosition(activeFallingBounds.Value, playerPos, true);
                // ★1120 場景剛開始就在墜落（廢墟開場）：直接到位，不從開場的天空位置（藍屏）慢慢混過來
                if (Time.timeSinceLevelLoad > 1f) BeginModeSwitchBlend(switchFromPos, switchFromOrtho);
                return;
            }
        }

        switch (currentMode)
        {
            case CameraMode.CinematicOverride:
                StepBoulderWeightOffset(false);   // ★1001 演出模式：下沉量平滑歸零，絕不疊在特寫上
                Vector3 overridePos = overrideTarget.position;
                float cinematicOrtho = overrideOrthoSize > 0f ? overrideOrthoSize : currentOrthoSize;
                cinematicOrtho = FitOrthoToBackground(cinematicOrtho, overridePos);   // 放大倍率不能大過背景
                if (overrideOrthoSize > 0f) ApplyOrthoSize(cinematicOrtho);
                float cinematicX = GetClampedX(overridePos.x, cinematicOrtho, overridePos.y);
                float cinematicY = GetClampedY(overridePos.y, cinematicOrtho, overridePos);
                // ★1028 上面算的是「畫面中心」；鏡頭實際在這個物件＋FollowOffset，所以扣回去，特寫目標才會在正中央
                Vector2 followOff = GetFollowOffsetXY();
                transform.position = new Vector3(cinematicX - followOff.x, cinematicY - followOff.y, 0f);
                break;

            case CameraMode.Falling:
                StepBoulderWeightOffset(false);   // ★1001 墜落模式：同上，不套用下沉
                if (activeFallingBounds.HasValue)
                {
                    ApplyFallingModePosition(activeFallingBounds.Value, playerPos, false);
                }
                break;

            case CameraMode.Mario:
            default:
                BackgroundZone currentZone = GetCurrentZone(playerY);

                if (currentZone != _lastZone)
                {
                    _lastZone = currentZone;
                    ReinitializeCameraForZone(currentZone, playerPos);
                    return;
                }

                if (_hasLastPlayerPos)
                {
                    float distMoved = Vector3.Distance(playerPos, _lastPlayerPos);
                    if (distMoved > 10f)
                    {
                        ReinitializeCameraForZone(currentZone, playerPos);
                        return;
                    }
                }
                _lastPlayerPos = playerPos;
                _hasLastPlayerPos = true;

                float clampedX = GetClampedX(playerPos.x + AmbientLookOffset.x, currentOrthoSize, playerY);
                _panelTopCapY = GetPanelTopCapY(currentZone, clampedX);
                UpdateMarioTargetY(currentZone, playerPos);

                // ★1001 巨石重量回饋：在既有的 currentTargetY 之上疊一層「只影響 Y」的下沉量。
                //   currentTargetY 本身（含 verticalFollow 的上下界夾制）完全沒有被改寫，
                //   X 的 clamp、orthoSize、Falling／CinematicOverride 模式都不受影響。
                float marioY = currentTargetY + StepBoulderWeightOffset(true) + AmbientLookOffset.y;

                // 不讓下沉量突破既有的垂直邊界（與 UpdateMarioTargetY 用的是同一組界線）
                if (verticalFollowActive)
                {
                    float halfH = currentOrthoSize;
                    float loY = verticalFollowMinY + halfH;
                    float hiY = verticalFollowMaxY - halfH;
                    if (loY <= hiY) marioY = Mathf.Clamp(marioY, loY, hiY);
                }
                // 保險：畫面上緣絕不超出鏡頭目前涵蓋到的背景圖（平常已經在 UpdateMarioTargetY 裡平滑處理過了）
                marioY = Mathf.Min(marioY, _panelTopCapY);

                transform.position = new Vector3(clampedX, marioY, 0f);

                ApplyOrthoSize(currentOrthoSize);
                break;
        }
    }

    [Header("★1115 墜落鏡頭")]
    [Tooltip("上下相連的墜落背景圖合併成一個範圍給鏡頭用，鏡頭才能連續跟著主角、不會換張時整頁跳。取消勾選＝回到原本只看單張")]
    public bool mergeStackedFallingBackgrounds = true;

    [Tooltip("打勾＝編輯器裡廢墟每秒印一大段 [RuinsCamera] 鏡頭邊界數字（除錯用，會把 Console 洗滿）。預設關")]
    public bool verboseRuinsCameraLog = false;

    /// <summary>把跟 fb 左右對得上、上下相接或重疊的墜落背景一路併起來（只用來算鏡頭 Y 的上下界）。</summary>
    private Bounds MergeStackedFallingBounds(Bounds fb)
    {
        Bounds merged = fb;
        bool changed = true;
        int guard = 0;
        while (changed && guard++ < 16)
        {
            changed = false;
            for (int i = 0; i < _fallingBoundsList.Count; i++)
            {
                Bounds b = _fallingBoundsList[i];
                bool sameColumn = Mathf.Abs(b.center.x - merged.center.x) < Mathf.Max(2f, merged.extents.x * 0.25f);
                bool touches = b.min.y <= merged.max.y + 0.6f && b.max.y >= merged.min.y - 0.6f;
                bool already = b.min.y >= merged.min.y - 0.01f && b.max.y <= merged.max.y + 0.01f;
                if (sameColumn && touches && !already)
                {
                    merged.Encapsulate(b);
                    changed = true;
                }
            }
        }
        return merged;
    }

    private void ApplyFallingModePosition(Bounds fb, Vector3 playerPos, bool instant)
    {
        float camX = fb.center.x;

        float aspect = (_mainCam != null && _mainCam.aspect > 0.1f) ? _mainCam.aspect : (16f / 9f);
        float shaftHalfWidth = fb.extents.x;
        float desiredOrtho = Mathf.Clamp(shaftHalfWidth / aspect, 10f, 18f) * Mathf.Clamp(fallingOrthoScale, 0.4f, 1f);

        bool firstCallThisFrame = _fallCamFrame != Time.frameCount;   // UpdatePosition 一幀會跑兩次（Update＋LateUpdate），平滑只推進一次
        if (instant || !Application.isPlaying)
        {
            currentOrthoSize = desiredOrtho;
            _fallCamVel = 0f;
        }
        else if (firstCallThisFrame)
        {
            currentOrthoSize = Mathf.Lerp(currentOrthoSize, desiredOrtho, 1f - Mathf.Exp(-6f * Time.deltaTime));
        }

        float targetY = playerPos.y + fallingCameraYOffset;
        float halfHeight = currentOrthoSize;
        // ★1115 墜落背景是好幾張圖上下疊起來，原本鏡頭只被關在「主角目前那一張」裡；每一張剛好等於一個畫面高，
        //   結果鏡頭在每張裡完全不動、主角從畫面頂掉到底，換張時鏡頭整頁瞬間跳（實測一次跳 12 公尺、一次 20 公尺）。
        //   改成把上下相連的幾張合併起來算範圍，鏡頭就能連續跟著主角。
        Bounds yb = mergeStackedFallingBackgrounds ? MergeStackedFallingBounds(fb) : fb;
        float minY = yb.min.y + halfHeight;
        float maxY = yb.max.y - halfHeight;
        // ★1120 畫面上緣不超過 connect_0 (1) 的上緣（不照到上面沒有背景的藍色）
        float lockTop = FallTopLockY();
        if (!float.IsInfinity(lockTop)) maxY = Mathf.Min(maxY, lockTop - halfHeight);

        if (minY <= maxY)
        {
            targetY = Mathf.Clamp(targetY, minY, maxY);
        }
        else
        {
            targetY = yb.center.y;
        }

        if (instant || !Application.isPlaying)
        {
            currentTargetY = targetY;
        }
        else
        {
            // ★1012 原本「差距 >4 米就換成 28、否則 18」的追法，高速下掉時差距在 4 米上下來回跨過門檻，
            //   追的速度一直切換，鏡頭一頓一頓。改成 SmoothDamp：單一連續的追法，沒有門檻，落後量穩定。
            if (firstCallThisFrame)
            {
                currentTargetY = Mathf.SmoothDamp(currentTargetY, targetY, ref _fallCamVel, Mathf.Max(0.01f, fallingSmoothTime), Mathf.Infinity, Time.deltaTime);
                _fallCamFrame = Time.frameCount;
            }
        }

        transform.position = new Vector3(camX, currentTargetY, 0f);
        _lastPlayerPos = playerPos;
        _hasLastPlayerPos = true;

        ApplyOrthoSize(currentOrthoSize);
    }

    /// <summary>取得該層原本設定的固定 Y 高度</summary>
    private float GetZoneFixedY(BackgroundZone zone)
    {
        switch (zone)
        {
            case BackgroundZone.UpperCastle: return upperZoneFixedY;
            case BackgroundZone.Sky: return skyZoneFixedY;
            case BackgroundZone.Ruins: return ruinedZoneFixedY;
            case BackgroundZone.Desert: return desertFixedY;
        }
        return currentTargetY;
    }

    /// <summary>
    /// Mario 模式的 Y 軸決策：
    /// 沒有垂直跟隨區時維持本層固定高度（原本行為完全不變）；
    /// 進入垂直跟隨區時改為跟隨玩家，並夾在該區指定的上下邊界內；離開時平滑回到固定高度。
    /// </summary>
    /// <summary>
    /// ★1001 巨石重量回饋：推進並回傳這一幀要疊加的 Y 偏移（恆 ≤ 0）。
    ///
    /// 觸發條件刻意要求「兩個都成立」，避免會議需求裡列的那幾種誤觸發：
    ///   1. RollingRockVisual.ActivelyPushed != null 且 IsBeingPushedByPlayer
    ///      ＝ 巨石自己回報「玩家有輸入、方向朝我、就在我旁邊、而且站在地上」。
    ///        所以「巨石自己滑動」「被別的東西撞到」「Reset」「場景載入」都不算，
    ///        推 square_rock 之類的普通 Pushable 也不算（那是另一個物件，沒有這支腳本）。
    ///   2. 巨石的水平速度 > boulderCameraMinSpeed
    ///      ＝ 排除「貼著石頭頂住但石頭沒動」的情況。
    /// 玩家跳起來時 RollingRockVisual 自己的 !isGrounded 分支會把狀態清掉，所以不會殘留下沉。
    ///
    /// allowSink = false 時只做「平滑歸零」，用在 Falling／CinematicOverride 模式。
    /// 用 frameCount 擋住重複推進：UpdatePosition() 在 Update() 與 LateUpdate() 各被呼叫一次，
    /// 不擋的話同一幀會跑兩次 deltaTime，平滑速度會變成兩倍。
    /// </summary>
    private float StepBoulderWeightOffset(bool allowSink)
    {
        if (!enableBoulderCameraWeightFeedback)
        {
            _boulderWeightOffsetY = 0f;
            return 0f;
        }

        if (_boulderWeightFrame == Time.frameCount) return _boulderWeightOffsetY;
        _boulderWeightFrame = Time.frameCount;

        bool pushing = allowSink
                       && RollingRockVisual.ActivelyPushed != null
                       && RollingRockVisual.ActivelyPushed.IsBeingPushedByPlayer
                       && RollingRockVisual.ActivelyPushedSpeedAbs > boulderCameraMinSpeed;

        float target = pushing ? -Mathf.Abs(boulderCameraDownOffset) : 0f;
        float speed = pushing ? boulderCameraSinkSpeed : boulderCameraRecoverSpeed;

        _boulderWeightOffsetY = Mathf.Lerp(_boulderWeightOffsetY, target,
                                           1f - Mathf.Exp(-Mathf.Max(0.01f, speed) * Time.deltaTime));
        if (Mathf.Abs(_boulderWeightOffsetY) < 0.0005f) _boulderWeightOffsetY = 0f;
        return _boulderWeightOffsetY;
    }

    private void UpdateMarioTargetY(BackgroundZone zone, Vector3 playerPos)
    {
        float zoneFixedY = GetZoneFixedY(zone);

        if (!verticalFollowActive)
        {
            if (Mathf.Abs(currentTargetY - zoneFixedY) < 0.01f || !Application.isPlaying)
            {
                currentTargetY = zoneFixedY;
            }
            else
            {
                // 離開垂直跟隨區：平滑滑回本層固定高度，不要瞬間跳回去
                currentTargetY = Mathf.Lerp(currentTargetY, zoneFixedY, Time.deltaTime * verticalFollowSpeed);
            }
            return;
        }

        float desiredY = playerPos.y + verticalFollowYOffset;

        // 夾在這個區域指定的上下邊界內（扣掉半個畫面高度，確保鏡頭視野不會超出背景圖露出破圖）
        float halfHeight = currentOrthoSize;
        float lo = verticalFollowMinY + halfHeight;
        float hi = verticalFollowMaxY - halfHeight;
        if (lo <= hi)
        {
            desiredY = Mathf.Clamp(desiredY, lo, hi);
        }
        else
        {
            // 區域高度比鏡頭視野還小：直接置中，避免上下抖動
            desiredY = (verticalFollowMinY + verticalFollowMaxY) * 0.5f;
        }

        // ★1027 背景板上緣：鏡頭還照得到左邊較矮的背景時，先停在那個高度，不露出背景外的空白；
        //   等鏡頭往右移、只剩較高的背景時，上限解除，鏡頭照原本的平滑速度慢慢升上去（不會一下子跳）
        if (_panelTopCapY < float.MaxValue)
            desiredY = Mathf.Min(desiredY, _panelTopCapY - Mathf.Max(0f, AmbientLookOffset.y));

        currentTargetY = Application.isPlaying
            ? Mathf.Lerp(currentTargetY, desiredY, Time.deltaTime * verticalFollowSpeed)
            : desiredY;
    }

    /// <summary>★1027 鏡頭中心 X 在 camX 時，鏡頭中心 Y 最高能到哪（畫面上緣貼齊涵蓋到的背景圖裡最矮的那張）。</summary>
    private float GetPanelTopCapY(BackgroundZone zone, float camX)
    {
        if (!enableHorizontalBoundaryClamp || isDesertScene || zone != BackgroundZone.Ruins) return float.MaxValue;
        float aspect = (_mainCam != null && _mainCam.aspect > 0.1f) ? _mainCam.aspect : (16f / 9f);
        if (!TryGetRuinPanelVerticalBounds(new Vector3(camX, 0f, 0f), currentOrthoSize * aspect, out float minY, out float maxY)) return float.MaxValue;
        if (maxY >= float.MaxValue * 0.5f || maxY - minY < currentOrthoSize * 2f - 0.5f) return float.MaxValue;   // 背景比畫面還矮就不管（交給原本的邏輯）
        return maxY - currentOrthoSize;
    }

    /// <summary>取得該層手動指定的左右邊界背景圖設定（未指定時回傳 null）</summary>
    private ZoneBoundaryBackgrounds GetExplicitBoundaryFor(BackgroundZone zone)
    {
        ZoneBoundaryBackgrounds b = null;
        switch (zone)
        {
            case BackgroundZone.UpperCastle: b = upperZoneBoundaryBackgrounds; break;
            case BackgroundZone.Sky: b = skyZoneBoundaryBackgrounds; break;
            case BackgroundZone.Ruins: b = ruinsZoneBoundaryBackgrounds; break;
            case BackgroundZone.Desert: b = desertZoneBoundaryBackgrounds; break;
        }
        return (b != null && b.IsValid) ? b : null;
    }

    /// <summary>★1207 讀背景圖（SpriteRenderer 或 Collider）現在的左右邊界；物件不見或被關掉回傳 false。</summary>
    private static bool TryGetLiveBoundsX(Component c, out float minX, out float maxX)
    {
        minX = maxX = 0f;
        if (c == null) return false;
        if (c is Renderer r && r.enabled && r.gameObject.activeInHierarchy) { minX = r.bounds.min.x; maxX = r.bounds.max.x; return true; }
        if (c is Collider col && col.enabled && col.gameObject.activeInHierarchy) { minX = col.bounds.min.x; maxX = col.bounds.max.x; return true; }
        return false;
    }

    private float GetClampedX(float rawX, float orthoSize, float playerY)
    {
        if (!enableHorizontalBoundaryClamp) return rawX;

        float minBoundX = float.MinValue;
        float maxBoundX = float.MaxValue;

        BackgroundZone zone = GetCurrentZone(playerY);

        // ★ 最優先：手動指定的左右邊界背景圖，每幀即時讀取實際 Renderer 邊界。
        //   因為是即時讀取，背景被 ParallaxGroup 移動時邊界會跟著一起移動，
        //   不會再發生「邊界是舊快取、背景卻已經滑走」造成的破圖。
        ZoneBoundaryBackgrounds explicitBounds = GetExplicitBoundaryFor(zone);
        if (explicitBounds != null)
        {
            minBoundX = explicitBounds.leftMost.bounds.min.x;
            maxBoundX = explicitBounds.rightMost.bounds.max.x;
        }
        else if (isDesertScene)
        {
            minBoundX = _desertMinX;
            maxBoundX = _desertMaxX;
            // ★1207 即時讀最左／最右那張背景（跟著視差移動），不用計算當下的舊數字
            if (TryGetLiveBoundsX(_desertLeftBg, out float liveMin, out _)) minBoundX = liveMin;
            if (TryGetLiveBoundsX(_desertRightBg, out _, out float liveMax)) maxBoundX = liveMax;
        }
        else
        {
            if (playerY >= upperZoneThresholdY)
            {
                minBoundX = _upperMinX;
                maxBoundX = _upperMaxX;
            }
            else if (playerY > ruinedZoneThresholdY)
            {
                minBoundX = _skyMinX;
                maxBoundX = _skyMaxX;
            }
            else
            {
                // 廢墟層：使用穩定的全關卡背景邊界（與 Parallax 即時位移解耦）
                minBoundX = _ruinMinX;
                maxBoundX = _ruinMaxX;
            }
        }

        if (minBoundX >= maxBoundX || minBoundX <= float.MinValue + 100f)
        {
            CalculateUnifiedBackgroundBounds();
            return rawX;
        }

        float aspect = (_mainCam != null && _mainCam.aspect > 0.1f) ? _mainCam.aspect : (16f / 9f);
        float halfWidth = orthoSize * aspect;

        float minCamX = minBoundX + halfWidth + boundaryInsetX;
        float maxCamX = maxBoundX - halfWidth - boundaryInsetX;

        float finalCameraX = rawX;
        if (minCamX <= maxCamX)
        {
            finalCameraX = Mathf.Clamp(rawX, minCamX, maxCamX);
        }
        else
        {
            finalCameraX = Mathf.Clamp(rawX, minBoundX, maxBoundX);
        }

        #if UNITY_EDITOR
        // ★1115 這段每秒洗 9 行 Console，會把真正的警告淹掉：加開關，預設關（要看廢墟鏡頭邊界時勾 verboseRuinsCameraLog）
        if (verboseRuinsCameraLog && !isDesertScene && playerY <= ruinedZoneThresholdY && Time.frameCount % 60 == 0)
        {
            Debug.Log($"[RuinsCamera]\nPlayerX = {rawX:F2}\nRawCameraX = {rawX:F2}\nBackgroundMinX = {minBoundX:F2}\nBackgroundMaxX = {maxBoundX:F2}\nHalfWidth = {halfWidth:F2}\nMinCameraX = {minCamX:F2}\nMaxCameraX = {maxCamX:F2}\nFinalCameraX = {finalCameraX:F2}");
        }
        #endif

        return finalCameraX;
    }

    // 廢墟背景面板（tag = RuinedBackground 的 SpriteRenderer）。只在特寫開始時掃一次場景，之後每幀只讀 bounds，
    // 因為背景會被 Parallax 移動，bounds 必須即時讀。
    // 刻意「只認 RuinedBackground」：tag 是 Background 的雲、視差層、遠景不是鏡頭該貼合的邊界，
    // 把它們算進去會讓上限被撐高，鏡頭就會追著光球飄出真正的背景。
    private readonly List<SpriteRenderer> _ruinPanels = new List<SpriteRenderer>();

    private void RefreshRuinPanels()
    {
        _ruinPanels.Clear();
        SpriteRenderer[] srs = Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None);
        foreach (var sr in srs)
        {
            if (sr == null || !sr.enabled || !sr.gameObject.CompareTag("RuinedBackground")) continue;
            Bounds b = sr.bounds;
            if (b.size.x < 0.5f || b.size.y < 0.5f) continue;
            _ruinPanels.Add(sr);
        }
    }

    /// <summary>
    /// 鏡頭視野（以 focusPos 為中心、半寬 halfWidth）碰到的廢墟背景面板，取「交集」的上下緣。
    /// 用交集而不是聯集：面板交界處若有一塊比較矮，鏡頭就以矮的為準，永遠不會拍到沒有背景的地方。
    /// </summary>
    private bool TryGetRuinPanelVerticalBounds(Vector3 focusPos, float halfWidth, out float minY, out float maxY)
    {
        minY = float.MinValue;
        maxY = float.MaxValue;
        if (_ruinPanels.Count == 0) RefreshRuinPanels();

        float viewMinX = focusPos.x - halfWidth;
        float viewMaxX = focusPos.x + halfWidth;
        bool found = false;

        for (int i = 0; i < _ruinPanels.Count; i++)
        {
            SpriteRenderer sr = _ruinPanels[i];
            if (sr == null || !sr.enabled) continue;
            Bounds b = sr.bounds;
            if (b.max.x < viewMinX || b.min.x > viewMaxX) continue;

            minY = Mathf.Max(minY, b.min.y);
            maxY = Mathf.Min(maxY, b.max.y);
            found = true;
        }

        return found;
    }

    /// <summary>特寫的鏡頭大小不能大過背景本身：視野比背景還高就沒有任何位置不穿圖，所以自動縮到剛好貼合。</summary>
    private float FitOrthoToBackground(float requestedOrtho, Vector3 focusPos)
    {
        if (!enableHorizontalBoundaryClamp || isDesertScene) return requestedOrtho;
        if (GetCurrentZone(focusPos.y) != BackgroundZone.Ruins) return requestedOrtho;

        float aspect = (_mainCam != null && _mainCam.aspect > 0.1f) ? _mainCam.aspect : (16f / 9f);
        if (!TryGetRuinPanelVerticalBounds(focusPos, requestedOrtho * aspect, out float minY, out float maxY)) return requestedOrtho;
        if (minY >= maxY) return requestedOrtho;

        return Mathf.Max(1f, Mathf.Min(requestedOrtho, (maxY - minY) * 0.5f));
    }

    private float ClampCameraYToBounds(float rawY, float orthoSize, float minBoundY, float maxBoundY)
    {
        float minCamY = minBoundY + orthoSize;
        float maxCamY = maxBoundY - orthoSize;
        return minCamY <= maxCamY
            ? Mathf.Clamp(rawY, minCamY, maxCamY)
            : (minBoundY + maxBoundY) * 0.5f;
    }

    private float GetClampedY(float rawY, float orthoSize, Vector3 targetPosition)
    {
        if (!enableHorizontalBoundaryClamp) return rawY;

        float minBoundY = float.MinValue;
        float maxBoundY = float.MaxValue;
        BackgroundZone zone = GetCurrentZone(targetPosition.y);
        ZoneBoundaryBackgrounds explicitBounds = GetExplicitBoundaryFor(zone);

        if (zone == BackgroundZone.Ruins && !isDesertScene)
        {
            float aspect = (_mainCam != null && _mainCam.aspect > 0.1f) ? _mainCam.aspect : (16f / 9f);
            if (TryGetRuinPanelVerticalBounds(targetPosition, orthoSize * aspect, out minBoundY, out maxBoundY)
                && minBoundY < maxBoundY)
            {
                return ClampCameraYToBounds(rawY, orthoSize, minBoundY, maxBoundY);
            }
            minBoundY = float.MinValue;
            maxBoundY = float.MaxValue;
        }

        if (explicitBounds != null)
        {
            Bounds b = explicitBounds.leftMost.bounds;
            b.Encapsulate(explicitBounds.rightMost.bounds);
            minBoundY = b.min.y;
            maxBoundY = b.max.y;
        }
        else if (isDesertScene)
        {
            minBoundY = _desertMinY;
            maxBoundY = _desertMaxY;
        }
        else
        {
            switch (zone)
            {
                case BackgroundZone.UpperCastle:
                    minBoundY = _upperMinY;
                    maxBoundY = _upperMaxY;
                    break;
                case BackgroundZone.Sky:
                    minBoundY = _skyMinY;
                    maxBoundY = _skyMaxY;
                    break;
                case BackgroundZone.Ruins:
                    minBoundY = _ruinMinY;
                    maxBoundY = _ruinMaxY;
                    break;
            }
        }

        if (minBoundY >= maxBoundY || minBoundY <= float.MinValue + 100f)
        {
            CalculateUnifiedBackgroundBounds();
            return rawY;
        }

        return ClampCameraYToBounds(rawY, orthoSize, minBoundY, maxBoundY);
    }

    private void ApplyOrthoSize(float size)
    {
        _appliedOrtho = size;
        RawApplyOrtho(size);
    }

    private void RawApplyOrtho(float size)
    {
        if (cameraToControl != null) _vcam = cameraToControl;
        else if (_vcam == null) _vcam = Object.FindFirstObjectByType<CinemachineCamera>();
        if (_vcam != null)
        {
            _vcam.Lens.OrthographicSize = size;
        }

        if (_mainCam == null) _mainCam = Camera.main;
        if (_mainCam != null)
        {
            _mainCam.orthographicSize = size;
        }
    }

    private void RetargetCinemachineCameras()
    {
        if (cameraToControl != null)
        {
            SetTrackingTarget(cameraToControl);
            return;
        }

        if (!retargetAllCinemachineCameras) return;

        var vcams = Object.FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None);
        foreach (var vcam in vcams)
        {
            SetTrackingTarget(vcam);
        }
    }

    private void SetTrackingTarget(CinemachineCamera vcam)
    {
        if (vcam == null) return;

        var target = vcam.Target;
        target.TrackingTarget = transform;
        target.LookAtTarget = transform;
        target.CustomLookAtTarget = true;
        vcam.Target = target;
    }
}
