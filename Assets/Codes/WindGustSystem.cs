using UnityEngine;

public enum WindState { Blowing, Calm }

/// <summary>
/// 管理荒原關卡的逆風（陣風）循環：吹風 3 秒、停風 1 秒。
/// 在吹風期間對未處於掩體保護下的玩家觸發石化或施加推力。
/// </summary>
public class WindGustSystem : MonoBehaviour, IResettable
{
    private static int _shelteredCount = 0;
    public static bool IsPlayerSheltered
    {
        get => _shelteredCount > 0;
        set
        {
            if (!value) _shelteredCount = 0;
            else if (_shelteredCount == 0) _shelteredCount = 1;
        }
    }

    public static void RegisterPlayerShelter()
    {
        _shelteredCount++;
    }

    public static void UnregisterPlayerShelter()
    {
        _shelteredCount = Mathf.Max(0, _shelteredCount - 1);
    }

    public static void ClearShelterCount()
    {
        _shelteredCount = 0;
    }

    public static WindGustSystem Instance { get; private set; }

    [Header("時間與強度設定")]
    [Tooltip("每次吹風的持續時間 (秒)。0902 可玩性調整：2.5（原 3）")]
    public float blowDuration = 2.5f;
    [Tooltip("每次風停的持續時間 (秒)。0902 可玩性調整：3.5（原 1，只有一秒能前進，等於一直被吹回去）")]
    public float pauseDuration = 3.5f;
    [Tooltip("逆風的推力強度。推力＝windForce×0.22 m/s；主角走速 5 m/s。12.5 → 逆風 2.75 m/s：頂風走還能慢慢前進，站著不動會被推回去，硬撐（⬇/S）不動")]
    public float windForce = 12.5f;
    [Tooltip("前搖秒數。0902 決議：風痕出現的時候狂風一起到來 → 預設 0（看到風痕就是被推）。想要提前預告再調大")]
    public float windupSeconds = 0f;
    [Tooltip("推力從 0 升到全速要幾秒（避免瞬間一拳）")]
    public float pushRampSeconds = 0.25f;
    [Tooltip("★風痕鋪滿全屏，所以推力也要全域：吹風時不管在哪裡都被推（掩體內、硬撐中除外）。關掉則只在 WindParticles 的觸發區內被推")]
    public bool globalPush = true;

    [Header("🪨 風暴石化與危害設定")]
    [Tooltip("【風暴被動石化開關】：吹風時若玩家未在掩體內（且未主動按住 S/↓ 石化硬撐），是否自動對玩家觸發強制石化？(預設開啟)")]
    public bool enableStormPassivePetrify = true;    // 0904 團隊定案：被動石化開回來（主動硬撐 ⬇/S 仍保留）。搭配 telegraphSeconds 的沙塵線前兆，玩家看得到風要來了
    [Tooltip("吹風時是否對未受掩體保護的玩家施加逆風推力？")]
    public bool enableWindPush = true;

    [Header("🌫️ 起風前兆（遠處沙塵線）")]
    [Tooltip("起風前幾秒開始出現遠處逼近的沙塵線。0 = 不預告。\n★這只是視覺預告，不會延後推力——風痕與推力仍然同時到（那個由 windupSeconds 管，預設 0）")]
    // ★1125 前兆拉長到 2 秒（1→2）：沙塵線與低鳴早一秒出現，玩家有足夠時間找掩體／按 S。只是視覺預告，不延後推力
    public float telegraphSeconds = 2.0f;

    [Header("視覺與音效回饋")]
    [Tooltip("吹風時啟動的風力粒子系統 (可為空，系統自動搜尋)")]
    public ParticleSystem windParticles;

    [Tooltip("吹風時播放的風聲音效檔 (請直接拖入 強風3.mp3 或 風聲2.mp3，切勿放入石化音效)")]
    public AudioClip windSoundClip;

    [Tooltip("播放風聲的 AudioSource (可為空，系統自動建立)")]
    public AudioSource windAudioSource;

    private float timer = 0f;
    private WindState currentState = WindState.Calm;

    // ★0905 荒原四拍：外部控制——鳥影掠地＝世界屏息幾秒；綠洲前的風停區＝永久停風
    private float _holdCalmUntil = -1f;
    private bool _stoppedForever = false;
    public bool IsStoppedForever => _stoppedForever;
    public bool IsHoldingCalm => Time.time < _holdCalmUntil || GuidanceLight.IsAnyCameraOnOrb;

    // ★1028 鏡頭跟著光球飛的期間（GuidanceLight.IsAnyCameraOnOrb）風也屏息：正在吹就立刻停、計時凍在 0、沒有前兆和推力。
    //   鏡頭回到玩家身上後從「風停」重新開始循環（她剛拿回操作，先給一整段 pauseDuration 再起風）。
    private bool _orbCameraHold = false;
    private Rigidbody playerRb;
    private PlayerPetrification playerPetrify;
    private bool hasAppliedWindThisGust = false;

