using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// ★1115 棉花堡的石頭（Pushable）改成「要按住 Shift 才推得動、拉得動」。
///
///  規則（跟 PlayerMovement 的抓取機制一致，沒有第二套）：
///   ・沒按 Shift：石頭水平方向鎖死（Freeze Position X），玩家頂著它走＝撞牆，不會有推動動畫、石頭也不會動。重力照樣作用（掉下去、站上去都正常）。
///   ・按住 Shift：PlayerMovement 本來的抓取（TryGrabObject）會把石頭變 kinematic 掛在玩家身上一起走，這時候我不插手。
///   ・放開 Shift：石頭回到非 kinematic，這支腳本馬上又把水平鎖回去，所以放手後不會多滑一段。
///  PlayerMovement 用 IsShiftOnly() 判斷「這顆要 Shift 才能推」：沒抓著時，它不算「前方可推物」
///  （不播推動動畫、不被當成可穿過的東西），避免「動畫在推、石頭不動」的矛盾。
///
///  範圍：只有棉花堡（場景名含 CottonCastle）。廢墟的巨石（RollingRockVisual）是另一套推法，不受影響。
///  其他場景要用：手動把這個元件掛到石頭上即可。
///  純程式自動掛上，不用改場景檔。
/// </summary>
[DisallowMultipleComponent]
public class ShiftPushRock : MonoBehaviour
{
    [Tooltip("取消勾選＝這顆石頭回到不用 Shift 也能推")]
    public bool requireShift = true;
    [Tooltip("頂著石頭走超過這麼多秒、卻沒按 Shift，就跳出提示")]
    public float hintAfterSeconds = 0.6f;

    private Rigidbody _rb;
    private float _bumpTime;
    private float _restTime;
    private bool _weFroze;   // 這顆是被我固定住的（不是本來就 kinematic）

    /// <summary>目前這顆石頭需要按住 Shift 才能推嗎？</summary>
    public bool NeedsShift => enabled && requireShift;

