using UnityEngine;
using System.Collections;

public enum BirdBehavior { DirectPlayer, PlayerOffset, HomingPlayer }
public enum BirdTriggerMode { Both, DistanceDetection, TriggerZoneOrCollisionOnly }

/// <summary>
/// 個別鳥類敵人控制器：
/// 1. 每隻鳥為完全獨立的 AI 實例，各自維護狀態機 (Idle, Warning, Diving, Stuck, Bounced)。
/// 2. 支援距離感應 (DistanceDetection) 與專屬碰撞觸發 (TriggerZoneOrCollisionOnly)，一隻鳥被驚動絕不干擾其他鳥！
/// 3. 相容 living birds 的動畫控制器 (flying, worried, landing, die)。
/// 4. 待機時各自分散進行有機 3D 浮動與微盤旋，不全體盯著玩家，呈現逼真生態感。
/// </summary>
public class IndividualBirdEnemy : MonoBehaviour, IResettable
{
    [Header("獨立攻擊觸發模式 (Individual Attack Trigger)")]
    [Tooltip("此鳥的觸發機制：Both(兩者皆可，預設)、DistanceDetection(距離感應)、TriggerZoneOrCollisionOnly(僅靠碰撞/專屬區域觸發)")]
    public BirdTriggerMode triggerMode = BirdTriggerMode.Both;

    [Tooltip("是否在玩家進入範圍時自動引爆俯衝攻擊？(若關閉則只依靠碰撞/專屬TriggerZone)")]
    public bool autoDetectPlayer = true;

    [Tooltip("自動偵測玩家的攻擊距離 (米，預設 12)")]
    public float detectionRange = 12f;

    [Header("鳥類敵人類型與移動")]
    [Tooltip("此隻鳥的俯衝行為類型：DirectPlayer(直撲玩家當下位置，可閃避)、PlayerOffset(偏移攻擊)、HomingPlayer(動態追蹤)")]
    public BirdBehavior behaviorType = BirdBehavior.DirectPlayer;

    [Tooltip("【已不使用】舊版斜向高速俯衝的速度（場景裡每隻鳥存 12）。1015 起攻擊改成「水平對準＋垂直慢速下降」，改用下面兩個參數。欄位保留只是為了不動到場景序列化。")]
    public float diveSpeed = 9.8f;

    [Header("★1015 垂直慢速墜落（雷霆戰機式慢速彈幕；DesertBeatDirector 會統一覆蓋）")]
    [Tooltip("下降階段的垂直速度 (公尺/秒)，世界座標垂直向下。3＝玩家有充足時間看、時間躲")]
    public float diveDescentSpeed = 3f;
    [Tooltip("下降前水平移到落點正上方的最高速度 (公尺/秒)，會平滑加速。前搖時間內進行，距離太遠就延長到到位為止。不建議超過 10，太快會像橫越畫面")]
    public float diveAlignSpeed = 7f;

    [Tooltip("【偏移模式限定】X 軸的偏移量 (預設 3)")]
    public float targetOffset = 3f;

    [Header("時間設定")]
    [Tooltip("發出聲音警報到開始俯衝的時間 (秒，預設 1.5)")]
    public float warningDuration = 1.5f;

    [Tooltip("撞擊地面後卡住停留的時間 (秒，預設 5)")]
    public float stuckDuration = 5f;

    [Tooltip("卡住後漸暗消失的時間 (秒，預設 1)")]
    public float fadeDuration = 1f;

    [Header("動畫控制 (對應 living birds 的真實動畫 State 名稱)")]
    [Tooltip("待機/盤旋動畫名稱 (預設 flying)")]
    public string idleAnimName = "flying";

    [Tooltip("警報/準備俯衝動畫名稱 (預設 worried)")]
    public string warningAnimName = "worried";

    [Tooltip("高速俯衝動畫名稱 (預設 flying)")]
    public string diveAnimName = "flying";

    [Tooltip("撞地卡住動畫名稱 (預設 landing)")]
    public string stuckAnimName = "landing";

    [Tooltip("被護盾彈飛/死亡動畫名稱 (預設 die)")]
    public string dieAnimName = "die";

    [Header("護盾反彈控制 (可在 Inspector 100% 精確掌控)")]
    [Tooltip("反彈向後距離 (米，預設 2.5 米)")]
    public float bounceDistance = 2.5f;

    [Tooltip("反彈拋物線弧度高度 (米，預設 1.2 米)")]
    public float bounceHeight = 1.2f;

    [Tooltip("反彈飛行總時間 (秒，預設 0.6 秒)")]
    public float bounceDuration = 0.6f;

    [Tooltip("反彈旋轉角度 (度，預設 180 度)")]
    public float bounceSpinAngle = 180f;

    [Header("3D 空中 8 字巡航與盤旋 (3D Figure-8 Hover & Patrol)")]
    [Tooltip("是否啟用空中待機時的自然漂浮與 8 字巡航？(預設開啟)")]
    public bool enableIdleHover = true;

    [Header("軌跡尺寸與頻率 (Scale & Speed)")]
    [Tooltip("水平左右滑翔巡航半徑 (米，預設 2.2，在正交鏡頭下左右滑翔清晰流暢)")]
    public float patrolRadiusX = 2.2f;

    [Tooltip("垂直上下呼吸與 8 字起伏高度 (米，預設 0.6)")]
    public float hoverAmplitudeY = 0.6f;

    [Tooltip("前後 3D 環形深度半徑 (米，預設 0.35)")]
    public float patrolRadiusZ = 0.35f;

    [Tooltip("巡航飛行速度/頻率 (預設 0.9)")]
    public float hoverFrequency = 0.9f;

    [Header("飛行形態與姿態 (Flight Morphology)")]
    [Tooltip("8 字型軌跡強度 (0 = 單純左右滑翔，0.5 = 橢圓弧線，1.0 = 完整經典 8 字 (∞) 盤旋，預設 1.0)")]
    [Range(0f, 1f)]
    public float figureEightStrength = 1.0f;

    [Tooltip("微風氣流擾動強度 (0~1，預設 0.15，保持鳥群秩序)")]
    [Range(0f, 1f)]
    public float noiseStrength = 0.15f;

    [Tooltip("迎風轉彎時的自然側傾角 (Banking Tilt，度數，預設 10.0 度)")]
    public float maxBankingAngle = 10.0f;

    [Tooltip("位置平滑過渡速度 (預設 5.0)")]
    public float hoverSmoothSpeed = 5.0f;

    [Tooltip("飛行轉向平滑速度 (預設 4.0)")]
    public float rotationSmoothSpeed = 4.0f;

    [Header("地面與環境偵測")]
    [Tooltip("地面的 Tag (預設 Floor，自動支援 Floor, Ground, Terrain)")]
    public string groundTag = "Floor";

    [Header("音效設定")]
    [Tooltip("俯衝前發出的叫聲音效 (若為空自動載入 crow1.wav)")]
    public AudioClip warningClip;
    [Tooltip("高速俯衝飛行的振翅音效 (若為空自動載入 鳥振翅1.mp3)")]
    public AudioClip flapClip;

    private AudioSource audioSource;
    private Rigidbody rb;
    private Animator animator;
    private SpriteRenderer spriteRenderer;
    private Renderer meshRenderer;
    
    [Header("🔴 攻擊前搖與路徑預告 (Telegraph)")]
    [Tooltip("警戒期間顯示紅色攻擊路徑：先亮路徑再俯衝。路徑鎖定「發現玩家當下」的方向，之後不再追蹤")]
    public bool showAttackTelegraph = false;   // ★1029 紅線預告全面取消（改用姿勢預告＋落點影子）

    [Tooltip("紅色路徑顏色")]
    public Color telegraphColor = new Color(1f, 0.25f, 0.2f, 0.9f);

    [Tooltip("路徑線寬")]
    public float telegraphWidth = 0.18f;

    [Tooltip("路徑越過鎖定點再延伸多遠（表示牠會衝過頭）")]
    public float telegraphOvershoot = 12f;

    [Tooltip("前搖期間讓鳥本體先轉向鎖定的攻擊方向。紅線關掉後，玩家仍可靠鳥頭/身體角度猜落點。")]
    public bool showAttackAngleCue = true;

    [Tooltip("鳥轉向攻擊角度的平滑速度。")]
    [Range(1f, 30f)] public float attackAngleCueTurnSpeed = 10f;

    [Header("偵測後排隊中的提示")]
    [Tooltip("偵測到玩家、等排程器放行的這段時間（Pending），鳥不再只是原地盤旋：改成轉向玩家＋換成警戒動畫，讓玩家看得出牠已經盯上了。\n放行後才鎖定真正落點。關閉＝排隊中照舊盤旋。")]
    public bool pendingFaceTarget = true;

    private bool FacingTargetWhilePending
    {
        get { return pendingFaceTarget && currentState == BirdState.Pending && playerTrans != null && overrideTarget == null; }
    }

    private LineRenderer _telegraphLine;
    private Vector3 _lockedDiveTarget;
    private bool _hasLockedDiveTarget;

    // ★1002 Pending＝偵測到玩家但正在吹風：只記一筆「待攻擊」，風停才真正 lock-on（見 AttackCoroutine 開頭）
    private enum BirdState { Idle, Warning, Diving, Stuck, Bounced, Pending }
    private BirdState currentState = BirdState.Idle;

    private Transform playerTrans;
    private Vector3 targetPosition;
    private Vector3 diveDirection;
    private Vector3 originalPosition;
    private Quaternion originalRotation;
    private float hoverRandomOffset = 0f;
    private float postRespawnDelayTimer = 0f;
    private bool hasAttackedOrDied = false;

    private Vector3 originalScale = Vector3.one;

    // 每隻鳥生成時隨機決定一次的專屬特徵 (Runtime Individual Profile)
    private float _indivSpeedMult = 1.0f;
    private float _hoverPhase = 0f;   // ★1024 盤旋相位（累加，速度會被雜訊拉快拉慢）
    private float _indivRadiusX = 1.0f;
    private float _indivAmpY = 1.0f;
    private float _indivRadiusZ = 1.0f;
    private float _indivPhase = 0f;
    private float _noiseSeedX, _noiseSeedY;
    private Vector3 _currentHoverOffset = Vector3.zero;
    private float _lastDriftX = 0f;
    private float _currentTiltZ = 0f;

    // 攝影機視角 2D 畫面投影基準軸 (Camera Basis Vectors)
    private Vector3 _camRight = Vector3.right;
    private Vector3 _camUp = Vector3.up;
    private Vector3 _camForward = Vector3.forward;

    private void Awake()
    {
        // 核心防呆：檢查父物件層級是否已有 IndividualBirdEnemy
        // 若父層已有，子層的重複組件必須銷毀，徹底杜絕雙重圓圈與隱形分身！
        IndividualBirdEnemy parentBird = transform.parent != null ? transform.parent.GetComponentInParent<IndividualBirdEnemy>() : null;
        if (parentBird != null && parentBird != this)
        {
            Debug.LogWarning($"[鳥群防呆] 偵測到子物件 '{gameObject.name}' 與父物件 '{parentBird.name}' 重複掛載 IndividualBirdEnemy！已自動銷毀子層重複組件！");
            Destroy(this);
            return;
        }

        // 同一 GameObject 上若有多個組件也清除重複項
        IndividualBirdEnemy[] sameObjBirds = GetComponents<IndividualBirdEnemy>();
        if (sameObjBirds.Length > 1 && sameObjBirds[0] != this)
        {
            Destroy(this);
            return;
        }

        // ★1109j 每隻鳥各自的大小／亮度／拍翅節奏（含 Instantiate 出來的增援複本；Awake 先於 Start，所以 originalScale 會讀到縮放後的值）
        if (GetComponent<BirdVariation>() == null) gameObject.AddComponent<BirdVariation>();
    }

    private void Start()
    {
        rb = GetComponent<Rigidbody>();
        if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
        
        rb.useGravity = false;
        rb.isKinematic = true;
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY | RigidbodyConstraints.FreezePositionZ;

        EnsureComponents();

        // ★1109c 發光紅眼（增援複本已帶著元件，不重複加）
        if (GetComponent<BirdHostileEyes>() == null) gameObject.AddComponent<BirdHostileEyes>();

        originalPosition = transform.position;
        originalRotation = transform.rotation;
        originalScale = transform.localScale != Vector3.zero ? transform.localScale : Vector3.one;

        // 初始化攝影機基準平面與專屬漂移特徵
        UpdateCameraBasis();
        InitializeHoverProfile();

        // 預設播放待機飛行動畫 (flying)
        PlayAnim(idleAnimName);

        // ★1022 開場第一幀直接進飛行姿勢：Animator 的預設 state 是站姿 Idle，
        //   原本會從站姿淡入飛行約 0.1 秒，開場那一瞬間看起來像「站在半空中」。
        //   這裡直接跳到飛行，拍翅時間點隨機錯開，鳥群也不會整齊同步拍翅。
        foreach (Animator anim in GetComponentsInChildren<Animator>(true))
        {
            if (anim == null || !anim.isActiveAndEnabled) continue;
            AnimStateResolver.SetFlying(anim, true);
            if (AnimStateResolver.PlaySafe(anim, idleAnimName, Random.value)) anim.Update(0f);
        }
    }

    /// <summary>
    /// 動態捕獲當前攝影機視角的畫面基準向量 (Camera.right, Camera.up, Camera.forward)
    /// </summary>
    public void UpdateCameraBasis()
    {
        Camera cam = Camera.main;
        if (cam != null)
        {
            _camRight = cam.transform.right;
            _camUp = cam.transform.up;
            _camForward = cam.transform.forward;
        }
        else
        {
            _camRight = Vector3.right;
            _camUp = Vector3.up;
            _camForward = Vector3.forward;
        }
    }

    /// <summary>
    /// 初始化每隻鳥專屬的隨機漂移參數 (生成時執行一次，確保每隻鳥個體節奏與軌跡獨一無二)
    /// </summary>
    private void InitializeHoverProfile()
    {
        UpdateCameraBasis();

        // 隨機差異收斂至小範圍 (±5% ~ ±7%)，保持鳥群秩序感與同一物種的統一協調性
        _indivSpeedMult = Random.Range(0.93f, 1.07f);
        _indivRadiusX = Random.Range(0.93f, 1.07f);
        _indivAmpY = Random.Range(0.93f, 1.07f);
        _indivRadiusZ = Random.Range(0.90f, 1.10f);

        // 隨機起點相位 (每隻鳥在 8 字軌跡上的不同出發點，杜絕同步)
        _indivPhase = Random.Range(0f, Mathf.PI * 2f);
        _noiseSeedX = Random.Range(0f, 1000f);
        _noiseSeedY = Random.Range(0f, 1000f);

        _currentHoverOffset = Vector3.zero;
        _lastDriftX = 0f;
        _currentTiltZ = 0f;
    }

    private void EnsureComponents()
    {
        if (animator == null)
        {
            animator = GetComponent<Animator>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
        }

        // 強制關閉 Root Motion，防止動畫強行覆蓋或鎖定鳥的 Transform Position
        Animator[] allAnims = GetComponentsInChildren<Animator>(true);
        foreach (var a in allAnims)
        {
            if (a != null) a.applyRootMotion = false;
        }

        if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        if (meshRenderer == null) meshRenderer = GetComponentInChildren<Renderer>();

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
        }

#if UNITY_EDITOR
        if (warningClip == null)
        {
            warningClip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/living birds/sounds/crow1.wav");
        }
        if (flapClip == null)
        {
            flapClip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Music/荒漠/鳥振翅1.mp3");
        }
#endif