    public WindState CurrentState => currentState;

    /// <summary>吹風中且前搖已過：推力才生效。</summary>
    public bool IsPushActive => currentState == WindState.Blowing && timer >= windupSeconds;

    /// <summary>推力強度 0～1：前搖期間 0，之後在 pushRampSeconds 內升到 1。</summary>
    public float PushStrength01
    {
        get
        {
            if (currentState != WindState.Blowing) return 0f;
            float t = timer - windupSeconds;
            if (t <= 0f) return 0f;
            return pushRampSeconds > 0.01f ? Mathf.Clamp01(t / pushRampSeconds) : 1f;
        }
    }

    /// <summary>風平期間、已進入預告視窗：遠處沙塵線該出現了。</summary>
    public bool IsTelegraphing =>
        currentState == WindState.Calm && telegraphSeconds > 0.01f && timer >= pauseDuration - telegraphSeconds;

    /// <summary>預告進度 0→1。0＝沙塵線剛在遠處出現，1＝正好起風的那一瞬間。</summary>
    public float TelegraphProgress01
    {
        get
        {
            if (!IsTelegraphing) return 0f;
            float t = timer - (pauseDuration - telegraphSeconds);
            return Mathf.Clamp01(t / Mathf.Max(0.01f, telegraphSeconds));
        }
    }

    /// <summary>目前風向（-1＝向左，+1＝向右），與風沙特效 DesertWindDustFX.windDirectionX 同步。</summary>
    public float WindDirectionX
    {
        get
        {
            DesertWindDustFX fx = windParticles != null ? windParticles.GetComponent<DesertWindDustFX>() : null;
            if (fx != null && Mathf.Abs(fx.windDirectionX) > 0.01f) return Mathf.Sign(fx.windDirectionX);
            return -1f;
        }
    }

    /// <summary>讓風保持平靜 seconds 秒（正在吹就立刻停）。期間計時凍住：沒有前兆、沒有推力。鳥影掠地用。</summary>
    public void HoldCalm(float seconds)
    {
        _holdCalmUntil = Mathf.Max(_holdCalmUntil, Time.time + Mathf.Max(0f, seconds));
        if (currentState == WindState.Blowing) SwitchToState(WindState.Calm);
        timer = 0f;
    }

