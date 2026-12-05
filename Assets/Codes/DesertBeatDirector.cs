using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// ★0905 荒原四拍導演（依《我你他_荒原研究_遊戲性與故事性_0905》第四、五節）。
///
/// 進到有 WindGustSystem 的場景（＝荒原）自動生成，**不動場景檔**；只把場景裡已經存在的東西依 x 座標排成四拍：
///   拍一  0～45    掩體全部改真、會攻擊的鳥全部拿掉（背景鳥群 ScatteredFlock 照飛）
///   拍二  45～135  真假掩體照舊（★0909：風堆掩體已關掉，見 enableDriftShelters 的說明）；
///                  鳥減半、前搖拉到 1.5 秒；第一隻鳥示範俯衝——衝手套旁的地面、不打她
///   拍三  135～225 沒有掩體（現況）；開場一道巨鳥影子掠地（GiantShadowPass）；鳥前搖三隻一組錯開
///   拍四  225～    風永久停（WindStopZone）、鳥不再出現；散落物與門框（DesertRelics）
///
/// 整包關掉：DesertBeatDirector.Enabled = false，或直接刪這個檔（其餘新腳本都由它啟動）。
/// 想調參：把 DesertBeatDirector 手動掛到場景任一物件上改 Inspector 值，自動生成就會讓位。
/// 每次套用都會在 Console 印一行摘要「[DesertBeatDirector] …」，跟場景檔對不上時先看那一行。
/// </summary>
[DisallowMultipleComponent]
public class DesertBeatDirector : MonoBehaviour
{
    /// <summary>總開關（程式碼層級）。</summary>
    public static bool Enabled = true;

    public static DesertBeatDirector Instance { get; private set; }

    [Header("四拍邊界（世界 x）")]
    public float beat1End = 45f;
    public float beat2End = 135f;
    public float beat3End = 225f;

    [Header("拍一：掩體全真、鳥清空")]
    public bool beat1AllTrueShelters = true;
    public bool beat1RemoveBirds = true;

    [Header("拍二：風堆掩體（在這些 x 附近找掩體掛 DynamicFadeShelter）")]
    [Tooltip("★0909 關掉：循環消失的掩體跟關卡其他規則打架，詳見下面的說明。\n想開回來的話，先修好 DynamicFadeShelter 的 alpha 0.2 保護斷點（看得到柱子卻躲不到）")]
    // ★0909 關掉。原因（三座在 x≈70.8／98.2／114.3，本來就是真掩體，被這個功能改成會循環消失）：
    //   1. 消失跟玩家無關：假掩體是「玩家躲進去＋正在吹風」才垮，是玩家自己選擇的後果，看得懂；
    //      風堆掩體是自己的 12 秒碼表在跑，玩家在不在都一樣消失，學不到規則只能背時間。
    //   2. 跟關卡的信號語言矛盾：風要來有 1 秒沙塵線前兆（教玩家看信號），掩體消失卻沒有前兆；
    //      而且 DynamicFadeShelter 在 alpha 0.2 就切掉保護，柱子還看得見卻躲不到。
    //   3. 會長回來，把「掩體垮了」的重量洗掉：假掩體垮掉不可逆（hasCollapsed 擋死），
    //      那個不可逆才是它有分量的原因。同一個視覺事件在同一關有兩種相反意義，玩家沒辦法解讀。
    //   4. 真／假／風堆三種外觀一樣，超過玩家能分辨的上限，只剩純試錯。
    //   5. 第一次進關卡時兩個碼表的相位是隨機的（看元件哪一幀初始化），
    //      運氣壞的話那座掩體每次風來都剛好不在，等於白放。
    //
    //   ※ 補充一件重要的事：0904 定案寫的是「三座掩體掛 DynamicFadeShelter 變風堆掩體（對齊 6 秒風週期）」。
    //     「對齊」從來沒有被實作出來——DynamicFadeShelter 對 WindGustSystem 一次引用都沒有，
    //     實際只是把 driftActiveSeconds 設成 6（數字上等於一輪風 2.5+3.5），但兩個計時器各跑各的。
    //     週期長度一樣不等於相位對齊。所以上面 1、2、5 點其實是「沒對齊」造成的，不是這個設計本身爛。
    //     要重做的話，正確做法是讓 DynamicFadeShelter 跟著 WindGustSystem.CurrentState 走，不要自己算時間。
    //     但即使對齊了，它還是會「玩家沒碰它也自己消失」而且「會長回來」，
    //     跟本關卡定下的掩體規則（外觀一樣→躲進去被風吹才知道真假→假的垮了永遠不回來）衝突，
    //     所以 0909 決定維持關閉。要改回來請先跟企劃確認規則要幾條。
    //
    //   下面的參數全部留著，改回 true 就會恢復原本行為。
    public bool enableDriftShelters = false;
    public float[] driftShelterXs = new float[] { 70.8f, 98.1f, 114.3f };
    public float driftShelterSearchRadius = 2.5f;
    [Tooltip("亮著（可躲）秒數。6＝正好一輪風（吹 2.5＋停 3.5）；整個週期 12 秒＝每隔一陣風消失一次：「下一陣風可能就帶走它」")]
    public float driftActiveSeconds = 6f;
    public float driftFadeOutSeconds = 1.5f;
    public float driftInactiveSeconds = 3f;
    public float driftFadeInSeconds = 1.5f;

    [Header("拍二：鳥減半、前搖 1.5、第一隻示範俯衝")]
    public bool beat2ThinBirds = true;
    public float beat2WarningSeconds = 1.5f;
    public bool enableDemoDive = true;
    [Tooltip("示範俯衝的落點＝第一座假掩體的背風面（手套旁）。找不到假掩體就用這個 x")]
    public float demoDiveFallbackX = 62.5f;
    [Tooltip("落點相對假掩體中心的偏移（負＝左邊＝背風面）")]
    public float demoDiveOffsetFromShelter = -1.0f;
    public float demoDiveDetectionRange = 12f;

    [Header("拍三：前搖錯開（三隻一組 1.0／1.3／1.6）")]
    public bool beat3StaggerWarnings = true;
    [Tooltip("★0916 1.2 → 1.0：沒掩體時玩家一路跑，前搖越長她跑越遠，鳥就插在她身後；縮短一點讓鳥打得到，紅線仍亮 1 秒以上")]
    public float beat3WarningBase = 1.0f;
    public float beat3WarningStep = 0.3f;

    [Header("拍三開場鳥影、拍四風停、散落物、表現")]
    public bool enableGiantShadow = true;
    public float giantShadowX = 137f;
    public bool enableWindStop = true;
    public bool enableRelics = true;
    public bool enableTelegraphHum = true;
    public bool enableBraceFrost = true;

    [Header("★1031 荒原要玩久一點（10/29 老師：鳥群攻擊太快，加長荒原遊玩時間）")]
    [Tooltip("荒原裡她走路的速度倍率（1＝原本）。0.9＝慢一成：風裡腳步沉。岩柱還跳得過（跳躍水平距離少一成）")]
    [Range(0.6f, 1f)] public float desertWalkSpeedMultiplier = 0.9f;
    [Tooltip("打開＝改風的節奏：吹 Wind Blow Seconds 秒、停 Wind Pause Seconds 秒（原本吹 2.5、停 3.5）。風吹時鳥不放行、她要躲或撐，停的時候才走得動，所以吹得久＝整段變長")]
    public bool lengthenWind = true;
    public float windBlowSeconds = 3.0f;
    // ★1125 風的頻率 ×0.8：週期 6 秒→7.5 秒（吹 3 不變、停 3→4.5）；前兆 2 秒包含在停風裡（停 4.5 ≥ 前兆 2 + 0.5）
    public float windPauseSeconds = 5f;   // 2026-12-06 停 4.5→5：前 3 秒平靜＋後 2 秒前兆（telegraphSeconds）
    private bool _walkSpeedApplied = false;

