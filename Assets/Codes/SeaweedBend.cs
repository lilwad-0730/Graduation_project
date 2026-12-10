using UnityEngine;

/// <summary>
/// 海草葉身彎曲擺動：把 SpriteRenderer 的圖改用細分網格畫出，逐頂點往左右彎，
/// 根部固定、越往上擺幅越大，且越往上相位越晚 (像水波沿葉身往上傳)，形成 S 型擺動。
/// 掛在有 SpriteRenderer 的海草物件上即可；原本的 SpriteRenderer 保留 (只是不顯示)，拿掉此元件就恢復原狀。
/// 圖片需為「直立」的海草 (根在下、葉尖在上)，物件本身的旋轉/縮放照常生效。
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(SpriteRenderer))]
public class SeaweedBend : MonoBehaviour
{
    [Header("編輯與控制")]
    [Tooltip("勾選即可暫停擺動 (方便編輯其他物件)")]
    public bool pauseSway = false;
    [Tooltip("在編輯模式 (未按 Play) 也預覽擺動")]
    public bool previewInEditor = true;

    [Header("擺動")]
    [Tooltip("葉尖最大左右擺幅 (世界單位)")]
    public float tipAmplitude = 0.35f;
    [Tooltip("擺動一次來回的秒數")]
    public float cycleDuration = 5f;
    [Tooltip("擺幅沿葉身的分佈曲線指數：越大越集中在上半段 (根部更穩)")]
    [Range(1f, 4f)]
    public float bendCurve = 1.8f;
    [Tooltip("從根到葉尖的相位延遲 (弧度)：越大 S 型越明顯")]
    [Range(0f, 6.28f)]
    public float waveLag = 2.2f;
    [Tooltip("疊加的小波紋擺幅比例 (讓葉尖多一點抖動，0 = 關閉)")]
    [Range(0f, 1f)]
    public float rippleAmount = 0.25f;
    [Tooltip("小波紋相對主擺動的頻率倍數")]
    public float rippleFrequency = 2.3f;
    [Tooltip("隨機相位 (避免多株同步)。為 0 時依位置自動產生")]
    public float phaseOffset = 0f;

    [Header("網格")]
    [Tooltip("畫海草用的材質 (Custom/SeaweedBendUnlit)。留空時自動用該 shader 建立")]
    public Material bendMaterial;
    [Tooltip("沿葉身方向的切分段數 (越多彎曲越平滑)")]
    [Range(4, 64)]
    public int rows = 24;
    [Tooltip("橫向的切分段數")]
    [Range(1, 16)]
    public int columns = 4;

    [Header("★1211 玩家游過時被推開")]
    [Tooltip("打開＝玩家游過海草時，葉身會被推開、跟著拖一下再彈回來（只在遊玩時有效）")]
    public bool reactToPlayer = true;
    [Tooltip("玩家靠近到這個水平距離（世界單位）內，海草開始被推開")]
    public float pushRadius = 2.2f;   // ★1211b 原本 1.4，反應太小
    [Tooltip("玩家貼在旁邊時，葉尖被推開的最大距離（世界單位）")]
    public float pushStrength = 1.3f;   // ★1211b 原本 0.55
    [Tooltip("玩家橫向游動時額外的拖曳：每 1 單位/秒的速度多推多少（游過去會把葉子一起帶著走）")]
    public float dragFromPlayerVelocity = 0.3f;   // ★1211b 原本 0.12
    [Tooltip("彈簧硬度：越大回彈越快")]
    public float springStiffness = 14f;   // ★1211b 原本 18：回彈慢一點，被推開的樣子看得到
    [Tooltip("彈簧阻尼：越小玩家走後晃得越久")]
    public float springDamping = 2.6f;   // ★1211b 原本 3.5：走後多晃幾下
    [Tooltip("葉尖被推開的距離上限（世界單位）")]
    public float maxPush = 2.2f;   // ★1211b 原本 1
    [Tooltip("★1211b 葉尖被推開的距離，最多是葉子長度的幾倍（矮的海草推太遠會變形）")]
    [Range(0.2f, 1.2f)] public float maxPushOfLength = 0.75f;

