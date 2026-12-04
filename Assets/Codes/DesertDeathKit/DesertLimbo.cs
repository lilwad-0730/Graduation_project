using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ★1204 荒原死亡套件・模組「兩個世界」。
/// M 12/4：「黑色的他往前走到光球，做影片內容，黑白灰，女人殘缺雕像，頭頂瓦罐的女人雕像，地上的瓦罐，趴在地上的雕像女人等等」
///         「做影片中世界兩分的效果，主角形象正常，不用變黑，直接在上面的世界往前移動，去到高處，下方世界主角的影子就變大，
///          在平地下方世界的影子就正常，鳥群變成黑影在下方世界」
///         「讓玩家走到前面的位置拿到光球後再復活，復活的位置一樣就是我們選擇的復活點上」；第二次以後縮短（M 選）。
///
/// 死掉、滿屏的霜之後，霜退開，畫面分成上下兩個世界：
///   上面：灰黑的世界——頂著瓦罐的女人、碎掉的女人、跪坐蜷縮的女人、很大的坐著的女人（都沒有臉），地上的瓦罐與碎片，
///         可以跳上去的石台（高處，每階 0.75 公尺）。她是原本的樣子（有顏色），往右走，前面有光球。
///   下面：全白，只有黑影（她的影子 DesertLimboShadow、鳥影 DesertLimboBirds，各自是一個模組）。
/// 碰到光球 → 白光 → 交回核心，回到目前的復活點（荒原的 RespawnPoint）。
/// 第一次死走完整一段（約 20 秒）；同一次進荒原再死，從第二段台階前開始（約 6 秒）。
///
/// 做法：世界蓋在荒原場景裡、很遠的高空（origin，預設 x＝-600、y＝400，不會碰到荒原的任何東西）；
///   她被移過去，她的模型暫時換到圖層 31；主鏡頭暫停 Cinemachine、只拍這個世界（圖層 30）和她（圖層 31），
///   荒原的背景、沙塵、天色、提示圖示都不會被拍進來。離開時她回到死掉的位置、圖層與鏡頭還原，再交給原本的重生。
///   在兩個世界裡暫停：脫困系統（PlayerUnstuck）、進度存檔（ProgressSave，不把兩個世界的位置記成「安全位置」）、
///   主鏡頭的邊界鎖（SimpleCameraBounds）；離開時照原本的設定還原。
/// 素材：Assets/Resources/DesertLimbo/ 的 png（statue_jar_woman、statue_broken、statue_curled、statue_seated、jar_a、jar_b、jar_c、
///   jar_fallen、shards、block、orb_glow）。換圖不用改程式；少了哪張就畫灰色方塊。版面在 BuildLayout() 裡。
/// 拿掉：DesertLimbo.Enabled = false，或刪掉這個檔（滿屏的霜之後直接回復活點）。
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(20000)]   // LateUpdate 最後才放鏡頭（主鏡頭邊界 9999、視差 10000 之後，不被別的程式蓋掉）
public class DesertLimbo : MonoBehaviour, DesertDeathKit.IDeathStage
{
    public static bool Enabled = true;

    /// <summary>給子模組（影子、鳥影）：進入／離開兩個世界。</summary>
    public static event System.Action<DesertLimbo> Entered;
    public static event System.Action<DesertLimbo> Exited;
    public static DesertLimbo Active { get; private set; }

    public const int LimboLayer = 30;   // 專案的 Tags and Layers 只命名到 6，30 沒有人用
    /// <summary>她的模型在兩個世界裡暫時用的圖層（影子模組只拍這一層）。冰晶的剪影也借用 31，但那時候已經收掉了。</summary>
    public const int PlayerLayer = 31;
    public const string ArtFolder = "DesertLimbo/";

    [Header("位置（荒原場景裡、很遠的高空）")]
    public Vector3 origin = new Vector3(-600f, 400f, 0f);
    [Tooltip("鏡頭大小（荒原是 17；這裡拉近一點，看得清雕像和影子）")]
    public float cameraSize = 9f;
    [Tooltip("鏡頭中心比上下世界的分界高多少")]
    public float cameraAboveHorizon = 1.6f;
    [Tooltip("鏡頭往她前進方向多看幾公尺")]
    public float cameraLead = 3f;

