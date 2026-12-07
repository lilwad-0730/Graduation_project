using UnityEngine;

/// <summary>
/// ★1207 手把震動的一次性預設（low＝左邊大馬達／低頻，high＝右邊小馬達／高頻；fade＝在 seconds 內線性減弱到 0）。
/// </summary>
[System.Serializable]
public struct RumblePreset
{
    [Range(0f, 1f)] public float low;
    [Range(0f, 1f)] public float high;
    public float seconds;
    public bool fade;

    public RumblePreset(float low, float high, float seconds, bool fade)
    {
        this.low = low; this.high = high; this.seconds = seconds; this.fade = fade;
    }

    /// <summary>★1207 把強度（low/high）乘上 k（0～1），時間不變。</summary>
    public RumblePreset Scaled(float k)
    {
        k = Mathf.Clamp01(k);
        return new RumblePreset(low * k, high * k, seconds, fade);
    }
}

/// <summary>
/// ★1207 荒原手把震動的數值表。放在 Resources/PadRumble/PadRumbleSettings.asset，
/// 執行中直接在 Inspector 改就會立刻生效（載入的是同一個物件），方便邊玩邊調手感。
/// 找不到這個資源時，程式用欄位初始值（＝下面的預設）照樣能跑。
/// </summary>
[CreateAssetMenu(fileName = "PadRumbleSettings", menuName = "Game/Pad Rumble Settings")]
public class PadRumbleSettings : ScriptableObject
{
    [Range(0f, 1f), Tooltip("全部震動的總倍率（再乘上 PadRumble.Intensity，之後設定頁的滑桿用）")]
    public float intensity = 1f;

    [Header("一次性震動")]
    [Tooltip("主動按 S 石化（石頭合上的一下）")]
    public RumblePreset braceStart = new RumblePreset(0.5f, 0.15f, 0.15f, true);
    [Tooltip("放開 S 解除硬撐")]
    public RumblePreset braceEnd = new RumblePreset(0.15f, 0.25f, 0.10f, true);
    [Tooltip("冷卻中按 S 沒作用")]
    public RumblePreset braceDenied = new RumblePreset(0f, 0.25f, 0.06f, false);
    [Tooltip("被風石化（第 1～3 次）")]
    public RumblePreset windPetrify = new RumblePreset(0.8f, 0.4f, 0.40f, true);
    [Tooltip("被風石化第 4 次（要死了）")]
    public RumblePreset windPetrifyFinal = new RumblePreset(1.0f, 0.6f, 0.80f, true);
    [Tooltip("被風石化結束")]
    public RumblePreset unpetrify = new RumblePreset(0.2f, 0.2f, 0.12f, true);
    [Tooltip("被鳥撞死")]
    public RumblePreset birdHitDeath = new RumblePreset(0.9f, 0.9f, 0.30f, true);
    [Tooltip("拿到光球")]
    public RumblePreset orbCollected = new RumblePreset(0.25f, 0.1f, 0.5f, true);
    [Tooltip("假掩體碎掉")]
    public RumblePreset shelterCollapse = new RumblePreset(0.6f, 0.3f, 0.30f, true);

    [Header("持續震動（風）")]
    [Range(0f, 1f), Tooltip("風來前沙塵線預告：只有高頻，乘預告進度 0～1")]
    public float windTelegraphHigh = 0.06f;
    [Range(0f, 1f), Tooltip("被風吹：低頻（乘推力強度 0～1）")]
    public float windPushLow = 0.15f;
    [Range(0f, 1f), Tooltip("被風吹：高頻（乘推力強度 0～1）")]
    public float windPushHigh = 0.35f;
    [Range(0f, 1f), Tooltip("按 S 硬撐中風打在石頭上：低頻")]
    public float windBracingLow = 0.08f;
    [Range(0f, 1f), Tooltip("按 S 硬撐中風打在石頭上：高頻")]
    public float windBracingHigh = 0.15f;

    // ================= ★1207 以下是荒原以外的各區震動（暫停時只有 UI 那組會震） =================

    [Header("主介面／選單（暫停時也會震）")]
    [Tooltip("選單游標移動：極輕的「喀」")]
    public RumblePreset uiMove = new RumblePreset(0f, 0.08f, 0.04f, false);
    [Tooltip("確定")]
    public RumblePreset uiConfirm = new RumblePreset(0.12f, 0.18f, 0.08f, true);
    [Tooltip("返回／取消")]
    public RumblePreset uiBack = new RumblePreset(0f, 0.10f, 0.05f, false);
    [Tooltip("手把左右調音量滑桿每一格")]
    public RumblePreset uiSliderTick = new RumblePreset(0f, 0.05f, 0.03f, false);
    [Tooltip("主選單按「開始遊戲」、轉場開始：柔和湧起")]
    public RumblePreset menuStartGame = new RumblePreset(0.30f, 0.10f, 0.60f, true);