        // 多重搜尋策略：防止 Player 沒設 Tag 導致抓不到物件
        if (playerTrans == null)
        {
            GameObject playerObj = GameObject.FindWithTag("Player");
            if (playerObj != null)
            {
                playerTrans = playerObj.transform;
            }
            else
            {
                PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
                if (pm != null) playerTrans = pm.transform;
                else
                {
                    PlayerRespawnSystem sys = FindFirstObjectByType<PlayerRespawnSystem>();
                    if (sys != null) playerTrans = sys.transform;
                }
            }
        }
    }

    [Header("模型朝向微調 (若 FBX 模型載入時有角度偏移可在此修正)")]
    [Tooltip("模型旋轉偏移角度 (預設 0,0,0)")]
    public Vector3 modelRotationOffset = Vector3.zero;

    // ── ★1022 轉向不破圖（M：鳥群模型轉向會破圖）──────────────────
    //   鳥是側面看的模型；原本左右轉向是用 Slerp 慢慢繞過正面，中間那幾格看到的是薄片、翻面，就是破圖。
    //   改成：水平朝向一變就直接翻面（像 2D 翻面），只有同一側的俯仰、側傾才平滑；
    //   而且朝向永遠保留一點水平分量，不會變成正對鏡頭或直上直下。
    [Header("★1022 轉向不破圖")]
    [Tooltip("開＝左右朝向改變時直接翻面，不經過正面；關＝原本的平滑轉向")]
    public bool snapHorizontalFlip = true;
    [Tooltip("朝向的水平分量小於這個值時沿用上一個朝向，避免 8 字端點來回抖")]
    public float flipDeadZone = 0.08f;
    [Tooltip("朝向至少保留多少水平分量（0～1），避免模型正對鏡頭、直上或直下時看起來像薄片")]
    [Range(0.1f, 0.9f)] public float minSideComponent = 0.35f;
    private int _faceSign = 0;

    /// <summary>★1022 把「朝 dir 看」套到 transform.rotation：水平朝向翻面就直接套，同一側才平滑。</summary>
    private void FaceDirection(Vector3 dir, Vector3 up, Vector3 extraEuler, float smooth)
    {
        if (dir.sqrMagnitude < 0.0001f) return;
        if (!snapHorizontalFlip)
        {
            Quaternion plain = Quaternion.LookRotation(dir.normalized, up) * Quaternion.Euler(modelRotationOffset + extraEuler);
            transform.rotation = Quaternion.Slerp(transform.rotation, plain, Time.deltaTime * smooth);
            return;
        }
        float x = Vector3.Dot(dir, _camRight);
        float y = Vector3.Dot(dir, _camUp);
        int sgn = Mathf.Abs(x) < flipDeadZone ? _faceSign : (x >= 0f ? 1 : -1);
        if (sgn == 0) sgn = 1;
        Vector3 side = _camRight * (sgn * Mathf.Max(Mathf.Abs(x), minSideComponent)) + _camUp * y;
        if (side.sqrMagnitude < 0.0001f) side = _camRight * sgn;
        Quaternion target = Quaternion.LookRotation(side.normalized, up) * Quaternion.Euler(modelRotationOffset + extraEuler);
        if (sgn != _faceSign)
        {
            _faceSign = sgn;
            transform.rotation = target;   // 翻面：一格到位，不繞過正面
        }
        else
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, target, Time.deltaTime * smooth);
        }
    }

    // ── ★0905 荒原四拍 ─────────────────────────────────────────
    [Header("★0905 起風反應（閒置鳥當風向標）")]
    [Tooltip("前兆時全體抬高、吹風時往下風飄；鳥先動＝第二個起風前兆（Rain World：動物先知道）")]
    public bool reactToWind = true;
    [Tooltip("前兆時抬高多少（世界單位）")]
    public float windLiftHeight = 0.6f;
    [Tooltip("吹風時往下風飄多少（世界單位）")]
    public float windDriftDistance = 1.2f;

    [Header("★0905 示範俯衝（拍二第一隻：衝手套旁的地面、不打她）")]
    [Tooltip("設了就衝這個點，不衝玩家")]
    public Transform overrideTarget;
    [Tooltip("示範用：命中玩家不觸發死亡，只彈開")]
    public bool harmless = false;

    [Header("★1001 路線預判（攻擊玩家前進方向的預測位置）")]
    [Tooltip("開啟後，鳥不再瞄玩家「當下位置」，而是瞄「等牠飛到時玩家會在的位置」。\n" +
             "關掉＝完全回到原本的 DirectPlayer 行為。")]
    public bool enableRoutePrediction = true;

    [Tooltip("預判時間的倍率。\n" +
             "1.0 ＝ 精準攔截（預判時間就是「前搖 + 俯衝飛行時間」，鳥剛好在玩家抵達時到達）\n" +
             "> 1 ＝ 打得更前面（超前量），< 1 ＝ 打得偏後。\n" +
             "要更難就往上調，但紅色預告線會先亮 warningDuration 秒，玩家看得到就躲得掉。")]
    [Range(0f, 2f)]
    public float predictionTimeMultiplier = 1.0f;

    [Tooltip("預判時間下限 (秒)。太小就幾乎等於瞄當下位置")]
    [Range(0f, 1f)]
    public float minimumPredictionTime = 0.15f;

    [Tooltip("預判時間上限 (秒)。防止鳥離很遠時把攻擊點推到天邊")]
    [Range(0.1f, 3f)]
    public float maximumPredictionTime = 1.2f;

    [Tooltip("預判點最多可以離玩家目前位置多遠 (公尺)。這是最後一道保險，確保落點永遠在可反應範圍內")]
    [Range(0f, 20f)]
    public float predictionDistanceLimit = 7f;

    [Header("★1010 預判準度（微調用；DesertBeatDirector 會統一覆蓋）")]
    [Tooltip("預判攻擊中，打「剛好攔截點」的比例 (0～1)。其餘打寬鬆點。0.7＝七成很準、三成隨便")]
    [Range(0f, 1f)] public float predictionPreciseChance = 0.7f;
    [Tooltip("「很準」的攻擊相對攔截點再多（正）或少（負）幾公尺，沿玩家前進方向。0＝剛好；+1＝比剛好再前面 1 公尺")]
    public float predictionPreciseOffset = 0f;
    [Tooltip("「寬鬆」的攻擊相對攔截點的偏移範圍下限 (公尺)，沿玩家前進方向，負＝落在她身後")]
    public float predictionLooseMin = -5f;
    [Tooltip("「寬鬆」的攻擊相對攔截點的偏移範圍上限 (公尺)，正＝落在她前面")]
    public float predictionLooseMax = 5f;
    [Tooltip("俯衝命中玩家的距離 (公尺)。原本固定 1.1；稍微加大就是「剛好又稍微多一點打到」")]
    public float hitRadius = 1.1f;

    [Header("★1109 命中改看身體外框（鳥尖碰到她身體才算，不再用以腳為圓心的大圓）")]
    [Tooltip("開＝鳥尖要碰到她的身體外框（矩形）才算命中；關＝舊的圓形判定（鳥尖離玩家原點 ≤ hitRadius）")]
    public bool bodyHitTest = true;
    [Tooltip("身體外框半寬（公尺）。她的剪影約寬 1.9 公尺，中心取模型外框中心")]
    public float bodyHalfWidth = 0.9f;
    [Tooltip("身體外框半高（公尺）。她的剪影約高 2.8 公尺")]
    public float bodyHalfHeight = 1.4f;
    [Tooltip("身體外框外再多給的容許距離（公尺）。鳥尖離外框 ≤ 這個值才算命中")]
    public float bodyHitMargin = 0.25f;

    [Header("★1010 用鳥的姿勢預告（取代紅線，02 #39；DesertBeatDirector 會統一覆蓋）")]
    [Tooltip("前搖時：先往上一提（蓄力）、身體張大、頭對準落點（showAttackAngleCue），下墜前抖一下。關掉＝只有轉頭")]
    public bool poseCue = true;
    [Tooltip("前搖往上提多高（公尺）")]
    public float poseRiseHeight = 0.9f;
    [Tooltip("前搖前段多少比例用來往上提（之後停在高處對準）")]
    [Range(0.1f, 0.9f)] public float poseRiseShare = 0.4f;
    [Tooltip("身體張大到幾倍")]
    public float posePuffScale = 1.3f;
    [Tooltip("下墜前抖幾秒")]
    public float poseShakeSeconds = 0.35f;
    [Tooltip("抖動幅度（公尺）")]
    public float poseShakeAmount = 0.08f;

    [Header("落點影子（地面預告鳥會落在哪）")]
    [Tooltip("開＝攻擊時在地面落點顯示影子：跟著她瞄準時很淡，鎖定落點後固定不動，鳥越往下掉影子越大越深")]
    public bool showLandingShadow = true;
    [Tooltip("影子顏色（透明度由下面的濃度控制）")]
    public Color landingShadowColor = new Color(0.12f, 0.05f, 0.03f, 1f);
    [Tooltip("影子最大寬度＝命中半徑 hitRadius × 這個倍率（公尺）。1.6 大約等於真的會被打到的範圍")]
    public float landingShadowWidthScale = 1.6f;
    [Tooltip("影子高度／寬度比例（越小越扁）")]
    [Range(0.1f, 1f)] public float landingShadowHeightRatio = 0.28f;
    [Tooltip("還在跟著她、尚未鎖定落點時的濃度")]
    [Range(0f, 1f)] public float landingShadowTrackingAlpha = 0.22f;
    [Tooltip("鎖定落點那一刻的濃度")]
    [Range(0f, 1f)] public float landingShadowLockedAlpha = 0.45f;
    [Tooltip("鳥快落地時的濃度")]
    [Range(0f, 1f)] public float landingShadowMaxAlpha = 0.8f;
    [Tooltip("鳥還在高處時影子的大小（相對最大寬度）")]
    [Range(0.1f, 1f)] public float landingShadowStartScale = 0.6f;
    [Tooltip("開＝影子畫在鳥「正下方」的地面，跟著鳥移動（越接近落點越大越深）；關＝舊做法，影子固定在落點")]
    public bool landingShadowFollowsBird = true;   // ★1029

    [Header("★1010 逼她往回走（1008 會議 荒原 a.II；DesertBeatDirector 會統一覆蓋）")]
    [Tooltip("開啟＝攻擊只落在她「前方」（關卡往右走的方向）或她身上，永遠不落在她身後：往前走會撞上，往回走才安全。\n" +
             "・她往回走：落在她前方（她剛走過的地方）\n・她停著：pushBackAheadChance 比例落在她前方一兩步擋路，其餘打她\n・她往前走：照原本預判攔截，寬鬆的那些也不落在身後")]
    public bool pushBackMode = false;
    [Range(0f, 1f)] public float pushBackAheadChance = 0.5f;
    public float pushBackAheadMin = 1.6f;
    public float pushBackAheadMax = 3.2f;
    [Tooltip("關卡前進方向（+1＝往右）")]
    public float levelForwardX = 1f;

    // ───────── ★1018 難度：每次攻擊的節奏隨機、定點更快、失手回頭再攻 ─────────
    // 現況：每隻鳥每次攻擊的前搖、對準、下降速度都一樣，玩家看過一次就學會節奏；定點攻擊（鎖她當下的位置）又只是慢慢掉下來，站著側一步就躲掉。
    // 做法：不改導演（DesertBeatDirector）統一覆蓋的基準值，只在「每次攻擊開始」時算這一次實際用的三個數字
    //   （_atkWarn／_atkAlign／_atkDescent）：基準值 × 隨機倍率。預判的時間估算也吃這三個數字，所以落點仍然會算準。
    [Header("★1018 難度：節奏隨機＋失手回頭再攻（DesertBeatDirector 不覆蓋這區）")]
    [Tooltip("每次攻擊的下降／對準速度，在基準值上下隨機多少比例。0.2＝每次落在 80%～120%。0＝每次都一樣")]
    [Range(0f, 0.5f)] public float attackSpeedJitter = 0.1f;
    [Tooltip("每次攻擊的前搖秒數，在基準值上下隨機多少比例。0.3＝70%～130%（下限不會低於 0.7 秒，姿勢預告一定看得到）")]
    [Range(0f, 0.6f)] public float warningJitter = 0f;
    [Tooltip("「定點」攻擊（鎖她當下位置、最容易躲的那種）的下降速度額外倍率。1＝不加快")]
    [Range(1f, 2f)] public float fixedAttackSpeedBoost = 1.3f;
    [Tooltip("打勾＝失手（撞到地面、沒打到她）的鳥，如果還在鏡頭裡就飛回原本的高度再攻擊一次；已經在鏡頭外就直接消失。\n取消＝照舊：撞地釘住幾秒再消失")]
    public bool retryAfterMiss = true;
    [Tooltip("失手後回頭再攻的機率（在鏡頭內才會抽）")]
    [Range(0f, 1f)] public float retryChance = 0.3f;
    [Tooltip("同一隻鳥最多回頭再攻幾次")]
    [Range(0, 4)] public int retryMax = 1;
    [Tooltip("撞地後停多久才飛起來（秒）")]
    public float retryPauseSeconds = 0.35f;
    [Tooltip("飛回原本高度花多久（秒）")]
    public float retryRiseSeconds = 0.9f;
    [Tooltip("判定「在鏡頭外」的邊界：畫面外多少比例還算在鏡頭內。0.05＝超出畫面邊緣 5% 以上才算鏡頭外")]
    [Range(0f, 0.3f)] public float retryViewportMargin = 0.05f;

    // ───────── ★1020 晚鎖定：M「鳥群攻擊的提前量太多，完全沒有達到增加遊戲難度的作用」 ─────────
    // 10/20 實測 15 次攻擊，沒有一次進到命中範圍（最近距離平均：預判 8.6 米、定點 11.2 米）。原因：
    //   前搖一開始就鎖死落點，之後還要 3.5～5 秒才落地（前搖 1.0～1.6 秒＋從 12～15 米高、每秒約 7 米慢慢降約 2 秒），
    //   預判只好往前推 11～30 米（導演 v5 上限 5 秒／30 米）。她中途被風擋下停一下，鳥就落在她前面十米外；
    //   「打當下位置」的那種則落在她身後 6～18 米。
    // 晚鎖定：前搖期間鳥一路跟著她、降到她頭上 lateLockHoverHeight 米（瞄的點跟著她的位置和速度一直更新），
    //   下墜前抖動那一刻才鎖定落點，然後垂直落下。落點只往前算「抖動＋落下」這一小段（約 1 秒、最多 lateLockMaxLead 米）：
    //   她一直走會被打到；要停下、往回走，或按住 S 硬撐（鳥撞上會彈開）。
    //   定點／預判、逼她往回走、準／寬鬆的規則都照舊，只是時間軸變短。示範俯衝（overrideTarget）不走這裡。
    [Header("★1020 晚鎖定（M：提前量太多；DesertBeatDirector 會統一覆蓋）")]
    [Tooltip("開＝前搖期間一路跟著她、降到她頭上，抖動那一刻才鎖定落點，再垂直落下。關＝1018 的做法（前搖一開始就鎖死落點）")]
    public bool lateLock = false;
    [Tooltip("晚鎖定：前搖時降到她頭上多高（公尺，從她的身體中心算）。越低越快落到、越難躲")]
    public float lateLockHoverHeight = 5f;
    [Tooltip("晚鎖定：落點最多離她幾公尺（沿她走的方向）")]
    public float lateLockMaxLead = 6f;
    [Tooltip("晚鎖定：飛向她頭上那一點的最高速度 (公尺/秒)。0＝用這一次攻擊的對準速度（diveAlignSpeed）")]
    public float lateLockApproachSpeed = 0f;
    [Tooltip("晚鎖定：跟著她的平滑時間（秒）。越小跟得越緊")]
    public float lateLockSmoothTime = 0.22f;
    [Tooltip("★1028 開＝追到她頭上那一刻就鎖定落點（落點＝鳥當下正下方），追的時候只跟著她正上方、不加預判提前量；之後抖動、落下都不再水平移動。\n" +
             "原因：原本追的點含預判提前量（最多 6 米），她一換方向，追的點就跳到另一邊，鳥用最高速度衝過去，看起來像閃現。\n" +
             "關＝原本的做法（追的點含預判，抖動時才鎖定、再水平移到落點上方）")]
    public bool lateLockAtArrival = true;

    [Header("★1028 攻擊她前方的地面")]
    [Tooltip("開＝鳥決定攻擊的那一刻，在她移動方向的前方 aheadMinDistance～aheadMaxDistance 米隨機挑一點當落點，立刻鎖死、之後不再改；" +
             "鳥飛到那一點正上方垂直落下（她走進落點才會被打到）。開的時候不走晚鎖定。示範俯衝（overrideTarget）不受影響。")]
    public bool attackAheadOfPlayer = true;
    [Tooltip("落點最少在她前方幾米")]
    public float aheadMinDistance = 0f;
    [Tooltip("落點最多在她前方幾米")]
    public float aheadMaxDistance = 15f;
    [Tooltip("開＝落點不只在她前方，每次攻擊隨機選她「前方或後方」（各一半機率），距離仍是 aheadMinDistance～aheadMaxDistance 米")]
    public bool aheadEitherSide = false;   // ★1029
    [Tooltip("aheadEitherSide 開時，落在她「後方」最多幾米。<0＝跟前方一樣用 aheadMaxDistance（前後對稱）")]
    public float aheadBehindMaxDistance = -1f;   // ★1029
    [Tooltip("開＝鳥鎖定落點時如果在她左邊（鳥 X < 她 X），落點改成她「右方」（世界 +X）leftBirdRightMin～leftBirdRightMax 米隨機一點，不看她面向")]
    public bool leftBirdTargetsRight = false;   // ★1029
    public float leftBirdRightMin = 10f;        // ★1029
    public float leftBirdRightMax = 15f;        // ★1029
    [Tooltip("開＝落點範圍的中心改成「她在鳥落地那一刻會在的位置」：她現在的 X ＋ 她的水平速度 × 到達時間（前搖＋俯衝）。一直往同一邊走會被打中，停下／放慢／回頭才躲得掉")]
    public bool aheadLeadByVelocity = false;   // ★1029
    [Tooltip("預測提前量最多幾米（防呆）")]
    public float aheadLeadMaxDistance = 25f;   // ★1029
    [Tooltip("出手後從原本的位置直線衝向落點的速度（公尺／秒）")]
    public float aheadDiveSpeed = 14f;
    [Tooltip("挑落點時最多試幾次，找一條直線上沒有岩柱擋住、會直接撞到地面的路線")]
    public int aheadPlanTries = 8;

    [Header("★1105 半追蹤（攻擊她前方時）")]
    [Tooltip("0＝關閉（落點出手時就鎖死）。大於 0＝前搖期間落點慢慢滑向她「會在的位置」；1＝完全瞄她，0.6＝偏向她但保留一些亂數")]
    [Range(0f, 1f)] public float aheadTrackStrength = 0.65f;
    [Tooltip("這個機率的攻擊追得緊（用完整強度），其餘只用 45% 強度，讓難度有起伏")]
    [Range(0f, 1f)] public float aheadTrackTightChance = 0.6f;
    [Tooltip("落點跟著她滑動的速度（公尺／秒）。越慢越看得出影子在移動")]
    public float aheadTrackSpeed = 9f;
    [Tooltip("前搖最後幾秒鎖死落點，不再跟她（她有這段時間反應）")]
    public float aheadTrackLockSeconds = 0.4f;
    [Tooltip("預判她位置時，速度提前量最多幾米")]
    public float aheadTrackMaxLead = 14f;
    [Tooltip("每次攻擊再隨機加 ±這麼多米的偏移（雜湊值）")]
    public float aheadTrackJitter = 2.5f;

    // ★1028 試算出來的撞擊點（影子就放這裡，俯衝也衝向這裡）
    private bool _hasAheadImpact;
    private Vector3 _aheadImpactPoint;
    private Collider _aheadImpactCollider;

    /// <summary>★1028 她的移動方向（-1／+1）：有在走就看速度，停著看面向，都沒有就用關卡前進方向。</summary>
    private float PlayerMoveDirX()
    {
        if (_playerMove == null && playerTrans != null)
        {
            _playerMove = playerTrans.GetComponent<PlayerMovement>();
            if (_playerMove == null) _playerMove = playerTrans.GetComponentInParent<PlayerMovement>();
        }
        if (_playerRb == null && playerTrans != null) _playerRb = playerTrans.GetComponent<Rigidbody>();
        if (_playerRb != null && Mathf.Abs(_playerRb.linearVelocity.x) > 0.2f) return Mathf.Sign(_playerRb.linearVelocity.x);
        if (_playerMove != null && Mathf.Abs(_playerMove.FacingDirection.x) > 0.01f) return Mathf.Sign(_playerMove.FacingDirection.x);
        return levelForwardX >= 0f ? 1f : -1f;
    }
    // 這一次攻擊的穩定亂數（開始時抽一次，跟著她更新落點時不會每幀亂跳）
    private bool _llPrecise = true, _llBlock;
    private float _llOffset, _llAhead;
    // ★1020 她的速度用「最近 0.3 秒實際走了多遠」算：被岩柱擋住、被風推、跳上跳下時，剛體的速度還會顯示 6（指令速度），實際卻沒前進
    private const int LlSamples = 64;
    private readonly float[] _llSampT = new float[LlSamples];
    private readonly float[] _llSampX = new float[LlSamples];
    private int _llSampN, _llSampHead;
    private float _llVx;
    private bool _llHaveVx;

    private float _atkWarn = 1.2f, _atkAlign = 7f, _atkDescent = 3f;   // 這一次攻擊實際用的數字
    private int _retryCount = 0;

    /// <summary>每次攻擊開始時呼叫一次：算這一次的前搖／對準／下降速度（必須在 UpdateTargetPosition 之前）。</summary>
    private void RollAttackProfile()
    {
        float wj = warningJitter > 0f ? 1f + Random.Range(-warningJitter, warningJitter) : 1f;
        float sj = attackSpeedJitter > 0f ? 1f + Random.Range(-attackSpeedJitter, attackSpeedJitter) : 1f;
        float baseWarn = warningDuration > 0.05f ? warningDuration : 1.2f;
        _atkWarn = Mathf.Max(0.7f, baseWarn * wj);
        _atkAlign = Mathf.Max(0.5f, diveAlignSpeed * sj);
        float descent = diveDescentSpeed * sj;
        if (_currentAttackType == BirdAttackType.FixedPosition && overrideTarget == null) descent *= Mathf.Max(1f, fixedAttackSpeedBoost);
        _atkDescent = Mathf.Max(0.5f, descent);
    }

    private bool IsInCameraView(Vector3 worldPos)
    {
        Camera cam = Camera.main;
        if (cam == null) return true;   // 找不到鏡頭：當作在鏡頭內（保守，不把鳥直接刪掉）
        Vector3 v = cam.WorldToViewportPoint(worldPos);
        float m = retryViewportMargin;
        return v.z > 0f && v.x > -m && v.x < 1f + m && v.y > -m && v.y < 1f + m;
    }

    private int _predictCount = 0;
    private int _pushBackSeed = 0;   // ★1010 逼退落點的穩定亂數種子（每隻鳥一個）
    private Vector3 _diveStartPos;
    private bool _dbgPrecise = true;
    private float _dbgOffset = 0f;

    [Header("★1001 命中逼退（沿玩家前進方向的反方向推）")]
    [Tooltip("命中時把玩家往後推，而不是直接觸發死亡重生。\n" +
             "關掉＝回到原本「命中即死」的行為（石化硬撐／護盾／無敵／harmless 的既有豁免不受影響）。")]
    public bool retreatInsteadOfKill = true;

    [Tooltip("逼退速度 (公尺/秒)。沿用既有的 PlayerMovement.ApplyWindPush 管道，所以斜坡與平地都已正確處理")]
    [Range(0f, 12f)]
    public float retreatPushSpeed = 6f;

    [Tooltip("逼退持續時間 (秒)。ApplyWindPush 每次只維持 0.15 秒，所以這段時間內會持續補推")]
    [Range(0f, 1f)]
    public float retreatPushDuration = 0.35f;

    [Header("★1002 攻擊類型與風停排隊")]
    [Tooltip("開啟＝每次攻擊由 BirdAttackScheduler 挑「定點」或「預判」（加權＋同種不連續太多次）。\n" +
             "權重、連續上限在 DesertBeatDirector 的「★1002 鳥攻擊排程」調。\n" +
             "關掉＝回到 1001 的行為（enableRoutePrediction 開就一律預判）。")]
    public bool useAttackScheduler = true;

    [Tooltip("勾選＝這隻鳥固定用下面指定的類型，不走排程（測試用）")]
    public bool overrideAttackType = false;
    public BirdAttackType attackTypeOverride = BirdAttackType.FixedPosition;

    [Tooltip("吹風（含 1 秒沙塵前兆）期間偵測到玩家：不攻擊、先排隊，風停才鎖定目標＋亮紅線＋俯衝。\n" +
             "排隊期間不鎖座標，免得風吹了 2 秒她早跑遠了還去打舊位置。")]
    public bool queueAttackDuringWind = true;

    [Tooltip("（舊路徑專用：示範俯衝等不走排程器的鳥）排隊超過這麼多秒就放棄，回到待機。0＝不放棄")]
    public float maxQueueWaitSeconds = 8f;

    [Tooltip("勾選＝依 behaviorType 走舊版行為（PlayerOffset＝打玩家位置左右各 targetOffset 公尺，不預判）。\n" +
             "預設關閉：所有鳥統一只有「定點／預判」兩種攻擊，玩家才學得會規則。場景裡約 8 隻鳥存的是 PlayerOffset，屬舊版殘留")]
    public bool useLegacyBehaviorType = false;

    private BirdAttackType _currentAttackType = BirdAttackType.FixedPosition;

    // ★1006 排程器需求狀態
    private bool _requestQueued = false;          // 排程器佇列裡有這隻鳥的需求
    private bool _granted = false;                // 排程器已放行，AttackCoroutine 直接從 Warning 開始
    private BirdAttackType _grantedType = BirdAttackType.FixedPosition;
    private float _grantedQueueWait = 0f;
    private float _dbgPredT = 0f;                 // 診斷：最近一次預判實際用的預判時間／領先量
    private float _dbgPredLead = 0f;
    private float _minBodyGap = float.MaxValue;   // ★1109 最近的身體外框距離（給 DIVE-RESULT 記錄）
    private float _minPlayerDist = float.MaxValue, _minDistPlayerX, _minDistBirdX, _minDistTime, _diveStartTime;

    /// <summary>已偵測到玩家、需求在排程器佇列裡等待放行（盤旋中，不鎖座標、不亮紅線）。</summary>
    public bool IsPending => currentState == BirdState.Pending && _requestQueued;

    /// <summary>已放行：前搖或俯衝中。排程器用它算「同時攻擊上限」。</summary>
    public bool IsAttacking => currentState == BirdState.Warning || currentState == BirdState.Diving;

    // ★1109c 已偵測到玩家、還沒結束：排隊／前搖／俯衝。Idle、Bounced、Stuck 不算。給 BirdHostileEyes 亮紅眼用
    [Tooltip("偵測到玩家後眼睛亮起發光紅眼（BirdHostileEyes）。由 DesertBeatDirector.birdHostileEyes 統一設定。")]
    public bool hostileEyes = true;
    public bool IsHostile => currentState == BirdState.Pending || currentState == BirdState.Warning || currentState == BirdState.Diving;

    /// <summary>排程器放行。鳥進入前搖（lock-on → 紅線 → 俯衝）。</summary>
    public void GrantAttack(BirdAttackType type, float queueWait)
    {
        if (currentState != BirdState.Pending) return;
        _requestQueued = false;
        _granted = true;
        _grantedType = type;
        _grantedQueueWait = queueWait;
        StartCoroutine(AttackCoroutine());
    }

    /// <summary>取消排隊中的需求，回到待機（沒有消耗這隻鳥）。toIdle=false 表示呼叫端會自己處理狀態（重生清佇列時）。</summary>
    public void CancelRequest(bool removeFromQueue)
    {
        if (removeFromQueue) BirdAttackScheduler.Remove(this);
        _requestQueued = false;
        if (currentState == BirdState.Pending)
        {
            currentState = BirdState.Idle;
            if (pendingFaceTarget) PlayAnim(idleAnimName);
        }
    }

    /// <summary>吹風中或沙塵前兆中（荒原的 Wind Phase）。沿用 WindGustSystem 既有狀態，不另做一套。</summary>
    /// <summary>吹風中或沙塵前兆中（Wind Phase）。排程器用它決定要不要放行；沿用 WindGustSystem 的狀態，不另做一套。</summary>
    /// <summary>★1012 最後一座掩體之後的鳥（x 大於這個值）不受風起風停限制：照常放行。掩體之前才是「躲風＋躲鳥」。由導演設定，預設無限大＝全部受限制。</summary>
    public static float WindFreeFromX = float.PositiveInfinity;
    public bool IgnoresWind { get { return originalPosition.x > WindFreeFromX; } }

    /// <summary>
    /// ★1205 起風前兆（沙塵線）最後幾秒仍然擋住放行：0＝前兆期間鳥照常放行（預設），只有真的在吹風才擋；
    /// 2＝整段前兆都擋（舊行為）。由 DesertBeatDirector.birdBlockedSecondsBeforeWind 設定。
    /// 原本前兆＋吹風共 5 秒（一個週期 7.5 秒）都不放行，掩體區每個週期只剩 2.5 秒能攻擊，排隊的鳥常常來不及就被走過去、自己消失。
    /// 已經在俯衝的鳥不受影響（只管「放行」）。
    /// </summary>
    public static float BlockSecondsBeforeWind = 0f;

    public static bool IsWindPhase()
    {
        WindGustSystem w = WindGustSystem.Instance;
        if (w == null || w.IsStoppedForever) return false;
        if (w.CurrentState == WindState.Blowing) return true;
        if (!w.IsTelegraphing || BlockSecondsBeforeWind <= 0f) return false;
        float remain = (1f - w.TelegraphProgress01) * w.telegraphSeconds;   // 離真正起風還有幾秒
        return remain <= BlockSecondsBeforeWind;
    }

    // granted＝排程器放行時指定的類型（C/P 循環）；沒指定（示範俯衝等舊路徑）就預判。單隻鳥的覆寫與「預判總開關」仍然優先
    private BirdAttackType ChooseAttackType(bool granted = false, BirdAttackType grantedType = BirdAttackType.PredictedPosition)
    {
        if (overrideTarget != null || !enableRoutePrediction) return BirdAttackType.FixedPosition;   // 示範俯衝/預判總開關關掉＝只打定點
        if (overrideAttackType) return attackTypeOverride;
        return granted ? grantedType : BirdAttackType.PredictedPosition;
    }

    // 玩家剛體快取（只抓一次，預判要讀她的實際水平速度）
    private Rigidbody _playerRb;
    private PlayerMovement _playerMove;

    /// <summary>全域壓制：Time.time 小於這個值時，所有鳥不偵測、不攻擊（鳥影掠地 6 秒／風停區永久）。換場景由 DesertBeatDirector 歸零。</summary>
    /// <summary>★1013 重生後，存檔點之前（玩家已經過了）還沒攻擊過的鳥是否還能攻擊。false＝只盤旋不攻擊（預設）。攻擊過的鳥一律永久消失。由 DesertBeatDirector 設定。</summary>
    public static bool BehindCheckpointBirdsCanAttack = false;
    private bool _attackDisabled = false;

    // ★1016 荒原鳥群強度：由 DesertBeatDirector 統一設定。
    // 增援鳥只複製一次、不再生增援，避免連鎖爆量；通過後退場只作用在待機/排隊鳥，不打斷已經在俯衝的鳥。
    public static bool EnableReinforcements = false;
    public static float ReinforcementIntensity = 1f;
    public static float ReinforcementChance = 0.35f;
    public static int ReinforcementMinCopies = 0;
    public static int ReinforcementMaxCopies = 1;
    public static float ReinforcementNearDistance = 6f;
    public static int ReinforcementNearExtraCopies = 2;
    public static float ReinforcementSpreadX = 4f;
    public static float ReinforcementHeightJitter = 1f;
    public static float ReinforcementAttackDelayMax = 0.35f;
    public static int ReinforcementActiveLimit = 24;
    public static float DespawnBehindPlayerDistance = 22f;

    private static int _activeReinforcements = 0;
    private bool _isReinforcement = false;
    private bool _registeredReinforcement = false;
    private bool _spawnedReinforcements = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetBirdIntensityStatics()
    {
        _activeReinforcements = 0;
    }

    public static float SuppressAllUntil = -1f;
    public static bool IsAllSuppressed => Time.time < SuppressAllUntil;

    // ── ★1028 光球鏡頭演出時鳥群暫停 ─────────────────────────────
    // 鏡頭跟著光球飛的期間（GuidanceLight.IsAnyCameraOnOrb），所有鳥定格：不盤旋、不偵測、俯衝停在半空、
    // 動畫凍結、排程器不放行；鏡頭回到玩家身上就從原地接著動。
    // 鳥的計時一律用 BirdTime（暫停的時間不算），暫停結束後不會因為「時間到了」一口氣全部觸發。

    /// <summary>鳥群目前是否因光球演出而暫停。</summary>
    public static bool CutscenePaused { get { TickPauseClock(); return _pauseStartTime >= 0f; } }

    /// <summary>鳥用的時間：等於 Time.time 扣掉暫停過的總時間；暫停中不前進。</summary>
    public static float BirdTime { get { TickPauseClock(); return (_pauseStartTime >= 0f ? _pauseStartTime : Time.time) - _pausedTotal; } }

    private static float _pauseStartTime = -1f;
    private static float _pausedTotal = 0f;

    private static void TickPauseClock()
    {
        bool want = GuidanceLight.IsAnyCameraOnOrb;
        if (want && _pauseStartTime < 0f)
        {
            _pauseStartTime = Time.time;
            Debug.Log("【鳥群】鏡頭跟著光球：鳥群暫停");
        }
        else if (!want && _pauseStartTime >= 0f)
        {
            _pausedTotal += Time.time - _pauseStartTime;
            Debug.Log($"【鳥群】鏡頭回到玩家：鳥群繼續（暫停了 {Time.time - _pauseStartTime:F1} 秒）");
            _pauseStartTime = -1f;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPauseClock() { _pauseStartTime = -1f; _pausedTotal = 0f; }

    /// <summary>跟 WaitForSeconds 一樣，但暫停期間不計時。</summary>
    private static IEnumerator BirdWait(float seconds)
    {
        float t = 0f;
        while (t < seconds)
        {
            do yield return null; while (CutscenePaused);
            if (!CutscenePaused) t += Time.deltaTime;
        }
    }

    private Animator[] _pauseAnimators;
    private float[] _pauseAnimSpeeds;

    /// <summary>暫停時把動畫凍結（記住原本的速度），恢復時還原。</summary>
    private void SetAnimatorsPaused(bool paused)
    {
        if (paused)
        {
            if (_pauseAnimators != null) return;
            _pauseAnimators = GetComponentsInChildren<Animator>(true);
            _pauseAnimSpeeds = new float[_pauseAnimators.Length];
            for (int i = 0; i < _pauseAnimators.Length; i++)
            {
                if (_pauseAnimators[i] == null) continue;
                _pauseAnimSpeeds[i] = _pauseAnimators[i].speed;
                _pauseAnimators[i].speed = 0f;
            }
        }
        else
        {
            if (_pauseAnimators == null) return;
            for (int i = 0; i < _pauseAnimators.Length; i++)
                if (_pauseAnimators[i] != null) _pauseAnimators[i].speed = _pauseAnimSpeeds[i];
            _pauseAnimators = null;
            _pauseAnimSpeeds = null;
        }
    }
    // ───────────────────────────────────────────────────────────

    private Vector3 GetWindReactionOffset()
    {
        if (!reactToWind) return Vector3.zero;
        WindGustSystem w = WindGustSystem.Instance;
        if (w == null) return Vector3.zero;
        float lift = 0f, drift = 0f;
        if (w.IsTelegraphing)
        {
            float p = w.TelegraphProgress01;
            lift = windLiftHeight * Mathf.SmoothStep(0f, 1f, p);
        }
        else if (w.IsPushActive)
        {
            float p = w.PushStrength01;
            lift = windLiftHeight * (1f - 0.5f * p);
            drift = windDriftDistance * p * w.WindDirectionX;
        }
        return (_camUp * lift) + (_camRight * drift);
    }
    // ───────────────────────────────────────────────────────────

    private void Update()
    {
        // ★1028 光球鏡頭演出中：整隻鳥定格（協程也在各自的 yield 處等）
        if (CutscenePaused) { SetAnimatorsPaused(true); return; }
        SetAnimatorsPaused(false);

        // 核心功能 1：3D 有機空中漂浮與自然微盤旋 (多頻率波形 + Perlin 氣流雜訊)
        if ((currentState == BirdState.Idle || currentState == BirdState.Pending) && enableIdleHover)
        {
            UpdateOrganicIdleHover();
        }

        TryDespawnAfterPlayerPassed();

        // 核心功能 2：獨立偵測玩家距離並觸發俯衝 (僅在此鳥設定允許距離感應時運作)
        if (postRespawnDelayTimer > 0f)
        {
            postRespawnDelayTimer -= Time.deltaTime;
            return;
        }

        if (currentState == BirdState.Idle && autoDetectPlayer && triggerMode != BirdTriggerMode.TriggerZoneOrCollisionOnly)
        {
            // ★1006 只有「永久壓制」（風停區 x≥225，SuppressAllUntil＝無限大）才不偵測。
            //   鳥影掠地的 3.5 秒是有限壓制：照常偵測、建立需求，由排程器等壓制結束才放行（不再直接略過）。
            if (IsAllSuppressed && float.IsPositiveInfinity(SuppressAllUntil)) return;
            if (_attackDisabled) return;   // ★1011 存檔點後面的裝飾鳥：只盤旋，不偵測
            if (PlayerRespawnSystem.IsAnyRespawning || !PlayerRespawnSystem.IsPlayerMovingAfterRespawn || UmbrellaZone.IsPlayerUnderUmbrella)
            {
                return; // 重生過場中、玩家尚未主動開始移動、或在遮陽傘下安全避難，均不觸發攻擊
            }

            if (playerTrans == null) EnsureComponents();

            if (playerTrans != null)
            {
                // 計算 2.5D 水平距離與 3D 距離
                float xDist = Mathf.Abs(transform.position.x - playerTrans.position.x);
                float totalDist = Vector3.Distance(transform.position, playerTrans.position);

                if (xDist <= detectionRange || totalDist <= detectionRange)
                {
                    BirdAttackScheduler.Stat("DETECT");
                    BirdAttackScheduler.Log("DETECT", this, $"Distance={xDist:F1} Range={detectionRange:F0}");
                    StartAttackSequence();
                }
            }
        }

        // 核心功能 3：警報姿態控制 (Idle 狀態的飛行旋轉與 Banking 已由 UpdateOrganicIdleHover 統一接管)
        if (currentState == BirdState.Warning)
        {
            if (showAttackAngleCue && _hasLockedDiveTarget)
            {
                Vector3 lookDir = _lockedDiveTarget - transform.position;
                lookDir.z = 0f;
                if (lookDir.sqrMagnitude > 0.001f)
                {
                    FaceDirection(lookDir, Vector3.up, Vector3.zero, attackAngleCueTurnSpeed);   // ★1022 翻面不破圖
                }
            }
            else if (playerTrans != null)
            {
                float dx = playerTrans.position.x - transform.position.x;
                Vector3 lookDir = dx < 0 ? Vector3.left : Vector3.right;
                FaceDirection(lookDir, Vector3.up, Vector3.zero, 8f);   // ★1022 翻面不破圖
            }
        }
    }

    /// <summary>
    /// 計算 8 字 (∞) / 橢圓 / 巡航的參數化理論路徑座標 (嚴格以 Camera 視角 2D 畫面平面為基準)
    /// </summary>
    public Vector3 GetParametricHoverPosition(Vector3 center, float t)
    {
        // 確保 Camera 投影基準軸已初始化
        if (_camRight == Vector3.zero) UpdateCameraBasis();

        // 1. 畫面水平方向 (Screen X ➔ Camera.right)：主要左右巡航滑翔
        float x = Mathf.Sin(t) * (patrolRadiusX * _indivRadiusX);

        // 2. 畫面垂直方向 (Screen Y ➔ Camera.up)：橫向 8 字 (∞) Lissajous 軌跡 + 週期性滑翔/盤旋形態平滑調變
        // 形態調變週期 (約 3~5 秒一輪)：Figure-8 盤旋 ➔ 左右平滑滑翔 ➔ Figure-8 盤旋 (平滑無縫切換)
        float patternMod = (Mathf.Sin(t * 0.4f) + 1f) * 0.5f; // 0 ~ 1 緩慢平滑波動
        float currentFig8Weight = Mathf.Lerp(0.3f, 1.0f, patternMod) * figureEightStrength;

        float figureEightY = Mathf.Sin(2f * t);
        float glideY = Mathf.Sin(t * 0.5f);
        float y = Mathf.Lerp(glideY * 0.35f, figureEightY, currentFig8Weight) * (hoverAmplitudeY * _indivAmpY);

        // 3. 畫面深度方向 (Screen Z ➔ Camera.forward)：極小微幅輔助 (<= 0.04m，避免在玩家看不到的深度軸浪費運動量)
        float z = Mathf.Cos(t) * (patrolRadiusZ * _indivRadiusZ * 0.1f);

        // 4. 嚴格投射至 Camera 視角畫面平面 (中心點永遠為每隻鳥自己的 Spawn Point / originalPosition)
        return center + (_camRight * x) + (_camUp * y) + (_camForward * z);
    }

    /// <summary>
    /// 執行自然 3D 空中 8 字 (∞) 滑翔與微盤旋算法 (嚴格在 Camera 2D 畫面投影平面上優雅巡航)
    /// </summary>
    private void UpdateOrganicIdleHover()
    {
        // ★1024 像真鳥一樣隨機盤旋：原本相位是 時間×固定頻率，軌跡是固定的 8 字、每圈一模一樣，看起來像在跑軌道。
        //   改成「相位用累加」，每一刻的速度被慢慢變化的雜訊拉快拉慢（有時滑翔有時急轉），
        //   盤旋範圍也跟著雜訊忽大忽小，每隻鳥各自用自己的雜訊種子，不會同步。
        float tNow = BirdTime;
        float speedWobble = 1f + (Mathf.PerlinNoise(_noiseSeedY + 31.7f, tNow * 0.18f) - 0.5f) * 1.1f;   // 約 0.45～1.55 倍
        _hoverPhase += Time.deltaTime * hoverFrequency * _indivSpeedMult * speedWobble;
        float t = _hoverPhase + _indivPhase;
        float sizeWobble = Mathf.Lerp(0.7f, 1.25f, Mathf.PerlinNoise(_noiseSeedX + 57.3f, tNow * 0.11f));

        // 1. 計算純淨的 Camera-Relative Parametric Curve 目標點（範圍隨雜訊縮放）
        Vector3 rawTargetPos = GetParametricHoverPosition(HoverCenter, t);
        rawTargetPos = HoverCenter + (rawTargetPos - HoverCenter) * sizeWobble;

        // 2. 疊加微幅平滑氣流雜訊 (不破壞主要可視巡航形狀)
        if (noiseStrength > 0.01f)
        {
            float noiseX = (Mathf.PerlinNoise(_noiseSeedX, BirdTime * 0.4f * _indivSpeedMult) - 0.5f) * 2f * noiseStrength * (patrolRadiusX * 0.15f);
            float noiseY = (Mathf.PerlinNoise(_noiseSeedY, BirdTime * 0.4f * _indivSpeedMult) - 0.5f) * 2f * noiseStrength * (hoverAmplitudeY * 0.15f);
            rawTargetPos += (_camRight * noiseX) + (_camUp * noiseY);
        }

        // ★0905 起風反應：前兆時抬高、吹風時往下風飄（沿用同一個 Lerp，動作自然）
        rawTargetPos += GetWindReactionOffset();

        // 3. 平滑更新鳥的世界座標 (嚴格以 originalPosition 為中心，絕不越界漂移)
        _currentHoverOffset = rawTargetPos - HoverCenter;
        Vector3 newPos = Vector3.Lerp(transform.position, rawTargetPos, Time.deltaTime * hoverSmoothSpeed);
        transform.position = newPos;
        if (rb != null && rb.isKinematic)
        {
            rb.position = newPos;
        }

        // 4. 計算切線飛行速度向量 (Velocity Tangent) 以獲取鳥頭精確朝向
        Vector3 nextPathPoint = GetParametricHoverPosition(HoverCenter, t + 0.12f);
        Vector3 flightDir = (nextPathPoint - transform.position).normalized;

        if (FacingTargetWhilePending)
        {
            // 排隊中：頭對著玩家那一側（跟前搖姿態同一套朝向公式），不再跟著 8 字軌跡轉
            Vector3 aim = playerTrans.position - transform.position;
            aim.z = 0f;
            if (aim.sqrMagnitude > 0.001f)
            {
                FaceDirection(aim, Vector3.up, Vector3.zero, attackAngleCueTurnSpeed);   // ★1022 翻面不破圖
            }
        }
        else if (flightDir.sqrMagnitude > 0.001f)
        {
            // 5. 迎風自然側傾角 (Banking Tilt)：在 8 字兩端迴轉處側傾最明顯
            float turnRate = Mathf.Cos(t);
            float targetTiltZ = -turnRate * maxBankingAngle * Mathf.Sign(Vector3.Dot(flightDir, _camRight));
            _currentTiltZ = Mathf.Lerp(_currentTiltZ, targetTiltZ, Time.deltaTime * 5f);

            // 6. 綜合 LookRotation 與 模型旋轉偏移 (modelRotationOffset)
            FaceDirection(flightDir, _camUp, new Vector3(0f, 0f, _currentTiltZ), rotationSmoothSpeed);   // ★1022 翻面不破圖
        }
    }

    // 在 Scene 視窗繪製可視化感應範圍圈與 8 字盤旋軌跡 (Movement Debug)
    private void OnDrawGizmosSelected()
    {
        UpdateCameraBasis();

        // 1. 繪製攻擊偵測範圍圈 (青色)
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, detectionRange);

        // 2. 繪製 8 字型 / 盤旋預期活動軌跡 (金黃色，100% 貼合 Camera 2D 平面)
        Vector3 center = Application.isPlaying ? originalPosition : transform.position;
        Gizmos.color = new Color(1f, 0.82f, 0.2f, 0.85f);
        
        int steps = 50;
        Vector3 prevPoint = GetParametricHoverPosition(center, 0f);
        for (int i = 1; i <= steps; i++)
        {
            float tVal = (float)i / steps * Mathf.PI * 2f;
            Vector3 nextPoint = GetParametricHoverPosition(center, tVal);
            Gizmos.DrawLine(prevPoint, nextPoint);
            prevPoint = nextPoint;
        }

        // ★1018 命中半徑（黃色）：慢速觀察時對照鳥與角色的畫面輪廓，確認「看起來碰到才算命中」。Play 中選到鳥顯示的是導演統一覆蓋後的實際值
        Gizmos.color = new Color(1f, 0.92f, 0.1f, 0.9f);
        Gizmos.DrawWireSphere(transform.position, hitRadius);

        // 3. 繪製中心點 (綠色小球)
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(center, 0.15f);
    }

    /// <summary>
    /// 【程式控制動畫核心方法】：同時設置 Animator Parameters (flying, worried, landing, die) 
    /// 與直接 State 播放，保證 100% 相容 living birds 的動畫控制器！
    /// </summary>
    public void PlayAnim(string animName)
    {
        if (animator == null) EnsureComponents();
        if (animator == null || string.IsNullOrEmpty(animName)) return;

        string targetName = animName.ToLower();

        Animator[] animators = GetComponentsInChildren<Animator>(true);
        foreach (var anim in animators)
        {
            if (anim == null) continue;
            anim.speed = 1f;

            // 1. 自動設置 Animator Controller 參數 (根據你在 Inspector/Animator 視窗截圖中的 Parameters)
            if (targetName.Contains("fly") || targetName.Contains("idle"))
            {
                SetAnimBoolIfExists(anim, "flying", true);
                SetAnimBoolIfExists(anim, "landing", false);
                SetAnimBoolIfExists(anim, "perched", false);
            }
            else if (targetName.Contains("worried") || targetName.Contains("warning"))
            {
                SetAnimTriggerIfExists(anim, "worried");
            }
            else if (targetName.Contains("land") || targetName.Contains("stuck") || targetName.Contains("peck"))
            {
                SetAnimBoolIfExists(anim, "landing", true);
                SetAnimBoolIfExists(anim, "flying", false);
                SetAnimTriggerIfExists(anim, "peck");
            }
            else if (targetName.Contains("die") || targetName.Contains("bounce"))
            {
                SetAnimTriggerIfExists(anim, "die");
            }

            // 2. 直接狀態強制過渡 (Double Protection)
            //    ★crow 的 birdAnimatorController 裡叫「fly」不是「flying」：交給 AnimStateResolver 對別名，
            //      找不到就不硬播（原本 Play 不存在的 state → Animator.GotoState 警告刷屏、鳥永遠不拍翅）
            string stateToPlay = animName;
            if (animName == "flyStraight") stateToPlay = "fly";
            AnimStateResolver.CrossFadeSafe(anim, stateToPlay, 0.1f);
        }
    }

    private void SetAnimBoolIfExists(Animator anim, string paramName, bool val)
    {
        foreach (var p in anim.parameters)
        {
            if (p.name == paramName && p.type == AnimatorControllerParameterType.Bool)
            {
                anim.SetBool(paramName, val);
                return;
            }
        }
    }

    private void SetAnimTriggerIfExists(Animator anim, string paramName)
    {
        foreach (var p in anim.parameters)
        {
            if (p.name == paramName && p.type == AnimatorControllerParameterType.Trigger)
            {
                anim.SetTrigger(paramName);
                return;
            }
        }
    }

    /// <summary>
    /// 外部全域調用：讓天空中所有鳥同步發起警報並攻擊！
    /// </summary>
    public static void TriggerAllBirdsAttack()
    {
        IndividualBirdEnemy[] birds = FindObjectsByType<IndividualBirdEnemy>(FindObjectsSortMode.None);
        foreach (var bird in birds)
        {
            bird.StartAttackSequence();
        }
        Debug.Log($"【鳥群系統】已觸發場景中 {birds.Length} 隻鳥發起同步俯衝攻擊！");
    }

    public void StartAttackSequence()
    {
        if (currentState != BirdState.Idle) return;
        if (_attackDisabled) return;
        if (playerTrans == null) EnsureComponents();

        TrySpawnReinforcements();

        // ★1006 一般鳥：建立「攻擊需求」進排程器佇列，進 Pending（照常盤旋）。等放行才鎖定。
        //   示範俯衝（overrideTarget）或關掉排程器的鳥走舊路徑，直接開始。
        if (useAttackScheduler && overrideTarget == null && playerTrans != null)
        {
            currentState = BirdState.Pending;
            _requestQueued = true;
            if (pendingFaceTarget) PlayAnim(warningAnimName);   // 偵測到了：換警戒動畫，不再看起來像沒反應
            float d = Mathf.Abs(transform.position.x - playerTrans.position.x);
            // 由 BirdAttackTriggerZone／TriggerAllBirdsAttack 直接呼叫的屬於強制需求，插隊
            // ★1109b 增援鳥不算強制（牠們只是關掉自動偵測）：照一般需求排隊，遵守放行視窗與波次空檔
            bool force = (!autoDetectPlayer && !_isReinforcement) || triggerMode == BirdTriggerMode.TriggerZoneOrCollisionOnly;
            BirdAttackScheduler.Enqueue(this, force, d);
            return;
        }
        StartCoroutine(AttackCoroutine());
    }

    private void TrySpawnReinforcements()
    {
        if (!EnableReinforcements || _isReinforcement || _spawnedReinforcements) return;
        if (harmless || overrideTarget != null) return;
        if (playerTrans == null) return;

        _spawnedReinforcements = true;

        float intensity = Mathf.Max(0.1f, ReinforcementIntensity);
        float xDist = Mathf.Abs(transform.position.x - playerTrans.position.x);
        float chance = Mathf.Clamp01(ReinforcementChance * intensity);
        if (Random.value > chance) return;

        int minCopies = Mathf.Max(0, ReinforcementMinCopies);
        int maxCopies = Mathf.Max(minCopies, Mathf.RoundToInt(ReinforcementMaxCopies * intensity));
        int copies = Random.Range(minCopies, maxCopies + 1);

        if (xDist <= Mathf.Max(0.1f, ReinforcementNearDistance))
        {
            int extraMax = Mathf.Max(0, Mathf.RoundToInt(ReinforcementNearExtraCopies * intensity));
            copies += Random.Range(0, extraMax + 1);
        }

        int activeLimit = Mathf.Max(0, ReinforcementActiveLimit);
        if (activeLimit > 0) copies = Mathf.Min(copies, Mathf.Max(0, activeLimit - _activeReinforcements));
        if (copies <= 0) return;

        for (int i = 0; i < copies; i++)
        {
            Vector3 spawnPos = transform.position;
            spawnPos.x += Random.Range(-ReinforcementSpreadX, ReinforcementSpreadX);
            spawnPos.y += Random.Range(-ReinforcementHeightJitter, ReinforcementHeightJitter);

            GameObject cloneObj = Instantiate(gameObject, spawnPos, transform.rotation);
            cloneObj.name = gameObject.name + "_Reinforcement";

            IndividualBirdEnemy clone = cloneObj.GetComponent<IndividualBirdEnemy>();
            if (clone == null) continue;

            clone.PrepareAsReinforcement(spawnPos);
            clone.StartCoroutine(clone.StartReinforcementAttackAfterDelay(Random.Range(0f, Mathf.Max(0f, ReinforcementAttackDelayMax))));
        }
    }

    private void PrepareAsReinforcement(Vector3 spawnPos)
    {
        _isReinforcement = true;
        _registeredReinforcement = true;
        _activeReinforcements++;

        _spawnedReinforcements = true;
        _requestQueued = false;
        _granted = false;
        _attackDisabled = false;
        hasAttackedOrDied = false;
        currentState = BirdState.Idle;
        postRespawnDelayTimer = 0f;

        originalPosition = spawnPos;
        originalRotation = transform.rotation;
        originalScale = transform.localScale != Vector3.zero ? transform.localScale : Vector3.one;
        transform.position = spawnPos;
        transform.localScale = originalScale;

        autoDetectPlayer = false;
        overrideTarget = null;
        harmless = false;

        EnsureComponents();
        InitializeHoverProfile();
        RestoreMaterialsOpaque();
        SetAlpha(1f);
        PlayAnim(idleAnimName);
    }

    private IEnumerator StartReinforcementAttackAfterDelay(float delay)
    {
        if (delay > 0f) yield return BirdWait(delay);
        if (this != null && isActiveAndEnabled && currentState == BirdState.Idle)
        {
            StartAttackSequence();
        }
    }

    private void TryDespawnAfterPlayerPassed()
    {
        if (DespawnBehindPlayerDistance <= 0f) return;
        if (currentState != BirdState.Idle && currentState != BirdState.Pending) return;
        if (playerTrans == null) EnsureComponents();
        if (playerTrans == null) return;

        if (playerTrans.position.x - originalPosition.x < DespawnBehindPlayerDistance) return;

        if (_requestQueued)
        {
            CancelRequest(true);
        }

        hasAttackedOrDied = true;
        gameObject.SetActive(false);
    }

    private IEnumerator AttackCoroutine()
    {
        float waited = _grantedQueueWait;

        // 舊路徑（示範俯衝等不走排程器的鳥）：吹風／鳥影壓制時等一下再開始；排程器放行的鳥（_granted）直接略過
        if (!_granted)
        {
            float legacyWait = 0f;
            while ((queueAttackDuringWind && IsWindPhase() && !IgnoresWind) || IsAllSuppressed)
            {
                currentState = BirdState.Pending;
                legacyWait += Time.deltaTime;
                if (maxQueueWaitSeconds > 0f && legacyWait > maxQueueWaitSeconds) { currentState = BirdState.Idle; yield break; }
                do yield return null; while (CutscenePaused);
            }
            if (UmbrellaZone.IsPlayerUnderUmbrella) { currentState = BirdState.Idle; yield break; }
            waited = legacyWait;
        }

        currentState = BirdState.Warning;
        _currentAttackType = ChooseAttackType(_granted, _grantedType);
        _granted = false;
        RollAttackProfile();   // ★1018 這一次攻擊的前搖／對準／下降速度（隨機＋定點加快）
        BirdAttackScheduler.Stat("LOCK");
        // 1. 程式切換為警報動畫 (worried)
        PlayAnim(warningAnimName);

        // ★ 前搖鎖定：在「發現玩家的瞬間」鎖住攻擊方向——之後的紅色路徑與俯衝都沿這條線，不再追蹤
        UpdateTargetPosition();
        _lockedDiveTarget = targetPosition;
        // ★1028 攻擊她前方：決定攻擊這一刻就挑好落點、鎖死（之後整段攻擊都不再改）
        bool aheadAttack = attackAheadOfPlayer && overrideTarget == null && playerTrans != null;
        if (aheadAttack)
        {
            float lo = Mathf.Max(0f, Mathf.Min(aheadMinDistance, aheadMaxDistance));
            float hi = Mathf.Max(aheadMinDistance, aheadMaxDistance);
            // ★1029 前方最遠 hiFront、後方最遠 hiBack；挑邊的機率正比於各自長度，加上距離均勻，落點就在 [-hiBack, +hiFront] 上均勻
            float hiFront = hi;
            float hiBack = (aheadBehindMaxDistance >= 0f) ? Mathf.Max(lo, aheadBehindMaxDistance) : hi;
            bool behind = false;
            if (aheadEitherSide)
            {
                float sum = hiFront + hiBack;
                behind = Random.value < (sum > 0.0001f ? hiBack / sum : 0.5f);   // ★1029 這次攻擊的所有試算同一邊
            }
            float dirX = behind ? -PlayerMoveDirX() : PlayerMoveDirX();
            float hiSide = behind ? hiBack : hiFront;                          // ★1029 這一邊的最遠距離
            float loSide = lo;                                                 // ★1029 這一邊的最近距離
            Vector3 pp0 = playerTrans.position;
            bool leftRedirect = leftBirdTargetsRight && transform.position.x < pp0.x;   // ★1029 鳥在她左邊：改打她右方 10～15 米
            if (leftRedirect)
            {
                behind = false;
                dirX = 1f;   // ★1029 世界 +X，不看她面向
                loSide = Mathf.Max(0f, Mathf.Min(leftBirdRightMin, leftBirdRightMax));
                hiSide = Mathf.Max(leftBirdRightMin, leftBirdRightMax);
            }

            // ★1028 先沿「預告完的俯衝起點 → 落點」這條直線試算鳥實際會撞到哪：
            //   優先挑直線上沒有岩柱、會直接撞到地面（loopable ground texture）的落點；試 aheadPlanTries 次都被擋，
            //   就用第一個落點、影子放在實際會撞到的表面（例如岩柱）上。影子＝撞擊點，鳥一定會碰到影子。
            Vector3 planStart = transform.position + (poseCue ? Vector3.up * Mathf.Max(0f, poseRiseHeight) : Vector3.zero);
            bool gotFirst = false, clear = false;
            RaycastHit firstHit = default, chosen = default;
            float chosenDist = 0f, firstDist = 0f;
            // ★1029 預測提前量：落點範圍中心＝她在鳥落地那一刻會在的位置（現在 X ＋ 水平速度 × (前搖＋俯衝時間)）；關掉或幾乎沒在走＝0，跟以前一樣
            float leadVx = aheadLeadByVelocity ? LatePlayerVx() : 0f;
            if (Mathf.Abs(leadVx) < 0.2f) leadVx = 0f;
            float lastT = 0f, lastCenterX = pp0.x, firstT = 0f, firstCenterX = pp0.x;
            for (int i = 0; i < Mathf.Max(1, aheadPlanTries); i++)
            {
                float d = Random.Range(loSide, hiSide);
                float aimX = AheadLeadAimX(pp0, planStart, dirX, d, leadVx, out lastT, out lastCenterX);   // ★1029 落點 X（含預測提前量）
                // 瞄落點正下方的地面（不是她身體中心的高度）：不然斜線要再往前延伸一段才碰到地面，實際落點會比 d 遠好幾米
                float aimY = pp0.y;
                if (RaycastSurface(new Vector3(aimX, pp0.y + 2f, planStart.z), Vector3.down, 30f, out RaycastHit g) && IsFloorCollider(g.collider)) aimY = g.point.y;
                Vector3 aim = new Vector3(aimX, aimY, planStart.z);
                Vector3 dir = aim - planStart; dir.z = 0f;
                if (dir.sqrMagnitude < 0.01f) dir = Vector3.down;
                if (dir.y > -0.15f * dir.magnitude) dir = new Vector3(dir.x, -0.15f * Mathf.Abs(dir.x) - 0.01f, 0f);   // 至少往下斜
                if (!RaycastSurface(planStart, dir.normalized, dir.magnitude + 40f, out RaycastHit h)) continue;
                if (!gotFirst) { gotFirst = true; firstHit = h; firstDist = d; firstT = lastT; firstCenterX = lastCenterX; }
                if (IsFloorCollider(h.collider)) { chosen = h; chosenDist = d; clear = true; break; }
            }
            if (clear || gotFirst)
            {
                RaycastHit use = clear ? chosen : firstHit;
                _aheadImpactPoint = use.point;
                _aheadImpactCollider = use.collider;
                _hasAheadImpact = true;
                _lockedDiveTarget = new Vector3(use.point.x, use.point.y, originalPosition.z);
                BirdAttackScheduler.Log("AHEAD", this, $"PlayerX={pp0.x:F1} 方向={(dirX > 0f ? "右" : "左")} 選{(leftRedirect ? "右方(鳥在左)" : (behind ? "後方" : "前方"))} {(clear ? chosenDist : firstDist):F1}m → 撞擊點({use.point.x:F1},{use.point.y:F1}) 撞到={(use.collider != null ? use.collider.name : "?")}{(clear ? "（地面）" : "（路上被擋）")} vx={leadVx:F1} T={(clear ? lastT : firstT):F2}s 預測中心={(clear ? lastCenterX : firstCenterX):F1}");
            }
            else
            {
                // 怎麼掃都沒碰到東西（理論上不會）：照原本挑一點
                _hasAheadImpact = false;
                // ★1028 原本落點高度用她的高度，她站岩柱／跳起時穿地防呆（lockY-2）會在地板上方，鳥就在半空淡出；改用落點 X 正下方的地板高度
                float fx = AheadLeadAimX(pp0, planStart, dirX, Random.Range(loSide, hiSide), leadVx, out lastT, out lastCenterX);   // ★1029 含預測提前量
                float fy = pp0.y;
                if (RaycastSurface(new Vector3(fx, pp0.y + 30f, 0f), Vector3.down, 80f, out RaycastHit fg)) fy = fg.point.y;
                _lockedDiveTarget = new Vector3(fx, fy, originalPosition.z);
            }
        }
        else _hasAheadImpact = false;
        _hasLockedDiveTarget = true;
        if (showAttackTelegraph) SetTelegraphVisible(true);
        if (BirdAttackScheduler.debugEnabled)
        {
            // 實際 runtime 用的是哪組數值：以這一行為準（鳥本身欄位已被導演覆寫過）
            float px = playerTrans != null ? playerTrans.position.x : 0f;
            BirdAttackScheduler.Log("LOCK", this,
                $"Mode={(_currentAttackType == BirdAttackType.FixedPosition ? "Current" : "Predicted")} QueueWait={waited:F1}s " +
                $"PlayerX={px:F1} vx={(_playerRb != null ? _playerRb.linearVelocity.x : 0f):F1} TargetX={_lockedDiveTarget.x:F1} Lead={(_lockedDiveTarget.x - px):F1} " +
                $"[warn={warningDuration:F1} descent={diveDescentSpeed:F1} align={diveAlignSpeed:F1} predT={_dbgPredT:F2} {(_currentAttackType == BirdAttackType.PredictedPosition ? (_dbgPrecise ? "準" : "寬鬆") + "偏移" + _dbgOffset.ToString("F1") + "m" : "")} maxPredT={maximumPredictionTime:F1} leadLimit={predictionDistanceLimit:F0} legacyType={(useLegacyBehaviorType ? behaviorType.ToString() : "off")}]");
            BirdAttackScheduler.Log("WARNING", this, $"Duration={warningDuration:F1}s");
        }

        // 2. 播放警告叫聲
        if (warningClip != null)
        {
            if (audioSource != null) audioSource.PlayOneShot(warningClip, AudioManager.SfxVolume);
            else AudioSource.PlayClipAtPoint(warningClip, transform.position, AudioManager.SfxVolume);
        }

        // ★1015 垂直慢速墜落（雷霆戰機式慢速彈幕）。
        //   舊版：前搖結束 → 沿鎖定點直線斜向高速俯衝（diveSpeed 12），再怎麼降速視覺上仍是「斜著撲過來」。
        //   新版：Lock-on 固定落點 → 前搖期間先水平移到落點正上方（diveAlignSpeed，有限速度、平滑加速）→
        //         垂直慢速下降（diveDescentSpeed，X 鎖死在落點上方）。
        //   整段只用 transform.position 移動；rb 保持 kinematic，不再同時寫 rb.linearVelocity
        //   （舊版兩邊都寫，位移有重複的風險）。
        float alignTargetX = _hasLockedDiveTarget ? _lockedDiveTarget.x : transform.position.x;

        // 3. 警報期（前搖）＋水平對準：前搖時間內鳥一邊「不安」一邊飄到落點正上方；
        //    距離太遠、前搖結束還沒到的話，繼續對準到到位為止（有逾時，被地形擋住就地開始下降）。
        float realWarnTime = _atkWarn;
        float warnT = 0f;
        float alignDist = Mathf.Abs(alignTargetX - transform.position.x);
        float alignTimeout = realWarnTime + alignDist / Mathf.Max(0.1f, _atkAlign) + 1.5f;
        bool aligned = alignDist < 0.05f || aheadAttack;   // ★1028 攻擊她前方：不先飛到落點上方，前搖只在原地做預告
        float alignV = 0f;
        float alignStartTime = BirdTime;
        string alignEndReason = aheadAttack ? "直線俯衝（不對準）" : (aligned ? "已在落點上方" : "");
        if (!aligned) BirdAttackScheduler.Log("ALIGN-START", this, $"BirdX={transform.position.x:F1} LockX={alignTargetX:F1} Distance={alignDist:F1}m AlignSpeed={diveAlignSpeed:F1}");
        // ★1010 姿勢預告的起點（紅線取消後，靠這個看出「牠要下來了、會落在哪」）
        Vector3 poseBaseScale = transform.localScale;
        float poseLift = 0f;
        Vector3 poseJitter = Vector3.zero;
        // ★1105 半追蹤的每次攻擊亂數：有的攻擊追得緊、有的鬆；再加一個固定的左右偏移（雜湊值），不會每次都剛好打在腳下
        float trackStartX = alignTargetX;
        float trackJitter = aheadAttack ? Random.Range(-aheadTrackJitter, aheadTrackJitter) : 0f;
        float trackStrength = (aheadAttack && aheadTrackStrength > 0f)
            ? (Random.value < Mathf.Clamp01(aheadTrackTightChance) ? aheadTrackStrength : aheadTrackStrength * 0.45f)
            : 0f;
        bool late = lateLock && !aheadAttack && overrideTarget == null && playerTrans != null;   // ★1020 晚鎖定（示範俯衝不走這裡；★1028 攻擊她前方時也不走）
        if (late)
        {
            // ★1020 晚鎖定：飛到她頭上 lateLockHoverHeight 米、一路跟著她（瞄的點每幀照她的位置和速度更新），
            //   抖動那一刻才鎖定落點；落點只往前算「抖動＋從這個高度落到她身上」這一小段。
            float shake = poseCue ? Mathf.Max(0.15f, poseShakeSeconds) : 0.25f;
            float approachTime = Mathf.Max(0.35f, realWarnTime - shake);
            float maxApproach = approachTime + 2.5f;
            float apSpeed = lateLockApproachSpeed > 0f ? lateLockApproachSpeed : Mathf.Max(_atkAlign, 8f);
            float hoverFall = Mathf.Max(0.5f, lateLockHoverHeight) / Mathf.Max(0.1f, _atkDescent);
            Vector3 apVel = Vector3.zero;
            RollLateLockPlan();
            _llSampN = 0; _llSampHead = 0; _llHaveVx = false;
            float lt = 0f;
            alignDist = 1f;   // 讓後面的 ALIGN-DONE 照樣印
            alignEndReason = "晚鎖定";
            BirdAttackScheduler.Log("ALIGN-START", this, $"晚鎖定：飛到她頭上 {lateLockHoverHeight:F1}m 跟著她 BirdX={transform.position.x:F1} PlayerX={playerTrans.position.x:F1}");
            while (true)
            {
                lt += Time.deltaTime;
                Vector3 pp = playerTrans.position;
                LateTrackSample(pp.x);
                // ★1028 到頭上就鎖定：追的點只是她正上方（不加預判），她換方向時追的點不會跳到另一邊
                float aimX = lateLockAtArrival ? pp.x : LateLockAimX(pp, shake + hoverFall);
                Vector3 goal = new Vector3(aimX, pp.y + lateLockHoverHeight, transform.position.z);
                Vector3 cur = transform.position;
                Vector3 next = Vector3.SmoothDamp(cur, goal, ref apVel, Mathf.Max(0.05f, lateLockSmoothTime), apSpeed);
                Vector3 mv = next - cur;
                if (mv.sqrMagnitude > 1e-6f && SweepForSurface(mv.normalized, mv.magnitude + 0.4f, out Vector3 _))
                {
                    // 前面有岩柱／掩體：不穿過去，只做上下
                    Vector3 vOnly = new Vector3(0f, mv.y, 0f);
                    next = (vOnly.sqrMagnitude > 1e-6f && !SweepForSurface(vOnly.normalized, vOnly.magnitude + 0.4f, out Vector3 _)) ? cur + vOnly : cur;
                    apVel.x = 0f;
                }
                transform.position = next;
                if (poseCue) transform.localScale = poseBaseScale * Mathf.Lerp(1f, posePuffScale, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(lt / approachTime)));
                _lockedDiveTarget = new Vector3(aimX, pp.y, originalPosition.z);   // 頭一路轉向現在瞄的點（Update 的 showAttackAngleCue）
                UpdateLandingShadow(aimX, false, 0f);   // 還在跟著她：淡淡的影子跟著瞄準點走
                bool near = Mathf.Abs(goal.x - next.x) < 0.8f && Mathf.Abs(goal.y - next.y) < 0.8f;
                if ((lt >= approachTime && near) || lt >= maxApproach) break;
                do yield return null; while (CutscenePaused);
            }

            // 鎖定：從現在的高度落到她身上要多久，落點就只往前算這麼久（＋抖動）
            Vector3 pc = playerTrans.position;
            LateTrackSample(pc.x);
            float fallT = Mathf.Max(0f, transform.position.y - pc.y) / Mathf.Max(0.1f, _atkDescent);
            // ★1028 到頭上就鎖定：落點＝鳥現在的正下方，之後不再水平移動（不會閃現）
            alignTargetX = lateLockAtArrival ? transform.position.x : LateLockAimX(pc, shake + fallT);
            _lockedDiveTarget = new Vector3(alignTargetX, pc.y, originalPosition.z);
            if (BirdAttackScheduler.debugEnabled)
            {
                BirdAttackScheduler.Log("LOCK-LATE", this,
                    $"Mode={(_currentAttackType == BirdAttackType.FixedPosition ? "Current" : "Predicted")} 跟了{lt:F1}s PlayerX={pc.x:F1} 實際vx={LateVx():F1}（剛體{LatePlayerVx():F1}） " +
                    $"TargetX={alignTargetX:F1} Lead={(alignTargetX - pc.x):F1} 抖{shake:F2}s＋落{fallT:F2}s 高{(transform.position.y - pc.y):F1}m " +
                    $"{(_llPrecise ? "準" : "寬鬆")}{(pushBackMode && _llBlock ? "／停著擋前" : "")}");
            }

            // 抖動（下墜前最後的預告）：這段 X 收到鎖定點上方，不再跟她
            float st = 0f;
            while (st < shake)
            {
                st += Time.deltaTime;
                transform.position -= poseJitter;
                if (!lateLockAtArrival)
                {
                    Vector3 sp = transform.position;
                    sp.x = Mathf.MoveTowards(sp.x, alignTargetX, apSpeed * Time.deltaTime);
                    transform.position = sp;
                }
                poseJitter = poseCue ? new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), 0f) * poseShakeAmount : Vector3.zero;
                transform.position += poseJitter;
                UpdateLandingShadow(alignTargetX, true, 0f);   // 抖動時落點已鎖定：影子固定在落點
                do yield return null; while (CutscenePaused);
            }
            transform.position -= poseJitter;
            poseJitter = Vector3.zero;

            // 抖完還沒飛到落點上方（例如她突然往回走，落點一下子換到她前方）：
            //   用同樣的速度上限繼續飛過去，最多再等 0.6 秒；不再直接把 X 設成落點（那樣會瞬移）。
            float extraT = 0f;
            while (Mathf.Abs(alignTargetX - transform.position.x) > 0.05f && extraT < 0.6f)
            {
                extraT += Time.deltaTime;
                Vector3 cur = transform.position;
                float step = apSpeed * Time.deltaTime;
                Vector3 dir = new Vector3(Mathf.Sign(alignTargetX - cur.x), 0f, 0f);
                if (SweepForSurface(dir, Mathf.Min(step, Mathf.Abs(alignTargetX - cur.x)) + 0.4f, out Vector3 _)) break;   // 前面有岩柱／掩體：就地落下
                cur.x = Mathf.MoveTowards(cur.x, alignTargetX, step);
                transform.position = cur;
                UpdateLandingShadow(alignTargetX, true, 0f);   // ★1029 先移動再更新，影子才不會慢一幀
                do yield return null; while (CutscenePaused);
            }
            aligned = true;
            warnT = realWarnTime;
        }
        else
        while (warnT < realWarnTime || !aligned)
        {
            warnT += Time.deltaTime;
            if (poseCue)
            {
                transform.position -= poseJitter;   // 上一幀的抖動先扣回
                poseJitter = Vector3.zero;
                float k = Mathf.Clamp01(warnT / realWarnTime);
                float rise = poseRiseHeight * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k / Mathf.Max(0.05f, poseRiseShare)));
                transform.position += Vector3.up * (rise - poseLift);
                poseLift = rise;
                transform.localScale = poseBaseScale * Mathf.Lerp(1f, posePuffScale, Mathf.SmoothStep(0f, 1f, k));
                if (aligned && realWarnTime - warnT <= poseShakeSeconds)
                {
                    poseJitter = new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), 0f) * poseShakeAmount;
                    transform.position += poseJitter;
                }
            }
            if (!aligned)
            {
                // 平滑加速到 diveAlignSpeed，不瞬移
                alignV = Mathf.MoveTowards(alignV, _atkAlign, Mathf.Max(14f, _atkAlign * 2.5f) * Time.deltaTime);   // 加速度跟著最高速走，快的設定也不會拖很久才加速上去
                float dxAlign = alignTargetX - transform.position.x;
                float stepAlign = Mathf.Min(Mathf.Abs(dxAlign), alignV * Time.deltaTime);
                Vector3 alignDir = new Vector3(Mathf.Sign(dxAlign), 0f, 0f);
                if (stepAlign > 0f && SweepForSurface(alignDir, stepAlign + 0.4f, out Vector3 _))
                {
                    aligned = true;   // 被地形／掩體擋住：就地開始下降，不要永遠卡在對準
                    alignEndReason = "被地形擋住（" + (_lastSweepCollider != null ? _lastSweepCollider.name : "?") + "）";
                }
                else
                {
                    Vector3 ap = transform.position;
                    ap.x += alignDir.x * stepAlign;
                    transform.position = ap;
                    if (Mathf.Abs(alignTargetX - ap.x) < 0.02f) { aligned = true; alignEndReason = "到位"; }
                }
                if (!aligned && BirdTime - alignStartTime > alignTimeout) { aligned = true; alignEndReason = "逾時"; }
            }
            // ★1105 半追蹤：前搖期間落點（影子）慢慢滑向她「會在的位置」，最後 aheadTrackLockSeconds 秒才鎖死，所以看得到、躲得掉
            if (aheadAttack && trackStrength > 0f && playerTrans != null && warnT < realWarnTime - aheadTrackLockSeconds)
            {
                Vector3 tp = playerTrans.position;
                float tvx = LatePlayerVx();
                float remain = Mathf.Max(0f, realWarnTime - warnT);
                float fly = Vector2.Distance(new Vector2(transform.position.x, transform.position.y), new Vector2(tp.x, tp.y)) / Mathf.Max(0.5f, aheadDiveSpeed);
                float predX = tp.x + Mathf.Clamp(tvx * (remain + fly), -aheadTrackMaxLead, aheadTrackMaxLead);
                float wantX = Mathf.Lerp(trackStartX, predX + trackJitter, trackStrength);
                alignTargetX = Mathf.MoveTowards(alignTargetX, wantX, Mathf.Max(0.5f, aheadTrackSpeed) * Time.deltaTime);
                if (RaycastSurface(new Vector3(alignTargetX, tp.y + 2f, transform.position.z), Vector3.down, 30f, out RaycastHit tg) && IsFloorCollider(tg.collider))
                {
                    _aheadImpactPoint = tg.point;
                    _aheadImpactCollider = tg.collider;
                    _hasAheadImpact = true;
                    _lockedDiveTarget = new Vector3(alignTargetX, tg.point.y, originalPosition.z);
                }
                else _lockedDiveTarget.x = alignTargetX;
            }
            if (showAttackTelegraph) UpdateTelegraphLine();
            UpdateLandingShadow(alignTargetX, true, 0f);   // 落點影子（一般前搖：落點一開始就鎖定）
            do yield return null; while (CutscenePaused);
        }
        if (poseCue)
        {
            transform.position -= poseJitter;          // ★1010 下墜：抖動收掉、身體收回原本大小（「收翅俯衝」）
            transform.localScale = poseBaseScale;
        }
        SetTelegraphVisible(false);   // 既有紅線：沒開（showAttackTelegraph=false）時這行只是保險；任何路徑都不會殘留
        if (alignDist >= 0.05f) BirdAttackScheduler.Log("ALIGN-DONE", this, $"結果={alignEndReason} 花了{BirdTime - alignStartTime:F1}s 最終X誤差={Mathf.Abs(alignTargetX - transform.position.x):F2}m");

        // 從鳥「現在的位置」垂直落下。對準被地形擋住、逾時、或晚鎖定沒追上時，鳥跟落點還有一段距離，
        //   下降迴圈每幀把 X 設成 alignTargetX 會讓牠瞬移過去，所以這裡把落點改成牠現在的 X。
        if (!aheadAttack)   // ★1028 攻擊她前方：落點不改，直線衝過去
        {
            alignTargetX = transform.position.x;
            _lockedDiveTarget.x = alignTargetX;
        }

        // 4. 程式切換為飛行動畫並播放振翅音效
        PlayAnim(diveAnimName);
        if (flapClip != null)
        {
            if (audioSource != null) audioSource.PlayOneShot(flapClip, AudioManager.SfxVolume);
            else AudioSource.PlayClipAtPoint(flapClip, transform.position, AudioManager.SfxVolume);
        }
        currentState = BirdState.Diving;
        BirdAttackScheduler.Stat("DIVE");
        float descentStartY = transform.position.y;
        float lockY = _hasLockedDiveTarget ? _lockedDiveTarget.y : (playerTrans != null ? playerTrans.position.y : descentStartY - 4f);
        float heightToTarget = Mathf.Max(0f, descentStartY - lockY);
        if (BirdAttackScheduler.debugEnabled)
        {
            BirdAttackScheduler.Log("DIVE", this, $"DescentSpeed={diveDescentSpeed:F1}m/s 到落點高度={heightToTarget:F1}m ExpectedDescentTime={heightToTarget / Mathf.Max(0.1f, diveDescentSpeed):F2}s LockX={alignTargetX:F1}");
            _diveStartPos = transform.position;
        }
        _minPlayerDist = float.MaxValue;
        _minBodyGap = float.MaxValue;
        _diveStartTime = BirdTime;

        // 垂直向下；X 鎖死在落點上方，下降期間完全不看玩家位置
        diveDirection = Vector3.down;
        float faceX = playerTrans != null ? Mathf.Sign(playerTrans.position.x - transform.position.x) : 1f;
        Vector3 lookDown = new Vector3(faceX * 0.35f, -1f, 0f).normalized;   // 稍微低頭朝玩家那側，避免 LookRotation 與 up 平行

        // ★1028 攻擊她前方：從現在的位置沿直線衝向鎖定的落點（衝過落點就一路插進地面）
        float diveSpd = _atkDescent;
        if (aheadAttack)
        {
            Vector3 toTarget = new Vector3(alignTargetX - transform.position.x, lockY - transform.position.y, 0f);
            if (toTarget.sqrMagnitude < 0.01f) toTarget = Vector3.down;
            diveDirection = toTarget.normalized;
            if (diveDirection.y > -0.15f) diveDirection = new Vector3(diveDirection.x, -0.15f, 0f).normalized;   // 落點比鳥還高（少見）：至少往下斜，一定會碰到地面
            diveSpd = Mathf.Max(0.5f, aheadDiveSpeed);
            if (Mathf.Abs(diveDirection.x) > 0.05f) lookDown = diveDirection;
        }

        // 5. 垂直慢速下降，直到命中玩家、護盾或地面
        float diveTimer = 0f;
        // ★1029 影子跟著鳥時的進度（斜衝）：起點到鎖定落點的總距離
        Vector3 diveStartPos29 = transform.position;
        float diveTotalDist29 = Vector2.Distance(new Vector2(diveStartPos29.x, diveStartPos29.y), new Vector2(alignTargetX, lockY));
        // 逾時：預估下降時間（從現在高度到玩家腳下 2.5 公尺）＋ 2 秒，最少 5 秒。慢速下降不會被舊的固定 5 秒誤判。
        float expectedDescent = aheadAttack
            ? (Vector2.Distance(transform.position, new Vector2(alignTargetX, lockY)) + 2.5f) / diveSpd
            : Mathf.Max(0f, descentStartY - (lockY - 2.5f)) / Mathf.Max(0.1f, _atkDescent);
        float maxDiveDuration = Mathf.Max(5.0f, expectedDescent + 2.0f);
        Vector3 lastCheckPos = transform.position;
        float stagnationTimer = 0f;

        while (currentState == BirdState.Diving)
        {
            diveTimer += Time.deltaTime;
            stagnationTimer += Time.deltaTime;

            // 超時防呆：保險，視為撞地插地
            if (diveTimer >= maxDiveDuration)
            {
                Debug.LogWarning($"【鳥群系統】{gameObject.name} 下降逾時，觸發插地淡出！");
                OnHitGround();
                yield break;
            }

            // 停滯卡死防呆：只有在接近地表高度時，若卡住位移小於 0.08m 超過 0.5s 才判定撞擊 (絕不在半空中誤判定)
            if (stagnationTimer >= 0.5f)
            {
                float movedDist = Vector3.Distance(transform.position, lastCheckPos);
                // ★1028 用「鎖定落點高度」判斷，不用玩家即時高度：她跳起或站在岩柱上時舊門檻會高過地面，鳥會在半空中就淡出
                if (movedDist < 0.08f && transform.position.y <= (lockY + 1.0f))
                {
                    Debug.LogWarning($"【鳥群系統】{gameObject.name} 下降觸地停滯，判定插地！");
                    OnHitGround();
                    yield break;
                }
                lastCheckPos = transform.position;
                stagnationTimer = 0f;
            }

            // ★ 落地掃描：沿下降方向掃這一幀會走過的距離，碰到地面／岩石／掩體就停在表面，就地縮小消失
            float sweepLen = diveSpd * Time.deltaTime + 0.4f;
            if (SweepForSurface(diveDirection, sweepLen, out Vector3 surfacePoint))
            {
                transform.position = surfacePoint - diveDirection * 0.12f;
                // 診斷：離鎖定落點的高度還很高（> 2.5 公尺）就被環境擋下，記成「被環境提前終止」，並印出擋住它的碰撞體
                float aboveTarget = transform.position.y - lockY;
                if (aboveTarget > 2.5f)
                {
                    BirdAttackScheduler.Stat("DIVE-ENV");
                    BirdAttackScheduler.Log("DIVE-END-ENV", this, $"Collider={(_lastSweepCollider != null ? _lastSweepCollider.name : "?")} 離落點高度={aboveTarget:F1}m");
                }
                OnHitGround();
                yield break;
            }

            // 最低高度防穿防呆：若掉落到地表以下（掃描沒抓到的邊緣情況），也立刻就地消失
            // ★1028 用「鎖定落點高度」判斷，不用玩家即時高度：她跳起或站在岩柱上時舊門檻會高過地面，鳥會在半空中就淡出
            float tunnelFloorY = (aheadAttack && _hasAheadImpact) ? (_aheadImpactPoint.y - 2.0f) : (lockY - 2.0f);
            if (transform.position.y < tunnelFloorY)
            {
                Debug.LogWarning($"【鳥群系統】{gameObject.name} 下降低於地表高度，觸發防穿插地！(門檻 y={tunnelFloorY:F1})");
                OnHitGround();
                yield break;
            }

            // 只動 Y：X 維持在鎖定落點上方（不追蹤玩家、不被物理推走）
            Vector3 dp = transform.position;
            if (aheadAttack)
            {
                dp += diveDirection * diveSpd * Time.deltaTime;   // ★1028 直線衝向落點
            }
            else
            {
                dp.x = alignTargetX;
                dp.y -= _atkDescent * Time.deltaTime;
            }
            transform.position = dp;
            float shadowProgress = heightToTarget > 0.01f ? (descentStartY - dp.y) / heightToTarget : 1f;
            if (aheadAttack)   // ★1029 斜衝：用「離落點剩多遠」算進度，影子才會隨距離變大變深
                shadowProgress = diveTotalDist29 > 0.01f ? 1f - Vector2.Distance(new Vector2(dp.x, dp.y), new Vector2(alignTargetX, lockY)) / diveTotalDist29 : 1f;
            UpdateLandingShadow(alignTargetX, true, Mathf.Clamp01(shadowProgress));   // 落點影子：越往下越大越深

            FaceDirection(lookDown, Vector3.up, Vector3.zero, 8f);   // ★1022 翻面不破圖（俯衝：水平分量本來就只有 0.35）

            // 命中判定：當鳥撲擊接近目標時結算
            if (playerTrans != null)
            {
                float distToPlayer = Vector2.Distance(new Vector2(transform.position.x, transform.position.y), new Vector2(playerTrans.position.x, playerTrans.position.y));
                // ★1109 身體外框距離：鳥尖到「玩家模型外框中心 ± 半寬半高」矩形的距離（在框內＝0）
                float bodyGap = BodyGap(new Vector2(transform.position.x, transform.position.y), GetPlayerBodyCenter(playerTrans), bodyHalfWidth, bodyHalfHeight);
                if (bodyGap < _minBodyGap) _minBodyGap = bodyGap;
                if (distToPlayer < _minPlayerDist) { _minPlayerDist = distToPlayer; _minDistPlayerX = playerTrans.position.x; _minDistBirdX = transform.position.x; _minDistTime = BirdTime - _diveStartTime; }
                
                // 1. 優先檢查護盾：當護盾啟動時，只要鳥觸及護盾外圍 (2.4 米)，立刻在護盾表面彈飛！
                PlayerShield shield = playerTrans.GetComponentInChildren<PlayerShield>();
                if (shield == null) shield = playerTrans.GetComponentInParent<PlayerShield>();

                if (shield != null && shield.IsShieldActive)
                {
                    if (distToPlayer <= 2.4f)
                    {
                        Debug.LogWarning($"🛡️【鳥群系統】{gameObject.name} 撞擊玩家護盾外圍！立即觸發彈飛！");
                        BounceOff(shield);
                        yield break;
                    }
                }
                else
                {
                    // 2. 護盾未開啟：★1109 鳥尖碰到玩家身體外框才算（bodyHitTest 關＝舊的圓形 hitRadius）
                    bool bodyHit = bodyHitTest ? bodyGap <= bodyHitMargin : distToPlayer <= hitRadius;
                    if (bodyHit)
                    {
                        // 主動石化硬撐中：她是石頭，啄不動，直接彈飛（企劃：按住不放＝抗風抗鳥）
                        PlayerPetrification pet = playerTrans.GetComponentInParent<PlayerPetrification>();
                        if (pet == null) pet = playerTrans.GetComponentInChildren<PlayerPetrification>();
                        if (pet != null && pet.isPetrified)
                        {
                            Debug.LogWarning($"🪨【鳥群系統】{gameObject.name} 撞上石化硬撐中的主角！啄不動，彈飛！");
                            BounceOff(null);
                            yield break;
                        }

                        if (PlayerMovement.IsHardCutsceneLocked || PlayerRespawnSystem.IsAnyRespawning)
                        {
                            // 文字卡／轉場／重生進行中：她被演出凍住，不算被啄到（09-04 log：綠洲的 M3 卡播到一半被鳥啄死、黑屏重生疊在卡上）
                            BounceOff(null);
                            yield break;
                        }

                        if (harmless)
                        {
                            // ★0905 示範俯衝：碰到她也只是彈開
                            BounceOff(null);
                            yield break;
                        }

                        if (PlayerPetrification.IsGodMode)
                        {
                            Debug.LogWarning($"🛡️【無敵模式】{gameObject.name} 撲擊命中無敵主角！鳥怪正常彈開，主角不觸發死亡重生！");
                        }
                        else if (retreatInsteadOfKill)
                        {
                            // ★1001 逼退取代死亡：沿玩家前進方向的反方向推她，製造「前進有阻力」
                            //   上面所有既有豁免（石化硬撐／護盾／演出鎖定／harmless／無敵）都在這之前，
                            //   行為完全沒變；這裡只取代最後那條「命中即死」。
                            BirdAttackScheduler.Stat("HIT");
                            BirdAttackScheduler.Stat("RETREAT");
                            BirdAttackScheduler.Log("HIT", this, $"bodyGap={bodyGap:F2}m pivotDist={distToPlayer:F2}m");
                            BirdAttackScheduler.Log("RETREAT", this, $"push={retreatPushSpeed:F1}x{retreatPushDuration:F2}s");
                            ApplyPlayerRetreat();
                        }
                        else
                        {
                            BirdAttackScheduler.Stat("HIT");
                            BirdAttackScheduler.Log("HIT", this, $"Kill→墜落出畫面→Respawn bodyGap={bodyGap:F2}m pivotDist={distToPlayer:F2}m");
                            PlayerRespawnSystem respawn = playerTrans.GetComponentInChildren<PlayerRespawnSystem>();
                            if (respawn == null) respawn = playerTrans.GetComponentInParent<PlayerRespawnSystem>();
                            if (respawn != null) respawn.TriggerRespawnFallOffScreen();   // ★1206 先垂直掉出畫面再漸黑重生（開關在 PlayerRespawnSystem.birdDeathFallOffScreen）
                        }
                        BounceOff(null);
                        yield break;
                    }
                }
            }

            do yield return null; while (CutscenePaused);
        }
    }

    // ── ★1109 身體外框命中 ─────────────────────────────────
    // 玩家模型（SkinnedMeshRenderer）的外框中心才是她真正的身體中心，不是腳下的原點；快取起來不每幀搜尋
    private static Transform s_bodyOwner;
    private static Renderer s_bodyRend;
    private static Collider s_bodyCol;

    /// <summary>玩家身體中心（世界座標 x,y）：優先模型外框中心，沒有就用 Collider 中心，再沒有用原點。</summary>
    public static Vector2 GetPlayerBodyCenter(Transform player)
    {
        if (player == null) return Vector2.zero;
        // 換人／換場景／模型被銷毀或關掉 → 重新找
        if (s_bodyOwner != player || (s_bodyRend == null && s_bodyCol == null) || (s_bodyRend != null && !s_bodyRend.gameObject.activeInHierarchy))
        {
            s_bodyOwner = player; s_bodyRend = null; s_bodyCol = null;
            float best = 0f;
            foreach (SkinnedMeshRenderer r in player.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (!r.enabled) continue;
                float a = r.bounds.size.x * r.bounds.size.y;
                if (r.name == "model") a += 1000000f;   // 名叫 model 的優先
                if (a > best) { best = a; s_bodyRend = r; }
            }
            if (s_bodyRend == null) s_bodyCol = player.GetComponentInChildren<Collider>();
        }
        if (s_bodyRend != null) { Vector3 c = s_bodyRend.bounds.center; return new Vector2(c.x, c.y); }
        if (s_bodyCol != null) { Vector3 c = s_bodyCol.bounds.center; return new Vector2(c.x, c.y); }
        return new Vector2(player.position.x, player.position.y);
    }

    /// <summary>點到以 center 為中心、半寬半高的矩形之距離（在框內＝0）。</summary>
    public static float BodyGap(Vector2 point, Vector2 center, float halfW, float halfH)
    {
        float dx = Mathf.Max(0f, Mathf.Abs(point.x - center.x) - halfW);
        float dy = Mathf.Max(0f, Mathf.Abs(point.y - center.y) - halfH);
        return Mathf.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>
    /// ★0920 攻擊被中斷／取消時，保證紅色攻擊路徑一定被關掉。
    ///
    /// Root Cause：AttackCoroutine 的正常流程是「前搖結束 → SetTelegraphVisible(false) → 俯衝」，
    /// 而 BounceOff() / OnHitGround() 會先呼叫 StopAllCoroutines()。前搖期間被護盾撞到時，
    /// 協程就停在 while 迴圈裡，那行關閉永遠跑不到，紅線（useWorldSpace 的 LineRenderer）
    /// 會凍在半空，直到物件被 SetActive(false) 才一起消失。
    ///
    /// 這裡不新增第二個控制來源——仍然只呼叫既有的 SetTelegraphVisible()，
    /// 只是把「取消攻擊必須清掉預告」這件事收斂成一個所有中斷路徑共用的入口。
    /// 正常的 Lock-on／Warning 時長／Laser 開關時機／Lunge 時機完全沒有動。
    /// </summary>
    private void ClearAttackTelegraph()
    {
        _hasLockedDiveTarget = false;
        _hasAheadImpact = false;
        SetTelegraphVisible(false);
        HideLandingShadow();
    }

    // ── 落點影子 ─────────────────────────────────────────
    // 獨立的根物件（不掛在鳥底下）：鳥本身會縮放、旋轉、被關掉，掛在底下影子會跟著變形或一起消失
    private SpriteRenderer _landingShadow;
    private static Sprite _landingShadowSprite;

    /// <summary>
    /// 在 x 的正下方地面（或岩柱頂）顯示落點影子。
    /// locked＝已鎖定落點；progress＝下降進度 0（還在高處）～1（到落點高度）。
    /// </summary>
    private void UpdateLandingShadow(float x, bool locked, float progress)
    {
        if (!showLandingShadow) { HideLandingShadow(); return; }

        // ★1029 影子跟著鳥：忽略傳進來的 x 與撞擊點固定，每幀用鳥現在的 X 往正下方找地面；前搖也用「已鎖定」濃度（比跟蹤中的淡影明顯）
        if (landingShadowFollowsBird) { x = transform.position.x; locked = true; }

        // ★1028 攻擊她前方（直線俯衝）：影子固定在試算出來的撞擊點，不再從落點往正下方找
        if (_hasAheadImpact && !landingShadowFollowsBird)
        {
            PlaceLandingShadow(_aheadImpactPoint.x, _aheadImpactPoint, _aheadImpactCollider, locked, progress);
            return;
        }

        // 從鳥的高度往下掃，找第一個實體表面（跟俯衝撞地用同一套略過規則：自己、其他鳥、玩家、護盾、Trigger）
        Vector3 origin = new Vector3(x, transform.position.y, transform.position.z);
        RaycastHit[] hits = Physics.BoxCastAll(origin, new Vector3(0.05f, 0.05f, 0.5f), Vector3.down, Quaternion.identity, 60f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        RaycastHit hit = default;
        bool found = false;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null) continue;
            if (hits[i].distance <= 0f && hits[i].point == Vector3.zero) continue;   // 一開始就重疊，沒有接觸點
            if (c.transform == transform || c.transform.IsChildOf(transform)) continue;
            if (c.GetComponentInParent<IndividualBirdEnemy>() != null) continue;
            if (c.CompareTag("Player") || c.GetComponentInParent<PlayerMovement>() != null || c.GetComponentInParent<PlayerShield>() != null) continue;
            if (hits[i].distance < best) { best = hits[i].distance; hit = hits[i]; found = true; }
        }
        if (!found) { HideLandingShadow(); return; }
        PlaceLandingShadow(x, hit.point, hit.collider, locked, progress);
    }

    private void PlaceLandingShadow(float x, Vector3 hitPoint, Collider hitCollider, bool locked, float progress)
    {
        if (_landingShadow == null)
        {
            GameObject go = new GameObject("[BirdLandingShadow] " + gameObject.name);
            _landingShadow = go.AddComponent<SpriteRenderer>();
            _landingShadow.sprite = GetLandingShadowSprite();
        }

        // 排序跟著底下的表面（地板、岩柱），z 往鏡頭靠一點點；主角在更前面，會蓋住影子
        SpriteRenderer surface = hitCollider != null ? hitCollider.GetComponentInParent<SpriteRenderer>() : null;
        _landingShadow.sortingLayerID = surface != null ? surface.sortingLayerID : 0;
        _landingShadow.sortingOrder = surface != null ? surface.sortingOrder + 1 : 1;
        float z = (surface != null ? surface.transform.position.z : hitPoint.z) - 0.02f;

        float p = Mathf.Clamp01(progress);
        float k = p * p;   // 前面變化慢、快落地時變化快，最後一刻最醒目
        float alpha = locked ? Mathf.Lerp(landingShadowLockedAlpha, landingShadowMaxAlpha, k) : landingShadowTrackingAlpha;
        float w = Mathf.Max(0.2f, hitRadius * landingShadowWidthScale) * (locked ? Mathf.Lerp(landingShadowStartScale, 1f, k) : landingShadowStartScale);

        _landingShadow.transform.position = new Vector3(x, hitPoint.y, z);
        _landingShadow.transform.rotation = Quaternion.identity;
        _landingShadow.transform.localScale = new Vector3(w, w * landingShadowHeightRatio, 1f);
        _landingShadow.color = new Color(landingShadowColor.r, landingShadowColor.g, landingShadowColor.b, alpha);
        _landingShadow.enabled = true;
    }

    private void HideLandingShadow()
    {
        if (_landingShadow != null) _landingShadow.enabled = false;
    }

    private void OnDestroy()
    {
        if (_landingShadow != null) Destroy(_landingShadow.gameObject);
    }

    /// <summary>程式產生的柔邊圓點（1 單位寬，不需要圖檔），所有鳥共用一張。</summary>
    private static Sprite GetLandingShadowSprite()
    {
        if (_landingShadowSprite != null) return _landingShadowSprite;
        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "BirdLandingShadowTex" };
        Color32[] px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = 1f - Mathf.Clamp01((d - 0.45f) / 0.55f);   // 中心實心，外圈柔邊
                a = a * a * (3f - 2f * a);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply();
        _landingShadowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        _landingShadowSprite.name = "BirdLandingShadow";
        return _landingShadowSprite;
    }

    private void OnDisable()
    {
        if (_registeredReinforcement)
        {
            _registeredReinforcement = false;
            _activeReinforcements = Mathf.Max(0, _activeReinforcements - 1);
        }

        // 物件被關掉／場景卸載時，紅線不留殘影（SetTelegraphVisible(false) 不會建立任何物件，可安全呼叫）
        ClearAttackTelegraph();
    }

    // ── 紅色攻擊路徑（前搖預告）─────────────────────────
    private void SetTelegraphVisible(bool on)
    {
        if (!on)
        {
            if (_telegraphLine != null) _telegraphLine.enabled = false;
            return;
        }

        if (_telegraphLine == null)
        {
            GameObject lineObj = new GameObject("[AttackTelegraph]");
            lineObj.transform.SetParent(transform, false);
            _telegraphLine = lineObj.AddComponent<LineRenderer>();
            _telegraphLine.useWorldSpace = true;
            _telegraphLine.positionCount = 2;
            _telegraphLine.textureMode = LineTextureMode.Stretch;
            _telegraphLine.alignment = LineAlignment.View;
            _telegraphLine.numCapVertices = 4;
            Shader sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh != null) _telegraphLine.material = new Material(sh);
            _telegraphLine.sortingOrder = 35;
        }
        _telegraphLine.startWidth = telegraphWidth;
        _telegraphLine.endWidth = telegraphWidth * 0.35f;
        _telegraphLine.enabled = true;
        UpdateTelegraphLine();
    }

    private void UpdateTelegraphLine()
    {
        if (_telegraphLine == null || !_telegraphLine.enabled || !_hasLockedDiveTarget) return;

        Vector3 from = transform.position;
        Vector3 to = _lockedDiveTarget;
        from.z = originalPosition.z;
        to.z = originalPosition.z;
        Vector3 dir = to - from;
        dir.z = 0f;
        float dist = dir.magnitude;
        if (dist < 0.01f) return;
        dir /= dist;
        Vector3 end = from + dir * (dist + telegraphOvershoot);

        _telegraphLine.SetPosition(0, from);
        _telegraphLine.SetPosition(1, end);

        // 呼吸閃爍，醒目但不搶戲
        float pulse = 0.55f + 0.45f * Mathf.Sin(BirdTime * 11f);
        Color head = telegraphColor; head.a = telegraphColor.a * pulse;
        Color tail = telegraphColor; tail.a = telegraphColor.a * pulse * 0.25f;
        _telegraphLine.startColor = head;
        _telegraphLine.endColor = tail;
    }

    /// <summary>沿俯衝方向掃描實體表面（地面、岩石、掩體）。略過自己、玩家、護盾、其他鳥與 Trigger。</summary>
    private Collider _lastSweepCollider;

    private bool SweepForSurface(Vector3 dir, float length, out Vector3 point)
    {
        point = Vector3.zero;
        if (!RaycastSurface(transform.position, dir, length, out RaycastHit hit)) return false;
        point = hit.point;
        _lastSweepCollider = hit.collider;
        return true;
    }

    /// <summary>從任意起點沿 dir 找第一個實體表面（略過規則同 SweepForSurface）。★1028 俯衝前試算撞擊點也用這個，兩邊判定一致。</summary>
    private bool RaycastSurface(Vector3 origin, Vector3 dir, float length, out RaycastHit result)
    {
        if (RaycastSurfaceAt(origin, dir, length, out result)) return true;
        // ★1028 地板在 Z 方向只有 ±0.13 厚、鳥停在 z≈-0.12，沿鳥的 z 打的射線可能擦過地板沒打到；改在 z=0 的遊玩平面再試一次
        if (Mathf.Abs(origin.z) > 0.001f)
        {
            origin.z = 0f;
            return RaycastSurfaceAt(origin, dir, length, out result);
        }
        return false;
    }

    private bool RaycastSurfaceAt(Vector3 origin, Vector3 dir, float length, out RaycastHit result)
    {
        result = default;
        if (dir.sqrMagnitude < 0.0001f) return false;

        RaycastHit[] hits = Physics.RaycastAll(origin, dir, length, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        bool found = false;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null) continue;
            Transform ct = c.transform;
            if (ct == transform || ct.IsChildOf(transform)) continue;
            if (c.GetComponentInParent<IndividualBirdEnemy>() != null) continue;
            if (c.CompareTag("Player") || c.GetComponentInParent<PlayerMovement>() != null || c.GetComponentInParent<PlayerShield>() != null) continue;
            if (hits[i].distance < best)
            {
                best = hits[i].distance;
                result = hits[i];
                found = true;
            }
        }
        return found;
    }

    /// <summary>★1028 這個碰撞體是不是地面（loopable ground texture 這類 Floor／Ground）。</summary>
    private static bool IsFloorCollider(Collider c)
    {
        if (c == null) return false;
        string t = c.gameObject.tag;   // 用字串比較：Tag 沒定義時 CompareTag 會噴錯
        if (t == "Floor" || t == "Ground") return true;
        string n = c.gameObject.name.ToLowerInvariant();
        return n.Contains("ground") || n.Contains("floor");
    }

    /// <summary>
    /// 自動判斷物件是否為地表、地形、掩體、岩石、石柱或實體障礙物
    /// </summary>
    private bool IsGroundOrObstacleObject(GameObject obj, Collider col)
    {
        if (obj == null) return false;

        // 【最關鍵保護】：只要鳥在空中 (高於玩家腳底 0.4 米以上)，絕對不是撞擊地面，直接忽略！
        if (playerTrans != null && transform.position.y > (playerTrans.position.y + 0.4f))
        {
            return false;
        }

        // 1. 排除玩家與護盾（由專用碰撞邏輯處理）
        if (obj.CompareTag("Player") || obj.name.ToLower().Contains("player") || obj.GetComponentInParent<PlayerMovement>() != null || obj.GetComponentInParent<PlayerShield>() != null)
        {
            return false;
        }

        // 2. 排除其他鳥類敵人（絕對禁止鳥與鳥互相碰觸誤判為撞地！）
        if (obj.GetComponent<IndividualBirdEnemy>() != null || obj.GetComponentInParent<IndividualBirdEnemy>() != null || 
            obj.name.ToLower().Contains("crow") || obj.name.ToLower().Contains("bird") || obj.name.ToLower().Contains("enemy"))
        {
            return false;
        }

        // 3. 排除背景、光影、相機、無形觸發區域
        string lowerName = obj.name.ToLower();
        if (lowerName.Contains("bg") || lowerName.Contains("background") || lowerName.Contains("light") || 
            lowerName.Contains("camera") || lowerName.Contains("confiner") || lowerName.Contains("bound") || 
            lowerName.Contains("detector") || lowerName.Contains("cactus"))
        {
            return false;
        }

        if (col != null && col.isTrigger)
        {
            if (obj.GetComponent<UmbrellaZone>() != null || obj.GetComponent<BirdAttackTriggerZone>() != null ||
                obj.GetComponent<BGMZone>() != null || obj.GetComponent<AmbientSoundTrigger>() != null ||
                obj.GetComponent<CameraSwitchZone>() != null || obj.GetComponent<JumpTriggerZone>() != null ||
                obj.GetComponent<JumpBoostZone>() != null)
            {
                return false;
            }

            // 若不是掩體且為 Trigger，排除
            if (obj.GetComponent<WindShelter>() == null && obj.GetComponentInParent<WindShelter>() == null)
            {
                return false;
            }
        }

        // 4. 只有在接近地表時，碰到地面/掩體/岩石才算撞地
        if (obj.CompareTag("Floor") || obj.CompareTag("Ground") || lowerName.Contains("floor") || lowerName.Contains("ground") || lowerName.Contains("rock") || lowerName.Contains("pillar") || lowerName.Contains("shelter") || lowerName.Contains("wall"))
        {
            return true;
        }

        return false;
    }

    /// <summary>將鳥貼齊到目前卡入的最近表面上，避免插地判定觸發時位置已經穿入地面內部太深</summary>
    private void SnapToNearestSurface()
    {
        Vector3 dir = diveDirection.sqrMagnitude > 0.0001f ? diveDirection.normalized : Vector3.down;

        // 先沿著俯衝反方向找回目前卡住的那個表面
        if (Physics.Raycast(transform.position - dir * 1.5f, dir, out RaycastHit hit, 3.0f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider != null && hit.collider.transform != transform && !hit.collider.transform.IsChildOf(transform))
            {
                Vector3 snapped = hit.point - dir * 0.12f;
                snapped.z = originalPosition.z;
                transform.position = snapped;
                return;
            }
        }

        // 備援：直接往下找地面貼齊
        if (Physics.Raycast(transform.position + Vector3.up * 1.0f, Vector3.down, out RaycastHit downHit, 3.0f, ~0, QueryTriggerInteraction.Ignore))
        {
            Vector3 snapped = downHit.point;
            snapped.z = originalPosition.z;
            transform.position = snapped;
        }
    }

    private Quaternion stuckRotation; // 快取俯衝到地面的精確 2D 插地角度

    private void LateUpdate()
    {
        // 1. 最高層級：強制鎖死 Z 軸位置，防止 3D 鳥模型翅膀拍打或物理碰撞導致 Z 軸漂移穿模
        Vector3 pos = transform.position;
        pos.z = originalPosition.z;
        transform.position = pos;

        // 2. 當撞擊插在地面上時，維護俯衝插地姿態，防止 FBX 動畫切換導致姿態跑掉
        if (currentState == BirdState.Stuck)
        {
            transform.rotation = stuckRotation;
        }
    }

    private void UpdateTargetPosition()
    {
        if (playerTrans == null)
        {
            targetPosition = transform.position + Vector3.down * 15f;
            return;
        }

        // ★0905 示範俯衝：指定了目標點就衝那裡（例如手套旁的地面）
        if (overrideTarget != null)
        {
            targetPosition = new Vector3(overrideTarget.position.x, overrideTarget.position.y, originalPosition.z);
            return;
        }

        Vector3 playerPos = playerTrans.position;
        Vector3 groundTargetPos = new Vector3(playerPos.x, playerPos.y, originalPosition.z);

        // ★1001 路線預判：改瞄「等牠飛到時玩家會在的位置」。
        //   這支函式只在 AttackCoroutine 的 Warning 開頭被呼叫一次（lock-on 的那一刻），
        //   之後整段俯衝都沿鎖定的直線走，所以不會每幀重算，57 隻鳥也不會變成效能負擔。
        if (enableRoutePrediction && overrideTarget == null && _currentAttackType == BirdAttackType.PredictedPosition)
        {
            groundTargetPos.x = PredictPlayerX(playerPos);
        }

        // ★1006 預設忽略 behaviorType（舊版 PlayerOffset 殘留），所有鳥統一走「定點/預判」兩種；要保留舊行為請勾 useLegacyBehaviorType
        switch (useLegacyBehaviorType ? behaviorType : BirdBehavior.DirectPlayer)
        {
            case BirdBehavior.DirectPlayer:
                // 直衝發起時玩家所在的位置 (玩家可看準前兆跑開/跳躍閃避)
                targetPosition = groundTargetPos;
                break;

            case BirdBehavior.PlayerOffset:
                // 偏移預判攻擊：向玩家前方或後方偏移 targetOffset
                float xOffset = Random.value > 0.5f ? targetOffset : -targetOffset;
                targetPosition = new Vector3(playerPos.x + xOffset, groundTargetPos.y, originalPosition.z);
                break;

            case BirdBehavior.HomingPlayer:
                // 動態即時追蹤
                targetPosition = groundTargetPos;
                break;
        }
    }

    /// <summary>
    /// ★1001 預測玩家會經過的 X：PlayerX + PlayerVelocityX × PredictionTime。
    ///
    /// PredictionTime 完全沿用既有 attack flow 的時間，不另外建一套：
    ///     前搖/對準 ＝ max(warningDuration, 水平距離 ÷ diveAlignSpeed)
    ///     下降      ＝ 鳥到玩家高度的垂直距離 ÷ diveDescentSpeed
    ///   PredictionTime = (前搖/對準 + 下降) × predictionTimeMultiplier，再夾在 min/max 之間。
    ///
    /// 玩家站著不動 → velocityX ≈ 0 → 預判點自動收回她目前位置，不會把攻擊點推到很遠。
    /// 玩家往右跑 → 預判點在右邊；往左跑 → 在左邊，方向自動跟著速度正負號。
    /// 最後再用 predictionDistanceLimit 夾住，保證落點永遠在可反應範圍內。
    /// </summary>
    private float PredictPlayerX(Vector3 playerPos)
    {
        if (_playerRb == null && playerTrans != null)
        {
            _playerRb = playerTrans.GetComponent<Rigidbody>();
            if (_playerRb == null) _playerRb = playerTrans.GetComponentInParent<Rigidbody>();
            _playerMove = playerTrans.GetComponent<PlayerMovement>();
            if (_playerMove == null) _playerMove = playerTrans.GetComponentInParent<PlayerMovement>();
        }

        // 玩家的水平速度：優先用剛體實際速度（已含狼減速／拖曳／坡度折算），退而用指令速度
        float playerVx = 0f;
        if (_playerRb != null) playerVx = _playerRb.linearVelocity.x;
        else if (_playerMove != null) playerVx = _playerMove.CommandedHorizontalSpeed;

        // ★1010 逼她往回走：落點永遠在她前方或她身上，不打她的退路
        if (pushBackMode)
        {
            float fwd = levelForwardX >= 0f ? 1f : -1f;
            _predictCount++;
            if (_pushBackSeed == 0) _pushBackSeed = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this) | 1;
            float a1 = StableHash01(_pushBackSeed * 37 + _predictCount * 13 + 3);
            float a2 = StableHash01(_pushBackSeed * 97 + _predictCount * 53 + 11);
            float ahead = Mathf.Lerp(pushBackAheadMin, pushBackAheadMax, a2);
            if (playerVx * fwd <= -0.2f) { _dbgPrecise = false; _dbgOffset = fwd * ahead; return playerPos.x + fwd * ahead; }   // 她在往回走：落在她剛走過的地方
            if (Mathf.Abs(playerVx) < 0.2f)
            {
                bool block = a1 < Mathf.Clamp01(pushBackAheadChance);
                _dbgPrecise = !block; _dbgOffset = block ? fwd * ahead : 0f;
                return block ? playerPos.x + fwd * ahead : playerPos.x;   // 她停著：一部分落在前方一兩步擋路
            }
        }

        // 幾乎沒在動就不預判，直接打當下位置（避免站著不動時攻擊點亂跑）
        if (Mathf.Abs(playerVx) < 0.2f) return playerPos.x;

        float warnTime = _atkWarn;   // ★1018 吃這一次攻擊實際用的前搖／速度（RollAttackProfile），預判才會跟實際到達時間對上

        // ★1010 預判時間＝前搖 ＋ 鳥飛到「預判落點」的時間，是個不動點問題（落點越遠，鳥飛越久，時間越長，落點又更遠）。
        //   1005 只迭代 2 次，沒收斂：實測鎖定時用的預判時間 2.23 秒，鳥實際 1.9 秒就到了落點，
        //   落點比玩家真正會到的地方多 2 公尺左右，一直跑的玩家剛好在鳥到之前就過去了。
        //   現在迭代到收斂（落點每次只會修正「玩家速度／鳥速度」≈ 0.5 倍，6 次誤差 < 2%）。
        float predictionTime = minimumPredictionTime;
        float travelTimeGuess = 0f;
        float predictedX = playerPos.x;
        float sgn = Mathf.Sign(playerVx);
        for (int i = 0; i < 6; i++)
        {
            // ★1015 到達時間要照新的移動方式算：前搖期間水平對準（對準較久就延長，所以是 max）＋ 垂直下降到玩家高度。
            // 公式結構（預判時間 = 到達時間，落點 = 玩家位置 + 速度 × 預判時間）完全沒變，只是「到達時間」改吃新的移動模型。
            float alignTime = Mathf.Abs(transform.position.x - predictedX) / Mathf.Max(0.1f, _atkAlign);
            float descendTime = Mathf.Max(0f, transform.position.y + (poseCue ? poseRiseHeight : 0f) - playerPos.y) / Mathf.Max(0.1f, _atkDescent);   // ★1010 前搖會先往上提
            travelTimeGuess = descendTime;
            predictionTime = Mathf.Clamp((Mathf.Max(warnTime, alignTime) + travelTimeGuess) * predictionTimeMultiplier,
                                         minimumPredictionTime, maximumPredictionTime);
            predictedX = playerPos.x + Mathf.Clamp(playerVx * predictionTime, -predictionDistanceLimit, predictionDistanceLimit);
        }
        float lead = predictedX - playerPos.x;

        // ★1010 預判的「準度」：predictionPreciseChance（預設 70%）的攻擊打「剛好的攔截點」（再加 predictionPreciseOffset 公尺），
        //   其餘打「寬鬆點」：在 intercept ± predictionLooseRange 之間（沿玩家前進方向，正＝更前面）隨便落。
        //   用鳥名字＋第幾次預判做穩定雜湊，不是每次 Random：同一場同一隻鳥結果可重現。
        _predictCount++;
        float u1 = StableHash01(GetInstanceID() * 31 + _predictCount * 17 + 1);
        float u2 = StableHash01(GetInstanceID() * 131 + _predictCount * 71 + 7);
        bool precise = u1 < Mathf.Clamp01(predictionPreciseChance);
        float offset = precise
            ? predictionPreciseOffset
            : Mathf.Lerp(predictionLooseMin, predictionLooseMax, u2);
        if (pushBackMode && playerVx * levelForwardX > 0f) offset = Mathf.Max(0f, offset);   // ★1010 往前走時，寬鬆的攻擊也不落在她身後
        float finalLead = Mathf.Clamp(lead + sgn * offset, -predictionDistanceLimit - Mathf.Abs(predictionLooseMax), predictionDistanceLimit + Mathf.Abs(predictionLooseMax));
        _dbgPredT = predictionTime;
        _dbgPredLead = finalLead;
        _dbgPrecise = precise;
        _dbgOffset = sgn * offset;
        return playerPos.x + finalLead;
    }

    /// <summary>★1020 晚鎖定：這一次攻擊的穩定亂數（準／寬鬆、她停著時擋前面還是打她、擋多遠），攻擊開始抽一次，跟著她更新落點時不會每幀亂跳。</summary>
    private void RollLateLockPlan()
    {
        _predictCount++;
        int id = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        float u1 = StableHash01(id * 31 + _predictCount * 17 + 1);
        float u2 = StableHash01(id * 131 + _predictCount * 71 + 7);
        _llPrecise = u1 < Mathf.Clamp01(predictionPreciseChance);
        // 寬鬆的偏移只取一半：時間軸變短了，照原本 ±5 米幾乎都打不到
        _llOffset = _llPrecise ? predictionPreciseOffset : Mathf.Lerp(predictionLooseMin, predictionLooseMax, u2) * 0.5f;
        if (_pushBackSeed == 0) _pushBackSeed = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this) | 1;
        float a1 = StableHash01(_pushBackSeed * 37 + _predictCount * 13 + 3);
        float a2 = StableHash01(_pushBackSeed * 97 + _predictCount * 53 + 11);
        _llBlock = a1 < Mathf.Clamp01(pushBackAheadChance);
        _llAhead = Mathf.Lerp(pushBackAheadMin, pushBackAheadMax, a2);
    }

    /// <summary>★1020 她現在的水平速度（剛體實際速度，已含減速、坡度；沒有剛體就用指令速度）。</summary>
    private float LatePlayerVx()
    {
        if (_playerRb == null && playerTrans != null)
        {
            _playerRb = playerTrans.GetComponent<Rigidbody>();
            if (_playerRb == null) _playerRb = playerTrans.GetComponentInParent<Rigidbody>();
            _playerMove = playerTrans.GetComponent<PlayerMovement>();
            if (_playerMove == null) _playerMove = playerTrans.GetComponentInParent<PlayerMovement>();
        }
        if (_playerRb != null) return _playerRb.linearVelocity.x;
        if (_playerMove != null) return _playerMove.CommandedHorizontalSpeed;
        return 0f;
    }

    /// <summary>★1029 攻擊她前方的落點 X：中心＝她現在 X ＋ 水平速度 × 到達時間 T（T＝前搖 _atkWarn ＋ 直線俯衝時間，互相依賴所以疊代 3 次），再加上隨機偏移 dirX*d。leadVx=0 時就是 pp0.x + dirX*d。</summary>
    private float AheadLeadAimX(Vector3 pp0, Vector3 planStart, float dirX, float d, float leadVx, out float T, out float centerX)
    {
        centerX = pp0.x;
        T = _atkWarn;
        if (Mathf.Abs(leadVx) > 0f)
        {
            float maxLead = Mathf.Max(0f, aheadLeadMaxDistance);
            for (int k = 0; k < 3; k++)
            {
                float ax = centerX + dirX * d;
                T = _atkWarn + Vector2.Distance(planStart, new Vector2(ax, pp0.y)) / Mathf.Max(0.5f, aheadDiveSpeed);
                centerX = pp0.x + Mathf.Clamp(leadVx * T, -maxLead, maxLead);
            }
        }
        return centerX + dirX * d;
    }

    /// <summary>★1020 記一筆她的位置（跟著她的每一幀）。</summary>
    private void LateTrackSample(float x)
    {
        _llSampT[_llSampHead] = BirdTime;
        _llSampX[_llSampHead] = x;
        _llSampHead = (_llSampHead + 1) % LlSamples;
        if (_llSampN < LlSamples) _llSampN++;
        // 找 0.3 秒前（或最舊）的那一筆，算這段時間實際的水平速度
        int newest = (_llSampHead - 1 + LlSamples) % LlSamples;
        float tNow = _llSampT[newest];
        int oldest = newest;
        for (int k = 1; k < _llSampN; k++)
        {
            int idx = (newest - k + LlSamples) % LlSamples;
            oldest = idx;
            if (tNow - _llSampT[idx] >= 0.3f) break;
        }
        float dt = tNow - _llSampT[oldest];
        if (dt >= 0.12f)
        {
            _llVx = (_llSampX[newest] - _llSampX[oldest]) / dt;
            _llHaveVx = true;
        }
    }

    /// <summary>★1020 她現在的水平速度：有最近 0.12 秒以上的實際位移就用它，還沒有就用剛體速度。</summary>
    private float LateVx() { return _llHaveVx ? _llVx : LatePlayerVx(); }

    /// <summary>
    /// ★1020 晚鎖定：現在要瞄哪個 X。T＝從現在到落到她身上還要多久（抖動＋落下，約 1 秒）。
    /// 定點＝她的位置；預判＝她的位置＋速度×T（最多 lateLockMaxLead 米）；逼她往回走的規則照舊（往回走、停著時落在她前方或打她）。
    /// </summary>
    private float LateLockAimX(Vector3 pp, float T)
    {
        if (_currentAttackType == BirdAttackType.FixedPosition) return pp.x;
        float vx = LateVx();
        float fwd = levelForwardX >= 0f ? 1f : -1f;
        if (pushBackMode)
        {
            if (vx * fwd <= -0.2f) return pp.x + fwd * _llAhead;                          // 她在往回走：落在她剛走過的地方（她前方）
            if (Mathf.Abs(vx) < 0.2f) return _llBlock ? pp.x + fwd * _llAhead : pp.x;    // 她停著：一部分擋在前面一兩步，其餘打她
        }
        if (Mathf.Abs(vx) < 0.2f) return pp.x;
        float lead = Mathf.Clamp(vx * Mathf.Max(0f, T), -lateLockMaxLead, lateLockMaxLead);
        float off = _llOffset;
        if (pushBackMode && vx * fwd > 0f) off = Mathf.Max(0f, off);   // 往前走時，寬鬆的也不落在她身後
        return pp.x + lead + Mathf.Sign(vx) * off;
    }

    // 穩定的 0..1 偽亂數（同樣的輸入永遠同樣的結果）
    private static float StableHash01(int seed)
    {
        float s = Mathf.Sin(seed * 12.9898f) * 43758.5453f;
        return s - Mathf.Floor(s);
    }

    /// <summary>
    /// ★1001 命中逼退：沿玩家前進方向的反方向推她。
    ///
    /// 刻意重用既有的 PlayerMovement.ApplyWindPush() 管道，不新增平行的外力系統：
    ///   ・斜坡分支與平地分支都已經正確處理 windOffset（斜坡會投影到坡面）
    ///   ・已有 IsWindPushBlocked() 的防抖保護（撞到牆就停止施力）
    ///   ・只作用在水平方向，不會破壞 slope movement／boulder push／wolf drag-down／jump／gravity
    /// ApplyWindPush 單次只維持 0.15 秒，所以這裡用一小段協程持續補推到 retreatPushDuration。
    /// </summary>
    private void ApplyPlayerRetreat()
    {
        if (_playerMove == null && playerTrans != null)
        {
            _playerMove = playerTrans.GetComponent<PlayerMovement>();
            if (_playerMove == null) _playerMove = playerTrans.GetComponentInParent<PlayerMovement>();
        }
        if (_playerMove == null || retreatPushSpeed <= 0f || retreatPushDuration <= 0f) return;

        // 推的方向＝玩家前進方向的反方向。速度太小就用她的面向，面向也沒有就用「鳥往玩家的反方向」
        float forward = 0f;
        if (_playerRb != null && Mathf.Abs(_playerRb.linearVelocity.x) > 0.2f)
            forward = Mathf.Sign(_playerRb.linearVelocity.x);
        else if (Mathf.Abs(_playerMove.FacingDirection.x) > 0.01f)
            forward = Mathf.Sign(_playerMove.FacingDirection.x);
        else
            forward = Mathf.Sign(playerTrans.position.x - transform.position.x);

        if (Mathf.Approximately(forward, 0f)) forward = 1f;

        _playerMove.StartCoroutine(RetreatPushRoutine(_playerMove, -forward * retreatPushSpeed, retreatPushDuration));
    }

    // 協程掛在玩家身上執行：鳥自己可能在這段時間內被 Destroy，掛在鳥身上會被中斷
    private static System.Collections.IEnumerator RetreatPushRoutine(PlayerMovement pm, float pushX, float duration)
    {
        float t = 0f;
        while (t < duration && pm != null)
        {
            pm.ApplyWindPush(pushX);
            t += Time.deltaTime;
            do yield return null; while (CutscenePaused);
        }
    }

    /// <summary>
    /// 當撞擊地面物件時觸發 (由 GroundCollisionNotifier、物理碰撞或地表高度判定)
    /// </summary>
    public void OnHitGround()
    {
        if (currentState != BirdState.Diving) return;
        if (BirdAttackScheduler.debugEnabled && playerTrans != null)
        {
            Rigidbody prb = playerTrans.GetComponent<Rigidbody>();
            BirdAttackScheduler.Log("DIVE-RESULT", this, $"Mode={(_currentAttackType == BirdAttackType.FixedPosition ? "Current" : "Predicted")} 最近距離={_minPlayerDist:F1}m 最近身體外框距離={_minBodyGap:F2}m（第 {_minDistTime:F2}s，鳥X={_minDistBirdX:F1} 玩家X={_minDistPlayerX:F1}）鎖定落點X={_lockedDiveTarget.x:F1} 俯衝總時間={BirdTime - _diveStartTime:F2}s 實際下降距離={(_diveStartPos.y - transform.position.y):F1}m 平均垂直速度={(_diveStartPos.y - transform.position.y) / Mathf.Max(0.01f, BirdTime - _diveStartTime):F1}m/s 設定下降速度={diveDescentSpeed:F1} / 水平漂移={Mathf.Abs(transform.position.x - _diveStartPos.x):F2}m 現在玩家X={playerTrans.position.x:F1} 玩家vx={(prb != null ? prb.linearVelocity.x : 0f):F1}");
        }

        StopAllCoroutines(); // 立即停止俯衝攜程
        if (_hasAheadImpact)   // ★1028 驗收：實際撞到的位置跟影子（試算撞擊點）差多少
            BirdAttackScheduler.Log("AHEAD-HIT", this, $"撞到({transform.position.x:F2},{transform.position.y:F2}) 影子({_aheadImpactPoint.x:F2},{_aheadImpactPoint.y:F2}) 差 {Vector2.Distance(transform.position, _aheadImpactPoint):F2}m 撞到={(_lastSweepCollider != null ? _lastSweepCollider.name : "?")}");
        ClearAttackTelegraph();   // ★0920 任何中斷路徑都必須保證紅色路徑被關掉（見 ClearAttackTelegraph）

        // 校正插地深度：停滯/超時/直接碰撞等後備判定路徑觸發時，鳥當下位置可能已經穿入地面內部太深，
        // 統一往回貼齊到剛好卡在碰撞表面上（SweepForSurface 命中的路徑已經精準貼齊，這裡再做一次是安全的校正，不會有副作用）
        SnapToNearestSurface();

        // 記錄俯衝到地面的精確姿態，鎖死插地角度
        stuckRotation = transform.rotation;
        currentState = BirdState.Stuck;

        if (rb != null)
        {
            if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }   // kinematic 時設速度只會噴警告
            rb.isKinematic = true;
        }

        // 暫停動畫播放，防止 FBX keyframe 覆蓋插地姿態
        if (animator != null)
        {
            animator.speed = 0f;
        }

        // 失手（撞到地面／掩體、沒打到她）：一律卡在地上 stuckDuration 秒，再淡出縮小消失；不回頭再攻。
        Debug.Log($"【鳥群系統】{gameObject.name} 撞擊地表/掩體！停格一瞬，就地縮小消失。");
        StartCoroutine(FadeAndDestroyCoroutine());
    }

    // ★1018 失手回頭再攻：停一下 → 拔起來飛回原本高度（X 不動）→ 在新的位置繼續盤旋 → 重新進排程器。
    //   盤旋中心改成「現在的 X、原本的高度」（_hoverCenterOverride），不然盤旋會把牠整隻拉回原本的 X，看起來像瞬移。
    private bool _hasHoverCenterOverride = false;
    private Vector3 _hoverCenterOverride;
    private Vector3 HoverCenter { get { return _hasHoverCenterOverride ? _hoverCenterOverride : originalPosition; } }

    private IEnumerator RetryAfterMissCoroutine()
    {
        _retryCount++;
        yield return BirdWait(Mathf.Max(0f, retryPauseSeconds));

        if (animator != null) animator.speed = 1f;
        PlayAnim(idleAnimName);

        Vector3 start = transform.position;
        float targetY = Mathf.Max(originalPosition.y, start.y + 2f);   // 至少明顯往上拔一段
        Vector3 target = new Vector3(start.x, targetY, originalPosition.z);
        float face = playerTrans != null ? Mathf.Sign(playerTrans.position.x - start.x) : 1f;
        if (Mathf.Approximately(face, 0f)) face = 1f;
        Quaternion startRot = transform.rotation;
        Quaternion endRot = Quaternion.LookRotation(new Vector3(face, 0.6f, 0f).normalized, Vector3.up) * Quaternion.Euler(modelRotationOffset);

        float dur = Mathf.Max(0.2f, retryRiseSeconds);
        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / dur;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
            transform.position = Vector3.Lerp(start, target, k);
            stuckRotation = snapHorizontalFlip ? (k < 0.5f ? startRot : endRot) : Quaternion.Slerp(startRot, endRot, k);   // Stuck 狀態下 LateUpdate 會把姿態鎖在 stuckRotation，所以改這個才轉得動；★1022 翻面不破圖：拔起時一格翻到位
            transform.rotation = stuckRotation;
            do yield return null; while (CutscenePaused);
        }

        transform.position = target;
        _hoverCenterOverride = target;
        _hasHoverCenterOverride = true;
        currentState = BirdState.Idle;
        if (rb != null) rb.position = target;

        // 玩家剛重生／被演出鎖住時不接著攻擊，留給原本的偵測（它本來就有這些判斷）
        if (!PlayerRespawnSystem.IsAnyRespawning && playerTrans != null) StartAttackSequence();
    }

    private IEnumerator FadeAndDestroyCoroutine()
    {
        // 撞擊後停格一段時間（讓玩家看清楚牠釘在哪），才開始漸漸縮小消失
        yield return BirdWait(Mathf.Max(stuckDuration, 0f));

        // 啟動淡出前將材質設定為透明渲染模式
        SetupMaterialsForFade();

        float elapsed = 0f;
        float realFadeDuration = Mathf.Max(fadeDuration, 0.3f);   // 依 Inspector 設定的時間漸漸縮小消失，不要瞬間消失
        while (elapsed < realFadeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / realFadeDuration);
            float alpha = 1.0f - t;
            
            // 1. 遞迴調整透明度 Alpha
            SetAlpha(alpha);
            
            // 2. 平滑縮放至 0 (雙重保障：即使 Shader 是 Opaque 也絕對能呈現絲滑縮小漸隱消失)
            transform.localScale = Vector3.Lerp(originalScale, Vector3.zero, t);
            
            do yield return null; while (CutscenePaused);
        }

        SetAlpha(0f);
        hasAttackedOrDied = true;
        BirdAttackScheduler.Stat("REMOVED");
        BirdAttackScheduler.Log("REMOVED", this, "");
        gameObject.SetActive(false);
        transform.localScale = originalScale;
    }

    /// <summary>
    /// 將所有 Renderer 的材質切換為 Transparent / Fade 模式以支援透明度漸變
    /// </summary>
    private void SetupMaterialsForFade()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        foreach (var r in renderers)
        {
            if (r == null || r is SpriteRenderer) continue;
            if (r.materials != null)
            {
                foreach (var mat in r.materials)
                {
                    if (mat == null) continue;

                    // URP Lit / Unlit Transparent 設定
                    if (mat.HasProperty("_Surface"))
                    {
                        mat.SetFloat("_Surface", 1); // 1 = Transparent
                        mat.SetFloat("_Blend", 0);   // 0 = Alpha
                        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                        mat.SetInt("_ZWrite", 0);
                        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                        mat.renderQueue = 3000;
                        mat.SetOverrideTag("RenderType", "Transparent");
                    }
                    // Built-in Standard Shader Fade 設定
                    else if (mat.HasProperty("_Mode"))
                    {
                        mat.SetFloat("_Mode", 2); // 2 = Fade
                        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                        mat.SetInt("_ZWrite", 0);
                        mat.DisableKeyword("_ALPHATEST_ON");
                        mat.EnableKeyword("_ALPHABLEND_ON");
                        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                        mat.renderQueue = 3000;
                        mat.SetOverrideTag("RenderType", "Transparent");
                    }
                }
            }
        }
    }

    /// <summary>
    /// 將材質恢復為 Opaque 不透明模式
    /// </summary>
    private void RestoreMaterialsOpaque()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        foreach (var r in renderers)
        {
            if (r == null || r is SpriteRenderer) continue;
            if (r.materials != null)
            {
                foreach (var mat in r.materials)
                {
                    if (mat == null) continue;
                    if (mat.HasProperty("_Surface"))
                    {
                        mat.SetFloat("_Surface", 0); // 0 = Opaque
                        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                        mat.SetInt("_ZWrite", 1);
                        mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        mat.renderQueue = 2000;
                        mat.SetOverrideTag("RenderType", "Opaque");
                    }
                    else if (mat.HasProperty("_Mode"))
                    {
                        mat.SetFloat("_Mode", 0); // 0 = Opaque
                        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                        mat.SetInt("_ZWrite", 1);
                        mat.DisableKeyword("_ALPHABLEND_ON");
                        mat.renderQueue = 2000;
                        mat.SetOverrideTag("RenderType", "Opaque");
                    }
                }
            }
        }
    }

    /// <summary>
    /// 遞迴降低所有 Renderer (MeshRenderer / SkinnedMeshRenderer / SpriteRenderer) 的透明度
    /// </summary>
    private void SetAlpha(float alpha)
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        foreach (var r in renderers)
        {
            if (r == null) continue;

            if (r is SpriteRenderer sr)
            {
                Color c = sr.color;
                c.a = alpha;
                sr.color = c;
            }
            else if (r.materials != null)
            {
                foreach (var mat in r.materials)
                {
                    if (mat == null) continue;
                    if (mat.HasProperty("_Color"))
                    {
                        Color c = mat.color;
                        c.a = alpha;
                        mat.color = c;
                    }
                    if (mat.HasProperty("_BaseColor"))
                    {
                        Color c = mat.GetColor("_BaseColor");
                        c.a = alpha;
                        mat.SetColor("_BaseColor", c);
                    }
                }
            }
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        HandleCollision(other.gameObject, other);
    }

    private void OnCollisionEnter(Collision collision)
    {
        HandleCollision(collision.gameObject, collision.collider);
    }

    private void HandleCollision(GameObject hitObj, Collider col)
    {
        if (CutscenePaused) return;   // ★1028 光球鏡頭演出中鳥群定格，不算撞到
        if (currentState == BirdState.Bounced || currentState == BirdState.Stuck) return;

        // 0. 當處於待機狀態且玩家直接接觸此鳥時，單獨觸發攻擊
        if (currentState == BirdState.Idle && (hitObj.CompareTag("Player") || hitObj.GetComponentInParent<PlayerMovement>() != null))
        {
            if (!IsAllSuppressed && postRespawnDelayTimer <= 0f && !PlayerRespawnSystem.IsAnyRespawning && PlayerRespawnSystem.IsPlayerMovingAfterRespawn && !UmbrellaZone.IsPlayerUnderUmbrella)
            {
                Debug.Log($"【個別鳥觸發】玩家直接接觸 {gameObject.name}！該鳥單獨發起攻擊！");
                StartAttackSequence();
                return;
            }
        }

        // 1. 碰撞到玩家護盾
        PlayerShield shield = hitObj.GetComponentInParent<PlayerShield>();
        if (shield == null) shield = hitObj.GetComponent<PlayerShield>();

        if (shield != null && shield.IsShieldActive)
        {
            BounceOff(shield);
            return;
        }

        // 2. 碰撞到玩家本體：若無敵則不觸發重生，否則觸發玩家重生！
        if (hitObj.CompareTag("Player") || hitObj.name.ToLower().Contains("player") || hitObj.GetComponentInParent<PlayerMovement>() != null)
        {
            if (currentState == BirdState.Diving)
            {
                // ★1207 跟距離判定（AttackCoroutine）一樣的豁免：石化中（主動硬撐或被風石化）是石頭、啄不動；演出／重生中不算。
                //   原本碰撞這條路漏了，鳥一撞到石像就走「墜落出畫面」死亡（會關掉碰撞、穿過地板掉下去）。
                PlayerPetrification stonePet = hitObj.GetComponentInParent<PlayerPetrification>();
                if (stonePet == null) stonePet = hitObj.GetComponentInChildren<PlayerPetrification>();
                bool isStone = stonePet != null && stonePet.isPetrified;
                if (isStone || PlayerMovement.IsHardCutsceneLocked || PlayerRespawnSystem.IsAnyRespawning)
                {
                    if (isStone) Debug.LogWarning($"🪨【鳥群系統】{gameObject.name} 撞上石化中的主角（碰撞判定）！啄不動，彈飛！");
                }
                else if (harmless || PlayerPetrification.IsGodMode)
                {
                    if (!harmless) Debug.LogWarning($"🛡️【無敵模式】{gameObject.name} 碰撞無敵主角！鳥怪正常彈開，主角不觸發死亡重生！");
                }
                else
                {
                    PlayerRespawnSystem respawn = hitObj.GetComponent<PlayerRespawnSystem>();
                    if (respawn == null) respawn = hitObj.GetComponentInParent<PlayerRespawnSystem>();
                    if (respawn != null)
                    {
                        respawn.TriggerRespawnFallOffScreen();   // ★1206 同上：碰撞擊殺也先墜落出畫面
                    }
                }

                // 撞到玩家後彈開淡出
                BounceOff(shield);
                return;
            }
        }

        // 3. 俯衝期間碰撞到 Floor 地面、掩體、岩石等實體障礙物 ➔ 立刻以當前角度精確插在物件表面淡出！
        if (currentState == BirdState.Diving && IsGroundOrObstacleObject(hitObj, col))
        {
            OnHitGround();
        }
    }

    /// <summary>
    /// 由 PlayerShield 被動觸發擊飛
    /// </summary>
    public void OnShieldHit(PlayerShield shield)
    {
        BounceOff(shield);
    }

    /// <summary>
    /// 撞擊護盾時反彈飛開效果：播放 DIE 動畫，並依據自然物理拋物線彈飛至地面後漸隱！
    /// </summary>
    public void BounceOff(PlayerShield shield)
    {
        if (currentState == BirdState.Bounced) return;

        StopAllCoroutines(); // 立即停止俯衝與其他運動
        ClearAttackTelegraph();   // ★0920 前搖中被護盾撞飛時，AttackCoroutine 會在這裡被砍掉，紅線必須自己關
        currentState = BirdState.Bounced;

        if (rb != null)
        {
            if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }   // kinematic 時設速度只會噴警告
            rb.isKinematic = true;
        }

        // 恢復動畫速度並播放 DIE 動畫
        if (animator != null) animator.speed = 1f;
        PlayAnim(dieAnimName);

        StartCoroutine(ControlledBounceCoroutine(shield));
    }

    /// <summary>
    /// 自然物理拋物線反彈協程：撞擊護盾後向上躍起拋物線墜落至地面，倒地後平滑漸漸隱形消失
    /// </summary>
    private IEnumerator ControlledBounceCoroutine(PlayerShield shield)
    {
        Vector3 startPos = transform.position;
        Vector3 shieldCenter = (shield != null ? shield.transform.position : (playerTrans != null ? playerTrans.position : startPos - Vector3.right));

        float realBounceDuration = bounceDuration > 0.05f ? bounceDuration : 0.85f;
        float realFadeDuration = fadeDuration > 0.05f ? fadeDuration : 1.0f;
        float realBounceDist = bounceDistance > 0.1f ? bounceDistance : 3.5f;

        // 反彈水平方向 (沿著撞擊相反方向向外彈出)
        float dirX = (startPos.x >= shieldCenter.x) ? 1.0f : -1.0f;
        float targetX = startPos.x + dirX * realBounceDist;

        // 計算地表 Y 座標 (往下射線偵測地面，保證落地不懸空)
        float targetY = startPos.y - 2.5f;
        RaycastHit hit;
        if (Physics.Raycast(new Vector3(targetX, startPos.y + 2f, originalPosition.z), Vector3.down, out hit, 40f))
        {
            targetY = hit.point.y + 0.2f;
        }
        else if (playerTrans != null)
        {
            targetY = playerTrans.position.y - 0.5f;
        }

        Vector3 targetPos = new Vector3(targetX, targetY, originalPosition.z);

        Quaternion startRot = transform.rotation;
        Quaternion endRot = startRot * Quaternion.Euler(0, 0, dirX * -bounceSpinAngle);

        Debug.Log($"【鳥群反彈】自然拋物線反彈啟動！起點: {startPos}, 落地目標: {targetPos}");

        float elapsed = 0f;
        while (elapsed < realBounceDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / realBounceDuration);

            // 水平與垂直線性插值 ＋ 自然向上拋物線弧度
            Vector3 currentPos = Vector3.Lerp(startPos, targetPos, t);
            float arcY = 4f * bounceHeight * Mathf.Sin(t * Mathf.PI * 0.5f) * (1f - t);
            currentPos.y += arcY;
            currentPos.z = originalPosition.z;

            transform.position = currentPos;
            transform.rotation = Quaternion.Slerp(startRot, endRot, t);

            do yield return null; while (CutscenePaused);
        }

        // 確保完全觸地
        transform.position = targetPos;

        // 倒在地上稍微停頓
        if (animator != null)
        {
            animator.speed = 0.5f;
        }

        yield return BirdWait(0.4f);

        // 漸漸隱形消失
        SetupMaterialsForFade();

        float fadeElapsed = 0f;
        while (fadeElapsed < realFadeDuration)
        {
            fadeElapsed += Time.deltaTime;
            float t = Mathf.Clamp01(fadeElapsed / realFadeDuration);
            float alpha = 1.0f - t;
            
            SetAlpha(alpha);
            transform.localScale = Vector3.Lerp(originalScale, Vector3.zero, t);
            
            do yield return null; while (CutscenePaused);
        }

        SetAlpha(0f);
        hasAttackedOrDied = true;
        BirdAttackScheduler.Stat("REMOVED");
        BirdAttackScheduler.Log("REMOVED", this, "");
        gameObject.SetActive(false);
        transform.localScale = originalScale;
    }

    // --- IResettable 實作 ---
    public void ResetToInitialState()
    {
        StopAllCoroutines();
        HideLandingShadow();   // 重生重置：攻擊協程被砍掉，影子不留在地上
        _requestQueued = false;
        _granted = false;
        BirdAttackScheduler.Remove(this);

        if (_isReinforcement)
        {
            Destroy(gameObject);
            return;
        }

        // 檢查存檔點進度：
        // 若當前存檔點已經推進到這隻鳥的原點之後 (代表玩家已通過該存檔點且該鳥已死亡/攻擊過)，則該鳥永久保持死亡消失！
        Vector3 currentCheckpoint = PlayerRespawnSystem.ActiveRespawnPosition;
        bool behindCheckpoint = currentCheckpoint != Vector3.zero && (originalPosition.x <= currentCheckpoint.x + 1.0f);
        // 存檔點之前（玩家已經過了的區段）：攻擊過的鳥永久消失，不刷新。
        if (hasAttackedOrDied && behindCheckpoint)
        {
            BirdAttackScheduler.Stat("RESET-GONE");
            gameObject.SetActive(false);
            return;
        }

        _retryCount = 0;                  // ★1018 重生後失手回頭再攻的次數、盤旋中心都回到出生狀態
        _hasHoverCenterOverride = false;

        // ★1013 存檔點之前還沒攻擊過的鳥：保持原樣盤旋，但這一輪不再偵測、不從身後攻擊（BehindCheckpointBirdsCanAttack 可開）。
        _attackDisabled = behindCheckpoint && !BehindCheckpointBirdsCanAttack;
        BirdAttackScheduler.Stat(_attackDisabled ? "RESET-DECOR" : "RESET-REFRESH");

        // 尚未通過的存檔點前方鳥敵人：完全刷新重生！
        hasAttackedOrDied = false;
        gameObject.SetActive(true);
        currentState = BirdState.Idle;
        { var eyes = GetComponent<BirdHostileEyes>(); if (eyes != null) eyes.HideImmediate(); }   // ★1109c 重生：紅眼立刻熄掉
        InitializeHoverProfile();
        transform.position = originalPosition;
        transform.rotation = originalRotation;
        transform.localScale = originalScale;
        if (rb != null)
        {
            if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }   // kinematic 時設速度只會噴警告
            rb.position = originalPosition;
            rb.isKinematic = true;
        }
        RestoreMaterialsOpaque();
        SetAlpha(1.0f);

        // 徹底重置 Animator Controller，清除殘留的 die / worried 觸發器與死亡姿態
        Animator[] animators = GetComponentsInChildren<Animator>(true);
        foreach (var anim in animators)
        {
            if (anim != null)
            {
                anim.speed = 1f;
                anim.Rebind();
                anim.Update(0f);
            }
        }
        PlayAnim(idleAnimName);
        postRespawnDelayTimer = 4f; // 重生後給予 4 秒冷卻緩衝：剛復活時鳥群不會立刻發起襲擊
        _hasLockedDiveTarget = false;
        SetTelegraphVisible(false);
    }
}