    [Header("流程")]
    public float revealSeconds = 1.6f;
    public float exitWhiteSeconds = 0.7f;
    [Tooltip("第一次從哪裡開始（相對 origin 的 x）")]
    public float fullStartX = 0f;
    [Tooltip("第二次以後從哪裡開始（第二段台階前）")]
    public float shortStartX = 40f;
    public float orbX = 66f;
    public float orbY = 1.7f;
    public float orbReach = 1.4f;
    [Tooltip("最多幾秒（卡住時自動結束）")]
    public float maxSeconds = 90f;

    [Header("顏色（黑白灰）")]
    public Color skyTop = new Color(0.085f, 0.085f, 0.095f, 1f);
    public Color skyHorizon = new Color(0.25f, 0.25f, 0.26f, 1f);
    public Color lowerWorld = new Color(0.95f, 0.945f, 0.93f, 1f);
    public Color blockTint = new Color(0.78f, 0.78f, 0.8f, 1f);

    [Header("聲音")]
    [Tooltip("兩個世界裡聲音變悶（低通 Hz；0＝不處理）")]
    public float muffleCutoff = 900f;
    [Range(0f, 1f)] public float volumeScale = 0.55f;

    public int Order { get { return 30; } }
    public bool StageActive { get { return Enabled && isActiveAndEnabled; } }

    /// <summary>上下兩個世界的分界（世界座標 y）。</summary>
    public float HorizonY { get { return origin.y; } }
    public float WorldZ { get { return origin.z; } }
    public Transform Player { get { return _player; } }
    public Collider PlayerCollider { get { return _playerCol; } }
    public Camera Cam { get { return _cam; } }

    private GameObject _root;
    private Transform _player;
    private Rigidbody _rb;
    private Collider _playerCol;
    private Vector3 _deathPos;
    private Camera _cam;
    private Behaviour _brain;
    private bool _brainWasEnabled, _savedOrtho, _camSaved;
    private int _savedMask;
    private float _savedSize;
    private Vector3 _savedCamPos;
    private Quaternion _savedCamRot;
    private AudioLowPassFilter _lpf;
    private bool _lpfWasEnabled;
    private float _lpfSavedCutoff = 22000f;
    private float _savedVolume = -1f, _setVolume = -1f;
    private readonly List<GameObject> _layerGos = new List<GameObject>();
    private readonly List<int> _layerSaved = new List<int>();
    private bool _savedUnstuck, _savedProgress, _savedBoundsBypass, _flagsSaved;
    private Transform _orb, _orbCore;
    private float _orbFlash;
    private float _camX;
    private readonly List<Object> _owned = new List<Object>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot() { DesertDeathKit.AutoInstall(typeof(DesertLimbo), () => Enabled); }

    private void OnEnable() { DesertDeathKit.Register(this); }

    private void OnDisable()
    {
        DesertDeathKit.Unregister(this);
        if (Active == this) Exit(false);
    }

    private void OnDestroy()
    {
        if (Active == this) Exit(false);
        for (int i = 0; i < _owned.Count; i++) if (_owned[i] != null) Destroy(_owned[i]);
        _owned.Clear();
        if (_root != null) Destroy(_root);
    }

    // ═════════════ 流程 ═════════════

    public IEnumerator Run(DesertDeathKit.Context ctx)
    {
        if (DesertDeathKit.WhiteAlpha < 0.99f) yield return DesertDeathKit.FadeWhite(1f, 0.4f);
        GameObject p = ctx.player != null ? ctx.player : DesertDeathKit.FindPlayer();
        if (p == null) { Debug.LogWarning("🕊️【兩個世界】找不到她，跳過。"); yield break; }

        Build();
        bool shortRun = ctx.index >= 1;
        float startX = shortRun ? shortStartX : fullStartX;
        try
        {
            Enter(p, startX);
            Debug.Log($"🕊️【兩個世界】進入（{(shortRun ? "第二次以後，從第二段台階前開始" : "第一次，完整一段")}）：往前走到光球。");
            yield return DesertDeathKit.FadeWhite(0f, revealSeconds);

            float t = 0f;
            bool reached = false;
            Vector3 orbPos = origin + new Vector3(orbX, orbY, 0f);
            while (t < maxSeconds && Active == this)
            {
                t += Time.deltaTime;
                if (_player == null) break;
                Vector3 pos = _player.position;
                if (pos.y < origin.y - 6f)   // 不應該發生；掉出去就放回起點
                {
                    Debug.LogWarning("🕊️【兩個世界】她掉出去了，放回起點。");
                    Teleport(startX);
                }
                Vector3 c = _playerCol != null ? _playerCol.bounds.center : pos;
                if (Mathf.Abs(c.x - orbPos.x) < orbReach && Mathf.Abs(c.y - orbPos.y) < 2.4f) { reached = true; break; }
                yield return null;
            }
            Debug.Log(reached ? $"🕊️【兩個世界】碰到光球（{t:F1} 秒）：回到復活點。" : $"🕊️【兩個世界】超過 {maxSeconds:F0} 秒，自動結束。");

            // 白光：光球放大＋滿屏的霜
            _orbFlash = 0.001f;
            yield return DesertDeathKit.FadeWhite(1f, exitWhiteSeconds);
        }
        finally
        {
            // 正常走完、或中途出錯被核心收掉：都把她搬回死掉的位置、鏡頭與設定還原，再交給重生
            if (Active == this) Exit(true);
        }
    }