    [Header("通用（荒原以外）")]
    [Tooltip("從高處落地（只在落地速度夠大時，強度乘 0～1 依速度）")]
    public RumblePreset hardLanding = new RumblePreset(0.45f, 0.20f, 0.15f, true);
    [Tooltip("一般死亡（掉崖、被狼咬死等，荒原以外）")]
    public RumblePreset deathGeneric = new RumblePreset(0.70f, 0.40f, 0.35f, true);

    [Header("棉花堡")]
    [Tooltip("踩到彈跳區：棉花般有彈性")]
    public RumblePreset jumpBoost = new RumblePreset(0.20f, 0.35f, 0.12f, true);
    [Tooltip("★1208 棉花堡起跳：腳下彈一下")]
    public RumblePreset cottonJump = new RumblePreset(0.22f, 0.14f, 0.10f, true);
    [Tooltip("★1208 棉花堡一般跳躍落地：很軟很輕的一下（摔得重的落地仍走通用落地震動）")]
    public RumblePreset cottonLanding = new RumblePreset(0.32f, 0.08f, 0.17f, true);
    [Tooltip("★1208 落地速度至少多少（米／秒）才算跳完落地；走小台階不震")]
    public float cottonLandingMinSpeed = 4f;
    [Tooltip("橋面缺口／地板讓她掉下去")]
    public RumblePreset bridgeGapFall = new RumblePreset(0.50f, 0.20f, 0.35f, true);
    [Tooltip("上層城堡地板崩落")]
    public RumblePreset upperFloorCollapse = new RumblePreset(0.70f, 0.30f, 0.50f, true);
    [Tooltip("跳下雲端開始墜落")]
    public RumblePreset skyDiveStart = new RumblePreset(0.25f, 0.15f, 0.60f, true);
    [Tooltip("抓住可推拉的箱子")]
    public RumblePreset crateGrab = new RumblePreset(0.22f, 0.10f, 0.10f, true);
    [Range(0f, 1f), Tooltip("持續：拖著箱子移動時的摩擦（低頻，只在箱子真的在移動時）")]
    public float crateDragLow = 0.22f;   // ★1208 加一點阻力感
    [Range(0f, 1f), Tooltip("持續：拖著箱子移動時的摩擦（高頻）")]
    public float crateDragHigh = 0.12f;