    [Header("★1006 鳥攻擊排程（Request Queue：偵測 → 排隊 → 放行）")]
    [Tooltip("攻擊類型循環：C＝定點（鎖她發現當下的位置）、P＝預判（鎖她前方）。照字串順序一直循環，固定可學習、沒有亂數。\n" +
             "預設 CPCPPCCPCPPC：沒有連續超過 2 個同類型。想純交替就填 CP")]
    public string attackPattern = "CPCPPCCPCPPC";
    [Tooltip("兩次放行之間至少間隔幾秒（全場鳥共用一條時間軸）。越大越不會同時衝")]
    public float slotIntervalSeconds = 0.2f;
    [Tooltip("每幾次放行算一輪，輪與輪之間有一段空檔")]
    [Range(2, 8)] public int attacksPerRound = 4;
    [Tooltip("每輪結束後的短暫空檔 (秒)，玩家可以趁這時候前進／停頓")]
    public float restAfterRoundSeconds = 0.4f;
    [Tooltip("★1018 一波放行幾次攻擊。放完這一波，要等場上的鳥全部攻擊完、再安靜下面那麼多秒，才放下一波（增援和回頭再攻的鳥也遵守）。0＝關閉，回到舊節奏")]
    [Range(0, 8)] public int waveSize = 3;
    [Tooltip("★1018 一波結束後的安靜秒數（玩家躲掉之後的喘息，可以往前走）")]
    public float waveQuietSeconds = 1.2f;
    [Tooltip("★1018 失手（沒打到她）還在鏡頭內的鳥，回頭再攻的機率。0＝不回頭")]
    [Range(0f, 1f)] public float birdRetryChance = 0.3f;
    [Tooltip("★1018 同一隻鳥最多回頭再攻幾次")]
    [Range(0, 4)] public int birdRetryMax = 1;
    [Tooltip("★1018 每次攻擊下降／對準速度的隨機幅度（0.1＝±10%）。前搖先固定，玩家才學得會「看到動作後多久落下」")]
    [Range(0f, 0.5f)] public float birdAttackSpeedJitter = 0.1f;
    [Tooltip("★1018 每次攻擊前搖秒數的隨機幅度。0＝固定")]
    [Range(0f, 0.6f)] public float birdWarningJitter = 0f;
    [Tooltip("同時「前搖＋俯衝中」的鳥最多幾隻。1＝一次只有一隻；3＝最多三隻，仍不會整群一起衝")]
    [Range(1, 10)] public int maxSimultaneousAttacks = 6;
    [Tooltip("★1008 佇列很長時，同時攻擊上限會自動增加，但最多到這個數字")]
    [Range(1, 12)] public int maxSimultaneousHard = 10;
    [Tooltip("★1008 佇列每多這麼多張需求，同時攻擊上限就 +1（鳥多時自動多放幾隻，鳥少時維持基本值）。0＝不自動增加")]
    public int queuePressureStep = 5;
    [Tooltip("同一區（以玩家為中心分 左／中／右）連續放行超過這個次數，就優先挑別區的鳥")]
    [Range(1, 5)] public int maxSameZoneInRow = 2;
    [Tooltip("中區半寬 (公尺)：鳥離玩家水平距離在 ± 這個值以內算中區，其餘分左右")]
    public float zoneHalfWidth = 5f;
    [Tooltip("需求保留範圍＝該鳥偵測範圍 × 這個倍率。被風／鳥影擋住時需求會一直保留，玩家跑出這個範圍才取消")]
    public float requestKeepRangeMultiplier = 1.5f;
    [Tooltip("★1007 優先分數：鳥在玩家「身後」時加的罰分 (公尺)。越大，前方的鳥越優先於身後的鳥")]
    public float behindPenaltyMeters = 8f;
    [Tooltip("★1007 優先分數：每等待 1 秒扣多少公尺的分，避免排很久的鳥餓死。0＝純粹看距離")]
    public float agingMetersPerSecond = 2f;
    [Tooltip("★1109b 放行視窗（前）：只有在她右前方這麼多公尺（世界 x）以內的鳥才會被放行；更遠的鳥留在佇列盤旋，等她走近才輪到。0＝不限制")]
    public float releaseAheadMeters = 10f;
    [Tooltip("★1109b 放行視窗（後）：只有在她左後方這麼多公尺（世界 x）以內的鳥才會被放行；更遠的鳥留在佇列盤旋，等她走近才輪到。0＝不限制")]
    public float releaseBehindMeters = 10f;

    [Header("★1029 綠洲收尾：到綠洲前把排隊的鳥放完")]
    [Tooltip("★1029 勾選＝玩家走近場景裡名叫「oasis」的物件時，加快放行並把排隊中的鳥放完，不讓她到了綠洲還有鳥在排隊。找不到 oasis 就等於關閉")]
    public bool enableOasisFinale = true;
    [Tooltip("★1029 離綠洲多近 (公尺) 開始收尾：改用下面較大的一波／同時上限／較短的波次空檔")]
    public float finaleStartDistance = 35f;
    [Tooltip("★1029 收尾期間，一波結束後的安靜秒數（原本是 waveQuietSeconds）")]
    public float finaleWaveQuietSeconds = 0.8f;
    [Tooltip("★1029 收尾期間，一波放行幾次攻擊")]
    [Range(0, 12)] public int finaleWaveSize = 6;
    [Tooltip("★1029 收尾期間，同時「前搖＋俯衝中」的鳥最多幾隻")]
    [Range(1, 12)] public int finaleMaxSimultaneous = 6;
    [Tooltip("★1029 離綠洲這麼近 (公尺) 時，還排隊的鳥全部直接放（每幀一隻，不受間隔／上限／波次限制，也不因太遠取消）")]
    public float finaleFlushDistance = 6f;

    [Header("★1101 拍一不放背景鳥（52 章 D2：拍一沒有攻擊的鳥，但背景鳥群一開場就滿天飛，鳥的到來沒有意義）")]
    [Tooltip("勾選＝她還在拍一（x＜beat1End）時，裝飾用的背景鳥群（ScatteredFlock）不顯示，過了 beat1End 才從上方飛進來，跟會攻擊的鳥一起出現。關掉＝照原本一開場就飛")]
    public bool flockQuietInBeat1 = true;

    [Tooltip("★1008 開局時若存檔裡的排程數值是舊版本，就自動換成程式裡最新的建議值（Inspector 存的舊值會蓋掉程式預設，這是上次放行名額一直不夠的原因）。勾選＝完全照你 Inspector 的數字，不再自動換")]
    public bool keepMyInspectorValues = false;
    [HideInInspector] public int tuningVersion = 0;
    private const int CurrentTuningVersion = 6;   // ★1031 v6：10/29 老師「鳥群攻擊太快、荒原要玩久一點」

    [Header("★1006 Debug（預設關閉；事件才印 log，沒有每幀 log）")]
    [Tooltip("開啟後印 [BIRD DETECT]／[QUEUED]／[BLOCKED-WIND]／[BLOCKED-SHADOW]／[SLOT]／[LOCK]／[WARNING]／[DIVE]／[HIT]／[RETREAT]／[CANCEL]／[REMOVED]，" +
             "並在每次重生與離開場景時印 [BIRD STATS]（偵測→排隊→放行→俯衝→命中 各階段轉換率）")]
    public bool enableBirdAttackDebug = false;

