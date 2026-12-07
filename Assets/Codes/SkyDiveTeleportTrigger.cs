using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using Unity.Cinemachine;

/// <summary>
/// 天空跳崖極速雲霧/黑屏轉場傳送組件 (Sky Dive Teleport Trigger)
/// 掛在天空城堡跳崖處的 Trigger 碰撞框上：
/// 1. 當主角跳下碰觸時，螢幕極速白霧漸變 (0.2秒)
/// 2. 瞬間將主角與攝影機無縫傳送至下方的墜落起點 (Target Drop Point)
/// 3. 白霧散去，主角直接以高速衝進烏雲墜落通道，無縫銜接音樂與下墜動畫！
/// </summary>
[RequireComponent(typeof(Collider))]
public class SkyDiveTeleportTrigger : MonoBehaviour
{
    [Header("🎯 傳送目標點")]
    [Tooltip("傳送的目的地物件 (請在墜落烏雲背景頂部放一個空物件並拖入此欄位)")]
    public Transform targetDropPoint;

    [Header("🌫️ 轉場視覺設定")]
    [Tooltip("轉場過渡顏色 (預設純白 = 穿透白霧雲海；亦可改為純黑 = 墜入深淵)")]
    public Color transitionColor = new Color(1f, 1f, 1f, 1f);

    [Tooltip("進入白霧的淡入時間 (秒，預設 0.2 秒極速過渡)")]
    public float fadeOutDuration = 0.2f;

    [Tooltip("完全盲屏停頓時間 (秒)")]
    public float holdDuration = 0.08f;

    [Tooltip("白霧散去恢復視野時間 (秒)")]
    public float fadeInDuration = 0.35f;

    [Header("🔁 墜落途中接力（天空底 → 廢墟頂）")]
    [Tooltip("打勾＝這是『墜落途中』的第二段傳送：只有主角正在固定速度墜落時才會觸發，傳送後墜落不中斷、速度曲線照舊。\n不打勾＝原本的跳崖傳送（棉花堡跳下去那一個）")]
    public bool keepControlledFall = false;

    [Header("🗺️ 換場景模式（棉花堡 CottonCastle → 墜落＋廢墟 SampleScene）")]
    [Tooltip("有填場景名＝這個觸發器不傳送，改成『白霧 → 載入這個場景 → 白霧散去＋文字卡』（CliffSceneLoader）。留空＝原本的同場景傳送。\n目標場景要在 Build Settings 裡。")]
    public string loadSceneName = "";
    [Tooltip("到達新場景後要播的文字卡（M1＝棉花堡→廢墟，Overlay 疊在墜落畫面上）。留空＝不播。")]
    public string arrivalCardId = "M1";
    [Tooltip("換場景時，白霧蓋滿後停頓幾秒才散去（場景載入完之後才開始算）")]
    public float arrivalHoldSeconds = 0.1f;
    [Tooltip("★實驗：玩家靠近時先在背景預載目標場景（allowSceneActivation=false）。掛著沒放行的期間，別的場景載入（例如暫停→回主選單）可能被擋住，所以預設關閉。")]
    public bool preloadScene = false;
    [Tooltip("預載開始的距離（玩家離這個觸發區中心的水平距離，公尺）")]
    public float preloadDistance = 28f;

    [Header("🚀 墜落下衝物理")]
    [Tooltip("傳送後給予主角的向下初速度 (負值，預設 -10f 確保下墜感極速流暢)")]
    public float initialDownwardSpeed = -9f;

    [Header("🎵 轉場音效 (可選)")]
    [Tooltip("跳入雲海瞬間播放的呼嘯風聲或破雲音效")]
    public AudioClip transitionSFX;
    [Range(0f, 1f)] public float sfxVolume = 0.9f;

    private bool _isTeleporting = false;

