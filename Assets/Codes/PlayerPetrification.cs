using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public class PlayerPetrification : MonoBehaviour, IResettable
{
    [Header("🛡️ 測試與無敵模式 (Debug God Mode)")]
    [Tooltip("【測試專用無敵模式】：開啟後免疫所有鳥怪攻擊致死、免疫風暴石化與倒數死亡，遊戲機制與動畫正常運行。")]
    public bool godMode = false;

    [Tooltip("是否允許在測試時按 F3 鍵或 Ctrl+G 快速切換無敵模式 (方便在 Editor 或遊玩中即時測試；★1023 F10 改給「直接進結局漫畫」)")]
    public bool allowKeyboardToggle = true;

    [Tooltip("無敵模式開啟時，是否在螢幕角落顯示提示浮水印標籤")]
    public bool showOnScreenIndicator = true;

    private static bool _globalGodMode = false;
    private static PlayerPetrification _instance;

    /// <summary>
    /// 【全域無敵模式屬性】任何腳本、UI 或後台設定皆可直接讀取與切換。
    /// 開啟時自動洗清所有殘留石化與負面狀態。
    /// </summary>
    public static bool IsGodMode
    {
        get
        {
            if (_instance != null) return _instance.godMode;
            return _globalGodMode;
        }
        set
        {
            _globalGodMode = value;
            if (_instance != null)
            {
                _instance.godMode = value;
                if (value)
                {
                    _instance.ClearAllNegativeEffects();
                }
            }
        }
    }

    [Header("🎨 石化外觀與顏色微調 (可在 Inspector 自由自訂)")]
    [Tooltip("石化時的主體顏色 (點擊色盤即可自由調整深灰、淺灰、石青或岩石白)")]
    public Color petrifyColor = new Color(0.72f, 0.72f, 0.72f, 1f);

    [Tooltip("石雕立體輪廓微光強度 (0 為純平光，0.2 ~ 0.8 為立體紋理自發光，數值越大在荒原越醒目)")]
    [Range(0f, 2f)]
    public float stoneGlowIntensity = 0.4f;

    [Header("★1206 石像材質（方案 B）")]
    [Tooltip("打勾＝石化時把角色整套材質換成石像材質（霧面石頭＋顆粒），解除再原樣換回來；取消或找不到材質＝退回舊的整身染灰色")]
    public bool useStoneMaterial = true;
    [Tooltip("石像材質（拖 Assets/Resources/Petrify/momo_Stone_Mat）。留空會自己試著從 Resources/Petrify/momo_Stone_Mat 載入")]
    public Material stoneMaterial;

    [Header("⏱️ 石化機制數值調整")]
    [Tooltip("被石化幾次會觸發死亡重生？(預設 4；★1206 改 4：畫面四角各結一次霜，四角滿＝重生，見 BraceFrostFX)")]
    [Range(1, 10)]
    public int maxPetrifyCount = 4;

    [Tooltip("每次石化持續時間 (秒，預設 2.5)。★1206 下面「風停才解除」打勾時只在找不到陣風系統時才用這個秒數")]
    [Range(0.5f, 10f)]
    public float petrifyDuration = 2.5f;

    [Tooltip("★1206 打勾＝被狂風石化後，要等這陣風停了、再過 unpetrifyAfterWindDelay 秒才解除；取消＝照舊固定 petrifyDuration 秒")]
    public bool unpetrifyAfterWindStops = true;
    [Tooltip("★1206 風停之後再過幾秒解除石化")]
    [Range(0f, 5f)]
    public float unpetrifyAfterWindDelay = 0.5f;
    [Tooltip("★1206 保險：等風停最多等幾秒（陣風系統卡住時不會永遠石化）")]
    public float maxWaitForWindStopSeconds = 10f;

    [Tooltip("解除石化後，給予玩家移動避難的免疫時間 (秒，預設 2.5)。\n★1207 原本 5：風停 0.5 秒後解除、3 秒後下一陣風就來，免疫還沒過，每陣風又只試一次石化 → 石化後的下一陣風永遠只推不石化。\n要小於 pauseDuration − unpetrifyAfterWindDelay（3.5 − 0.5 ＝ 3 秒）下一陣風才會照常石化")]
    [Range(0f, 10f)]
    public float unpetrifyGraceDuration = 2.5f;   // ★1207 5 → 2.5

    [Tooltip("開局／重生／場景重置後的免疫時間 (秒，預設 5)。\n重生完剛好遇到吹風的話，沒有這段保護會一重生就直接被石化。\n風一波最多吹 2.5 秒，5 秒蓋得過去；重生時剛好在停風期的話會花掉一部分，不夠再往上加")]
    [Range(0f, 10f)]
    [UnityEngine.Serialization.FormerlySerializedAs("respawnGracePeriod")]   // ★1206 prefab 存的是舊欄位名，沒有這行舊值讀不到
    public float respawnGraceDuration = 5.0f;

    [Header("🏜️ 關卡限制 (Allowed Scenes)")]
    [Tooltip("允許石化的關卡名稱關鍵字 (預設只有荒原；廢墟／玻璃管／水下等其他關卡按 ⬇/S 不會石化，風暴也石化不了)")]
    public string[] allowedSceneKeywords = { "desert", "荒漠", "荒原" };

    [Header("🧎 主動石化（企劃定案：按住不放＝抗風抗鳥，但不能動）")]
    [Tooltip("按住 ⬇ 或 S 主動石化硬撐：風暴吹不動、鳥啄不死，但完全不能動；放開立刻解除")]
    public bool holdToPetrify = true;

    [Tooltip("主動石化的按鍵（↓ 方向鍵恆定支援，這裡設第二顆鍵）")]
    public KeyCode braceKey = KeyCode.S;

    [Header("⏳ ★1125 硬撐冷卻（只管主動硬撐，風暴被動石化不受影響）")]
    [Tooltip("打勾＝主動硬撐用完要冷卻：放開 S（硬撐結束）後能量歸零，靠「實際走路」把能量走滿才能再硬撐。取消＝回到原本（隨時可以硬撐）")]
    public bool braceCooldownEnabled = true;
    [Tooltip("★1125 冷卻 CD：要「走路」走滿幾秒才充滿。只算落地、沒石化、沒被演出鎖住、而且有按左右鍵時『往按的方向』真的有走出去的時間，被風吹退、原地踏步不算")]
    [Min(0.1f)]
    // ★1205 試玩回饋：7 秒不夠用。荒原後段沒掩體，風週期 7.5 秒（吹 3、停 4.5），放開 S 後只剩不到 4.5 秒能走路充能，
    //   7 秒永遠趕不上下一陣風（只能隔一陣撐一次、三陣就石化三次死）。模擬 135～270 公尺空地：7／6／5 秒過關率約 9%，
    //   4 秒約 84%，3.5 秒約 100%（反應慢的玩家約 94%）。團隊定案取 6：試玩發現荒原後段沒有石化區（x122 以後風只推不石化），4～5 秒都太簡單，連石化功能都用不到。
    //   ★1207 後段改成也會石化（WindGustSystem 全域推力那裡一併試石化），冷卻 4.3 秒；後段沒有掩體，難度要重新試玩確認。
    public float braceRechargeWalkSeconds = 4.3f;   // 2026-12-06 改 4 秒；2026-12-07 試過 5、4、4.5、4.1 秒，定 4.3 秒（後段已改成會石化）

    private float _braceCharge = 1f;          // 0～1，1＝可以硬撐
    private bool _braceDeniedHold = false;    // 這一次按住 S 已經被拒絕過（放開前就算冷卻好了也不會自己石化，要重新按）
    private float _rechargeLastX = float.NaN; // 上一幀的 x（算實際走的距離）
    private float _lastGroundedTime = -99f;   // 地面偵測走路時偶爾會閃一下，給 0.12 秒寬限

    /// <summary>硬撐能量 0～1（1＝就緒）。冷卻沒開時永遠 1。</summary>
    public float BraceCharge01 => braceCooldownEnabled ? _braceCharge : 1f;
    /// <summary>現在能不能開始硬撐（冷卻好了）。</summary>
    public bool BraceReady => !braceCooldownEnabled || _braceCharge >= 1f;
    /// <summary>給頭上圖示（PetrifyCooldownIcon）讀的靜態入口；場景裡沒有玩家時就當就緒。</summary>
    public static float CurrentBraceCharge01 => _instance != null ? _instance.BraceCharge01 : 1f;
    public static bool CurrentBraceReady => _instance == null || _instance.BraceReady;
    public static bool CurrentIsBracing => _instance != null && _instance._bracing;
    /// <summary>冷卻機制是否生效（硬撐功能開著、冷卻也開著）；關掉＝頭上圖示不顯示。</summary>
    public static bool CurrentCooldownActive => _instance != null && _instance.holdToPetrify && _instance.braceCooldownEnabled;

    [Header("🎵 石化與解石音效 (Petrification SFX)")]
    [Tooltip("主角被石化時播放的音效 (例如 石化.mp3)")]
    public AudioClip petrifySFX;
    [Tooltip("主角解除石化恢復行動時播放的音效 (例如 解除石化.mp3)")]
    public AudioClip unpetrifySFX;
    [Range(0f, 1f)]
    public float sfxVolume = 0.9f;

    [Header("狀態監控")]
    public int currentPetrifyCount = 0;
    public bool isPetrified = false;
    private float graceTimer = 0f;
    private bool _bracing = false;   // 目前的石化是玩家主動按出來的
    /// <summary>目前的石化是玩家自己按住 ⬇/S 硬撐出來的（重生守護不該把它清掉）。</summary>
    public bool IsBracing => _bracing;

    // 關卡把關的快取（記住上次判斷過的場景名字，換場景自動重算，免得每幀跑整串關鍵字比對）
    private string _allowedSceneCheckedName = null;
    private bool _allowedSceneCached = false;

    private PlayerMovement playerMovement;
    private PlayerRespawnSystem respawnSystem;
    private Rigidbody rb;
    private Animator animator;

    // 快取原本的 Renderer 與顏色，用於解除石化時復原
    private Dictionary<Renderer, Color> originalColors = new Dictionary<Renderer, Color>();

    private void Awake()
    {
        _instance = this;
        if (_globalGodMode) godMode = true;
    }

    private void OnEnable()
    {
        _instance = this;
        if (godMode) _globalGodMode = true;
        if (isPetrified && Application.isPlaying) ApplyPetrifyVisual(true);   // ★1206 OnDisable 會還原材質，重新啟用時若仍在石化就換回石像
    }

    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
        RestoreStoneSwap();   // ★1206 別把石像外觀帶進下一個場景
        StopPetrifySfx(true);
    }

    private void OnDisable()
    {
        EndPetrifyFall(false);   // ★1207
        RestoreStoneSwap();   // ★1206 玩家被關掉（場景切換／重生隱藏）時一律換回原材質
        StopPetrifySfx(true);
    }

    // ★1207 石化音效：只在「石化期間」響。石化.mp3 很長，原本丟進全域 SFX 一播就播到底；
    //   現在用專屬的 AudioSource，石化一結束（放開／風停解除／重生／換場景）就淡出停掉。
    private AudioSource _petrifyAudio;
    private Coroutine _petrifyFade;
    [Tooltip("★1207 石化結束時，石化音效淡出的秒數")]
    public float petrifySfxFadeOut = 0.15f;

    private void PlayPetrifySfx()
    {
        if (petrifySFX == null) return;
        StopPetrifySfx(true);
        if (_petrifyAudio == null)
        {
            _petrifyAudio = gameObject.AddComponent<AudioSource>();
            _petrifyAudio.playOnAwake = false;
            _petrifyAudio.loop = false;
            _petrifyAudio.spatialBlend = 0f;   // 2D，跟原本全域 SFX 一樣
        }
        _petrifyAudio.clip = petrifySFX;
        _petrifyAudio.volume = Mathf.Clamp01(AudioManager.ScaleSfx(sfxVolume));
        _petrifyAudio.Play();
    }

    /// <summary>石化結束就停掉石化音效。immediate＝馬上停（重生、關閉物件）；否則淡出。</summary>
    private void StopPetrifySfx(bool immediate)
    {
        if (_petrifyFade != null) { StopCoroutine(_petrifyFade); _petrifyFade = null; }
        if (_petrifyAudio == null || !_petrifyAudio.isPlaying) return;
        if (immediate || petrifySfxFadeOut <= 0.01f || !isActiveAndEnabled) { _petrifyAudio.Stop(); return; }
        _petrifyFade = StartCoroutine(FadeOutPetrifySfx());
    }

    private IEnumerator FadeOutPetrifySfx()
    {
        float v0 = _petrifyAudio.volume;
        for (float t = 0f; t < petrifySfxFadeOut; t += Time.unscaledDeltaTime)
        {
            if (_petrifyAudio == null) yield break;
            _petrifyAudio.volume = v0 * (1f - t / petrifySfxFadeOut);
            yield return null;
        }
        if (_petrifyAudio != null) { _petrifyAudio.Stop(); _petrifyAudio.volume = v0; }
        _petrifyFade = null;
    }

    /// <summary>
    /// 【關卡把關】這一關能不能石化？只有場景名稱對得上 allowedSceneKeywords 的關卡才算（＝荒原）。
    /// 玩家 prefab 是全關卡共用的，這個元件在哪一關都會跟著上場；
    /// 靠「在場景檔裡手動把元件刪掉」擋不住（WindGustSystem 找不到還會自動補掛回去），
    /// 所以改由這裡統一判斷：非荒原 → 主動石化與被動石化一律不成立。
    /// 結果依場景快取，換場景自動重算。
    /// </summary>
    public bool IsPetrifyAllowedInCurrentScene()
    {
        string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        if (sceneName == _allowedSceneCheckedName) return _allowedSceneCached;

        _allowedSceneCheckedName = sceneName;
        _allowedSceneCached = false;

        if (allowedSceneKeywords != null)
        {
            string lower = sceneName.ToLower();
            foreach (var keyword in allowedSceneKeywords)
            {
                if (string.IsNullOrEmpty(keyword)) continue;
                if (lower.Contains(keyword.ToLower()))
                {
                    _allowedSceneCached = true;
                    break;
                }
            }
        }
        return _allowedSceneCached;
    }

    /// <summary>
    /// 【給外部用】補一段石化免疫時間。目前用在假掩體碎在玩家頭上的時候——
    /// 碎裂跟失去掩體保護是同一幀，不給緩衝的話她會在石柱爆開的當下直接變石頭、反應時間 0。
    /// 只會延長不會縮短：已經有更長的免疫時間就不動它（例如剛重生完的 5 秒）。
    /// </summary>
    public void GrantGrace(float seconds)
    {
        if (seconds <= 0f) return;
        if (seconds > graceTimer) graceTimer = seconds;
    }

    private void Start()
    {
        EnsureComponents();
        CacheOriginalRenderers();

        // 開局強制完全清除任何殘留的石化、動作停用與動畫凍結，並給予短暫開局免疫（respawnGraceDuration，預設 0.5 秒）
        ClearAllNegativeEffects();

        if (!IsPetrifyAllowedInCurrentScene())
        {
            Debug.Log($"🪨【石化系統】目前關卡 [{UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}] 不在允許清單內，石化（主動與被動）全程停用。");
        }
    }

    /// <summary>
    /// 安全檢索所有核心組件 (相容跨層級與 Prefab 子物件結構)
    /// </summary>
    private void EnsureComponents()
    {
        if (playerMovement == null)
        {
            playerMovement = GetComponent<PlayerMovement>();
            if (playerMovement == null) playerMovement = GetComponentInParent<PlayerMovement>();
            if (playerMovement == null) playerMovement = GetComponentInChildren<PlayerMovement>();
        }

        if (respawnSystem == null)
        {
            respawnSystem = GetComponent<PlayerRespawnSystem>();
            if (respawnSystem == null) respawnSystem = GetComponentInParent<PlayerRespawnSystem>();
            if (respawnSystem == null) respawnSystem = FindFirstObjectByType<PlayerRespawnSystem>();
        }

        if (rb == null)
        {
            rb = GetComponent<Rigidbody>();
            if (rb == null) rb = GetComponentInParent<Rigidbody>();
            if (rb == null) rb = GetComponentInChildren<Rigidbody>();
        }

        if (animator == null && playerMovement != null)
        {
            animator = playerMovement.animator;
        }
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
            if (animator == null) animator = GetComponentInParent<Animator>();
        }