    /// <summary>永久停風（綠洲前的「風停」）：之後不再起風、不再前兆、風聲與風沙停。重生時由 ResetToInitialState 解除。</summary>
    public void StopForever()
    {
        _stoppedForever = true;
        SwitchToState(WindState.Calm);
        timer = 0f;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoEnsureInDesertScene()
    {
        string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.ToLower();
        if (sceneName.Contains("desert") || sceneName.Contains("荒漠") || sceneName.Contains("荒原"))
        {
            if (Instance == null && FindFirstObjectByType<WindGustSystem>() == null)
            {
                GameObject go = new GameObject("WindGustSystem_AutoCreated");
                go.AddComponent<WindGustSystem>();
                Debug.LogWarning("【陣風系統】荒漠關卡未掛載 WindGustSystem，已自動生成並啟動陣風吹風石化機制！");
            }
        }
    }

    private void Start()
    {
        EnsureComponents();
        ResetWindCycle();
    }

    private void EnsureComponents()
    {
        EnsurePlayerReference();

        if (windParticles == null)
        {
            GameObject windObj = GameObject.Find("WindParticles");
            if (windObj != null) windParticles = windObj.GetComponent<ParticleSystem>();
            if (windParticles == null)
            {
                DesertWindDustFX fx = FindFirstObjectByType<DesertWindDustFX>();
                if (fx != null) windParticles = fx.GetComponent<ParticleSystem>();
            }
        }

        // 自動為風暴粒子物件掛載 StormHazardWave 實體 Trigger 組件
        if (windParticles != null)
        {
            StormHazardWave wave = windParticles.GetComponent<StormHazardWave>();
            if (wave == null) wave = windParticles.gameObject.AddComponent<StormHazardWave>();
            wave.windForce = windForce;
            wave.enableStormPassivePetrify = enableStormPassivePetrify;
            wave.enableWindPush = enableWindPush;
            wave.EnsureTriggerCollider();

            // 風痕鋪滿全屏：風沙特效跟著鏡頭走，發射盒撐得比畫面更大——狂風一起就是滿螢幕風痕
            DesertWindDustFX fxCfg = windParticles.GetComponent<DesertWindDustFX>();
            if (fxCfg != null)
            {
                Camera cam = Camera.main;
                float halfH = (cam != null && cam.orthographic) ? cam.orthographicSize : 17f;
                float halfW = halfH * (cam != null ? cam.aspect : 1.78f);
                fxCfg.followCamera = true;
                fxCfg.emitterSize = new Vector3(halfW * 2.5f, halfH * 2.5f, 1f);
                fxCfg.ApplyVFXSettings();
            }
        }

        if (windAudioSource == null)
        {
            windAudioSource = GetComponent<AudioSource>();
            if (windAudioSource == null) windAudioSource = gameObject.AddComponent<AudioSource>();
            windAudioSource.playOnAwake = false;
            windAudioSource.loop = true;
        }

        // 防呆校驗：若風聲音效被誤設為石化音效，強制清除並提示
        if (windSoundClip != null && (windSoundClip.name.Contains("石化") || windSoundClip.name.Contains("Petrif")))
        {
            Debug.LogError($"[WindGustSystem 錯誤防呆] 偵測到 windSoundClip 誤設為石化音效 '{windSoundClip.name}'！已自動重置，防止循環播放石化聲！");
            windSoundClip = null;
        }

        if (windSoundClip != null && windAudioSource != null)
        {
            windAudioSource.clip = windSoundClip;
        }
    }

    private void EnsurePlayerReference()
    {
        if (playerRb == null || playerPetrify == null)
        {
            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj == null)
            {
                PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
                if (pm != null) playerObj = pm.gameObject;
            }
            if (playerObj == null)
            {
                PlayerRespawnSystem respawn = FindFirstObjectByType<PlayerRespawnSystem>();
                if (respawn != null) playerObj = respawn.gameObject;
            }

            if (playerObj != null)
            {
                playerRb = playerObj.GetComponent<Rigidbody>();
                if (playerRb == null) playerRb = playerObj.GetComponentInParent<Rigidbody>();
                if (playerRb == null) playerRb = playerObj.GetComponentInChildren<Rigidbody>();

                playerPetrify = playerObj.GetComponent<PlayerPetrification>();
                if (playerPetrify == null) playerPetrify = playerObj.GetComponentInParent<PlayerPetrification>();
                if (playerPetrify == null) playerPetrify = playerObj.GetComponentInChildren<PlayerPetrification>();

                // 若玩家身上缺少 PlayerPetrification，自動為其掛載
                if (playerPetrify == null)
                {
                    playerPetrify = playerObj.AddComponent<PlayerPetrification>();
                    Debug.LogWarning($"[WindGustSystem] 偵測到玩家 '{playerObj.name}' 未掛載 PlayerPetrification，已自動掛載！");
                }
            }
        }
    }

    private void Update()
    {
        if (windAudioSource != null)
            windAudioSource.volume = AudioManager.SfxVolume;

        // ★1028 光球鏡頭演出開始／結束
        bool orbHold = GuidanceLight.IsAnyCameraOnOrb;
        if (orbHold != _orbCameraHold)
        {
            _orbCameraHold = orbHold;
            if (orbHold)
            {
                if (currentState == WindState.Blowing) SwitchToState(WindState.Calm);
                timer = 0f;
                Debug.Log("【陣風系統】鏡頭跟著光球：風暫停");
            }
            else
            {
                Debug.Log("【陣風系統】鏡頭回到玩家：風的循環重新開始（先風停）");
            }
        }

        // ★0905：永久停風／屏息中——計時凍在 0，沒有前兆、沒有推力
        if (_stoppedForever || Time.time < _holdCalmUntil || orbHold)
        {
            timer = 0f;
            PadRumble.ClearContinuous("wind");   // ★1207 手把震動：風屏息／停風時不震
            return;
        }

        timer += Time.deltaTime;
        UpdateWindRumble();

        // ★全域推力：風痕在哪裡出現（跟著鏡頭鋪滿全屏），推力就在哪裡——兩者永遠同步。
        //   原本推力只在 WindParticles／WindParticles (1) 兩個觸發盒內，盒子外面看得到風痕卻沒有風。
        if (globalPush && enableWindPush && IsPushActive)
        {
            EnsurePlayerReference();
            if (playerRb != null && !IsPlayerSheltered && !(playerPetrify != null && playerPetrify.isPetrified) && !PlayerMovement.IsHardCutsceneLocked)
            {
                PlayerMovement pm = playerRb.GetComponent<PlayerMovement>();
                if (pm != null && !pm.isUnderwater)
                {
                    float dirX = WindDirectionX;
                    pm.ApplyWindPush(dirX * (windForce * 0.22f) * PushStrength01);

                    // ★1207 被動石化也跟著全域推力走：推得到她的地方就石化得到她。
                    //   原本石化只靠 StormHazardWave 的觸發盒判定，實測（12/7 log）石化全落在兩個固定盒子
                    //   （約 x -5～55、62～122）裡，x 122 以後的後段只推不石化。M 12/7：後段也要石化。
                    //   規則跟 StormHazardWave 一樣：每陣風只試一次（免疫中試到也算用掉，見那邊的說明）；
                    //   掩體、石化中、演出鎖定、水下在上面已經排除。Petrify() 自己還會擋非荒原、無敵、免疫、重生中。
                    if (enableStormPassivePetrify && !hasAppliedWindThisGust && playerPetrify != null)
                    {
                        hasAppliedWindThisGust = true;
                        playerPetrify.Petrify();
                    }
                }
            }
        }

        if (currentState == WindState.Calm)
        {
            if (timer >= pauseDuration)
            {
                SwitchToState(WindState.Blowing);
            }
        }
        else if (currentState == WindState.Blowing)
        {
            if (timer >= blowDuration)
            {
                SwitchToState(WindState.Calm);
            }
        }
    }

