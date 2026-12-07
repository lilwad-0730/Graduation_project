using UnityEngine;
using UnityEngine.UI;
using System.Collections;

/// <summary>
/// 水下窒息視覺效果系統（URP 相容版）
/// 
/// 模糊視覺模擬原理：
///   建立三個疊加的 UI 圓形暗化層，半徑略有差異、透明度遞減，
///   視覺上產生「外圍暗且模糊、邊緣帶暈散」的窒息效果。
///   完全不使用 GrabPass，URP 與 Built-In RP 都能正常運作。
/// </summary>
public class UnderwaterSuffocationEffect : MonoBehaviour, IResettable
{
    // ==========================================
    // Inspector 可調參數
    // ==========================================

    [Header("【啟用控制】")]
    [Tooltip("是否啟用效果")]
    public bool effectEnabled = true;

    [Tooltip("進入場景後幾秒才開始暗化（讓玩家先看清楚環境）")]
    public float startDelay = 4f;

    [Header("【暗化速度與面積】")]
    [Tooltip("暗化速度：每秒縮減的圓心半徑（越大越快，建議 0.02~0.08）")]
    public float darknessIncreaseRate = 0.03f;

    [Tooltip("最大暗化半徑（外圍停止點，0=全黑，1=完全透明）。預設 0.4 約等於外圍 50% 面積變暗")]
    public float maxDarknessRadius = 0.4f;

    [Tooltip("起始透明圓心半徑（1=一開始完全看不到效果）")]
    public float startRadius = 1.0f;

    [Header("【Note Paper 緩解設定】")]
    [Tooltip("每次吃到 Note Paper，圓心半徑恢復量（0.2 = 緩解約 20% 的暗化面積）")]
    public float reliefAmount = 0.15f;

    [Tooltip("緩解時半徑恢復速度（每秒，預設 0.5）")]
    public float reliefSpeed = 0.5f;

    [Tooltip("緩解後暫停再次暗化的時間（秒）")]
    public float reliefPauseDuration = 2.0f;

    [Tooltip("吃到 Note Paper 時的螢幕閃光顏色")]
    public Color reliefFlashColor = new Color(0.4f, 0.85f, 1f, 0.35f);

    [Tooltip("閃光持續時間（秒）")]
    public float reliefFlashDuration = 0.5f;

    [Header("【呼吸機制（企劃正典：光圈＝她的一口氣）】")]
    [Tooltip("開啟後光圈會一路閉合到 deathRadius，見底撐過 deathGraceSeconds 就溺斃重生；關閉則回到舊行為（只暗到 maxDarknessRadius，永不死）")]
    public bool enableSuffocationDeath = true;

    [Tooltip("溺斃半徑：光圈縮到這裡＝畫面幾乎閉合（建議 0.10 ~ 0.15）")]
    public float deathRadius = 0.12f;

    [Tooltip("光圈見底之後，再撐幾秒才溺斃（留給玩家最後找光的機會）")]
    public float deathGraceSeconds = 1.5f;

    [Tooltip("一口氣能撐幾秒：從滿圈縮到溺斃半徑的總秒數（呼吸機制開啟時取代 darknessIncreaseRate）。撿日誌、吸光絮會補回")]
    public float breathSecondsToDeath = 75f;

    [Header("🎵 緩解音效 (Relief SFX)")]
    [Tooltip("吃到日記紙條緩解窒息時播放的音效 (例如 水下_日誌接觸_02.wav)")]
    public AudioClip reliefSFX;
    [Range(0f, 1f)] public float sfxVolume = 0.9f;

    [Header("【視覺 - 暗化顏色】")]
    [Tooltip("暗化顏色（預設純黑）")]
    public Color vignetteColor = Color.black;

    [Tooltip("最大不透明度（1=完全不透明）")]
    [Range(0f, 1f)]
    public float maxDarknessIntensity = 1.0f;