#if UNITY_EDITOR
        if (petrifySFX == null)
        {
            petrifySFX = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Music/荒漠/石化.mp3");
        }
        if (unpetrifySFX == null)
        {
            unpetrifySFX = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Music/荒漠/解除石化.mp3");
        }
#endif
    }

    private void Update()
    {
        // 1. 快捷鍵切換無敵模式 (F3 或 Ctrl+G)　★1023 原本 F10，跟測試鍵「F10 直接進結局漫畫」撞在一起，改 F3
        //    ★1016 正式打包版只有在遊戲旁邊放了測試檔（TesterMode）才按得出來；編輯器與 Development Build 照舊
        if (allowKeyboardToggle && (TesterMode.Enabled || DemoMode.Unlocked) && (Input.GetKeyDown(KeyCode.F3) || (Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.G))))
        {
            IsGodMode = !IsGodMode;
            Debug.LogWarning($"🛡️【無敵模式】已{(IsGodMode ? "<color=green>【開啟】</color>" : "<color=red>【關閉】</color>")}！(測試專用：免疫鳥怪撞擊與風暴石化，關卡機制正常運作)");
        }

        // 2. 同步 Inspector 開關與全域狀態
        if (godMode != _globalGodMode)
        {
            _globalGodMode = godMode;
            if (godMode) ClearAllNegativeEffects();
        }

        if (graceTimer > 0f)
        {
            graceTimer -= Time.deltaTime;
        }

        // 3. 主動石化：按住 ⬇/S 變成石頭（抗風抗鳥、不能動）；放開立刻解除
        //    ★只有荒原吃這套；其他關卡的 ⬇/S 交還給移動系統（水下下潛等），這裡完全不攔。
        //    ★1023 荒原要先拿到光球才能硬撐（DesertOrbDirector）：拿到之前按 S 沒有作用，風只能靠岩柱躲。
        if (holdToPetrify && IsPetrifyAllowedInCurrentScene() && DesertOrbDirector.BraceAllowed)
        {
            bool holding = Input.GetKey(braceKey) || Input.GetKey(KeyCode.DownArrow) || PadInput.BraceHeld;   // ★1205 手把改成 B（原本搖桿往下）
            if (!holding) _braceDeniedHold = false;
            if (holding && !isPetrified)
            {
                EnsureComponents();
                bool canBrace = playerMovement != null
                    && playerMovement.enabled
                    && playerMovement.isGrounded
                    && !playerMovement.isUnderwater
                    && !playerMovement.isCutsceneFrozen
                    && !PlayerMovement.IsHardCutsceneLocked
                    && !PlayerRespawnSystem.IsAnyRespawning;
                if (canBrace && BraceReady && !_braceDeniedHold) BeginBrace();
                else if (!BraceReady && !_braceDeniedHold && playerMovement != null
                         && !playerMovement.isUnderwater && !playerMovement.isCutsceneFrozen
                         && !PlayerMovement.IsHardCutsceneLocked)
                {
                    // ★1125 冷卻中按 S：不石化，圖示抖一下＋輕輕悶響，每次按下只提示一次（按著不放不會一直吵）
                    _braceDeniedHold = true;
                    Debug.Log($"⏳【石化系統】硬撐冷卻中（能量 {_braceCharge * 100f:F0}%）：按 S 沒有作用，要繼續走路把能量走滿。");
                    PetrifyCooldownIcon.NotifyDenied();
                    PadRumble.Play(PadRumble.Settings.braceDenied);   // ★1207 手把震動：冷卻中按 S 沒作用
                }
            }
            else if (!holding && isPetrified && _bracing)
            {
                EndBrace();
            }
        }
        else if (_bracing)
        {
            // 保險絲：硬撐到一半 holdToPetrify 被關掉、或關卡清單被改掉時，
            // 立刻放人，不能讓玩家永遠卡在石頭裡。
            EndBrace();
        }

        // 4. ★1125 硬撐冷卻：靠走路充能
        UpdateBraceRecharge();
    }

    /// <summary>
    /// ★1125 冷卻充能：累計「她實際走出去的水平距離」。
    /// 條件：冷卻開著、還沒滿、沒石化、落地（0.12 秒寬限）、沒被演出／重生鎖住、有按左右鍵，
    /// 而且位移方向跟按的方向一致（被風吹退、被推開都不算）；單幀位移太大（傳送、重生）直接丟掉。
    /// 被動風暴石化不碰這個能量。
    /// </summary>
    private void UpdateBraceRecharge()
    {
        float x = transform.position.x;
        float signedDx = float.IsNaN(_rechargeLastX) ? 0f : x - _rechargeLastX;
        _rechargeLastX = x;

        if (playerMovement != null && playerMovement.isGrounded) _lastGroundedTime = Time.time;
        if (!braceCooldownEnabled || _braceCharge >= 1f) return;
        if (braceRechargeWalkSeconds <= 0.01f) { _braceCharge = 1f; return; }

        float dt = Time.deltaTime;
        if (dt <= 0f || playerMovement == null) return;
        if (isPetrified || !playerMovement.enabled || playerMovement.isCutsceneFrozen || playerMovement.IsControlLocked
            || PlayerMovement.IsHardCutsceneLocked || PlayerRespawnSystem.IsAnyRespawning) return;
        if (Time.time - _lastGroundedTime > 0.12f) return;

        float input = playerMovement.CurrentMoveInput;
        if (Mathf.Abs(input) < 0.05f) return;
        if (signedDx * Mathf.Sign(input) <= 0f) return;          // 沒往按的方向走（被風吹退、原地踏步）
        if (Mathf.Abs(signedDx) / dt > 20f) return;              // 傳送／重生瞬移

        _braceCharge = Mathf.Min(1f, _braceCharge + dt / braceRechargeWalkSeconds);
        if (_braceCharge >= 1f) Debug.Log("⏳【石化系統】硬撐能量充滿，可以再硬撐了。");
    }

    /// <summary>玩家按住 ⬇/S：主動石化硬撐（不計次、不會因此死亡）。</summary>
    private void BeginBrace()
    {
        if (isPetrified) return;
        _bracing = true;
        isPetrified = true;
        Debug.Log("🪨【石化系統】主動石化：她把自己變成石頭，硬撐過去（放開 ⬇/S 解除）。");
        PadRumble.Play(PadRumble.Settings.braceStart);   // ★1207 手把震動：石頭合上的一下

        if (playerMovement != null) playerMovement.enabled = false;
        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
        }
        if (animator != null) animator.speed = 0f;
        ApplyPetrifyVisual(true);

        // ★1207 主動硬撐只能在地上開始（canBrace 要 isGrounded），一律原地石化、不跑落地漂移。
        //   原本也跑 AirbornePetrifyDrift，荒原後段站在岩柱上時 SweepTest 掃不到貼著腳的平台，石像會穿過平台掉下去。

        PlayPetrifySfx();
    }

    /// <summary>放開 ⬇/S：解除主動石化，立即恢復行動。</summary>
    private void EndBrace()
    {
        if (!isPetrified || !_bracing) return;
        _bracing = false;
        isPetrified = false;
        graceTimer = 0.3f;
        PadRumble.Play(PadRumble.Settings.braceEnd);   // ★1207 手把震動：放開 S 解除

        // ★1125 硬撐結束＝開始冷卻：能量歸零，要走路才充得回來
        if (braceCooldownEnabled)
        {
            _braceCharge = 0f;
            _rechargeLastX = transform.position.x;
            Debug.Log($"⏳【石化系統】硬撐結束，開始冷卻：要走路走滿 {braceRechargeWalkSeconds:F1} 秒才能再硬撐。");
        }

        StopPetrifySfx(false);   // ★1207 放開＝石化音效跟著收掉
        if (unpetrifySFX != null)
        {
            if (AudioManager.Instance != null) AudioManager.Instance.PlaySFX(unpetrifySFX, sfxVolume);
            else AudioSource.PlayClipAtPoint(unpetrifySFX, transform.position, AudioManager.ScaleSfx(sfxVolume));
        }

        // ★這裡無條件解鎖是安全的，別加「演出中就不要解鎖」的保護，會把玩家鎖死在石頭裡。
        //   理由：playerMovement.enabled 與 rb.isKinematic 全專案只有 BeginBrace/Petrify 會關，
        //   演出與重生鎖玩家一律是用 playerMovement.isCutsceneFrozen（文字卡、鏡牆、怪物特寫、
        //   PlayerRespawnSystem 都查過了，沒有人動 enabled/isKinematic）。
        //   所以這三行只是還原自己剛剛關掉的東西，isCutsceneFrozen 還立著，演出照樣鎖得住玩家。
        if (rb != null) rb.isKinematic = false;
        if (playerMovement != null) playerMovement.enabled = true;
        if (animator != null) animator.speed = 1f;
        ApplyPetrifyVisual(false);
    }

    private void OnGUI()
    {
        if (showOnScreenIndicator && IsGodMode)
        {
            GUIStyle style = new GUIStyle(GUI.skin.box);
            style.fontSize = 13;
            style.fontStyle = FontStyle.Bold;
            style.normal.textColor = Color.yellow;
            style.alignment = TextAnchor.MiddleCenter;
            
            // 螢幕右上角半透明浮水印標籤
            GUI.Box(new Rect(Screen.width - 240, 10, 230, 32), "🛡️ GOD MODE: ON (F3 切換)", style);
        }
    }

    /// <summary>
    /// 快取角色原本的顏色，解除石化時刷回去。
    ///
    /// ⚠️【要加第二個材質之前先讀這裡】
    /// 這個字典是「一個 Renderer 記一個顏色」，但 ApplyPetrifyVisual 是「一個 Renderer 底下每個材質都塗」。
    /// 現在剛好沒事，因為角色的兩個 Renderer 各只有 1 個材質（Assets/Models/momo_Mat.mat）。
    /// 哪天美術把眼睛／衣服拆成第二個材質，石化解除後所有材質會被刷成同一個顏色——
    /// 而且只有石化過才會錯、重開遊戲又好了，這種 bug 超難查。
    /// 真的要加材質的話，這裡要先改成「Renderer → 每個材質各自的原始狀態」：
    ///     private struct MatState { public Color baseColor; public Color emission; public bool hadEmissionKeyword; }
    ///     private Dictionary&lt;Renderer, MatState[]&gt; originalStates;
    /// </summary>
    private void CacheOriginalRenderers()
    {
        originalColors.Clear();
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        foreach (var r in renderers)
        {
            if (r is SpriteRenderer sr)
            {
                originalColors[sr] = sr.color;
            }
            else
            {
                if (r.sharedMaterial != null && r.sharedMaterial.HasProperty("_Color"))
                {
                    originalColors[r] = r.sharedMaterial.color;
                }
                else
                {
                    originalColors[r] = Color.white;
                }
            }
        }
    }

    /// <summary>
    /// 觸發石化 (嚴格單次觸發，免疫期或已石化狀態下絕不重複播放音效)
    /// </summary>
    public void Petrify()
    {
        // ★【關卡把關】非荒原一律不石化。擋在最前面，連音效與計次都不會發生。
        if (!IsPetrifyAllowedInCurrentScene()) return;

        EnsureComponents();

        // ★【無敵模式】：免疫石化與倒數死亡，機制正常運行
        if (IsGodMode)
        {
            Debug.Log("🛡️【無敵模式】玩家受到石化判定，但因處於無敵模式，免疫石化與死亡！");
            return;
        }

        // 若處於免疫保護期內，不執行石化
        if (graceTimer > 0f) return;

        // 全域重生防護：重生期間不允許重複石化
        if (PlayerRespawnSystem.IsAnyRespawning) return;

        if (isPetrified) return;

        // ★1206 空中被石化要落地：不再看 isGrounded（起跳那幾幀還沒更新、會誤判成在地上而釘在半空），
        //   一律交給 AirbornePetrifyDrift 自己往下找地面；本來就站在地上的話第一步就判定落地，什麼都不動
        //   （★1207 找地面改用射線，貼著岩柱平台也找得到，不會再穿下去）。
        bool wasAirborne = playerMovement == null || !playerMovement.isUnderwater;

        isPetrified = true;
        currentPetrifyCount++;
        Debug.LogWarning($"🔊【石化系統】主角被石化！播放石化音效 (次數：{currentPetrifyCount}/{maxPetrifyCount})");
        // ★1207 手把震動：被風石化；最後一次（要死了）震得最重
        PadRumble.Play(currentPetrifyCount >= maxPetrifyCount ? PadRumble.Settings.windPetrifyFinal : PadRumble.Settings.windPetrify);

        // 停止角色動作與物理
        if (playerMovement != null) playerMovement.enabled = false;
        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
        }

        // 暫停動畫
        if (animator != null)
        {
            animator.speed = 0f;
        }

        // 視覺變色 (全黑/石化灰)
        ApplyPetrifyVisual(true);

        // 進入石化瞬間開始播石化音效；石化結束（Unpetrify／重生）就停（★1207）
        PlayPetrifySfx();

        // ★1018 空中被石化：變成一塊會被風吹的石頭，往下風（逆著她前進的方向）飄一小段、同時往下掉，落地就停。
        //   原本是直接釘在半空中不動，等石化結束才掉下來，看起來很假。
        if (wasAirborne && airbornePetrifyWindDrift && rb != null)
        {
            StartCoroutine(AirbornePetrifyDrift());
        }

        // 檢查是否達到最大次數（★1206 預設 4）
        if (currentPetrifyCount >= maxPetrifyCount)
        {
            StartCoroutine(DeathSequence());
        }
        else
        {
            StartCoroutine(UnpetrifySequence());
        }
    }

    [Header("★1018／1206 空中被石化：石像垂直落到地面")]
    [Tooltip("打勾＝跳起來被石化時，不再釘在半空，而是像一塊石頭被風吹著往下風飄一小段、同時往下掉到地面。取消＝照舊（釘在原地）")]
    public bool airbornePetrifyWindDrift = true;
    [Tooltip("★1206 取消（預設）＝石像純垂直落到地面；打勾＝照舊被風往下風吹一小段")]
    public bool airborneDriftHorizontal = false;
    [Tooltip("剛被石化那一刻被風吹的初速 (公尺/秒)；只在上面打勾時有用")]
    public float airborneDriftStartSpeed = 4f;
    [Tooltip("風速衰減率 (每秒)。總位移 ≈ 初速 ÷ 衰減率。4 ÷ 2 ＝ 最多飄約 2 公尺")]
    public float airborneDriftDecay = 2f;
    [Tooltip("石頭往下掉的最高速度 (公尺/秒)")]
    public float airborneFallMaxSpeed = 18f;
    [Tooltip("★1207 打勾（預設）＝空中被石化時用真的物理往下掉（重力＋碰撞），不會穿過地面；取消＝舊的自己搬位置（會被風吹一小段，但偶爾穿地）")]
    public bool airbornePhysicsFall = true;

    private bool _petrifyFallActive;
    private RigidbodyConstraints _petrifyFallSavedConstraints;

    /// <summary>
    /// ★1207 空中被石化：用真的物理往下掉（重力＋碰撞），撞到地面停穩才固定成石像。
    /// 原本是 kinematic 自己搬位置、靠射線／SweepTest 找地面，只要漏判一次就整個穿過地面掉進 DeathZone
    /// （12/7 log：從岩柱掩體出來在空中被石化，石像一路掉到 y -11 碰到 DeathZone）。
    /// 碰撞交給物理引擎，跟她平常站在地上是同一套，不會再穿。左右鎖住，只會垂直落下。
    /// 本來就站在地上：維持 kinematic 原地石化，什麼都不動。
    /// </summary>
    /// <summary>★1207 腳底往下 maxDist 米內有沒有實體地面（略過自己與觸發區）。</summary>
    private bool HasSolidGroundBelow(float maxDist)
    {
        if (playerMovement != null && playerMovement.isGrounded) return true;
        Collider own = null;
        foreach (Collider c in GetComponentsInChildren<Collider>())
        {
            if (c == null || c.isTrigger || !c.enabled) continue;
            if (own == null || c.bounds.size.y > own.bounds.size.y) own = c;
        }
        Vector3 origin = own != null ? new Vector3(own.bounds.center.x, own.bounds.min.y + 0.1f, own.bounds.center.z)
                                     : transform.position;
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 0.1f + maxDist, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider h = hits[i].collider;
            if (h == null || h.transform.IsChildOf(transform)) continue;
            return true;
        }
        return false;
    }

    private IEnumerator AirbornePetrifyDrift()
    {
        if (!airbornePhysicsFall) { yield return StartCoroutine(AirbornePetrifyDriftKinematic()); yield break; }
        if (rb == null || TryGetGroundGap(0.05f, out _)) yield break;   // 已經在地上：原地石化

        _petrifyFallSavedConstraints = rb.constraints;
        _petrifyFallActive = true;
        rb.isKinematic = false;
        rb.useGravity = true;
        rb.constraints = _petrifyFallSavedConstraints | RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezeRotation;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        WaitForFixedUpdate wait = new WaitForFixedUpdate();
        int restingSteps = 0;
        float elapsed = 0f;
        while (_petrifyFallActive && isPetrified && rb != null && !rb.isKinematic)
        {
            yield return wait;
            if (!_petrifyFallActive || rb == null) yield break;
            elapsed += Time.fixedDeltaTime;
            Vector3 v = rb.linearVelocity;
            if (v.y < -airborneFallMaxSpeed) { v.y = -airborneFallMaxSpeed; rb.linearVelocity = v; }
            restingSteps = v.y > -0.05f ? restingSteps + 1 : 0;   // 被地面擋住、不再往下掉
            if (restingSteps >= 3 || elapsed > 5f) break;          // 5 秒保險：掉進坑裡由 DeathZone 接手
        }
        EndPetrifyFall(true);
    }

    /// <summary>★1207 結束物理下落：還原剛體限制；freeze＝仍在石化中就把她固定在落地的位置。</summary>
    private void EndPetrifyFall(bool freeze)
    {
        if (!_petrifyFallActive) return;
        _petrifyFallActive = false;
        if (rb == null) return;
        rb.constraints = _petrifyFallSavedConstraints;
        if (freeze && isPetrified)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
        }
    }

    /// <summary>
    /// ★1018 舊版空中石化漂移（airbornePhysicsFall 取消時才用）。石化時剛體是 kinematic，這裡自己每個物理步移動：
    /// 水平＝風向 × 衰減的速度；垂直＝重力。每一步先找地面，撞到就停。射線／SweepTest 漏判時會穿過地面，所以預設不用。
    /// </summary>
    private IEnumerator AirbornePetrifyDriftKinematic()
    {
        // 風向：優先用陣風系統（石化多半就是被風吹出來的）；沒有就往她背後
        float dirX = 0f;
        WindGustSystem wind = WindGustSystem.Instance;
        if (wind != null) dirX = wind.WindDirectionX;
        if (Mathf.Abs(dirX) < 0.01f && playerMovement != null)
            dirX = -Mathf.Sign(Mathf.Abs(playerMovement.FacingDirection.x) > 0.01f ? playerMovement.FacingDirection.x : 1f);
        dirX = dirX >= 0f ? 1f : -1f;

        float vx = airborneDriftHorizontal ? dirX * Mathf.Max(0f, airborneDriftStartSpeed) : 0f;
        float vy = 0f;
        bool landed = false;
        WaitForFixedUpdate wait = new WaitForFixedUpdate();

        // ★1206 第 4 次石化會接著重生漸黑：漸黑期間也要繼續掉，不能整段掛在半空。
        //   重生把她傳送走（位置一下跳很遠）或解除 kinematic 就停手，交還給重生系統。
        Vector3 lastPos = rb != null ? rb.position : Vector3.zero;
        while (isPetrified && rb != null && rb.isKinematic)
        {
            float dt = Time.fixedDeltaTime;
            Vector3 pos = rb.position;
            if ((pos - lastPos).sqrMagnitude > 4f) yield break;   // 被傳送了

            // ★1207 站在地上被石化：腳底已經貼著地面時 SweepTest 掃不到（起點就在接觸中），她會一路穿下去。
            //   先用射線確認腳底下 0.25 米內有實體地面，有就直接算落地、一步都不往下掉。
            if (!landed && vy > -0.5f && HasSolidGroundBelow(0.25f)) { landed = true; vx = 0f; }

            if (!landed)
            {
                vy = Mathf.Max(-airborneFallMaxSpeed, vy + Physics.gravity.y * dt);

                // 垂直：先找地面，撞到就落地。
                // ★1207 SweepTest 掃不到「已經貼著／稍微陷進去」的碰撞體（站在岩柱上就是這樣），只靠它會穿過平台掉下去；
                //   先用跟 PlayerMovement.CheckGrounded 一樣的「從身體中心往下打射線」找地面，SweepTest 只當備援。
                float dy = vy * dt;
                if (dy < 0f && TryGetGroundGap(-dy + 0.02f, out float gap))
                {
                    pos.y -= Mathf.Max(0f, gap - 0.01f);
                    landed = true;
                    vx = 0f;
                }
                else if (dy < 0f && rb.SweepTest(Vector3.down, out RaycastHit downHit, -dy + 0.02f, QueryTriggerInteraction.Ignore))
                {
                    pos.y -= Mathf.Max(0f, downHit.distance - 0.01f);
                    landed = true;
                    vx = 0f;
                }
                else pos.y += dy;

                // 水平：被牆／石頭擋住就停
                float dx = vx * dt;
                if (Mathf.Abs(dx) > 0.0001f)
                {
                    Vector3 hdir = new Vector3(Mathf.Sign(dx), 0f, 0f);
                    if (rb.SweepTest(hdir, out RaycastHit sideHit, Mathf.Abs(dx) + 0.02f, QueryTriggerInteraction.Ignore))
                    {
                        pos.x += hdir.x * Mathf.Max(0f, sideHit.distance - 0.01f);
                        vx = 0f;
                    }
                    else pos.x += dx;
                }
                vx *= Mathf.Exp(-Mathf.Max(0.1f, airborneDriftDecay) * dt);   // 指數衰減：總位移 ≈ 初速 ÷ 衰減率
                rb.MovePosition(pos);
                lastPos = pos;
            }
            else lastPos = rb.position;
            yield return wait;
        }
    }

    private Collider _bodyCollider;

    /// <summary>
    /// ★1207 腳底到地面的距離（gap，可能是負的＝已經陷進去一點）。gap ≤ maxDrop 才回傳 true。
    /// 跟 PlayerMovement.CheckGrounded 一樣從身體中心（中央、左右腳邊）往下打射線，射線起點在平台上方，貼著平台也打得到。
    /// </summary>
    private bool TryGetGroundGap(float maxDrop, out float gap)
    {
        gap = 0f;
        if (_bodyCollider == null)
        {
            Transform root = rb != null ? rb.transform : transform;
            _bodyCollider = root.GetComponent<Collider>();
            if (_bodyCollider == null || _bodyCollider.isTrigger)
            {
                _bodyCollider = null;
                foreach (var c in root.GetComponentsInChildren<Collider>())
                    if (!c.isTrigger) { _bodyCollider = c; break; }
            }
            if (_bodyCollider == null) return false;
        }

        Bounds b = _bodyCollider.bounds;
        float ext = b.extents.y;
        float sideX = b.extents.x * 0.75f;
        int mask = ~0;   // 所有圖層都算地面（自己的碰撞框下面會跳過），不會因為地面放在 Ignore Raycast 圖層又退回 SweepTest 沉下去
        Transform self = rb != null ? rb.transform : transform;
        bool found = false;
        float best = float.MaxValue;
        for (int i = -1; i <= 1; i++)
        {
            Vector3 origin = b.center + Vector3.right * (sideX * i);
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, ext + maxDrop, mask, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(self)) continue;
                if (h.distance < best) { best = h.distance; found = true; }
            }
        }
        if (!found) return false;
        gap = best - ext;
        return gap <= maxDrop;
    }

    private IEnumerator UnpetrifySequence()
    {
        // ★1206 被狂風石化：等這陣風停了、再過 unpetrifyAfterWindDelay 秒才解除（沒有陣風系統＝照舊固定秒數）
        WindGustSystem wind = WindGustSystem.Instance;
        if (unpetrifyAfterWindStops && wind != null)
        {
            float waited = 0f;
            while (wind != null && wind.IsPushActive && waited < maxWaitForWindStopSeconds)
            {
                waited += Time.deltaTime;
                yield return null;
            }
            yield return new WaitForSeconds(unpetrifyAfterWindDelay);
        }
        else
        {
            yield return new WaitForSeconds(petrifyDuration);
        }

        if (currentPetrifyCount >= maxPetrifyCount) yield break;

        Unpetrify();
    }

    /// <summary>
    /// 解除石化 (嚴格單次觸發，並給予 unpetrifyGraceDuration 秒的移動避難緩衝期，預設 2.5)
    /// </summary>
    public void Unpetrify()
    {
        if (!isPetrified) return;
        
        EnsureComponents();
        isPetrified = false;
        Debug.Log($"🔊【石化系統】石化解除！播放解除石化音效，並給予 {unpetrifyGraceDuration} 秒避難免疫期。");
        PadRumble.Play(PadRumble.Settings.unpetrify);   // ★1207 手把震動：被風石化結束

        // 僅在解除石化瞬間播放一次音效
        StopPetrifySfx(false);   // ★1207 石化音效只在石化期間響
        if (unpetrifySFX != null)
        {
            if (AudioManager.Instance != null) AudioManager.Instance.PlaySFX(unpetrifySFX, sfxVolume);
            else AudioSource.PlayClipAtPoint(unpetrifySFX, transform.position, AudioManager.ScaleSfx(sfxVolume));
        }

        // 給予免疫緩衝期，讓玩家有充裕時間跑進掩體（秒數看 unpetrifyGraceDuration，預設 2.5）
        graceTimer = unpetrifyGraceDuration;

        EndPetrifyFall(false);   // ★1207 還在往下掉就解除：先把左右鎖還原
        if (rb != null)
        {
            rb.isKinematic = false;
        }
        if (playerMovement != null) playerMovement.enabled = true;
        
        if (animator != null)
        {
            animator.speed = 1f;
        }

        ApplyPetrifyVisual(false);
    }

    // ★1206 石像材質（方案 B）：記下被換掉的原材質陣列（sharedMaterials，不會產生材質副本），解除時原樣換回
    private readonly Dictionary<Renderer, Material[]> _stoneSwapOriginals = new Dictionary<Renderer, Material[]>();
    private Material _stoneMatResolved;
    private bool _stoneMatLookedUp;

    /// <summary>目前能不能用石像材質（有勾、有材質；只在 Play 中換，避免編輯模式弄髒 prefab／場景）。</summary>
    private bool TryGetStoneMaterial(out Material mat)
    {
        mat = null;
        if (!useStoneMaterial || !Application.isPlaying) return false;
        mat = stoneMaterial;
        if (mat == null)
        {
            if (!_stoneMatLookedUp)
            {
                _stoneMatLookedUp = true;
                _stoneMatResolved = Resources.Load<Material>("Petrify/momo_Stone_Mat");
            }
            mat = _stoneMatResolved;
        }
        return mat != null;
    }

    /// <summary>
    /// 只換角色身體：SkinnedMeshRenderer／MeshRenderer，而且排除護盾（PlayerShield 的 shieldObject 或名字含 Shield）
    /// 與半透明材質（特效、護盾球之類）。粒子／拖尾／線條 Renderer 本來就不是 Mesh 類，自然排除。
    /// </summary>
    private bool IsStoneSwappable(Renderer r)
    {
        if (r == null) return false;
        if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) return false;

        PlayerShield shield = GetComponentInChildren<PlayerShield>(true);
        GameObject shieldObj = shield != null ? shield.shieldObject : null;
        for (Transform t = r.transform; t != null; t = t.parent)
        {
            if (shieldObj != null && t.gameObject == shieldObj) return false;
            if (t.name.IndexOf("Shield", System.StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (t == transform) break;
        }

        Material[] shared = r.sharedMaterials;
        for (int i = 0; i < shared.Length; i++)
        {
            if (shared[i] != null && shared[i].renderQueue >= 3000) return false;   // 半透明＝特效，不當身體
        }
        return true;
    }

    /// <summary>把所有被換成石像材質的 Renderer 原樣換回原材質陣列。可重複呼叫。</summary>
    private void RestoreStoneSwap()
    {
        if (_stoneSwapOriginals.Count == 0) return;
        foreach (var kv in _stoneSwapOriginals)
        {
            if (kv.Key != null) kv.Key.sharedMaterials = kv.Value;
        }
        _stoneSwapOriginals.Clear();
    }

    private void ApplyPetrifyVisual(bool petrified)
    {
        // ★1206 方案 B：有石像材質就用換材質；沒有就整個走底下舊的染灰色流程
        bool stoneOk = TryGetStoneMaterial(out Material stoneMat);
        if (!petrified && !stoneOk) RestoreStoneSwap();   // 解除時材質被拿掉／模式被關，仍要把已換掉的還原
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        foreach (var r in renderers)
        {
            if (r == null) continue;

            // ★1206 方案 B：身體 Renderer 走「換石像材質／換回」，不碰 r.materials（會產生副本）也不跑下面的染色
            if (!(r is SpriteRenderer) && stoneOk && IsStoneSwappable(r))
            {
                if (petrified)
                {
                    if (!_stoneSwapOriginals.ContainsKey(r))   // 已經換過就不能再記（會把石像材質當成原本的）
                    {
                        _stoneSwapOriginals[r] = r.sharedMaterials;
                        int n = _stoneSwapOriginals[r].Length;
                        var swapped = new Material[n];
                        for (int i = 0; i < n; i++) swapped[i] = stoneMat;
                        r.sharedMaterials = swapped;
                    }
                }
                else if (_stoneSwapOriginals.TryGetValue(r, out Material[] orig))
                {
                    r.sharedMaterials = orig;
                    _stoneSwapOriginals.Remove(r);
                }
                continue;
            }

            if (r is SpriteRenderer sr)
            {
                if (petrified)
                {
                    if (!originalColors.ContainsKey(sr)) originalColors[sr] = sr.color;
                    sr.color = petrifyColor;
                }
                else
                {
                    if (originalColors.TryGetValue(sr, out Color c)) sr.color = c;
                    else sr.color = Color.white;
                }
            }
            else
            {
                // 3D 角色模型 (SkinnedMeshRenderer / MeshRenderer)
                Material[] mats = r.materials;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material mat = mats[i];
                    if (mat == null) continue;

                    if (petrified)
                    {
                        if (mat.HasProperty("_Color"))
                        {
                            if (!originalColors.ContainsKey(r)) originalColors[r] = mat.color;
                            mat.color = petrifyColor;
                        }
                        else if (mat.HasProperty("_BaseColor"))
                        {
                            if (!originalColors.ContainsKey(r)) originalColors[r] = mat.GetColor("_BaseColor");
                            mat.SetColor("_BaseColor", petrifyColor);
                        }

                        // 同步開啟石化微光/紋理對比，讓淺灰色在荒原中極其顯眼！
                        if (mat.HasProperty("_EmissionColor"))
                        {
                            if (stoneGlowIntensity > 0.01f)
                            {
                                mat.EnableKeyword("_EMISSION");
                                mat.SetColor("_EmissionColor", petrifyColor * stoneGlowIntensity);
                            }
                            else
                            {
                                mat.SetColor("_EmissionColor", Color.black);
                            }
                        }
                    }
                    else
                    {
                        Color orig = Color.white;
                        if (originalColors.TryGetValue(r, out Color c)) orig = c;

                        if (mat.HasProperty("_Color")) mat.color = orig;
                        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", orig);
                        // ⚠️ 這裡是寫死刷成黑色，不是還原成原本的值。
                        //    現在沒事，因為 momo_Mat 的 _EmissionColor 本來就是純黑、也沒開 _EMISSION。
                        //    哪天角色materials加了自發光（眼睛會亮、身上有發光紋路），
                        //    石化解除一次之後就永遠不亮了——要連同 CacheOriginalRenderers 一起改成記錄原值再放回去。
                        //    另外 EnableKeyword("_EMISSION") 開了之後這裡沒有 DisableKeyword，是單向的。
                        if (mat.HasProperty("_EmissionColor"))
                        {
                            mat.SetColor("_EmissionColor", Color.black);
                        }
                    }
                }
            }
        }
    }

    private void OnValidate()
    {
        // 若在運行或預覽中石化，即時同步 Inspector 調整的顏色與微光強度
        if (isPetrified)
        {
            ApplyPetrifyVisual(true);
        }
    }

    [ContextMenu("🎨 即時預覽石化外觀 (Preview Petrify)")]
    public void EditorPreviewPetrify()
    {
        CacheOriginalRenderers();
        ApplyPetrifyVisual(true);
    }

    [ContextMenu("🔄 恢復正常外觀 (Preview Normal)")]
    public void EditorPreviewNormal()
    {
        ApplyPetrifyVisual(false);
    }

    private IEnumerator DeathSequence()
    {
        if (IsGodMode)
        {
            Debug.Log("🛡️【無敵模式】已阻擋石化死亡序列 (DeathSequence)。");
            yield break;
        }

        Debug.LogWarning($"【石化系統】玩家達到最大石化次數 ({currentPetrifyCount}/{maxPetrifyCount})，開始啟動 0.5 秒 DeathSequence...");
        yield return new WaitForSeconds(0.5f);
        EnsureComponents();

        if (IsGodMode) yield break;

        if (respawnSystem != null)
        {
            Debug.Log("【石化系統】已找到 PlayerRespawnSystem，強制啟動並觸發 TriggerRespawn()...");
            respawnSystem.enabled = true;
            respawnSystem.TriggerRespawn();
        }
        else
        {
            Debug.LogError("【石化系統】找不到本地 PlayerRespawnSystem，嘗試全域搜尋...");
            PlayerRespawnSystem sys = FindFirstObjectByType<PlayerRespawnSystem>();
            if (sys != null)
            {
                sys.enabled = true;
                sys.TriggerRespawn();
            }
            else
            {
                Debug.LogError("【石化系統致命錯誤】場景中「完全沒有」PlayerRespawnSystem，請確認是否有掛載該腳本！");
            }
        }
    }

    /// <summary>
    /// 【重生專用寫死規則】完全清除玩家身上的所有負面狀態與石化效果。
    /// 包含：物理解鎖 (isKinematic=false)、動作恢復 (PlayerMovement=true)、
    /// 動畫恢復 (animator.speed=1.0)、顏色刷回原本貼圖、給予 respawnGraceDuration 秒免疫（預設 0.5）。
    /// ※ 這裡是短免疫，重生後真正的 5 秒保護是 PlayerRespawnSystem.PostRespawnGuard 在守。
    /// </summary>
    public void ClearAllNegativeEffects()
    {
        StopAllCoroutines();
        _petrifyFade = null;
        StopPetrifySfx(true);   // ★1207 重生／重置：石化音效馬上停
        EnsureComponents();
        EndPetrifyFall(false);   // ★1207 下落協程被停掉了，剛體的左右鎖要還原

        isPetrified = false;
        currentPetrifyCount = 0;
        _bracing = false;
        _braceCharge = 1f;              // ★1125 重生／場景重置／開局：硬撐能量回滿
        _braceDeniedHold = false;
        _rechargeLastX = float.NaN;

        // 給予短暫保護，避免重生瞬間與畫面切換穿幫（秒數看 respawnGraceDuration，預設 0.5）
        graceTimer = respawnGraceDuration;

        // 1. 物理強制解鎖
        if (rb != null)
        {
            rb.isKinematic = false;
            rb.useGravity = true;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        // 2. 移動腳本與標記強制解鎖 (重生過場期間保持 isCutsceneFrozen)
        if (playerMovement != null)
        {
            playerMovement.freezeHorizontal = false;
            if (!PlayerRespawnSystem.IsAnyRespawning)
            {
                playerMovement.enabled = true;
                playerMovement.isCutsceneFrozen = false;
            }
            playerMovement.isStrictLockingX = false;
            playerMovement.attachedWolvesCount = 0;
        }

        // 3. 動畫播放速度強制恢復
        if (animator != null)
        {
            animator.speed = 1.0f;
        }

        // 4. 視覺強制還原正常貼圖顏色 (刷洗掉黑色)
        ApplyPetrifyVisual(false);

        Debug.Log($"【石化診斷 LOG】ClearAllNegativeEffects() 執行完成！\n" +
                  $" - isPetrified: {isPetrified}\n" +
                  $" - currentPetrifyCount: {currentPetrifyCount}\n" +
                  $" - graceTimer: {graceTimer}\n" +
                  $" - Rigidbody.isKinematic: {(rb != null ? rb.isKinematic.ToString() : "NULL")}\n" +
                  $" - PlayerMovement.enabled: {(playerMovement != null ? playerMovement.enabled.ToString() : "NULL")}");
    }

    // --- IResettable 實作 (場景重置用) ---
    public void ResetToInitialState()
    {
        ClearAllNegativeEffects();
    }
}
