using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// ★1204 荒原死亡套件・核心（M 12/4：「被風吹五次才死」「以滿屏的霜代替屏幕全黑」「黑色的她往前走到光球再復活」
///        「做影片中世界兩分的效果」「做模組化處理，方便拆卸和組裝」）。
///
/// 核心只做三件事：
///   1. 在荒原接手「被風吹到石化次數用完」的死亡（12/6 起是第 4 次）：PlayerRespawnSystem.TriggerRespawn() 一開始會問 DeathInterceptor，這裡回答「接手」，
///      就不會黑屏重生。被鳥撞到、掉進坑裡照原本黑屏重生（M 12/4：「鳥撞到一樣黑屏，復活後去掉霜（等同直接五次才死）」；
///      四個角的霜在黑幕裡跟著石化次數歸零清掉）。要讓其他死法也走這套：InterceptOtherDeaths = true。
///   2. 依序跑掛上來的模組（IDeathStage，Order 小的先跑），跑完才真的重生、回到目前的復活點。
///   3. 一張「滿屏的霜」（White）：排序 1500，蓋在重生的黑幕（999）上面，所以從頭到尾不黑屏；
///      在提示條（9000）、文字卡（10000）底下。
///
/// 模組（同一個資料夾，每個檔都可以單獨刪掉；刪掉哪個就少哪一段，其他照常）：
///   DesertFiveHits       五次才死（只在荒原把石化死亡次數改成 5；12/6 起關掉，照 Player.prefab 的 4）
///   DesertDeathFreeze    結冰：滿屏的霜（取代黑屏）；12/4 版的「整片霜只剩黑色的她」組員的 BraceFrostFX 沒有，直接接滿屏的霜
///   DesertLimbo          兩個世界：上面灰黑的雕像、瓦罐、台階，前面有光球
///   DesertLimboShadow    下面世界她的黑影（站得越高越大）
///   DesertLimboBirds     下面世界的鳥影
///   素材：Assets/Resources/DesertLimbo/（換圖不用改程式；沒有圖就用灰色方塊）
/// ★1206 M：「結合風吹四次就死掉繼續我們的」→ 被風吹第 4 次（組員的四角冰藍霜四角全滿）死就走這套：滿屏的霜（取代黑屏）→ 兩個世界 → 回復活點。
///   次數照 Player.prefab 的 maxPetrifyCount（4），DesertFiveHits 已關；四個角的霜用組員 12/6 的 BraceFrostFX。
/// 整包關掉：DesertDeathKit.Enabled = false，或刪掉整個 DesertDeathKit 資料夾
///   （PlayerRespawnSystem 的接口沒有人掛，就跟原本一模一樣）。
/// 測試模式（有 WoNiTa_TESTER.txt）在荒原按 F1：直接死一次，走完整個流程（錄影用）。
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-50)]
public class DesertDeathKit : MonoBehaviour
{
    /// <summary>★1206 M：「結合風吹四次就死掉繼續我們的」→ 打開；第 4 次被風石化死就走這套。</summary>
    public static bool Enabled = true;
    /// <summary>false（預設，M 12/4）＝只有被風吹第五次死才接手；被鳥撞到、掉進坑裡照原本黑屏重生。true＝所有死法都走這套。</summary>
    public static bool InterceptOtherDeaths = false;
    public const string DesertSceneName = "desert";

    public enum Cause { Petrify, Other, Tester }

    /// <summary>一次死亡的資料，傳給每個模組。</summary>
    public class Context
    {
        public Cause cause;
        public int index;            // 這次進荒原第幾次死（0 起算）
        public GameObject player;
        public PlayerRespawnSystem respawn;
        public bool abort;           // 有模組出錯：後面的模組跳過，直接重生
    }

    /// <summary>模組介面：死掉後依序跑 Run；真的重生完再呼叫 AfterRespawn。</summary>
    public interface IDeathStage
    {
        int Order { get; }
        bool StageActive { get; }
        IEnumerator Run(Context ctx);
        void AfterRespawn(Context ctx);
    }

    [Tooltip("真的重生時，黑幕淡入淡出的秒數（黑幕被霜蓋住看不到，縮短）")]
    public float respawnFadeSeconds = 0.25f;
    [Tooltip("真的重生時，黑幕停留的秒數（原本 2.5 秒；被霜蓋住看不到，縮短）")]
    public float respawnBlackSeconds = 0.6f;
    [Tooltip("重生完，滿屏的霜退掉要幾秒")]
    public float whiteOutSeconds = 1.2f;
    [Tooltip("整段死亡流程最長幾秒（模組卡住時強制重生，不會卡死）")]
    public float watchdogSeconds = 150f;
    public Color whiteColor = new Color(0.95f, 0.935f, 0.91f, 1f);

