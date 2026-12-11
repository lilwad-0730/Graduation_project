using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;

/// <summary>
/// 鏡牆光球吸入與碎裂演出系統 (Mirror Wall Absorb Cutscene Manager)
/// - 玩家踏入 Trigger 區自動觸發演出並凍結玩家控制。
/// - 支援 IResettable 關卡重置：主角若在任何時刻死亡重生，本系統會立即中止演出並 100% 刷新所有 4 顆光球與鏡牆至初始狀態！
/// - 所有時序參數 (等待時間、飛行時間、消融時長、閃光時長、間隔時間) 皆可在 Inspector 自由調整！
/// - 4 顆光球隨機依序起飛，瞄準鏡牆 Y 軸中心，帶拋物線弧度加速飛入。
/// - 相機精準正中 (Dead Center) Zoom In 聚焦至飛行中的光球。
/// - 抵達鏡牆時先執行【消融縮小被吸收】，完全吸收後再觸發【全螢幕白光閃爍】。
/// - 全部吸入後觸發鏡牆玻璃碎裂特效 (Destructible / GlassShatterFX)，相機平滑還原追蹤主角，恢復玩家控制。
/// </summary>
[RequireComponent(typeof(Collider))]
public class MirrorWallAbsorbCutscene : MonoBehaviour, IResettable
{

    // ══════════════════════════════════════════
    // 鏡牆演完 → 過場文字 → 回到遊戲
    // ★結局不在這裡：結局在 ShadowMonsterController 的「最後一根燭火」
    // ══════════════════════════════════════════
    [Header("🎬 演出結束後的過場文字")]
    [Tooltip("鏡牆吸入演完後，是否播一段過場文字（播完回到遊戲，不載場景）")]
    public bool playCardAfterCutscene = true;

    [Tooltip("鏡牆演完要播哪張卡（預設 M5）")]
    public string afterCutsceneCardId = "M5";

    [Header("★1023 鏡牆碎掉之後先翻幾頁繪本（M：解釋怪物為什麼出現）")]
    [Tooltip("勾著＝碎掉、鏡頭回到她之後，先翻下面這幾頁，再播 M5、再放黑影。\n" +
             "★1023d：060 光交給鏡子 → 061 她和鏡中的她 → 鏡-1 鏡子留住了光 → 062 她撲向鏡中的光 → 鏡-2 裂縫劃過鏡中的她 → 鏡-3 鏡中的她變黑長大 → 鏡-4 黑影從碎鏡出來 → 067 黑影追她。\n" +
             "每一行可以加「|停幾秒|推近|交叉淡化秒數」，例如 Pages/062_鏡-1|2.4|0＝停 2.4 秒、不推近（同一個鏡頭的四格用 0，淡入淡出時像動畫）")]
    public bool playPagesAfterShatter = true;
    [Tooltip("要翻的頁（Resources 路徑，不含副檔名）")]
    public string[] pagesAfterShatter = new string[]
    {
        "Pages/060_館-1|4", "Pages/061_館-2|4",
        "Pages/062_鏡-1|2.4|0", "Pages/063_館-3|3.5",
        "Pages/064_鏡-2|2.2|0", "Pages/065_鏡-3|2.2|0", "Pages/066_鏡-4|2.8|0",
        "Pages/067_結-7|4",
    };
    [Tooltip("每頁停幾秒（任意鍵可提早翻）")]
    public float pageHoldSeconds = 5f;
    [Tooltip("碎掉之後等幾秒再翻頁（等碎片飛完、白光退掉；碎片壽命 1.5～2.5 秒）")]
    public float pagesDelayAfterShatter = 2.2f;

    [Header("🎯 目標物件設定")]
    [Tooltip("目標鏡牆物件 (可直接將 'mirror wall_001' 拖入；若為空則自動搜尋)")]
    public GameObject mirrorWall;

    [Tooltip("要飛入的光球陣列 (可直接將 4 顆 FairyLight 拖入；若為空則自動搜尋 FairyLight s 子物件)")]
    public GameObject[] fairyLights;

    [Header("🎬 觸發與玩家控制")]
    [Tooltip("是否只觸發一次 (防止重複觸發演出)")]
    public bool triggerOnce = true;

    [Tooltip("踏入觸發時是否凍結玩家動作")]
    public bool freezePlayerDuringCutscene = true;

    [Header("⏱️ 演出時序設定 (Timing Settings - 自由微調)")]
    [Tooltip("踏入觸發區後，等待幾秒才開始相機 Zoom In 聚焦第一顆光球 (秒，預設 0.3 秒)")]
    public float delayBeforeZoomIn = 0.3f;

    [Tooltip("相機開始 Zoom In 後，等待幾秒才正式啟動第一顆光球起飛 (秒，預設 1.2 秒)")]
    public float delayBeforeFirstFlight = 1.2f;

    [Tooltip("光球觸碰鏡牆時的【消融縮小時長】(秒，營造被吸入鏡內的過渡感，預設 0.45 秒)")]
    public float meltDuration = 0.45f;

    [Tooltip("白光閃屏淡出總時長 (秒，預設 1.8 秒)")]
    public float whiteFlashDuration = 1.8f;

    [Tooltip("上一顆光球閃光結束/開始後，間隔幾秒開始下一顆光球起飛 (秒，預設 0.5 秒)")]
    public float intervalBetweenLights = 0.5f;

    [Tooltip("4 顆光球全吸完後，等待幾秒才觸發鏡牆碎裂 (秒，預設 0.4 秒)")]
    public float delayBeforeShatter = 0.4f;

    [Tooltip("鏡牆碎裂後，等待幾秒才開始還原相機視角與交還玩家控制權 (秒，預設 0.5 秒)")]
    public float delayBeforeRestorePlayer = 0.5f;

    [Header("📷 相機正中聚焦與 Zoom In 設定")]
    [Tooltip("是否開啟相機 Zoom In 聚焦光球")]
    public bool enableCameraZoom = true;

    [Tooltip("Zoom In 時的鏡頭尺寸 (正交相機數值越小畫面越放大，建議 4.0 ~ 5.0；若是透視相機則為 FOV)")]
    public float zoomInLensSize = 4.5f;

    [Tooltip("相機縮放過渡速度")]
    public float zoomTransitionSpeed = 3.5f;

    [Tooltip("是否自動將相機垂直位移 (FollowOffset.y) 歸零以確保光球處於螢幕正正中心")]
    public bool centerCameraOnLight = true;

    [Header("✨ 光球飛行設定")]
    [Tooltip("光球飛行速度")]
    public float flySpeed = 6.0f;

    [Tooltip("拋物線弧度高度 (讓飛行軌跡自然向上微揚再衝入鏡牆)")]
    public float arcHeight = 1.2f;

    [Header("⚡ 白光閃屏細部設定")]
    [Tooltip("白光最高亮度透明度 (0 ~ 1，預設 0.92f)")]
    [Range(0f, 1f)]
    public float maxFlashAlpha = 0.92f;

    [Tooltip("消融完成後白光極速爆亮的時間 (秒，預設 0.08 秒)")]
    public float flashFadeInDuration = 0.08f;

    [Header("💥 結尾碎裂設定 (方案 B)")]
    [Tooltip("4 顆光球全吸完後，是否觸發鏡牆玻璃碎裂特效")]
    public bool triggerShatterAtEnd = true;

    [Header("🎵 鏡牆演出音效 (Cutscene SFX)")]
    [Tooltip("演繹啟動前，玩家靠近光球群時的懸停氛圍音效 (例如 玻璃館_光球懸停.wav)")]
    public AudioClip lightHoverSFX;
    [Tooltip("玩家距離光球多近時開始聽到懸停音效 (米，預設 16 米)")]
    public float hoverHearDistance = 16f;
    [Tooltip("光球起飛衝向鏡牆音效 (例如 玻璃館_光離開_01.wav)")]
    public AudioClip lightTakeoffSFX;
    [Tooltip("光球觸碰鏡牆消融縮小音效 (例如 玻璃館_入鏡慢.wav)")]
    public AudioClip lightEnterMirrorSFX;
    [Tooltip("全螢幕白光閃爍共鳴音效 (例如 玻璃館_冷縫共鳴 / 玻璃館_合體.wav)")]
    public AudioClip flashResonanceSFX;
    [Tooltip("鏡牆玻璃碎裂音效 (例如 玻璃碎裂.mp3 / 玻璃館_破鏡牆.wav)")]
    public AudioClip mirrorShatterSFX;
    [Range(0f, 1f)] public float sfxVolume = 0.95f;

    // ══════════════════════════════════════════
    // ★1210g 方案B：鏡中倒影接住光
    // ══════════════════════════════════════════
    [Header("★1210g 方案B：鏡中倒影接住光")]
    [Tooltip("★1210h 光球飛行時沿著方向拉長的上限（1＝完全不拉長；原本 1.8 太誇張）")]
    [Range(1f, 1.5f)] public float maxStretch = 1.12f;
    [Tooltip("★1210h 最後衝進鏡子前繞的那一圈螺旋最大半徑（單位：公尺；0＝不繞）")]
    public float spiralRadius = 0.4f;
    [Tooltip("★1210i 勾著（預設）＝鏡頭跟著光球飛：起飛前先平順移到下一顆光球，飛行時跟著它、稍微往鏡子那邊看，碰到鏡子時停在鏡面中心。\n" +
             "勾了這個，下面的 fixedFraming 就不管用")]
    public bool followOrbCamera = true;
    [Tooltip("★1210i 鏡頭跟光球時，畫面中心要往鏡子那邊偏多少（0＝正對光球；0.25＝光球和鏡子之間 1/4 處，鏡子比較早入鏡）")]
    [Range(0f, 0.6f)] public float cameraLeadToMirror = 0.25f;
    [Tooltip("★1210i 鏡頭追上目標要花多久（秒，越大越慢、越柔）")]
    public float cameraFollowSmooth = 0.45f;
    [Tooltip("★1210i 第二顆以後：鏡頭移到下一顆光球後，等多久光球才起飛（秒）")]
    public float cameraSettleBeforeTakeoff = 0.8f;
    [Tooltip("勾著＝鏡頭只定位一次，把 4 顆光球和鏡牆整個框進畫面；不勾＝照舊每顆光球都切一次鏡頭（followOrbCamera 勾著時不管用）")]
    public bool fixedFraming = true;
    [Tooltip("固定構圖時，框住所有光球與鏡牆之外多留的邊（0.15＝多留 15%）")]
    public float framingPadding = 0.15f;
    [Tooltip("前面三顆光球被鏡子接住時，全螢幕白光的最高亮度（最後一顆還是用上面的 maxFlashAlpha）")]
    [Range(0f, 1f)] public float perOrbFlashAlpha = 0.18f;
    [Tooltip("前面三顆光球的白光淡出總時長（秒）")]
    public float perOrbFlashDuration = 0.6f;
    [Tooltip("勾著＝最後一顆光球之後、碎裂之前，鏡子裡先閃兩下黑影當預告")]
    public bool foreshadowShadow = true;
    [Tooltip("預告黑影要等最後那道大白光退到這個亮度以下才開始（不然會被白光蓋住看不到）")]
    [Range(0f, 1f)] public float foreshadowStartFlashAlpha = 0.35f;

    // ══════════════════════════════════════════
    // ★1211 光球都進了鏡子：她慢慢走到鏡子前 → 鏡中浮出她的倒影 → 對鏡子揮手（倒影跟著揮）→ 揮完才碎
    // ══════════════════════════════════════════
    [Header("★1211 走到鏡前揮手，揮完才碎")]
    [Tooltip("打勾＝光球都進鏡子後，她自己走到鏡子前揮手，鏡中出現倒影，揮完才碎；不打勾＝跟以前一樣直接碎")]
    public bool walkToMirrorAndWave = true;
    [Tooltip("走路速度（跟按方向鍵一樣的比例，1＝全速，越小越慢）")]
    [Range(0.15f, 1f)] public float mirrorWalkInput = 0.38f;
    [Tooltip("走路時動作放慢到幾倍，腳步才對得上慢慢走的速度")]
    [Range(0.3f, 1f)] public float mirrorWalkAnimSpeed = 0.7f;
    [Tooltip("停在鏡面邊緣外幾公尺")]
    public float mirrorStopGap = 0.55f;
    [Tooltip("PlayerAnimator 裡揮手的狀態名（用 Tools/★1211 設定鏡前揮手動作 加進去的）")]
    public string waveStateName = "MirrorWave";
    [Tooltip("停下來之後，站著喘口氣多久才開始揮手")]
    public float pauseBeforeWave = 0.45f;
    [Tooltip("站姿 → 揮手 的淡入秒數")]
    public float waveBlendIn = 0.35f;
    [Tooltip("觸發點往前（往她走來的方向，左邊）挪幾公尺：在離鏡子遠一點的地方就開始演出，她再自己走到鏡子前")]
    public float triggerEarlierMeters = 3.5f;
    [Tooltip("打勾＝她撫摸鏡面摸到一半，鏡子就突然碎掉（沒有預告）；不打勾＝摸完、放下手、黑影預告之後才碎")]
    public bool shatterMidStroke = true;
    [Tooltip("摸到動作的哪裡碎（0~1）。動作裡手大約在 0.13 貼上、0.79 放下，0.46 ≈ 摸到一半")]
    [Range(0.15f, 0.75f)] public float shatterAtNormalized = 0.46f;
    [Tooltip("揮手 → 站姿 的淡出秒數（在動作結束前就開始淡，最後一個姿勢不會卡一下）")]
    public float waveBlendOut = 0.45f;
    [Tooltip("揮完回到站姿後，多久才開始碎裂前的預告")]
    public float holdAfterWave = 0.35f;
    [Tooltip("倒影的顏色（乘在她的材質上，冷一點、暗一點才像在玻璃裡）")]
    public Color reflectionTint = new Color(0.62f, 0.72f, 0.92f, 1f);
    [Tooltip("倒影完全浮出來時的不透明度（1＝實心，越小越像隔著玻璃）")]
    [Range(0f, 1f)] public float reflectionAlpha = 0.72f;
    [Tooltip("鏡面往畫面裡轉了幾度（繞垂直軸）。圖上鏡面左邊高 1019px、右邊高 1142px、寬 244px，"
           + "照全身鏡寬高約 1:3.2 去推，約 44°。倒影會照這個角度被壓窄、再照鏡面的透視拉伸。")]
    [Range(0f, 80f)] public float mirrorTiltDeg = 44f;
    [Tooltip("鏡面玻璃（不含鏡框）四個角在 mirror wall.png 上的位置（0~1，左上角是 0,0）：左下、右下、右上、左上")]
    public Vector2 glassBL = new Vector2(0.068f, 0.909f);
    public Vector2 glassBR = new Vector2(0.821f, 0.962f);
    public Vector2 glassTR = new Vector2(0.821f, 0.047f);
    public Vector2 glassTL = new Vector2(0.068f, 0.092f);
    [Tooltip("揮手動作裡右手舉到鏡子前時，在模型自己座標裡的位置（量動作檔得到的；用來算她要停在哪，伸手剛好碰到鏡面中線）")]
    public Vector3 touchHandLocal = new Vector3(0.30f, 0.48f, 0.32f);
    [Tooltip("撫摸鏡面時站的位置再往後退幾公尺：動作原本的手伸到這條線前面就停，IK 只會把手往前拉到鏡面、不會穿過去（越大站得越後面）")]
    public float touchStandBack = 0.22f;
    [Tooltip("手腕離鏡面中線多遠（÷ 頭的高度）：手掌的厚度，讓掌心剛好貼在中線上")]
    public float palmGapRatio = 0.035f;
    [Tooltip("走近鏡子時把她的模型往鏡頭方向挪多少公尺（正交鏡頭看不出位置變化）：鏡子是 2D 圖片，不挪的話她身體後半會被鏡子的圖蓋住")]
    public float modelTowardCamera = 1f;

    // 全域靜態旗標 (供其他系統即時查詢)
    public static bool IsAnyCutsceneRunning = false;

    /// <summary>
    /// ★整段演出（含碎裂與過場文字）已經跑完。
    /// 存檔點在鏡牆右邊（x≈-36.6），所以演完之後死亡重生時
    /// 不可以再把鏡牆變回完整的——那等於在玩家臉上重新立一道她已經打破的牆。
    /// </summary>
    private bool _sequenceCompleted = false;

    /// <summary>★1021 整段演出（光球吸入、鏡牆碎裂、過場文字）是不是已經完整跑完。影子怪物觸發區用它判斷「演出沒跑完就不准出場」。</summary>
    public bool SequenceCompleted { get { return _sequenceCompleted; } }

    // 內部狀態變數
    private bool hasTriggered = false;
    private bool isCutsceneRunning = false;
    private PlayerMovement cachedPlayer;
    private Transform originalCameraTarget;
    private float originalLensSize = 6.0f;
    private bool isOrthographic = true;

    // 快取光球原始狀態 (供死亡重生 100% 還原)
    private Vector3[] _initialLightPositions;
    private Vector3[] _initialLightScales;
    // ★1210g 光球「視覺子物件」的原始旋轉／縮放／顏色（飛行時會拉長轉向，重生要還原）
    private Quaternion[] _initialVisualRot;
    private Vector3[] _initialVisualScale;
    private Color[] _initialVisualColor;