    // ★0917 場景裡有兩個 SkyDive 觸發器（SkyDive_Trigger／SkyDive_Trigger (1)，範圍互相重疊、目標同一點）。
    //   原本「正在傳送」是各自記的，玩家跳下時同時擦過兩個就傳送兩次：
    //   第二次在第一次傳送完約 0.3 秒後，又把正在下墜的玩家拉回墜落起點、鏡頭再瞬移一次（卡頓），兩段淡入淡出搶同一張白幕（閃）。
    //   Editor.log 實測：19 次觸發裡 10 次是緊接著的第二次。
    //   改成所有 SkyDive 觸發器共用一個「最近一次開始傳送的時間」：一段傳送演出沒結束前，其他觸發器一律不接。
    //   用時間而不是 bool：協程若被換場景中途砍掉，bool 會永遠卡 true，時間窗口過了就自動恢復。
    private static float _sharedTeleportStartTime = -999f;
    private static float _lastRelayTime = -999f;   // ★1015 接力傳送一次墜落只做一次（傳送點在觸發區上方時不會無限循環）
    private float TeleportWindow => fadeOutDuration + holdDuration + fadeInDuration + 0.5f;

    private static Canvas _fadeCanvas;
    private static Image _fadeImage;

    private void Awake()
    {
        EnsureColliderSetup();
    }

    private Transform _preloadPlayer;

    private void Update()
    {
        // ★實驗性預載（預設關閉，見 preloadScene 的說明）
        if (!preloadScene || string.IsNullOrEmpty(loadSceneName) || CliffSceneLoader.IsBusy) return;
        if (_preloadPlayer == null)
        {
            PlayerMovement pm = Object.FindAnyObjectByType<PlayerMovement>();
            if (pm != null) _preloadPlayer = pm.transform;
            if (_preloadPlayer == null) return;
        }
        Collider c = GetComponent<Collider>();
        float cx = c != null ? c.bounds.center.x : transform.position.x;
        if (Mathf.Abs(_preloadPlayer.position.x - cx) <= preloadDistance) CliffSceneLoader.Preload(loadSceneName);
    }

    private void Start()
    {
        EnsureColliderSetup();
    }