    private const string MeshChildName = "__SeaweedBendMesh";

    private SpriteRenderer _sr;
    private Transform _meshTf;
    private MeshRenderer _mr;
    private Mesh _mesh;
    private Vector3[] _baseVerts;
    private Vector3[] _verts;
    private float[] _heightT;
    private float _rootY, _tipY, _minX, _maxX;
    private Sprite _builtFor;
    private int _builtRows, _builtCols;
    private MaterialPropertyBlock _mpb;
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static Material _fallbackMaterial;

    // ★1211 玩家互動：所有海草共用同一份玩家資料，每個畫面只算一次
    private float _push, _pushVel;                  // 葉尖被推開的世界 X 位移與速度
    private static Transform s_player;
    private static Collider s_playerCol;
    private static Collider2D s_playerCol2D;
    private static Rigidbody s_playerRb;
    private static float s_nextFindTime;
    private static int s_sampleFrame = -1;
    private static Vector3 s_playerPoint;
    private static bool s_hasPlayer;
    private static float s_playerVelX;
    private static Vector3 s_lastPoint;
    private static bool s_hasLastPoint;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_player = null; s_playerCol = null; s_playerCol2D = null; s_playerRb = null;
        s_nextFindTime = 0f; s_sampleFrame = -1; s_hasPlayer = false; s_playerVelX = 0f; s_hasLastPoint = false;
    }

    private void OnEnable()
    {
        _sr = GetComponent<SpriteRenderer>();
        if (phaseOffset == 0f)
            phaseOffset = Mathf.Repeat(transform.position.x * 12.3f + transform.position.y * 7.7f, Mathf.PI * 2f);

        Build();

#if UNITY_EDITOR
        UnityEditor.EditorApplication.update -= EditorTick;
        UnityEditor.EditorApplication.update += EditorTick;
#endif
    }

    private void OnDisable()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.update -= EditorTick;