    // Cinemachine 快取與原始參數
    private CinemachineCamera activeVcam3;
    private CinemachineVirtualCamera activeVcamLegacy;
    private CinemachineFollow cmFollow;
    private Vector3 originalFollowOffset = new Vector3(0, 0, -15);
    private bool hasCachedFollowOffset = false;

    // 全螢幕閃白光 UI 系統
    private Canvas flashCanvas;
    private Image flashImage;
    private Coroutine flashCoroutine;
    private Coroutine mainCutsceneCoroutine;

    private void Awake()
    {
        IsAnyCutsceneRunning = false; // 強制重置全域靜態旗標，防止前次測試殘留
        isCutsceneRunning = false;

        // ★1211 觸發點往前挪：她在離鏡子遠一點的地方就停下、看光球飛進鏡子，再自己慢慢走到鏡子前
        if (triggerEarlierMeters != 0f)
        {
            Vector3 before = transform.position;
            transform.position = before + Vector3.left * triggerEarlierMeters;   // 她從左邊走過來
            Debug.Log($"🪞【鏡牆】★1211 觸發點往前挪 {triggerEarlierMeters:F1} 米：X {before.x:F2} → {transform.position.x:F2}");
        }

        // ★ 核心除錯：自動停用場景中殘留的 Timeline PlayableDirector，防止遊戲一開始自動搶播光離開音效
        var directors = Object.FindObjectsByType<UnityEngine.Playables.PlayableDirector>(FindObjectsSortMode.None);
        foreach (var pd in directors)
        {
            if (pd != null && (pd.gameObject.name == "GameObject" || (pd.playableAsset != null && pd.playableAsset.name.Contains("Timeline"))))
            {
                pd.Stop();
                pd.playOnAwake = false;
                pd.enabled = false;
                Debug.Log($"🔇【音效防呆】已成功停用開局誤播音效的 Timeline 物件：{pd.gameObject.name}");
            }
        }

        EnsureColliderSetup();
        InitializeTargets();
        CreateFlashUI();
        CacheInitialLightTransforms();
    }

    private void OnDisable()
    {
        IsAnyCutsceneRunning = false;
        isCutsceneRunning = false;
    }

    private void Start()
    {
        EnsureColliderSetup();
        FindCinemachineCameras();
    }

    private void EnsureColliderSetup()
    {
        Collider col = GetComponent<Collider>();
        if (col != null)
        {
            col.isTrigger = true;
            if (col is BoxCollider box)
            {
                float lossyZ = transform.lossyScale.z != 0f ? Mathf.Abs(transform.lossyScale.z) : 1f;
                Vector3 size = box.size;
                size.z = Mathf.Max(size.z, 30f / lossyZ);
                box.size = size;

                Vector3 center = box.center;
                center.z = 0f;
                box.center = center;
            }
        }

        Collider2D col2d = GetComponent<Collider2D>();
        if (col2d != null)
        {
            col2d.isTrigger = true;
        }
    }

    private AudioSource hoverAudioSource;

    private void Update()
    {
        // ★ 懸停音效管理：僅在演出啟動前、玩家靠近光球時播放；一旦演繹開始即永久停止！
        UpdateHoverAudio();

        // ★ 核心寫死防護：只要演出正在運行，每幀強制鎖死主角移動與剛體速度，絕不允許任何按鍵或外界腳本解除凍結！
        if (isCutsceneRunning && freezePlayerDuringCutscene)
        {
            IsAnyCutsceneRunning = true;
            if (cachedPlayer == null) cachedPlayer = FindFirstObjectByType<PlayerMovement>();
            if (cachedPlayer != null)
            {
                cachedPlayer.isCutsceneFrozen = true;
                Rigidbody prb = cachedPlayer.GetComponent<Rigidbody>();
                if (prb != null && !_scriptedWalk)   // ★1211 劇情走向鏡子時不要把她的速度歸零
                {
                    prb.linearVelocity = new Vector3(0f, prb.linearVelocity.y, 0f);
                }
            }
        }
    }

    private void UpdateHoverAudio()
    {
        if (lightHoverSFX == null) return;

        // ★ 一旦演繹啟動或演繹進行中，立即徹底停止懸停音效
        if (hasTriggered || isCutsceneRunning)
        {
            if (hoverAudioSource != null && hoverAudioSource.isPlaying)
            {
                hoverAudioSource.Stop();
            }
            return;
        }

        if (cachedPlayer == null) cachedPlayer = FindFirstObjectByType<PlayerMovement>();
        if (cachedPlayer == null) return;

        Vector3 lightCenter = GetMirrorWallCenter();
        if (fairyLights != null && fairyLights.Length > 0 && fairyLights[0] != null)
        {
            lightCenter = fairyLights[0].transform.position;
        }

        float dist = Vector3.Distance(cachedPlayer.transform.position, lightCenter);

        // 依使用者音訊原味播放，靠近直接播放，遠離直接停止，不另做多餘程式漸變
        if (dist <= hoverHearDistance)
        {
            if (hoverAudioSource == null)
            {
                hoverAudioSource = gameObject.GetComponent<AudioSource>();
                if (hoverAudioSource == null) hoverAudioSource = gameObject.AddComponent<AudioSource>();
                hoverAudioSource.clip = lightHoverSFX;
                hoverAudioSource.loop = true;
                hoverAudioSource.playOnAwake = false;
                hoverAudioSource.spatialBlend = 0.5f;
                hoverAudioSource.minDistance = 4f;
                hoverAudioSource.maxDistance = hoverHearDistance * 1.5f;
            }

            hoverAudioSource.volume = AudioManager.ScaleSfx(sfxVolume);

            if (!hoverAudioSource.isPlaying)
            {
                hoverAudioSource.Play();
            }
        }
        else
        {
            if (hoverAudioSource != null && hoverAudioSource.isPlaying)
            {
                hoverAudioSource.Stop();
            }
        }
    }

    private void CacheInitialLightTransforms()
    {
        if (fairyLights != null && fairyLights.Length > 0)
        {
            _initialLightPositions = new Vector3[fairyLights.Length];
            _initialLightScales = new Vector3[fairyLights.Length];
            _initialVisualRot = new Quaternion[fairyLights.Length];
            _initialVisualScale = new Vector3[fairyLights.Length];
            _initialVisualColor = new Color[fairyLights.Length];
            for (int i = 0; i < fairyLights.Length; i++)
            {
                _initialVisualRot[i] = Quaternion.identity;
                _initialVisualScale[i] = Vector3.one;
                _initialVisualColor[i] = Color.white;
                if (fairyLights[i] != null)
                {
                    _initialLightPositions[i] = fairyLights[i].transform.position;
                    _initialLightScales[i] = fairyLights[i].transform.localScale;

                    // ★1210g 一併記下視覺子物件的原始旋轉、縮放、顏色
                    SpriteRenderer vsr = FindOrbVisual(fairyLights[i]);
                    if (vsr != null)
                    {
                        _initialVisualRot[i] = vsr.transform.localRotation;
                        _initialVisualScale[i] = vsr.transform.localScale;
                        _initialVisualColor[i] = vsr.color;
                    }
                }
            }
        }
    }

    private void InitializeTargets()
    {
        // 1. 自動尋找鏡牆
        if (mirrorWall == null)
        {
            mirrorWall = GameObject.Find("mirror wall_001");
            if (mirrorWall == null) mirrorWall = GameObject.Find("Mirror Wall");
        }

        // 2. 自動尋找光球
        if (fairyLights == null || fairyLights.Length == 0)
        {
            GameObject lightsParent = GameObject.Find("FairyLight s");
            if (lightsParent != null)
            {
                List<GameObject> list = new List<GameObject>();
                for (int i = 0; i < lightsParent.transform.childCount; i++)
                {
                    Transform child = lightsParent.transform.GetChild(i);
                    if (child.gameObject.activeSelf)
                    {
                        list.Add(child.gameObject);
                    }
                }
                fairyLights = list.ToArray();
            }
        }

        // 3. 確保 4 顆鏡牆光球不會被額外的 GuidanceLight 腳本干擾 (徹底消除組件衝突)
        if (fairyLights != null)
        {
            foreach (var lightObj in fairyLights)
            {
                if (lightObj != null)
                {
                    GuidanceLight gl = lightObj.GetComponent<GuidanceLight>();
                    if (gl != null) gl.enabled = false;
                }
            }
        }
    }

    private void FindCinemachineCameras()
    {
        Camera mainCam = Camera.main;
        isOrthographic = (mainCam != null && mainCam.orthographic);

        // 優先抓取 CinemachineCamera (v3)
        activeVcam3 = Object.FindAnyObjectByType<CinemachineCamera>();
        if (activeVcam3 != null)
        {
            originalLensSize = isOrthographic ? activeVcam3.Lens.OrthographicSize : activeVcam3.Lens.FieldOfView;
            originalCameraTarget = activeVcam3.Target.TrackingTarget != null ? activeVcam3.Target.TrackingTarget : activeVcam3.Follow;

            cmFollow = activeVcam3.GetComponent<CinemachineFollow>();
            if (cmFollow != null)
            {
                cmFollow.FollowOffset = new Vector3(cmFollow.FollowOffset.x, 0f, cmFollow.FollowOffset.z);
                originalFollowOffset = cmFollow.FollowOffset;
                hasCachedFollowOffset = true;
            }
            return;
        }

        // 備用抓取 CinemachineVirtualCamera (Legacy)
        activeVcamLegacy = Object.FindAnyObjectByType<CinemachineVirtualCamera>();
        if (activeVcamLegacy != null)
        {
            originalLensSize = isOrthographic ? activeVcamLegacy.m_Lens.OrthographicSize : activeVcamLegacy.m_Lens.FieldOfView;
            originalCameraTarget = activeVcamLegacy.Follow;
        }
    }

    private void CreateFlashUI()
    {
        if (flashCanvas != null) return;

        // 動態建立專屬全螢幕白光 Canvas
        GameObject canvasObj = new GameObject("ScreenWhiteFlash_Canvas");
        flashCanvas = canvasObj.AddComponent<Canvas>();
        flashCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        flashCanvas.sortingOrder = 997; // 位於最上層 (比受傷紅邊高，低於最黑轉場)

        canvasObj.AddComponent<CanvasScaler>();

        GameObject imgObj = new GameObject("WhiteFlash_Image");
        imgObj.transform.SetParent(canvasObj.transform, false);
        flashImage = imgObj.AddComponent<Image>();
        flashImage.color = new Color(1f, 1f, 1f, 0f);
        flashImage.raycastTarget = false;

        RectTransform rt = flashImage.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.sizeDelta = Vector2.zero;
        rt.anchoredPosition = Vector2.zero;

        DontDestroyOnLoad(canvasObj);
    }

    private void OnTriggerEnter(Collider other)
    {
        TryStartCutsceneFrom(other != null ? other.gameObject : null);
    }

    private void OnTriggerStay(Collider other)
    {
        TryStartCutsceneFrom(other != null ? other.gameObject : null);
    }

    private void OnCollisionEnter(Collision collision)
    {
        TryStartCutsceneFrom(collision != null ? collision.gameObject : null);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryStartCutsceneFrom(other != null ? other.gameObject : null);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        TryStartCutsceneFrom(other != null ? other.gameObject : null);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        TryStartCutsceneFrom(collision != null ? collision.gameObject : null);
    }

    private void TryStartCutsceneFrom(GameObject hitObj)
    {
        if (hasTriggered && triggerOnce) return;
        if (isCutsceneRunning) return;
        if (hitObj == null) return;

        // 判斷是否為玩家踩入
        if (hitObj.CompareTag("Player") ||
            hitObj.name.ToLower().Contains("player") ||
            (hitObj.transform.root != null && hitObj.transform.root.name.ToLower().Contains("player")) ||
            hitObj.GetComponentInParent<PlayerMovement>() != null ||
            hitObj.GetComponentInChildren<PlayerMovement>() != null)
        {
            cachedPlayer = hitObj.GetComponent<PlayerMovement>();
            if (cachedPlayer == null) cachedPlayer = hitObj.GetComponentInParent<PlayerMovement>();
            if (cachedPlayer == null) cachedPlayer = hitObj.GetComponentInChildren<PlayerMovement>();

            StartCutscene();
        }
    }

    /// <summary>
    /// 手動或外部觸發演出
    /// </summary>
    [ContextMenu("手動觸發吸入演出 (Start Cutscene)")]
    public void StartCutscene()
    {
        if (hasTriggered && triggerOnce) return;
        if (isCutsceneRunning) return;

        hasTriggered = true;

        // ★ 演繹開始：立即永久停止懸停氛圍音效！
        if (hoverAudioSource != null && hoverAudioSource.isPlaying)
        {
            hoverAudioSource.Stop();
        }

        if (mainCutsceneCoroutine != null) StopCoroutine(mainCutsceneCoroutine);
        mainCutsceneCoroutine = StartCoroutine(AbsorbSequenceRoutine());
    }

    private IEnumerator AbsorbSequenceRoutine()
    {
        isCutsceneRunning = true;
        Debug.Log("🎬【鏡牆演出啟動】開始執行 4 顆光球依序飛入鏡牆演出！");

        // 1. 凍結玩家操作
        if (cachedPlayer == null) cachedPlayer = FindFirstObjectByType<PlayerMovement>();
        if (cachedPlayer != null && freezePlayerDuringCutscene)
        {
            cachedPlayer.isCutsceneFrozen = true;
            Rigidbody prb = cachedPlayer.GetComponent<Rigidbody>();
            if (prb != null) prb.linearVelocity = Vector3.zero;
        }

        // 2. 刷新相機原始目標
        FindCinemachineCameras();
        if (cachedPlayer != null && originalCameraTarget == null)
        {
            originalCameraTarget = cachedPlayer.transform;
        }

        // 3. 計算鏡牆 Y 軸中心目標點
        Vector3 wallCenter = GetMirrorWallCenter();

        // ★1210g 建立這一輪演出的特效根物件（遮罩、倒影、光圈、鏡中光點…全掛在下面），並用鏡面精靈的中心當匯合點
        BuildFx(wallCenter);
        wallCenter = _fxCenter;

        // 4. 準備待飛行的光球佇列 (排除為空或已被關閉的物件)
        List<GameObject> remainingLights = new List<GameObject>();
        if (fairyLights != null)
        {
            foreach (var lightObj in fairyLights)
            {
                if (lightObj != null && lightObj.activeSelf)
                {
                    remainingLights.Add(lightObj);
                }
            }
        }

        if (remainingLights.Count == 0)
        {
            Debug.LogWarning("⚠️【鏡牆演出】找不到任何啟用的光球物件！直接進行收尾。");
            yield return FinishCutsceneRoutine();
            yield break;
        }

        int totalCount = remainingLights.Count;
        int absorbedIndex = 0;

        // ⏱️ Step A: 踩入觸發後，等待 delayBeforeZoomIn 秒才開始鏡頭 Zoom In
        if (delayBeforeZoomIn > 0f)
        {
            yield return new WaitForSeconds(delayBeforeZoomIn);
        }

        // ★1210i 先決定起飛順序（洗牌＝原本的隨機順序），鏡頭才知道第一顆是誰
        for (int i = remainingLights.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            GameObject tmp = remainingLights[i]; remainingLights[i] = remainingLights[j]; remainingLights[j] = tmp;
        }

        // ⏱️ Step B: 開始相機 Zoom In 聚焦第一顆即將起飛的光球
        if (followOrbCamera)
        {
            // ★1210i 鏡頭跟著光球：錨點從目前畫面中心出發，平順移到第一顆光球
            SetupFollowCamera(remainingLights[0]);
        }
        else if (fixedFraming)
        {
            // ★1210g 固定構圖：鏡頭只定位一次，把所有光球和鏡牆一起框進去，之後不再切換
            SetupFixedFraming(remainingLights);
        }
        else if (remainingLights.Count > 0 && remainingLights[0] != null)
        {
            SetCameraTarget(remainingLights[0].transform, true);
            if (enableCameraZoom)
            {
                StartCoroutine(SmoothZoomLens(zoomInLensSize, zoomTransitionSpeed));
            }
        }

        // ⏱️ Step C: Zoom In 後等待 delayBeforeFirstFlight 秒才正式啟動第一顆起飛
        if (delayBeforeFirstFlight > 0f)
        {
            yield return new WaitForSeconds(delayBeforeFirstFlight);
        }

        // 5. 隨機逐一飛入光球
        while (remainingLights.Count > 0)
        {
            absorbedIndex++;
            GameObject currentLight = remainingLights[0];   // ★1210i 上面已經洗牌過，照順序拿＝隨機順序
            remainingLights.RemoveAt(0);

            if (currentLight == null) continue;

            Debug.Log($"✨【光球演出】第 {absorbedIndex}/{totalCount} 顆光球 ({currentLight.name}) 起飛！");

            if (followOrbCamera)
            {
                // ★1210i 鏡頭先平順移到這顆光球（第一顆在上面已經移過去了），停一下再起飛
                OrbFx camFx = GetOrCreateOrbFx(currentLight);
                _camFollowFx = null;
                _camGoal = camFx.visCenterStart;
                if (absorbedIndex > 1 && cameraSettleBeforeTakeoff > 0f)
                {
                    yield return new WaitForSeconds(cameraSettleBeforeTakeoff);
                }
                _camFollowFx = camFx;   // 飛行時跟著它
            }
            else if (!fixedFraming)
            {
                // A. 將相機目標切換至該光球，並將 FollowOffset 調整至正中 (Y=0)
                SetCameraTarget(currentLight.transform, true);

                // B. 啟動鏡頭平滑 Zoom In
                if (enableCameraZoom)
                {
                    StartCoroutine(SmoothZoomLens(zoomInLensSize, zoomTransitionSpeed));
                }
            }

            // C. 執行拋物線飛行至鏡牆中心
            yield return FlyLightToWallRoutine(currentLight, wallCenter);
            if (followOrbCamera)
            {
                _camFollowFx = null;      // ★1210i 碰到鏡子：鏡頭停在鏡面中心，看光和倒影合而為一
                _camGoal = wallCenter;
            }

            // D. 觸碰鏡牆：【先執行消融縮小被吸收動畫】
            PadRumble.Play(PadRumble.Settings.mirrorAbsorb);   // ★1207 手把震動：每顆光球被鏡牆吸收（★1210g 改成光球和倒影相觸那一刻就震）
            yield return MeltAndAbsorbLightRoutine(currentLight);

            // E. 【吸收完全結束後，再觸發全螢幕白光閃爍】
            //    ★1210g 前面幾顆只閃一下很淡的光；最後一顆才閃原本那道大白光
            if (remainingLights.Count == 0)
            {
                TriggerWhiteScreenFlash(whiteFlashDuration, maxFlashAlpha);
            }
            else
            {
                TriggerWhiteScreenFlash(perOrbFlashDuration, perOrbFlashAlpha);
            }

            // F. ⏱️ 每個光球間隔 intervalBetweenLights 秒後再啟動下一顆光球
            if (remainingLights.Count > 0)
            {
                yield return new WaitForSeconds(intervalBetweenLights);
            }
        }

        // ★1211 光球都進了鏡子：她慢慢走到鏡子前，鏡中浮出她的倒影，對鏡子揮手，揮完才碎
        _brokeMidStroke = false;
        if (walkToMirrorAndWave) yield return WalkToMirrorAndWaveRoutine();

        // ★1210g 5.5 碎裂前的預告：鏡中光點變暗、一團黑影閃兩下
        //   ★1211 摸到一半突然碎的版本不要預告（就是要「突然」）
        if (!_brokeMidStroke) yield return ForeshadowRoutine();

        // 6. 全數吸入完成後的結尾碎裂與相機還原
        yield return FinishCutsceneRoutine();
    }

