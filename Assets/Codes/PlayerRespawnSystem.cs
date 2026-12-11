using UnityEngine;
using System.Collections;
using Unity.Cinemachine;
using UnityEngine.UI;

[RequireComponent(typeof(Rigidbody))]
public class PlayerRespawnSystem : MonoBehaviour
{
    [Header("擊退重置系統 (純數值偵測)")]
    [Tooltip("當被往左擊飛多遠時判定失敗 (建議 15~20)")]
    public float failKnockbackDistance = 15f;
    [Tooltip("觸發擊飛判定的瞬間向左速度閾值 (小於 -8 代表絕對是被鳥衝撞而不是走路)")]
    public float knockbackVelocityThreshold = -8f;

    [Header("重生點設定")]
    [Tooltip("在場景中建立 Cube 並打勾 IsTrigger，掛上這個 Tag 就可以當作存檔點！")]
    public string respawnPointTag = "RespawnPoint";

    [Header("相機與轉場")]
    public Vector3 cameraOffsetFromPlayer = new Vector3(0, 5, -10f);
    public float fadeDuration = 1.5f;
    public float blackScreenTime = 2.5f;

    // --- 內部狀態追蹤 ---
    private bool _isRespawning = false;
    /// <summary>供外部腳本查詢目前是否正在重生過程中</summary>
    public bool IsRespawning => _isRespawning;
    /// <summary>【Static 全域旗標】不需要物件參考，任何腳本都能直接讀取。重生期間為 true。</summary>
    public static bool IsAnyRespawning = false;
    private bool _isTeleporting = false;

    // ───── ★1108 防崩潰／續玩用的小接口（只讀＋一個強制收尾，不改原本流程）─────
    /// <summary>重生或傳送轉場進行中。</summary>
    public bool IsBusy => _isRespawning || _isTeleporting;
    /// <summary>目前的存檔點（重生位置）。</summary>
    public Vector3 ActivePosition => _activeRespawnPos;
    /// <summary>這個場景的起始位置。</summary>
    public Vector3 InitialPosition => _initialPlayPos;
    /// <summary>存檔點改變時通知（進度存檔用）。參數＝新的存檔點。</summary>
    public static event System.Action<Vector3> OnCheckpointChanged;
    private Vector3 _lastNotifiedCheckpoint = new Vector3(float.NaN, 0f, 0f);

    /// <summary>
    /// ★1108 最後一道保險：轉場卡住（例如中途出錯被砍斷）時，由「重生看門狗」呼叫。
    /// 把黑幕收掉、解開玩家凍結與全域旗標，保證玩家一定拿回控制權。
    /// </summary>
    public void ForceFinishRespawn(string reason)
    {
        PlayerRespawnSystem real = ForwardTarget();
        if (real != null) { real.ForceFinishRespawn(reason); return; }

        Debug.LogWarning($"【重生保險】強制收尾重生／傳送轉場：{reason}");
        StopAllCoroutines();
        try
        {
            if (_audioFilter != null) { _audioFilter.cutoffFrequency = 22000f; _audioFilter.enabled = false; }
            if (_fadeImage != null)
            {
                _fadeImage.color = new Color(_fadeImage.color.r, _fadeImage.color.g, _fadeImage.color.b, 0f);
                _fadeImage.gameObject.SetActive(false);
            }
            Rigidbody rb = GetPlayerRigidbody();
            if (rb != null) { rb.isKinematic = false; rb.useGravity = !IsUnderwaterLevel(); }
            EndDeathFall();   // ★1206 墜落中被強制收尾：碰撞一定要還回來
            PlayerMovement pm = GetMovement();
            if (pm != null) { pm.enabled = true; pm.freezeHorizontal = false; pm.isCutsceneFrozen = false; }
        }
        catch (System.Exception e) { GameRecoveryGuard.ReportCaught(e, "強制收尾"); }
        _isRespawning = false;
        _isTeleporting = false;
        IsAnyRespawning = false;
        _isWaitingForPlayerMove = true;
        StartCoroutine(PostRespawnGuard());
    }

    /// <summary>★1108 做一件「失敗也不能讓整段轉場中斷」的小事：出錯就記錄（會被防崩潰系統收進錯誤回報），然後繼續。</summary>
    private static void SafeStep(string what, System.Action a)
    {
        try { a(); }
        catch (System.Exception e) { Debug.LogWarning($"【重生保護】「{what}」出錯，已略過這一步、轉場繼續：{e.GetType().Name}: {e.Message}"); GameRecoveryGuard.ReportCaught(e, what); }
    }
    private Rigidbody _playerRb;
    private Camera _mainCam;
    
    private bool _inKnockbackState = false;
    private float _knockbackStartPosX;
    private Vector3 _lastSafeGroundPos; // 安全踩在地上時的地點
    private Vector3 _initialPlayPos;    // 剛按下 PLAY 時的初始位置
    
    // --- UI 相關 ---
    [Header("🎵 重生與死亡音效 (Death & Respawn SFX)")]
    [Tooltip("角色死亡倒地音效 (例如 主角死亡)")]
    public AudioClip deathSFX;
    [Tooltip("角色復活重生音效 (例如 復活)")]
    public AudioClip respawnSFX;
    [Range(0f, 1f)] public float sfxVolume = 0.9f;

    [Header("🎬 電影級沉浸轉場設定 (Cinematic Respawn Effects)")]
    [Tooltip("是否啟用關卡自適應大氣深淵色 (水下深海黑、荒漠暮沙黑、天空玄青灰，而非死板純黑)")]
    public bool enableAtmosphericAbyssColor = true;

    [Tooltip("是否啟用聽覺低通沉浸濾波 (死亡時背景音樂沉悶如水下心跳，重生瞬間清澈甦醒)")]
    public bool enableAudioLowPassMuffle = true;

    [Tooltip("是否顯示重生提示文字 (若為 false 則為純淨無字電影模式，推薦度最高)")]
    public bool showRespawnText = false;

    [Header("自訂 UI 物件 (若留空，系統會自動幫你生成)")]
    public Image customFadeImage;
    public Text customMessageText;
    public CanvasGroup customMessageCanvasGroup;

    private Text _messageText; 
    private Image _fadeImage;
    private CanvasGroup _messageCanvasGroup;
    private bool _isWaitingForPlayerMove = false;
    private Coroutine _textFadeCoroutine;
    private AudioLowPassFilter _audioFilter;

    // 詩意極簡中英文短語 (僅在 showRespawnText = true 時顯示於螢幕正下方)
    private string[] encouragements = { 
        "Take a deep breath...", 
        "Breathe and awaken.", 
        "The journey continues.", 
        "Rise again." 
    };

    private PlayerPetrification GetPetrification()
    {
        PlayerPetrification p = GetComponent<PlayerPetrification>();
        if (p == null) p = GetComponentInChildren<PlayerPetrification>();
        if (p == null) p = GetComponentInParent<PlayerPetrification>();
        return p;
    }

    /// <summary>
    /// 是否為水下關卡。水下沒有「地面」可以貼，所有陸地專用的重生/死亡判定都要跳過：
    /// 向下貼地射線會把玩家從水中的存檔點一路拉到海床上，落點可能比存檔高度低很多，
    /// 深到一定程度後浮力與體力都追不回來，玩家就再也回不到原本的高度。
    /// </summary>
    private int _underwaterSceneHandle = 0;
    private bool _isUnderwaterScene;
    private PlayerMovement _cachedMovement;

    private bool IsUnderwaterLevel()
    {
        // 場景名稱在同一個場景內不會變，只在換場景時重新判定一次 (Update 每幀都會呼叫到這裡)
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (_underwaterSceneHandle != scene.handle)
        {
            _underwaterSceneHandle = scene.handle;
            _isUnderwaterScene = scene.name.ToLower().Contains("underwater");
        }
        if (_isUnderwaterScene) return true;

        if (UnderwaterSuffocationEffect.Instance != null) return true;

        // 其他場景可能有局部水體 Trigger，仍以玩家當下的水下狀態為準
        if (_cachedMovement == null) _cachedMovement = GetMovement();
        return _cachedMovement != null && _cachedMovement.isUnderwater;
    }

    private PlayerMovement GetMovement()
    {
        PlayerMovement m = GetComponent<PlayerMovement>();
        if (m == null) m = GetComponentInChildren<PlayerMovement>();
        if (m == null) m = GetComponentInParent<PlayerMovement>();
        return m;
    }

    private Rigidbody GetPlayerRigidbody()
    {
        if (_playerRb != null) return _playerRb;
        _playerRb = GetComponent<Rigidbody>();
        if (_playerRb == null) _playerRb = GetComponentInChildren<Rigidbody>();
        if (_playerRb == null) _playerRb = GetComponentInParent<Rigidbody>();
        return _playerRb;
    }

    // 跨場景指定生成點 (由轉場腳本在 LoadScene 前指派)
    /// <summary>★1002 重生流程在黑屏中、IResettable 全部重置完之後觸發（玩家尚未傳送）。</summary>
    public static event System.Action OnResettablesReset;

    private bool _noDeathRumbleOnce;   // ★1207 救援升級走完整重生時設 true：TriggerRespawn 這一次不放死亡震動

    public static string NextSceneSpawnTargetName = "";
    public static Vector3? NextSceneCustomSpawnPos = null;