    public void AfterRespawn(DesertDeathKit.Context ctx)
    {
        if (Active == this) Exit(false);   // 保險：出錯中斷時也一定還原
    }

    // ═════════════ 進出 ═════════════

    private void Enter(GameObject p, float startX)
    {
        _player = p.transform;
        _rb = p.GetComponent<Rigidbody>();
        if (_rb == null) _rb = p.GetComponentInChildren<Rigidbody>();
        _playerCol = null;
        foreach (Collider c in p.GetComponentsInChildren<Collider>())
        {
            if (c == null || c.isTrigger || !c.enabled) continue;
            if (_playerCol == null || c.bounds.size.y > _playerCol.bounds.size.y) _playerCol = c;
        }
        _deathPos = _rb != null ? _rb.position : _player.position;
        origin.z = _player.position.z;                 // 世界跟她在同一個深度
        if (_root != null) _root.transform.position = origin;

        // 冰晶的整片霜、剪影收掉（剪影借用的圖層要先還原）；放開死掉時定住她的鎖；解除石化、次數歸零（同重生時的清法）
        BraceFrostFX.ResetForDeath();
        DesertDeathKit.ReleasePlayer();
        PlayerPetrification pet = p.GetComponentInChildren<PlayerPetrification>();
        if (pet != null) pet.ClearAllNegativeEffects();
        BraceFrostFX.Suppressed = true;

        // 兩個世界裡先停掉：脫困（不要把她從台階邊「救」回荒原）、進度存檔（不要把這裡記成安全位置）、主鏡頭邊界鎖
        _savedUnstuck = PlayerUnstuck.Enabled;
        _savedProgress = ProgressSave.Enabled;
        _savedBoundsBypass = SimpleCameraBounds.isBypassed;
        _flagsSaved = true;
        PlayerUnstuck.Enabled = false;
        ProgressSave.Enabled = false;
        SimpleCameraBounds.isBypassed = true;

        // 她的模型換到圖層 31。身上有碰撞體的物件不動（免得改到物理判定）：Player 本體那個方塊本來就是關著的，
        //   真正看得到的是底下的模型（沒有碰撞體）。主鏡頭只拍 30、31，荒原跟著鏡頭走的東西（天色、沙塵）都不會進來。
        _layerGos.Clear();
        _layerSaved.Clear();
        foreach (Renderer r in p.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            GameObject g = r.gameObject;
            if (g.GetComponent<Collider>() != null) continue;
            if (_layerGos.Contains(g)) continue;
            _layerGos.Add(g);
            _layerSaved.Add(g.layer);
            g.layer = PlayerLayer;
        }

        Teleport(startX);

        // 主鏡頭：暫停 Cinemachine，只拍這個世界和她
        _cam = Camera.main;
        if (_cam != null)
        {
            _savedMask = _cam.cullingMask;
            _savedSize = _cam.orthographicSize;
            _savedOrtho = _cam.orthographic;
            _savedCamPos = _cam.transform.position;
            _savedCamRot = _cam.transform.rotation;
            _camSaved = true;
            _brain = _cam.GetComponent("CinemachineBrain") as Behaviour;
            _brainWasEnabled = _brain != null && _brain.enabled;
            if (_brain != null) _brain.enabled = false;
            _cam.cullingMask = (1 << LimboLayer) | (1 << PlayerLayer);
            _cam.orthographic = true;
            _cam.orthographicSize = cameraSize;
            _camX = TargetCamX();
            PlaceCamera(true);
        }

        // 聲音變悶（跟重生的悶音用同一個 AudioLowPassFilter：一台鏡頭只能有一個；離開時不拆，關掉、頻率還原）
        AudioListener al = FindAnyObjectByType<AudioListener>();
        if (al != null && muffleCutoff > 0f)
        {
            _lpf = al.GetComponent<AudioLowPassFilter>();
            if (_lpf == null) _lpf = al.gameObject.AddComponent<AudioLowPassFilter>();
            if (_lpf != null)
            {
                _lpfWasEnabled = _lpf.enabled;
                _lpfSavedCutoff = _lpf.cutoffFrequency;
                _lpf.enabled = true;
                _lpf.cutoffFrequency = muffleCutoff;
            }
        }
        _savedVolume = AudioListener.volume;
        _setVolume = _savedVolume * volumeScale;
        AudioListener.volume = _setVolume;

        _root.SetActive(true);
        _orbFlash = 0f;
        Active = this;
        try { Entered?.Invoke(this); }
        catch (System.Exception e) { Debug.LogWarning("🕊️【兩個世界】子模組進入時出錯（不影響主流程）：" + e.Message); }
    }