    public static DesertDeathKit Instance { get; private set; }
    public static bool IsRunning { get; private set; }
    public static Context Current { get; private set; }
    /// <summary>滿屏的霜現在多濃（0～1）。</summary>
    public static float WhiteAlpha { get; private set; }

    private static readonly List<IDeathStage> s_stages = new List<IDeathStage>();
    private static readonly List<System.Type> s_moduleTypes = new List<System.Type>();
    private static readonly List<System.Func<bool>> s_moduleOn = new List<System.Func<bool>>();

    private int _deaths;
    private bool _held;              // 死掉那一刻把她定住（PlayerCutsceneHold）；兩個世界開始或重生前放開
    private Canvas _canvas;
    private RawImage _white;
    private Texture2D _whiteTex;
    private Coroutine _run;
    private float _runElapsed;       // 這次死亡流程跑了幾秒（暫停選單時不算）
    private PlayerRespawnSystem _fadeRs;
    private float _fadeSaved = -1f, _blackSaved = -1f;

    // ═════════════ 安裝 ═════════════

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        TryInstall(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoaded(Scene s, LoadSceneMode m) { TryInstall(s); }

    public static bool IsDesert(Scene s)
    {
        return s.IsValid() && string.Equals(s.name, DesertSceneName, System.StringComparison.OrdinalIgnoreCase);
    }

    private static void TryInstall(Scene s)
    {
        if (!Enabled || !IsDesert(s)) return;
        if (Instance == null)
        {
            GameObject go = new GameObject("[荒原死亡套件 DesertDeathKit（自動生成）]");
            SceneManager.MoveGameObjectToScene(go, s);
            go.AddComponent<DesertDeathKit>();
        }
        for (int i = 0; i < s_moduleTypes.Count; i++) InstallModule(s_moduleTypes[i], s_moduleOn[i]);
    }

    /// <summary>模組在自己的 RuntimeInitializeOnLoadMethod 裡呼叫：進荒原時自動掛到核心物件上。</summary>
    public static void AutoInstall(System.Type moduleType, System.Func<bool> isOn)
    {
        if (moduleType == null || s_moduleTypes.Contains(moduleType)) return;
        s_moduleTypes.Add(moduleType);
        s_moduleOn.Add(isOn);
        if (Instance != null) InstallModule(moduleType, isOn);
        else TryInstall(SceneManager.GetActiveScene());
    }

    private static void InstallModule(System.Type t, System.Func<bool> isOn)
    {
        if (Instance == null || t == null) return;
        bool on = true;
        try { on = isOn == null || isOn(); } catch { on = true; }
        if (!on || Instance.GetComponent(t) != null) return;
        Instance.gameObject.AddComponent(t);
    }

    public static void Register(IDeathStage s)
    {
        if (s == null || s_stages.Contains(s)) return;
        s_stages.Add(s);
        s_stages.Sort((a, b) => a.Order.CompareTo(b.Order));
    }

    public static void Unregister(IDeathStage s) { s_stages.Remove(s); }

    private void Awake()
    {
        Instance = this;
        BuildWhite();
        Debug.Log("🕊️【荒原死亡套件】★1204 已安裝：荒原死掉不黑屏，依序跑掛上來的模組，再回復活點。");
    }

    private void OnEnable() { PlayerRespawnSystem.DeathInterceptor = Intercept; }

    private void OnDisable()
    {
        if (PlayerRespawnSystem.DeathInterceptor == (System.Func<bool>)Intercept) PlayerRespawnSystem.DeathInterceptor = null;
        ReleasePlayer();
    }

    private void OnDestroy()
    {
        ReleasePlayer();
        if (Instance == this) Instance = null;
        if (PlayerRespawnSystem.DeathInterceptor == (System.Func<bool>)Intercept) PlayerRespawnSystem.DeathInterceptor = null;
        IsRunning = false;
        Current = null;
        WhiteAlpha = 0f;
        if (_whiteTex != null) Destroy(_whiteTex);
    }

    // ═════════════ 接手死亡 ═════════════

    private bool Intercept()
    {
        if (!Enabled || !isActiveAndEnabled) return false;
        if (IsRunning) return true;                         // 已經在處理一次死亡：後來的（例如又被鳥撞）吞掉
        if (PlayerPetrification.IsGodMode) return false;
        if (!AnyStage()) return false;
        PlayerPetrification pet = FindAnyObjectByType<PlayerPetrification>();
        Cause c = (pet != null && pet.currentPetrifyCount >= pet.maxPetrifyCount) ? Cause.Petrify : Cause.Other;
        if (c != Cause.Petrify && !InterceptOtherDeaths)
        {
            Debug.Log("🕊️【荒原死亡套件】被鳥撞到或掉進坑裡：照原本黑屏重生（四個角的霜在黑幕裡清掉）。");
            return false;
        }
        Begin(c);
        return true;
    }

    private static bool AnyStage()
    {
        for (int i = 0; i < s_stages.Count; i++)
            if (s_stages[i] != null && s_stages[i].StageActive) return true;
        return false;
    }

    /// <summary>直接死一次（測試用；也給其他程式用）。</summary>
    public static bool Kill(Cause cause)
    {
        if (Instance == null || IsRunning || PlayerRespawnSystem.IsAnyRespawning) return false;
        Instance.Begin(cause);
        return true;
    }

    private void Begin(Cause cause)
    {
        GameObject player = FindPlayer();
        Context ctx = new Context
        {
            cause = cause,
            index = _deaths++,
            player = player,
            respawn = FindRespawn(player),
        };
        IsRunning = true;
        Current = ctx;
        _runElapsed = 0f;
        HoldPlayer(player);
        _run = StartCoroutine(RunDeath(ctx));
    }

    /// <summary>死掉那一刻把她定住（不能走、不會掉、動作停住）。被風吹死時她已經石化（剛體停住），不用再抓。</summary>
    private void HoldPlayer(GameObject player)
    {
        if (_held || player == null) return;
        PlayerMovement pm = player.GetComponentInChildren<PlayerMovement>();
        if (pm == null) pm = player.GetComponentInParent<PlayerMovement>();
        if (pm == null) return;
        Rigidbody rb = pm.GetComponent<Rigidbody>();
        if (rb == null) rb = pm.GetComponentInParent<Rigidbody>();
        if (rb != null && rb.isKinematic) return;   // 石化中：已經定住了（對 kinematic 設速度 Unity 會一直警告）
        PlayerCutsceneHold.Acquire(pm, true);
        _held = true;
    }

    /// <summary>放開 HoldPlayer 抓住的她（兩個世界開始、或要重生之前）。沒抓就什麼都不做。</summary>
    public static void ReleasePlayer()
    {
        DesertDeathKit k = Instance;
        if (k == null || !k._held) return;
        k._held = false;
        PlayerCutsceneHold.Release();
    }

    private IEnumerator RunDeath(Context ctx)
    {
        string why = ctx.cause == Cause.Petrify ? "被風吹到石化次數用完" : ctx.cause == Cause.Tester ? "測試 F1" : "其他死法（InterceptOtherDeaths 開著）";
        Debug.Log($"🕊️【荒原死亡套件】第 {ctx.index + 1} 次死（{why}）：不黑屏，跑 {CountActive()} 個模組。");

        IDeathStage[] stages = s_stages.ToArray();
        for (int i = 0; i < stages.Length; i++)
        {
            IDeathStage s = stages[i];
            if (s == null || !s.StageActive) continue;
            if (ctx.abort) break;
            IEnumerator e = null;
            try { e = s.Run(ctx); }
            catch (System.Exception ex) { Debug.LogWarning($"🕊️【荒原死亡套件】{s.GetType().Name} 開始時出錯，直接重生：{ex.Message}"); ctx.abort = true; }
            if (e != null) yield return Guard(e, ctx, s);
        }

        if (WhiteAlpha < 0.99f) yield return FadeWhite(1f, 0.35f);
        ReleasePlayer();     // 兩個世界沒有開（或出錯）時，她還被定著：重生前放開，重生流程自己會再鎖住她
        yield return Respawn(ctx);

        for (int i = 0; i < stages.Length; i++)
        {
            if (stages[i] == null) continue;
            try { stages[i].AfterRespawn(ctx); }
            catch (System.Exception ex) { Debug.LogWarning($"🕊️【荒原死亡套件】{stages[i].GetType().Name}.AfterRespawn 出錯：{ex.Message}"); }
        }

        IsRunning = false;   // 先讓風、鳥恢復（重生保護期照原本的規則走）
        _run = null;
        yield return FadeWhite(0f, whiteOutSeconds);
        if (!IsRunning) Current = null;   // 霜退的時候又死了一次（新的流程已經開始）就不要清掉
        Debug.Log("🕊️【荒原死亡套件】回到復活點，霜退掉。");
    }

    /// <summary>跑一個模組；模組裡出錯就標記 abort、結束這個模組（不會卡住）。</summary>
    private IEnumerator Guard(IEnumerator e, Context ctx, IDeathStage s)
    {
        while (true)
        {
            object cur;
            try
            {
                if (!e.MoveNext()) yield break;
                cur = e.Current;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"🕊️【荒原死亡套件】{s.GetType().Name} 出錯，跳過後面的模組直接重生：{ex.Message}\n{ex.StackTrace}");
                ctx.abort = true;
                DisposeQuietly(e);
                yield break;
            }
            if (_runElapsed > watchdogSeconds)
            {
                Debug.LogWarning($"🕊️【荒原死亡套件】{s.GetType().Name} 超過 {watchdogSeconds:F0} 秒，強制重生。");
                ctx.abort = true;
                DisposeQuietly(e);   // 讓模組的 finally 跑完（例如兩個世界把她、鏡頭還原）
                yield break;
            }
            yield return cur;
        }
    }

