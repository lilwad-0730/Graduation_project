using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// ★1207 手把震動（目前只有荒原用）。呼叫端只管 Play / SetContinuous，
/// 隱藏的 Runner 每幀把所有一次性＋持續震動取最大值，乘上倍率後送給手把。
/// 暫停（timeScale=0）、設定關閉、沒接手把、換場景、失去焦點時一律歸零。
/// </summary>
public static class PadRumble
{
    public static bool Enabled = true;          // 之後設定頁的開關
    public static float Intensity = 1f;         // 0～1 全域倍率（之後設定頁的滑桿）
    /// <summary>★1207 獨佔模式（書頭怪出現後到死亡前）：只有 PlayExclusive 的震動會送出，其他一次性與持續震動全部不送；
    /// 選單的 UI 震動只在暫停時照常。換場景自動關掉。</summary>
    public static bool ExclusiveMode;
    public static bool DebugLog = false;        // ★1207 診斷：每次真的送給手把的數值寫進 log（查「某段沒感覺到震動」用），查完改 false

    private static PadRumbleSettings _settings;
    /// <summary>從 Resources/PadRumble/PadRumbleSettings 載入；找不到就用程式內建預設值。</summary>
    public static PadRumbleSettings Settings
    {
        get
        {
            if (_settings == null)
            {
                _settings = Resources.Load<PadRumbleSettings>("PadRumble/PadRumbleSettings");
                if (_settings == null) _settings = ScriptableObject.CreateInstance<PadRumbleSettings>();
            }
            return _settings;
        }
        set { _settings = value; }
    }

    /// <summary>目前場景是不是荒原。</summary>
    public static bool InDesert => string.Equals(SceneManager.GetActiveScene().name, "desert", System.StringComparison.OrdinalIgnoreCase);

    /// <summary>★1207 目前場景是不是玻璃館（dark glasses）／水下（underwater）：場景名稱包含關鍵字。</summary>
    public static bool InGlassHall => SceneNameHas("glass");
    public static bool InUnderwater => SceneNameHas("underwater");