    private void Exit(bool moveBack)
    {
        if (Active != this) return;
        try { Exited?.Invoke(this); }
        catch (System.Exception e) { Debug.LogWarning("🕊️【兩個世界】子模組離開時出錯：" + e.Message); }
        Active = null;
        if (_root != null) _root.SetActive(false);

        // 她回到死掉的位置（鏡頭還在那裡），再交給原本的重生（回到復活點）
        if (moveBack && _player != null) WarpPlayer(_deathPos);
        if (_cam != null && _camSaved)
        {
            _cam.cullingMask = _savedMask;
            _cam.orthographic = _savedOrtho;
            _cam.orthographicSize = _savedSize;
            _cam.transform.SetPositionAndRotation(_savedCamPos, _savedCamRot);
            if (_brain != null) _brain.enabled = _brainWasEnabled;
        }
        _camSaved = false;
        if (_lpf != null)
        {
            _lpf.cutoffFrequency = _lpfSavedCutoff;
            _lpf.enabled = _lpfWasEnabled;
        }
        _lpf = null;
        // 音量：玩家在兩個世界裡自己調過（設定選單）就不蓋掉
        if (_savedVolume >= 0f && Mathf.Abs(AudioListener.volume - _setVolume) < 0.001f) AudioListener.volume = _savedVolume;
        _savedVolume = -1f;
        for (int i = 0; i < _layerGos.Count; i++) if (_layerGos[i] != null) _layerGos[i].layer = _layerSaved[i];
        _layerGos.Clear();
        _layerSaved.Clear();
        if (_flagsSaved)
        {
            PlayerUnstuck.Enabled = _savedUnstuck;
            ProgressSave.Enabled = _savedProgress;
            SimpleCameraBounds.isBypassed = _savedBoundsBypass;
            _flagsSaved = false;
        }
        BraceFrostFX.Suppressed = false;
    }

    private void Teleport(float startX)
    {
        if (_player == null) return;
        float feetOffset = 0f;
        if (_playerCol != null) feetOffset = _player.position.y - _playerCol.bounds.min.y;
        WarpPlayer(new Vector3(origin.x + startX, origin.y + feetOffset + 0.05f, origin.z));
    }

    /// <summary>搬她：有 PlayerMovement 就用它的 WarpTo（重生、傳送也是用這個：速度歸零、鏡頭目標跟著過去、取消墜落與劇情走路）。</summary>
    private void WarpPlayer(Vector3 pos)
    {
        if (_player == null) return;
        PlayerMovement pm = _player.GetComponentInChildren<PlayerMovement>();
        if (pm == null) pm = _player.GetComponentInParent<PlayerMovement>();
        if (pm != null && (_rb == null || !_rb.isKinematic)) pm.WarpTo(pos);
        else
        {
            if (_rb != null)
            {
                if (!_rb.isKinematic) { _rb.linearVelocity = Vector3.zero; _rb.angularVelocity = Vector3.zero; }
                _rb.position = pos;
            }
            _player.position = pos;
        }
        Physics.SyncTransforms();
    }

    private float TargetCamX()
    {
        float x = _player != null ? _player.position.x : origin.x;
        return Mathf.Clamp(x + cameraLead, origin.x + 4f, origin.x + orbX - 2f);
    }