    // ★1008 Instance 只認「掛在玩家身上」的那一個。
    //   SampleScene 裡有一個叫「GameObject」（Tag SavePoint、天空區 x -34.6）的殘留物件也掛著 PlayerRespawnSystem＋Rigidbody（沒有碰撞體）。
    //   原本誰最後 Awake/OnEnable 誰就是 Instance；把 Player 直接擺在廢墟按 Play 測試時（沒經過墜落通道，玩家身上的重生元件沒有被關掉再打開），
    //   Instance 會是那個空物件。巨石挑戰失敗 → BoulderChallengeController 拿 Instance 去 TriggerRespawn → 被傳送的是空物件、
    //   它的 Rigidbody 沒碰撞體就一路往下掉、所有 CinemachineCamera 的 Follow 被指到它 → 畫面只剩相機底色（藍屏），
    //   玩家留在原地、還被失敗流程鎖著不能動（10/08 M：「漫畫回來後還是藍屏，無法正常切回」）。
    //   現在：有玩家的優先；掛在別的物件上的收到 TriggerRespawn 會轉給玩家身上的那個。
    private static PlayerRespawnSystem _instance;
    private static int _instanceSearchFrame = -1;   // 每幀最多找一次（沒有玩家的場景裡 IsPlayerMovingAfterRespawn 每幀都會問）
    public static PlayerRespawnSystem Instance
    {
        get
        {
            if ((_instance == null || !_instance.HasPlayer) && _instanceSearchFrame != Time.frameCount)
            {
                _instanceSearchFrame = Time.frameCount;
                PlayerRespawnSystem[] all = FindObjectsByType<PlayerRespawnSystem>(FindObjectsInactive.Exclude);
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != null && all[i].HasPlayer) { _instance = all[i]; break; }
                }
            }
            return _instance;
        }
    }

    /// <summary>★1008 這個重生系統是不是掛在玩家（有 PlayerMovement）身上。</summary>
    public bool HasPlayer
    {
        get
        {
            if (_cachedMovement == null) _cachedMovement = GetMovement();
            return _cachedMovement != null;
        }
    }

    /// <summary>★1008 沒有 Instance、或現在的 Instance 不在玩家身上、或自己就在玩家身上 → 自己當 Instance；否則不搶。</summary>
    private void ClaimInstance()
    {
        if (_instance == null || _instance == this || HasPlayer || !_instance.HasPlayer) _instance = this;
    }

    /// <summary>★1008 掛在非玩家物件上的重生系統被叫去重生／傳送時，轉給玩家身上的那個。回傳 null＝自己處理。</summary>
    private PlayerRespawnSystem ForwardTarget()
    {
        if (HasPlayer) return null;
        PlayerRespawnSystem real = Instance;
        if (real == null || real == this || !real.HasPlayer) return null;
        Debug.LogWarning($"[PlayerRespawnSystem] '{gameObject.name}' 不在玩家身上卻被叫去重生，轉給玩家身上的 '{real.gameObject.name}'");
        return real;
    }
    public static Vector3 ActiveRespawnPosition => Instance != null ? Instance._activeRespawnPos : Vector3.zero;
    public static bool IsPlayerMovingAfterRespawn => Instance == null || !Instance._isWaitingForPlayerMove;

    public static void QueueNextSceneSpawn(string spawnTargetName)
    {
        NextSceneSpawnTargetName = string.IsNullOrWhiteSpace(spawnTargetName) ? "" : spawnTargetName.Trim();
        NextSceneCustomSpawnPos = null;
    }

    public static void QueueNextSceneSpawn(Vector3 spawnPosition)
    {
        NextSceneSpawnTargetName = "";
        NextSceneCustomSpawnPos = spawnPosition;
    }

    public static void ClearPendingSceneSpawn()
    {
        NextSceneSpawnTargetName = "";
        NextSceneCustomSpawnPos = null;
    }

    private Vector3 _activeRespawnPos; // 當前啟用的明確存檔點座標

    private void Awake()
    {
        ClaimInstance();   // ★1008 有玩家的優先（見 Instance 的註解）
    }

    void OnEnable()
    {
        ClaimInstance();
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDisable()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        // ★ 換場景自動刷新記憶：徹底杜絕跨場景殘留舊存檔點座標！
        StartCoroutine(ApplySceneSpawnPositionRoutine(scene));
    }

    private IEnumerator ApplySceneSpawnPositionRoutine(UnityEngine.SceneManagement.Scene scene)
    {
        yield return null; // 等待 1 幀確保場景內所有物件已完成 Awake 與 Start 初始化

        // 1. 若轉場前有指定特定隱形物件名稱 (如 "SpawnPoint_FromSampleScene")
        if (!string.IsNullOrEmpty(NextSceneSpawnTargetName))
        {
            string requestedSpawnTarget = NextSceneSpawnTargetName;
            GameObject targetObj = GameObject.Find(requestedSpawnTarget);
            if (targetObj != null)
            {
                Vector3 targetPos = new Vector3(targetObj.transform.position.x, targetObj.transform.position.y + 0.2f, targetObj.transform.position.z);
                PlayerMovement pm = GetMovement();
                if (pm != null) pm.WarpTo(targetPos);
                else transform.position = targetPos;

                _activeRespawnPos = targetObj.transform.position;
                _initialPlayPos = targetObj.transform.position;

                Debug.Log($"🚩【跨場景出生點】進入新場景 [{scene.name}]，已成功將主角傳送至指定隱形物件 [{requestedSpawnTarget}]：{targetPos}");
                ClearPendingSceneSpawn();
                yield break;
            }
            else
            {
                Debug.LogWarning($"⚠️【跨場景出生點】在新場景 [{scene.name}] 中找不到指定的隱形物件 '{requestedSpawnTarget}'，將採用預設位置！");
                NextSceneSpawnTargetName = "";
            }
        }
        // 2. 若轉場前有指定自訂座標
        if (NextSceneCustomSpawnPos.HasValue)
        {
            Vector3 targetPos = NextSceneCustomSpawnPos.Value;
            // ★1108 「繼續」讀回來的存檔點若剛好被包在石頭／牆裡，就改放最近的空位（沒問題時原樣不動）
            SafeStep("續玩落點檢查", () =>
            {
                Vector3 free = PlayerSafeSpot.FindFree(GetPlayerCollider(), transform, targetPos, out bool moved);
                if (moved) { Debug.Log($"【跨場景出生點】指定座標 {targetPos.ToString("F2")} 被包在固體裡，改放最近的空位 {free.ToString("F2")}"); targetPos = free; }
            });
            PlayerMovement pm = GetMovement();
            if (pm != null) pm.WarpTo(targetPos);
            else transform.position = targetPos;

            _activeRespawnPos = targetPos;
            _initialPlayPos = targetPos;

            Debug.Log($"🚩【跨場景出生點】進入新場景 [{scene.name}]，已成功將主角傳送至自訂座標：{targetPos}");
            ClearPendingSceneSpawn();
            yield break;
        }

        // 3. 預設標準流程：以主角在該場景的起始擺放位置為準
        _activeRespawnPos = transform.position;
        _initialPlayPos = transform.position;
        Debug.Log($"【存檔點系統】進入新場景 [{scene.name}]，重生點記憶已刷新為初始座標：{_activeRespawnPos}");
    }

    private AudioSource _directAudioSource;

    private void PlayDirectSFX(AudioClip clip, float volume)
    {
        if (clip == null) return;
        if (_directAudioSource == null)
        {
            _directAudioSource = gameObject.AddComponent<AudioSource>();
            _directAudioSource.playOnAwake = false;
            _directAudioSource.spatialBlend = 0f; // 2D 零衰減直出，保證 100% 清晰響亮
        }
        _directAudioSource.PlayOneShot(clip, AudioManager.ScaleSfx(volume));
    }

    private void AutoLoadMissingSFX()
    {
        #if UNITY_EDITOR
        if (respawnSFX == null)
        {
            string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.ToLower();
            if (sceneName.Contains("underwater"))
            {
                respawnSFX = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Music/水下/復活.wav");
            }
            else if (sceneName.Contains("desert"))
            {
                respawnSFX = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Music/荒漠/復活.wav");
            }
            else if (sceneName.Contains("glass"))
            {
                respawnSFX = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Music/水下/復活.wav");
            }
            else
            {
                respawnSFX = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Music/廢墟/復活.wav");
            }
        }

        if (deathSFX == null)
        {
            deathSFX = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Music/廢墟/主角死亡（衣服倒下）.mp3");
        }
        #endif
    }

    void Start()
    {
        IsAnyRespawning = false; // 強制重置全域重生靜態旗標，防止舊階段殘留鎖死
        _playerRb = GetPlayerRigidbody();
        _mainCam = Camera.main;

        // 起始點即為最基礎的預設存檔點
        _activeRespawnPos = transform.position;
        _initialPlayPos = transform.position;

        AutoLoadMissingSFX();
        CreatePersistentUI();
    }

    // 允許外部系統 (如手動指定或特製機關) 強制更新存檔點
    public void SetSafeGroundPosition(Vector3 newPos)
    {
        _activeRespawnPos = newPos;
        Debug.Log($"【存檔點系統】外部強制更新重生點至：{_activeRespawnPos}");
    }

    /// <summary>
    /// ★1011 落地存檔點（天上掉到廢墟那次落地用）。
    /// 目前的存檔點如果已經在同一個區域（高度差 15 米內）而且比落地點更前面（x 差 1 米以上），就不改，
    /// 避免蓋掉企劃放的重生點。回傳是否真的採用。
    /// </summary>
    public bool TrySetLandingCheckpoint(Vector3 newPos)
    {
        bool sameArea = Mathf.Abs(_activeRespawnPos.y - newPos.y) < 15f;
        if (sameArea && _activeRespawnPos.x > newPos.x + 1.0f)
        {
            Debug.Log($"【存檔點系統】落地點 {newPos} 在目前存檔點 {_activeRespawnPos} 後面，不倒退，保留原存檔點");
            return false;
        }
        _activeRespawnPos = newPos;
        Debug.Log($"【存檔點系統】落地存檔點更新至：{_activeRespawnPos}");
        return true;
    }

    /// <summary>
    /// 帶前進保護的存檔點更新 (水下拾取物專用)。
    /// 只有比目前存檔點「離起點更遠」才會採用，玩家回頭去撿漏掉的日誌不會讓重生點倒退。
    /// 用離起點的距離判定而非單一軸向，下潛與橫移都適用。
    /// 回傳是否真的採用。
    /// </summary>
    public bool TrySetProgressCheckpoint(Vector3 newPos, string reason)
    {
        float newProgress = Vector3.Distance(newPos, _initialPlayPos);
        float currentProgress = Vector3.Distance(_activeRespawnPos, _initialPlayPos);

        if (newProgress <= currentProgress - 1.0f)
        {
            Debug.Log($"【存檔點系統】略過倒退的存檔點 ({reason})：新點離起點 {newProgress:F1} < 目前 {currentProgress:F1}");
            return false;
        }

        _activeRespawnPos = newPos;
        Debug.Log($"🚩【存檔點系統】{reason} → 重生點更新為 {_activeRespawnPos}");
        return true;
    }

    void Update()
    {
        // ★1108 存檔點有變就通知（九個地方會改它，這裡統一偵測，不用一個一個加）
        if (HasPlayer && !_isRespawning && _activeRespawnPos != _lastNotifiedCheckpoint)
        {
            _lastNotifiedCheckpoint = _activeRespawnPos;
            try { OnCheckpointChanged?.Invoke(_activeRespawnPos); }
            catch (System.Exception e) { GameRecoveryGuard.ReportCaught(e, "存檔點通知"); }
        }

        // ===================================
        // 重生點紀錄 (已改為觸發器 Checkpoint 模式)
        // 玩家的重生點現在只會在碰到帶有 RespawnPoint 標籤的方塊時更新
        // 起始點為最一開始的出生點
        // ===================================

        // ===================================
        // 自動墜崖防護系統 (已移除，避免玩家走下坡或下樓梯時誤判死亡)
        // 死亡判定交由 CameraBounds 或其他死亡觸發器來處理！

        // ===================================
        // 擊飛失敗偵測 (距離與速度法)
        // ===================================
        // ★ 水下跳過：這套判定是為荒原「被鳥往左撞飛」寫的 (向左速度 + 向左飛行距離)，
        //   水中橫向游動或水流都可能達到門檻而誤觸發重生，而且水下本來就沒有擊飛機制。
        if (_playerRb != null && !_isRespawning && !IsUnderwaterLevel() && !BoulderChallengeController.IsFailing)
        {
            // 1. 如果突然承受巨大的向左速度 (小於 -8 代表絕對是被鳥衝撞而不是走路，因走路最快才 -5)
            if (!_inKnockbackState && _playerRb.linearVelocity.x < knockbackVelocityThreshold)
            {
                _inKnockbackState = true;
                _knockbackStartPosX = transform.position.x;
                Debug.Log($"【擊飛偵測】受到撞擊！起始 X：{_knockbackStartPosX}");
            }

            // 2. 在被擊飛的狀態中持續檢查飛行距離
            if (_inKnockbackState)
            {
                float currentDist = _knockbackStartPosX - transform.position.x;
                
                // A. 如果往左飛的距離超過了我們設定的容忍值
                if (currentDist > failKnockbackDistance)
                {
                    Debug.Log($"【擊飛失敗】掉落超過容忍值！({currentDist} > {failKnockbackDistance}) 開始強制轉場！");
                    _inKnockbackState = false;
                    
                    // 重點：傳送到啟用的存檔點
                    StartCoroutine(RespawnSequence(_activeRespawnPos));
                }

                // B. 如何平安解除狀態？當玩家往左的速度幾乎停止、或甚至往右走時，代表安全落地了
                if (_playerRb.linearVelocity.x > -0.5f)
                {
                    _inKnockbackState = false;
                }
            }
        }

        // ===================================
        // 文字消失判定 (偵測玩家左右移動)
        // ===================================
        if (_isWaitingForPlayerMove)
        {
            if (Mathf.Abs(Input.GetAxis("Horizontal")) > 0.1f || Mathf.Abs(PadInput.DpadHorizontal) > 0.1f || Mathf.Abs(PadInput.StickHorizontal) > 0.1f || (_playerRb != null && Mathf.Abs(_playerRb.linearVelocity.x) > 0.5f))
            {
                _isWaitingForPlayerMove = false;
                if (_textFadeCoroutine != null) StopCoroutine(_textFadeCoroutine);
                _textFadeCoroutine = StartCoroutine(FadeOutText());
            }
        }
    }

    // 碰觸存檔點 (嚴格限制只有 Tag 為 RespawnPoint 的 Trigger 才能設定存檔點)
    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag(respawnPointTag) || other.CompareTag("RespawnPoint"))
        {
            Vector3 checkpointPos = other.transform.position;

            // ★ 存檔點推進保護：只向前更新最新經過的存檔點，往回走不會倒退回舊存檔點
            if (checkpointPos.x >= _activeRespawnPos.x - 1.0f || Vector3.Distance(checkpointPos, _initialPlayPos) > Vector3.Distance(_activeRespawnPos, _initialPlayPos))
            {
                _activeRespawnPos = checkpointPos;
                Debug.Log($"🚩【存檔點系統】已啟動新存檔點 Tag: RespawnPoint [{other.gameObject.name}]！重生座標更新為：{_activeRespawnPos}");
            }
        }
        // 放坑洞底部的死亡判定區
        else if (other.CompareTag("DeathZone") || other.name.Contains("DeathZone"))
        {
            // ★1018 天空掉到廢墟的固定速度墜落中：DeathZone 不算死。
            //   Root Cause（Editor.log）：每一次墜落都是「碰到 DeathZone → 觸發重生 → 黑屏甦醒」收場，玩家從來沒有真的落地（log 裡從沒出現「結束固定速度墜落（玩家已著地）」），
            //   所以演出變成：特寫光球 → 掉到一半被殺 → 黑屏 → 重生在空中再掉一次。這些 DeathZone 是舊做法（用死亡重生當作進廢墟）留下的，墜落路線會經過它們。
            //   墜落中先不理它，落地之後一切照舊；墜落超過 25 秒還沒落地才當作掉出地圖，照舊判死。
            PlayerMovement fallPm = GetComponent<PlayerMovement>();
            if (fallPm == null) fallPm = GetComponentInParent<PlayerMovement>();
            // ★1114 廢墟墜落拉長到約 31 秒（ruinsFallDurationScale 3＋通道加長兩格），上限從 25 放寬到 50，留足餘裕
            if (fallPm != null && fallPm.IsInControlledFall && fallPm.ControlledFallSeconds < 50f)
            {
                Debug.Log($"【墜落免死】固定速度墜落中碰到「{other.name}」（{other.transform.position.ToString("F1")}），玩家在 {transform.position.ToString("F1")}；墜落中不算死，要落地才算。已墜落 {fallPm.ControlledFallSeconds:F1} 秒");
                return;
            }
            if (!_isRespawning && !BoulderChallengeController.IsFailing)
            {
                Debug.Log($"【墜崖死亡】玩家碰到 DeathZone「{other.name}」（{other.transform.position.ToString("F1")}），玩家在 {transform.position.ToString("F1")}，觸發重生！");
                TriggerRespawn();
            }
        }
    }

    // 已經依照要求註解掉！這會避免玩家走到畫面邊緣時被鏡頭框誤判死亡！
    // 如果玩家掉出地圖邊緣需要死亡，請在洞口底部放一個 Tag 為 DeathZone 的 BoxCollider (IsTrigger = true)！
    private void OnTriggerExit(Collider other)
    {
        if (!this.enabled) return; 
        if (_isRespawning) return;

        // if (other.CompareTag("CameraBounds"))
        // {
        //     StopAllCoroutines();
        //     StartCoroutine(RespawnSequence(_lastSafeGroundPos));
        // }
    }

    // 觸發死亡重生轉場 (預設傳送到當前啟用的明確存檔點)
    public void TriggerRespawn()
    {
        PlayerRespawnSystem real = ForwardTarget();   // ★1008 不在玩家身上的，轉給玩家身上的
        if (real != null) { real.TriggerRespawn(); return; }

        bool wasBypass = _noDeathRumbleOnce;   // ★1207 救援升級（不是死亡）：這一次不震
        _noDeathRumbleOnce = false;

        this.enabled = true; // 強制開啟，確保重生不會因為被其他腳本停用而死鎖
        if (!_isRespawning)
        {
            // ★1207 手把震動：一般死亡（荒原以外；荒原有自己的死亡震動／死亡套件）。_isRespawning 擋住重入，一次死亡只震一次
            if (!wasBypass && !PadRumble.InDesert) PadRumble.Play(PadRumble.Settings.deathGeneric);
            // 巨石壓迫期間死亡（狼咬滿等）一律回 Challenge Player Spawn，不走一般存檔點
            if (BoulderChallengeController.TryGetChallengeRespawnPos(out Vector3 challengePos))
            {
                Debug.Log($"【重生系統】巨石挑戰失敗，重生至 Challenge Player Spawn：{challengePos}");
                StartCoroutine(RespawnSequence(challengePos));
                return;
            }
            Debug.Log($"【重生系統】TriggerRespawn() 正式啟動！將重生至存檔點：{_activeRespawnPos}");
            StartCoroutine(RespawnSequence(_activeRespawnPos));
        }
    }

    // ───────────── ★1206 鳥群擊落：墜落出畫面再黑幕 ─────────────
    [Header("★1206 鳥群擊落：墜落出畫面")]
    [Tooltip("被鳥打死時，先播落下動作、垂直穿過地板掉出畫面下緣，之後才開始漸黑重生。關掉＝照舊（原地直接漸黑）")]
    public bool birdDeathFallOffScreen = true;
    [Tooltip("死亡墜落的重力加速度（公尺／秒²）。越大掉得越快")]
    public float deathFallGravity = 30f;
    [Tooltip("死亡墜落一開始的向下速度（公尺／秒），避免起步太慢像飄著")]
    public float deathFallStartSpeed = 1.5f;
    [Tooltip("死亡墜落最長幾秒（保險：鏡頭或邊界算錯時，時間到就直接進漸黑）")]
    public float deathFallMaxSeconds = 1.6f;
    [Tooltip("★1207 被鳥打死時改演「鳥群吞沒」（十幾隻烏鴉包圍她、撲向鏡頭蓋住畫面，再接漸黑重生），取代上面的掉出畫面。取消打勾＝照舊掉出畫面。\n鳥群演出沒辦法開始（沒預製物、鏡頭不是正交）時也會自動退回掉出畫面。細節與參數見 BirdSwarmDeath.cs")]
    public bool birdDeathSwarm = true;

    private bool _fallOffScreenThisDeath;
    private bool _deathFallActive;
    private RigidbodyInterpolation _deathFallSavedInterp;

    /// <summary>
    /// ★1206 鳥群擊落專用：跟 TriggerRespawn() 一樣重生，但漸黑之前先讓她垂直掉出畫面下緣。
    /// 關閉開關、水下關卡時直接走一般 TriggerRespawn()。
    /// </summary>
    public void TriggerRespawnFallOffScreen()
    {
        PlayerRespawnSystem real = ForwardTarget();
        if (real != null) { real.TriggerRespawnFallOffScreen(); return; }

        if (!birdDeathFallOffScreen || IsUnderwaterLevel()) { TriggerRespawn(); return; }

        this.enabled = true;
        if (_isRespawning) return;

        if (PadRumble.InDesert) PadRumble.Play(PadRumble.Settings.birdHitDeath);   // ★1207 手把震動：被鳥撞死（只荒原）

        _fallOffScreenThisDeath = true;
        if (BoulderChallengeController.TryGetChallengeRespawnPos(out Vector3 challengePos))
        {
            Debug.Log($"【重生系統】鳥群擊落（巨石挑戰中），墜落後重生至 Challenge Player Spawn：{challengePos}");
            StartCoroutine(RespawnSequence(challengePos));
            return;
        }
        Debug.Log($"【重生系統】鳥群擊落：墜落出畫面後重生至存檔點：{_activeRespawnPos}");
        StartCoroutine(RespawnSequence(_activeRespawnPos));
    }

    /// <summary>★1211 玻璃館死亡演出用：她開始往下掉（關碰撞、播落下動作）。收尾跟鳥群墜落同一套，重生傳送前會自動還原。</summary>
    public void BeginCinematicFall() { BeginDeathFall(); }

    /// <summary>★1211 這一關重生黑幕的顏色，演出的黑幕用同一色才接得起來。</summary>
    public Color CurrentAbyssColor { get { return enableAtmosphericAbyssColor ? GetAtmosphericAbyssColor() : Color.black; } }

    /// <summary>★1206 死亡墜落開始：剛體改運動學、關碰撞（穿過地板、不觸發 DeathZone／存檔點）、動作固定在 Falling。</summary>
    private void BeginDeathFall()
    {
        _deathFallActive = true;
        if (_playerRb != null)
        {
            if (!_playerRb.isKinematic) { _playerRb.linearVelocity = Vector3.zero; _playerRb.angularVelocity = Vector3.zero; }
            _playerRb.isKinematic = true;
            _playerRb.detectCollisions = false;
            _deathFallSavedInterp = _playerRb.interpolation;
            _playerRb.interpolation = RigidbodyInterpolation.None;   // 直接搬位置，不要被內插拉回舊位置
        }
        PlayerMovement pm = GetMovement();
        if (pm != null) pm.SetDeathFallAnim(true);
    }

    /// <summary>★1206 死亡墜落收尾：還原碰撞、內插、動作旗標。可重複呼叫（傳送、強制收尾、保險都會叫）。</summary>
    private void EndDeathFall()
    {
        _fallOffScreenThisDeath = false;
        if (!_deathFallActive) return;
        _deathFallActive = false;
        SafeStep("死亡墜落收尾", () =>
        {
            Rigidbody rb = GetPlayerRigidbody();
            if (rb != null) { rb.detectCollisions = true; rb.interpolation = _deathFallSavedInterp; }
            PlayerMovement pm = GetMovement();
            if (pm != null) pm.SetDeathFallAnim(false);
        });
    }

    /// <summary>★1206 主角畫面上的最高點是否已經低於鏡頭下緣（用 Renderer 範圍，沒有就用碰撞框）。</summary>
    private bool IsPlayerBelowScreen(Camera cam)
    {
        if (cam == null) return true;   // 沒鏡頭＝沒辦法判斷，交給時間上限
        bool has = false;
        Bounds b = new Bounds(transform.position, Vector3.zero);
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (r == null || !r.enabled || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
        }
        if (!has)
        {
            Collider c = GetPlayerCollider();
            if (c != null) b = c.bounds;
        }
        float topY = b.max.y;
        return cam.WorldToViewportPoint(new Vector3(b.center.x, topY, b.center.z)).y < -0.05f;
    }

    /// <summary>★1206 垂直往下加速掉，X、Z 不動，直到掉出鏡頭下緣或超過時間上限。用不受暫停影響的時間。</summary>
    private IEnumerator DeathFallOffScreen()
    {
        BeginDeathFall();
        Camera cam = _mainCam != null ? _mainCam : Camera.main;
        Vector3 pos = _playerRb != null ? _playerRb.position : transform.position;
        float vy = -Mathf.Abs(deathFallStartSpeed);
        float elapsed = 0f;
        float maxSec = Mathf.Max(0.1f, deathFallMaxSeconds);

        while (elapsed < maxSec && !IsPlayerBelowScreen(cam))
        {
            float dt = Time.unscaledDeltaTime;
            elapsed += dt;
            vy -= Mathf.Abs(deathFallGravity) * dt;
            pos.y += vy * dt;
            transform.position = pos;
            if (_playerRb != null) _playerRb.position = pos;
            yield return null;
        }
    }

    [Header("★1011 廢墟重生")]
    [Tooltip("在廢墟死亡時，只重置狼（WolfEnemy／WolfSpawner），光球、石牆、巨石進度不復原。關掉＝照舊，全場景重置")]
    public bool resetOnlyWolvesInRuins = true;

    /// <summary>重生點是不是在廢墟區域裡（Area_Ruined 的範圍；找不到就用名字有 Ruin 的 GameArea）。</summary>
    private static bool IsInRuins(Vector3 pos)
    {
        foreach (GameArea area in Object.FindObjectsByType<GameArea>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (area == null || !area.gameObject.name.Contains("Ruin")) continue;
            Collider c = area.GetComponent<Collider>();
            if (c == null) continue;
            Bounds b = c.bounds;
            if (pos.x >= b.min.x && pos.x <= b.max.x && pos.y >= b.min.y && pos.y <= b.max.y) return true;
        }
        return false;
    }

    // 觸發強制傳送到「指定位置」的重生轉場
    public void TriggerRespawn(Vector3 customSpawnPos)
    {
        PlayerRespawnSystem real = ForwardTarget();   // ★1008
        if (real != null) { real.TriggerRespawn(customSpawnPos); return; }

        this.enabled = true;
        if (!_isRespawning)
        {
            Debug.Log($"【重生系統】TriggerRespawn({customSpawnPos}) 正式啟動！（{gameObject.name}）");
            StartCoroutine(RespawnSequence(customSpawnPos));
        }
    }

    // ───────────── ★1108 救援（卡石、卡 BUG）：只搬人，不死、不重置世界 ─────────────
    private readonly System.Collections.Generic.List<float> _rescueTimes = new System.Collections.Generic.List<float>();
    private const float RescueEscalateWindow = 40f;

    private Collider GetPlayerCollider()
    {
        Collider c = GetComponent<Collider>();
        if (c == null) c = GetComponentInChildren<Collider>();
        return c;
    }

    /// <summary>
    /// 把玩家直接搬到 pos 附近（被石頭包住就找最近的空位）。沒有死亡演出、沒有任何機關被重置，
    /// 世界維持原樣——玩家已經做過的事不會被洗掉。轉場進行中回傳 false。
    /// </summary>
    public bool RescueTo(Vector3 pos, string reason)
    {
        PlayerRespawnSystem real = ForwardTarget();
        if (real != null) return real.RescueTo(pos, reason);
        if (_isRespawning || _isTeleporting) return false;

        Vector3 target = pos;
        SafeStep("救援落點檢查", () =>
        {
            target = PlayerSafeSpot.FindFree(GetPlayerCollider(), transform, pos, out bool moved);
            if (moved) Debug.Log($"【救援】原落點 {pos.ToString("F2")} 被包在固體裡，改放最近的空位 {target.ToString("F2")}");
        });

        Rigidbody rb = GetPlayerRigidbody();
        PlayerMovement pm = GetMovement();
        if (pm != null) pm.WarpTo(target); else transform.position = target;
        if (rb != null)
        {
            rb.position = target;
            if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
        }
        SafeStep("救援鏡頭對位", () =>
        {
            foreach (CinemachineCamera vcam in FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None))
                vcam.PreviousStateIsValid = false;   // 不讓鏡頭從卡住處「甩」過去
        });
        Debug.Log($"【救援】{reason} → 搬到 {target.ToString("F2")}（沒有死亡、沒有重置機關）");
        return true;
    }

    /// <summary>
    /// 救援回存檔點，逐級加重（同一個 40 秒內再次需要救援就升級）：
    ///  1. 只搬到存檔點（世界不動）
    ///  2. 走完整重生（存檔點之後的機關重置，各機關自己的「存檔點之前保留」規則照常生效）——卡 BUG 的機關也靠這步復原
    ///  3. 搬回這一關起點
    /// 所有卡住的救援（石頭救援、脫困系統）都走這裡，升級邏輯只有一份，不會各自重複升級。
    /// </summary>
    public void RescueToCheckpoint(string reason)
    {
        PlayerRespawnSystem real = ForwardTarget();
        if (real != null) { real.RescueToCheckpoint(reason); return; }
        if (_isRespawning || _isTeleporting) return;

        float now = Time.unscaledTime;
        _rescueTimes.RemoveAll(t => now - t > RescueEscalateWindow);
        _rescueTimes.Add(now);
        int n = _rescueTimes.Count;

        if (n == 1) { RescueTo(_activeRespawnPos, reason); return; }
        if (n == 2)
        {
            Debug.LogWarning($"【救援】{RescueEscalateWindow:F0} 秒內第 2 次卡住（{reason}）→ 改走完整重生，把存檔點之後的機關也重置");
            GameRecoveryGuard.ReportSoftLock("RescueEscalated", reason + "\n（只搬人沒用，已改走完整重生）");
            _noDeathRumbleOnce = true;   // ★1207 救援不是死亡：不放死亡震動
            TriggerRespawn();
            return;
        }
        Debug.LogWarning($"【救援】{RescueEscalateWindow:F0} 秒內第 {n} 次卡住（{reason}）→ 搬回這一關起點");
        GameRecoveryGuard.ReportSoftLock("RescueEscalated", reason + "\n（完整重生也沒用，已搬回這一關起點，需要人看）");
        RescueTo(_initialPlayPos, reason);
    }

    [Header("★1104 死亡時自然落下")]
    [Tooltip("在空中死亡（被鳥打到等）時，漸黑期間讓她照重力落下，而不是掛在半空。關掉＝照舊（速度整個歸零）")]
    public bool fallNaturallyOnDeath = true;

    [Tooltip("從死亡那一點最多往下落幾公尺就停住（掉進深淵的死亡不要讓鏡頭一路追下去）")]
    public float deathFallMaxMeters = 12f;

    /// <summary>★1104 死亡漸黑期間的速度：水平歸零；垂直保留（落地了、水下、或已經落夠遠就歸零）。</summary>
    private Vector3 KeepFallVelocity(float deathY)
    {
        if (!fallNaturallyOnDeath || _playerRb == null || IsUnderwaterLevel()) return Vector3.zero;
        float vy = _playerRb.linearVelocity.y;
        if (vy >= 0f) vy = 0f;                                                   // 往上衝的也讓她直接開始落下
        if (deathY - _playerRb.position.y >= Mathf.Max(1f, deathFallMaxMeters)) vy = 0f;   // 落夠遠了
        return new Vector3(0f, vy, 0f);
    }

    // ===================================
    // 電影級沉浸轉場演出 (Cinematic Respawn Sequence)
    // ===================================
    IEnumerator RespawnSequence(Vector3 spawnPos)
    {
        _isRespawning = true;
        IsAnyRespawning = true;  // 全域通知：重生開始
        _isWaitingForPlayerMove = false;
        if (!PadRumble.InDesert) PadRumble.ClearAllContinuous();   // ★1207 重生：拖箱、狼拉扯、墜落…所有持續震動一律斷掉（荒原不動）

        // 強制確保 UI 一定存在
        if (_fadeImage == null || _messageText == null) CreatePersistentUI();
        
        if (_fadeImage != null)
        {
            _fadeImage.gameObject.SetActive(true);
        }
        else
        {
            Debug.LogError("致命錯誤：無法生成或找到漸黑 UI，轉場將會失去視覺效果！");
        }

        // 強制凍結主角操作，防止漸黑期間按 WASD 破壞重生流程
        PlayerMovement pmCompStart = GetMovement();
        if (pmCompStart != null)
        {
            pmCompStart.isCutsceneFrozen = true;
        }

        // 清除物理動力
        // ★1104 在空中被打到（鳥、爪子…）：只停水平，垂直速度保留，她會自然落下，不會整段漸黑都掛在半空。
        //   水下由浮力系統接管，照舊整個歸零。
        float deathY = _playerRb != null ? _playerRb.position.y : 0f;
        if (_playerRb != null && !_playerRb.isKinematic)
        {
            _playerRb.linearVelocity = KeepFallVelocity(deathY);
            _playerRb.angularVelocity = Vector3.zero;
        }

        // 播放死亡音效 (觸發死亡當下立即響起)
        if (deathSFX != null)
        {
            PlayDirectSFX(deathSFX, sfxVolume);
            Debug.Log($"💀【死亡系統】觸發死亡，播放死亡音效: {deathSFX.name}");
        }

        // ★1206 鳥群擊落：先垂直掉出畫面下緣，才開始漸黑與悶音（音效已在擊落當下播過）
        // ★1207 改成先演「鳥群吞沒」（包圍→撲向鏡頭蓋住畫面，畫面蓋成深色），演不了就退回原本的掉出畫面。
        //   蓋住之後照原本的漸黑、清狀態、傳送流程往下走；鳥群與它的黑幕等漸黑到全黑（下面）才收掉，沒有閃爍。
        BirdSwarmDeath swarm = null;
        if (_fallOffScreenThisDeath)
        {
            bool swarmed = false;
            if (birdDeathSwarm)
            {
                Color swarmColor = enableAtmosphericAbyssColor ? GetAtmosphericAbyssColor() : Color.black;
                swarmed = BirdSwarmDeath.TryBegin(transform, swarmColor, out swarm);
            }
            if (swarmed)
            {
                float swarmGuard = 0f;   // 保險：最多等 8 秒（演出約 5.1 秒，BirdSwarmDeath 自己也有 10 秒超時）
                while (swarm != null && !swarm.Covered && swarmGuard < 8f) { swarmGuard += Time.unscaledDeltaTime; yield return null; }
            }
            else
            {
                yield return DeathFallOffScreen();
            }
        }

        // 取得關卡專屬大氣深淵色與啟動聽覺沉水濾波
        Color abyssColor = enableAtmosphericAbyssColor ? GetAtmosphericAbyssColor() : Color.black;
        SafeStep("死亡悶音", () => SetAudioMuffle(true, fadeDuration));

        // 1. S型非線性電影沉入深淵 (SmoothStep Easing)
        float timer = 0f;
        while (timer < fadeDuration)
        {
            timer += Time.unscaledDeltaTime; // 使用不受時間暫停影響的真實時間
            float t = Mathf.SmoothStep(0f, 1f, timer / fadeDuration);
            if (_fadeImage != null)
            {
                _fadeImage.color = new Color(abyssColor.r, abyssColor.g, abyssColor.b, t);
            }
            if (_playerRb != null && !_playerRb.isKinematic)
            {
                _playerRb.linearVelocity = KeepFallVelocity(deathY);   // ★1104 水平停住、垂直照重力落下
            }
            yield return null;
        }

        if (_fadeImage != null)
            _fadeImage.color = new Color(abyssColor.r, abyssColor.g, abyssColor.b, 1f);

        // ★1207 重生黑幕已經全黑：鳥群與它的黑幕可以收掉了（沒有鳥群演出時是 null，什麼都不做）
        if (swarm != null) swarm.Release();

        // --- 【重生規則】先清除所有負面效果，再傳送 ---
        SafeStep("清除負面效果", () =>
        {
            PlayerPetrification petrify = GetPetrification();
            if (petrify != null) petrify.ClearAllNegativeEffects();
        });

        // ★1206 ClearAllNegativeEffects 會把剛體解成非運動學（還有重力）；死亡墜落的她還在畫面下方、碰撞也還關著，傳送之前維持不動
        if (_deathFallActive && _playerRb != null)
        {
            SafeStep("死亡墜落保持不動", () =>
            {
                _playerRb.isKinematic = true;
            });
        }

        // --- 呼叫全場景所有 IResettable 物件進行重置 (包含鏡牆演出、光球、黑影怪物、燭火、可破壞地板等) ---
        // ★1011 廢墟：在企劃放的重生點重生，只重置狼（光球、石牆、巨石進度都不復原）
        bool wolvesOnly = resetOnlyWolvesInRuins && IsInRuins(spawnPos);
        if (wolvesOnly) Debug.Log("【重生系統】廢墟重生：只重置狼，光球與其他機關維持現狀");
        MonoBehaviour[] allScripts = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var script in allScripts)
        {
            if (wolvesOnly && !(script is WolfEnemy) && !(script is WolfSpawner)) continue;
            if (script is IResettable resettable && script.gameObject != this.gameObject)
            {
                // ★1108 任何一個機關重置出錯，只略過它自己，不能讓整段重生被砍斷（玩家會卡在黑幕）
                try { resettable.ResetToInitialState(); }
                catch (System.Exception e)
                {
                    Debug.LogWarning($"【重生保護】機關「{script.GetType().Name}（{script.gameObject.name}）」重置出錯，已略過、重生繼續：{e.GetType().Name}: {e.Message}");
                    GameRecoveryGuard.ReportCaught(e, "重置機關 " + script.GetType().Name);
                }
            }
        }

        // ★1002 全場景 IResettable 跑完、玩家還沒傳送的這一刻（黑屏中）通知外部。
        //   BoulderChallengeController 用它把巨石放回 Boulder Spawn——必須在這之後，否則會被拉桿的重置蓋回原位。
        // ★1108 每個訂閱者各包一層，其中一個出錯不影響其他人與後面的傳送
        if (OnResettablesReset != null)
        {
            foreach (System.Delegate d in OnResettablesReset.GetInvocationList())
            {
                System.Action handler = (System.Action)d;
                SafeStep("重置完成通知（" + handler.Method.DeclaringType?.Name + "）", handler);
            }
        }

        // --- 傳送至明確存檔點並精準貼合地表 ---
        PlayerMovement pmComponent = GetMovement();
        Vector3 targetPos = spawnPos;

        bool isUnderwater = IsUnderwaterLevel();

        // 向下發射射線偵測地表，精確將玩家雙腳置於地面上，防止懸空掉落
        // ★ 水下不做這件事：存檔點本來就在水中，貼地會把玩家拉到海床，落點遠低於存檔高度
        if (!isUnderwater)
        {
            RaycastHit hit;
            int layerMask = ~LayerMask.GetMask("Player", "Ignore Raycast", "UI");
            if (Physics.Raycast(spawnPos + Vector3.up * 3.0f, Vector3.down, out hit, 30.0f, layerMask, QueryTriggerInteraction.Ignore))
            {
                float halfHeight = 1.0f;
                CapsuleCollider cc = GetComponent<CapsuleCollider>();
                if (cc != null) halfHeight = cc.height * 0.5f;
                else
                {
                    BoxCollider bc = GetComponent<BoxCollider>();
                    if (bc != null) halfHeight = bc.size.y * 0.5f;
                }
                targetPos = new Vector3(spawnPos.x, hit.point.y + halfHeight + 0.05f, spawnPos.z);
            }
        }
        else
        {
            Debug.Log($"🌊【重生系統】水下關卡：跳過向下貼地，直接重生於存檔座標 {targetPos}");
        }

        // ★1108 存檔點如果剛好被包在石頭／牆裡，玩家重生就會再卡一次：找最近的空位。本來就沒問題時原樣不動。
        SafeStep("重生點檢查", () =>
        {
            Vector3 free = PlayerSafeSpot.FindFree(GetPlayerCollider(), transform, targetPos, out bool moved);
            if (moved) { Debug.Log($"【重生系統】重生點 {targetPos.ToString("F2")} 被包在固體裡，改放最近的空位 {free.ToString("F2")}"); targetPos = free; }
        });

        EndDeathFall();   // ★1206 傳送前還原碰撞、內插與動作旗標（沒有墜落時什麼都不做）
        transform.position = targetPos;
        if (_playerRb != null)
        {
            _playerRb.position = targetPos;
            _playerRb.isKinematic = false;   // 先解 kinematic 再歸零速度，否則 Unity 噴「Setting linear velocity of a kinematic body」
            _playerRb.linearVelocity = Vector3.zero;
            _playerRb.angularVelocity = Vector3.zero;
            // 水下的重力/浮力由 PlayerMovement 的浮力系統每 FixedUpdate 接管，這裡不要插手
            if (!isUnderwater) _playerRb.useGravity = true;
        }
        if (pmComponent != null)
        {
            pmComponent.WarpTo(targetPos);
            pmComponent.isCutsceneFrozen = true;
            pmComponent.ResetSwimStamina();   // 力竭狀態下溺斃 → 重生後仍力竭 → 浮不上來的死亡迴圈
        }

        // 在黑屏期間讓物理自然沉降數幀，確保玩家完全穩固著地
        // ★ 水下跳過：這裡等的是「落地」，水中沒有地面可落，多等這 8 幀只會讓玩家又往下沉一段
        if (!isUnderwater)
        {
            for (int i = 0; i < 8; i++)
            {
                yield return new WaitForFixedUpdate();
            }
        }
        if (_playerRb != null && !_playerRb.isKinematic)
        {
            _playerRb.linearVelocity = Vector3.zero;
            _playerRb.angularVelocity = Vector3.zero;
        }

        if (_mainCam != null)
        {
          try   // ★1108 攝影機重新對位出錯不能砍斷整段重生
          {
            GameObject customTarget = GameObject.Find("CameraFollowTarget");
            if (customTarget != null) {
                customTarget.SendMessage("UpdatePosition", SendMessageOptions.DontRequireReceiver);
                Vector3 camPos = transform.position + cameraOffsetFromPlayer;
                camPos.y = customTarget.transform.position.y;
                _mainCam.transform.position = camPos;
            } else {
                _mainCam.transform.position = transform.position + cameraOffsetFromPlayer;
            }
            Transform targetFollow = (pmComponent != null) ? pmComponent.GetCameraTarget() : this.transform;

            // 尋找新版 CinemachineCamera
            CinemachineCamera[] vcams3 = FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None);
            foreach (var vcam in vcams3)
            {
                vcam.PreviousStateIsValid = false;
                var t = vcam.Target;
                t.TrackingTarget = targetFollow;
                vcam.Target = t;
                vcam.Follow = targetFollow;
            }

            // 尋找舊版 CinemachineVirtualCamera
            CinemachineVirtualCamera[] vcamsLegacy = FindObjectsByType<CinemachineVirtualCamera>(FindObjectsSortMode.None);
            foreach (var vcam in vcamsLegacy)
            {
                vcam.PreviousStateIsValid = false;
                vcam.Follow = targetFollow;
            }

            // 尋找 CinemachineVirtualCameraBase (防呆備用)
            CinemachineVirtualCameraBase[] vcamsBase = FindObjectsByType<CinemachineVirtualCameraBase>(FindObjectsSortMode.None);
            foreach (var vcam in vcamsBase)
            {
                vcam.PreviousStateIsValid = false;
                vcam.Follow = targetFollow;
            }
          }
          catch (System.Exception e)
          {
            Debug.LogWarning("【重生保護】攝影機重新對位出錯，已略過、重生繼續：" + e.GetType().Name + ": " + e.Message);
            GameRecoveryGuard.ReportCaught(e, "重生攝影機對位");
          }
        }

        // --- 詩意微光文字 (可自由在 Inspector 開關) ---
        if (showRespawnText && _messageText != null && _messageCanvasGroup != null)
        {
            _messageText.text = encouragements[Random.Range(0, encouragements.Length)];
            _messageCanvasGroup.alpha = 1f;
            _messageText.gameObject.SetActive(true);
        }

        // 2. 深淵停頓（★1021 第一次死亡漫畫可按鍵跳過：漫畫播完就提早結束停頓，否則照 blackScreenTime 等。旗標在 FirstWolfDeathStory.ReleaseBlackEarly）
        {
            float held = 0f;
            while (held < blackScreenTime)
            {
                if (FirstWolfDeathStory.ReleaseBlackEarly && held >= 0.6f) break;
                held += Time.unscaledDeltaTime;
                yield return null;
            }
            FirstWolfDeathStory.ReleaseBlackEarly = false;
        }

        // 聽覺破曉恢復
        SafeStep("聽覺恢復", () => SetAudioMuffle(false, fadeDuration));

        // ★【重生音效】在畫面黑化停頓後、開始漸漸變亮破曉甦醒時播放 (重生的一半)
        if (respawnSFX != null)
        {
            SafeStep("重生音效", () => PlayDirectSFX(respawnSFX, sfxVolume));
            Debug.Log($"✨【重生系統】黑屏甦醒，開始漸漸變亮並播放重生音效: {respawnSFX.name}");
        }

        // 3. S型非線性破曉甦醒 (SmoothStep Easing 漸漸變亮)
        timer = 0f;
        while (timer < fadeDuration)
        {
            timer += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(1f, 0f, timer / fadeDuration);
            if (_fadeImage != null)
            {
                _fadeImage.color = new Color(abyssColor.r, abyssColor.g, abyssColor.b, t);
            }
            yield return null;
        }
        if (_fadeImage != null)
        {
            _fadeImage.color = new Color(abyssColor.r, abyssColor.g, abyssColor.b, 0f);
            _fadeImage.gameObject.SetActive(false); 
        }

        // 4. 破曉完全變亮後，維持 0.5 秒安全緩衝停頓期 (期間機制與玩家操作維持暫停待命)
        yield return new WaitForSecondsRealtime(0.5f);

        // ===================================================================
        // 【重生完成最終執行點】：0.5 秒緩衝期過後，正式解鎖玩家與啟用全場景機制
        // ===================================================================
        PlayerPetrification petrifyFinal = GetPetrification();
        if (petrifyFinal != null)
        {
            petrifyFinal.ClearAllNegativeEffects(); // graceTimer 刷新為 respawnGraceDuration（預設 0.5 秒，不是 5 秒；真正的 5 秒保護是下面的 PostRespawnGuard）
        }

        // 確保 Rigidbody 和 PlayerMovement 正常
        Rigidbody rbComp = GetPlayerRigidbody();
        if (rbComp != null)
        {
            rbComp.isKinematic = false;
            rbComp.useGravity = true;
        }
        PlayerMovement pm = GetMovement();
        if (pm != null)
        {
            pm.enabled = true;
            pm.freezeHorizontal = false;
            pm.isCutsceneFrozen = false;
        }

        // 正式解除全域重生旗標（此時鳥敵人與假掩體正式開始執行機制）
        _isRespawning = false;
        IsAnyRespawning = false;
        _isWaitingForPlayerMove = true;

        // 啟動守護協程，5 秒內每幀主動監控確保玩家可動
        StartCoroutine(PostRespawnGuard());
    }

    /// <summary>
    /// 重生後的安全守護協程。持續 5 秒，每幀監控玩家狀態。
    /// 若偵測到玩家還在石化/鎖定狀態，立刻強制清除。
    /// 這是最後一道防線，確保「重生 = 玩家一定能動」這個規則絕對成立。
    /// </summary>
    private IEnumerator PostRespawnGuard()
    {
        float elapsed = 0f;
        float guardDuration = 5f;

        PlayerPetrification petrifyRef = GetComponent<PlayerPetrification>();
        while (elapsed < guardDuration)
        {
            elapsed += Time.deltaTime;

            // ★不打架：玩家自己按住 ⬇/S 硬撐出來的石化是刻意的，不是殘留；
            //   文字卡／鏡牆／怪物特寫的硬鎖也不能在這裡被每幀強拆。
            //   （原本每幀清一次、下一幀又被按回去，log 一秒噴幾十行、角色抖動）
            if ((petrifyRef != null && petrifyRef.IsBracing) || PlayerMovement.IsHardCutsceneLocked)
            {
                yield return null;
                continue;
            }

            // 確保 Rigidbody 不被鎖死
            if (_playerRb != null && _playerRb.isKinematic)
            {
                _playerRb.isKinematic = false;
                Debug.LogWarning("[PostRespawnGuard] 偵測到 isKinematic = true，已強制解除！");
            }

            // ★0909：constraints 被鎖成 FreezeAll 也一樣是「不能動」，而且原本這裡不管它，
            //   所以演出鎖沒放乾淨的話連重生都救不回來，玩家只能重開遊戲。
            //   重生的規則是「重生＝玩家一定能動」，這裡補上。
            if (_playerRb != null && _playerRb.constraints == RigidbodyConstraints.FreezeAll)
            {
                PlayerCutsceneHold.ForceReleaseAll();
                _playerRb.constraints = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionZ;
                Debug.LogWarning("[PostRespawnGuard] 偵測到 Rigidbody 被鎖成 FreezeAll（演出鎖沒放乾淨），已強制還原成標準約束！");
            }

            // 確保 PlayerMovement 是啟用的
            PlayerMovement pm = GetComponent<PlayerMovement>();
            if (pm != null)
            {
                if (!pm.enabled) pm.enabled = true;
                if (pm.freezeHorizontal) pm.freezeHorizontal = false;
                if (pm.isCutsceneFrozen) pm.isCutsceneFrozen = false;
            }

            // 若偵測到玩家被石化，立刻清除
            PlayerPetrification petrify = GetComponent<PlayerPetrification>();
            if (petrify != null && petrify.isPetrified)
            {
                Debug.LogWarning("[PostRespawnGuard] 重生後偵測到石化狀態殘留，強制清除！");
                petrify.ClearAllNegativeEffects();
            }

            yield return null;
        }
    }

    IEnumerator FadeOutText()
    {
        float duration = 1.0f;
        float timer = 0f;
        while (timer < duration)
        {
            timer += Time.unscaledDeltaTime;
            if (_messageCanvasGroup != null)
                _messageCanvasGroup.alpha = Mathf.Lerp(1f, 0f, timer / duration);
            yield return null;
        }
        if (_messageText != null) _messageText.gameObject.SetActive(false);
    }

    // ===================================
    // UI 建立 (修改為全英文與絕對安全層面)
    // ===================================
    private void CreatePersistentUI()
    {
        try 
        {
            // 如果玩家有拉自訂的 UI 元件，就優先使用它們
            if (customFadeImage != null && customMessageText != null)
            {
                _fadeImage = customFadeImage;
                _messageText = customMessageText;
                _messageCanvasGroup = customMessageCanvasGroup;
                
                // 確保文字一開始是隱藏的
                _messageText.gameObject.SetActive(false);
                return;
            }

            if (GameObject.Find("RespawnCanvas_System") != null)
            {
                // 如果場景中已經有之前程式生成的 Canvas，就抓取下來用
                GameObject existingCanvas = GameObject.Find("RespawnCanvas_System");
                
                // 【關鍵防護】確保 Canvas 絕對位於最外層 (Root)，不繼承任何玩家或其它物件的縮放與旋轉！
                existingCanvas.transform.SetParent(null);
                existingCanvas.transform.localScale = Vector3.one;
                // 將 Canvas 移到極遠的坐標，使其在 Scene 視窗中飛走，不遮擋場景！
                existingCanvas.transform.localPosition = new Vector3(-10000f, -10000f, 0f);
                existingCanvas.transform.localRotation = Quaternion.identity;

                Canvas canvas = existingCanvas.GetComponent<Canvas>();
                if (canvas == null)
                {
                    canvas = existingCanvas.AddComponent<Canvas>();
                }
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 999;

                if (existingCanvas.GetComponent<CanvasScaler>() == null)
                {
                    existingCanvas.AddComponent<CanvasScaler>();
                }
                if (existingCanvas.GetComponent<UnityEngine.UI.GraphicRaycaster>() == null)
                {
                    existingCanvas.AddComponent<UnityEngine.UI.GraphicRaycaster>();
                }

                Transform canvasTrans = existingCanvas.transform;
                Transform fadeTrans = canvasTrans.Find("FadeBlackScreen");
                Transform textTrans = canvasTrans.Find("MessageGlowText");
                if (fadeTrans != null) _fadeImage = fadeTrans.GetComponent<Image>();
                if (textTrans != null) 
                {
                    _messageText = textTrans.GetComponent<Text>();
                    _messageCanvasGroup = textTrans.GetComponent<CanvasGroup>();
                }

                return;
            }

            // --- 以下是自動生成的後備方案 ---
            GameObject canvasObj = new GameObject("RespawnCanvas_System");
            // 將 Canvas 移到極遠的坐標，使其在 Scene 視窗中飛走，不遮擋場景！
            canvasObj.transform.localPosition = new Vector3(-10000f, -10000f, 0f);
            Canvas canvasComp = canvasObj.AddComponent<Canvas>();
            canvasComp.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasComp.sortingOrder = 999; 
            canvasObj.AddComponent<CanvasScaler>();
            canvasObj.AddComponent<UnityEngine.UI.GraphicRaycaster>(); // 【修復】加入圖形射線偵測，使按鈕能被點擊

            GameObject fadeObj = new GameObject("FadeBlackScreen");
            fadeObj.transform.SetParent(canvasObj.transform, false);
            _fadeImage = fadeObj.AddComponent<Image>();
            _fadeImage.color = new Color(0, 0, 0, 0f); 
            
            RectTransform fadeRect = _fadeImage.GetComponent<RectTransform>();
            fadeRect.anchorMin = Vector2.zero;
            fadeRect.anchorMax = Vector2.one;
            fadeRect.sizeDelta = Vector2.zero;
            fadeRect.anchoredPosition = Vector2.zero;
            _fadeImage.gameObject.SetActive(false);

            GameObject textObj = new GameObject("MessageGlowText");
            textObj.transform.SetParent(canvasObj.transform, false);
            _messageCanvasGroup = textObj.AddComponent<CanvasGroup>();
            _messageText = textObj.AddComponent<Text>();
            
            Font fallbackFont = (Font)Resources.GetBuiltinResource(typeof(Font), "LegacyRuntime.ttf");
            if (fallbackFont == null) fallbackFont = Font.CreateDynamicFontFromOSFont("Arial", 50);
            if (fallbackFont != null) _messageText.font = fallbackFont;

            _messageText.fontSize = 32; 
            _messageText.fontStyle = FontStyle.Normal;
            _messageText.color = new Color(0.92f, 0.94f, 0.98f, 0.8f); // 典雅半透明月光銀白
            _messageText.alignment = TextAnchor.LowerCenter; // 螢幕正下方置中
            _messageText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _messageText.verticalOverflow = VerticalWrapMode.Overflow;

            RectTransform textRect = _messageText.GetComponent<RectTransform>();
            textRect.anchorMin = new Vector2(0.5f, 0f); 
            textRect.anchorMax = new Vector2(0.5f, 0f);
            textRect.pivot = new Vector2(0.5f, 0f);     
            textRect.sizeDelta = new Vector2(900, 100);
            textRect.anchoredPosition = new Vector2(0, 80); // 距螢幕底邊 80px
            
            Color glowColor = new Color(0.8f, 0.85f, 1f, 0.25f); // 空靈微光
            Outline glow = textObj.AddComponent<Outline>();
            glow.effectColor = glowColor;
            glow.effectDistance = new Vector2(1, -1);

            _messageText.gameObject.SetActive(false);
        }
        catch (System.Exception ex)
        {
            Debug.LogError("生成 UI 當機: " + ex.Message);
        }
    }

    private Color GetAtmosphericAbyssColor()
    {
        string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.ToLower();
        if (sceneName.Contains("underwater"))
        {
            return new Color(0.015f, 0.035f, 0.08f, 1f); // 深海幽藍黑 #040914
        }
        else if (sceneName.Contains("desert"))
        {
            return new Color(0.08f, 0.045f, 0.02f, 1f); // 暮光流沙黑 #140C05
        }
        else if (sceneName.Contains("dark"))
        {
            return new Color(0.02f, 0.02f, 0.03f, 1f); // 黯鏡墨夜黑 #050508
        }
        else
        {
            return new Color(0.04f, 0.045f, 0.065f, 1f); // 廢墟/天空玄青冷灰黑 #0A0C11
        }
    }

    private void SetupAudioFilter()
    {
        Camera cam = Camera.main ?? Object.FindFirstObjectByType<Camera>();
        if (cam != null)
        {
            // 跳過水下深度音效自己的 filter，兩個各管各的
            _audioFilter = null;
            foreach (AudioLowPassFilter f in cam.GetComponents<AudioLowPassFilter>())
            {
                if (f != UnderwaterDepthAudio.OwnedFilter) { _audioFilter = f; break; }
            }
            // ★1108 Unity 一台相機只能掛一個 AudioLowPassFilter：水下深度音效已經掛了，再 AddComponent 會被拒絕並回傳 null，
            //   下一行 .cutoffFrequency 就 NullReference，整段溺水重生（漸黑→傳送→漸亮）被砍掉。
            //   所以只有「相機上完全沒有」才自己加；已經有別人的就不加、這次不做悶音（水下深度音效本來就在悶音）。
            if (_audioFilter == null && cam.GetComponent<AudioLowPassFilter>() == null)
            {
                _audioFilter = cam.gameObject.AddComponent<AudioLowPassFilter>();
            }
            if (_audioFilter == null) return;
            _audioFilter.cutoffFrequency = 22000f;
            _audioFilter.enabled = false;
        }
    }

    private void SetAudioMuffle(bool muffle, float duration = 0.4f)
    {
        if (!enableAudioLowPassMuffle) return;
        if (_audioFilter == null) SetupAudioFilter();
        if (_audioFilter != null)
        {
            _audioFilter.enabled = true;
            StopCoroutine("AudioMuffleRoutine");
            StartCoroutine(AudioMuffleRoutine(muffle ? 400f : 22000f, duration, !muffle));
        }
    }

    private IEnumerator AudioMuffleRoutine(float targetFreq, float duration, bool disableOnFinish)
    {
        if (_audioFilter == null) yield break;
        float startFreq = _audioFilter.cutoffFrequency;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / duration);
            _audioFilter.cutoffFrequency = Mathf.Lerp(startFreq, targetFreq, t);
            yield return null;
        }
        _audioFilter.cutoffFrequency = targetFreq;
        if (disableOnFinish) _audioFilter.enabled = false;
    }

    /// <summary>
    /// 觸發玩家傳送過渡效果 (漸黑 -> 傳送與相機對齊 -> 漸亮)
    /// </summary>
    public void TriggerTeleport(Vector3 destinationPos)
    {
        PlayerRespawnSystem real = ForwardTarget();   // ★1008
        if (real != null) { real.TriggerTeleport(destinationPos); return; }

        if (!this.enabled) return;
        if (!_isRespawning && !_isTeleporting)
        {
            StartCoroutine(TeleportSequence(destinationPos));
        }
    }

    private IEnumerator TeleportSequence(Vector3 destPos)
    {
        _isTeleporting = true;

        PlayerMovement pmComponent = GetComponent<PlayerMovement>();
        if (pmComponent != null)
        {
            pmComponent.isCutsceneFrozen = true; // 立即定住玩家，鎖定所有輸入與移動
        }

        // 確保 UI 組件存在
        if (_fadeImage == null || _messageText == null) CreatePersistentUI();

        if (_fadeImage != null)
        {
            _fadeImage.gameObject.SetActive(true);
        }

        // 停止物理慣性
        if (_playerRb != null && !_playerRb.isKinematic)
        {
            _playerRb.linearVelocity = Vector3.zero;
            _playerRb.angularVelocity = Vector3.zero;
        }

        // 1. 畫面漸黑
        float timer = 0f;
        while (timer < fadeDuration)
        {
            timer += Time.unscaledDeltaTime;
            if (_fadeImage != null)
            {
                _fadeImage.color = new Color(0, 0, 0, Mathf.Lerp(0f, 1f, timer / fadeDuration));
            }
            yield return null;
        }
        if (_fadeImage != null)
            _fadeImage.color = new Color(0, 0, 0, 1f);

        // 2. 執行傳送 (同時處理玩家與攝影機跟隨點)
        if (pmComponent != null)
        {
            pmComponent.WarpTo(destPos);
        }
        else
        {
            transform.position = destPos;
        }

        if (_mainCam != null)
        {
            GameObject customTarget = GameObject.Find("CameraFollowTarget");
            if (customTarget != null) {
                customTarget.SendMessage("UpdatePosition", SendMessageOptions.DontRequireReceiver);
                Vector3 camPos = transform.position + cameraOffsetFromPlayer;
                camPos.y = customTarget.transform.position.y;
                _mainCam.transform.position = camPos;
            } else {
                _mainCam.transform.position = transform.position + cameraOffsetFromPlayer;
            }
            Transform targetFollow = (pmComponent != null) ? pmComponent.GetCameraTarget() : this.transform;

            // 重置 Cinemachine
            CinemachineCamera[] vcams3 = FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None);
            foreach (var vcam in vcams3)
            {
                vcam.PreviousStateIsValid = false;
                var t = vcam.Target;
                t.TrackingTarget = targetFollow;
                vcam.Target = t;
                vcam.Follow = targetFollow;
            }
            CinemachineVirtualCamera[] vcamsLegacy = FindObjectsByType<CinemachineVirtualCamera>(FindObjectsSortMode.None);
            foreach (var vcam in vcamsLegacy)
            {
                vcam.PreviousStateIsValid = false;
                vcam.Follow = targetFollow;
            }
        }

        // 同步更新安全重生點，避免在高空中死掉掉回下層
        SetSafeGroundPosition(destPos);

        // 額外等待 0.2 秒緩衝，讓物理與相機完成置位與防震快取更新
        yield return new WaitForSecondsRealtime(0.2f);

        // 3. 畫面漸亮
        timer = 0f;
        while (timer < fadeDuration)
        {
            timer += Time.unscaledDeltaTime;
            if (_fadeImage != null)
            {
                _fadeImage.color = new Color(0, 0, 0, Mathf.Lerp(1f, 0f, timer / fadeDuration));
            }
            yield return null;
        }
        if (_fadeImage != null)
        {
            _fadeImage.color = new Color(0, 0, 0, 0f);
            _fadeImage.gameObject.SetActive(false);
        }

        // 傳送轉場完成，恢復玩家控制
        if (pmComponent != null)
        {
            pmComponent.isCutsceneFrozen = false;
        }

        _isTeleporting = false;
    }

    // 傳送回剛按下 PLAY 時的初始位置 (測試用按鈕，改為直接重置整個場景)
    public void TriggerResetToStart()
    {
        if (!this.enabled) return;
        if (!_isRespawning)
        {
            Debug.Log("【測試按鈕】玩家點擊回到起點！場景將重新載入！");
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
        }
    }
}