    [Header("★1005 全部鳥統一套用（場景裡每隻鳥各自存了舊值，改這裡一次生效）")]
    [Tooltip("偵測範圍 (公尺)。玩家進入這個水平距離，鳥就建立攻擊需求。場景原本存 10。0＝不覆蓋，沿用每隻鳥自己的值")]
    public float birdDetectionRange = 14f;
    [Tooltip("預判時間上限 (秒)。預判時間＝前搖＋俯衝飛行時間，場景存的 1.2 秒比實際到達時間短太多。0＝不覆蓋")]
    public float birdMaxPredictionTime = 3f;
    [Tooltip("預判落點離玩家最遠幾公尺。場景存的 7 偏小。0＝不覆蓋")]
    public float birdPredictionDistanceLimit = 14f;
    [Tooltip("（只影響示範俯衝等不走排程器的鳥）排隊太久就放棄的秒數")]
    public float birdMaxQueueWaitSeconds = 8f;
    [Tooltip("★1009 被鳥俯衝命中一次就重生（0904 定案「鳥維持殺死」）。關閉＝改成只被逼退（1001 的實驗做法）。石化硬撐、護盾、無敵、演出鎖定、示範俯衝（harmless）的既有豁免不受影響")]
    public bool birdHitRespawnsPlayer = true;
    [Tooltip("★1013 重生後，存檔點之前（玩家已經過了）還沒攻擊過的鳥是否還會從身後攻擊。取消＝只盤旋不攻擊（預設）。攻擊過的鳥一律永久消失、不刷新")]
    public bool birdsBehindCheckpointCanAttack = false;
    [Tooltip("★1205 起風前兆（沙塵線，預設 2 秒）最後幾秒鳥還不放行。0＝前兆期間鳥照常放行，只有真的吹風那段才擋（預設，掩體區能攻擊的時間從每週期 2.5 秒變 4.5 秒）；填 2（或前兆秒數）＝整段前兆都擋，回到舊行為。已經在俯衝的鳥不受影響")]
    [Range(0f, 4f)] public float birdBlockedSecondsBeforeWind = 0f;
    [Tooltip("★1012 最後一座掩體之後的鳥，不受風起風停限制（風吹時也會放行攻擊）。掩體區是「躲風＋躲鳥」，掩體之後只剩「躲鳥」。取消勾選＝全場都受風限制")]
    public bool birdsIgnoreWindAfterLastShelter = true;
    [Tooltip("★1012 不受風限制的起點 = 最後一座掩體的 x + 這個數字（公尺）。想讓更早的鳥也不受限制就填負數")]
    public float windFreeMargin = 0f;

    [Header("★1010 預判準度（微調）")]
    [Tooltip("預判攻擊中，打「剛好攔截點」的比例 (0～1)。0.7＝七成很準、三成隨便。想更難調高，想更好躲調低")]
    [Range(0f, 1f)] public float predictionPreciseChance = 0.7f;
    [Tooltip("「很準」的攻擊相對攔截點再多（正）或少（負）幾公尺，沿玩家前進方向。0＝剛好；+1＝比剛好再前面 1 公尺")]
    public float predictionPreciseOffset = 0f;
    [Tooltip("「寬鬆」攻擊的偏移範圍下限 (公尺)，負＝落在她身後")]
    public float predictionLooseMin = -5f;
    [Tooltip("「寬鬆」攻擊的偏移範圍上限 (公尺)，正＝落在她前面")]
    public float predictionLooseMax = 5f;
    [Tooltip("俯衝命中玩家的距離 (公尺)，原本固定 1.1。稍微加大＝「剛好又稍微多一點打到」；不建議超過 2")]
    public float birdHitRadius = 1.4f;
    [Tooltip("★1109 開＝鳥尖要碰到她的身體外框才算命中（鳥背後那一側不再提早被打到）；關＝舊的圓形 birdHitRadius")]
    public bool birdBodyHitTest = true;
    [Tooltip("★1109 身體外框半寬（公尺），中心取她模型外框中心")]
    public float birdBodyHalfWidth = 0.9f;
    [Tooltip("★1109 身體外框半高（公尺）")]
    public float birdBodyHalfHeight = 1.4f;
    [Tooltip("★1109 外框外多給的容許距離（公尺）")]
    public float birdBodyHitMargin = 0.25f;

    [Header("★1015 垂直慢速墜落（開局統一覆蓋每隻鳥）")]
    [Tooltip("下降階段垂直速度 (公尺/秒)。0＝不覆蓋。3＝慢速彈幕，想更慢 2.5、更快 4")]
    public float birdDescentSpeed = 7f;
    [Tooltip("下降前水平對準的最高速度 (公尺/秒)。0＝不覆蓋。不建議超過 10")]
    public float birdAlignSpeed = 14f;
    [Tooltip("是否顯示既有的紅色攻擊輔助線。先暫時打開方便測試；之後角度提示穩定後可關掉。")]
    public bool birdShowTelegraph = true;

    [Header("★1010 1008 會議：鳥群（02 #39；會議 荒原 a.II、a.III）")]
    [Tooltip("取消紅色攻擊線（02 #39 定案），改用鳥的姿勢預告。勾著時上面的 Bird Show Telegraph 不管怎麼設都不顯示；取消勾選＝照 Bird Show Telegraph")]
    public bool cancelRedLine = true;
    [Tooltip("用鳥的姿勢預告攻擊：前搖時先往上一提、身體張大、頭對準落點，下墜前抖一下（IndividualBirdEnemy.poseCue）")]
    public bool birdPoseCue = true;
    [Tooltip("★1109c 鳥偵測到玩家後眼睛亮起發光紅眼（IndividualBirdEnemy.hostileEyes / BirdHostileEyes）")]
    public bool birdHostileEyes = true;
    [Tooltip("逼她往回走（會議 a.II「不得不往回走的感覺要加強」）：攻擊只落在她前方或她身上、不落在身後。\n往前走會撞上，往回走才安全（IndividualBirdEnemy.pushBackMode）")]
    public bool birdPushBack = true;
    [Tooltip("她停著時，這個比例的攻擊落在她前方一兩步擋路（其餘打她）")]
    [Range(0f, 1f)] public float pushBackAheadChance = 0.5f;
    [Tooltip("擋路的落點離她多遠（公尺），最近／最遠。最近值比命中距離（Bird Hit Radius）大一點＝擦身而過")]
    public float pushBackAheadMin = 1.6f;
    public float pushBackAheadMax = 3.2f;

    [Header("★1020 晚鎖定（M：「鳥群攻擊的提前量太多，完全沒有達到增加遊戲難度的作用」）")]
    [Tooltip("開＝鳥前搖時一路跟著她、降到她頭上，抖一下那一刻才鎖定落點，再垂直落下：落點只往前算約 1 秒（最多 Bird Late Lock Max Lead 米），她一直走會被打到，要停、退或按住 S。\n" +
             "關＝1018 的做法：前搖一開始就鎖死落點，3.5～5 秒後才落地，落點常在她前面 10～30 米（10/20 實測 15 次 0 次打到）")]
    public bool birdLateLock = true;
    [Tooltip("前搖時降到她頭上多高（公尺）。越低越快落到、越難躲")]
    public float birdLateLockHoverHeight = 5f;
    [Tooltip("落點最多離她幾公尺（她一直走、剛好撞上的距離約 6 米）")]
    public float birdLateLockMaxLead = 6f;
    [Tooltip("★1024 晚鎖定：鳥飛向她頭上的最高速度（公尺／秒）。0＝用對準速度（約 14）。\n" +
             "10/24 實測 log：鳥從被放行到飛到她頭上要 1.5～2.3 秒（離她 5～18 米，速度 14），玩家看到的是「慢慢飛過來才開始攻擊」。調快讓鳥更快到位、意圖更早看得出來")]
    public float birdLateLockApproachSpeed = 16f;   // ★1031 22→16
    [Tooltip("★1024 晚鎖定：跟著她的平滑時間（秒）。越小越跟得緊、起飛越俐落（原本 0.22）")]
    public float birdLateLockSmoothTime = 0.14f;

    [Header("★1010 取消護盾後減鳥（02 #36「攻擊頻率真的過不去再減鳥數」）")]
    [Tooltip("勾著＝拍三（沒有掩體那段）的攻擊鳥每 Beat3 Keep Every 隻留一隻，鳥群增援也減少。\n" +
             "原本拍三 60 隻，每隻被發現時約四成機率再多生最多 3 隻增援；沒有護盾、被啄一次就死，太密。取消勾選＝回到原本的數量")]
    public bool reduceBirdsNoShield = true;
    [Tooltip("拍三每幾隻攻擊鳥留一隻（2＝減半）")]
    [Range(1, 4)] public int beat3KeepEvery = 2;
    [Tooltip("減鳥時，增援機率最多這麼多（原本 0.35，會再乘鳥群強度）")]
    [Range(0f, 1f)] public float reducedReinforcementChance = 0.2f;
    [Tooltip("減鳥時，她靠近時額外增援最多幾隻（原本 2）")]
    [Range(0, 6)] public int reducedNearExtraCopies = 1;