    private void PlaceCamera(bool snap)
    {
        if (_cam == null) return;
        float target = TargetCamX();
        _camX = snap ? target : Mathf.Lerp(_camX, target, 1f - Mathf.Exp(-4f * Time.deltaTime));
        _cam.transform.position = new Vector3(_camX, origin.y + cameraAboveHorizon, _savedCamPos.z - _deathPos.z + origin.z);
        _cam.orthographicSize = cameraSize;
    }

    private void LateUpdate()
    {
        if (Active != this) return;
        PlaceCamera(false);
        if (_orb != null)
        {
            float s = 1f + 0.08f * Mathf.Sin(Time.time * 2.2f);
            if (_orbFlash > 0f) { _orbFlash += Time.deltaTime; s *= 1f + 14f * _orbFlash * _orbFlash; }
            _orb.localScale = new Vector3(s * 3.2f, s * 3.2f, 1f);
            if (_orbCore != null) _orbCore.localScale = new Vector3(s * 1.1f, s * 1.1f, 1f);
            Vector3 op = _orb.localPosition;
            op.y = orbY + 0.12f * Mathf.Sin(Time.time * 1.3f);
            _orb.localPosition = op;
            if (_orbCore != null) _orbCore.localPosition = new Vector3(op.x, op.y, op.z - 0.01f);
        }
    }

    // ═════════════ 蓋世界 ═════════════

    private void Build()
    {
        if (_root != null) return;
        _root = new GameObject("[兩個世界（自動生成）]");
        _root.transform.SetParent(transform, false);
        _root.transform.position = origin;
        _root.SetActive(false);

        // 背景：上面灰黑漸層、下面全白（左右各多鋪 40 公尺）
        Sprite grad = MakeGradientSprite(skyHorizon, skyTop);
        AddSprite("上面的世界", grad, new Vector3(-50f, 0f, 9f), new Vector2(170f, 16f), new Vector2(0f, 0f), -100, Color.white);
        AddSprite("下面的世界（白）", WhiteSprite(), new Vector3(-50f, -16f, 9f), new Vector2(170f, 16f), new Vector2(0f, 0f), -100, lowerWorld);

        // 地面與左右牆（碰撞用，不畫）
        AddBox("地面", -14f, 86f, -3f, 0f);
        AddBox("左牆", -10f, -8f, 0f, 12f);
        AddBox("右牆", 82f, 84f, 0f, 12f);

        BuildLayout();

        // 光球
        Sprite glow = LoadSprite("orb_glow", -1f, new Vector2(0.5f, 0.5f));   // 1 公尺寬，LateUpdate 再放大
        if (glow == null) glow = MakeGlowSprite();
        _orb = AddSprite("光球（光暈）", glow, new Vector3(orbX, orbY, 0.6f), Vector2.zero, new Vector2(0.5f, 0.5f), 10, new Color(1f, 0.97f, 0.88f, 0.9f)).transform;
        _orbCore = AddSprite("光球（核心）", glow, new Vector3(orbX, orbY, 0.59f), Vector2.zero, new Vector2(0.5f, 0.5f), 11, Color.white).transform;
        Debug.Log("🕊️【兩個世界】世界蓋好了（" + (Resources.Load<Texture2D>(ArtFolder + "statue_jar_woman") != null ? "用 Resources/DesertLimbo 的圖" : "沒有圖，用灰色方塊") + "）。");
    }