    [Header("★1101 圈外留一點亮（52 章 C1：圈外純黑，看不到路）")]
    [Tooltip("打開＝光圈外面不是全黑，留 Outside Visibility 的亮度（三層疊起來算），看得到路的輪廓、還是看不清。\n快沒氣（半徑接近溺斃半徑）時這點亮會收掉，畫面照樣閉合成全黑。關掉＝原本行為")]
    public bool keepOutsideVisible = true;
    [Tooltip("圈外最多留幾成亮度（0.15＝圈外是 85% 暗）")]
    [Range(0f, 0.4f)] public float outsideVisibility = 0.15f;
    [Tooltip("半徑縮到「溺斃半徑＋這麼多」以內時開始把留亮收掉，到溺斃半徑時全黑")]
    [Range(0.02f, 0.4f)] public float outsideFadeBand = 0.14f;

    [Header("【視覺 - 模糊邊緣模擬（多層疊加）】")]
    [Tooltip("邊緣柔化寬度 - 主層（越大越柔和，預設 0.22）")]
    [Range(0.01f, 1f)]
    public float mainSoftness = 0.22f;

    [Tooltip("模糊暈散範圍：外層多延伸多少（模擬模糊向外擴散，預設 0.18）")]
    [Range(0f, 0.5f)]
    public float blurSpread = 0.18f;

    [Tooltip("外暈層不透明度（模糊感的關鍵，預設 0.55）")]
    [Range(0f, 1f)]
    public float outerGlowOpacity = 0.55f;

    [Tooltip("中暈層不透明度（預設 0.38）")]
    [Range(0f, 1f)]
    public float midGlowOpacity = 0.38f;

    // ==========================================
    // 內部狀態
    // ==========================================
    private Shader vignetteShader;

    // 三層 + 閃光層
    private Material matMain;    // 主暗化層（最內，最不透明）
    private Material matMid;     // 中暈層
    private Material matOuter;   // 外暈層（最外，最透明，延伸最廣）
    private RawImage imgMain;
    private RawImage imgMid;
    private RawImage imgOuter;
    private RawImage imgFlash;

    private Canvas overlayCanvas;

    private float currentRadius;
    private bool isRelieving = false;
    private bool isPaused    = false;
    private float delayTimer = 0f;
    private float _deathTimer = 0f;
    private int _holdCount = 0;

    /// <summary>演出期間（光絮飛行、吸收）暫停呼吸計時：光圈不縮、不會溺斃。可巢狀呼叫。</summary>
    public void SetHold(bool on)
    {
        _holdCount = Mathf.Max(0, _holdCount + (on ? 1 : -1));
    }
    public bool IsHeld => _holdCount > 0;
    private bool delayDone   = false;
    private Coroutine reliefCoroutine;

    // 公開查詢
    public float CurrentRadius        => currentRadius;

    [Header("★1013 快窒息：黑圈邊緣泛紅")]
    [Tooltip("危險程度（0=剛換氣、1=快溺斃）超過這個值才開始泛紅")]
    [Range(0f, 1f)] public float redStartDanger = 0.5f;
    [Tooltip("泛紅用的暗紅色")]
    public Color dangerColor = new Color(0.40f, 0.02f, 0.04f, 1f);
    [Tooltip("泛紅最多蓋到幾成（0~1），別太滿才不會變成血屏")]
    [Range(0f, 1f)] public float maxRedMix = 0.8f;
    [Tooltip("危險時紅色跟著心跳微微明暗的幅度")]
    [Range(0f, 0.5f)] public float redPulseAmount = 0.15f;