#endif
        Teardown();
    }

    private void Teardown()
    {
        if (_sr != null) _sr.forceRenderingOff = false;
        if (_meshTf != null) DestroySafe(_meshTf.gameObject);
        if (_mesh != null) DestroySafe(_mesh);
        _meshTf = null;
        _mr = null;
        _mesh = null;
        _builtFor = null;
    }

    private static void DestroySafe(Object o)
    {
        if (Application.isPlaying) Destroy(o);
        else DestroyImmediate(o);
    }

    private void Build()
    {
        Teardown();
        if (_sr == null || _sr.sprite == null) return;

        // 清掉可能殘留的舊網格物件 (例如編譯重載時)
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform c = transform.GetChild(i);
            if (c.name == MeshChildName) DestroySafe(c.gameObject);
        }

        Sprite sprite = _sr.sprite;
        Vector2[] sv = sprite.vertices;
        _minX = float.MaxValue; _maxX = float.MinValue; _rootY = float.MaxValue; _tipY = float.MinValue;
        foreach (Vector2 v in sv)
        {
            _minX = Mathf.Min(_minX, v.x); _maxX = Mathf.Max(_maxX, v.x);
            _rootY = Mathf.Min(_rootY, v.y); _tipY = Mathf.Max(_tipY, v.y);
        }

        int cols = Mathf.Max(1, columns);
        int rws = Mathf.Max(2, rows);
        int vx = cols + 1, vy = rws + 1;
        _baseVerts = new Vector3[vx * vy];
        _verts = new Vector3[vx * vy];
        _heightT = new float[vx * vy];
        Vector2[] uvs = new Vector2[vx * vy];
        Color[] colors = new Color[vx * vy];
        int[] tris = new int[cols * rws * 6];

        Texture2D tex = sprite.texture;
        // 精靈本地座標 → 貼圖 UV：直接用 Sprite 自己的頂點/UV 對應 (貼圖被匯入設定縮小時也正確)
        Vector2[] suv = sprite.uv;
        float uMin = float.MaxValue, uMax = float.MinValue, vMin = float.MaxValue, vMax = float.MinValue;
        foreach (Vector2 u in suv)
        {
            uMin = Mathf.Min(uMin, u.x); uMax = Mathf.Max(uMax, u.x);
            vMin = Mathf.Min(vMin, u.y); vMax = Mathf.Max(vMax, u.y);
        }
        Vector2 ToUV(float x, float y)
        {
            return new Vector2(
                Mathf.Lerp(uMin, uMax, Mathf.InverseLerp(_minX, _maxX, x)),
                Mathf.Lerp(vMin, vMax, Mathf.InverseLerp(_rootY, _tipY, y)));
        }

        for (int j = 0; j < vy; j++)
        {
            float t = j / (float)rws;
            float y = Mathf.Lerp(_rootY, _tipY, t);
            for (int i = 0; i < vx; i++)
            {
                float x = Mathf.Lerp(_minX, _maxX, i / (float)cols);
                int k = j * vx + i;
                _baseVerts[k] = new Vector3(x, y, 0f);
                _heightT[k] = t;
                uvs[k] = ToUV(x, y);
                colors[k] = Color.white;
            }
        }

        int ti = 0;
        for (int j = 0; j < rws; j++)
        {
            for (int i = 0; i < cols; i++)
            {
                int a = j * vx + i, b = a + 1, c = a + vx, d = c + 1;
                tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
            }
        }

        _mesh = new Mesh { name = "SeaweedBend" };
        _mesh.hideFlags = HideFlags.HideAndDontSave;
        _mesh.MarkDynamic();
        _mesh.vertices = _baseVerts;
        _mesh.uv = uvs;
        _mesh.colors = colors;
        _mesh.triangles = tris;

        GameObject go = new GameObject(MeshChildName);
        go.hideFlags = HideFlags.HideAndDontSave;
        _meshTf = go.transform;
        _meshTf.SetParent(transform, false);
        go.layer = gameObject.layer;
        go.AddComponent<MeshFilter>().sharedMesh = _mesh;
        _mr = go.AddComponent<MeshRenderer>();
        _mr.sharedMaterial = GetMaterial();
        _mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _mr.receiveShadows = false;

        if (_mpb == null) _mpb = new MaterialPropertyBlock();
        _mpb.Clear();
        _mpb.SetTexture(MainTexId, tex);
        _mr.SetPropertyBlock(_mpb);

        _push = 0f;
        _pushVel = 0f;
        _builtFor = sprite;
        _builtRows = rows;
        _builtCols = columns;
        _sr.forceRenderingOff = true;

        SyncRenderer();
        Deform(CurrentTime());
    }

    private void SyncRenderer()
    {
        if (_mr == null) return;
        _mr.sortingLayerID = _sr.sortingLayerID;
        _mr.sortingOrder = _sr.sortingOrder;
        Material mat = GetMaterial();
        if (_mr.sharedMaterial != mat) _mr.sharedMaterial = mat;
        _meshTf.localScale = new Vector3(_sr.flipX ? -1f : 1f, _sr.flipY ? -1f : 1f, 1f);

        Color col = _sr.color;
        Color[] colors = _mesh.colors;
        if (colors.Length > 0 && colors[0] != col)
        {
            for (int i = 0; i < colors.Length; i++) colors[i] = col;
            _mesh.colors = colors;
        }
    }

    // URP 的 Sprite shader 需要 SpriteRenderer 才畫得出來，網格改用專用的簡單 unlit 透明 shader
    private Material GetMaterial()
    {
        if (bendMaterial != null) return bendMaterial;
        if (_fallbackMaterial == null)
        {
            Shader sh = Shader.Find("Custom/SeaweedBendUnlit");
            if (sh != null) _fallbackMaterial = new Material(sh) { name = "SeaweedBend (auto)", hideFlags = HideFlags.HideAndDontSave };
        }
        return _fallbackMaterial;
    }

    private float CurrentTime()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) return (float)UnityEditor.EditorApplication.timeSinceStartup;