    [Header("★1023 鳥群節奏（M 10/23：先直衝、再加追蹤、越來越難；最難的一段之前拿到光球）")]
    [Tooltip("勾著＝依她走到的 x 換一段鳥的打法；取消＝照上面的 Attack Pattern 一套到底")]
    public bool enableBirdRhythm = true;
    [Tooltip("第二段（加追蹤）從哪裡開始：-1＝Beat1 End 45")]
    public float rhythmTrackX = -1f;
    [Tooltip("第三段（拿到光球後）從哪裡開始：-1＝光球的位置（DesertOrbDirector；沒有光球門檻時＝Beat2 End 135）")]
    public float rhythmStage2X = -1f;
    [Tooltip("第四段（最密、最難）從哪裡開始")]
    public float rhythmStage3X = 180f;
    [Tooltip("第一段（開頭）：只有 C＝直衝她當下的位置，一直走就閃得掉")]
    public string stage1Pattern = "C";
    [Tooltip("第二段（光球前）：開始混進 P＝追蹤（預判她會走到哪），要停、要退；這時還不能按 S")]
    public string trackPattern = "CCP";
    [Tooltip("第三段（光球後）：追蹤變多，停、退或按住 S")]
    public string stage2Pattern = "CPCPPC";
    [Tooltip("第四段（最後一段，沒掩體）：追蹤為主")]
    public string stage3Pattern = "CPPCPP";
    [Tooltip("四段的同時攻擊上限（開頭／加追蹤／光球後／最難）")]
    public int stage1MaxSimultaneous = 2;   // ★1031 3→2
    public int trackMaxSimultaneous = 3;    // ★1031 4→3
    public int stage2MaxSimultaneous = 4;   // ★1031 5→4
    public int stage3MaxSimultaneous = 5;   // ★1031 7→5
    [Tooltip("四段一波幾隻（0＝不分波）")]
    public int stage1WaveSize = 2;
    public int trackWaveSize = 2;    // ★1031 3→2
    public int stage2WaveSize = 3;
    public int stage3WaveSize = 3;   // ★1031 4→3

    /// <summary>程式層級開關（測試時切換改動前後用；重新進荒原才生效）。</summary>
    public static bool ReduceBirdsEnabled = true;
    private bool ReduceBirds => reduceBirdsNoShield && ReduceBirdsEnabled;

    [Header("★1016 鳥群強度與增援")]
    [Tooltip("整體鳥群壓力倍率。1＝基準；提高會讓增援數量與增援機率變高，並讓下降/對準速度略快。")]
    [Range(0.5f, 3f)] public float birdAttackIntensity = 1.2f;
    [Tooltip("開啟後，鳥第一次偵測到玩家時有機率複製出增援鳥。增援鳥不會再生增援，避免失控。")]
    public bool enableBirdReinforcements = true;
    [Tooltip("每隻原生鳥觸發增援的基礎機率。會再乘 birdAttackIntensity。")]
    [Range(0f, 1f)] public float birdReinforcementChance = 0.35f;
    [Tooltip("觸發增援時至少複製幾隻。0＝有機率不加，主要靠 Max/近距離加量。")]
    [Range(0, 5)] public int birdReinforcementMinCopies = 0;
    [Tooltip("觸發增援時最多複製幾隻。會再受 birdAttackIntensity 影響。")]
    [Range(0, 6)] public int birdReinforcementMaxCopies = 1;
    [Tooltip("玩家離鳥低於這個水平距離時，視為壓力區，會額外加複製數量。")]
    public float birdNearReinforcementDistance = 7f;
    [Tooltip("近距離時額外最多複製幾隻。會再受 birdAttackIntensity 影響。")]
    [Range(0, 6)] public int birdNearExtraCopies = 2;
    [Tooltip("增援鳥生成時的水平散布範圍，避免全部重疊。")]
    public float birdReinforcementSpreadX = 4f;
    [Tooltip("增援鳥生成時的高度亂數。高度基準仍沿用原鳥，你要調高度可直接調場景鳥。")]
    public float birdReinforcementHeightJitter = 1f;
    [Tooltip("增援鳥生成後，隨機等待 0～此秒數再進排程。")]
    public float birdReinforcementAttackDelayMax = 0.35f;
    [Tooltip("場上同時存在的增援鳥上限。0＝不限制；建議保留上限，避免效能突然爆量。")]
    public int birdMaxActiveReinforcements = 24;
    [Tooltip("玩家通過鳥原始位置這麼遠後，待機/排隊中的鳥會消失並停止攻擊。0＝關閉。")]
    public float birdDespawnBehindPlayerDistance = 22f;

    [Header("找地面")]
    [Tooltip("射線找不到地面時用的 y（掩體柱腳大約在 -6.3）")]
    public float groundFallbackY = -6.3f;
    public float groundRayZ = -1f;

    private bool _applied = false;