    /// <summary>給 PlayerMovement 用：這個物件（或它的父層）是不是「要 Shift 才能推」的石頭。</summary>
    public static bool IsShiftOnly(GameObject go, Collider col)
    {
        ShiftPushRock r = null;
        if (col != null && col.attachedRigidbody != null) r = col.attachedRigidbody.GetComponent<ShiftPushRock>();
        if (r == null && go != null) r = go.GetComponentInParent<ShiftPushRock>();
        if (r == null && col != null) r = col.GetComponentInParent<ShiftPushRock>();
        return r != null && r.NeedsShift;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        AttachAll(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoaded(Scene s, LoadSceneMode m) { AttachAll(s); }

    private static void AttachAll(Scene s)
    {
        if (s.name.IndexOf("CottonCastle", System.StringComparison.OrdinalIgnoreCase) < 0) return;

        // 已經是 Pushable 的石頭
        foreach (GameObject go in GameObject.FindGameObjectsWithTag("Pushable"))
            Attach(go);
        // 之後才會被解鎖變成 Pushable 的石頭（光球解鎖型）
        foreach (UnlockableMovableObject u in FindObjectsByType<UnlockableMovableObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Attach(u.gameObject);
    }

    private static void Attach(GameObject go)
    {
        if (go == null || go.GetComponent<ShiftPushRock>() != null) return;
        if (go.GetComponent<RollingRockVisual>() != null) return;   // 廢墟那套巨石不碰
        go.AddComponent<ShiftPushRock>();
    }

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        if (_rb == null) _rb = GetComponentInParent<Rigidbody>();
    }

    private void FixedUpdate()
    {
        if (_rb == null || !requireShift) return;

        bool grabbed = IsGrabbed();
        if (grabbed != _wasGrabbed)
        {
            _wasGrabbed = grabbed;
            if (grabbed) OnGrabStart(); else OnGrabEnd();
        }
        if (grabbed) { GuardWhileGrabbed(); return; }   // 被玩家抓著（掛在玩家身上、kinematic）：只做「別穿牆」的保護

        // ★ 不能用 Freeze Position X：實測（玩家 6 公尺/秒撞上去）鎖 X 的石頭，玩家會直接穿過去（石頭很薄、玩家碰撞框很深，物理引擎改往 Z 方向分開）。
        //   改成：石頭站穩在地上就設成 kinematic（固定不動的實心障礙，玩家撞上去是牆）；按 Shift 抓取時 PlayerMovement 本來就會設 kinematic 掛到玩家身上。
        //   放手後這裡下一個物理步又把它固定住，所以不會多滑一段。還在空中／掉落中就維持一般剛體讓它落下，橫向速度歸零。
        if (_rb.isKinematic) return;
        // 「站穩」＝速度幾乎是 0 維持一小段時間（空中的石頭有重力，速度一定不是 0；原本用往下射線判斷，石頭壓在斜面／別條 Z 上時射不到，會誤判成沒站穩）
        _restTime = _rb.linearVelocity.sqrMagnitude < 0.0004f ? _restTime + Time.fixedDeltaTime : 0f;
        if (_restTime >= 0.15f)
        {
            _restTime = 0f;
            _rb.linearVelocity = Vector3.zero;
            _rb.isKinematic = true;
            _weFroze = true;
        }
        else if (Mathf.Abs(_rb.linearVelocity.x) > 0.001f)
        {
            _rb.linearVelocity = new Vector3(0f, _rb.linearVelocity.y, _rb.linearVelocity.z);
        }
    }

    // ───────── 抓著拖動時的順暢處理 ─────────
    // 抓著的石頭是掛在玩家身上（成了玩家碰撞的一部分），拖動時石頭底面貼著地面磨：
    //  ・石頭預設有摩擦力 → 拖起來一頓一頓；
    //  ・地面是好幾塊碰撞框拼的，石頭底邊會卡在接縫上（鬼碰撞）→ 突然卡住。
    // 做法：抓起來的當下換成零摩擦材質、整顆抬高一點點；放手時往下貼回地面、換回原本的材質並固定住。
    [Tooltip("抓著拖動時石頭抬高多少公尺（避免底邊卡在地面接縫）")]
    public float carryLift = 0.04f;
    private bool _wasGrabbed;
    private PhysicsMaterial _origMat;
    private Collider _matCol;
    private static PhysicsMaterial _slick;

    // ★1116 抓著石頭「往石頭那邊推」推不動、「往後拉」卻正常的原因（實測確認）：
    //   抓住的石頭是 kinematic 又保有自己的剛體，玩家身體往前推就是頂著一顆硬物，被它自己擋死（速度有、位置不動）。
    //   做法：抓著的期間，玩家與這顆石頭互相不碰撞；石頭被牆／別的石頭擋住時，改由這裡把玩家的水平速度歸零（掃一小段，擋住就停），
    //   所以仍然推不穿牆。放手時還原碰撞。
    private Rigidbody _playerRb;
    private Collider[] _ignoredPlayerCols;
    private Collider[] _rockCols;

    private void SetIgnorePlayer(bool ignore)
    {
        if (_rockCols == null) return;
        if (!ignore)
        {
            if (_ignoredPlayerCols != null)
                foreach (Collider pc in _ignoredPlayerCols)
                    foreach (Collider rc in _rockCols)
                        if (pc != null && rc != null) Physics.IgnoreCollision(pc, rc, false);
            _ignoredPlayerCols = null; _playerRb = null; _rockCols = null;
            return;
        }
        PlayerMovement pm = transform.parent != null ? transform.parent.GetComponentInParent<PlayerMovement>() : null;
        if (pm == null) return;
        _playerRb = pm.GetComponent<Rigidbody>();
        _ignoredPlayerCols = pm.GetComponentsInChildren<Collider>();
        foreach (Collider pc in _ignoredPlayerCols)
            foreach (Collider rc in _rockCols)
                if (pc != null && rc != null && !pc.transform.IsChildOf(transform)) Physics.IgnoreCollision(pc, rc, true);
    }

    // 棉花城的台階是單向平台（玩家可從下方穿過），拖石頭時不該被台階的側面擋住
    private static bool IsOneWay(Collider c) => c != null && c.GetComponentInParent<OneWayPlatform3D>() != null;

    private void GuardWhileGrabbed()
    {
        if (_playerRb == null || _rockCols == null || _rockCols.Length == 0) return;
        float vx = _playerRb.linearVelocity.x;
        if (Mathf.Abs(vx) < 0.01f) return;
        Collider rc = _rockCols[0];
        if (rc == null) return;
        Bounds b = rc.bounds;

        // ★ 沿著地形走：推到小山坡時，石頭底邊跟著前方地面升降（不然底邊會陷進坡面、卡死）。
        //   在石頭「下一步」的底邊取 5 個點往下量地面，取最高的那個，把石頭底邊放在它上面一點點；每步最多升 0.12 公尺。
        float stepX = vx * Time.fixedDeltaTime;
        float groundTop = float.MinValue;
        for (int i = 0; i < 5; i++)
        {
            float sx = b.min.x + 0.05f + (b.size.x - 0.1f) * (i / 4f) + stepX * 1.5f;
            foreach (RaycastHit gh in Physics.RaycastAll(new Vector3(sx, b.min.y + 0.8f, b.center.z), Vector3.down, 2.0f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (gh.collider == null || gh.collider.isTrigger) continue;
                if (gh.collider.transform.IsChildOf(transform)) continue;
                if (gh.collider.GetComponentInParent<PlayerMovement>() != null) continue;
                if (gh.normal.y < 0.5f) continue;   // 陡壁不算地面（由下面的擋牆處理）
                if (IsOneWay(gh.collider) && gh.point.y > b.min.y + 0.15f) continue;   // 單向台階：高過石頭底邊就不當地面，石頭不會從下方或側面爬上去
                if (gh.point.y > groundTop) groundTop = gh.point.y;
            }
        }
        if (groundTop > float.MinValue)
        {
            float want = groundTop + carryLift;
            float dy = want - b.min.y;
            if (dy > 0.12f) dy = 0.12f;          // 往上：慢慢爬
            else if (dy < -0.12f) dy = -0.12f;   // 往下：慢慢貼回
            if (Mathf.Abs(dy) > 0.002f)
            {
                transform.position += Vector3.up * dy;
                Physics.SyncTransforms();
                b = rc.bounds;
            }
        }
        Vector3 half = new Vector3(b.extents.x * 0.98f, b.extents.y * 0.93f, b.extents.z * 0.98f);
        float dist = Mathf.Abs(vx) * Time.fixedDeltaTime + 0.03f;
        // 用「往前一小步之後會不會重疊」判斷（掃描式 BoxCast 抓不到「已經微微陷進去」的情況，實測 25 度坡會被一路推進去）
        Vector3 next = b.center + (vx > 0f ? Vector3.right : Vector3.left) * dist;
        foreach (Collider o in Physics.OverlapBox(next, half, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
        {
            if (o == null || o.isTrigger) continue;
            if (o.transform.IsChildOf(transform)) continue;
            if (o.GetComponentInParent<PlayerMovement>() != null) continue;
            if (IsOneWay(o)) continue;
            _playerRb.linearVelocity = new Vector3(0f, _playerRb.linearVelocity.y, _playerRb.linearVelocity.z);
            return;
        }
    }

    private void OnGrabStart()
    {
        _rockCols = GetComponentsInChildren<Collider>();
        SetIgnorePlayer(true);
        if (_slick == null)
        {
            _slick = new PhysicsMaterial("ShiftRockSlick")
            {
                dynamicFriction = 0f, staticFriction = 0f, bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum
            };
        }
        _matCol = GetComponent<Collider>();
        if (_matCol == null) _matCol = GetComponentInChildren<Collider>();
        if (_matCol != null) { _origMat = _matCol.sharedMaterial; _matCol.sharedMaterial = _slick; }
        transform.position += Vector3.up * carryLift;
    }

    private void OnGrabEnd()
    {
        SetIgnorePlayer(false);
        if (_matCol != null) _matCol.sharedMaterial = _origMat;
        _matCol = null;
        _restTime = 0f;
        // 往下貼回地面：腳下 0.6 公尺內有實體就貼上去並固定；沒有（被拉到邊緣外）就讓它當一般剛體掉下去
        Collider col = GetComponent<Collider>();
        if (col == null) col = GetComponentInChildren<Collider>();
        if (col == null) return;
        Bounds b = col.bounds;
        Vector3 half = new Vector3(b.extents.x * 0.9f, 0.02f, Mathf.Max(0.05f, b.extents.z * 0.9f));
        float best = float.MaxValue;
        foreach (RaycastHit h in Physics.BoxCastAll(new Vector3(b.center.x, b.min.y + 0.05f, b.center.z), half, Vector3.down, Quaternion.identity, 0.6f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider == null || h.collider.transform.IsChildOf(transform)) continue;
            if (h.collider.GetComponentInParent<PlayerMovement>() != null) continue;
            if (IsOneWay(h.collider) && h.distance <= 0f) continue;   // 放開時已經重疊的單向台階略過，讓它落到下面真正的地面
            if (h.distance < best) best = h.distance;
        }
        if (best < float.MaxValue)
        {
            transform.position += Vector3.down * Mathf.Max(0f, best - 0.04f);
            Physics.SyncTransforms();
            _rb.linearVelocity = Vector3.zero;
            _rb.isKinematic = true;
            _weFroze = true;
        }
    }

    private bool IsGrabbed()
    {
        Transform p = transform.parent;
        return p != null && p.GetComponentInParent<PlayerMovement>() != null;
    }

    // ───────── 斜坡視覺傾斜（只動畫面，不動物理）─────────
    // 石頭的剛體鎖了旋轉、抓著時又是 kinematic，物理上絕對不能轉（碰撞框一轉，推牆／卡縫的判斷全部會變）。
    // 所以只轉「貼圖」：把圖搬到子物件（跟 RollingRockVisual 同一套做法），子物件用世界座標轉角度、位置微調，
    // 根物件的 transform / Collider / Rigidbody 完全不碰。石頭本身世界縮放是等比的，轉世界角度不會歪斜。
    [Header("斜坡視覺傾斜（只轉貼圖，物理不變）")]
    [Tooltip("勾選＝石頭被拖到斜坡上時，貼圖跟著坡面傾斜（只對名稱開頭是 square_rock 的石頭有效）")]
    public bool tiltVisualOnSlope = true;
    [Tooltip("貼圖最大傾斜角度（度）")]
    public float maxVisualTilt = 50f;
    [Tooltip("貼圖傾斜跟上坡面的速度（越大越快）")]
    public float visualTiltSpeed = 12f;

    private static readonly RaycastHit[] _slopeHits = new RaycastHit[16];
    private SpriteRenderer _rootSr, _visualSr;
    private Transform _visual;
    private Collider _slopeCol;
    private bool _hasSample;
    private Vector3 _lastSamplePos;
    private float _tgtAngle, _angle;
    private Vector3 _tgtOffset, _offset;

    private void LateUpdate()
    {
        if (!tiltVisualOnSlope || !gameObject.name.StartsWith("square_rock", System.StringComparison.Ordinal))
        {
            if (_visual != null && _visual.gameObject.activeSelf) SetVisualActive(false);
            return;
        }
        if (_rootSr == null) _rootSr = GetComponent<SpriteRenderer>();
        if (_rootSr == null) return;
        if (_visual == null) CreateVisual();
        if (_visual == null) return;
        if (!_visual.gameObject.activeSelf) { _visual.gameObject.SetActive(true); _hasSample = false; }
        _rootSr.enabled = false;
        _visualSr.sprite = _rootSr.sprite;
        _visualSr.color = _rootSr.color;
        _visualSr.sortingOrder = _rootSr.sortingOrder;

        if (_slopeCol == null) _slopeCol = GetComponent<Collider>() != null ? GetComponent<Collider>() : GetComponentInChildren<Collider>();
        if (_slopeCol == null) return;

        bool first = !_hasSample;
        if (first || (transform.position - _lastSamplePos).sqrMagnitude >= 0.001f * 0.001f)
        {
            SampleSlope(_slopeCol.bounds);
            _lastSamplePos = transform.position;
            _hasSample = true;
        }
        float k = first ? 1f : 1f - Mathf.Exp(-visualTiltSpeed * Time.deltaTime);
        _angle = Mathf.Lerp(_angle, _tgtAngle, k);
        _offset = Vector3.Lerp(_offset, _tgtOffset, k);
        _visual.position = transform.position + _offset;
        _visual.rotation = Quaternion.Euler(0f, 0f, _angle);
    }

    private void CreateVisual()
    {
        GameObject go = new GameObject(name + "_SlopeVisual");
        go.layer = gameObject.layer;
        _visual = go.transform;
        _visual.SetParent(transform, false);
        _visual.localPosition = Vector3.zero;
        _visual.localRotation = Quaternion.identity;
        _visual.localScale = Vector3.one;
        _visualSr = go.AddComponent<SpriteRenderer>();
        _visualSr.sprite = _rootSr.sprite;
        _visualSr.color = _rootSr.color;
        _visualSr.sharedMaterial = _rootSr.sharedMaterial;
        _visualSr.sortingLayerID = _rootSr.sortingLayerID;
        _visualSr.sortingOrder = _rootSr.sortingOrder;
        _visualSr.flipX = _rootSr.flipX;
        _visualSr.flipY = _rootSr.flipY;
        _visualSr.drawMode = _rootSr.drawMode;
        _visualSr.size = _rootSr.size;
        _visualSr.maskInteraction = _rootSr.maskInteraction;
        _hasSample = false;
    }

    private void SetVisualActive(bool on)
    {
        if (_visual != null) _visual.gameObject.SetActive(on);
        if (_rootSr != null) _rootSr.enabled = !on;
    }

    // 往下各射兩條線（石頭左右兩側），取各自最高的有效地面；兩條都打到才更新角度與位置偏移
    private void SampleSlope(Bounds b)
    {
        float yL, yR, xL = b.center.x - b.extents.x * 0.9f, xR = b.center.x + b.extents.x * 0.9f;
        bool hitL = SlopeRay(xL, b, out yL), hitR = SlopeRay(xR, b, out yR);
        if (hitL && hitR)
        {
            float a = Mathf.Clamp(Mathf.Atan2(yR - yL, xR - xL) * Mathf.Rad2Deg, -maxVisualTilt, maxVisualTilt);
            if (Mathf.Abs(a) < 1f) a = 0f;
            float r = a * Mathf.Deg2Rad;
            Vector2 m = new Vector2((xL + xR) * 0.5f, (yL + yR) * 0.5f);
            Vector2 want = m + new Vector2(-Mathf.Sin(r), Mathf.Cos(r)) * b.extents.y;
            Vector3 off = new Vector3(want.x - b.center.x, want.y - b.center.y, 0f) * Mathf.Clamp01(Mathf.Abs(a) / 3f);
            _tgtAngle = a;
            _tgtOffset = Vector3.ClampMagnitude(off, b.size.y);
        }
        else if (!hitL && !hitR)
        {
            _tgtAngle = 0f;
            _tgtOffset = Vector3.zero;
        }
        // 只打到一條（走到邊緣）：維持目前目標，不要突然跳
    }

    private bool SlopeRay(float x, Bounds b, out float groundY)
    {
        groundY = float.MinValue;
        float len = b.extents.y + b.size.x * 1.3f + 0.5f;
        int n = Physics.RaycastNonAlloc(new Vector3(x, b.center.y, b.center.z), Vector3.down, _slopeHits, len, ~0, QueryTriggerInteraction.Ignore);
        bool any = false;
        for (int i = 0; i < n; i++)
        {
            RaycastHit h = _slopeHits[i];
            if (h.collider == null || h.collider.isTrigger) continue;
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (h.collider.GetComponentInParent<PlayerMovement>() != null) continue;
            if (h.distance <= 0f || h.normal.y < 0.5f) continue;   // 射線起點在碰撞框裡面會回報 0
            if (h.point.y > groundY) { groundY = h.point.y; any = true; }
        }
        return any;
    }

    private void OnDisable()
    {
        // 這個規則被關掉（或物件被移除）：把我固定住的石頭放回去，變回可以直接推
        SetIgnorePlayer(false);
        if (_rb != null && _weFroze && !IsGrabbed()) _rb.isKinematic = false;
        _weFroze = false;
        // 視覺子物件收起來、還原根物件的貼圖（重新啟用時 LateUpdate 會再切過去）
        if (_visual != null) SetVisualActive(false);
    }

    // 玩家頂著石頭、又沒按 Shift：一段時間後提示一次
    private void OnCollisionStay(Collision c)
    {
        if (!requireShift || _rb == null || IsGrabbed()) return;
        PlayerMovement pm = c.gameObject.GetComponent<PlayerMovement>();
        if (pm == null) pm = c.gameObject.GetComponentInParent<PlayerMovement>();
        if (pm == null || !pm.isGrounded) { _bumpTime = 0f; return; }

        float input = pm.CurrentMoveInput;
        float toRock = Mathf.Sign(transform.position.x - pm.transform.position.x);
        if (Mathf.Abs(input) > 0.05f && Mathf.Sign(input) == toRock && !Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift) && !PadInput.GrabHeld)
        {
            _bumpTime += Time.deltaTime;
            if (_bumpTime >= hintAfterSeconds) InputHint.Once("shift_push_rock", InputPrompt.Pick("按住 Shift　推拉石頭", "按住 X　推拉石頭"), 4f);
        }
        else
        {
            _bumpTime = 0f;
        }
    }

    private void OnCollisionExit(Collision c) { _bumpTime = 0f; }
}