#endif
        return Time.time;
    }

    private void Update()
    {
        if (_sr == null) return;
        if (_sr.sprite != _builtFor || rows != _builtRows || columns != _builtCols || _meshTf == null)
        {
            Build();
            if (_meshTf == null) return;
        }

        SyncRenderer();

        if (pauseSway) return;
        if (!Application.isPlaying && !previewInEditor) return;
        UpdatePush();
        Deform(CurrentTime());
    }

    // ★1211 取得玩家位置與橫向速度（每個畫面只算一次，由最先執行的那株海草算）
    private static void SamplePlayer()
    {
        if (s_sampleFrame == Time.frameCount) return;
        s_sampleFrame = Time.frameCount;

        if (s_player == null && Time.unscaledTime >= s_nextFindTime)
        {
            s_nextFindTime = Time.unscaledTime + 1f;   // 找不到時最多每秒找一次
            GameObject go = GameObject.FindWithTag("Player");
            if (go != null)
            {
                s_player = go.transform;
                s_playerCol = go.GetComponent<Collider>();
                if (s_playerCol == null) s_playerCol = go.GetComponentInChildren<Collider>();
                if (s_playerCol == null) s_playerCol2D = go.GetComponentInChildren<Collider2D>();
                s_playerRb = go.GetComponent<Rigidbody>();
                s_hasLastPoint = false;
            }
        }
        if (s_player == null)
        {
            s_hasPlayer = false;
            s_hasLastPoint = false;
            s_playerVelX = 0f;
            return;
        }

        Vector3 pt = s_player.position + Vector3.up;   // 沒有碰撞體時的備案
        if (s_playerCol != null) pt = s_playerCol.bounds.center;
        else if (s_playerCol2D != null) pt = s_playerCol2D.bounds.center;
        s_playerPoint = pt;
        s_hasPlayer = true;

        float dt = Time.deltaTime;
        float vx = 0f;
        if (s_playerRb != null && !s_playerRb.isKinematic)
            vx = s_playerRb.linearVelocity.x;
        else if (s_hasLastPoint && dt > 1e-5f && Mathf.Abs(pt.x - s_lastPoint.x) < 3f)   // 一格位移太大＝傳送，不算速度
            vx = (pt.x - s_lastPoint.x) / dt;
        s_lastPoint = pt;
        s_hasLastPoint = true;
        // 位置差分會抖，稍微平滑一下
        s_playerVelX = Mathf.Lerp(s_playerVelX, Mathf.Clamp(vx, -15f, 15f), 1f - Mathf.Exp(-15f * Mathf.Max(dt, 0.0001f)));
    }

    // ★1211 玩家靠近就把葉身往外推，用彈簧追目標，玩家走後會晃一下再回正
    private void UpdatePush()
    {
        if (!Application.isPlaying) { _push = 0f; _pushVel = 0f; return; }
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (dt <= 1e-5f) return;   // 暫停 (timeScale 0) 時不動

        float target = 0f;
        if (reactToPlayer && _meshTf != null)
        {
            SamplePlayer();
            if (s_hasPlayer)
            {
                float midX = (_minX + _maxX) * 0.5f;
                Vector3 root = _meshTf.TransformPoint(new Vector3(midX, _rootY, 0f));
                Vector3 tip = _meshTf.TransformPoint(new Vector3(midX, _tipY, 0f));
                float radius = Mathf.Max(0.01f, pushRadius);

                float dx = s_playerPoint.x - (root.x + tip.x) * 0.5f;
                float h = 1f - Smooth01(Mathf.Abs(dx) / radius);
                if (h > 0f)
                {
                    // 玩家在高度範圍內才推（上下各留一點、邊緣漸變）
                    float lo = Mathf.Min(root.y, tip.y) - 0.5f, hi = Mathf.Max(root.y, tip.y) + 0.8f;
                    float gate = Smooth01((s_playerPoint.y - lo) / 0.6f) * Smooth01((hi - s_playerPoint.y) / 0.6f);
                    float influence = h * gate;
                    // -sign(dx)：玩家在右邊就往左推。正中間附近用平滑的正負號，避免方向瞬間翻轉
                    float dir = -Mathf.Clamp(dx / (radius * 0.25f), -1f, 1f);
                    target = dir * pushStrength * influence + s_playerVelX * dragFromPlayerVelocity * influence;
                    float lenCap = Mathf.Max(0.05f, Vector3.Distance(root, tip) * maxPushOfLength);   // ★1211b 依葉長限制
                    float cap = Mathf.Min(maxPush, lenCap);
                    target = Mathf.Clamp(target, -cap, cap);
                }
            }
        }

        _pushVel += ((target - _push) * springStiffness - _pushVel * springDamping) * dt;
        _push += _pushVel * dt;
        _push = Mathf.Clamp(_push, -maxPush * 1.5f, maxPush * 1.5f);
        if (target == 0f && Mathf.Abs(_push) < 1e-4f && Mathf.Abs(_pushVel) < 1e-3f) { _push = 0f; _pushVel = 0f; }
    }

    private static float Smooth01(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    private void Deform(float time)
    {
        if (_mesh == null) return;

        // 擺幅以世界單位設定，換算成本地 X (物件常有很扁的非等比縮放)
        float sx = Mathf.Abs(transform.lossyScale.x);
        float sy = Mathf.Abs(transform.lossyScale.y);
        float localAmp = sx > 1e-5f ? tipAmplitude / sx : 0f;
        float worldLen = (_tipY - _rootY) * sy;
        float omega = Mathf.PI * 2f / Mathf.Max(0.05f, cycleDuration);
        float phase = time * omega + phaseOffset;

        // ★1211 被玩家推開的量：世界 X 換成網格本地 X（含左右翻轉、縮放、旋轉），一個畫面只換算一次
        float pushLocal = 0f;
        if (_push != 0f && _meshTf != null)
            pushLocal = _meshTf.InverseTransformVector(new Vector3(_push, 0f, 0f)).x;

        for (int k = 0; k < _baseVerts.Length; k++)
        {
            float t = _heightT[k];
            float w = Mathf.Pow(t, bendCurve);
            float p = phase - t * waveLag;
            float s = Mathf.Sin(p) + rippleAmount * Mathf.Sin(p * rippleFrequency + 1.3f) * t;
            Vector3 v = _baseVerts[k];
            float dx = localAmp * w * s;
            if (pushLocal != 0f) dx += pushLocal * Mathf.Pow(t, 1.05f);   // ★1211b 原本 1.25：中段也跟著彎，看起來推得更明顯   // ★1211 越靠葉尖被推得越多
            v.x += dx;
            // 彎出去時該段稍微下沉 (近似保持葉長)，避免看起來被拉長
            float worldDx = dx * sx;
            float segLen = worldLen * t;
            if (segLen > 1e-4f && sy > 1e-5f) v.y -= worldDx * worldDx / (2f * segLen) / sy;
            _verts[k] = v;
        }

        _mesh.vertices = _verts;
        Bounds b = new Bounds();
        b.SetMinMax(new Vector3(_minX - localAmp * 1.5f - Mathf.Abs(pushLocal), _rootY, -0.01f), new Vector3(_maxX + localAmp * 1.5f + Mathf.Abs(pushLocal), _tipY, 0.01f));
        _mesh.bounds = b;
    }

#if UNITY_EDITOR
    private void EditorTick()
    {
        if (Application.isPlaying || pauseSway || !previewInEditor) return;
        UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
        UnityEditor.SceneView.RepaintAll();
    }
#endif
}