    // ─────────────────────────────────────────────────────────────
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        TryInstall();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        TryInstall();
    }

    private static void TryInstall()
    {
        IndividualBirdEnemy.SuppressAllUntil = -1f;   // 換場景一律歸零（static 會跨場景留著）
        if (!Enabled) return;
        if (WindGustSystem.Instance == null && FindFirstObjectByType<WindGustSystem>() == null) return;   // 只有荒原有風系統
        if (FindFirstObjectByType<DesertBeatDirector>() != null) return;                                   // 場景已手動掛了就讓位
        new GameObject("DesertBeatDirector (自動生成)").AddComponent<DesertBeatDirector>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        StartCoroutine(ApplyNextFrame());
    }

    private IEnumerator ApplyNextFrame()
    {
        yield return null;   // 等場景所有 Awake／Start 跑完（鳥的重複元件會在第一幀末被銷毀）
        Apply();
    }

    // ─────────────────────────────────────────────────────────────
    public void Apply()
    {
        if (_applied) return;
        _applied = true;

        if (!keepMyInspectorValues && tuningVersion < CurrentTuningVersion)
        {
            Debug.Log($"[DesertBeatDirector] 排程數值是舊版本（v{tuningVersion}），已換成最新建議值：v6（1031 老師：鳥群攻擊太快、荒原要玩久一點）放慢攻擊；間隔 {slotIntervalSeconds}→0.35、每輪空檔 {restAfterRoundSeconds}→0.9、一波後安靜 {waveQuietSeconds}→2、每輪 {attacksPerRound}→4 次、同時上限 {maxSimultaneousAttacks}→4（壓力加成最多到 6）、下降 {birdDescentSpeed}→5、前搖 +0.4 秒。想用自己的數字請勾 Keep My Inspector Values。");
            slotIntervalSeconds = 0.35f;
            restAfterRoundSeconds = 0.9f;
            waveQuietSeconds = 2.0f;
            attacksPerRound = 4;
            maxSimultaneousAttacks = 4;
            maxSimultaneousHard = 6;
            queuePressureStep = 5;
            behindPenaltyMeters = 8f;
            agingMetersPerSecond = 2f;
            // v3：偵測到但已經超出範圍的鳥（被玩家甩在身後）也繼續留在佇列、照常放行，不再 1.5 倍範圍就取消
            requestKeepRangeMultiplier = 3f;
            birdMaxPredictionTime = 5f;
            birdPredictionDistanceLimit = 30f;
            birdDescentSpeed = 5f;      // ★1031 7→5：落下慢一點，看得到、來得及反應
            birdAlignSpeed = 10f;       // ★1031 14→10
            birdLateLockApproachSpeed = 16f;   // ★1031 22→16：飛到她頭上慢一點
            beat2WarningSeconds = 1.9f;        // ★1031 前搖 1.5→1.9
            beat3WarningBase = 1.4f;           // ★1031 前搖 1.0→1.4
            birdShowTelegraph = true;
            birdAttackIntensity = 1.0f;        // ★1031 1.2→1.0：增援少一點、速度不再加成
            enableBirdReinforcements = true;
            birdReinforcementChance = 0.35f;
            birdReinforcementMinCopies = 0;
            birdReinforcementMaxCopies = 1;
            birdNearReinforcementDistance = 7f;
            birdNearExtraCopies = 2;
            birdReinforcementSpreadX = 4f;
            birdReinforcementHeightJitter = 1f;
            birdReinforcementAttackDelayMax = 0.35f;
            birdMaxActiveReinforcements = 24;
            birdDespawnBehindPlayerDistance = 22f;
            tuningVersion = CurrentTuningVersion;
        }

        System.Text.StringBuilder log = new System.Text.StringBuilder();
        log.Append("[DesertBeatDirector] 套用四拍（").Append(beat1End).Append("／").Append(beat2End).Append("／").Append(beat3End).Append("）：");

        BirdAttackScheduler.debugEnabled = enableBirdAttackDebug;
        IndividualBirdEnemy.BehindCheckpointBirdsCanAttack = birdsBehindCheckpointCanAttack;
        BirdAttackScheduler.attackPattern = attackPattern;
        BirdAttackScheduler.slotInterval = slotIntervalSeconds;
        BirdAttackScheduler.attacksPerRound = attacksPerRound;
        BirdAttackScheduler.restSeconds = restAfterRoundSeconds;
        BirdAttackScheduler.waveSize = waveSize;
        BirdAttackScheduler.waveQuietSeconds = waveQuietSeconds;
        BirdAttackScheduler.maxSimultaneous = maxSimultaneousAttacks;
        BirdAttackScheduler.maxSimultaneousHard = maxSimultaneousHard;
        BirdAttackScheduler.queuePressureStep = queuePressureStep;
        BirdAttackScheduler.maxSameZoneInRow = maxSameZoneInRow;
        BirdAttackScheduler.zoneHalfWidth = zoneHalfWidth;
        BirdAttackScheduler.requestKeepRangeMultiplier = requestKeepRangeMultiplier;
        BirdAttackScheduler.behindPenaltyMeters = behindPenaltyMeters;
        BirdAttackScheduler.agingMetersPerSecond = agingMetersPerSecond;
        BirdAttackScheduler.releaseAheadMeters = releaseAheadMeters;   // ★1109b
        BirdAttackScheduler.releaseBehindMeters = releaseBehindMeters;
        // ★1029 綠洲收尾：找到「oasis」才啟用，x 無限大＝關閉
        BirdAttackScheduler.finaleOasisX = float.PositiveInfinity;
        if (enableOasisFinale)
        {
            GameObject oasisGo = GameObject.Find("oasis");
            if (oasisGo != null)
            {
                BirdAttackScheduler.finaleOasisX = oasisGo.transform.position.x;
                BirdAttackScheduler.finaleStartDistance = finaleStartDistance;
                BirdAttackScheduler.finaleWaveQuietSeconds = finaleWaveQuietSeconds;
                BirdAttackScheduler.finaleWaveSize = finaleWaveSize;
                BirdAttackScheduler.finaleMaxSimultaneous = finaleMaxSimultaneous;
                BirdAttackScheduler.finaleFlushDistance = finaleFlushDistance;
                log.Append(" 綠洲收尾@x").Append(oasisGo.transform.position.x.ToString("F1")).Append("（前 ").Append(finaleStartDistance).Append(" 米加快、前 ").Append(finaleFlushDistance).Append(" 米全放）；");
            }
        }
        ApplyRhythm(DesertOrbDirector.GateActive ? DesertOrbDirector.OrbX : -1f, log);
        ApplyBirdIntensitySettings();
        // ★1101 拍一不放背景鳥：把拍一結束的 x 交給 ScatteredFlock（只對這個場景生效）
        ScatteredFlock.SetQuietZone(flockQuietInBeat1 ? beat1End : float.NegativeInfinity, gameObject.scene.name);
        if (flockQuietInBeat1) log.Append(" 背景鳥 x≥").Append(beat1End.ToString("F0")).Append(" 才出現；");

        ApplyLongerDesert(log);
        ApplyShelters(log);
        ApplyWindFreeZone(log);
        ApplyBirds(log);

        if (enableGiantShadow) { GiantShadowPass.Install(giantShadowX); log.Append(" 鳥影@").Append(giantShadowX).Append('；'); }
        if (enableWindStop)    { WindStopZone.Install(beat3End);      log.Append(" 風停@").Append(beat3End).Append('；'); }
        if (enableRelics)      { DesertRelics.Install();               }
        if (enableTelegraphHum){ WindTelegraphHum.Install();           log.Append(" 前兆低鳴；"); }
        if (enableBraceFrost)  { BraceFrostFX.Install();               log.Append(" 硬撐結霜；"); }

        Debug.Log(log.ToString());
    }

    /// <summary>★1031 荒原要玩久一點：走路慢一成、風吹久一點（只在荒原，換場景就回到原本）。</summary>
    private void ApplyLongerDesert(System.Text.StringBuilder log)
    {
        if (!_walkSpeedApplied && desertWalkSpeedMultiplier > 0.01f && desertWalkSpeedMultiplier < 0.999f)
        {
            PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
            if (pm != null)
            {
                float before = pm.baseSpeed;
                pm.baseSpeed = before * desertWalkSpeedMultiplier;
                pm.currentSpeed = Mathf.Min(pm.currentSpeed, pm.baseSpeed);
                _walkSpeedApplied = true;
                if (log != null) log.Append(" 走路 ").Append(before.ToString("F1")).Append("→").Append(pm.baseSpeed.ToString("F1")).Append('；');
            }
        }
        if (lengthenWind)
        {
            WindGustSystem wind = WindGustSystem.Instance != null ? WindGustSystem.Instance : FindFirstObjectByType<WindGustSystem>();
            if (wind != null)
            {
                wind.blowDuration = Mathf.Max(0.5f, windBlowSeconds);
                wind.pauseDuration = Mathf.Max(wind.telegraphSeconds + 0.5f, windPauseSeconds);
                if (log != null) log.Append(" 風 吹").Append(wind.blowDuration.ToString("F1")).Append("／停").Append(wind.pauseDuration.ToString("F1")).Append('；');
            }
        }
    }

    /// <summary>★1023 依 x 分四段寫進排程器：直衝 → 加追蹤 → 拿到光球後 → 最難。orbX＜0＝沒有光球門檻，第三段從 rhythmStage2X（-1 時用 beat2End）開始。</summary>
    public void ApplyRhythm(float orbX, System.Text.StringBuilder log = null)
    {
        if (!enableBirdRhythm) { BirdAttackScheduler.rhythm = null; return; }
        float s2 = rhythmStage2X >= 0f ? rhythmStage2X : (orbX >= 0f ? orbX : beat2End);
        float sT = rhythmTrackX >= 0f ? rhythmTrackX : beat1End;
        if (sT > s2 - 1f) sT = s2 - 1f;                       // 加追蹤一定在光球之前
        float s3 = Mathf.Max(s2 + 1f, rhythmStage3X);
        var list = new System.Collections.Generic.List<BirdAttackScheduler.RhythmStage>
        {
            new BirdAttackScheduler.RhythmStage { name = "直衝", fromX = float.NegativeInfinity, pattern = stage1Pattern, maxSimultaneous = stage1MaxSimultaneous, waveSize = stage1WaveSize },
            new BirdAttackScheduler.RhythmStage { name = "加追蹤（光球前）", fromX = sT, pattern = trackPattern, maxSimultaneous = trackMaxSimultaneous, waveSize = trackWaveSize },
            new BirdAttackScheduler.RhythmStage { name = "拿到光球後", fromX = s2, pattern = stage2Pattern, maxSimultaneous = stage2MaxSimultaneous, waveSize = stage2WaveSize },
            new BirdAttackScheduler.RhythmStage { name = "最難（最後一段）", fromX = s3, pattern = stage3Pattern, maxSimultaneous = stage3MaxSimultaneous, waveSize = stage3WaveSize },
        };
        BirdAttackScheduler.rhythm = list;
        string msg = $" 鳥群節奏四段：x<{sT:F0} {stage1Pattern}／{sT:F0}～{s2:F0} {trackPattern}／{s2:F0}～{s3:F0} {stage2Pattern}／x≥{s3:F0} {stage3Pattern}（同時 {stage1MaxSimultaneous}／{trackMaxSimultaneous}／{stage2MaxSimultaneous}／{stage3MaxSimultaneous}）；";
        if (log != null) log.Append(msg); else Debug.Log("[DesertBeatDirector]" + msg);
    }

    private void ApplyWindFreeZone(System.Text.StringBuilder log)
    {
        IndividualBirdEnemy.BlockSecondsBeforeWind = Mathf.Max(0f, birdBlockedSecondsBeforeWind);   // ★1205
        IndividualBirdEnemy.WindFreeFromX = float.PositiveInfinity;
        if (!birdsIgnoreWindAfterLastShelter) return;
        float last = float.NegativeInfinity;
        foreach (WindShelter ws in FindObjectsByType<WindShelter>(FindObjectsSortMode.None))
        {
            if (ws != null && ws.transform.position.x > last) last = ws.transform.position.x;
        }
        if (float.IsNegativeInfinity(last)) { log.Append(" 找不到掩體，鳥全場受風限制；"); return; }
        IndividualBirdEnemy.WindFreeFromX = last + windFreeMargin;
        log.Append(" 最後一座掩體 x=").Append(last.ToString("F1")).Append("，x>").Append((last + windFreeMargin).ToString("F1")).Append(" 的鳥不受風限制；");
    }

    private void ApplyShelters(System.Text.StringBuilder log)
    {
        WindShelter[] shelters = FindObjectsByType<WindShelter>(FindObjectsSortMode.None);
        int flipped = 0;
        if (beat1AllTrueShelters)
        {
            foreach (WindShelter ws in shelters)
            {
                if (ws == null) continue;
                if (ws.transform.position.x < beat1End && !ws.isTrueShelter)
                {
                    ws.isTrueShelter = true;   // 教學序＝先真後假（GDD 正典）
                    flipped++;
                }
            }
        }

        int drift = 0;
        if (enableDriftShelters && driftShelterXs != null)
        {
            foreach (float targetX in driftShelterXs)
            {
                WindShelter best = null;
                float bestDist = driftShelterSearchRadius;
                foreach (WindShelter ws in shelters)
                {
                    if (ws == null) continue;
                    float d = Mathf.Abs(ws.transform.position.x - targetX);
                    if (d <= bestDist) { bestDist = d; best = ws; }
                }
                if (best == null) continue;
                if (best.GetComponent<DynamicFadeShelter>() != null) continue;

                best.isTrueShelter = true;   // 風堆掩體：真的能擋，只是會被下一陣風帶走
                DynamicFadeShelter fade = best.gameObject.AddComponent<DynamicFadeShelter>();
                fade.activeDuration = driftActiveSeconds;
                fade.fadeOutDuration = driftFadeOutSeconds;
                fade.inactiveDuration = driftInactiveSeconds;
                fade.fadeInDuration = driftFadeInSeconds;
                drift++;
            }
        }

        log.Append(" 掩體 ").Append(shelters.Length).Append(" 座（拍一改真 ").Append(flipped).Append("、風堆 ").Append(drift).Append("）；");
    }

    private void ApplyBirdIntensitySettings()
    {
        IndividualBirdEnemy.EnableReinforcements = enableBirdReinforcements;
        IndividualBirdEnemy.ReinforcementIntensity = Mathf.Max(0.1f, birdAttackIntensity);
        IndividualBirdEnemy.ReinforcementChance = birdReinforcementChance;
        IndividualBirdEnemy.ReinforcementMinCopies = birdReinforcementMinCopies;
        IndividualBirdEnemy.ReinforcementMaxCopies = birdReinforcementMaxCopies;
        IndividualBirdEnemy.ReinforcementNearDistance = birdNearReinforcementDistance;
        IndividualBirdEnemy.ReinforcementNearExtraCopies = birdNearExtraCopies;
        IndividualBirdEnemy.ReinforcementSpreadX = Mathf.Max(0f, birdReinforcementSpreadX);
        IndividualBirdEnemy.ReinforcementHeightJitter = Mathf.Max(0f, birdReinforcementHeightJitter);
        IndividualBirdEnemy.ReinforcementAttackDelayMax = Mathf.Max(0f, birdReinforcementAttackDelayMax);
        IndividualBirdEnemy.ReinforcementActiveLimit = Mathf.Max(0, birdMaxActiveReinforcements);
        IndividualBirdEnemy.DespawnBehindPlayerDistance = Mathf.Max(0f, birdDespawnBehindPlayerDistance);

        if (ReduceBirds)   // ★1010 取消護盾後減鳥：增援也少一點
        {
            IndividualBirdEnemy.ReinforcementChance = Mathf.Min(IndividualBirdEnemy.ReinforcementChance, reducedReinforcementChance);
            IndividualBirdEnemy.ReinforcementNearExtraCopies = Mathf.Min(IndividualBirdEnemy.ReinforcementNearExtraCopies, reducedNearExtraCopies);
        }
    }

    private void ApplyBirds(System.Text.StringBuilder log)
    {
        List<IndividualBirdEnemy> birds = new List<IndividualBirdEnemy>();
        foreach (IndividualBirdEnemy b in FindObjectsByType<IndividualBirdEnemy>(FindObjectsSortMode.None))
        {
            if (b == null) continue;
            // 子物件上的重複元件（鳥自己的 Awake 會銷毀）不算一隻
            if (b.transform.parent != null && b.transform.parent.GetComponentInParent<IndividualBirdEnemy>() != null) continue;
            IndividualBirdEnemy[] same = b.GetComponents<IndividualBirdEnemy>();
            if (same.Length > 1 && same[0] != b) continue;
            birds.Add(b);
        }
        birds.Sort((a, c) => a.transform.position.x.CompareTo(c.transform.position.x));

        if (enableBirdAttackDebug) AuditBirds(birds);

        float demoX = ResolveDemoDiveX();
        int removed1 = 0, thinned = 0, beat2Kept = 0, staggered = 0, removed4 = 0;
        int beat2Index = 0, beat3Index = 0;
        int beat3Seen = 0, thinned3 = 0;   // ★1010 取消護盾後減鳥
        IndividualBirdEnemy demoBird = null;
        IndividualBirdEnemy demoNearest = null;
        float demoNearestDist = float.MaxValue;

        foreach (IndividualBirdEnemy b in birds)
        {
            float x = b.transform.position.x;

            // ★1005 統一套用偵測範圍／預判參數／排隊上限（場景裡每隻鳥存的是舊值，改鳥身上沒用）
            if (birdDetectionRange > 0f) b.detectionRange = birdDetectionRange;
            if (birdMaxPredictionTime > 0f) b.maximumPredictionTime = birdMaxPredictionTime;
            if (birdPredictionDistanceLimit > 0f) b.predictionDistanceLimit = birdPredictionDistanceLimit;
            if (birdMaxQueueWaitSeconds > 0f) b.maxQueueWaitSeconds = birdMaxQueueWaitSeconds;
            b.retreatInsteadOfKill = !birdHitRespawnsPlayer;   // 場景裡每隻鳥存的是 true（逼退），統一由導演決定
            b.predictionPreciseChance = predictionPreciseChance;
            b.predictionPreciseOffset = predictionPreciseOffset;
            b.predictionLooseMin = predictionLooseMin;
            b.predictionLooseMax = predictionLooseMax;
            b.hitRadius = birdHitRadius;
            b.bodyHitTest = birdBodyHitTest;           // ★1109 命中改看身體外框
            b.bodyHalfWidth = birdBodyHalfWidth;
            b.bodyHalfHeight = birdBodyHalfHeight;
            b.bodyHitMargin = birdBodyHitMargin;
            b.retryChance = birdRetryChance;           // ★1018 場景裡每隻鳥存的是舊值，統一由導演決定
            b.retryMax = birdRetryMax;
            b.attackSpeedJitter = birdAttackSpeedJitter;
            b.warningJitter = birdWarningJitter;
            float speedBoost = Mathf.Lerp(1f, 1.15f, Mathf.Clamp01(birdAttackIntensity - 1f));
            if (birdDescentSpeed > 0f) b.diveDescentSpeed = birdDescentSpeed * speedBoost;
            if (birdAlignSpeed > 0f) b.diveAlignSpeed = birdAlignSpeed * speedBoost;
            b.showAttackTelegraph = birdShowTelegraph && !cancelRedLine;   // ★1010 02 #39 取消紅線
            b.hostileEyes = birdHostileEyes;                   // ★1109c 偵測到玩家的鳥亮發光紅眼
            b.poseCue = birdPoseCue;
            if (birdPoseCue) b.showAttackAngleCue = true;
            b.pushBackMode = birdPushBack;
            b.pushBackAheadChance = pushBackAheadChance;
            b.pushBackAheadMin = pushBackAheadMin;
            b.pushBackAheadMax = pushBackAheadMax;
            b.lateLock = birdLateLock;                         // ★1020 晚鎖定（M：提前量太多）
            b.lateLockHoverHeight = birdLateLockHoverHeight;
            b.lateLockMaxLead = birdLateLockMaxLead;
            b.lateLockApproachSpeed = birdLateLockApproachSpeed;   // ★1024 依實測 log 調快到位速度
            b.lateLockSmoothTime = birdLateLockSmoothTime;

            if (x < beat1End)
            {
                if (beat1RemoveBirds) { Destroy(b.gameObject); removed1++; }
                continue;
            }

            if (x < beat2End)
            {
                if (beat2ThinBirds && (beat2Index % 2) == 1)
                {
                    beat2Index++;
                    Destroy(b.gameObject);
                    thinned++;
                    continue;
                }
                beat2Index++;
                beat2Kept++;
                b.warningDuration = beat2WarningSeconds;

                if (enableDemoDive)
                {
                    if (demoBird == null && x >= demoX && x <= demoX + 15f) demoBird = b;   // 手套之後 15 單位內的第一隻
                    float dist = Mathf.Abs(x - demoX);
                    if (dist < demoNearestDist) { demoNearestDist = dist; demoNearest = b; }
                }
                continue;
            }

            if (x < beat3End)
            {
                // ★1010 取消護盾後減鳥：拍三每 beat3KeepEvery 隻留一隻（留下的照舊三隻一組錯開前搖）
                if (ReduceBirds && beat3KeepEvery > 1 && (beat3Seen++ % beat3KeepEvery) != 0)
                {
                    Destroy(b.gameObject);
                    thinned3++;
                    continue;
                }
                if (beat3StaggerWarnings)
                {
                    b.warningDuration = beat3WarningBase + (beat3Index % 3) * beat3WarningStep;
                    staggered++;
                }
                beat3Index++;
                continue;
            }

            // 拍四：風停之後不該還有鳥
            Destroy(b.gameObject);
            removed4++;
        }

        if (enableDemoDive)
        {
            if (demoBird == null) demoBird = demoNearest;
            if (demoBird != null)
            {
                GameObject target = new GameObject("DemoDiveTarget (手套旁地面)");
                target.transform.SetParent(transform, false);
                target.transform.position = new Vector3(demoX, GroundYAt(demoX) + 0.1f, demoBird.transform.position.z);
                demoBird.overrideTarget = target.transform;
                demoBird.harmless = true;
                demoBird.autoDetectPlayer = true;
                demoBird.triggerMode = BirdTriggerMode.Both;
                demoBird.detectionRange = demoDiveDetectionRange;
                demoBird.warningDuration = beat2WarningSeconds;
                demoBird.name = demoBird.name + " [示範俯衝]";
            }
        }

        log.Append(" 鳥 ").Append(birds.Count).Append(" 隻（拍一移除 ").Append(removed1)
           .Append("、拍二留 ").Append(beat2Kept).Append(" 去 ").Append(thinned)
           .Append("、拍三錯開 ").Append(staggered)
           .Append(ReduceBirds ? "（減鳥去 " + thinned3 + "，每 " + beat3KeepEvery + " 隻留 1；增援機率≤" + reducedReinforcementChance.ToString("F2") + "、近身增援≤" + reducedNearExtraCopies + "）" : "（沒減鳥）")
           .Append("、拍四移除 ").Append(removed4)
           .Append("、示範俯衝 ").Append(demoBird != null ? demoBird.name : "無")
           .Append("、強度x").Append(birdAttackIntensity.ToString("F1"))
           .Append("、增援").Append(enableBirdReinforcements ? "開" : "關")
           .Append("、通過退場").Append(birdDespawnBehindPlayerDistance.ToString("F0")).Append("m")
           .Append("、紅線").Append(birdShowTelegraph && !cancelRedLine ? "開" : "關")              // ★1010
           .Append("、姿勢預告").Append(birdPoseCue ? "開" : "關")
           .Append("、逼她往回走").Append(birdPushBack ? "開（停著時 " + Mathf.RoundToInt(pushBackAheadChance * 100f) + "% 落在前方 " + pushBackAheadMin.ToString("F1") + "～" + pushBackAheadMax.ToString("F1") + "m）" : "關")
           .Append("、晚鎖定").Append(birdLateLock ? "開（降到她頭上 " + birdLateLockHoverHeight.ToString("F1") + "m、落點最多 " + birdLateLockMaxLead.ToString("F1") + "m）" : "關")   // ★1020
           .Append("）；");

        // ★1006 鳥的分類（一次講清楚哪些是會攻擊的鳥、哪些是裝飾）
        int totalComps = FindObjectsByType<IndividualBirdEnemy>(FindObjectsSortMode.None).Length;
        int flocks = FindObjectsByType<ScatteredFlock>(FindObjectsSortMode.None).Length;
        int flockBirds = 0;
        foreach (ScatteredFlock f in FindObjectsByType<ScatteredFlock>(FindObjectsSortMode.None)) if (f != null) flockBirds += f.BirdCount;
        int legacyOffset = 0;
        foreach (IndividualBirdEnemy b in birds) if (b != null && b.behaviorType == BirdBehavior.PlayerOffset) legacyOffset++;
        log.Append(" 分類：攻擊鳥（IndividualBirdEnemy）").Append(birds.Count).Append(" 隻（含子層重複元件共 ").Append(totalComps)
           .Append(" 個）；裝飾鳥群（ScatteredFlock，不攻擊）").Append(flocks).Append(" 團共 ").Append(flockBirds)
           .Append(" 隻；舊版 PlayerOffset 型 ").Append(legacyOffset).Append(" 隻（預設已改走統一的定點／預判）；");
    }

    /// <summary>
    /// ★1008 逐隻檢查鳥的設定（Director 覆寫之前的「原始存檔值」）。只在 enableBirdAttackDebug 時印一次：
    /// 每個欄位列出「多數值」與「異常的鳥」，另外檢查位置重疊、間距、高度、缺少元件。
    /// </summary>
    private void AuditBirds(List<IndividualBirdEnemy> birds)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        sb.Append("[BIRD AUDIT] 攻擊鳥 ").Append(birds.Count).Append(" 隻（依 x 排序）。欄位為 Director 覆寫前的原始值。\n");

        AuditField(sb, birds, "detectionRange", b => b.detectionRange.ToString("F1"));
        AuditField(sb, birds, "warningDuration", b => b.warningDuration.ToString("F2"));
        AuditField(sb, birds, "diveSpeed(legacy)", b => b.diveSpeed.ToString("F1"));
        AuditField(sb, birds, "diveDescentSpeed", b => b.diveDescentSpeed.ToString("F1"));
        AuditField(sb, birds, "diveAlignSpeed", b => b.diveAlignSpeed.ToString("F1"));
        AuditField(sb, birds, "behaviorType", b => b.behaviorType.ToString());
        AuditField(sb, birds, "triggerMode", b => b.triggerMode.ToString());
        AuditField(sb, birds, "autoDetectPlayer", b => b.autoDetectPlayer.ToString());
        AuditField(sb, birds, "harmless", b => b.harmless.ToString());
        AuditField(sb, birds, "overrideTarget", b => b.overrideTarget != null ? b.overrideTarget.name : "null");
        AuditField(sb, birds, "enableRoutePrediction", b => b.enableRoutePrediction.ToString());
        AuditField(sb, birds, "maximumPredictionTime", b => b.maximumPredictionTime.ToString("F1"));
        AuditField(sb, birds, "predictionDistanceLimit", b => b.predictionDistanceLimit.ToString("F0"));
        AuditField(sb, birds, "retreatInsteadOfKill", b => b.retreatInsteadOfKill.ToString());
        AuditField(sb, birds, "showAttackTelegraph", b => b.showAttackTelegraph.ToString());
        AuditField(sb, birds, "enableIdleHover", b => b.enableIdleHover.ToString());
        AuditField(sb, birds, "scale", b => b.transform.lossyScale.x.ToString("F2"));
        AuditField(sb, birds, "y(高度)", b => b.transform.position.y.ToString("F0"));
        AuditField(sb, birds, "z", b => b.transform.position.z.ToString("F1"));

        // 位置：重疊、間距、空洞
        int overlaps = 0;
        float minGap = float.MaxValue;
        int holes = 0;
        for (int i = 0; i < birds.Count; i++)
        {
            for (int j = i + 1; j < birds.Count; j++)
            {
                float dxx = birds[j].transform.position.x - birds[i].transform.position.x;
                if (dxx > 0.3f) break;                       // 已排序，往後只會更遠
                float d = Vector2.Distance(birds[i].transform.position, birds[j].transform.position);
                if (d < 0.3f) { overlaps++; sb.Append("  重疊：").Append(birds[i].name).Append(" 與 ").Append(birds[j].name).Append(" 距離 ").Append(d.ToString("F2")).Append("m @x=").Append(birds[i].transform.position.x.ToString("F1")).Append('\n'); }
            }
            if (i > 0)
            {
                float gap = birds[i].transform.position.x - birds[i - 1].transform.position.x;
                if (gap < minGap) minGap = gap;
                if (gap > 12f) { holes++; sb.Append("  空洞：x=").Append(birds[i - 1].transform.position.x.ToString("F1")).Append(" → ").Append(birds[i].transform.position.x.ToString("F1")).Append("（無鳥 ").Append(gap.ToString("F1")).Append("m）\n"); }
            }
        }
        sb.Append("  位置：重疊 ").Append(overlaps).Append(" 組、相鄰最小間距 ").Append(minGap.ToString("F2")).Append("m、大於 12m 的空洞 ").Append(holes).Append(" 處\n");

        // 元件
        int noRb = 0, noAnim = 0, inactive = 0, noCol = 0;
        foreach (IndividualBirdEnemy b in birds)
        {
            if (!b.gameObject.activeInHierarchy) { inactive++; sb.Append("  未啟用：").Append(b.name).Append('\n'); }
            if (b.GetComponent<Rigidbody>() == null) noRb++;
            if (b.GetComponentInChildren<Animator>() == null) noAnim++;
            if (b.GetComponentInChildren<Collider>() == null) noCol++;
        }
        sb.Append("  元件：無 Rigidbody ").Append(noRb).Append("（執行時會自動補）、無 Animator ").Append(noAnim).Append("、無 Collider ").Append(noCol).Append("、未啟用 ").Append(inactive).Append('\n');

        // 每隻一行（x 排序）
        sb.Append("  逐隻：name | x | y | 偵測 | 前搖 | 下降速 | 對準速 | legacy俯衝速 | behavior\n");
        foreach (IndividualBirdEnemy b in birds)
        {
            Vector3 p = b.transform.position;
            sb.Append("  ").Append(b.name).Append(" | ").Append(p.x.ToString("F1")).Append(" | ").Append(p.y.ToString("F1")).Append(" | ")
              .Append(b.detectionRange.ToString("F0")).Append(" | ").Append(b.warningDuration.ToString("F1")).Append(" | ")
              .Append(b.diveDescentSpeed.ToString("F1")).Append(" | ").Append(b.diveAlignSpeed.ToString("F1")).Append(" | ")
              .Append(b.diveSpeed.ToString("F0")).Append(" | ").Append(b.behaviorType).Append('\n');
        }
        Debug.Log(sb.ToString());
    }

    private static void AuditField(System.Text.StringBuilder sb, List<IndividualBirdEnemy> birds, string label, System.Func<IndividualBirdEnemy, string> sel)
    {
        Dictionary<string, List<string>> groups = new Dictionary<string, List<string>>();
        foreach (IndividualBirdEnemy b in birds)
        {
            string v = sel(b);
            List<string> l;
            if (!groups.TryGetValue(v, out l)) { l = new List<string>(); groups[v] = l; }
            l.Add(b.name);
        }
        string mode = null; int modeCount = -1;
        foreach (var kv in groups) if (kv.Value.Count > modeCount) { mode = kv.Key; modeCount = kv.Value.Count; }
        sb.Append("  ").Append(label).Append(": 多數=").Append(mode).Append("（").Append(modeCount).Append(" 隻）");
        if (groups.Count > 1)
        {
            sb.Append(" ★有不同值：");
            foreach (var kv in groups)
            {
                if (kv.Key == mode) continue;
                sb.Append(kv.Key).Append("→").Append(kv.Value.Count).Append(" 隻[");
                for (int i = 0; i < kv.Value.Count && i < 6; i++) sb.Append(i > 0 ? "," : "").Append(kv.Value[i]);
                if (kv.Value.Count > 6) sb.Append("…");
                sb.Append("] ");
            }
        }
        sb.Append('\n');
    }

    /// <summary>示範俯衝落點：第一座假掩體（x ≥ beat1End）的背風面。</summary>
    private float ResolveDemoDiveX()
    {
        WindShelter first = FirstFakeShelter();
        if (first != null) return first.transform.position.x + demoDiveOffsetFromShelter;
        return demoDiveFallbackX;
    }

    /// <summary>拍一之後的第一座假掩體（散落物的手套也放在它的背風面）。</summary>
    public WindShelter FirstFakeShelter()
    {
        WindShelter best = null;
        foreach (WindShelter ws in FindObjectsByType<WindShelter>(FindObjectsSortMode.None))
        {
            if (ws == null || ws.isTrueShelter) continue;
            float x = ws.transform.position.x;
            if (x < beat1End) continue;
            if (best == null || x < best.transform.position.x) best = ws;
        }
        return best;
    }

    /// <summary>往下打射線找地面高度（忽略 Trigger）；找不到回 groundFallbackY。</summary>
    public float GroundYAt(float x)
    {
        RaycastHit hit;
        Vector3 origin = new Vector3(x, 30f, groundRayZ);
        if (Physics.Raycast(origin, Vector3.down, out hit, 200f, ~0, QueryTriggerInteraction.Ignore))
        {
            return hit.point.y;
        }
        return groundFallbackY;
    }

    /// <summary>判斷碰撞物是不是主角（跟 StormHazardWave 同一套）。</summary>
    public static bool IsPlayerObject(GameObject obj)
    {
        if (obj == null) return false;
        if (obj.CompareTag("Player")) return true;
        if (obj.GetComponentInParent<PlayerMovement>() != null) return true;
        return obj.name.ToLower().Contains("player");
    }
}