    private static bool SceneNameHas(string key)
    {
        return SceneManager.GetActiveScene().name.IndexOf(key, System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public static void Play(RumblePreset p) { Play(p.low, p.high, p.seconds, p.fade); }

    public static void Play(float low, float high, float seconds, bool fade = true)
    {
        PadRumbleRunner r = PadRumbleRunner.Get();
        if (r != null) r.AddPulse(low, high, seconds, fade);
    }

    /// <summary>★1207 獨佔模式下唯一會送出的震動（書頭怪心跳用）。沒開獨佔模式時跟 Play 一樣。</summary>
    public static void PlayExclusive(RumblePreset p)
    {
        PadRumbleRunner r = PadRumbleRunner.Get();
        if (r != null) r.AddPulse(p.low, p.high, p.seconds, p.fade, false, true);
    }

    /// <summary>★1207 選單用：暫停（timeScale=0）時也會震（只有一次性脈衝，持續震動仍然被壓掉）。</summary>
    public static void PlayUI(RumblePreset p)
    {
        if (p.seconds <= 0f) return;
        PadRumbleRunner r = PadRumbleRunner.Get();
        if (r != null) r.AddPulse(p.low, p.high, p.seconds, p.fade, true);
    }

    /// <summary>★1207 選單用：只在「正在用手把操作」時才震（滑鼠鍵盤操作選單時不震）。</summary>
    public static void PlayUIPad(RumblePreset p)
    {
        if (InputPrompt.IsPad) PlayUI(p);
    }

    public static void SetContinuous(string key, float low, float high)
    {
        PadRumbleRunner r = PadRumbleRunner.Get();
        if (r != null) r.SetContinuous(key, low, high);
    }

    public static void ClearContinuous(string key)
    {
        // 沒有 Runner 就代表沒有任何震動，不必特地建一個
        if (PadRumbleRunner.Instance != null) PadRumbleRunner.Instance.ClearContinuous(key);
    }

    /// <summary>★1207 只清所有「持續震動」（一次性脈衝留著）。重生時用：死亡那一下照震完，但拖著箱子、被狼拉扯之類的持續震動一定要斷掉。</summary>
    public static void ClearAllContinuous()
    {
        if (PadRumbleRunner.Instance != null) PadRumbleRunner.Instance.ClearAllContinuous();
    }

    public static void StopAll()
    {
        if (PadRumbleRunner.Instance != null) PadRumbleRunner.Instance.ClearAll();
    }
}

/// <summary>PadRumble 的執行者：第一次呼叫時自動建立，跨場景存活。</summary>
public class PadRumbleRunner : MonoBehaviour
{
    public static PadRumbleRunner Instance { get; private set; }

    private struct Pulse { public float low, high, left, total; public bool fade, ignorePause, exclusive; }

    private readonly List<Pulse> _pulses = new List<Pulse>();
    private readonly Dictionary<string, Vector2> _continuous = new Dictionary<string, Vector2>();

    private Gamepad _pad;            // 上一次送出馬達速度的手把
    private float _sentLow, _sentHigh;

    public static PadRumbleRunner Get()
    {
        if (Instance != null) return Instance;
        if (!Application.isPlaying) return null;
        GameObject go = new GameObject("[PadRumble]");
        DontDestroyOnLoad(go);
        return go.AddComponent<PadRumbleRunner>();   // Awake 會設定 Instance
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    public void AddPulse(float low, float high, float seconds, bool fade, bool ignorePause = false, bool exclusive = false)
    {
        if (seconds <= 0f) return;
        if (PadRumble.ExclusiveMode && !exclusive && !ignorePause) return;   // ★1207 獨佔中：其他震動直接丟掉（獨佔結束後也不會補震）
        _pulses.Add(new Pulse { low = low, high = high, left = seconds, total = seconds, fade = fade, ignorePause = ignorePause, exclusive = exclusive });
    }

    public void SetContinuous(string key, float low, float high) { _continuous[key] = new Vector2(low, high); }
    public void ClearContinuous(string key) { _continuous.Remove(key); }

    public void ClearAllContinuous() { _continuous.Clear(); }

    public void ClearAll()
    {
        _pulses.Clear();
        _continuous.Clear();
        StopMotors();
    }

    private void OnSceneLoaded(Scene s, LoadSceneMode m) { if (m == LoadSceneMode.Single) PadRumble.ExclusiveMode = false; ClearAll(); }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float low = 0f, high = 0f;
        bool paused = Time.timeScale == 0f;   // ★1207 暫停時只有 UI 脈衝算數
        bool excl = PadRumble.ExclusiveMode;   // ★1207 獨佔中：只算獨佔脈衝（暫停時的 UI 脈衝照算）

        for (int i = _pulses.Count - 1; i >= 0; i--)
        {
            Pulse p = _pulses[i];
            float k = p.fade ? Mathf.Clamp01(p.left / p.total) : 1f;
            bool counts = paused ? p.ignorePause : (!excl || p.exclusive);
            if (counts)
            {
                low = Mathf.Max(low, p.low * k);
                high = Mathf.Max(high, p.high * k);
            }
            p.left -= dt;
            if (p.left <= 0f) _pulses.RemoveAt(i); else _pulses[i] = p;
        }
        if (!paused && !excl)
        {
            foreach (KeyValuePair<string, Vector2> kv in _continuous)
            {
                low = Mathf.Max(low, kv.Value.x);
                high = Mathf.Max(high, kv.Value.y);
            }
        }

        float mul = Mathf.Clamp01(PadRumble.Intensity) * Mathf.Clamp01(PadRumble.Settings.intensity);
        low = Mathf.Clamp01(low * mul);
        high = Mathf.Clamp01(high * mul);

        Gamepad pad = Gamepad.current;
        if (!PadRumble.Enabled || pad == null) { low = 0f; high = 0f; }

        if (pad != _pad)
        {
            StopMotors();      // 換手把（或拔掉）：舊的那支先歸零
            _pad = pad;
            if (PadRumble.DebugLog && pad != null) Debug.Log($"【手把震動】目前手把：{pad.displayName}（{pad.GetType().Name}）");
        }
        if (_pad == null) return;

        // 變化很小就不重送；但要歸零時一定送
        bool changed = Mathf.Abs(low - _sentLow) > 0.003f || Mathf.Abs(high - _sentHigh) > 0.003f   // ★1207 原本 0.01：微弱震動的小變化送不出去（旁白時卡在 0.041 沒降到 0.032）
                       || ((low == 0f && high == 0f) && (_sentLow != 0f || _sentHigh != 0f));
        if (!changed) return;
        try { _pad.SetMotorSpeeds(low, high); }
        catch (System.Exception) { /* WebGL／不支援震動的手把：不能丟例外 */ }
        _sentLow = low; _sentHigh = high;
        if (PadRumble.DebugLog)
        {
            string src = "";
            foreach (KeyValuePair<string, Vector2> kv in _continuous) src += $" {kv.Key}={kv.Value.x:F3}/{kv.Value.y:F3}";
            Debug.Log($"【手把震動】t={Time.time:F2} 送出 低={low:F3} 高={high:F3}（脈衝 {_pulses.Count} 個，持續：{(src.Length > 0 ? src : " 無")}）");
        }
    }

    /// <summary>把目前（或上一支）手把的馬達歸零。</summary>
    private void StopMotors()
    {
        if (_pad != null)
        {
            try { _pad.ResetHaptics(); }
            catch (System.Exception) { }
        }
        _sentLow = 0f; _sentHigh = 0f;
    }

    private void OnApplicationFocus(bool focus) { if (!focus) StopMotors(); }
    private void OnApplicationPause(bool paused) { if (paused) StopMotors(); }
    private void OnApplicationQuit() { StopMotors(); }

    private void OnDisable() { StopMotors(); }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            StopMotors();
            Instance = null;
        }
    }
}