    private AudioSource sfxAudioSource;

    private void PlayDirectSFX(AudioClip clip, float volume = 1f)
    {
        if (clip == null) return;
        if (sfxAudioSource == null)
        {
            sfxAudioSource = gameObject.AddComponent<AudioSource>();
            sfxAudioSource.playOnAwake = false;
            sfxAudioSource.spatialBlend = 0f; // 2D 全螢幕立體聲，零衰減保證 100% 清晰播放
        }
        sfxAudioSource.PlayOneShot(clip, AudioManager.ScaleSfx(volume));
    }

    /// <summary>
    /// 拋物線飛行協程 (Quadratic Bezier Arc)
    /// </summary>
    private IEnumerator FlyLightToWallRoutine(GameObject lightObj, Vector3 targetPos)
    {
        // ★1210g 改成「被鏡子吸進去」：
        //   - 移動的是光球「看得到的那個圓」(視覺中心)，不是物件原點（視覺子物件有位移，原點不在圓心）
        //   - 參數 u = t²：起飛慢、越飛越快，直接衝進鏡子，不再在終點減速
        //   - 最後 25% 加一圈往內收的螺旋
        //   - 視覺子物件順著速度方向轉、沿著方向拉長；身後拖一條軌跡
        //   - 鏡子裡同步飛出一顆倒影，兩顆光在鏡面中心相遇
        OrbFx fx = GetOrCreateOrbFx(lightObj);

        Vector3 p0 = fx.visCenterStart;
        Vector3 p2 = new Vector3(targetPos.x, targetPos.y, p0.z);
        Vector3 p1 = (p0 + p2) * 0.5f + Vector3.up * arcHeight;

        // ★ 核心：每一顆光球起飛瞬間必定播放一次光離開音效！
        if (lightTakeoffSFX != null)
        {
            PlayDirectSFX(lightTakeoffSFX, sfxVolume);
            Debug.Log($"🔊【鏡牆演出】光球 ({lightObj.name}) 起飛！成功播放光離開音效！");
        }

        float distance = Vector3.Distance(p0, p2);
        float duration = Mathf.Max(0.9f, distance / Mathf.Max(0.01f, flySpeed)) * 1.15f;
        float mirrorX = targetPos.x;   // 倒影的對稱線＝鏡面中心那條直線

        StartOrbTrail(fx);
        CreateReflection(fx);

        float elapsed = 0f;
        float curSx = 1f;   // ★1210h 目前的拉長倍率（平滑過渡用）
        float angle = 0f;
        bool angleReady = false;
        const float e = 0.01f;

        while (elapsed < duration)
        {
            if (lightObj == null) yield break;

            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);

            Vector3 visPos = OrbPath(p0, p1, p2, t);

            // 用路徑前後各取一點算速度與方向（比逐幀位移穩，起飛時也不會抖）
            float t0 = Mathf.Max(0f, t - e);
            float t1 = Mathf.Min(1f, t + e);
            Vector3 dir = OrbPath(p0, p1, p2, t1) - OrbPath(p0, p1, p2, t0);
            float speed = dir.magnitude / Mathf.Max(0.0001f, (t1 - t0) * duration);
            if (dir.sqrMagnitude > 1e-10f)
            {
                float target = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                angle = angleReady ? Mathf.LerpAngle(angle, target, 1f - Mathf.Exp(-6f * Time.deltaTime)) : target;   // ★1210h 原本 14，轉向太急
                angleReady = true;
            }

            // 沿著飛行方向拉長（x 拉長、y 等比例壓扁，面積差不多）
            // ★1210h 拉長上限從 1.8 倍降到 maxStretch（預設 1.12），而且平滑過渡，不會因為速度一跳就突然變形
            float sxTarget = 1f + Mathf.Clamp(speed * 0.02f, 0f, Mathf.Max(0f, maxStretch - 1f));
            curSx = Mathf.Lerp(curSx, sxTarget, 1f - Mathf.Exp(-6f * Time.deltaTime));
            float sx = curSx;
            float sy = 1f / Mathf.Sqrt(sx);
            fx.curStretch = new Vector3(sx, sy, 1f);
            if (fx.visual != null)
            {
                fx.visual.rotation = Quaternion.Euler(0f, 0f, angle);
                fx.visual.localScale = Vector3.Scale(fx.origLocalScale, fx.curStretch);
            }

            lightObj.transform.position = visPos - fx.visOffset;
            UpdateReflection(fx, visPos, mirrorX, ReflectionTint(0f));

            yield return null;
        }