    /// <summary>
    /// ★1207 手把震動（持續型）：沙塵線預告＝只有高頻、逐漸變強；被風吹＝低＋高頻乘推力強度；
    /// 按 S 硬撐＝風打在石頭上的輕微震動；躲在掩體、被動石化（石化那一下已有單獨的震動）、過場鎖定、水下＝不震。
    /// </summary>
    private void UpdateWindRumble()
    {
        PadRumbleSettings cfg = PadRumble.Settings;

        // 重生期間風還在跑，但她不在風裡：不震
        if (PlayerRespawnSystem.IsAnyRespawning) { PadRumble.ClearContinuous("wind"); return; }

        if (IsPushActive && enableWindPush)
        {
            EnsurePlayerReference();
            PlayerMovement pm = playerRb != null ? playerRb.GetComponent<PlayerMovement>() : null;
            bool blocked = IsPlayerSheltered || PlayerMovement.IsHardCutsceneLocked || (pm != null && pm.isUnderwater);
            if (blocked) { PadRumble.ClearContinuous("wind"); return; }

            float s = PushStrength01;
            if (playerPetrify != null && playerPetrify.IsBracing)
                PadRumble.SetContinuous("wind", cfg.windBracingLow * s, cfg.windBracingHigh * s);
            else if (playerPetrify != null && playerPetrify.isPetrified)
                PadRumble.ClearContinuous("wind");
            else
                PadRumble.SetContinuous("wind", cfg.windPushLow * s, cfg.windPushHigh * s);
        }
        else if (IsTelegraphing)
        {
            PadRumble.SetContinuous("wind", 0f, cfg.windTelegraphHigh * TelegraphProgress01);
        }
        else
        {
            PadRumble.ClearContinuous("wind");
        }
    }

    private void OnDisable() { PadRumble.ClearContinuous("wind"); }   // ★1207
    private void OnDestroy() { PadRumble.ClearContinuous("wind"); }   // ★1207

    private void SwitchToState(WindState newState)
    {
        currentState = newState;
        timer = 0f;

        if (currentState == WindState.Blowing)
        {
            hasAppliedWindThisGust = false; // 重置此趟陣風的石化標記
            Debug.Log("【陣風系統】起風了！逆風來襲！只能在掩體內躲避！");

            // 通知所有實體風暴危害區域重置陣風判定
            StormHazardWave[] waves = FindObjectsByType<StormHazardWave>(FindObjectsSortMode.None);
            foreach (var wave in waves)
            {
                if (wave != null) wave.ResetGustFlag();
            }

            if (windParticles != null)
            {
                DesertWindDustFX fx = windParticles.GetComponent<DesertWindDustFX>();
                if (fx != null) fx.Play();
                else if (!windParticles.isPlaying) windParticles.Play(true);
            }
            if (windAudioSource != null)
            {
                if (windSoundClip != null) windAudioSource.clip = windSoundClip;
                if (windAudioSource.clip != null && !windAudioSource.isPlaying)
                {
                    windAudioSource.Play();
                }
            }
        }
        else
        {
            Debug.Log("【陣風系統】風停了！抓緊時間前進！");
            if (windParticles != null)
            {
                DesertWindDustFX fx = windParticles.GetComponent<DesertWindDustFX>();
                if (fx != null) fx.Stop();
                else if (windParticles.isPlaying) windParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            if (windAudioSource != null && windAudioSource.isPlaying)
            {
                windAudioSource.Stop();
            }
        }
    }

    private void ResetWindCycle()
    {
        IsPlayerSheltered = false;
        hasAppliedWindThisGust = false;
        _holdCalmUntil = -1f;
        _stoppedForever = false;
        SwitchToState(WindState.Calm); // 預設由風平浪靜開始
    }

    // --- IResettable 實作 ---
    public void ResetToInitialState()
    {
        ResetWindCycle();
    }
}