    /// <summary>版面（相對 origin；地面＝0，石台的數字是台面高度）。要改位置、換順序就改這裡。</summary>
    private void BuildLayout()
    {
        // 遠景：很淡的雕像與瓦罐剪影（沿著地平線，製造深度）
        float[] farX = { -12f, 6f, 24f, 41f, 58f, 76f };
        for (int i = 0; i < farX.Length; i++)
        {
            string n = (i % 3 == 0) ? "statue_jar_woman" : (i % 3 == 1) ? "jar_c" : "statue_broken";
            float h = (i % 3 == 0) ? 4.2f : (i % 3 == 1) ? 1.6f : 2.6f;
            Prop(n, farX[i], 0f, h, 8f, 0.42f, i % 2 == 1, -90);
        }

        // 第一段：起點、瓦罐、頂著瓦罐的女人
        Prop("statue_broken", -4f, 0f, 3.2f, 3f, 0.9f, false, -30);
        Prop("jar_a", 3.6f, 0f, 1.3f, 2f, 1f, false, -10);
        Prop("jar_b", 5.1f, 0f, 0.95f, 2f, 1f, false, -10);
        Prop("shards", 6.6f, 0f, 0.32f, 1.5f, 0.95f, false, -9);
        Prop("jar_fallen", 8.2f, 0f, 0.7f, 2f, 0.95f, false, -10);
        Block(9.9f, 12.1f, 0.75f);                                 // 石台（可以站）
        Prop("statue_jar_woman", 11f, 0.75f, 6.0f, 3f, 1f, false, -30);

        // 第一段台階（每階 0.75 公尺，跳得上去；高處 2.25 公尺）
        Prop("statue_curled", 13.6f, 0f, 1.35f, 2.5f, 1f, false, -20);   // 跪坐蜷縮的女人（台階前）
        Block(15f, 17.5f, 0.75f);
        Block(17.5f, 20f, 1.5f);
        Block(20f, 23f, 2.25f);
        Prop("statue_broken", 22.6f, 2.25f, 2.2f, 3f, 0.85f, true, -30);
        Block(23f, 25f, 1.5f);
        Block(25f, 27f, 0.75f);

        // 中段：瓦罐群、遠一點的頂瓦罐女人
        Prop("jar_c", 30.5f, 0f, 1.7f, 2f, 1f, false, -10);
        Prop("jar_a", 32.1f, 0f, 1.2f, 2f, 0.95f, true, -10);
        Prop("jar_b", 33.6f, 0f, 0.9f, 2f, 1f, false, -10);
        Prop("jar_fallen", 35.3f, 0f, 0.6f, 2f, 0.9f, true, -10);
        Prop("shards", 36.6f, 0f, 0.3f, 1.5f, 0.9f, false, -9);
        Prop("statue_jar_woman", 39f, 0f, 5.6f, 4f, 0.8f, true, -40);

        // 第二段台階（最高 3 公尺，影子最大），下來就是光球
        Block(43f, 45.5f, 0.75f);
        Block(45.5f, 48f, 1.5f);
        Block(48f, 51f, 2.25f);
        Block(51f, 55f, 3f);
        Prop("statue_curled", 53f, 3f, 1.1f, 2.5f, 0.85f, true, -20);
        Block(55f, 57f, 2.25f);
        Block(57f, 59f, 1.5f);
        Block(59f, 60.5f, 0.75f);

        // 很大的、坐著的女人（背景）、光球後面的碎雕像與瓦罐
        Prop("statue_seated", 64f, 0f, 13f, 6f, 0.55f, false, -60);
        Prop("statue_broken", 71f, 0f, 3f, 3f, 0.8f, true, -30);
        Prop("jar_c", 73.5f, 0f, 1.5f, 2f, 0.9f, false, -10);
        Prop("jar_b", 75f, 0f, 0.9f, 2f, 0.9f, true, -10);
    }

    // ═════════════ 小工具 ═════════════