    [Header("★1013 往上游力竭提示：黑圈邊緣內側的警示紅光")]
    [Tooltip("警示光的顏色（偏暗的血紅，疊在深色邊緣上會有警示感）")]
    public Color exhaustRingColor = new Color(0.78f, 0.1f, 0.12f, 1f);
    [Tooltip("紅光往圈內暈開的寬度（螢幕比例）")]
    public float exhaustRingWidth = 0.32f;
    [Tooltip("紅光往黑暗側收尾的寬度（螢幕比例）")]
    public float exhaustRingOutward = 0.06f;
    [Tooltip("紅光峰值離「窒息半徑」的距離。窒息半徑是柔邊的起點，肉眼看到的黑邊在它外面一點，調這個讓紅光貼住看到的黑邊")]
    public float exhaustRingOffset = 0.17f;
    [Tooltip("紅光最亮的不透明度")]
    [Range(0f, 1f)] public float exhaustRingOpacity = 0.45f;
    [Tooltip("紅光心跳的速度（每秒幾下）")]
    public float exhaustRingBeatsPerSecond = 1.6f;
    private Material matRing;
    [Tooltip("★1107 紅框最外只會貼到這個半徑（螢幕上下緣約 1.0）。黑圈還很大時紅圈本來會跑到螢幕外，要等圈縮小才看得到，像「過一下才出現」；現在大圈時紅框固定貼在畫面邊緣")]
    public float exhaustRingMaxPeak = 0.95f;
    [Tooltip("★1107 紅框淡入速度（每秒；原本 5＝0.2 秒才滿，現在 14＝約 0.07 秒）")]
    public float exhaustRingFadeSpeed = 14f;

    private float _exhaustTarget;
    private float _exhaustShown;

    /// <summary>PlayerMovement 回報：現在往上游是否力竭（紅圈亮起）。</summary>
    public void SetSwimExhausted(bool on) { _exhaustTarget = on ? 1f : 0f; }

    /// <summary>照目前速度算，還剩幾秒會溺斃重生（含最後的緩衝）。還沒開始縮圈時回傳很大的數。</summary>
    public float SecondsUntilDeath
    {
        get
        {
            if (!enableSuffocationDeath || !effectEnabled || !delayDone) return 9999f;
            float rate = darknessIncreaseRate;
            if (breathSecondsToDeath > 0.5f) rate = Mathf.Max(0.0001f, (startRadius - deathRadius) / breathSecondsToDeath);
            return Mathf.Max(0f, (currentRadius - deathRadius) / rate) + deathGraceSeconds;
        }
    }

    /// <summary>0=剛換完氣，1=氣快用完。給光球等提示用。</summary>
    public float Danger01
    {
        get
        {
            float span = Mathf.Max(0.01f, startRadius - deathRadius);
            return Mathf.Clamp01(1f - (currentRadius - deathRadius) / span);
        }
    }

    private Color CurrentVignetteColor()
    {
        float d = Danger01;
        if (d <= redStartDanger) return vignetteColor;
        float t = Mathf.SmoothStep(0f, 1f, (d - redStartDanger) / Mathf.Max(0.01f, 1f - redStartDanger)) * maxRedMix;
        float beat = 1f + Mathf.Sin(Time.time * Mathf.Lerp(3f, 7f, d)) * redPulseAmount * t;
        return Color.Lerp(vignetteColor, dangerColor, Mathf.Clamp01(t * beat));
    }
    public bool  IsAtMaxDarkness      => currentRadius <= maxDarknessRadius + 0.01f;

    // Singleton
    public static UnderwaterSuffocationEffect Instance { get; private set; }

    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        currentRadius = startRadius;
        delayDone     = (startDelay <= 0f);