    private static void DisposeQuietly(IEnumerator e)
    {
        try { (e as System.IDisposable)?.Dispose(); }
        catch (System.Exception ex) { Debug.LogWarning("🕊️【荒原死亡套件】模組收尾出錯：" + ex.Message); }
    }

    private IEnumerator Respawn(Context ctx)
    {
        PlayerRespawnSystem rs = ctx.respawn != null ? ctx.respawn : FindRespawn(FindPlayer());
        if (rs == null)
        {
            Debug.LogWarning("🕊️【荒原死亡套件】找不到 PlayerRespawnSystem，沒辦法重生。");
            yield break;
        }
        _fadeRs = rs;
        _fadeSaved = rs.fadeDuration;
        _blackSaved = rs.blackScreenTime;
        rs.fadeDuration = Mathf.Min(_fadeSaved, Mathf.Max(0.05f, respawnFadeSeconds));
        rs.blackScreenTime = Mathf.Min(_blackSaved, Mathf.Max(0.1f, respawnBlackSeconds));
        PlayerRespawnSystem.BypassDeathInterceptorOnce = true;
        rs.TriggerRespawn();
        PlayerRespawnSystem.BypassDeathInterceptorOnce = false;

        float t = 0f;
        while (!PlayerRespawnSystem.IsAnyRespawning && t < 2f) { t += Time.unscaledDeltaTime; yield return null; }
        t = 0f;
        while (PlayerRespawnSystem.IsAnyRespawning && t < 25f) { t += Time.unscaledDeltaTime; yield return null; }
        RestoreFade();
    }