    [Header("廢墟")]
    [Range(0f, 1f), Tooltip("持續：從天空墜落，低頻最大值（乘墜落速度比例）")]
    public float skyFallMaxLow = 0.08f;
    [Range(0f, 1f), Tooltip("持續：從天空墜落，高頻最大值（乘墜落速度比例）")]
    public float skyFallMaxHigh = 0.05f;
    [Range(0f, 1f), Tooltip("墜落中旁白出現、墜落緩速時，震動剩全速時的幾成（0.4＝四成）")]
    public float skyFallNarrationScale = 0.4f;
    [Range(0f, 1f), Tooltip("墜落震動一陣一陣起伏的幅度（以設定值為中心上下擺）：0＝固定不變（手會適應、後段感覺不到），0.6＝在 0.7～1.3 倍之間起伏")]
    public float skyFallWaveAmount = 0.6f;
    [Tooltip("墜落震動起伏一次幾秒")]
    public float skyFallWavePeriod = 1.4f;
    [Tooltip("墜落後砸地：瞬間一擊（兩顆馬達全開、不漸弱、很短），跟下面的餘震同時觸發")]
    public RumblePreset ruinsHeavyLandingHit = new RumblePreset(1.0f, 1.0f, 0.10f, false);
    [Tooltip("墜落後砸地：沉重餘震（低頻為主，慢慢退）")]
    public RumblePreset ruinsHeavyLanding = new RumblePreset(1.0f, 0.30f, 0.80f, true);
    [Tooltip("狼咬住她：牙齒咬進去那一下（高頻全開、極短、不漸弱）。★1207 跟推巨石拉開對比：咬＝尖、短、高頻；推＝沉、長、只有低頻")]
    public RumblePreset wolfBiteHit = new RumblePreset(0.60f, 1.00f, 0.08f, false);
    [Tooltip("狼咬住她：咬住後甩頭撕扯的餘震（跟上面同時觸發，較短）")]
    public RumblePreset wolfBite = new RumblePreset(0.35f, 0.50f, 0.25f, true);
    [Range(0f, 1f), Tooltip("持續：身上掛著狼時的拉扯，每隻狼的低頻")]
    public float wolvesAttachedLowPerWolf = 0.12f;
    [Range(0f, 1f), Tooltip("持續：身上掛著狼時的拉扯，低頻上限")]
    public float wolvesAttachedLowCap = 0.45f;
    [Range(0f, 1f), Tooltip("持續：巨石滾動追來，低頻最大值（越近越強）")]
    public float boulderRumbleMaxLow = 0.60f;
    [Range(0f, 1f), Tooltip("持續：巨石滾動追來，高頻最大值（越近越強）")]
    public float boulderRumbleMaxHigh = 0.15f;
    [Tooltip("巨石撞牆／撞擊")]
    public RumblePreset boulderImpact = new RumblePreset(1.0f, 0.60f, 0.60f, true);
    [Tooltip("拉桿：機關喀一聲")]
    public RumblePreset leverPull = new RumblePreset(0.40f, 0.30f, 0.15f, true);
    [Tooltip("石門打開：低沉的研磨")]
    public RumblePreset stoneDoorOpen = new RumblePreset(0.30f, 0.10f, 1.00f, true);
    [Range(0f, 1f), Tooltip("持續：推巨石的低頻，最弱（★1207 沉重、不平均的研磨：強度在最弱～最強之間不規則起伏）")]
    public float rockPushLowMin = 0f;   // ★1207 M：推巨石不震（0／0）
    [Range(0f, 1f), Tooltip("持續：推巨石的低頻，最強")]
    public float rockPushLowMax = 0f;   // ★1207 M：推巨石不震（0／0）
    [Range(0f, 1f), Tooltip("持續：推巨石的高頻（★1207 預設 0：只有低頻，跟狼咬的尖銳高頻分開）")]
    public float rockPushHigh = 0f;
    [Tooltip("推巨石研磨起伏的快慢（每秒大約起伏幾次）")]
    public float rockPushGrindRate = 1.8f;
    [Tooltip("可破壞物碎掉")]
    public RumblePreset destructibleBreak = new RumblePreset(0.50f, 0.60f, 0.20f, true);
    [Range(0f, 1f), Tooltip("持續：龍捲風／風暴轉場，低頻最大值（逐漸增強）")]
    public float tornadoMaxLow = 0.50f;
    [Range(0f, 1f), Tooltip("持續：龍捲風／風暴轉場，高頻最大值（逐漸增強）")]
    public float tornadoMaxHigh = 0.40f;
    [Tooltip("廢墟拿到光球")]
    public RumblePreset ruinsOrbCollected = new RumblePreset(0.25f, 0.10f, 0.50f, true);

    [Header("水下（水裡觸感悶，以低頻為主）")]
    [Tooltip("收集到紙條／筆記")]
    public RumblePreset noteCollected = new RumblePreset(0.15f, 0.10f, 0.30f, true);
    [Tooltip("吸收光絮補氧：緩慢湧起")]
    public RumblePreset oxygenRestore = new RumblePreset(0.40f, 0.08f, 0.60f, true);
    [Tooltip("★1208 撿到搖鈴：細碎三下（高頻為主）")]
    public RumblePreset nurseryBell = new RumblePreset(0.10f, 0.38f, 0.09f, true);
    [Tooltip("★1208 撿到音樂盒：柔的兩下")]
    public RumblePreset nurseryMusicBox = new RumblePreset(0.30f, 0.05f, 0.22f, true);
    [Tooltip("★1208 撿到奶瓶：溫的一下")]
    public RumblePreset nurseryBottle = new RumblePreset(0.28f, 0.02f, 0.32f, true);
    [Tooltip("★1208 從荒原綠洲沉進水裡：厚的一下，慢慢散掉")]
    public RumblePreset oasisDive = new RumblePreset(0.55f, 0.05f, 1.20f, true);
    [Tooltip("缺氧時心跳：每一下心跳一個脈衝，強度乘缺氧程度")]
    public RumblePreset suffocationPulse = new RumblePreset(0.42f, 0.00f, 0.14f, true);
    [Tooltip("擋路巨石移開／碎開（水中悶響）")]
    public RumblePreset barrierRockClear = new RumblePreset(0.60f, 0.10f, 0.80f, true);
    [Range(0f, 1f), Tooltip("持續：背景巨大生物經過時的深沉低鳴（低頻）")]
    public float shadowCreatureLow = 0.22f;
    [Tooltip("★1207 她跟巨獸黑影（畫面上的輪廓）距離多近才開始震（米）。邊緣從 0 開始、越近越強，疊在黑影上最強")]
    public float shadowCreatureRumbleDistance = 1f;
    [Tooltip("★1207 水下撞到石頭：極小的一下（只有撞到石頭側面或頭頂撞到；落在石頭上不算）")]
    public RumblePreset underwaterRockBump = new RumblePreset(0.30f, 0.18f, 0.12f, true);
    [Tooltip("★1207 撞石頭時往石頭方向的速度至少多少（米／秒）才震，輕輕貼著游不算")]
    public float underwaterRockBumpMinSpeed = 1.2f;
    [Tooltip("★1207 撞石頭震動的冷卻（秒），擠在岩縫裡不會一直震")]
    public float underwaterRockBumpCooldown = 0.4f;