        AdjustSceneWaterSortingOrder();
        if (GetComponent<UnderwaterBreathGuide>() == null) gameObject.AddComponent<UnderwaterBreathGuide>();   // ★1013 快窒息時鏡頭特寫引導
        SetupOverlayCanvas();
        LoadShader();
        CreateAllLayers();
    }

    private void AdjustSceneWaterSortingOrder()
    {
        GameObject waterObj = GameObject.Find("water");
        if (waterObj != null)
        {
            SpriteRenderer sr = waterObj.GetComponent<SpriteRenderer>();
            if (sr != null && sr.sortingOrder >= 30)
            {
                sr.sortingOrder = 15; // 確保水色濾鏡在場景(0)之上，但在黑框(30)之下
            }
        }
    }

    private void Update()
    {
        if (overlayCanvas != null && overlayCanvas.renderMode == RenderMode.ScreenSpaceCamera && overlayCanvas.worldCamera == null)
        {
            overlayCanvas.worldCamera = Camera.main;
        }

        if (vignetteShader == null || imgMain == null) return;

        // 演出期間暫停：不推進延遲、不縮圈、不倒數溺斃
        if (_holdCount > 0)
        {
            _deathTimer = 0f;
            UpdateLayerMaterials();
            return;
        }

        // 等候 startDelay
        if (!delayDone)
        {
            delayTimer += Time.deltaTime;
            if (delayTimer >= startDelay) delayDone = true;
        }

        // 暗化推進（呼吸機制開啟時，光圈可一路閉合到 deathRadius；否則停在 maxDarknessRadius）
        float radiusFloor = enableSuffocationDeath ? Mathf.Min(maxDarknessRadius, deathRadius) : maxDarknessRadius;
        if (effectEnabled && delayDone && !isPaused && !isRelieving)
        {
            if (currentRadius > radiusFloor)
            {
                float rate = darknessIncreaseRate;
                if (enableSuffocationDeath && breathSecondsToDeath > 0.5f)
                {
                    rate = Mathf.Max(0.0001f, (startRadius - deathRadius) / breathSecondsToDeath);   // 一口氣＝breathSecondsToDeath 秒
                }
                currentRadius -= rate * Time.deltaTime;
                currentRadius  = Mathf.Max(currentRadius, radiusFloor);
            }
        }

        // 呼吸機制：一口氣用完 → 短暫倒數 → 溺斃重生
        if (enableSuffocationDeath && effectEnabled && delayDone && !PlayerRespawnSystem.IsAnyRespawning)
        {
            if (currentRadius <= deathRadius + 0.005f)
            {
                _deathTimer += Time.deltaTime;
                if (_deathTimer >= deathGraceSeconds)
                {
                    _deathTimer = 0f;
                    Debug.LogWarning("🫁【呼吸機制】一口氣用完了，光圈閉合——觸發溺斃重生。");
                    PlayerRespawnSystem sys = FindFirstObjectByType<PlayerRespawnSystem>();
                    if (sys != null)
                    {
                        sys.enabled = true;
                        sys.TriggerRespawn();
                    }
                    ResetEffect();   // 重生＝重新呼吸
                }
            }
            else
            {
                _deathTimer = 0f;
            }
        }

        UpdateHeartbeatRumble();   // ★1207 手把震動：缺氧心跳

        // 將目前半徑推給三層 Shader
        UpdateLayerMaterials();
    }

    // ★1207 手把震動：氧氣快用完（缺氧程度 > 0.45，跟畫面心跳暗角同一個門檻與節奏）時，每一下心跳一個低頻脈衝，越缺氧越強越快。
    //   咚（0.05）用全強度、噠（0.30）用 6 成，跟 HeartbeatPulse 的一大一小對上。演出暫停（_holdCount）、重生中不跳。
    private float _hbRumblePhase;
    private void UpdateHeartbeatRumble()
    {
        float hv = HeartbeatPulse.Smooth(0.45f, 1f, Danger01);
        if (hv <= 0.01f || !effectEnabled || !delayDone || PlayerRespawnSystem.IsAnyRespawning) { _hbRumblePhase = 0f; return; }
        float prev = _hbRumblePhase;
        float cur = prev + Time.deltaTime * HeartbeatPulse.Bps(hv, 1.0f, 2.1f);
        if (prev < 0.05f && cur >= 0.05f) PadRumble.Play(PadRumble.Settings.suffocationPulse.Scaled(hv));
        if (prev < 0.30f && cur >= 0.30f) PadRumble.Play(PadRumble.Settings.suffocationPulse.Scaled(hv * 0.6f));
        _hbRumblePhase = cur >= 1f ? cur - Mathf.Floor(cur) : cur;
    }

    // ==========================================
    // 對外 API
    // ==========================================

    /// <summary>
    /// 由 NoteRelief 呼叫：觸發緩解效果（只縮回約 reliefAmount，不完全清除）
    /// </summary>
    public void TriggerRelief()
    {
        RestoreBreath(reliefAmount);
    }

    /// <summary>光球＝氧氣（0805 企劃定案）：把呼吸光圈補回指定量。由光絮吸收、日誌緩解等呼叫。</summary>
    public void RestoreBreath(float amount)
    {
        if (reliefCoroutine != null) StopCoroutine(reliefCoroutine);
        reliefCoroutine = StartCoroutine(ReliefSequence(amount));
    }

    /// <summary>記憶回聲／水壓反撲：直接消耗一小段可見光圈，但不跳過原本的溺斃緩衝。</summary>
    public void SpendBreath(float amount)
    {
        if (amount <= 0f || !effectEnabled) return;
        float radiusFloor = enableSuffocationDeath ? Mathf.Min(maxDarknessRadius, deathRadius) : maxDarknessRadius;
        currentRadius = Mathf.Max(radiusFloor, currentRadius - amount);
        _deathTimer = 0f;
        UpdateLayerMaterials();
    }

    /// <summary>強制重置（重生或場景重開用）</summary>
    public void ResetEffect()
    {
        StopAllCoroutines();
        isRelieving   = false;
        isPaused      = false;
        delayTimer    = 0f;
        _deathTimer   = 0f;
        _holdCount    = 0;
        delayDone     = (startDelay <= 0f);
        currentRadius = startRadius;
    }

    // --- IResettable：任何一種死法重生後，都重新呼吸 ---
    public void ResetToInitialState()
    {
        ResetEffect();
    }

    /// <summary>動態開關效果</summary>
    public void SetEnabled(bool enabled)
    {
        effectEnabled = enabled;
        if (imgMain  != null) imgMain.enabled  = enabled;
        if (imgMid   != null) imgMid.enabled   = enabled;
        if (imgOuter != null) imgOuter.enabled = enabled;
        if (!enabled) currentRadius = startRadius;
    }

    // ==========================================
    // 緩解協程
    // ==========================================
    private IEnumerator ReliefSequence(float amount)
    {
        isRelieving = true;
        isPaused    = false;

        if (reliefSFX != null)
        {
            if (AudioManager.Instance != null) AudioManager.Instance.PlaySFX(reliefSFX, sfxVolume);
            else AudioSource.PlayClipAtPoint(reliefSFX, Camera.main != null ? Camera.main.transform.position : Vector3.zero, AudioManager.ScaleSfx(sfxVolume));
        }

        if (imgFlash != null) StartCoroutine(FlashEffect());

        // 只恢復 reliefAmount，不超過 startRadius - 0.05（保持部分窒息感）
        float targetRadius = Mathf.Clamp(
            currentRadius + amount,
            Mathf.Min(maxDarknessRadius, deathRadius),
            startRadius - 0.05f
        );

        while (currentRadius < targetRadius)
        {
            currentRadius += reliefSpeed * Time.deltaTime;
            currentRadius  = Mathf.Min(currentRadius, targetRadius);
            yield return null;
        }

        isRelieving = false;

        // 暫停後繼續暗化
        isPaused = true;
        yield return new WaitForSeconds(reliefPauseDuration);
        isPaused = false;
    }

    private IEnumerator FlashEffect()
    {
        if (imgFlash == null) yield break;
        imgFlash.enabled = true;
        float timer = 0f;
        while (timer < reliefFlashDuration)
        {
            timer += Time.deltaTime;
            Color c = reliefFlashColor;
            c.a = reliefFlashColor.a * (1f - timer / reliefFlashDuration);
            imgFlash.color = c;
            yield return null;
        }
        imgFlash.color   = Color.clear;
        imgFlash.enabled = false;
    }

    // ==========================================
    // Shader 材質更新
    // ==========================================
    private void UpdateLayerMaterials()
    {
        if (matMain == null) return;

        float r = currentRadius;
        Color vc = CurrentVignetteColor();

        // 力竭紅圈：貼在黑圈內緣，比主層早一點點開始漸變，被主層的黑蓋住外側，只露出內側一小圈紅
        if (matRing != null)
        {
            _exhaustShown = Mathf.MoveTowards(_exhaustShown, _exhaustTarget, Time.unscaledDeltaTime * exhaustRingFadeSpeed);
            // 心跳：咚—咚（一強一弱）
            float pulse = 0.65f + 0.35f * HeartbeatPulse.Beat(Time.time, exhaustRingBeatsPerSecond);   // ★共用心跳語言
            float w = Mathf.Max(0.02f, exhaustRingWidth);
            float peak = Mathf.Min(r + exhaustRingOffset, exhaustRingMaxPeak);
            matRing.SetFloat("_Radius",    Mathf.Max(0f, peak - w));
            matRing.SetFloat("_Softness",  w);
            matRing.SetFloat("_Band",      Mathf.Max(0.02f, exhaustRingOutward));
            matRing.SetFloat("_Intensity", exhaustRingOpacity * _exhaustShown * pulse);
            matRing.SetColor("_Color",     exhaustRingColor);
        }

        // ★1101 圈外留亮：三層疊在一起時圈外的總不透明度 = 1 − (1−I)(1−0.38I)(1−0.55I)；
        //   把 I 一起縮到「總不透明度 = 1 − 留亮」，邊緣的柔度不變，只有整體沒那麼黑。
        //   快沒氣時留亮按 outsideFadeBand 收掉，溺斃前畫面照樣閉合成全黑。
        float I = maxDarknessIntensity;
        if (keepOutsideVisible && outsideVisibility > 0.001f)
        {
            float fade = Mathf.InverseLerp(deathRadius, deathRadius + outsideFadeBand, r);   // 0＝已到溺斃半徑
            float vis = outsideVisibility * Mathf.Clamp01(fade);
            if (vis > 0.001f) I = SolveIntensityForOutsideDarkness(1f - vis) * maxDarknessIntensity;
        }

        // 主層：核心暗區（緊貼 currentRadius）
        matMain.SetFloat("_Radius",    r);
        matMain.SetFloat("_Softness",  mainSoftness);
        matMain.SetFloat("_Intensity", I);
        matMain.SetColor("_Color",     vc);

        // 中暈層：半徑多加 blurSpread * 0.5，軟化寬度更大
        if (matMid != null)
        {
            matMid.SetFloat("_Radius",    r + blurSpread * 0.5f);
            matMid.SetFloat("_Softness",  mainSoftness + 0.12f);
            matMid.SetFloat("_Intensity", midGlowOpacity * I);
            matMid.SetColor("_Color",     vc);
        }

        // 外暈層：半徑多加 blurSpread，非常軟的寬過渡，最低不透明度
        if (matOuter != null)
        {
            matOuter.SetFloat("_Radius",    r + blurSpread);
            matOuter.SetFloat("_Softness",  mainSoftness + 0.28f);
            matOuter.SetFloat("_Intensity", outerGlowOpacity * I);
            matOuter.SetColor("_Color",     vc);
        }
    }

    /// <summary>★1101 解 (1−I)(1−mid·I)(1−outer·I) = 1 − targetDark 的 I（0～1），二分法 24 次就夠。</summary>
    private float SolveIntensityForOutsideDarkness(float targetDark)
    {
        targetDark = Mathf.Clamp01(targetDark);
        float mid = (matMid != null) ? midGlowOpacity : 0f;
        float outer = (matOuter != null) ? outerGlowOpacity : 0f;
        float lo = 0f, hi = 1f;
        for (int k = 0; k < 24; k++)
        {
            float m = (lo + hi) * 0.5f;
            float dark = 1f - (1f - m) * (1f - mid * m) * (1f - outer * m);
            if (dark < targetDark) lo = m; else hi = m;
        }
        return (lo + hi) * 0.5f;
    }

    // ==========================================
    // 初始化
    // ==========================================
    private void LoadShader()
    {
        vignetteShader = Shader.Find("Custom/UnderwaterVignette");
        if (vignetteShader == null)
        {
            Debug.LogError("[SuffocationEffect] 找不到 Shader 'Custom/UnderwaterVignette'！\n" +
                           "請確認 Assets/Shaders/UnderwaterVignette.shader 存在且已被 Unity 編譯（Project 面板按 Ctrl+R）。");
            enabled = false;
        }
    }

    private void SetupOverlayCanvas()
    {
        Camera mainCam = Camera.main;

        GameObject canvasObj = new GameObject("SuffocationCanvas");
        canvasObj.transform.SetParent(transform, false);
        overlayCanvas = canvasObj.AddComponent<Canvas>();

        if (mainCam != null)
        {
            // 改為相機渲染模式，使黑框能依照 Sorting Order 排序
            overlayCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            overlayCanvas.worldCamera = mainCam;
            overlayCanvas.planeDistance = 5f;
            overlayCanvas.sortingLayerName = "Default";
            overlayCanvas.sortingOrder = 30; // 高於背景與水下世界 (0)，但低於設定 UI (48~60)
        }
        else
        {
            overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            overlayCanvas.sortingOrder = 30;
        }

        canvasObj.AddComponent<UnityEngine.UI.CanvasScaler>();
        canvasObj.AddComponent<UnityEngine.UI.GraphicRaycaster>();
    }

    private void CreateAllLayers()
    {
        if (vignetteShader == null) return;

        // 依序建立：外暈 → 中暈 → 主層（越後建立越在上面）
        matOuter  = new Material(vignetteShader);
        imgOuter  = CreateFullscreenLayer("Vignette_Outer", matOuter);

        matMid    = new Material(vignetteShader);
        imgMid    = CreateFullscreenLayer("Vignette_Mid",   matMid);

        matMain   = new Material(vignetteShader);
        imgMain   = CreateFullscreenLayer("Vignette_Main",  matMain);

        // 力竭警示光：疊在黑圈之上，才不會被黑蓋住
        matRing   = new Material(vignetteShader);
        CreateFullscreenLayer("Vignette_ExhaustRing", matRing);

        // 閃光層（最上）
        GameObject flashObj = new GameObject("Vignette_Flash");
        flashObj.transform.SetParent(overlayCanvas.transform, false);
        imgFlash              = flashObj.AddComponent<RawImage>();
        imgFlash.color        = Color.clear;
        imgFlash.raycastTarget = false;
        imgFlash.enabled      = false;
        FullscreenRect(imgFlash.GetComponent<RectTransform>());

        // 立刻初始化材質
        UpdateLayerMaterials();
    }

    private RawImage CreateFullscreenLayer(string name, Material mat)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(overlayCanvas.transform, false);
        RawImage img       = obj.AddComponent<RawImage>();
        img.material       = mat;
        img.color          = Color.white;
        img.raycastTarget  = false;
        FullscreenRect(img.GetComponent<RectTransform>());
        return img;
    }

    private void FullscreenRect(RectTransform rt)
    {
        rt.anchorMin  = Vector2.zero;
        rt.anchorMax  = Vector2.one;
        rt.offsetMin  = Vector2.zero;
        rt.offsetMax  = Vector2.zero;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (matMain  != null) Destroy(matMain);
        if (matMid   != null) Destroy(matMid);
        if (matRing != null) Destroy(matRing);
        if (matOuter != null) Destroy(matOuter);
        if (overlayCanvas != null && overlayCanvas.gameObject != null)
        {
            Destroy(overlayCanvas.gameObject);
        }
    }
}