    private void RestoreFade()
    {
        if (_fadeRs != null && _fadeSaved > 0f) _fadeRs.fadeDuration = _fadeSaved;
        if (_fadeRs != null && _blackSaved >= 0f) _fadeRs.blackScreenTime = _blackSaved;
        _fadeRs = null;
        _fadeSaved = -1f;
        _blackSaved = -1f;
    }

    /// <summary>最後防線：死亡流程卡住超過 watchdogSeconds＋60 秒（例如某段演出的例外把協程整個砍掉）→
    /// 每個模組收尾、放開她、霜拿掉，照原本的黑屏重生。玩家一定拿回控制權，之後的死亡也照常。</summary>
    private void ForceFinish(string why)
    {
        Debug.LogWarning($"🕊️【荒原死亡套件】{why}：強制收尾，照原本的方式重生。");
        if (_run != null) { StopCoroutine(_run); _run = null; }
        Context ctx = Current;
        IDeathStage[] stages = s_stages.ToArray();
        for (int i = 0; i < stages.Length; i++)
        {
            if (stages[i] == null) continue;
            try { stages[i].AfterRespawn(ctx); }
            catch (System.Exception ex) { Debug.LogWarning($"🕊️【荒原死亡套件】{stages[i].GetType().Name} 收尾出錯：{ex.Message}"); }
        }
        ReleasePlayer();
        RestoreFade();
        IsRunning = false;
        Current = null;
        SetWhite(0f);
        PlayerRespawnSystem rs = FindRespawn(FindPlayer());
        if (rs != null && !PlayerRespawnSystem.IsAnyRespawning)
        {
            PlayerRespawnSystem.BypassDeathInterceptorOnce = true;
            rs.TriggerRespawn();
            PlayerRespawnSystem.BypassDeathInterceptorOnce = false;
        }
    }