    [Header("玻璃館")]
    [Tooltip("玻璃出現裂痕：細尖的一下")]
    public RumblePreset glassCrack = new RumblePreset(0.05f, 0.40f, 0.08f, false);
    [Tooltip("玻璃地板／平台碎裂")]
    public RumblePreset glassShatter = new RumblePreset(0.50f, 0.90f, 0.25f, true);
    [Range(0f, 1f), Tooltip("持續：踩在快裂的地板上（高頻細顫）")]
    public float crackFloorWarningHigh = 0.12f;
    [Tooltip("玻璃橋崩塌")]
    public RumblePreset glassBridgeCollapse = new RumblePreset(0.80f, 0.70f, 0.60f, true);
    [Tooltip("點燃燭火：溫暖柔和")]
    public RumblePreset candleLit = new RumblePreset(0.30f, 0.08f, 0.50f, true);
    [Tooltip("抓住鏡子箱")]
    public RumblePreset mirrorCrateGrab = new RumblePreset(0.26f, 0.20f, 0.10f, true);
    [Range(0f, 1f), Tooltip("持續：推拉鏡子箱移動時，低頻")]
    public float mirrorCrateDragLow = 0.18f;
    [Range(0f, 1f), Tooltip("持續：推拉鏡子箱移動時，高頻（玻璃感）")]
    public float mirrorCrateDragHigh = 0.18f;
    [Tooltip("鏡牆吸收演出")]
    public RumblePreset mirrorAbsorb = new RumblePreset(0.40f, 0.30f, 0.50f, true);
    [Tooltip("影子怪物撞碎玻璃")]
    public RumblePreset monsterGlassBreak = new RumblePreset(0.70f, 0.80f, 0.30f, true);
    [Tooltip("影子怪物攻擊命中她（巨爪揮中、倒數結束強制抓人）：重擊。之後 0.85 秒重生時另有一般死亡的震動")]
    public RumblePreset monsterAttackHit = new RumblePreset(1.0f, 0.80f, 0.50f, true);
    [Tooltip("書頭怪心跳：出現後到死亡前一直跳。「咚」（第一下，較重）")]
    public RumblePreset heartbeatLub = new RumblePreset(0.65f, 0.10f, 0.13f, true);
    [Tooltip("書頭怪心跳：「噠」（緊接著的第二下，較輕）")]
    public RumblePreset heartbeatDub = new RumblePreset(0.42f, 0.05f, 0.11f, true);
    [Tooltip("「咚」到「噠」隔幾秒（心跳變快時會跟著縮短，最多佔一拍的 3 成）")]
    public float heartbeatDubDelay = 0.16f;
    [Tooltip("怪物離她這麼遠（公尺，算到怪物身體邊緣）以上＝最慢的心跳")]
    public float heartbeatFarDistance = 30f;
    [Tooltip("怪物離她這麼近（公尺）以內＝最快的心跳")]
    public float heartbeatNearDistance = 4f;
    [Tooltip("最遠時每分鐘幾下")]
    public float heartbeatSlowBpm = 60f;
    [Tooltip("最近時每分鐘幾下")]
    public float heartbeatFastBpm = 150f;
    [Range(0f, 1f), Tooltip("最遠時強度剩幾成（越近越接近 1）；1＝強度不隨距離變，只有快慢變")]
    public float heartbeatFarStrength = 0.85f;
    [Tooltip("玻璃館結尾熄燈")]
    public RumblePreset glassFinale = new RumblePreset(0.40f, 0.20f, 1.00f, true);
}