    private void Prop(string art, float x, float baseY, float height, float z, float tint, bool flip, int order)
    {
        Texture2D t = Resources.Load<Texture2D>(ArtFolder + art);
        if (t == null)
        {
            AddSprite(art + "（缺圖）", WhiteSprite(), new Vector3(x - height * 0.2f, baseY, z), new Vector2(height * 0.4f, height), Vector2.zero, order, new Color(0.55f * tint, 0.55f * tint, 0.57f * tint, 1f));
            return;
        }
        Sprite s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0f), t.height / Mathf.Max(0.05f, height));
        _owned.Add(s);
        SpriteRenderer sr = AddSprite(art, s, new Vector3(x, baseY, z), Vector2.zero, Vector2.zero, order, new Color(tint, tint, tint, 1f));
        sr.flipX = flip;
    }

    private void Block(float x0, float x1, float top)
    {
        AddBox("石台", x0, x1, top - 4f, top);   // 往下延伸到地面以下
        Texture2D t = Resources.Load<Texture2D>(ArtFolder + "block");
        if (t != null)
        {
            Sprite sliced = Sprite.Create(t, new Rect(0, 0, t.width, t.height), Vector2.zero, t.width, 0, SpriteMeshType.FullRect, new Vector4(20f, 20f, 20f, 20f));
            _owned.Add(sliced);
            SpriteRenderer sr = AddSprite("石台", sliced, new Vector3(x0, 0f, 1.2f), Vector2.zero, Vector2.zero, -15, blockTint);
            sr.drawMode = SpriteDrawMode.Sliced;
            sr.size = new Vector2(x1 - x0, top);
        }
        else
        {
            AddSprite("石台", WhiteSprite(), new Vector3(x0, 0f, 1.2f), new Vector2(x1 - x0, top), Vector2.zero, -15, new Color(0.4f, 0.4f, 0.42f, 1f));
        }
    }

    private void AddBox(string name, float x0, float x1, float y0, float y1)
    {
        GameObject g = new GameObject(name);
        g.transform.SetParent(_root.transform, false);
        g.layer = 0;   // Default：一定跟她相撞
        g.transform.localPosition = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, 0f);
        BoxCollider bc = g.AddComponent<BoxCollider>();
        bc.size = new Vector3(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0), 6f);
    }

    /// <summary>size＝(0,0) 用圖本身的大小；否則把 1×1 的圖拉成 size。</summary>
    private SpriteRenderer AddSprite(string name, Sprite s, Vector3 localPos, Vector2 size, Vector2 pivotUnused, int order, Color tint)
    {
        GameObject g = new GameObject(name);
        g.transform.SetParent(_root.transform, false);
        g.layer = LimboLayer;
        g.transform.localPosition = localPos;
        SpriteRenderer sr = g.AddComponent<SpriteRenderer>();
        sr.sprite = s;
        sr.sortingOrder = order;
        sr.color = tint;
        if (size.x > 0f && size.y > 0f && s != null)
        {
            Vector2 native = s.bounds.size;
            g.transform.localScale = new Vector3(size.x / Mathf.Max(0.0001f, native.x), size.y / Mathf.Max(0.0001f, native.y), 1f);
        }
        return sr;
    }

    /// <summary>ppu＜0：圖寬＝1 公尺。</summary>
    private Sprite LoadSprite(string art, float ppu, Vector2 pivot)
    {
        Texture2D t = Resources.Load<Texture2D>(ArtFolder + art);
        if (t == null) return null;
        Sprite s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), pivot, ppu < 0f ? t.width : (ppu > 0f ? ppu : 100f));
        _owned.Add(s);
        return s;
    }

    private Sprite _white;
    private Sprite WhiteSprite()
    {
        if (_white != null) return _white;
        Texture2D t = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        Color32[] px = new Color32[16];
        for (int i = 0; i < 16; i++) px[i] = new Color32(255, 255, 255, 255);
        t.SetPixels32(px);
        t.wrapMode = TextureWrapMode.Clamp;
        t.Apply();
        _owned.Add(t);
        _white = Sprite.Create(t, new Rect(0, 0, 4, 4), Vector2.zero, 4f);   // 1×1 公尺，左下為原點
        _owned.Add(_white);
        return _white;
    }

    private Sprite MakeGradientSprite(Color bottom, Color top)
    {
        const int H = 128;
        Texture2D t = new Texture2D(2, H, TextureFormat.RGBA32, false);
        Color32[] px = new Color32[2 * H];
        for (int y = 0; y < H; y++)
        {
            float k = y / (H - 1f);
            Color c = Color.Lerp(bottom, top, Mathf.SmoothStep(0f, 1f, k));
            px[y * 2] = px[y * 2 + 1] = c;
        }
        t.SetPixels32(px);
        t.wrapMode = TextureWrapMode.Clamp;
        t.filterMode = FilterMode.Bilinear;
        t.Apply();
        _owned.Add(t);
        Sprite s = Sprite.Create(t, new Rect(0, 0, 2, H), Vector2.zero, 2f);   // 1×(H/2) 公尺
        _owned.Add(s);
        return s;
    }

    private Sprite MakeGlowSprite()
    {
        const int S = 64;
        Texture2D t = new Texture2D(S, S, TextureFormat.RGBA32, false);
        Color32[] px = new Color32[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(S * 0.5f, S * 0.5f)) / (S * 0.5f);
                float a = Mathf.Pow(Mathf.Clamp01(1f - r), 2f);
                px[y * S + x] = new Color32(255, 248, 225, (byte)Mathf.RoundToInt(255f * a));
            }
        t.SetPixels32(px);
        t.Apply();
        _owned.Add(t);
        Sprite s = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), S);
        _owned.Add(s);
        return s;
    }
}