    private void Update()
    {
        if (IsRunning)
        {
            // 死亡流程中：風屏息、鳥群不放行（流程結束後 0.5 秒內恢復）
            WindGustSystem w = WindGustSystem.Instance;
            if (w != null) w.HoldCalm(0.5f);
            IndividualBirdEnemy.SuppressAllUntil = Mathf.Max(IndividualBirdEnemy.SuppressAllUntil, Time.time + 0.5f);
            if (Time.timeScale > 0.01f) _runElapsed += Time.unscaledDeltaTime;   // 暫停選單打開時不算
            if (_runElapsed > watchdogSeconds + 60f) ForceFinish($"死亡流程超過 {watchdogSeconds + 60f:F0} 秒沒結束");
        }
        else if (TesterMode.Enabled && Input.GetKeyDown(KeyCode.F1))
        {
            Debug.Log("🕊️【荒原死亡套件】測試 F1：直接死一次。");
            Kill(Cause.Tester);
        }
    }

    // ═════════════ 滿屏的霜 ═════════════

    private void BuildWhite()
    {
        GameObject cgo = new GameObject("[滿屏的霜]");
        cgo.transform.SetParent(transform, false);
        _canvas = cgo.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 1500;
        cgo.AddComponent<CanvasScaler>();
        GameObject igo = new GameObject("Frost");
        igo.transform.SetParent(cgo.transform, false);
        _white = igo.AddComponent<RawImage>();
        _white.raycastTarget = false;
        _whiteTex = BuildFrostTexture();
        _white.texture = _whiteTex;
        RectTransform rt = _white.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        SetWhite(0f);
    }

    /// <summary>不透明的霜（骨白、帶一點霜紋），跟原本那層霜同一個顏色。</summary>
    private static Texture2D BuildFrostTexture()
    {
        const int W = 256, H = 144;
        Color32[] px = new Color32[W * H];
        for (int y = 0; y < H; y++)
        {
            float v = (y + 0.5f) / H * 2f - 1f;
            for (int x = 0; x < W; x++)
            {
                float u = (x + 0.5f) / W * 2f - 1f;
                float f = Mathf.PerlinNoise(u * 6.3f + 3.1f, v * 6.3f + 7.7f) * 0.6f + Mathf.PerlinNoise(u * 17f + 9.2f, v * 17f + 1.3f) * 0.4f;
                byte l = (byte)Mathf.RoundToInt(255f * Mathf.Lerp(0.93f, 1f, f));
                px[y * W + x] = new Color32(l, l, l, 255);
            }
        }
        Texture2D t = new Texture2D(W, H, TextureFormat.RGBA32, false);
        t.name = "Procedural_FullFrost";
        t.hideFlags = HideFlags.HideAndDontSave;
        t.wrapMode = TextureWrapMode.Clamp;
        t.SetPixels32(px);
        t.Apply(false, true);
        return t;
    }

    public static void SetWhite(float a)
    {
        WhiteAlpha = Mathf.Clamp01(a);
        DesertDeathKit k = Instance;
        if (k == null || k._white == null) return;
        Color c = k.whiteColor;
        k._white.color = new Color(c.r, c.g, c.b, WhiteAlpha);
        bool show = WhiteAlpha > 0.001f;
        if (k._white.gameObject.activeSelf != show) k._white.gameObject.SetActive(show);
    }

    /// <summary>滿屏的霜淡到 target（模組在自己的 Run 裡 yield return 這個）。</summary>
    public static IEnumerator FadeWhite(float target, float seconds)
    {
        int token = ++s_fadeToken;   // 後來的淡入淡出接手：前一個自己停（不會兩個搶著改）
        float from = WhiteAlpha;
        if (seconds <= 0.001f) { SetWhite(target); yield break; }
        float t = 0f;
        while (t < seconds)
        {
            if (token != s_fadeToken) yield break;
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / seconds);
            SetWhite(Mathf.Lerp(from, target, k * k * (3f - 2f * k)));
            yield return null;
        }
        if (token == s_fadeToken) SetWhite(target);
    }

    private static int s_fadeToken;

    // ═════════════ 小工具 ═════════════

    public static GameObject FindPlayer()
    {
        PlayerMovement pm = FindAnyObjectByType<PlayerMovement>();
        if (pm != null) return pm.gameObject;
        GameObject g = GameObject.FindGameObjectWithTag("Player");
        return g;
    }

    public static PlayerRespawnSystem FindRespawn(GameObject player)
    {
        PlayerRespawnSystem rs = null;
        if (player != null)
        {
            rs = player.GetComponentInChildren<PlayerRespawnSystem>();
            if (rs == null) rs = player.GetComponentInParent<PlayerRespawnSystem>();
        }
        if (rs == null) rs = FindAnyObjectByType<PlayerRespawnSystem>();
        return rs;
    }

    private static int CountActive()
    {
        int n = 0;
        for (int i = 0; i < s_stages.Count; i++) if (s_stages[i] != null && s_stages[i].StageActive) n++;
        return n;
    }
}