        if (lightObj != null)
        {
            lightObj.transform.position = p2 - fx.visOffset;
            UpdateReflection(fx, p2, mirrorX, ReflectionTint(0f));
        }
    }

    /// <summary>★1210g 光球飛行路徑：二次貝茲弧線（參數 u=t²）＋最後 25% 往內收的螺旋。回傳「視覺中心」的位置。</summary>
    private Vector3 OrbPath(Vector3 p0, Vector3 p1, Vector3 p2, float t)
    {
        float u = t * t;
        Vector3 pos = (1f - u) * (1f - u) * p0 + 2f * (1f - u) * u * p1 + u * u * p2;

        if (t > 0.7f)
        {
            float s = (t - 0.7f) / 0.3f;                                     // 0→1
            float phase = s * 1.25f * 2f * Mathf.PI;                          // 轉 1.25 圈
            // ★1210h 半徑用 sin² 從 0 慢慢長大、再慢慢收回 0（兩端速度都連續）。
            //        原本 0.1 秒內就從 0 衝到 0.5，光球會往旁邊抽一下
            float bell = Mathf.Sin(Mathf.PI * s);
            float radius = spiralRadius * bell * bell;
            pos += new Vector3(Mathf.Cos(phase), Mathf.Sin(phase), 0f) * radius;
        }
        return pos;
    }

    /// <summary>
    /// 光球接觸鏡牆後的【消融縮小與吸收】過渡動畫
    /// </summary>
    private IEnumerator MeltAndAbsorbLightRoutine(GameObject lightObj)
    {
        if (lightObj == null) yield break;

        // 播放光球入鏡消融音效
        if (lightEnterMirrorSFX != null)
        {
            PlayDirectSFX(lightEnterMirrorSFX, sfxVolume);
        }

        // ★1210g 光球與鏡中倒影「相觸」：兩顆一起縮成 0 並漸漸變白，同時在鏡面中心炸出光暈、水波，
        //   鏡子整面多亮一點，最後留下一顆困在鏡子裡的光點（鏡子把光留住了）
        OrbFx fx = GetOrCreateOrbFx(lightObj);
        Vector3 contactPos = _fxRoot != null
            ? new Vector3(_fxCenter.x, _fxCenter.y, fx.visCenterStart.z)
            : lightObj.transform.position;

        SpriteRenderer[] srs = lightObj.GetComponentsInChildren<SpriteRenderer>(true);
        ParticleSystem[] pss = lightObj.GetComponentsInChildren<ParticleSystem>(true);
        Light[] lights = lightObj.GetComponentsInChildren<Light>(true);

        foreach (var ps in pss)
        {
            if (ps != null) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        StopOrbTrail(fx);          // 軌跡停止噴新的，剩下的自己淡掉再清除
        SpawnContactFx();          // 光暈、水波、鏡面變亮、鏡中光點

        float mirrorX = _fxRoot != null ? _fxCenter.x : contactPos.x;
        Vector3 contactStretch = fx.curStretch;

        float timer = 0f;
        while (timer < meltDuration)
        {
            if (lightObj == null) yield break;

            timer += Time.deltaTime;
            float t = Mathf.Clamp01(timer / meltDuration);
            float k = 1f - Mathf.SmoothStep(0f, 1f, t);                 // 縮小：慢進慢出
            float whiten = Mathf.Clamp01(t * 1.5f);                      // 偏白：比縮小快一點

            if (fx.visual != null)
            {
                // 縮的是視覺子物件（不是整個根物件），這樣縮小時圓心不會往根物件原點滑
                Vector3 stretch = Vector3.Lerp(contactStretch, Vector3.one, t);
                fx.visual.localScale = Vector3.Scale(fx.origLocalScale, stretch) * k;
            }
            if (fx.sr != null)
            {
                Color c = Color.Lerp(fx.origColor, Color.white, whiten);
                c.a = fx.origColor.a;
                fx.sr.color = c;
            }

            // 倒影吃的是光球視覺子物件目前的大小，所以會跟著一起縮；顏色從冷色漸漸變白
            UpdateReflection(fx, contactPos, mirrorX, ReflectionTint(whiten));

            foreach (var sr in srs)
            {
                if (sr != null && sr != fx.sr)
                {
                    Color c = sr.color;
                    c.a = Mathf.Lerp(1f, 0f, t);
                    sr.color = c;
                }
            }

            foreach (var l in lights)
            {
                if (l != null)
                {
                    l.intensity = Mathf.Lerp(l.intensity, 0f, t);
                }
            }

            yield return null;
        }

        // 倒影收掉
        if (fx.refl != null) Destroy(fx.refl.gameObject);
        fx.refl = null;

        if (lightObj != null)
        {
            lightObj.SetActive(false);
            // 視覺子物件的旋轉、縮放、顏色先還原（光球已經關掉看不到；重生時會再還原一次）
            RestoreOrbVisual(fx);
        }
    }

    private AudioSource flashAudioSource;

    private void TriggerWhiteScreenFlash(float totalDuration, float peakAlpha = -1f)
    {
        if (flashCoroutine != null) StopCoroutine(flashCoroutine);
        flashCoroutine = StartCoroutine(WhiteFlashRoutine(totalDuration, peakAlpha < 0f ? maxFlashAlpha : peakAlpha));
    }

    private IEnumerator WhiteFlashRoutine(float totalDuration, float peak)
    {
        if (flashImage == null) yield break;

        // ★ 啟動白光共鳴音效：即使音效檔案未經剪輯，也精準配合白光淡入淡出並在閃光結束時即刻停用
        if (flashResonanceSFX != null)
        {
            if (flashAudioSource == null)
            {
                flashAudioSource = gameObject.AddComponent<AudioSource>();
                flashAudioSource.playOnAwake = false;
                flashAudioSource.spatialBlend = 0f; // 2D 全螢幕音效
            }
            flashAudioSource.clip = flashResonanceSFX;
            flashAudioSource.volume = 0f;
            flashAudioSource.time = 0f;
            flashAudioSource.Play();
        }

        float inTimer = 0f;
        while (inTimer < flashFadeInDuration)
        {
            inTimer += Time.deltaTime;
            float norm = Mathf.Clamp01(inTimer / flashFadeInDuration);
            float a = Mathf.Lerp(0f, peak, norm);
            flashImage.color = new Color(1f, 1f, 1f, a);

            if (flashAudioSource != null && flashAudioSource.isPlaying)
            {
                flashAudioSource.volume = AudioManager.ScaleSfx(sfxVolume * Mathf.Clamp01(a / Mathf.Max(0.01f, maxFlashAlpha)));   // ★1210g 小閃光比較小聲
            }

            yield return null;
        }

        flashImage.color = new Color(1f, 1f, 1f, peak);
        if (flashAudioSource != null && flashAudioSource.isPlaying)
        {
            flashAudioSource.volume = AudioManager.ScaleSfx(sfxVolume * Mathf.Clamp01(peak / Mathf.Max(0.01f, maxFlashAlpha)));
        }

        float outDuration = Mathf.Max(0.5f, totalDuration - flashFadeInDuration);
        float outTimer = 0f;
        while (outTimer < outDuration)
        {
            outTimer += Time.deltaTime;
            float norm = Mathf.Clamp01(outTimer / outDuration);
            float a = Mathf.Lerp(peak, 0f, norm);
            flashImage.color = new Color(1f, 1f, 1f, a);

            if (flashAudioSource != null && flashAudioSource.isPlaying)
            {
                flashAudioSource.volume = AudioManager.ScaleSfx(sfxVolume * Mathf.Clamp01(a / Mathf.Max(0.01f, maxFlashAlpha)));   // ★1210g 小閃光比較小聲
            }

            yield return null;
        }

        flashImage.color = new Color(1f, 1f, 1f, 0f);

        // ★ 白光閃爍結束瞬間：立即徹底停止音效，絕不拖尾或超時！
        if (flashAudioSource != null && flashAudioSource.isPlaying)
        {
            flashAudioSource.Stop();
        }
    }

    private IEnumerator SmoothZoomLens(float targetSize, float speed)
    {
        float timer = 0f;
        while (timer < 1.0f)
        {
            timer += Time.deltaTime * speed;

            if (activeVcam3 != null)
            {
                var lens = activeVcam3.Lens;
                if (isOrthographic)
                {
                    lens.OrthographicSize = Mathf.Lerp(lens.OrthographicSize, targetSize, Time.deltaTime * speed * 3f);
                }
                else
                {
                    lens.FieldOfView = Mathf.Lerp(lens.FieldOfView, targetSize, Time.deltaTime * speed * 3f);
                }
                activeVcam3.Lens = lens;
            }
            else if (activeVcamLegacy != null)
            {
                var lens = activeVcamLegacy.m_Lens;
                if (isOrthographic)
                {
                    lens.OrthographicSize = Mathf.Lerp(lens.OrthographicSize, targetSize, Time.deltaTime * speed * 3f);
                }
                else
                {
                    lens.FieldOfView = Mathf.Lerp(lens.FieldOfView, targetSize, Time.deltaTime * speed * 3f);
                }
                activeVcamLegacy.m_Lens = lens;
            }

            yield return null;
        }
    }

    private void SetCameraTarget(Transform target, bool isFocusingLight = false)
    {
        if (target == null) return;

        if (activeVcam3 != null)
        {
            var t = activeVcam3.Target;
            t.TrackingTarget = target;
            activeVcam3.Target = t;
            activeVcam3.Follow = target;

            if (cmFollow != null)
            {
                cmFollow.FollowOffset = new Vector3(cmFollow.FollowOffset.x, 0f, cmFollow.FollowOffset.z);
            }
        }

        if (activeVcamLegacy != null)
        {
            activeVcamLegacy.Follow = target;
        }
    }

    private IEnumerator FinishCutsceneRoutine()
    {
        if (delayBeforeShatter > 0f && !_brokeMidStroke)   // ★1211 摸到一半就碎：不等，當下碎
        {
            yield return new WaitForSeconds(delayBeforeShatter);
        }

        // 觸發鏡牆玻璃碎裂特效 (方案 B)
        if (triggerShatterAtEnd && mirrorWall != null)
        {
            Debug.Log("💥【鏡牆演出】4 顆光球充能完畢，觸發鏡牆玻璃碎裂特效！");
            // ★1211 手把震動：碎的那一瞬間先重重一下（她的手正貼在上面），再接玻璃碎裂的細碎餘震
            PadRumble.PlayExclusive(PadRumble.Settings.mirrorTouchShatter);
            PadRumble.Play(PadRumble.Settings.glassShatter);

            // 播放鏡牆碎裂音效
            if (mirrorShatterSFX != null)
            {
                PlayDirectSFX(mirrorShatterSFX, sfxVolume);
            }

            Destructible dest = mirrorWall.GetComponent<Destructible>();
            if (dest == null) dest = mirrorWall.GetComponentInChildren<Destructible>();

            GlassShatterFX gfx = mirrorWall.GetComponent<GlassShatterFX>();
            if (gfx == null) gfx = mirrorWall.GetComponentInChildren<GlassShatterFX>();

            if (dest != null)
            {
                dest.Shatter();
            }
            else if (gfx != null)
            {
                gfx.ExecuteShatter();
            }
            else
            {
                mirrorWall.SetActive(false);
            }
        }

        // ★1210g 鏡子碎了：鏡中的遮罩、倒影、光點、黑影全部收掉。
        //   鏡頭錨點先留著（鏡頭還跟著它），等鏡頭交還給玩家之後再刪
        DestroyFxRoot(false);

        if (delayBeforeRestorePlayer > 0f)
        {
            yield return new WaitForSeconds(delayBeforeRestorePlayer);
        }

        // 還原相機追蹤主角
        if (originalCameraTarget != null)
        {
            SetCameraTarget(originalCameraTarget, false);
        }
        else if (cachedPlayer != null)
        {
            SetCameraTarget(cachedPlayer.transform, false);
        }

        // ★1210g 鏡頭已經回到主角身上，固定構圖用的錨點可以刪了
        DestroyCamAnchor();

        if (enableCameraZoom)
        {
            yield return StartCoroutine(SmoothZoomLens(originalLensSize, zoomTransitionSpeed * 0.8f));
        }

        // ★1023 碎掉之後先翻繪本 060～062（她的光被鏡子吸走、鏡中的她走出來）＝怪物是從哪裡來的；之後才是 M5「我也可以求救」
        if (playPagesAfterShatter && pagesAfterShatter != null && pagesAfterShatter.Length > 0)
        {
            if (cachedPlayer != null) cachedPlayer.isCutsceneFrozen = true;
            if (pagesDelayAfterShatter > 0f) yield return new WaitForSeconds(pagesDelayAfterShatter);   // ★1023b 碎片飛完再翻（第一版碎片停在半空，翻完才繼續飛）
            Debug.Log("📖【鏡牆】★1023 碎掉之後翻 " + pagesAfterShatter.Length + " 頁繪本，解釋怪物的來處");
            yield return StoryPageCard.PlayRoutine(pagesAfterShatter, pageHoldSeconds, false, true);
        }
        StoryProgress.Unlock(StoryProgress.MirrorPagesEnd, "鏡牆碎掉（060～067）");   // ★1023d 繪本這幾頁等鏡子碎了才開（067 結-7＝黑影追她）

        // ★鏡牆吸入演完 → 過場文字 → 回到遊戲（黑幕自己收掉，不載場景）
        //   接下來玩家往前走會踩到 ShadowMonsterTrigger，黑影才開始追。
        //   結局不在這裡，在「收完最後一根燭火」——見 ShadowMonsterController。
        if (playCardAfterCutscene && !string.IsNullOrEmpty(afterCutsceneCardId))
        {
            if (cachedPlayer != null) cachedPlayer.isCutsceneFrozen = true;

            if (StoryCardPlayer.Instance != null && StoryCardPlayer.Instance.HasCard(afterCutsceneCardId))
            {
                // (true, true) ＝自己淡入黑幕、播完自己淡出，播完畫面回到遊戲
                yield return StoryCardPlayer.Instance.Play(afterCutsceneCardId, true, true);
            }
            Debug.Log("📖【鏡牆】過場文字播完，控制權交還玩家，接下來是黑影追逐。");
        }

        ReleaseTouch();   // ★1211 手貼鏡面的 IK、模型位置、鏡牆碰撞還原（鏡牆已經碎了）
        if (cachedPlayer != null)
        {
            cachedPlayer.isCutsceneFrozen = false;
        }

        isCutsceneRunning = false;
        IsAnyCutsceneRunning = false;
        _sequenceCompleted = true;

        // ★關鍵：鏡牆的 Destructible 自己也是 IResettable，重生時它會自行
        //   SetActive(true) ＋ 重新開啟所有 Renderer 與 Collider 把自己復原。
        //   光是我這邊不還原沒有用，得直接告訴它「碎了就別再站起來」。
        if (mirrorWall != null)
        {
            Destructible d = mirrorWall.GetComponent<Destructible>();
            if (d == null) d = mirrorWall.GetComponentInChildren<Destructible>();
            if (d != null)
            {
                d.keepShatteredOnReset = true;
                Debug.Log("🪞【鏡牆】演出完成，已標記為「重生後保持破碎」。");
            }
            else
            {
                Debug.LogWarning("🪞【鏡牆】找不到 Destructible，無法標記保持破碎——重生後鏡牆可能會復原。");
            }
        }
        else
        {
            Debug.LogWarning("🪞【鏡牆】mirrorWall 參考是空的，無法標記保持破碎。");
        }

        Debug.Log("✅【鏡牆演出全流程結束】相機已還原追蹤主角，玩家控制權已完全恢復！");
    }

    /// <summary>
    /// 【IResettable 實作】：主角死亡重生時，強制中止演出並 100% 刷新所有光球、鏡牆與相機狀態！
    /// </summary>
    public void ResetToInitialState()
    {
        // ★★ 演出已經整段跑完就不要還原鏡牆 ★★
        //   玻璃館的存檔點在 x=-36.6，而鏡牆本體在 x=-37.73（實體碰撞 -38.33 ~ -37.12）。
        //   演完之後死亡重生，如果照舊「100% 還原鏡牆與 4 顆光球」，
        //   玩家一睜眼旁邊就立著一道她剛剛才打破的牆，演出也被重新武裝，
        //   往回走還會再播一次。這裡只做收尾，不還原場景物件。
        if (_sequenceCompleted)
        {
            Debug.Log("🔄【鏡牆演出】演出早已完成，重生時保持鏡牆破碎狀態，只收尾殘留狀態。");

            StopAllCoroutines();
            ReleaseScriptedWalk();
            mainCutsceneCoroutine = null;
            flashCoroutine = null;
            isCutsceneRunning = false;
            IsAnyCutsceneRunning = false;
            // hasTriggered 保持 true：不要讓演出重新武裝

            DestroyFxRoot(true);   // ★1210g 殘留的鏡中特效與鏡頭錨點一併清掉

            if (hoverAudioSource != null) hoverAudioSource.Stop();
            if (flashAudioSource != null) flashAudioSource.Stop();
            if (flashImage != null) flashImage.color = new Color(1f, 1f, 1f, 0f);

            // 相機與控制權還是要還給玩家
            FindCinemachineCameras();
            if (cachedPlayer == null) cachedPlayer = FindFirstObjectByType<PlayerMovement>();
            if (cachedPlayer != null)
            {
                SetCameraTarget(cachedPlayer.transform, false);
                cachedPlayer.isCutsceneFrozen = false;
            }
            if (activeVcam3 != null)
            {
                var lens2 = activeVcam3.Lens;
                if (isOrthographic) lens2.OrthographicSize = originalLensSize;
                else lens2.FieldOfView = originalLensSize;
                activeVcam3.Lens = lens2;
            }

            // 碎片還是要清掉，不然會留一地碎玻璃
            ShatteredObject[] stale = FindObjectsByType<ShatteredObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var so in stale) { if (so != null) Destroy(so.gameObject); }
            return;
        }

        Debug.Log("🔄【鏡牆演出】收到重生重置訊號！全面中止演出並刷新 4 顆光球與鏡牆...");

        // 1. 中止所有演出協程
        StopAllCoroutines();
        ReleaseScriptedWalk();
        mainCutsceneCoroutine = null;
        flashCoroutine = null;
        isCutsceneRunning = false;
        IsAnyCutsceneRunning = false;
        hasTriggered = false;

        DestroyFxRoot(true);   // ★1210g 鏡中特效（遮罩、倒影、光點…）、鏡頭錨點、飛行軌跡全部清掉

        if (hoverAudioSource != null)
        {
            hoverAudioSource.Stop();
        }

        if (flashAudioSource != null)
        {
            flashAudioSource.Stop();
        }

        // 2. 隱藏白光閃爍畫面
        if (flashImage != null)
        {
            flashImage.color = new Color(1f, 1f, 1f, 0f);
        }

        // ★ 核心狀態分支：如果玩家已經完成鏡牆演出（到達鏡牆後方 Checkpoint 重生）
        if (_sequenceCompleted)
        {
            Debug.Log("🪞【鏡牆演出】玩家已通關鏡牆並在後方重生：執行 HideMirrorFrontVisualsAfterRespawn()...");
            HideMirrorFrontVisualsAfterRespawn();
            return;
        }

        // 3. 100% 還原所有 4 顆光球的位置、大小、顯示狀態與粒子
        if (fairyLights != null)
        {
            for (int i = 0; i < fairyLights.Length; i++)
            {
                GameObject lightObj = fairyLights[i];
                if (lightObj != null)
                {
                    lightObj.SetActive(true);
                    if (_initialLightPositions != null && i < _initialLightPositions.Length)
                    {
                        lightObj.transform.position = _initialLightPositions[i];
                    }
                    if (_initialLightScales != null && i < _initialLightScales.Length)
                    {
                        lightObj.transform.localScale = _initialLightScales[i];
                    }

                    // 還原 SpriteRenderer 透明度
                    SpriteRenderer[] srs = lightObj.GetComponentsInChildren<SpriteRenderer>(true);
                    foreach (var sr in srs)
                    {
                        if (sr != null)
                        {
                            Color c = sr.color;
                            c.a = 1f;
                            sr.color = c;
                        }
                    }

                    // ★1210g 還原視覺子物件的旋轉、縮放、顏色（飛行時被拉長、轉向、變白過）
                    SpriteRenderer visSr = FindOrbVisual(lightObj);
                    if (visSr != null && _initialVisualRot != null && i < _initialVisualRot.Length)
                    {
                        visSr.transform.localRotation = _initialVisualRot[i];
                        visSr.transform.localScale = _initialVisualScale[i];
                        Color vc = _initialVisualColor[i];
                        vc.a = 1f;
                        visSr.color = vc;
                    }

                    // 重新啟動 ParticleSystem 噴發
                    ParticleSystem[] pss = lightObj.GetComponentsInChildren<ParticleSystem>(true);
                    foreach (var ps in pss)
                    {
                        if (ps != null)
                        {
                            ps.Clear();
                            ps.Play();
                        }
                    }
                }
            }
        }

        // 4. 100% 還原鏡牆與碎裂特效
        if (mirrorWall != null)
        {
            mirrorWall.SetActive(true);
            Destructible dest = mirrorWall.GetComponent<Destructible>();
            if (dest == null) dest = mirrorWall.GetComponentInChildren<Destructible>();
            if (dest != null) dest.ResetToInitialState();

            GlassShatterFX gfx = mirrorWall.GetComponent<GlassShatterFX>();
            if (gfx == null) gfx = mirrorWall.GetComponentInChildren<GlassShatterFX>();
            if (gfx != null) gfx.ResetToInitialState();
        }

        // 4.5 ★保險：把場上殘留的碎片全部清掉
        //   碎裂時生成的碎片（ShatteredObject）是獨立的場景根物件，不掛在鏡牆底下。
        //   只要 Destructible 那邊的參考斷了——例如本體 Shatter() 之後被 SetActive(false)、
        //   或碎片自己先被 disappearDelay 處理過——重生後就會看到一地碎玻璃，
        //   鏡牆明明復原了、破掉的那份卻還在畫面上。整場掃一次，確保不會留。
        //   重生本來就會把所有可破壞物復原，所以連玻璃地板的碎片一起清掉才是對的。
        ShatteredObject[] leftovers = FindObjectsByType<ShatteredObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (leftovers != null && leftovers.Length > 0)
        {
            Debug.Log($"🧹【鏡牆演出】清掉場上殘留的 {leftovers.Length} 份碎片。");
            foreach (var so in leftovers)
            {
                if (so != null) Destroy(so.gameObject);
            }
        }

        // 5. 還原相機鏡頭尺寸與目標
        FindCinemachineCameras();
        if (cachedPlayer == null) cachedPlayer = FindFirstObjectByType<PlayerMovement>();
        if (cachedPlayer != null)
        {
            SetCameraTarget(cachedPlayer.transform, false);
            cachedPlayer.isCutsceneFrozen = false;
        }
        else if (originalCameraTarget != null)
        {
            SetCameraTarget(originalCameraTarget, false);
        }

        if (activeVcam3 != null)
        {
            var lens = activeVcam3.Lens;
            if (isOrthographic) lens.OrthographicSize = originalLensSize;
            else lens.FieldOfView = originalLensSize;
            activeVcam3.Lens = lens;
        }
        else if (activeVcamLegacy != null)
        {
            var lens = activeVcamLegacy.m_Lens;
            if (isOrthographic) lens.OrthographicSize = originalLensSize;
            else lens.FieldOfView = originalLensSize;
            activeVcamLegacy.m_Lens = lens;
        }

        Debug.Log("✅【鏡牆演出】光球、鏡牆與相機已全數刷新重置完畢！");
    }

    /// <summary>
    /// 鏡牆後方 Checkpoint 重生：隱藏前方 4 顆光球與鏡牆視覺，但保留鏡牆實體 Collider 阻擋玩家往回走
    /// </summary>
    public void HideMirrorFrontVisualsAfterRespawn()
    {
        // 1. 隱藏前方 4 顆光球
        if (fairyLights != null)
        {
            foreach (var lightObj in fairyLights)
            {
                if (lightObj != null)
                {
                    lightObj.SetActive(false);
                }
            }
        }

        // 2. 處理鏡牆：視覺關閉 (Renderer OFF)、碰撞開啟 (Collider ON)
        if (mirrorWall != null)
        {
            mirrorWall.SetActive(true); // 保持 GameObject 啟動狀態以維持 Collider 物理作用

            // 關閉所有視覺渲染組件 (SpriteRenderer / MeshRenderer)
            SpriteRenderer[] srs = mirrorWall.GetComponentsInChildren<SpriteRenderer>(true);
            foreach (var sr in srs)
            {
                if (sr != null) sr.enabled = false;
            }

            MeshRenderer[] mrs = mirrorWall.GetComponentsInChildren<MeshRenderer>(true);
            foreach (var mr in mrs)
            {
                if (mr != null) mr.enabled = false;
            }

            // 確保實體碰撞體開啟，阻擋玩家往鏡牆前方走
            Collider[] cols = mirrorWall.GetComponentsInChildren<Collider>(true);
            foreach (var col in cols)
            {
                if (col != null)
                {
                    col.enabled = true;
                    col.isTrigger = false;
                }
            }

            // 保持 Destructible 為破碎完成狀態
            Destructible dest = mirrorWall.GetComponent<Destructible>();
            if (dest == null) dest = mirrorWall.GetComponentInChildren<Destructible>();
            if (dest != null)
            {
                dest.keepShatteredOnReset = true;
            }
        }

        // 3. 清理場上殘留碎片
        ShatteredObject[] leftovers = FindObjectsByType<ShatteredObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (leftovers != null && leftovers.Length > 0)
        {
            foreach (var so in leftovers)
            {
                if (so != null) Destroy(so.gameObject);
            }
        }

        // 4. 相機目標確保為主角
        FindCinemachineCameras();
        if (cachedPlayer == null) cachedPlayer = FindFirstObjectByType<PlayerMovement>();
        if (cachedPlayer != null)
        {
            SetCameraTarget(cachedPlayer.transform, false);
            cachedPlayer.isCutsceneFrozen = false;
        }
    }

    // ══════════════════════════════════════════════════════════════════
    // ★1210g 方案B：鏡中倒影接住光 —— 特效區
    //   所有執行時才生出來的東西（遮罩、倒影、光圈、鏡面變亮、鏡中光點、黑影、鏡頭錨點）
    //   都掛在同一個 _fxRoot 底下；鏡子碎掉、或主角死亡重生時整個刪掉。
    //   鏡中特效全部用 SpriteMask 的「自訂範圍」(排序 49～57) 限制，只影響這裡生的精靈，
    //   不會干擾 GlassBridgeCollapse 的遮罩，也不會被它干擾。
    // ══════════════════════════════════════════════════════════════════
    private const int FxOrderMin = 49;        // 遮罩自訂範圍：最下層
    private const int FxOrderMax = 57;        // 遮罩自訂範圍：最上層
    private const int OrderOverlay = 51;      // 鏡面變亮的覆蓋層
    private const int OrderReflection = 52;   // 鏡中倒影
    private const int OrderDot = 53;          // 困在鏡子裡的光點
    private const int OrderRing = 54;         // 水波圈
    private const int OrderPop = 55;          // 接觸光暈（不受遮罩，鏡面外也看得到）
    private const int OrderShadow = 56;       // 預告黑影
    private const float TrappedDotSize = 0.35f;

    /// <summary>單一顆光球在這段演出裡的視覺資料</summary>
    private class OrbFx
    {
        public GameObject root;
        public SpriteRenderer sr;          // 光球主圖（面積最大的 SpriteRenderer）
        public Transform visual;           // 主圖所在的子物件（會被轉向、拉長、縮小）
        public Vector3 visCenterStart;     // 起飛時「看得到的圓心」世界座標
        public Vector3 visOffset;          // 圓心 − 根物件原點（起飛時量一次；根物件要移到「目標點 − 這個差」）
        public Vector3 pivotOffset;        // 圓心 − 視覺子物件原點（倒影擺位用）
        public float diameter;             // 光球視覺直徑
        public Quaternion origLocalRot;
        public Vector3 origLocalScale;
        public Color origColor;
        public Vector3 curStretch = Vector3.one;
        public TrailRenderer trail;
        public SpriteRenderer refl;        // 鏡中倒影
    }

    /// <summary>困在鏡子裡的光點</summary>
    private class TrappedDot
    {
        public Transform tf;
        public SpriteRenderer sr;
        public Vector3 from, to;
        public float age;
        public float seed;
    }

    private GameObject _fxRoot;
    private Transform _camAnchor;
    private Material _fxMat;
    private readonly List<Object> _fxObjects = new List<Object>();        // 程序貼圖、Sprite、材質，跟著根物件一起銷毀
    private readonly List<TrailRenderer> _fxTrails = new List<TrailRenderer>();
    private readonly Dictionary<GameObject, OrbFx> _orbFx = new Dictionary<GameObject, OrbFx>();
    private readonly List<TrappedDot> _dots = new List<TrappedDot>();
    private SpriteRenderer _mirrorSr;
    private SpriteMask _mirrorMask;
    private Bounds _mirrorBounds;
    private Vector3 _fxCenter;                 // 鏡面中心（光球與倒影相遇的點）
    private int _fxLayerId;
    private Sprite _spSoftDot, _spRing, _spSmoke, _spSoftBox;
    private SpriteRenderer _overlay;
    private float _overlayAlpha, _overlayTarget;
    private float _dotMul = 1f, _dotMulTarget = 1f;
    private SpriteRenderer _shadowSr;
    private Vector3 _shadowBaseScale;
    private Vector3 _shadowBasePos;
    private Coroutine _fxDriver;

    private void OnDestroy()
    {
        DestroyFxRoot(true);
    }

    /// <summary>找光球「看得到的那個圓」：光球底下面積最大的 SpriteRenderer（和 GuidanceLightBackdrop 同一套判斷）</summary>
    private static SpriteRenderer FindOrbVisual(GameObject orb)
    {
        if (orb == null) return null;
        SpriteRenderer best = null;
        float bestArea = -1f;
        foreach (var s in orb.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (s == null || s.sprite == null) continue;
            Vector3 b = s.sprite.bounds.size;
            Vector3 ls = s.transform.lossyScale;
            float area = Mathf.Abs(b.x * ls.x * b.y * ls.y);
            if (area > bestArea) { bestArea = area; best = s; }
        }
        return best;
    }

    private Material GetFxMat()
    {
        if (_fxMat == null)
        {
            Shader sh = Shader.Find("Sprites/Default");   // 在 Always Included Shaders 裡，打包後也找得到
            if (sh != null)
            {
                _fxMat = new Material(sh);
                _fxMat.name = "鏡牆特效材質（自動生成）";
                _fxObjects.Add(_fxMat);
            }
        }
        return _fxMat;
    }

    private Sprite MakeProceduralSprite(string spriteName, int size, System.Func<float, float, float> alphaFn)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = spriteName + "_tex";
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        Color32[] px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f) / size * 2f - 1f;
                float ny = (y + 0.5f) / size * 2f - 1f;
                float a = Mathf.Clamp01(alphaFn(nx, ny));
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply(false);
        // ppu = 邊長 → 直徑剛好 1 單位，之後用縮放決定大小
        // ★1210h 用 FullRect（四方形網格）：柔邊貼圖本來就整張都有東西，不需要 Tight 網格去貼輪廓
        Sprite sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size, 0, SpriteMeshType.FullRect);
        sp.name = spriteName;
        _fxObjects.Add(tex);
        _fxObjects.Add(sp);
        return sp;
    }

    private SpriteRenderer MakeFxSprite(string objName, Sprite sprite, int order, bool masked, Color color, Vector3 pos, Vector3 scale)
    {
        GameObject go = new GameObject(objName);
        go.transform.SetParent(_fxRoot != null ? _fxRoot.transform : null, false);
        go.transform.position = pos;
        go.transform.localScale = scale;
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        // ★1210h 每顆特效精靈各自一份材質：好幾顆一模一樣的精靈（同圖、同材質）會被 Unity 合併成一批來畫，
        //        合併之後柔邊貼圖會掉，鏡中光點就變成實心方塊（在編輯器裡實測重現過）。各自一份材質就不會被合併。
        Material shared = GetFxMat();
        if (shared != null)
        {
            Material own = new Material(shared);
            own.name = shared.name + "_" + objName;
            _fxObjects.Add(own);   // 跟著特效根物件一起清掉
            sr.sharedMaterial = own;
        }
        sr.sortingLayerID = _fxLayerId;
        sr.sortingOrder = order;
        sr.maskInteraction = masked ? SpriteMaskInteraction.VisibleInsideMask : SpriteMaskInteraction.None;
        sr.color = color;
        return sr;
    }

    /// <summary>建立這一輪演出的特效根物件、鏡面遮罩、覆蓋層與程序貼圖</summary>
    private void BuildFx(Vector3 wallCenter)
    {
        DestroyFxRoot(true);

        _fxRoot = new GameObject("★1210g_鏡牆特效根");   // 位置、旋轉、縮放維持預設，底下的物件才能直接用世界座標
        _fxCenter = wallCenter;
        _fxLayerId = 0;
        _mirrorBounds = new Bounds(wallCenter, new Vector3(3f, 8f, 1f));

        _mirrorSr = null;
        if (mirrorWall != null)
        {
            _mirrorSr = mirrorWall.GetComponent<SpriteRenderer>();
            if (_mirrorSr == null) _mirrorSr = mirrorWall.GetComponentInChildren<SpriteRenderer>();
        }

        _spSoftDot = MakeProceduralSprite("柔邊光點", 64, (nx, ny) =>
        {
            float r = Mathf.Sqrt(nx * nx + ny * ny);
            return r >= 1f ? 0f : 1.25f * Mathf.Pow(1f - r, 1.6f);
        });
        _spRing = MakeProceduralSprite("細柔環", 128, (nx, ny) =>
        {
            float r = Mathf.Sqrt(nx * nx + ny * ny);
            float d = (r - 0.82f) / 0.07f;
            return r >= 1f ? 0f : Mathf.Exp(-d * d);
        });
        _spSoftBox = MakeProceduralSprite("柔邊方塊", 64, (nx, ny) =>
        {
            float m = Mathf.Min(1f - Mathf.Abs(nx), 1f - Mathf.Abs(ny));
            return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(m / 0.5f));
        });
        _spSmoke = MakeProceduralSprite("暗煙團", 128, (nx, ny) =>
        {
            float r = Mathf.Sqrt(nx * nx + ny * ny);
            float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - r) / 0.65f));
            float n = 0.6f * Mathf.PerlinNoise((nx + 1f) * 1.6f + 3.1f, (ny + 1f) * 1.6f + 7.7f)
                    + 0.4f * Mathf.PerlinNoise((nx + 1f) * 4.2f + 19.3f, (ny + 1f) * 4.2f + 2.9f);
            return env * Mathf.Clamp01(n * 1.6f - 0.15f);
        });

        if (_mirrorSr != null && _mirrorSr.sprite != null)
        {
            _fxLayerId = _mirrorSr.sortingLayerID;
            _mirrorBounds = _mirrorSr.bounds;
            _spRing = MakeEllipseRingSprite(_mirrorBounds.size.y / Mathf.Max(0.01f, _mirrorBounds.size.x));   // ★1210j 漣漪改成跟鏡子同比例的橢圓
            _fxCenter = _mirrorBounds.center;

            // 鏡面遮罩：跟鏡牆精靈一模一樣（同圖、同位置、同旋轉、同縮放）
            GameObject mg = new GameObject("鏡面遮罩");
            mg.transform.SetParent(_fxRoot.transform, false);
            mg.transform.SetPositionAndRotation(_mirrorSr.transform.position, _mirrorSr.transform.rotation);
            Vector3 ls = _mirrorSr.transform.lossyScale;
            if (_mirrorSr.flipX) ls.x = -ls.x;
            if (_mirrorSr.flipY) ls.y = -ls.y;
            mg.transform.localScale = ls;
            _mirrorMask = mg.AddComponent<SpriteMask>();
            _mirrorMask.sprite = _mirrorSr.sprite;
            _mirrorMask.alphaCutoff = 0.1f;
            _mirrorMask.sortingLayerID = _fxLayerId;
            _mirrorMask.sortingOrder = FxOrderMin - 1;
            // 自訂範圍：只影響排序 49～57 的精靈（也就是這裡自己生的特效），其他場景精靈完全不受影響
            _mirrorMask.isCustomRangeActive = true;
            _mirrorMask.backSortingLayerID = _fxLayerId;
            _mirrorMask.backSortingOrder = FxOrderMin;
            _mirrorMask.frontSortingLayerID = _fxLayerId;
            _mirrorMask.frontSortingOrder = FxOrderMax;

            // 鏡面「被光填滿」的覆蓋層：每吸一顆，目標透明度 +0.08
            _overlay = MakeFxSprite("鏡面變亮覆蓋層", _spSoftBox, OrderOverlay, true, new Color(0.85f, 0.93f, 1f, 0f),
                new Vector3(_fxCenter.x, _fxCenter.y, _fxCenter.z),
                new Vector3(_mirrorBounds.size.x * 1.05f, _mirrorBounds.size.y * 1.05f, 1f));
        }
        else
        {
            Debug.LogWarning("⚠️【鏡牆演出】★1210g 找不到鏡牆的 SpriteRenderer，跳過鏡中倒影／光點特效（光球仍會飛入並消融）。");
        }

        _overlayAlpha = 0f;
        _overlayTarget = 0f;
        _dotMul = 1f;
        _dotMulTarget = 1f;
        _fxDriver = StartCoroutine(FxDriverRoutine());
    }

    /// <summary>刪掉特效根物件（以及軌跡、程序貼圖）。destroyAnchor=false 時鏡頭錨點先留著，等鏡頭還給主角再刪</summary>
    private void DestroyFxRoot(bool destroyAnchor)
    {
        if (_fxDriver != null)
        {
            StopCoroutine(_fxDriver);
            _fxDriver = null;
        }

        if (_camAnchor != null)
        {
            if (destroyAnchor)
            {
                Destroy(_camAnchor.gameObject);
                _camAnchor = null;
            }
            else
            {
                _camAnchor.SetParent(null, true);   // 先脫離根物件，免得被一起刪掉
            }
        }

        for (int i = 0; i < _fxTrails.Count; i++)
        {
            if (_fxTrails[i] != null) Destroy(_fxTrails[i]);
        }
        _fxTrails.Clear();

        if (_fxRoot != null) Destroy(_fxRoot);
        _fxRoot = null;

        for (int i = 0; i < _fxObjects.Count; i++)
        {
            if (_fxObjects[i] != null) Destroy(_fxObjects[i]);
        }
        _fxObjects.Clear();

        _fxMat = null;
        _trailTex = null;   // ★1210h 已經跟著 _fxObjects 刪掉了
        _spSoftDot = _spRing = _spSmoke = _spSoftBox = null;
        _mirrorMask = null;
        _mirrorSr = null;
        _overlay = null;
        _shadowSr = null;
        _refl = null;          // ★1211 倒影掛在特效根底下，已經一起刪了
        _reflSrc = _reflDst = null;
        ReleaseReflectionCamera();   // ★1211 還原各攝影機的拍攝圖層、倒影攝影機跟著根物件刪了
        _dots.Clear();
        _orbFx.Clear();
        _overlayAlpha = _overlayTarget = 0f;
        _dotMul = _dotMulTarget = 1f;
    }

    private void DestroyCamAnchor()
    {
        if (_camAnchor != null) Destroy(_camAnchor.gameObject);
        _camAnchor = null;
    }

    /// <summary>★1210g 固定構圖：在「所有光球 + 鏡牆」的範圍中心放一個錨點，鏡頭只對它跟隨一次，並縮放到剛好框得下（多留邊）</summary>
    // ───────── ★1210i 鏡頭跟著光球 ─────────
    private OrbFx _camFollowFx;      // 不是 null＝正在跟這顆飛行中的光球
    private Vector3 _camGoal;        // 沒有跟光球時，鏡頭要去的地方
    private Vector3 _camVel;

    private void SetupFollowCamera(GameObject firstLight)
    {
        GameObject anchor = new GameObject("★1210i_鏡頭錨點（跟光球）");
        anchor.transform.SetParent(_fxRoot != null ? _fxRoot.transform : null, false);
        // 從目前畫面中心出發，鏡頭不會一開始就跳
        Camera cam = Camera.main;
        Vector3 start = cam != null ? cam.transform.position : (firstLight != null ? firstLight.transform.position : _fxCenter);
        anchor.transform.position = new Vector3(start.x, start.y, _fxCenter.z);
        _camAnchor = anchor.transform;
        _camVel = Vector3.zero;
        _camFollowFx = null;
        _camGoal = firstLight != null ? GetOrCreateOrbFx(firstLight).visCenterStart : _fxCenter;

        SetCameraTarget(_camAnchor, true);
        if (enableCameraZoom)
        {
            StartCoroutine(SmoothZoomLens(zoomInLensSize, zoomTransitionSpeed));
        }
        StartCoroutine(FollowCameraRoutine(_camAnchor));
    }

    /// <summary>★1210i 每幀把鏡頭錨點平滑地帶到目標：飛行中＝光球（往鏡子偏一點），其他時候＝_camGoal</summary>
    private IEnumerator FollowCameraRoutine(Transform anchor)
    {
        while (anchor != null && anchor == _camAnchor)
        {
            Vector3 goal = _camGoal;
            if (_camFollowFx != null && _camFollowFx.root != null)
            {
                Vector3 orb = _camFollowFx.root.transform.position + _camFollowFx.visOffset;
                goal = Vector3.Lerp(orb, _fxCenter, cameraLeadToMirror);
            }
            goal.z = _fxCenter.z;
            anchor.position = Vector3.SmoothDamp(anchor.position, goal, ref _camVel, Mathf.Max(0.01f, cameraFollowSmooth));
            yield return null;
        }
    }

    private void SetupFixedFraming(List<GameObject> lights)
    {
        Bounds b = _mirrorSr != null ? _mirrorSr.bounds : new Bounds(_fxCenter, new Vector3(3f, 8f, 1f));
        for (int i = 0; i < lights.Count; i++)
        {
            if (lights[i] == null) continue;
            SpriteRenderer vsr = FindOrbVisual(lights[i]);
            if (vsr != null && vsr.bounds.size.sqrMagnitude > 1e-6f) b.Encapsulate(vsr.bounds);
            else b.Encapsulate(lights[i].transform.position);
        }

        GameObject anchor = new GameObject("★1210g_鏡頭錨點");
        anchor.transform.SetParent(_fxRoot != null ? _fxRoot.transform : null, false);
        anchor.transform.position = new Vector3(b.center.x, b.center.y, _fxCenter.z);
        _camAnchor = anchor.transform;

        SetCameraTarget(_camAnchor, true);

        if (enableCameraZoom)
        {
            float lens = zoomInLensSize;
            if (isOrthographic)
            {
                Camera cam = Camera.main;
                float aspect = (cam != null && cam.aspect > 0.01f) ? cam.aspect : 16f / 9f;
                float pad = 1f + Mathf.Max(0f, framingPadding);
                float needH = b.extents.y * pad;                 // 正交鏡頭的尺寸＝畫面高度的一半
                float needW = b.extents.x * pad / aspect;        // 寬度要換算成對應的高度
                lens = Mathf.Max(zoomInLensSize, Mathf.Max(needH, needW));
                Debug.Log($"📷【鏡牆演出】★1210g 固定構圖：範圍 {b.size.x:F1}×{b.size.y:F1}，鏡頭尺寸 {lens:F2}");
            }
            StartCoroutine(SmoothZoomLens(lens, zoomTransitionSpeed));
        }
    }

    // ───────── 光球視覺（飛行時的軌跡、倒影、還原） ─────────

    private OrbFx GetOrCreateOrbFx(GameObject lightObj)
    {
        OrbFx fx;
        if (_orbFx.TryGetValue(lightObj, out fx)) return fx;

        fx = new OrbFx();
        fx.root = lightObj;
        fx.sr = FindOrbVisual(lightObj);
        fx.visual = fx.sr != null ? fx.sr.transform : lightObj.transform;
        fx.origLocalRot = fx.visual.localRotation;
        fx.origLocalScale = fx.visual.localScale;
        fx.origColor = fx.sr != null ? fx.sr.color : Color.white;

        Vector3 rootPos = lightObj.transform.position;
        Vector3 center = rootPos;
        float dia = 1f;
        if (fx.sr != null)
        {
            Bounds bb = fx.sr.bounds;
            if (bb.size.sqrMagnitude > 1e-6f)
            {
                center = bb.center;
                dia = Mathf.Max(bb.size.x, bb.size.y);
            }
            else
            {
                center = fx.sr.transform.position;
            }
        }
        fx.visCenterStart = center;
        fx.visOffset = center - rootPos;                 // 視覺圓心不在根物件原點，量一次，之後都靠它換算
        fx.pivotOffset = center - fx.visual.position;
        fx.diameter = Mathf.Max(0.05f, dia);
        _orbFx[lightObj] = fx;
        return fx;
    }

    private void RestoreOrbVisual(OrbFx fx)
    {
        if (fx == null || fx.visual == null) return;
        fx.visual.localRotation = fx.origLocalRot;
        fx.visual.localScale = fx.origLocalScale;
        if (fx.sr != null) fx.sr.color = fx.origColor;
    }

    private void StartOrbTrail(OrbFx fx)
    {
        if (fx == null || fx.visual == null) return;
        Material m = GetFxMat();
        if (m == null) return;

        TrailRenderer tr = fx.visual.gameObject.AddComponent<TrailRenderer>();
        // ★1210h 光尾要有柔邊貼圖（橫向中間亮、兩側淡掉）。原本沒貼圖＝實心色帶，起飛很慢時縮成一塊五角形蓋在光球上
        Material tm = new Material(m);
        tm.name = m.name + "_光尾";
        tm.mainTexture = GetTrailTex();
        _fxObjects.Add(tm);
        tr.sharedMaterial = tm;
        tr.textureMode = LineTextureMode.Stretch;
        tr.time = 0.35f;
        tr.minVertexDistance = 0.05f;
        tr.numCapVertices = 0;      // ★1210h 不要圓頭：圓頭的頂點會拼出多邊形的邊
        tr.numCornerVertices = 2;
        tr.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);    // 頭粗尾細到 0
        tr.widthMultiplier = fx.diameter * 0.28f;   // ★1210h 原本 0.45，太粗
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.96f, 0.82f), 0f), new GradientColorKey(new Color(0.65f, 0.8f, 1f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.6f, 0.15f), new GradientAlphaKey(0f, 1f) });   // ★1210h 頭從 0 淡入（藏在光球裡），最亮 0.6（原 0.9）
        tr.colorGradient = g;
        tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        tr.receiveShadows = false;
        if (fx.sr != null)
        {
            tr.sortingLayerID = fx.sr.sortingLayerID;
            tr.sortingOrder = fx.sr.sortingOrder - 1;
        }
        tr.Clear();
        tr.emitting = true;
        fx.trail = tr;
        _fxTrails.Add(tr);
    }

    private Texture2D _trailTex;

    /// <summary>★1210h 光尾貼圖：沿著光尾方向（U）都一樣，橫切面（V）中間亮、兩側柔柔淡掉</summary>
    private Texture2D GetTrailTex()
    {
        if (_trailTex != null) return _trailTex;
        const int w = 4, h = 64;
        _trailTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        _trailTex.name = "光尾柔邊_tex";
        _trailTex.wrapMode = TextureWrapMode.Clamp;
        _trailTex.filterMode = FilterMode.Bilinear;
        Color32[] px = new Color32[w * h];
        for (int y = 0; y < h; y++)
        {
            float v = ((y + 0.5f) / h - 0.5f) / 0.22f;
            byte a = (byte)Mathf.RoundToInt(Mathf.Exp(-v * v) * 255f);
            for (int x = 0; x < w; x++) px[y * w + x] = new Color32(255, 255, 255, a);
        }
        _trailTex.SetPixels32(px);
        _trailTex.Apply(false);
        _fxObjects.Add(_trailTex);
        return _trailTex;
    }

    private void StopOrbTrail(OrbFx fx)
    {
        if (fx == null || fx.trail == null) return;
        fx.trail.emitting = false;
        Destroy(fx.trail, fx.trail.time + 0.1f);
        fx.trail = null;
    }

    private static Color ReflectionTint(float whiten)
    {
        return Color.Lerp(new Color(0.75f, 0.85f, 1f, 0.55f), new Color(1f, 1f, 1f, 0.9f), Mathf.Clamp01(whiten));
    }

    private void CreateReflection(OrbFx fx)
    {
        if (fx == null || fx.refl != null || _mirrorMask == null || fx.sr == null) return;
        fx.refl = MakeFxSprite("倒影_" + fx.root.name, fx.sr.sprite, OrderReflection, true, ReflectionTint(0f), _fxCenter, Vector3.one);
    }

    /// <summary>
    /// 倒影＝光球視覺中心對「鏡面中心那條直線」的鏡像。
    /// 鏡像 = 左右翻轉 + 旋轉角度取負；大小直接吃光球視覺子物件目前的世界縮放（所以拉長與縮小都會一起照）。
    /// </summary>
    private void UpdateReflection(OrbFx fx, Vector3 visPos, float mirrorX, Color tint)
    {
        if (fx == null || fx.refl == null || fx.sr == null || fx.visual == null) return;

        Vector3 p = visPos - fx.pivotOffset;    // 換回視覺子物件原點，鏡像後倒影的圓心才會剛好對稱
        Transform rt = fx.refl.transform;
        fx.refl.sprite = fx.sr.sprite;           // 光球是動畫精靈，每幀都要抄目前這一格
        fx.refl.flipX = !fx.sr.flipX;
        fx.refl.flipY = fx.sr.flipY;
        rt.position = new Vector3(2f * mirrorX - p.x, p.y, _fxCenter.z);
        rt.rotation = Quaternion.Euler(0f, 0f, -fx.visual.eulerAngles.z);
        Vector3 ls = fx.visual.lossyScale;
        rt.localScale = new Vector3(Mathf.Abs(ls.x), Mathf.Abs(ls.y), 1f);
        fx.refl.color = tint;
    }

    // ───────── 接觸瞬間的特效 ─────────

    private void SpawnContactFx()
    {
        if (_fxRoot == null) return;
        Vector3 T = _fxCenter;

        StartCoroutine(PopGlowRoutine(T));
        if (_mirrorMask != null)
        {
            StartCoroutine(RingRoutine(T, 0f, 0.7f));
            StartCoroutine(RingRoutine(T, 0.12f, 0.35f));
            _overlayTarget = Mathf.Min(0.6f, _overlayTarget + 0.08f);   // 鏡面每吸一顆就再亮一點
            SpawnTrappedDot(T);
        }
    }

    private IEnumerator PopGlowRoutine(Vector3 pos)
    {
        SpriteRenderer sr = MakeFxSprite("接觸光暈", _spSoftDot, OrderPop, false, new Color(1f, 1f, 1f, 0.85f), pos, Vector3.one * 3.5f * 0.6f);
        const float dur = 0.6f;
        float t = 0f;
        while (t < dur)
        {
            if (sr == null) yield break;
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            float e = 1f - (1f - k) * (1f - k);
            sr.transform.localScale = Vector3.one * 3.5f * Mathf.Lerp(0.6f, 1.4f, e);
            sr.color = new Color(1f, 1f, 1f, 0.85f * (1f - k));
            yield return null;
        }
        if (sr != null) Destroy(sr.gameObject);
    }

    private const float RingEndScale = 1.2f;   // ★1210j 1/0.85≈1.18：漣漪擴到鏡框外一點點（遮罩會切掉）

    /// <summary>
    /// ★1210j 橢圓細環：寬 1 單位、高 aspect 單位。用「到橢圓的距離」算線條，所以上下左右的線一樣細
    /// （不是把正圓拉長——那樣上下會變很粗）
    /// </summary>
    private Sprite MakeEllipseRingSprite(float aspect)
    {
        aspect = Mathf.Clamp(aspect, 0.25f, 6f);
        int w = 96;
        int h = Mathf.Clamp(Mathf.RoundToInt(w * aspect), 16, 512);
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.name = "橢圓細環_tex";
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        Color32[] px = new Color32[w * h];
        const float ringAt = 0.85f;    // 橢圓線在貼圖邊長 85% 的地方
        const float sigma = 0.035f;    // 線的粗細（以「半寬」為 1 的單位）
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float nx = (x + 0.5f) / w * 2f - 1f;
                float ny = (y + 0.5f) / h * 2f - 1f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);              // 橢圓「半徑」（線上＝ringAt）
                float a = 0f;
                if (r > 1e-4f && r < 1f)
                {
                    float grad = Mathf.Sqrt(nx * nx + (ny / aspect) * (ny / aspect)) / r;   // 換算成實際距離
                    float d = (r - ringAt) / Mathf.Max(1e-4f, grad) / sigma;
                    a = Mathf.Exp(-d * d);
                    a *= Mathf.Clamp01((1f - r) / 0.05f);                // 貼圖邊緣淡掉
                }
                px[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply(false);
        Sprite sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), w, 0, SpriteMeshType.FullRect);   // ppu＝寬 → 寬 1 單位
        sp.name = "橢圓細環";
        _fxObjects.Add(tex);
        _fxObjects.Add(sp);
        return sp;
    }

    private IEnumerator RingRoutine(Vector3 pos, float delay, float maxAlpha)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        if (_fxRoot == null) yield break;

        // ★1210j 橢圓漣漪：精靈寬 1 單位、高＝鏡子長寬比，所以等比縮放「鏡子寬度 × k」就是跟鏡子同比例的橢圓。
        //        橢圓線在貼圖 85% 的位置，k 到 RingEndScale 時剛好碰到鏡框
        float mirrorW = Mathf.Max(0.1f, _mirrorBounds.size.x);
        SpriteRenderer sr = MakeFxSprite("水波圈", _spRing, OrderRing, true, new Color(0.9f, 0.96f, 1f, maxAlpha), pos, Vector3.one * mirrorW * 0.1f);
        const float dur = 0.9f;
        float t = 0f;
        while (t < dur)
        {
            if (sr == null) yield break;
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            float e = 1f - (1f - k) * (1f - k);                  // 先快後慢地擴開
            sr.transform.localScale = Vector3.one * mirrorW * Mathf.Lerp(0.1f, RingEndScale, e);
            sr.color = new Color(0.9f, 0.96f, 1f, maxAlpha * (1f - k));
            yield return null;
        }
        if (sr != null) Destroy(sr.gameObject);
    }

    private void SpawnTrappedDot(Vector3 from)
    {
        // 在鏡面中間 70% 的範圍內隨機挑一個落點，盡量跟別的光點分開
        Vector3 to = from;
        for (int tries = 0; tries < 8; tries++)
        {
            Vector3 cand = new Vector3(
                _mirrorBounds.center.x + Random.Range(-0.35f, 0.35f) * _mirrorBounds.size.x,
                _mirrorBounds.center.y + Random.Range(-0.35f, 0.35f) * _mirrorBounds.size.y,
                from.z);
            bool far = true;
            for (int i = 0; i < _dots.Count; i++)
            {
                if ((_dots[i].to - cand).sqrMagnitude < 0.9f * 0.9f) { far = false; break; }
            }
            to = cand;
            if (far) break;
        }

        TrappedDot d = new TrappedDot();
        d.sr = MakeFxSprite("鏡中光點", _spSoftDot, OrderDot, true, new Color(1f, 0.96f, 0.85f, 0f), from, Vector3.one * TrappedDotSize);
        d.tf = d.sr.transform;
        d.from = from;
        d.to = to;
        d.seed = Random.Range(0f, 100f);
        _dots.Add(d);
    }

    /// <summary>每幀更新：鏡面變亮覆蓋層、鏡中光點的漂移／微晃／呼吸</summary>
    private IEnumerator FxDriverRoutine()
    {
        while (true)
        {
            float dt = Time.deltaTime;
            float now = Time.time;

            if (_overlay != null)
            {
                _overlayAlpha = Mathf.MoveTowards(_overlayAlpha, _overlayTarget, dt * 0.16f);   // 0.08 約 0.5 秒推完
                _overlay.color = new Color(0.85f, 0.93f, 1f, _overlayAlpha);
            }

            _dotMul = Mathf.MoveTowards(_dotMul, _dotMulTarget, dt * 3f);

            for (int i = 0; i < _dots.Count; i++)
            {
                TrappedDot d = _dots[i];
                if (d == null || d.sr == null) continue;

                d.age += dt;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(d.age / 2.5f));   // 2.5 秒從接觸點漂到落點
                float amp = 0.22f * k;                                              // 到位之後才開始輕輕晃
                Vector3 wander = new Vector3(
                    (Mathf.PerlinNoise(d.seed, now * 0.35f) - 0.5f) * 2f * amp,
                    (Mathf.PerlinNoise(d.seed + 31.7f, now * 0.35f) - 0.5f) * 2f * amp,
                    0f);
                d.tf.position = Vector3.Lerp(d.from, d.to, k) + wander;

                float pulse = Mathf.Lerp(0.55f, 0.9f, 0.5f + 0.5f * Mathf.Sin(now * 2.1f + d.seed));
                float fadeIn = Mathf.Clamp01(d.age / 0.3f);
                d.sr.color = new Color(1f, 0.96f, 0.85f, pulse * fadeIn * _dotMul);
            }

            yield return null;
        }
    }

    // ───────── 碎裂前的預告：鏡子裡閃過一團黑影 ─────────

    // ══════════════════════════════════════════
    // ★1211 走到鏡前、鏡中倒影、揮手
    // ══════════════════════════════════════════
    private bool _scriptedWalk;            // 劇情走路中：Update 不要把她的速度歸零
    private Transform _refl;               // 倒影的翻面樞紐（x 縮放 −1），底下是她模型的複製品
    private Transform _reflModel;
    private Transform[] _reflSrc, _reflDst; // 她的骨架 → 倒影的骨架（每幀照抄姿勢，動作、淡入淡出完全一樣）
    private float _reflAlpha;
    // 倒影的做法：她模型的複製品放在一個只有倒影攝影機看得到的圖層 → 拍成一張貼圖 →
    //            貼到一片照鏡面透視切好的網格上（四個角對準鏡面玻璃，中間用投影變換算，近大遠小、斜邊都對）。
    private Camera _reflCam;
    private RenderTexture _reflRT;
    private Mesh _reflMesh;
    private MeshRenderer _reflMr;
    private Material _reflMat;
    private Vector3[] _reflVerts;
    private Color[] _reflCols;
    private int _reflLayer = -1;
    private Vector3 _reflStageOffset;      // 複製品擺在哪（有空圖層＝就疊在她身上，光線一樣；沒有＝搬到很遠的地方）
    private float _reflW, _reflH, _reflFeetRel, _reflBodyRelX;   // 拍攝框（公尺）、腳底和身體中心相對根物件
    private float _reflZ;
    private float _hA, _hB, _hC, _hD, _hE, _hF, _hG, _hH;          // 鏡面單位正方形 → 世界座標的投影變換
    private float _planeW, _planeH;        // 鏡面「攤平」之後的實際寬高（公尺）：寬度已經除掉轉角的壓縮
    private readonly List<KeyValuePair<Camera, int>> _reflCamMasks = new List<KeyValuePair<Camera, int>>();
    private const int ReflNX = 10, ReflNY = 24;

    private IEnumerator WalkToMirrorAndWaveRoutine()
    {
        if (cachedPlayer == null || _fxRoot == null || _mirrorSr == null) yield break;
        Transform pt = cachedPlayer.transform;
        Animator anim = cachedPlayer.animator != null ? cachedPlayer.animator : cachedPlayer.GetComponentInChildren<Animator>();

        // 等最後那道大白光退一些再開始走
        yield return new WaitForSeconds(flashFadeInDuration + 0.1f);
        float waited = 0f;
        while (flashImage != null && flashImage.color.a > 0.45f && waited < whiteFlashDuration) { waited += Time.deltaTime; yield return null; }

        float mirrorX = _mirrorBounds.center.x;
        float dir = Mathf.Sign(mirrorX - pt.position.x);
        if (dir == 0f) dir = 1f;
        _touchDir = dir;
        BuildReflection();
        SetReflAlpha(0f);

        // ★1211 她要走到「伸手剛好碰到鏡面中線」的地方：量她頭的高度推算手伸出去多長
        Transform head = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
        Collider pcol = cachedPlayer.GetComponent<Collider>();
        float feetY = pcol != null ? pcol.bounds.min.y : pt.position.y - 1f;
        float headH = head != null ? Mathf.Max(0.3f, head.position.y - feetY) : (pcol != null ? pcol.bounds.size.y * 0.9f : 2f);
        float handY = anim != null ? anim.transform.TransformPoint(touchHandLocal).y : feetY + headH * 0.73f;   // 手舉起來貼著鏡子時的高度
        float glassX = GlassCenterX(handY);                    // 鏡面正中央（在手的高度）
        float palm = headH * palmGapRatio;
        _touchGlassX = glassX;

        // 鏡牆的碰撞先關掉（手要伸到鏡面中間，身體會進到鏡牆的碰撞盒裡），模型往鏡頭挪一點免得被 2D 鏡子蓋住
        SetMirrorCollisionIgnored(true);
        if (anim != null) { _touchModel = anim.transform; _touchModelLocal = anim.transform.localPosition; }

        if (anim != null)
        {
            _touchIK = anim.GetComponent<MirrorTouchIK>();
            if (_touchIK == null) _touchIK = anim.gameObject.AddComponent<MirrorTouchIK>();
            _touchIK.masterWeight = 0f;
            _touchIK.glassX = glassX - dir * palm;
            _touchIK.feetY = feetY;
            _touchIK.headHeight = headH;
        }

        float startX = pt.position.x;
        // 停的位置：動作裡手會伸到的地方（照她現在面向換算）停在鏡面中線「前面」touchStandBack 公尺，
        //   IK 只負責把手往前拉到鏡面上；手淡入淡出、撫摸前後晃的時候都不會越過鏡面（★1211 之前停太前面，手會穿進鏡子）
        float StopX()
        {
            float handOff = anim != null ? anim.transform.TransformPoint(touchHandLocal).x - pt.position.x : dir * headH * 0.5f;
            return glassX - dir * touchStandBack - handOff;
        }
        float total = (StopX() - startX) * dir;   // 要走多遠
        Debug.Log($"🪞【鏡牆】★1211 鏡面中線 x={glassX:F2}（手高 {handY:F2}），頭高 {headH:F2}，她要停在 x≈{StopX():F2}");

        _camFollowFx = null;
        if (total > 0.1f)
        {
            Debug.Log($"🪞【鏡牆】★1211 她慢慢走向鏡子：{startX:F2} → {StopX():F2}");
            _scriptedWalk = true;
            cachedPlayer.scriptedMove = true;
            float t = 0f, stuck = 0f, lastX = pt.position.x;
            while (t < 14f)
            {
                t += Time.deltaTime;
                float left = (StopX() - pt.position.x) * dir;
                if (left <= 0.03f) break;

                // 起步慢慢加速（0.5 秒），最後 1.1 公尺慢慢收步：速度不會一下子有、一下子沒
                float accel = Mathf.SmoothStep(0.3f, 1f, Mathf.Clamp01(t / 0.5f));
                float brake = Mathf.Lerp(0.16f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(left / 1.1f)));
                float input = mirrorWalkInput * accel * brake;
                cachedPlayer.scriptedMoveInput = dir * Mathf.Max(0.12f, input);   // 0.1 以下會被當成站著，在終點前就切成站姿
                // 腳步跟著速度放慢：正常走時＝mirrorWalkAnimSpeed，收步時再慢一點（不低於 0.45，不然像慢動作）
                if (anim != null) anim.speed = Mathf.Max(0.45f, mirrorWalkAnimSpeed * Mathf.Lerp(0.5f, 1f, input) / Mathf.Lerp(0.5f, 1f, mirrorWalkInput));

                float prog = total > 0.01f ? Mathf.Clamp01((pt.position.x - startX) * dir / total) : 1f;
                _touchZ = -modelTowardCamera * Mathf.SmoothStep(0f, 1f, prog * 2f);
                SetReflAlpha(reflectionAlpha * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.75f, prog)));
                _camGoal = Vector3.Lerp(pt.position, new Vector3(glassX, _fxCenter.y, _fxCenter.z), 0.5f);

                stuck = Mathf.Abs(pt.position.x - lastX) > 0.004f ? 0f : stuck + Time.deltaTime;
                lastX = pt.position.x;
                if (stuck > 0.8f) { Debug.LogWarning($"🪞【鏡牆】★1211 她走到 x={pt.position.x:F2} 就走不動了，在這裡停下"); break; }
                yield return null;
            }
            cachedPlayer.scriptedMoveInput = 0f;
            _scriptedWalk = false;
        }
        _touchZ = -modelTowardCamera;
        _camGoal = Vector3.Lerp(pt.position, new Vector3(glassX, _fxCenter.y, _fxCenter.z), 0.5f);

        // 停下：動作速度慢慢回到 1，倒影也完全浮出來
        float s0 = anim != null ? anim.speed : 1f;
        float g0 = _reflAlpha;
        for (float t = 0f; t < 0.35f; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / 0.35f);
            if (anim != null) anim.speed = Mathf.Lerp(s0, 1f, k);
            SetReflAlpha(Mathf.Lerp(g0, reflectionAlpha, k));
            yield return null;
        }
        if (anim != null) anim.speed = 1f;
        SetReflAlpha(reflectionAlpha);
        if (pauseBeforeWave > 0.35f) yield return new WaitForSeconds(pauseBeforeWave - 0.35f);

        // 揮手：用 Animator 自己的交叉淡入切進去、結束前就淡回站姿（倒影抄她的骨架，一起揮）
        if (anim != null && HasState(anim, waveStateName))
        {
            int hash = Animator.StringToHash(waveStateName);
            anim.CrossFadeInFixedTime(waveStateName, waveBlendIn, 0);
            Debug.Log("🪞【鏡牆】★1211 把手貼到鏡面上");
            float t = 0f;
            while (t < 15f)
            {
                t += Time.deltaTime;
                if (_touchIK != null) _touchIK.masterWeight = Mathf.SmoothStep(0f, 1f, t / 0.6f);
                AnimatorStateInfo cur = anim.GetCurrentAnimatorStateInfo(0);
                if (cur.shortNameHash == hash && !anim.IsInTransition(0))
                {
                    // ★1211 摸到一半：鏡子突然碎掉。手正貼著鏡面，碎的同時手失去支撐、慢慢放回站姿
                    if (shatterMidStroke && cur.normalizedTime >= shatterAtNormalized)
                    {
                        _brokeMidStroke = true;
                        break;
                    }
                    float len = Mathf.Max(0.1f, cur.length);
                    if (cur.normalizedTime >= 1f - Mathf.Min(0.45f, waveBlendOut / len)) break;
                }
                yield return null;
            }
            if (_brokeMidStroke)
            {
                Debug.Log("🪞【鏡牆】★1211 摸到一半，鏡子突然碎了");
                StartCoroutine(HandLosesGlassRoutine(anim));
                cachedPlayer.scriptedMove = false;
                yield break;   // 直接去碎（不預告、不等）
            }
            anim.CrossFadeInFixedTime("Idle", waveBlendOut, 0);   // PlayerMovement 這時記的也是 Idle，不會搶
            for (float k = 0f; k < waveBlendOut; k += Time.deltaTime)
            {
                if (_touchIK != null) _touchIK.masterWeight = 1f - Mathf.SmoothStep(0f, 1f, k / waveBlendOut);
                yield return null;
            }
            if (_touchIK != null) _touchIK.masterWeight = 0f;
        }
        else
        {
            Debug.LogWarning("🪞【鏡牆】★1211 PlayerAnimator 裡沒有「" + waveStateName + "」狀態，跳過揮手（請在 Unity 執行 Tools/★1211 設定鏡前揮手動作）");
            yield return new WaitForSeconds(1f);
        }

        if (holdAfterWave > 0f) yield return new WaitForSeconds(holdAfterWave);
        cachedPlayer.scriptedMove = false;   // 她仍然被演出凍住，之後照原本流程交還
    }

    private bool _brokeMidStroke;

    /// <summary>★1211 鏡子在她手底下碎掉：手的 IK 很快放掉（手往前落空一點），身體淡回站姿。</summary>
    private IEnumerator HandLosesGlassRoutine(Animator anim)
    {
        float w0 = _touchIK != null ? _touchIK.masterWeight : 0f;
        if (anim != null) anim.CrossFadeInFixedTime("Idle", 0.5f, 0);
        for (float t = 0f; t < 0.18f; t += Time.deltaTime)
        {
            if (_touchIK != null) _touchIK.masterWeight = Mathf.Lerp(w0, 0f, t / 0.18f);
            yield return null;
        }
        if (_touchIK != null) _touchIK.masterWeight = 0f;
    }

    private static bool HasState(Animator a, string state)
    {
        if (a == null || a.runtimeAnimatorController == null || string.IsNullOrEmpty(state)) return false;
        return a.HasState(0, Animator.StringToHash(state))
            || a.HasState(0, Animator.StringToHash(a.GetLayerName(0) + "." + state));
    }

    /// <summary>重生或演出被中止時：劇情走路、動作速度全部還原。</summary>
    private void ReleaseScriptedWalk()
    {
        _scriptedWalk = false;
        if (cachedPlayer == null) return;
        cachedPlayer.scriptedMove = false;
        cachedPlayer.scriptedMoveInput = 0f;
        Animator anim = cachedPlayer.animator != null ? cachedPlayer.animator : cachedPlayer.GetComponentInChildren<Animator>();
        if (anim != null) anim.speed = 1f;
        ReleaseTouch();
    }

    // ★1211 手貼鏡面
    private MirrorTouchIK _touchIK;
    private Transform _touchModel;
    private Vector3 _touchModelLocal;
    private float _touchZ;                 // 模型往鏡頭挪多少（負＝往鏡頭）
    private float _touchGlassX = float.NaN;
    private float _touchDir = 1f;
    private readonly List<KeyValuePair<Collider, Collider>> _ignoredPairs = new List<KeyValuePair<Collider, Collider>>();

    /// <summary>鏡面玻璃正中央（u＝0.5 那條線）在高度 y 的世界 x。</summary>
    private float GlassCenterX(float y)
    {
        if (_planeH <= 0f) return _mirrorBounds.center.x;
        Vector2 b = MirrorUV(0.5f, 0f), t = MirrorUV(0.5f, 1f);
        float k = Mathf.Abs(t.y - b.y) > 1e-4f ? (y - b.y) / (t.y - b.y) : 0.5f;
        return Mathf.LerpUnclamped(b.x, t.x, k);
    }

    private void SetMirrorCollisionIgnored(bool ignore)
    {
        if (!ignore)
        {
            foreach (KeyValuePair<Collider, Collider> kv in _ignoredPairs)
                if (kv.Key != null && kv.Value != null) Physics.IgnoreCollision(kv.Key, kv.Value, false);
            _ignoredPairs.Clear();
            if (cachedPlayer != null) cachedPlayer.scriptedPassThrough.Clear();
            return;
        }
        if (cachedPlayer == null || mirrorWall == null) return;
        foreach (Collider pc in cachedPlayer.GetComponentsInChildren<Collider>())
        {
            if (pc == null || pc.isTrigger) continue;
            foreach (Collider mc in mirrorWall.GetComponentsInChildren<Collider>(true))
            {
                if (mc == null || mc.isTrigger) continue;
                Physics.IgnoreCollision(pc, mc, true);
                cachedPlayer.scriptedPassThrough.Add(mc);   // 她自己的前方障礙偵測（射線）也不要把鏡牆當牆
                _ignoredPairs.Add(new KeyValuePair<Collider, Collider>(pc, mc));
            }
        }
    }

    /// <summary>手貼鏡面相關的狀態全部還原（IK、模型位置、和鏡牆的碰撞）。</summary>
    private void ReleaseTouch()
    {
        if (_touchIK != null) { _touchIK.masterWeight = 0f; Destroy(_touchIK); }
        _touchIK = null;
        if (_touchModel != null) _touchModel.localPosition = _touchModelLocal;
        _touchModel = null;
        _touchZ = 0f;
        _touchGlassX = float.NaN;
        SetMirrorCollisionIgnored(false);
    }

    /// <summary>
    /// 鏡中倒影：複製她的模型（拿掉腳本、碰撞、Animator，姿勢每幀從她身上照抄），x 翻面、染冷色，
    /// 用一台只拍它的攝影機拍成貼圖，再貼到照鏡面透視切好的網格上。
    /// 鏡面在圖上是斜的（往畫面裡轉了 mirrorTiltDeg 度），倒影跟著被壓窄、近的一邊高、遠的一邊矮。
    /// </summary>
    private void BuildReflection()
    {
        Animator src = cachedPlayer.animator != null ? cachedPlayer.animator : cachedPlayer.GetComponentInChildren<Animator>();
        if (src == null || _fxRoot == null || _mirrorSr == null || _mirrorSr.sprite == null) return;
        if (!BuildMirrorHomography()) return;

        Transform root = cachedPlayer.transform;
        Collider col = cachedPlayer.GetComponent<Collider>();
        Bounds bb = col != null ? col.bounds : new Bounds(root.position, new Vector3(1f, 2f, 1f));
        _reflFeetRel = bb.min.y - root.position.y;
        _reflBodyRelX = bb.center.x - root.position.x;
        _reflH = bb.size.y * 1.22f;           // 頭上留空間給舉起來的手
        _reflW = bb.size.y * 1.4f;            // 左右留空間：手往前伸到鏡面時不會被拍攝框切掉

        // 找一個沒人用的圖層給複製品；找不到就把複製品搬到很遠的地方
        _reflLayer = -1;
        for (int l = 31; l >= 8; l--) if (string.IsNullOrEmpty(LayerMask.LayerToName(l))) { _reflLayer = l; break; }
        _reflStageOffset = _reflLayer >= 0 ? Vector3.zero : new Vector3(0f, -400f, 0f);
        int layer = _reflLayer >= 0 ? _reflLayer : 31;

        GameObject pivot = new GameObject("★1211_鏡中倒影_模型");
        pivot.SetActive(false);   // 先關著：複製出來的東西不會 Awake，拿掉多餘元件之後才打開
        pivot.transform.SetParent(_fxRoot.transform, false);
        pivot.transform.localScale = Vector3.one;

        GameObject clone = Instantiate(src.gameObject, pivot.transform, false);
        clone.name = "倒影模型";
        foreach (MonoBehaviour mb in clone.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(mb);
        foreach (Animator a in clone.GetComponentsInChildren<Animator>(true)) DestroyImmediate(a);
        foreach (Collider c in clone.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
        foreach (Rigidbody r in clone.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(r);
        foreach (AudioSource s in clone.GetComponentsInChildren<AudioSource>(true)) DestroyImmediate(s);
        foreach (Light l in clone.GetComponentsInChildren<Light>(true)) DestroyImmediate(l);
        foreach (ParticleSystem p in clone.GetComponentsInChildren<ParticleSystem>(true)) DestroyImmediate(p.gameObject);

        foreach (Renderer r in clone.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                Material m = new Material(mats[i]);
                m.name = mats[i].name + "_倒影";
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", m.GetColor("_BaseColor") * reflectionTint);
                if (m.HasProperty("_Color")) m.SetColor("_Color", m.GetColor("_Color") * reflectionTint);
                _fxObjects.Add(m);
                mats[i] = m;
            }
            r.sharedMaterials = mats;
        }
        foreach (Transform t in pivot.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;

        _reflSrc = src.GetComponentsInChildren<Transform>(true);
        _reflDst = clone.GetComponentsInChildren<Transform>(true);
        if (_reflSrc.Length != _reflDst.Length)
        {
            Debug.LogWarning("🪞【鏡牆】★1211 倒影骨架對不上（" + _reflSrc.Length + " / " + _reflDst.Length + "），不顯示倒影");
            Destroy(pivot);
            _reflSrc = _reflDst = null;
            return;
        }
        _refl = pivot.transform;
        _reflModel = clone.transform;
        _reflZ = root.position.z;

        // 拍倒影的攝影機：正交、只拍那個圖層、背景全透明
        int rtH = 512;
        int rtW = Mathf.Clamp(Mathf.RoundToInt(rtH * _reflW / _reflH), 64, 512);
        _reflRT = new RenderTexture(rtW, rtH, 16, RenderTextureFormat.ARGB32) { name = "★1211_倒影", antiAliasing = 2 };
        _fxObjects.Add(_reflRT);

        GameObject camGo = new GameObject("★1211_倒影攝影機");
        camGo.transform.SetParent(_fxRoot.transform, false);
        _reflCam = camGo.AddComponent<Camera>();
        _reflCam.orthographic = true;
        _reflCam.orthographicSize = _reflH * 0.5f;
        _reflCam.aspect = _reflW / _reflH;
        _reflCam.nearClipPlane = 0.05f;
        _reflCam.farClipPlane = 40f;
        _reflCam.clearFlags = CameraClearFlags.SolidColor;
        _reflCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        _reflCam.cullingMask = 1 << layer;
        _reflCam.targetTexture = _reflRT;
        _reflCam.allowHDR = false;
        _reflCam.depth = -100f;                // 比主攝影機先拍，主畫面用到的就是這一幀的倒影

        // 其他攝影機都不要拍到複製品
        _reflCamMasks.Clear();
        foreach (Camera c in Camera.allCameras)
        {
            if (c == null || c == _reflCam) continue;
            if ((c.cullingMask & (1 << layer)) == 0) continue;
            _reflCamMasks.Add(new KeyValuePair<Camera, int>(c, c.cullingMask));
            c.cullingMask &= ~(1 << layer);
        }

        // 貼在鏡面上的網格
        GameObject meshGo = new GameObject("★1211_鏡中倒影");
        meshGo.transform.SetParent(_fxRoot.transform, false);
        meshGo.transform.position = Vector3.zero;
        meshGo.transform.rotation = Quaternion.identity;
        meshGo.transform.localScale = Vector3.one;
        _reflMesh = new Mesh { name = "★1211_倒影網格" };
        _reflMesh.MarkDynamic();
        _fxObjects.Add(_reflMesh);
        int vc = (ReflNX + 1) * (ReflNY + 1);
        _reflVerts = new Vector3[vc];
        _reflCols = new Color[vc];
        Vector2[] uv = new Vector2[vc];
        int[] tri = new int[ReflNX * ReflNY * 6];
        for (int j = 0, k = 0; j <= ReflNY; j++)
            for (int i = 0; i <= ReflNX; i++, k++) uv[k] = new Vector2(i / (float)ReflNX, j / (float)ReflNY);
        for (int j = 0, k = 0; j < ReflNY; j++)
            for (int i = 0; i < ReflNX; i++)
            {
                int v0 = j * (ReflNX + 1) + i, v1 = v0 + 1, v2 = v0 + ReflNX + 1, v3 = v2 + 1;
                tri[k++] = v0; tri[k++] = v2; tri[k++] = v1;
                tri[k++] = v1; tri[k++] = v2; tri[k++] = v3;
            }
        _reflMesh.vertices = _reflVerts;
        _reflMesh.uv = uv;
        _reflMesh.colors = _reflCols;
        _reflMesh.triangles = tri;
        meshGo.AddComponent<MeshFilter>().sharedMesh = _reflMesh;
        _reflMr = meshGo.AddComponent<MeshRenderer>();
        _reflMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _reflMr.receiveShadows = false;
        Material baseMat = GetFxMat();
        _reflMat = baseMat != null ? new Material(baseMat) : null;
        if (_reflMat != null)
        {
            _reflMat.name = "★1211_倒影";
            _reflMat.mainTexture = _reflRT;
            _fxObjects.Add(_reflMat);
            _reflMr.sharedMaterial = _reflMat;
        }
        // Sprites/Default 用在非精靈的 Renderer 上：把精靈才有的顏色、翻面參數補成預設值
        MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        mpb.SetColor("_RendererColor", Color.white);
        mpb.SetVector("_Flip", Vector4.one);
        _reflMr.SetPropertyBlock(mpb);
        _reflMr.sortingLayerID = _fxLayerId;
        _reflMr.sortingOrder = OrderReflection;

        Debug.Log($"🪞【鏡牆】★1211 鏡中倒影：鏡面轉角 {mirrorTiltDeg:F0}°，鏡面攤平後 {_planeW:F2}×{_planeH:F2}m，拍攝框 {_reflW:F2}×{_reflH:F2}m，圖層 {layer}");

        pivot.SetActive(true);
        SyncReflection();
    }

    /// <summary>從鏡面圖上的四個玻璃角算出「鏡面單位正方形 → 世界座標」的投影變換，以及鏡面攤平後的寬高。</summary>
    private bool BuildMirrorHomography()
    {
        Vector3 p0 = GlassCornerWorld(glassBL), p1 = GlassCornerWorld(glassBR), p2 = GlassCornerWorld(glassTR), p3 = GlassCornerWorld(glassTL);
        float dx1 = p1.x - p2.x, dx2 = p3.x - p2.x, dx3 = p0.x - p1.x + p2.x - p3.x;
        float dy1 = p1.y - p2.y, dy2 = p3.y - p2.y, dy3 = p0.y - p1.y + p2.y - p3.y;
        float den = dx1 * dy2 - dy1 * dx2;
        if (Mathf.Abs(den) < 1e-6f) { Debug.LogWarning("🪞【鏡牆】★1211 鏡面四個角算不出透視，不顯示倒影"); return false; }
        _hG = (dx3 * dy2 - dy3 * dx2) / den;
        _hH = (dx1 * dy3 - dy1 * dx3) / den;
        _hA = p1.x - p0.x + _hG * p1.x; _hB = p3.x - p0.x + _hH * p3.x; _hC = p0.x;
        _hD = p1.y - p0.y + _hG * p1.y; _hE = p3.y - p0.y + _hH * p3.y; _hF = p0.y;
        _planeH = Vector2.Distance(MirrorUV(0.5f, 1f), MirrorUV(0.5f, 0f));
        // 畫面上看到的寬度＝實際寬度 × cos(轉角)，攤平回去
        _planeW = Vector2.Distance(MirrorUV(1f, 0.5f), MirrorUV(0f, 0.5f)) / Mathf.Max(0.15f, Mathf.Cos(mirrorTiltDeg * Mathf.Deg2Rad));
        return _planeH > 0.01f && _planeW > 0.01f;
    }

    private Vector3 GlassCornerWorld(Vector2 uvTopLeft)
    {
        Sprite sp = _mirrorSr.sprite;
        Rect r = sp.rect;
        float px = uvTopLeft.x * r.width, py = (1f - uvTopLeft.y) * r.height;
        Vector2 local = new Vector2((px - sp.pivot.x) / sp.pixelsPerUnit, (py - sp.pivot.y) / sp.pixelsPerUnit);
        if (_mirrorSr.flipX) local.x = -local.x;
        if (_mirrorSr.flipY) local.y = -local.y;
        return _mirrorSr.transform.TransformPoint(local);
    }

    /// <summary>鏡面座標 (u,v)（0~1，左下是 0,0）→ 世界座標 xy。</summary>
    private Vector2 MirrorUV(float u, float v)
    {
        float w = _hG * u + _hH * v + 1f;
        if (Mathf.Abs(w) < 1e-5f) w = 1e-5f;
        return new Vector2((_hA * u + _hB * v + _hC) / w, (_hD * u + _hE * v + _hF) / w);
    }

    private void SetReflAlpha(float a)
    {
        _reflAlpha = a;
        if (_reflMat != null) _reflMat.color = new Color(1f, 1f, 1f, a);
    }

    private void ReleaseReflectionCamera()
    {
        foreach (KeyValuePair<Camera, int> kv in _reflCamMasks)
            if (kv.Key != null) kv.Key.cullingMask = kv.Value;
        _reflCamMasks.Clear();
        if (_reflCam != null) { _reflCam.targetTexture = null; Destroy(_reflCam.gameObject); }
        _reflCam = null;
        _reflRT = null;      // 在 _fxObjects 裡，跟著一起刪
        _reflMesh = null;
        _reflMr = null;
        _reflMat = null;
        _reflModel = null;
    }

    private void LateUpdate()
    {
        // ★1211 模型往鏡頭挪（世界 z），她轉身時也一樣
        if (_touchModel != null && cachedPlayer != null)
        {
            Vector3 w = cachedPlayer.transform.TransformPoint(_touchModelLocal);
            w.z += _touchZ;
            _touchModel.position = w;
        }
        if (_refl != null) SyncReflection();
    }

    /// <summary>每幀：複製品照抄她這一幀的姿勢，攝影機對準它；鏡面上的網格照她在鏡面的位置重新投影。</summary>
    private void SyncReflection()
    {
        if (_refl == null || _reflModel == null || cachedPlayer == null || _reflSrc == null || _reflSrc[0] == null) return;
        Transform root = cachedPlayer.transform;
        Vector3 stage = root.position + _reflStageOffset;
        _refl.position = new Vector3(stage.x, stage.y, root.position.z);

        // ★1211 倒影轉身面對她：她背對鏡頭走向鏡子，倒影就正面朝鏡頭、朝她走過來，伸出的手指向她。
        //   （實測過：鏡子是 2D 畫的，照物理對 44° 的鏡面鏡射，倒影的手會指向鏡頭、身體剛好被她自己擋住，看起來像沒有倒影；
        //    單純左右翻則是兩個背影。所以用「繞垂直軸轉半圈」：正面朝外、手伸向她，兩隻手在鏡面中線碰在一起。）
        Quaternion q = Quaternion.Euler(0f, 180f, 0f);
        _refl.rotation = Quaternion.identity;
        Transform model = _reflSrc[0];
        _reflModel.localPosition = q * (model.position - root.position);
        _reflModel.localRotation = q * model.rotation;
        _reflModel.localScale = model.lossyScale;

        for (int i = 1; i < _reflSrc.Length; i++)
        {
            Transform s = _reflSrc[i], d = _reflDst[i];
            if (s == null || d == null) continue;
            d.localPosition = s.localPosition;
            d.localRotation = s.localRotation;
            d.localScale = s.localScale;
        }

        if (_reflCam == null || _reflMesh == null) return;
        // 拍攝框：左右以倒影的骨盆為準，下緣在腳底下一點點
        float margin = _reflH * 0.04f;
        float feetY = stage.y + _reflFeetRel;
        Transform cHip = CloneBone(HumanBodyBones.Hips);
        float camX = cHip != null ? cHip.position.x : stage.x - _reflBodyRelX;
        _reflCam.transform.position = new Vector3(camX, feetY - margin + _reflH * 0.5f, root.position.z - 15f);
        _reflCam.transform.rotation = Quaternion.identity;

        // ★1211 倒影的位置：跟她對稱於鏡面中線（她往鏡子走，倒影也往中線走過來）。
        //   錨點平常用骨盆（走路時手會擺，用手當錨點倒影會跟著晃），手貼上鏡子時換成右手：兩隻手剛好在鏡面中線碰在一起。
        float realFeetY = root.position.y + _reflFeetRel;
        float u0, footV;
        AnchorFor(HumanBodyBones.Hips, camX, feetY, realFeetY, out float uHip, out float vHip);
        float wHand = _touchIK != null ? _touchIK.AppliedWeight : 0f;
        if (wHand > 0.001f && AnchorFor(HumanBodyBones.RightHand, camX, feetY, realFeetY, out float uHand, out float vHand))
        {
            u0 = Mathf.Lerp(uHip, uHand, wHand);
            footV = Mathf.Lerp(vHip, vHand, wHand);
        }
        else { u0 = uHip; footV = vHip; }
        float z = _mirrorSr.transform.position.z - 0.03f;

        for (int j = 0, k = 0; j <= ReflNY; j++)
        {
            float t = j / (float)ReflNY;
            float v = footV + (t * _reflH - margin) / _planeH;
            for (int i = 0; i <= ReflNX; i++, k++)
            {
                float sx = i / (float)ReflNX;
                float u = u0 + (sx - 0.5f) * _reflW / _planeW;
                Vector2 p = MirrorUV(u, v);
                _reflVerts[k] = new Vector3(p.x, p.y, z);
                // 碰到鏡框就淡掉（不會畫到框外），越往上越淡一點點，像玻璃深處
                float edge = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.07f, u))
                           * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, 0.93f, u))
                           * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, 0.95f, v))
                           * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.025f, v));
                _reflCols[k] = new Color(1f, 1f, 1f, edge * Mathf.Lerp(1f, 0.82f, t));
            }
        }
        _reflMesh.vertices = _reflVerts;
        _reflMesh.colors = _reflCols;
        _reflMesh.RecalculateBounds();
    }

    /// <summary>
    /// 倒影要把她身上的某根骨頭擺在「那根骨頭對鏡面中線的對稱點」上：算出這時倒影的 u0（拍攝框中心的鏡面 u）和腳底的鏡面 v。
    /// </summary>
    private bool AnchorFor(HumanBodyBones bone, float camX, float stageFeetY, float realFeetY, out float u0, out float footV)
    {
        u0 = 0.5f; footV = 0.02f;
        Animator a = cachedPlayer.animator != null ? cachedPlayer.animator : cachedPlayer.GetComponentInChildren<Animator>();
        Transform bt = a != null && a.isHuman ? a.GetBoneTransform(bone) : null;
        Transform ct = CloneBone(bone);
        if (bt == null || ct == null) return false;
        Vector3 P = bt.position;
        float cx = GlassCenterX(P.y);
        Vector2 target = new Vector2(2f * cx - P.x, P.y);        // 對稱點
        if (!InverseMirrorUV(target, out float uT, out float vT)) return false;
        // 倒影上同一根骨頭在拍攝框裡的位置
        float xr = ct.position.x - camX;
        float yf = ct.position.y - stageFeetY;
        u0 = uT - xr / _planeW;
        footV = vT - yf / _planeH;
        return true;
    }

    /// <summary>倒影複製品上對應的骨頭。</summary>
    private Transform CloneBone(HumanBodyBones bone)
    {
        if (_reflSrc == null || _reflDst == null || cachedPlayer == null) return null;
        Animator a = cachedPlayer.animator != null ? cachedPlayer.animator : cachedPlayer.GetComponentInChildren<Animator>();
        Transform bt = a != null && a.isHuman ? a.GetBoneTransform(bone) : null;
        if (bt == null) return null;
        int i = System.Array.IndexOf(_reflSrc, bt);
        return i >= 0 && i < _reflDst.Length ? _reflDst[i] : null;
    }

    /// <summary>世界座標 xy → 鏡面座標 (u,v)（投影變換反過來解）。</summary>
    private bool InverseMirrorUV(Vector2 p, out float u, out float v)
    {
        float a11 = _hA - _hG * p.x, a12 = _hB - _hH * p.x, b1 = p.x - _hC;
        float a21 = _hD - _hG * p.y, a22 = _hE - _hH * p.y, b2 = p.y - _hF;
        float det = a11 * a22 - a12 * a21;
        if (Mathf.Abs(det) < 1e-7f) { u = v = 0f; return false; }
        u = (b1 * a22 - a12 * b2) / det;
        v = (a11 * b2 - b1 * a21) / det;
        return true;
    }

    private IEnumerator ForeshadowRoutine()
    {
        if (!foreshadowShadow || _fxRoot == null || _mirrorMask == null || _spSmoke == null) yield break;

        // 最後一顆的大白光會蓋住鏡面：等它退到夠淡才開始（先等它爆亮完，才不會一開始就誤判成「已經很淡」）
        yield return new WaitForSeconds(flashFadeInDuration + 0.1f);
        float waited = 0f;
        while (flashImage != null && flashImage.color.a > foreshadowStartFlashAlpha && waited < whiteFlashDuration + 0.5f)
        {
            waited += Time.deltaTime;
            yield return null;
        }

        // 所有鏡中光點一起暗到 30%
        _dotMulTarget = 0.3f;
        yield return new WaitForSeconds(0.2f);

        // 黑影：約鏡面寬 70% × 高 55%，稍微偏上
        _shadowBaseScale = new Vector3(_mirrorBounds.size.x * 0.7f, _mirrorBounds.size.y * 0.55f, 1f);
        // ★1211 黑影擺在倒影前面（離鏡頭近一點）：黑影掠過的是鏡中的她
        _shadowBasePos = new Vector3(_mirrorBounds.center.x, _mirrorBounds.center.y + _mirrorBounds.size.y * 0.08f, _fxCenter.z - 1.2f);
        _shadowSr = MakeFxSprite("預告黑影", _spSmoke, OrderShadow, true, new Color(0.03f, 0.02f, 0.05f, 0f), _shadowBasePos, _shadowBaseScale);

        yield return ShadowFlickerRoutine(0.75f, 0.06f, 0.12f, 0.10f);
        yield return new WaitForSeconds(0.25f);
        yield return ShadowFlickerRoutine(0.85f, 0.06f, 0.20f, 0.18f);

        // 光點回亮一下，接著照舊進碎裂
        _dotMulTarget = 1f;
        yield return new WaitForSeconds(0.25f);
    }

    private void SetShadow(float alpha, float scaleMul)
    {
        if (_shadowSr == null) return;
        _shadowSr.color = new Color(0.03f, 0.02f, 0.05f, alpha);
        _shadowSr.transform.localScale = _shadowBaseScale * scaleMul;
    }

    private IEnumerator ShadowFlickerRoutine(float peak, float tIn, float hold, float tOut)
    {
        if (_shadowSr == null) yield break;

        // 每閃一次，位置左右偏一點，看起來像兩次不同的東西掠過
        _shadowSr.transform.position = _shadowBasePos + new Vector3(Random.Range(-0.12f, 0.12f) * _mirrorBounds.size.x, 0f, 0f);

        float t = 0f;
        while (t < tIn)
        {
            if (_shadowSr == null) yield break;
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / tIn);
            SetShadow(peak * k, Mathf.Lerp(0.9f, 1f, k));
            yield return null;
        }

        t = 0f;
        while (t < hold)
        {
            if (_shadowSr == null) yield break;
            t += Time.deltaTime;
            SetShadow(peak, 1f + 0.03f * Mathf.Sin(t * 40f));
            yield return null;
        }

        t = 0f;
        while (t < tOut)
        {
            if (_shadowSr == null) yield break;
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / tOut);
            SetShadow(peak * (1f - k), 1f + 0.04f * k);
            yield return null;
        }
        SetShadow(0f, 1f);
    }

    private Vector3 GetMirrorWallCenter()
    {
        if (mirrorWall == null) return transform.position;

        Collider col = mirrorWall.GetComponent<Collider>();
        if (col != null) return col.bounds.center;

        SpriteRenderer sr = mirrorWall.GetComponent<SpriteRenderer>();
        if (sr != null) return sr.bounds.center;

        return mirrorWall.transform.position;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.5f);
        Collider col = GetComponent<Collider>();
        if (col != null)
        {
            Gizmos.DrawWireCube(col.bounds.center, col.bounds.size);
        }

        if (mirrorWall != null)
        {
            Gizmos.color = Color.yellow;
            Vector3 center = GetMirrorWallCenter();
            Gizmos.DrawWireSphere(center, 0.5f);
            Gizmos.DrawLine(transform.position, center);
        }
    }
}