    private void EnsureColliderSetup()
    {
        Collider col = GetComponent<Collider>();
        if (col != null)
        {
            col.isTrigger = true; // 強制開啟 Trigger
            if (col is BoxCollider box)
            {
                // ★ 關鍵防護：自動給予 30 米 Z 軸厚度，確保在 2.5D 場景中 100% 能捕捉到主角，絕不因 Z 軸微小落差而擦身而過！
                Vector3 size = box.size;
                size.z = Mathf.Max(size.z, 30f);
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

    private void OnTriggerEnter(Collider other)
    {
        TryTriggerTeleport(other.gameObject);
    }

    private void OnTriggerStay(Collider other)
    {
        TryTriggerTeleport(other.gameObject);
    }

    private void OnCollisionEnter(Collision collision)
    {
        TryTriggerTeleport(collision.gameObject);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryTriggerTeleport(other.gameObject);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        TryTriggerTeleport(collision.gameObject);
    }

    private void TryTriggerTeleport(GameObject hitObj)
    {
        if (_isTeleporting || hitObj == null) return;
        if (Time.unscaledTime - _sharedTeleportStartTime < TeleportWindow) return;   // 另一個 SkyDive 觸發器正在傳送

        // 智能識別主角 (支援 Tag、名稱、組件、根物件等多維度搜尋)
        PlayerMovement pm = hitObj.GetComponent<PlayerMovement>();
        if (pm == null) pm = hitObj.GetComponentInParent<PlayerMovement>();
        if (pm == null) pm = hitObj.GetComponentInChildren<PlayerMovement>();
        if (pm == null && (hitObj.CompareTag("Player") || hitObj.name.Contains("Player") || hitObj.transform.root.name.Contains("Player")))
        {
            pm = Object.FindFirstObjectByType<PlayerMovement>();
        }

        if (pm != null)
        {
            // ★1019 換場景模式：棉花堡跳崖直接載入墜落＋廢墟場景（不傳送）
            if (!string.IsNullOrEmpty(loadSceneName))
            {
                if (CliffSceneLoader.IsBusy) return;
                _sharedTeleportStartTime = Time.unscaledTime;
                PadRumble.Play(PadRumble.Settings.skyDiveStart);   // ★1207 手把震動：跳下雲端開始墜落（CliffSceneLoader.IsBusy 擋住重複）
                Debug.Log($"☁️【SkyDiveTeleportTrigger】'{name}' 偵測到主角跳崖，白霧 → 換場景 [{loadSceneName}]");
                CliffSceneLoader.Begin(loadSceneName, transitionColor, fadeOutDuration, arrivalHoldSeconds, fadeInDuration, arrivalCardId, transitionSFX, sfxVolume);
                return;
            }
            if (keepControlledFall && !pm.IsInControlledFall) return;   // ★1015 接力型只在墜落中才觸發
            if (keepControlledFall && Time.unscaledTime - _lastRelayTime < 8f) return;
            if (targetDropPoint != null)
            {
                _sharedTeleportStartTime = Time.unscaledTime;
                if (!keepControlledFall) PadRumble.Play(PadRumble.Settings.skyDiveStart);   // ★1207 手把震動：跳下去那一下（接力型是墜落途中的傳送，不重複震）
                Debug.Log($"☁️【SkyDiveTeleportTrigger】偵測到主角 '{hitObj.name}' 進入跳崖觸發區！開始極速白霧轉場至 '{targetDropPoint.name}'！");
                StartCoroutine(SkyDiveTeleportRoutine(pm));
            }
            else
            {
                Debug.LogWarning($"⚠️【SkyDiveTeleportTrigger】'{name}' 偵測到主角跳下，但未指定 Target Drop Point (傳送目標點)！請在 Inspector 拖入目的地。");
            }
        }
    }

    private IEnumerator SkyDiveTeleportRoutine(PlayerMovement pm)
    {
        _isTeleporting = true;
        if (keepControlledFall) _lastRelayTime = Time.unscaledTime;
        if (keepControlledFall && pm != null && pm.IsInControlledFall) pm.SilenceFallRumble();   // ★1207 手把震動：白霧一開始就停掉墜落震動，安靜到砸地

        // 確保轉場 UI 畫布存在
        EnsureFadeUI();

        // 播放過渡音效
        if (transitionSFX != null)
        {
            AudioSource.PlayClipAtPoint(transitionSFX, transform.position, AudioManager.ScaleSfx(sfxVolume));
        }

        // 1. 極速白霧淡入 (螢幕變白)
        _fadeImage.gameObject.SetActive(true);
        float timer = 0f;
        while (timer < fadeOutDuration)
        {
            timer += Time.unscaledDeltaTime;
            float alpha = Mathf.Clamp01(timer / fadeOutDuration);
            _fadeImage.color = new Color(transitionColor.r, transitionColor.g, transitionColor.b, alpha);
            yield return null;
        }
        _fadeImage.color = new Color(transitionColor.r, transitionColor.g, transitionColor.b, 1f);

        // 2. 盲屏瞬間：瞬移主角與重設相機
        Vector3 targetPos = targetDropPoint.position;
        bool relay = keepControlledFall && pm.IsInControlledFall;
        if (relay) pm.RelayWarpDuringFall(targetPos);   // ★1015 墜落不中斷
        else pm.WarpTo(targetPos);

        // 更新重生點，防止被判定墜崖
        PlayerRespawnSystem respawnSystem = pm.GetComponent<PlayerRespawnSystem>();
        if (respawnSystem != null)
        {
            respawnSystem.SetSafeGroundPosition(targetPos);
        }

        // 賦予順暢的向下高速下墜動量
        Rigidbody rb = pm.GetComponent<Rigidbody>();
        if (rb != null && !relay)
        {
            rb.linearVelocity = new Vector3(0f, initialDownwardSpeed, 0f);
        }

        // 瞬移相機防拉扯撕裂
        WarpAllCameras(pm.transform, targetPos);

        // 微小停頓
        if (holdDuration > 0f)
        {
            yield return new WaitForSecondsRealtime(holdDuration);
        }

        // 3. 白霧迅速散去 (恢復視野)
        timer = 0f;
        while (timer < fadeInDuration)
        {
            timer += Time.unscaledDeltaTime;
            float alpha = Mathf.Clamp01(1f - (timer / fadeInDuration));
            _fadeImage.color = new Color(transitionColor.r, transitionColor.g, transitionColor.b, alpha);
            yield return null;
        }

        _fadeImage.color = new Color(transitionColor.r, transitionColor.g, transitionColor.b, 0f);
        _fadeImage.gameObject.SetActive(false);

        _isTeleporting = false;
        Debug.Log($"✨【天墜過渡】主角已成功穿透雲霧，傳送至墜落起點：{targetPos}");
    }

    private void WarpAllCameras(Transform target, Vector3 targetPos)
    {
        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            mainCam.transform.position = new Vector3(targetPos.x, targetPos.y, mainCam.transform.position.z);
            CinemachineCameraConfiner3D confiner = mainCam.GetComponent<CinemachineCameraConfiner3D>();
            if (confiner != null)
            {
                confiner.CacheBoundaries();
            }
        }

        GameObject cameraTargetObj = GameObject.Find("PlayerCameraTarget_SmoothY");
        if (cameraTargetObj != null)
        {
            cameraTargetObj.transform.position = targetPos;
        }

        // 新版 CinemachineCamera
        var vcams = Object.FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None);
        foreach (var vcam in vcams)
        {
            if (vcam != null)
            {
                vcam.OnTargetObjectWarped(target, targetPos - vcam.transform.position);
                vcam.PreviousStateIsValid = false;
                vcam.transform.position = new Vector3(targetPos.x, targetPos.y, vcam.transform.position.z);
            }
        }

        var vcamsLegacy = Object.FindObjectsByType<CinemachineVirtualCamera>(FindObjectsSortMode.None);
        foreach (var vcam in vcamsLegacy)
        {
            if (vcam != null)
            {
                vcam.OnTargetObjectWarped(target, targetPos - vcam.transform.position);
                vcam.PreviousStateIsValid = false;
                vcam.transform.position = new Vector3(targetPos.x, targetPos.y, vcam.transform.position.z);
            }
        }
    }

    private void EnsureFadeUI()
    {
        if (_fadeCanvas == null)
        {
            GameObject canvasObj = new GameObject("[SkyDive_FadeCanvas]");
            DontDestroyOnLoad(canvasObj);

            _fadeCanvas = canvasObj.AddComponent<Canvas>();
            _fadeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _fadeCanvas.sortingOrder = 9999; // 最高層級

            canvasObj.AddComponent<CanvasScaler>();

            GameObject imgObj = new GameObject("FadeImage");
            imgObj.transform.SetParent(canvasObj.transform, false);

            _fadeImage = imgObj.AddComponent<Image>();
            _fadeImage.raycastTarget = false;
            _fadeImage.color = new Color(transitionColor.r, transitionColor.g, transitionColor.b, 0f);

            RectTransform rt = _fadeImage.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.sizeDelta = Vector2.zero;

            imgObj.SetActive(false);
        }
    }

    // 在 Unity Scene 視窗畫出綠色連線與傳送落點標籤，方便設計師肉眼對齊
    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.9f, 0.2f, 0.7f);
        Collider col = GetComponent<Collider>();
        if (col != null)
        {
            Gizmos.DrawWireCube(col.bounds.center, col.bounds.size);
        }
        else
        {
            Gizmos.DrawWireSphere(transform.position, 1.0f);
        }

        if (targetDropPoint != null)
        {
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.8f);
            Gizmos.DrawLine(transform.position, targetDropPoint.position);
            Gizmos.DrawWireSphere(targetDropPoint.position, 0.8f);

            #if UNITY_EDITOR
            UnityEditor.Handles.Label(transform.position + Vector3.up * 1.2f, "☁️ 跳崖白霧觸發點 (Sky Dive Trigger)");
            UnityEditor.Handles.Label(targetDropPoint.position + Vector3.up * 1.2f, "🎯 墜落起點 (Drop Target)");
            #endif
        }
    }
}
