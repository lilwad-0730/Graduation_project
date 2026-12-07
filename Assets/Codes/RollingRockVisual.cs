using System.Collections.Generic;
using UnityEngine;

public class RollingRockVisual : MonoBehaviour
{
    private Rigidbody rb;
    private float radius = 1f;
    private Transform visualTransform;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoAttachToRockNew()
    {
        // 自動尋找場景中名為 "rock-new" 的物件並加上此視覺腳本
        GameObject[] allObjects = GameObject.FindObjectsByType<GameObject>(FindObjectsSortMode.None);
        foreach (var obj in allObjects)
        {
            if (obj.name.ToLower().Contains("rock-new"))
            {
                // 確保有 Rigidbody 與 Collider
                Rigidbody r = obj.GetComponent<Rigidbody>();
                Collider c = obj.GetComponent<Collider>();
                if (r != null && c != null)
                {
                    if (obj.GetComponent<RollingRockVisual>() == null)
                    {
                        obj.AddComponent<RollingRockVisual>();
                        Debug.Log($"[RollingRockVisual] 已在運行時自動附加至 {obj.name}");
                    }
                }
            }
        }
    }

    [Header("物理與音效設定")]
    [Tooltip("巨石的質量 (重量，預設 20f)")]
    public float mass = 80f;
    [Tooltip("巨石砸落地面時的撞擊音效 (例如 落石2)")]
    public AudioClip impactSFX;
    [Range(0f, 1f)] public float impactVolume = 0.9f;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.mass = mass;
        }
        
        // 取得碰撞器以計算真實的世界空間半徑
        Collider col = GetComponent<Collider>();
        if (col != null)
        {
            if (col is SphereCollider sphere)
            {
                radius = sphere.radius * Mathf.Max(transform.localScale.x, transform.localScale.y);
            }
            else if (col is BoxCollider box)
            {
                radius = Mathf.Max(box.size.x, box.size.y) * 0.5f * Mathf.Max(transform.localScale.x, transform.localScale.y);
            }
            
            // 自動套用無摩擦力材質，防止摩擦力導致角色升高/抖動
            PhysicsMaterial noFriction = new PhysicsMaterial("RockNoFrictionMaterial");
            noFriction.dynamicFriction = 0f;
            noFriction.staticFriction = 0f;
            noFriction.frictionCombine = PhysicsMaterialCombine.Minimum;
            noFriction.bounciness = 0f;
            noFriction.bounceCombine = PhysicsMaterialCombine.Minimum;
            col.material = noFriction;
        }
        if (radius < 0.01f) radius = 1f;

        // 確保剛體的所有旋轉都被鎖定，防止物理摩擦力導致抖動，改用此腳本完全接管視覺旋轉
        if (rb != null)
        {
            rb.interpolation = RigidbodyInterpolation.Interpolate; // 與主角內插同步，消除物理刷新率不一致抖動
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous; // 連續碰撞防止穿透與碰撞回彈
            rb.maxDepenetrationVelocity = 2.0f; // ★ 消除斜坡/平地夾角被強力彈開反彈引發的劇烈抖動
            rb.solverIterations = 16;
            rb.solverVelocityIterations = 16;
            rb.constraints = RigidbodyConstraints.FreezePositionZ | 
                             RigidbodyConstraints.FreezeRotationX | 
                             RigidbodyConstraints.FreezeRotationY | 
                             RigidbodyConstraints.FreezeRotationZ;
        }

        // 建立獨立的視覺子物件，將 SpriteRenderer 移到子物件上旋轉，保持物理碰撞器不旋轉
        SpriteRenderer parentSprite = GetComponent<SpriteRenderer>();
        if (parentSprite != null)
        {
            GameObject visualObj = new GameObject(gameObject.name + "_Visual");
            visualObj.transform.SetParent(transform);
            visualObj.transform.localPosition = Vector3.zero;
            visualObj.transform.localRotation = Quaternion.identity;
            visualObj.transform.localScale = Vector3.one;

            SpriteRenderer childSprite = visualObj.AddComponent<SpriteRenderer>();
            childSprite.sprite = parentSprite.sprite;
            childSprite.color = parentSprite.color;
            childSprite.material = parentSprite.material;
            childSprite.sortingLayerID = parentSprite.sortingLayerID;
            childSprite.sortingLayerName = parentSprite.sortingLayerName;
            childSprite.sortingOrder = parentSprite.sortingOrder;
            childSprite.flipX = parentSprite.flipX;
            childSprite.flipY = parentSprite.flipY;
            childSprite.drawMode = parentSprite.drawMode;
            childSprite.size = parentSprite.size;

            // 停用原本父物件上的 SpriteRenderer，保留組件供其他腳本獲取資訊，但不起動繪製
            parentSprite.enabled = false;

            visualTransform = visualObj.transform;
        }
        else
        {
            visualTransform = transform;
        }
    }

    // ───────── ★1018 推石專用圓頭碰撞框 ─────────
    // Root Cause（實機 log「【推石間距】」）：35° 坡上石頭碰到的是玩家方形碰撞框「頂部右上角」（相對頂部 +0.01），
    //   圓形石頭卡在方框的尖角上，身體其他部分離石頭還有一大塊楔形空隙。方框是給踩地、咬、擋牆用的，不能隨便改形狀或轉角度。
    // 做法：在玩家身上多加一個「圓頭膠囊」，只跟石頭碰撞；同時讓石頭忽略原本的方框。
    //   膠囊的位置跟方框一樣、而且完全在方框裡面（寬度比方框窄、高度一樣），所以對地板、牆、狼沒有任何新增的碰撞，
    //   只有「石頭碰到的形狀」從尖角變成圓頭，石頭可以滾得更靠近身體。關掉＝回到原本的方框。
    [Header("★1018 推石專用圓頭碰撞框")]
    [Tooltip("打勾＝玩家多一個只跟這顆石頭碰撞的圓頭膠囊，石頭改成不跟原本的方形碰撞框碰撞。取消＝原本的方框")]
    public bool useRoundPushCollider = true;
    [Tooltip("膠囊的半寬（公尺，世界尺寸）。預設 0.7，大約是她畫出來的身體半寬 0.8 再窄一點；不會超過原本方框的半寬")]
    [Range(0.3f, 1.05f)] public float pushColliderRadius = 0.7f;
    private bool _pushColliderReady;
    private float _nextPushColliderTry;

    private void EnsureRoundPushCollider()
    {
        if (!useRoundPushCollider || _pushColliderReady || Time.time < _nextPushColliderTry) return;
        _nextPushColliderTry = Time.time + 0.5f;
        PlayerMovement pm = FindAnyObjectByType<PlayerMovement>();
        Collider rockCol = GetComponent<Collider>();
        if (pm == null || rockCol == null) return;
        Collider main = pm.GetComponent<Collider>();
        BoxCollider box = main as BoxCollider;
        if (box == null) { _pushColliderReady = true; return; }   // 玩家不是方框（沒預期的形狀）：不動

        RockPushCapsuleTag tag = pm.GetComponent<RockPushCapsuleTag>();
        if (tag == null)
        {
            tag = pm.gameObject.AddComponent<RockPushCapsuleTag>();
            Vector3 ls = pm.transform.lossyScale;
            float lx = Mathf.Max(0.0001f, Mathf.Abs(ls.x)), ly = Mathf.Max(0.0001f, Mathf.Abs(ls.y)), lz = Mathf.Max(0.0001f, Mathf.Abs(ls.z));
            float halfWidthWorld = box.size.x * lx * 0.5f;
            float rWorld = Mathf.Min(pushColliderRadius, halfWidthWorld * 0.98f);   // 一定在方框裡面
            CapsuleCollider cap = pm.gameObject.AddComponent<CapsuleCollider>();
            cap.direction = 1;                                  // 沿 Y（直立）
            cap.center = box.center;                            // 跟方框同一個中心
            cap.radius = rWorld / Mathf.Max(lx, lz);            // CapsuleCollider 的半徑吃 X、Z 縮放較大的那個
            cap.height = box.size.y;                            // 高度吃 Y 縮放，跟方框同高（local 值相同）
            cap.sharedMaterial = box.sharedMaterial;
            cap.contactOffset = box.contactOffset;
            tag.capsule = cap;
        }
        if (tag.capsule == null) { _pushColliderReady = true; return; }
        Physics.IgnoreCollision(rockCol, box, true);            // 石頭不再碰方框，只碰膠囊
        Physics.IgnoreCollision(rockCol, tag.capsule, false);
        _pushColliderReady = true;
        if (Application.isEditor || TesterMode.Enabled)
            Debug.Log($"【巨石外觀】★1018 玩家多了推石專用圓頭膠囊：半徑(世界)≈{tag.capsule.radius * Mathf.Max(Mathf.Abs(pm.transform.lossyScale.x), Mathf.Abs(pm.transform.lossyScale.z)):F2} 高(local){tag.capsule.height:F2}，石頭已忽略原本的方框");
    }

    private float _spinDegPerSec;   // ★1024 視覺滾動的角速度（有慣性）

    // ───────── ★1207 手把震動：推巨石摩擦、巨石下滾追來（越近越強）、巨石撞擊 ─────────
    private PlayerMovement _rumblePlayer;
    private bool _rumblePush, _rumbleChase;
    private float _lastImpactRumble = -99f;

    private Vector3? RumblePlayerPos()
    {
        if (_rumblePlayer == null) _rumblePlayer = FindFirstObjectByType<PlayerMovement>();
        return _rumblePlayer != null ? _rumblePlayer.transform.position : (Vector3?)null;
    }

    private void UpdateRumble()
    {
        if (PadRumble.InDesert) return;
        // 推巨石：她真的在推、而且石頭真的在動才有摩擦；只有「正在被推」的那一顆算
        bool push = rb != null && IsBeingPushedByPlayer && ActivelyPushed == this && Mathf.Abs(rb.linearVelocity.x) > 0.15f;
        if (push)
        {
            // ★1207 沉重、不平均的研磨：低頻在最弱～最強之間不規則起伏（兩個頻率的雜訊疊起來，不會變成規律的節拍；也不會固定不變讓手適應）
            PadRumbleSettings rs = PadRumble.Settings;
            float t = Time.time * Mathf.Max(0.1f, rs.rockPushGrindRate);
            float n = Mathf.Clamp01(0.65f * Mathf.PerlinNoise(t, 0.37f) + 0.35f * Mathf.PerlinNoise(t * 2.7f, 5.1f));
            PadRumble.SetContinuous("rockPush", Mathf.Lerp(rs.rockPushLowMin, rs.rockPushLowMax, n), rs.rockPushHigh);
            _rumblePush = true;
        }
        else if (_rumblePush) { PadRumble.ClearContinuous("rockPush"); _rumblePush = false; }

        // 失敗下滾追來：越近越強（距離 12 公尺內線性增強）
        bool chase = false;
        if (rb != null && IsRollingBack && rb.linearVelocity.sqrMagnitude > 0.09f)
        {
            Vector3? pp = RumblePlayerPos();
            if (pp.HasValue)
            {
                float near = 1f - Mathf.Clamp01(Mathf.Abs(pp.Value.x - transform.position.x) / 12f);
                PadRumble.SetContinuous("boulder", PadRumble.Settings.boulderRumbleMaxLow * near, PadRumble.Settings.boulderRumbleMaxHigh * near);
                chase = true;
            }
        }
        if (chase) _rumbleChase = true;
        else if (_rumbleChase) { PadRumble.ClearContinuous("boulder"); _rumbleChase = false; }
    }

    void Update()
    {
        EnsureRoundPushCollider();
        UpdateRumble();   // ★1207
        if (rb == null || visualTransform == null) return;

        // ★1024 滾動速度改取「沿坡面的實際速度」（方向跟水平速度一致）：原本只看水平速度，坡上推石時轉得比實際移動慢，會像在打滑；
        //   而且停下時角速度一格就歸零，石頭突然「釘住」。改成角速度有慣性：加速跟得上、減速慢慢收（約 0.2 秒），停下後多滾一點點。
        Vector3 vel = rb.linearVelocity;
        float speed = Mathf.Abs(vel.x) > 0.01f ? new Vector2(vel.x, vel.y).magnitude * Mathf.Sign(vel.x) : 0f;
        float targetSpin = (speed / radius) * Mathf.Rad2Deg;   // 度／秒
        float follow = Mathf.Abs(targetSpin) >= Mathf.Abs(_spinDegPerSec) ? 18f : 5f;
        _spinDegPerSec = Mathf.Lerp(_spinDegPerSec, targetSpin, 1f - Mathf.Exp(-follow * Time.deltaTime));
        if (Mathf.Abs(_spinDegPerSec) < 0.5f && Mathf.Abs(targetSpin) < 0.5f) _spinDegPerSec = 0f;

        // 僅沿著 Z 軸旋轉視覺子物件（順時針滾動，所以帶負號）
        visualTransform.Rotate(Vector3.forward, -_spinDegPerSec * Time.deltaTime, Space.Self);
    }

    // ★1115 外觀貼合改在 LateUpdate：這一幀她的動畫姿勢已經套用完，量到的網格輪廓是「現在畫出來的樣子」，
    //   不是上一幀的姿勢（Update 時骨頭還停在上一幀，推石前傾、轉身時會差一點點而蓋到她）。
    void LateUpdate()
    {
        if (rb == null || visualTransform == null) return;
        UpdateSlopePushVisualPull();
    }

    // ───────── ★1004 上坡推石的視覺間隙補償（只動外觀，物理完全不碰）─────────
    // Root Cause（Editor.log「【推石間距】」實測）：
    //   平地：石頭碰到玩家碰撞框的右側面，往下 0.72，看起來貼著身體。
    //   35° 坡：石頭碰到的是碰撞框「頂部右上角」（往下 −0.01），而且推進方向（法線 0.86,0.51）幾乎就是順著坡面
    //   直直頂進那個角。石頭是半徑 2.7 的圓，碰撞框是 2.13×3.43 的直立長方形，這個幾何下石頭只會停在
    //   「離玩家頭頂角一個半徑」的位置，身體跟石頭之間就留下一大塊斜坡空隙。碰撞框跟坡面平行與否無關，
    //   也不是碰撞框位置錯，是圓碰角的必然結果，改 Collider 只會讓平地也跟著變。
    // 修法：跟玩家的「斜坡視覺空隙補償」同一個做法——石頭外觀沿著坡面往玩家方向滑一小段。
    //   沿坡面平移不會讓石頭陷進或浮離坡面；碰撞體不動，所以推石手感、加速、煞車、撞狼全部不變。
    [Header("★1004 上坡推石視覺補償")]
    [Tooltip("在斜坡上被推時，石頭外觀沿坡面往玩家方向滑多遠 (公尺)，35° 以上達到滿值。0＝關閉。\n" +
             "建議 0.4～1.0；超過 1.2 石頭外觀會明顯蓋進玩家身上")]
    [Range(0f, 2f)]
    public float slopePushVisualPull = 0.7f;

    [Tooltip("補償量追上目標的平滑速度")]
    public float slopePushVisualSmooth = 12f;

    [Header("★1012 視覺貼合（量真正的外觀空隙）")]
    [Tooltip("打勾＝量石頭外觀到玩家身體外觀的實際空隙，補到剛好貼住；取消＝只用上面的固定補償量")]
    public bool measureVisualGap = true;
    [Tooltip("貼合後石頭外觀跟玩家身體的距離（公尺）。0＝剛好碰到，負數＝稍微蓋進去一點，正數＝留一點縫")]
    public float visualGapTarget = 0.05f;
    [Tooltip("最多往玩家方向拉多遠（公尺）。只動外觀，物理不動")]
    public float visualTouchMaxPull = 2.4f;

    [Tooltip("玩家身體（看得到的角色）的中心，相對玩家原點（pivot）的位置（公尺）。用來算「石頭外觀離身體還有多遠」。\n" +
             "不用渲染器範圍：玩家根物件是不等比例縮放（1.59×1.78×3.15），渲染器範圍會被放得很大，量出來的空隙永遠是 0")]
    public Vector2 bodyCenterOffset = new Vector2(-0.15f, -0.15f);
    [Tooltip("玩家身體的半寬、半高（公尺）。角色外觀大約 1.6 寬 × 3.4 高，所以預設 0.8、1.7；想讓石頭更貼就調大、想留縫就調小")]
    public Vector2 bodyHalfSize = new Vector2(0.8f, 1.7f);

    private Vector3 _visualPullWorld = Vector3.zero;
    private Transform _lastPlayerTouch;       // ★1012 最近碰到的玩家（任何狀態）
    private float _lastPlayerTouchTime = -999f;

    // ───────── ★1017 視覺貼合改量「她畫出來的樣子」，石頭外觀沿坡面滑過去 ─────────
    // Root Cause（M 10-17：「石球在滾落時，與玩家的背後縫隙還是非常大」）：
    //   ★1012 量的是「直立、沒往下補」的身體方框（pivot＋bodyCenterOffset）。但她在坡上的外觀
    //   ① 會跟著坡面傾斜（PlayerMovement 斜坡視覺貼合，最多 30°，頭往下坡那邊倒）、
    //   ② 會往下補約 0.74 米（斜坡視覺空隙補償）、③ 左右翻面時身體中心跟著翻。
    //   石頭外觀只貼到那個不存在的直立方框的右上角，真正畫出來的她在左下方，坡上量起來還差約 1.7 米。
    // 修法：用她的外觀子物件（Animator 那層，傾斜／往下補／翻面都在它身上）把身體方框換算到「現在畫出來的位置」，
    //   石頭外觀沿著腳下坡面（不是直線）往她那邊滑，滑到剛好貼住為止——沿坡面滑不會陷進或浮離坡面，平地就是水平滑，
    //   跟原本一樣。碰撞體完全不動，推石手感、撞狼、重置都不變。
    //   放手後（沒碰到她）石頭外觀留在剛才貼住的位置（坡上），不然一放手外觀會往上坡彈回兩米多；平地上慢慢收回。
    [Header("★1017 視覺貼合：照她畫出來的樣子（坡上傾斜、往下補、翻面）")]
    [Tooltip("打勾＝量她現在畫出來的身體（坡上會傾斜、往下補，左右翻面也算），石頭外觀沿著坡面滑過去剛好貼住。\n" +
             "取消＝★1012 的量法（直立、沒往下補的方框；坡上會留一大塊縫）")]
    public bool matchVisibleBody = true;
    [Tooltip("沿坡面最多往她那邊滑多遠（公尺）。34.6° 坡上面向石頭約要 2.4、背對約 1.9。只動外觀，物理不動")]
    public float slopeTouchMaxPull = 3.6f;
    [Tooltip("沒碰到她、在平地上時，外觀收回原位的速度（公尺／秒）。坡上不收（留在貼住的位置）")]
    public float heldPullReturnSpeed = 1.2f;

    private Transform _bodyVisual;            // 她的外觀子物件（Animator）
    private Transform _bodyVisualOwner;       // 那個外觀屬於哪個玩家根物件
    private bool _bodyCalibrated;
    private float _bodyCalibStable;
    private Vector3 _bodyLocalCenter, _bodyLocalHalfX, _bodyLocalHalfY;
    private float _heldPullAlong;             // 最近一次貼住時沿坡面滑的距離
    private float _heldPullSignX = -1f;       // 她在石頭的哪一邊（−1＝左邊／下坡）
    private Vector3 _lastVisualRockPos;
    private bool _hasLastVisualRockPos;
    private float _nextPullLog;
    private PlayerMovement _calibPlayer;

    /// <summary>
    /// ★1017 她現在畫出來的身體方框（世界 XY）：中心、上方向（含傾斜）、半寬半高。
    /// bodyCenterOffset／bodyHalfSize 是「平地、站直、朝右」時相對 pivot 量的；第一次在平地站穩時換算成外觀子物件的 local，
    /// 之後外觀怎麼傾斜、往下補、翻面，都跟著外觀子物件的矩陣走。還沒換算到（一直沒在平地站穩）就回 false，改用 ★1012 的量法。
    /// </summary>
    private bool TryGetVisibleBody(Transform player, out Vector2 center, out Vector2 axisX, out Vector2 axisY, out float halfX, out float halfY)
    {
        center = axisX = axisY = Vector2.zero;
        halfX = halfY = 0f;
        if (player == null) return false;
        if (EnsureBodyVisual(player) == null) return false;
        if (!_bodyCalibrated) return false;

        Vector3 c = _bodyVisual.TransformPoint(_bodyLocalCenter);
        Vector3 hy3 = _bodyVisual.TransformVector(_bodyLocalHalfY);
        Vector3 hx3 = _bodyVisual.TransformVector(_bodyLocalHalfX);
        Vector2 hy = new Vector2(hy3.x, hy3.y);
        halfY = hy.magnitude;
        if (halfY < 0.01f) return false;
        axisY = hy / halfY;
        axisX = new Vector2(axisY.y, -axisY.x);
        halfX = Mathf.Abs(Vector2.Dot(new Vector2(hx3.x, hx3.y), axisX));
        center = new Vector2(c.x, c.y);
        return halfX > 0.01f;
    }

    /// <summary>她的外觀子物件（Animator 那層：傾斜、往下補、翻面都在它身上）。換了玩家就重找，連帶清掉以它為準的換算。</summary>
    private Transform EnsureBodyVisual(Transform player)
    {
        if (player == null) return null;
        if (_bodyVisualOwner != player)
        {
            _bodyVisualOwner = player;
            _bodyCalibrated = false;
            _bodyCalibStable = 0f;
            _flatPushCalibrated = false;
            _flatPushStable = 0f;
            _bodyVisual = null;
            Animator a = player.GetComponentInChildren<Animator>();
            if (a != null && a.transform != player) _bodyVisual = a.transform;
        }
        return _bodyVisual;
    }

    // ───────── ★1115 坡上推石＝照平地推石的相對位置 ─────────
    // Root Cause（M 11-15 實測截圖＋Editor.log【推石間距】）：
    //   平地推石時外觀不用補（外觀滑 0.00m），石頭跟她的距離由物理碰撞決定，剛好碰到胸口和手。
    //   坡上改由 ★1017 的「沿坡滑到碰到她的網格輪廓為止」決定，而推石動畫本身身體往前傾，
    //   輪廓上離石頭最近的點是頭，所以石頭一定停在頭頂、胸口和手前面留一大塊縫。
    //   她推石時已經垂直坡面（PlayerMovement ★1115），把坡面當地面看，跟平地是同一個畫面，只差石頭擺的位置。
    // 修法：平地推石時記下「石頭中心在她外觀子物件裡的位置」；坡上推石時把這個位置換回世界座標，
    //   石頭外觀沿坡面滑到那裡（只取沿坡的分量，石頭還是貼著坡面）。跟平地推石完全同一個相對位置。
    //   還沒在平地推過（記不到）就照 ★1017 的輪廓量法。
    [Header("★1115 坡上推石＝照平地推石的相對位置")]
    [Tooltip("打勾＝坡上推石時，石頭外觀擺在「平地推石時」相對她身體的同一個位置（碰到胸口和手，不是頭頂）。\n" +
             "要先在平地推過一小段才記得到；記到之前照網格輪廓量。取消＝只用網格輪廓量（石頭會停在頭頂）")]
    public bool matchFlatPushOnSlope = true;
    [Tooltip("平地推石要穩定推這麼久（秒）才記下相對位置")]
    public float flatPushCalibSeconds = 0.3f;

    // ★1115b 坡上推石時石頭外觀抽動
    //   Root Cause（Editor.log【巨石外觀】推：外觀滑 0.84～1.41m、目標 1.40～1.57，一直落後目標 0.1～0.5m）：
    //   推的時候目標每幀會小幅跳動（她的外觀傾斜、往下補都跟著 isGrounded／推石狀態平滑變化），
    //   而外觀「往回收」是直接到位、「往外滑」才平滑——每次目標往回跳一下，外觀就瞬間縮回、再慢慢滑出去，鋸齒狀＝抽動。
    //   推石狀態單幀掉一下（IsBeingPushedByPlayer）也會瞬間切到網格輪廓量法（停在頭頂、少約 0.35m）再切回來。
    // 修法：坡上推石時目標先低通濾波、往回收也平滑；推石狀態短暫掉一下時沿用推石位置；
    //   其他情況往回收改成「跟得上她走路速度」的等速收回，不再一幀瞬移。
    [Tooltip("坡上推石時，石頭外觀位置的平滑速度（越小越穩、越大越跟手）")]
    public float flatPushAlongSmooth = 6f;
    [Tooltip("推石狀態短暫中斷（但還碰著她）多久之內，外觀仍照推石位置擺（秒）")]
    public float flatPushGraceSeconds = 0.3f;
    [Tooltip("外觀往石頭本體收回時，比她目前速度再快多少（公尺／秒）。她走近時外觀跟得上、不會蓋到她")]
    public float pullShrinkExtraSpeed = 3f;
    private float _lastFlatPushTime = -999f;
    private float _flatPushUsedTime = -999f;
    private float _flatAlongFilt;
    private Transform _flatPushPlayer;
    private Rigidbody _pullPlayerRb;
    private bool _flatPushCalibrated;
    private float _flatPushStable;
    private Vector3 _flatPushLocal;

    /// <summary>★1115 平地推石時記下石頭中心在她外觀子物件裡的位置（持續平均，跟著最新的推石姿勢）。</summary>
    private void TryCalibrateFlatPush(Transform player, float groundAngle)
    {
        Transform body = EnsureBodyVisual(player);
        bool ok = body != null && groundAngle >= 0f && groundAngle < 1f
                  && _pusher != null && _pusher.isGrounded && rb != null && Mathf.Abs(rb.linearVelocity.x) > 0.5f
                  && _visualPullWorld.sqrMagnitude < 0.0025f;   // 平地推石時外觀沒有滑（＝畫面上就是物理位置）
        _flatPushStable = ok ? _flatPushStable + Time.deltaTime : 0f;
        if (_flatPushStable < Mathf.Max(0f, flatPushCalibSeconds)) return;

        Vector3 local = body.InverseTransformPoint(transform.position);
        if (!_flatPushCalibrated)
        {
            _flatPushLocal = local;
            _flatPushCalibrated = true;
            if (Application.isEditor || TesterMode.Enabled)
                Debug.Log($"【巨石外觀】★1115 記下平地推石的相對位置（她的外觀 local）{local.ToString("F2")}，坡上推石照這個擺");
        }
        else _flatPushLocal = Vector3.Lerp(_flatPushLocal, local, 1f - Mathf.Exp(-2f * Time.deltaTime));
    }

    /// <summary>★1115 坡上推石：石頭外觀沿坡面滑多遠，才會在「平地推石時」相對她身體的同一個位置。</summary>
    private bool TryFlatPushPull(Transform player, out Vector2 dir, out float along)
    {
        dir = Vector2.zero;
        along = 0f;
        if (!_flatPushCalibrated) return false;
        Transform body = EnsureBodyVisual(player);
        if (body == null) return false;
        Vector3 want = body.TransformPoint(_flatPushLocal);
        float signX = Mathf.Sign(player.position.x - transform.position.x);
        if (Mathf.Approximately(signX, 0f)) signX = -1f;
        if (!TryGetGroundTangentToward(signX, out dir)) return false;
        Vector2 delta = new Vector2(want.x - transform.position.x, want.y - transform.position.y);
        along = Mathf.Clamp(Vector2.Dot(delta, dir), -1f, Mathf.Max(0f, slopeTouchMaxPull));
        return true;
    }

    /// <summary>★1017 平地、站穩、朝右、外觀已經轉正 0.5 秒：把身體方框換算成外觀子物件的 local（只做一次）。</summary>
    private void TryCalibrateVisibleBody(PlayerMovement pm)
    {
        if (pm == null || _bodyCalibrated) return;
        if (_bodyVisualOwner != pm.transform) TryGetVisibleBody(pm.transform, out _, out _, out _, out _, out _);   // 找外觀子物件
        if (_bodyVisual == null) return;
        bool ok = pm.isGrounded && pm.GroundSlopeAngle <= 0.5f && pm.FacingDirection.x > 0.5f
                  && Vector3.Angle(_bodyVisual.up, Vector3.up) < 0.5f
                  && Vector3.Angle(_bodyVisual.forward, Vector3.right) < 1f;
        _bodyCalibStable = ok ? _bodyCalibStable + Time.deltaTime : 0f;
        if (_bodyCalibStable < 0.5f) return;

        Transform root = pm.transform;
        _bodyLocalCenter = _bodyVisual.InverseTransformPoint(root.position + new Vector3(bodyCenterOffset.x, bodyCenterOffset.y, 0f));
        _bodyLocalHalfX = _bodyVisual.InverseTransformVector(new Vector3(bodyHalfSize.x, 0f, 0f));
        _bodyLocalHalfY = _bodyVisual.InverseTransformVector(new Vector3(0f, bodyHalfSize.y, 0f));
        _bodyCalibrated = true;
    }

    /// <summary>點到「可以旋轉的方框」的距離（在方框裡＝0）。</summary>
    private static float DistToBox(Vector2 p, Vector2 c, Vector2 ax, Vector2 ay, float hx, float hy)
    {
        Vector2 d = p - c;
        float ex = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(d, ax)) - hx);
        float ey = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(d, ay)) - hy);
        return Mathf.Sqrt(ex * ex + ey * ey);
    }

    /// <summary>石頭腳下坡面的切線，朝 signX 那一邊（−1＝左）。打不到地面回 false。</summary>
    private bool TryGetGroundTangentToward(float signX, out Vector2 dir)
    {
        dir = Vector2.zero;
        if (!TryGetGroundNormal(out Vector3 n)) return false;
        dir = new Vector2(n.y, -n.x);
        if (dir.sqrMagnitude < 1e-6f) return false;
        dir.Normalize();
        if (dir.x * signX < 0f) dir = -dir;
        return true;
    }

    /// <summary>
    /// ★1017 外觀滑過去之後不要陷進地面（坡腳：石頭在坡上、外觀沿坡面延長線滑到平地底下）。
    /// 從外觀中心往下打，離地面不到「半徑 ÷ cos(地面坡度)」就往上抬到剛好貼著地面。
    /// </summary>
    private Vector3 KeepVisualAboveGround(Vector3 pullWorld)
    {
        Vector3 p = transform.position + pullWorld;
        int n = Physics.RaycastNonAlloc(p, Vector3.down, _slopeHitBuf, radius * 2f + 1f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        float ny = 1f;
        for (int i = 0; i < n; i++)
        {
            Collider c = _slopeHitBuf[i].collider;
            if (c == null || c.transform == transform || c.transform.IsChildOf(transform)) continue;
            if (c.CompareTag("Player") || c.GetComponentInParent<PlayerMovement>() != null) continue;
            if (c.GetComponentInParent<WolfEnemy>() != null) continue;
            if (_slopeHitBuf[i].distance < best) { best = _slopeHitBuf[i].distance; ny = Mathf.Abs(_slopeHitBuf[i].normal.y); }
        }
        if (best == float.MaxValue) return pullWorld;
        float clearance = radius / Mathf.Max(0.5f, ny);
        if (best < clearance) pullWorld.y += clearance - best;
        return pullWorld;
    }

    // ───────── ★1017b 她實際畫出來的輪廓（網格凸包）─────────
    // 實機（10-17）：只用固定的身體方框，推的時候（推石動畫身體往前傾）石頭蓋到她的頭，背對石頭時背後又留約 0.9 米的縫——
    //   方框跟不上動畫姿勢。改成每 0.05 秒把她身上的網格（SkinnedMeshRenderer）烘一次，取 XY 的凸包當輪廓，石頭外觀貼到輪廓上。
    //   輪廓取完之後她又走的距離，用 pivot 位移補上（不會因為取樣間隔慢半拍而蓋到她）。找不到網格就退回身體方框。
    [Tooltip("★1017 打勾＝用她身上的網格輪廓量最近的一點（推石時身體前傾、背對時的姿勢、坡上傾斜都照實際畫出來的樣子）。\n取消（或找不到網格）＝用上面的身體方框")]
    public bool useMeshSilhouette = true;
    [Tooltip("輪廓多久重取一次（秒）")]
    public float silhouetteRefreshSeconds = 0.05f;

    private SkinnedMeshRenderer[] _silSmrs;
    private Transform _silOwner;
    private Mesh _silBake;
    private readonly List<Vector3> _silVerts = new List<Vector3>(8192);
    private readonly List<Vector2> _silPts = new List<Vector2>(4096);
    private readonly List<Vector2> _silHull = new List<Vector2>(256);
    private float _silNextTime = -1f;
    private Vector3 _silBakePivot;
    private int _silMode;                     // 0＝還沒決定、1＝BakeMesh(縮放)＋localToWorld、2＝BakeMesh(不縮放)＋TRS(不含縮放)、-1＝都不對，不用
    private const int SilMaxPoints = 3000;
    private string _silInfo = "";

    private static float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
    private static readonly System.Comparison<Vector2> SilCmp = (a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y);

    /// <summary>平面點的凸包（逆時針，Andrew 單調鏈）。pts 會被排序。</summary>
    private static void BuildConvexHull(List<Vector2> pts, List<Vector2> hull)
    {
        hull.Clear();
        int n = pts.Count;
        if (n < 3) { hull.AddRange(pts); return; }
        pts.Sort(SilCmp);
        for (int i = 0; i < n; i++)
        {
            while (hull.Count >= 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], pts[i]) <= 0f) hull.RemoveAt(hull.Count - 1);
            hull.Add(pts[i]);
        }
        int lower = hull.Count + 1;
        for (int i = n - 2; i >= 0; i--)
        {
            while (hull.Count >= lower && Cross(hull[hull.Count - 2], hull[hull.Count - 1], pts[i]) <= 0f) hull.RemoveAt(hull.Count - 1);
            hull.Add(pts[i]);
        }
        hull.RemoveAt(hull.Count - 1);
    }

    /// <summary>點到凸多邊形（逆時針）的距離；在裡面＝0。</summary>
    private static float DistToHull(Vector2 p, List<Vector2> hull)
    {
        int n = hull.Count;
        bool inside = true;
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            Vector2 a = hull[i], b = hull[(i + 1) % n];
            if (Cross(a, b, p) < 0f) inside = false;
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-8f, ab.sqrMagnitude));
            float d = (a + ab * t - p).sqrMagnitude;
            if (d < best) best = d;
        }
        return inside ? 0f : Mathf.Sqrt(best);
    }

    /// <summary>把網格烘出來的點換到世界座標（依 _silMode）。</summary>
    private void CollectSilhouettePoints(int mode)
    {
        _silPts.Clear();
        foreach (SkinnedMeshRenderer smr in _silSmrs)
        {
            if (smr == null || !smr.enabled || !smr.gameObject.activeInHierarchy || smr.sharedMesh == null) continue;
            smr.BakeMesh(_silBake, mode == 1);
            _silBake.GetVertices(_silVerts);
            Transform t = smr.transform;
            Matrix4x4 m = mode == 1 ? t.localToWorldMatrix : Matrix4x4.TRS(t.position, t.rotation, Vector3.one);
            int stride = Mathf.Max(1, _silVerts.Count / SilMaxPoints);
            for (int i = 0; i < _silVerts.Count; i += stride)
            {
                Vector3 w = m.MultiplyPoint3x4(_silVerts[i]);
                _silPts.Add(new Vector2(w.x, w.y));
            }
        }
    }

    /// <summary>
    /// ★1017b 重取她的輪廓（凸包）。第一次會試兩種烘焙座標，挑「高度、腳底位置跟她的碰撞框對得上」的那一種；都對不上就不用輪廓。
    /// </summary>
    private bool TryUpdateSilhouette(Transform player)
    {
        if (!useMeshSilhouette || player == null || _silMode < 0) return false;
        if (_silOwner != player)
        {
            _silOwner = player;
            _silSmrs = player.GetComponentsInChildren<SkinnedMeshRenderer>(false);
            _silHull.Clear();
            _silNextTime = -1f;
        }
        if (_silSmrs == null || _silSmrs.Length == 0) return false;
        if (Time.time < _silNextTime && _silHull.Count >= 3) return true;
        _silNextTime = Time.time + Mathf.Max(0.02f, silhouetteRefreshSeconds);
        if (_silBake == null) { _silBake = new Mesh(); _silBake.MarkDynamic(); }

        if (_silMode == 0)
        {
            // 用碰撞框當尺：輪廓高度要在碰撞框的 0.5～1.6 倍、腳底離碰撞框底不到 1 米
            Collider pc = null;
            foreach (Collider c in player.GetComponents<Collider>()) if (c != null && c.enabled && !c.isTrigger) { pc = c; break; }
            Bounds pb = pc != null ? pc.bounds : new Bounds(player.position, new Vector3(2f, 3.4f, 1f));
            for (int mode = 1; mode <= 2 && _silMode == 0; mode++)
            {
                CollectSilhouettePoints(mode);
                if (_silPts.Count < 3) continue;
                float minY = float.MaxValue, maxY = float.MinValue, minX = float.MaxValue, maxX = float.MinValue;
                foreach (Vector2 q in _silPts) { minY = Mathf.Min(minY, q.y); maxY = Mathf.Max(maxY, q.y); minX = Mathf.Min(minX, q.x); maxX = Mathf.Max(maxX, q.x); }
                float h = maxY - minY;
                bool ok = h > pb.size.y * 0.5f && h < pb.size.y * 1.6f && Mathf.Abs(minY - pb.min.y) < 1f;
                _silInfo += $"[試座標{mode}：寬 {maxX - minX:F2} 高 {h:F2}，腳底比碰撞框底 {minY - pb.min.y:+0.00;-0.00}，點 {_silPts.Count}{(ok ? "，採用" : "")}]";
                if (ok) _silMode = mode;
            }
            if (_silMode == 0) { _silMode = -1; Debug.LogWarning("【巨石外觀】★1017 她的網格輪廓對不上碰撞框，改用身體方框 " + _silInfo); return false; }
            if (Application.isEditor || TesterMode.Enabled) Debug.Log("【巨石外觀】★1017 用她的網格輪廓量空隙 " + _silInfo);
        }
        else CollectSilhouettePoints(_silMode);

        _silBakePivot = player.position;
        BuildConvexHull(_silPts, _silHull);
        return _silHull.Count >= 3;
    }

    /// <summary>
    /// ★1017 沿腳下坡面往她那邊要滑多遠，石頭外觀才剛好貼住她畫出來的身體（visualGapTarget）。
    /// 從 0 開始每 0.1 米往前試，找到第一次貼住的地方再細分（不會滑過頭穿過她）。
    /// </summary>
    private bool TryVisibleBodyPull(Transform player, out Vector2 dir, out float along)
    {
        dir = Vector2.zero;
        along = 0f;
        // ★1017b 先用她身上的網格輪廓（推的時候身體前傾、背對時的姿勢、坡上傾斜都照實際畫出來的樣子）；沒有網格才用身體方框
        bool useHull = TryUpdateSilhouette(player);
        Vector2 bc;
        Vector2 ax = default, ay = default;
        float hx = 0f, hy = 0f;
        Vector2 hullShift = Vector2.zero;
        if (useHull)
        {
            hullShift = new Vector2(player.position.x - _silBakePivot.x, player.position.y - _silBakePivot.y);   // 取輪廓之後她又走了多少
            bc = new Vector2(player.position.x, player.position.y);
        }
        else if (!TryGetVisibleBody(player, out bc, out ax, out ay, out hx, out hy)) return false;
        float BodyDist(Vector2 p) => useHull ? DistToHull(p - hullShift, _silHull) : DistToBox(p, bc, ax, ay, hx, hy);

        Vector2 c0 = new Vector2(transform.position.x, transform.position.y);
        float signX = Mathf.Sign(bc.x - c0.x);
        if (Mathf.Approximately(signX, 0f)) signX = -1f;
        if (!TryGetGroundTangentToward(signX, out dir))
        {
            Vector2 d = bc - c0;
            if (d.sqrMagnitude < 1e-6f) return false;
            dir = d.normalized;   // 空中：直直朝她
        }

        float maxPull = Mathf.Max(0f, slopeTouchMaxPull);
        float gap0 = BodyDist(c0) - radius - visualGapTarget;
        if (gap0 <= 0f) return true;   // 已經貼著（或蓋到一點）：不滑

        // 每個試的位置都先「不陷進地面」再量（坡腳：石頭在坡上、她在平地，沿坡面延長線會滑到平地底下，抬起來可能蓋到她的頭）
        Vector2 dirLocal = dir;
        float Gap(float s)
        {
            Vector3 w = KeepVisualAboveGround(new Vector3(dirLocal.x, dirLocal.y, 0f) * s);
            return BodyDist(c0 + new Vector2(w.x, w.y)) - radius - visualGapTarget;
        }

        const float step = 0.1f;
        float prev = 0f, hit = -1f;
        for (float s = step; s <= maxPull + 1e-4f; s += step)
        {
            if (Gap(s) <= 0f) { hit = s; break; }
            prev = s;
        }
        if (hit < 0f) { along = maxPull; return true; }   // 滑滿也碰不到：就滑滿
        float lo = prev, hi = hit;
        for (int i = 0; i < 8; i++)
        {
            float mid = (lo + hi) * 0.5f;
            if (Gap(mid) > 0f) lo = mid; else hi = mid;
        }
        along = lo;   // 取「還沒碰到」的那一邊，不會蓋到她
        return true;
    }

    /// <summary>
    /// ★1115 坡上放手後外觀留在貼住的位置（_heldPullAlong），但她走回來時還沒碰到物理石頭，會先走進留在下面的外觀＝穿模。
    /// 這裡每幀量「從石頭本體沿坡往她那邊，最多能滑多遠還不蓋到她」，留住的距離不超過這個值：她走近，外觀就跟著退回本體。
    /// 她在另一邊（外觀往遠離她的方向留）或離很遠就不用量。
    /// </summary>
    private void ClampHeldPullToPlayer()
    {
        if (_heldPullAlong <= 0.001f) return;
        if (_calibPlayer == null) _calibPlayer = _pusher != null ? _pusher : FindAnyObjectByType<PlayerMovement>();
        Transform player = _lastPlayerTouch != null ? _lastPlayerTouch : (_calibPlayer != null ? _calibPlayer.transform : null);
        if (player == null) return;
        float dx = player.position.x - transform.position.x;
        if (Mathf.Sign(dx) != _heldPullSignX) return;                                    // 她在另一邊：外觀不會往她那邊留
        if (Mathf.Abs(dx) > radius + _heldPullAlong + 4f) return;                        // 還很遠：碰不到
        if (TryVisibleBodyPull(player, out _, out float allowed) && allowed < _heldPullAlong)
            _heldPullAlong = allowed;
    }

    private void UpdateSlopePushVisualPull()
    {
        if (visualTransform == null || visualTransform == transform) return;

        // ★1017 第一次在平地站穩時換算她的身體方框；巨石被傳送（重置、滾到起點被直接放過去）時外觀直接歸位
        if (matchVisibleBody && !_bodyCalibrated)
        {
            if (_calibPlayer == null) _calibPlayer = _pusher != null ? _pusher : FindAnyObjectByType<PlayerMovement>();
            TryCalibrateVisibleBody(_calibPlayer);
        }
        if (_hasLastVisualRockPos && (transform.position - _lastVisualRockPos).sqrMagnitude > 4f)
        {
            _heldPullAlong = 0f;
            _visualPullWorld = Vector3.zero;
        }
        _lastVisualRockPos = transform.position;
        _hasLastVisualRockPos = true;
        if (rb != null && rb.isKinematic) _heldPullAlong = 0f;

        Vector3 target = Vector3.zero;

        // ★1012 下滾（Rollback）時也要補償：石頭往下滾、押著玩家走，接觸的幾何跟上坡推石一模一樣
        //   （圓碰到她碰撞框的頂部角，身體跟石頭之間留下一大塊空隙）。
        //   原本下滾時補償直接關掉（!IsRollingBack），所以下滾時石頭看起來離她背後很遠。
        //   下滾期間只要最近 0.35 秒內有碰到她，就用同一套補償（只動外觀，物理完全不動）。
        // ★1012 再多一種：玩家「回頭」（不推了）、石頭自己順坡滾下來貼著她的那一段。
        //   這一段既不是在推（IsBeingPushedByPlayer＝false）也不是失敗下滾（IsRollingBack＝false），
        //   補償被歸零，石頭外觀瞬間退回碰撞球的位置，看起來離她背後很遠。
        //   現在只要最近 0.35 秒內有碰到玩家（不管是推、下滾、還是回頭被追上），就用同一套補償。
        bool pushedUp = !IsRollingBack && _pusher != null && IsBeingPushedByPlayer;
        bool carriedDown = IsRollingBack && _rollbackPlayerRb != null && Time.time - _rollbackPlayerContactTime < 0.35f;
        // ★1115 只是「碰到她」（不是推、不是下滾）的緩衝從 0.35 秒縮到 0.1 秒。
        //   Root Cause（Editor.log【巨石外觀】：推的時候外觀只滑 0.13～0.2m，一放手就變成「放手・坡上停住 外觀滑 2.4～3.5m」）：
        //   她放手往下坡走開後，這 0.35 秒內還算「碰到她」，外觀每幀重新量、一路沿坡追著她滑了將近 2 米，
        //   之後留在那裡；她回頭再推時，物理石頭還在上面 3 米，她就直接走進石頭的外觀裡＝穿模。
        //   物理接觸每個物理步（0.02 秒）都會回報，0.1 秒足夠銜接，又不會讓外觀追著走開的她跑。
        bool touchingPlayer = _lastPlayerTouch != null && Time.time - _lastPlayerTouchTime < 0.1f;
        Transform other = pushedUp ? _pusher.transform : (carriedDown ? _rollbackPlayerRb.transform : (touchingPlayer ? _lastPlayerTouch : null));

        bool usedVisibleBody = false;
        bool usedFlatPush = false;
        // ★1115b 推石狀態短暫掉一下（還碰著同一個她）：沿用推石位置，不切到網格輪廓量法
        bool flatPushGrace = !pushedUp && !IsRollingBack && _flatPushPlayer != null && touchingPlayer
                             && _lastPlayerTouch == _flatPushPlayer && Time.time - _lastFlatPushTime < flatPushGraceSeconds;
        if (matchFlatPushOnSlope && (pushedUp || flatPushGrace) && slopePushVisualPull > 0.001f)
        {
            Transform fp = pushedUp ? _pusher.transform : _flatPushPlayer;
            float pushGroundAngle = TryGetGroundNormal(out Vector3 pgn) ? Vector3.Angle(Vector3.up, pgn) : -1f;
            if (pushedUp) TryCalibrateFlatPush(fp, pushGroundAngle); else _flatPushStable = 0f;
            if (pushGroundAngle >= slopeIdleMinAngle && TryFlatPushPull(fp, out Vector2 fDir, out float fAlong))
            {
                // ★1115b 目標低通濾波：剛進來從外觀現在的位置接續，不跳
                if (Time.time - _flatPushUsedTime > 0.25f)
                    _flatAlongFilt = Vector2.Dot(new Vector2(_visualPullWorld.x, _visualPullWorld.y), fDir);
                _flatAlongFilt = Mathf.Lerp(_flatAlongFilt, fAlong, 1f - Mathf.Exp(-Mathf.Max(0.1f, flatPushAlongSmooth) * Time.deltaTime));
                _flatPushUsedTime = Time.time;
                if (pushedUp) { _lastFlatPushTime = Time.time; _flatPushPlayer = fp; }

                target = KeepVisualAboveGround(new Vector3(fDir.x, fDir.y, 0f) * _flatAlongFilt);
                _heldPullAlong = Mathf.Max(0f, _flatAlongFilt);
                if (Mathf.Abs(fDir.x) > 0.01f) _heldPullSignX = Mathf.Sign(fDir.x);
                usedVisibleBody = usedFlatPush = true;
            }
        }
        else _flatPushStable = 0f;

        if (!usedFlatPush && matchVisibleBody && slopePushVisualPull > 0.001f)
        {
            if (other != null && TryVisibleBodyPull(other, out Vector2 pullDir, out float along))
            {
                // ★1017 碰到她：照她畫出來的樣子貼住，記下滑了多遠、她在哪一邊
                target = KeepVisualAboveGround(new Vector3(pullDir.x, pullDir.y, 0f) * along);
                _heldPullAlong = along;
                if (Mathf.Abs(pullDir.x) > 0.01f) _heldPullSignX = Mathf.Sign(pullDir.x);
                usedVisibleBody = true;
            }
            else if (other == null && _heldPullAlong > 0.001f && (_bodyCalibrated || _silMode > 0))
            {
                // ★1017 沒碰到她：坡上留在剛才貼住的位置（跟著現在的坡面方向）；平地慢慢收回
                bool onSlope = TryGetGroundNormal(out Vector3 gn) && Vector3.Angle(Vector3.up, gn) >= slopeIdleMinAngle;
                if (!onSlope) _heldPullAlong = Mathf.MoveTowards(_heldPullAlong, 0f, Mathf.Max(0.01f, heldPullReturnSpeed) * Time.deltaTime);
                ClampHeldPullToPlayer();
                if (TryGetGroundTangentToward(_heldPullSignX, out Vector2 holdDir))
                    target = KeepVisualAboveGround(new Vector3(holdDir.x, holdDir.y, 0f) * _heldPullAlong);
                else
                    target = _visualPullWorld;   // 空中：先維持
                usedVisibleBody = true;
            }
        }

        if (!usedVisibleBody && slopePushVisualPull > 0.001f && other != null)
        {
            if (measureVisualGap)
            {
                // ★1012 量真正的外觀空隙，補到石頭外觀剛好貼住玩家身體（不管坡度、不管哪個狀態、不需要地面法線）。
                //   原本固定補 slopePushVisualPull 公尺，補多補少都是猜的；改用渲染器範圍量又會被不等比例縮放放大成永遠 0。
                //   現在用固定的身體範圍（bodyCenterOffset／bodyHalfSize，可在 Inspector 調）。
                Vector3 bodyCenter = other.position + new Vector3(bodyCenterOffset.x, bodyCenterOffset.y, 0f);
                Bounds body = new Bounds(bodyCenter, new Vector3(bodyHalfSize.x * 2f, bodyHalfSize.y * 2f, 2f));
                Vector3 c = transform.position;               // 碰撞球位置（不含視覺補償）
                c.z = body.center.z;
                Vector3 toBody = body.ClosestPoint(c) - c;
                toBody.z = 0f;
                float dist = toBody.magnitude;
                if (dist > 0.0001f)
                {
                    float gap = dist - radius;                 // 外觀空隙：圓邊到身體邊
                    float amount = Mathf.Clamp(gap - visualGapTarget, 0f, visualTouchMaxPull);
                    target = (toBody / dist) * amount;
                }
            }
            else if (TryGetGroundNormal(out Vector3 n))
            {
                float angle = Vector3.Angle(Vector3.up, n);
                if (angle > 5f)
                {
                    // 沿坡面、朝玩家那一側（她在下坡側）
                    Vector3 tangent = new Vector3(n.y, -n.x, 0f).normalized;
                    float towardPlayer = Mathf.Sign(other.position.x - transform.position.x);
                    if (Mathf.Sign(tangent.x) != towardPlayer) tangent = -tangent;
                    target = tangent * slopePushVisualPull * Mathf.Clamp01(angle / 35f);
                }
            }
        }

        // ★1115 外觀「往石頭本體收回」時直接到位，不平滑：收回幾乎都是因為她正在走近（或身體前傾），
        //   平滑的話外觀會慢半拍（走路 4.9 m/s、平滑 12 時約落後 0.4 米），那段時間就蓋在她身上。往外滑（貼過去）照舊平滑。
        // ★1115b 改成：坡上推石（目標已濾波）兩個方向都平滑；其他情況往回收用「她的速度＋pullShrinkExtraSpeed」等速收，
        //   她走近時跟得上，目標小幅跳動時也不會一幀瞬移（瞬移＋慢慢滑回＝抽動）。
        float smoothT = 1f - Mathf.Exp(-Mathf.Max(0.1f, slopePushVisualSmooth) * Time.deltaTime);
        if (!usedFlatPush && target.sqrMagnitude < _visualPullWorld.sqrMagnitude)
        {
            if (_calibPlayer == null) _calibPlayer = _pusher != null ? _pusher : FindAnyObjectByType<PlayerMovement>();
            if (_pullPlayerRb == null && _calibPlayer != null) _pullPlayerRb = _calibPlayer.GetComponent<Rigidbody>();
            float playerSpeed = _pullPlayerRb != null ? _pullPlayerRb.linearVelocity.magnitude : 5f;
            Vector3 eased = Vector3.Lerp(_visualPullWorld, target, smoothT);
            Vector3 capped = Vector3.MoveTowards(_visualPullWorld, target, (playerSpeed + Mathf.Max(0.5f, pullShrinkExtraSpeed)) * Time.deltaTime);
            // 取收得比較多的那個：遠的時候照平滑，近的時候至少跟上她的速度
            _visualPullWorld = (eased - target).sqrMagnitude < (capped - target).sqrMagnitude ? eased : capped;
        }
        else _visualPullWorld = Vector3.Lerp(_visualPullWorld, target, smoothT);
        visualTransform.localPosition = transform.InverseTransformVector(_visualPullWorld);

        // ★1017 測試模式／編輯器：每秒一行，看外觀貼合與坡上放手的狀態（正式版不印；巨石停在平地不印）
        if (!(Application.isEditor || TesterMode.Enabled) || Time.time < _nextPullLog || rb == null || rb.isKinematic) return;
        float ga = TryGetGroundNormal(out Vector3 lg) ? Vector3.Angle(Vector3.up, lg) : -1f;
        bool logSlope = ga >= slopeIdleMinAngle;
        if (IsBeingPushedByPlayer || IsRollingBack || logSlope || rb.linearVelocity.sqrMagnitude > 0.01f)
        {
            _nextPullLog = Time.time + 1f;
            string idle = !logSlope ? "放手・平地" : (Time.time - _idleSince < slopeIdleHoldSeconds ? "放手・坡上停住" : "放手・坡上慢滾");
            string state = IsRollingBack ? "失敗下滾" : (IsBeingPushedByPlayer ? "推" : (_idleSince >= 0f ? idle : "沒人推"));
            Debug.Log($"【巨石外觀】{state} | 石頭 ({transform.position.x:F1},{transform.position.y:F1}) v=({rb.linearVelocity.x:F2},{rb.linearVelocity.y:F2}) 坡 {ga:F1}° | " +
                      $"外觀滑 {_visualPullWorld.magnitude:F2}m（目標 {target.magnitude:F2}，{(usedFlatPush ? "照平地推石位置" : usedVisibleBody ? (_silMode > 0 ? "照她的網格輪廓" : "照她的身體方框") : "舊量法")}，碰到她={(other != null)}，身體換算={_bodyCalibrated}）");
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        // ★1207 手把震動：巨石撞擊（速度夠大、不是撞到玩家、人在附近、0.5 秒內不重複；強度依撞擊速度）
        float relV = collision.relativeVelocity.magnitude;
        if (relV > 4f && Time.time - _lastImpactRumble > 0.5f && !PadRumble.InDesert
            && collision.collider.GetComponentInParent<PlayerMovement>() == null)
        {
            Vector3? pp = RumblePlayerPos();
            if (pp.HasValue && Mathf.Abs(pp.Value.x - transform.position.x) < 25f)
            {
                _lastImpactRumble = Time.time;
                PadRumble.Play(PadRumble.Settings.boulderImpact.Scaled(Mathf.Clamp(relV / 10f, 0.4f, 1f)));
            }
        }
        if (impactSFX != null && collision.relativeVelocity.magnitude > 2.0f)
        {
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlaySFXAt(impactSFX, collision.contacts[0].point, impactVolume);
            }
            else
            {
                AudioSource.PlayClipAtPoint(impactSFX, collision.contacts[0].point, AudioManager.ScaleSfx(impactVolume));
            }
        }
    }

    // ★0916 上坡推石抖動：短暫分開時的緩衝
    //   原本巨石一被碰到就設成「完整基本速度」的水平速度，但玩家在坡上是沿坡面走，
    //   水平速度只有 基本速度 × cos(坡度)，巨石比玩家快 → 衝開 → 沒人推、無摩擦往回滑 → 撞回玩家 → 再衝開，
    //   每秒循環好幾次就是抖動（平地 cos0=1 剛好相等，所以只有上坡會抖）。
    //   改成巨石直接照玩家「實際速度」走（含上坡的 Y），並在剛分開的一小段時間內繼續跟著，不讓它先滑回來。
    private const float PushGraceTime = 0.15f;
    private float _lastPushTime = -1f;
    private PlayerMovement _pusher;
    private Rigidbody _pusherRb;
    private float _targetPushSpeedX;

    [Header("★0920 推動的重量感（只作用在水平方向）")]
    [Tooltip("巨石追上玩家推力的加速度 (單位/秒²)。越小越重、起步越慢。\n" +
             "太小會讓玩家一直撞在石頭上，有機會重新引發上坡抖動，調整時請實測上坡。")]
    public float boulderAcceleration = 12f;

    [Tooltip("玩家停止推動或放慢時，巨石收速度的減速度 (單位/秒²)。越小滑得越久、慣性越明顯")]
    public float boulderBraking = 10f;

    [Tooltip("巨石被推動時的水平速度上限 (單位/秒)")]
    public float boulderMaxSpeed = 8f;

    // ───────── ★1001 給相機重量回饋用的唯讀狀態（完全不影響推動邏輯）─────────
    /// <summary>這一刻玩家是不是真的在推這顆巨石（＝FixedUpdate 算出來的 stillPushing）。</summary>
    public bool IsBeingPushedByPlayer { get; private set; }

    /// <summary>目前正在被玩家推動的那顆巨石（沒有就是 null）。相機用這個，避免每幀 Find。</summary>
    public static RollingRockVisual ActivelyPushed { get; private set; }

    /// <summary>正在被推的巨石的水平速度絕對值（沒有就是 0）。</summary>
    public static float ActivelyPushedSpeedAbs =>
        (ActivelyPushed != null && ActivelyPushed.rb != null)
            ? Mathf.Abs(ActivelyPushed.rb.linearVelocity.x) : 0f;

    private void SetPushedState(bool pushed)
    {
        IsBeingPushedByPlayer = pushed;
        if (pushed) ActivelyPushed = this;
        else if (ActivelyPushed == this) ActivelyPushed = null;
    }

    // ───────── ★1115 推巨石要按住 Shift：沒按就只會被擋住 ─────────
    private static readonly List<RollingRockVisual> s_Rocks = new List<RollingRockVisual>();
    private float _unheldTouchTime = -999f;   // 最近一次「她往巨石走、但沒按 Shift」碰到巨石的時間

    private void OnEnable()
    {
        if (!s_Rocks.Contains(this)) s_Rocks.Add(this);
    }

    /// <summary>
    /// ★1115 她往 dirX 走的話，是不是已經貼到巨石（差不到 margin 公尺）。用石頭真正碰的形狀算：
    /// 她身上的推石圓頭膠囊（★1018；沒有就用碰撞框）對石頭的球，3D 距離（她在 z≈-0.9、石頭在 z=0 也算進去）。
    /// 射線式的擋牆判定會提早約 0.4 米停住，像撞到空氣牆，所以巨石不走那一套。
    /// </summary>
    public static bool IsBlockingPlayer(PlayerMovement pm, float dirX, float margin = 0.06f)
    {
        if (pm == null || Mathf.Abs(dirX) < 0.01f) return false;
        if (!TryGetPlayerCapsule(pm, out Vector3 c, out float halfSeg, out float r)) return false;
        foreach (RollingRockVisual rock in s_Rocks)
        {
            if (rock == null || !rock.isActiveAndEnabled) continue;
            Vector3 p = rock.transform.position;
            if (Mathf.Sign(p.x - c.x) != Mathf.Sign(dirX)) continue;   // 石頭不在她要走的那一邊
            float y = Mathf.Clamp(p.y, c.y - halfSeg, c.y + halfSeg);
            float gap = Vector3.Distance(p, new Vector3(c.x, y, c.z)) - r - rock.radius;
            if (gap <= margin) return true;
        }
        return false;
    }

    /// <summary>她跟巨石碰撞用的膠囊（世界座標）：中心、中間直線段的半長、半徑。</summary>
    private static bool TryGetPlayerCapsule(PlayerMovement pm, out Vector3 center, out float halfSeg, out float radiusWorld)
    {
        center = Vector3.zero;
        halfSeg = radiusWorld = 0f;
        Vector3 ls = pm.transform.lossyScale;
        RockPushCapsuleTag tag = pm.GetComponent<RockPushCapsuleTag>();
        if (tag != null && tag.capsule != null && tag.capsule.enabled)
        {
            CapsuleCollider cap = tag.capsule;
            center = pm.transform.TransformPoint(cap.center);
            radiusWorld = cap.radius * Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.z));
            halfSeg = Mathf.Max(0f, cap.height * Mathf.Abs(ls.y) * 0.5f - radiusWorld);
            return true;
        }
        Collider col = pm.GetComponent<Collider>();
        if (col == null) return false;
        Bounds b = col.bounds;
        center = b.center;
        radiusWorld = b.extents.x;
        halfSeg = Mathf.Max(0f, b.extents.y - radiusWorld);
        return true;
    }

    /// <summary>★1115 她沒按 Shift 頂著巨石：巨石不能被她頂走（只拿掉「離開她那個方向」的速度，自己往她滾過來照舊）。</summary>
    private void HoldAgainstUnheldPush()
    {
        if (rb == null || rb.isKinematic || _lastPlayerTouch == null || Time.time - _unheldTouchTime > 0.1f) return;
        float away = Mathf.Sign(transform.position.x - _lastPlayerTouch.position.x);
        Vector3 v = rb.linearVelocity;
        if (v.x * away > 0f) rb.linearVelocity = new Vector3(0f, Mathf.Min(v.y, 0f), 0f);
    }

    private void OnDisable()
    {
        s_Rocks.Remove(this);
        if (_rumblePush) { PadRumble.ClearContinuous("rockPush"); _rumblePush = false; }   // ★1207
        if (_rumbleChase) { PadRumble.ClearContinuous("boulder"); _rumbleChase = false; }
        // static 會跨場景留著，物件被關掉／場景卸載時一定要清掉，否則相機會對著不存在的石頭下沉
        SetPushedState(false);
        IsRollingBack = false;
    }
    // ─────────────────────────────────────────────────────────────────────

    // ───────── ★1002 失敗下滾（Rollback State）─────────
    // 狼咬到人＝這次挑戰失敗。BoulderChallengeController 呼叫 BeginRollback() 後，石頭在 State 層級接管：
    //   ・FixedUpdate 不再跑「玩家推石」那一套（加速度逼近玩家速度），改成沿目前坡面往下逼近 rollbackSpeed
    //   ・OnCollisionStay 不再登記推石者，玩家按前進也推不回去（沒有拔河）
    // 不碰 boulderAcceleration／boulderBraking／boulderMaxSpeed，也不用 AddForce，所以正常推石完全沒變。
    [Header("★1002 失敗下滾（狼咬失敗時才會用到）")]
    [Tooltip("下滾時沿坡面的目標速度 (單位/秒)")]
    public float rollbackSpeed = 2.4f;

    [Tooltip("下滾時往目標速度加速的加速度 (單位/秒²)")]
    public float rollbackAcceleration = 4f;

    [Tooltip("地面法線與水平的夾角小於這個角度，才算「滾到平面了」(度)")]
    public float rollbackFlatAngle = 5f;

    [Tooltip("必須連續維持在平面這麼久 (秒) 才算真的到平面，避免坡面接縫的法線單幀抖動就提早結束")]
    public float rollbackFlatStableSeconds = 0.35f;

    [Tooltip("下滾至少要移動這麼遠 (公尺) 才允許結束（Fail Exit 也一樣），避免一開始就重置")]
    public float rollbackMinDistance = 4f;

    [Tooltip("到平面後石頭減速到停下的減速度 (單位/秒²)")]
    public float rollbackFlatBrake = 3f;

    [Tooltip("失敗下滾時，巨石把玩家往後帶的速度倍率。越小玩家被推得越慢；只影響狼咬後的壓迫流程，不影響正常推石。")]
    [Range(0.1f, 1.2f)]
    public float rollbackPlayerCarryMultiplier = 0.65f;

    /// <summary>是否正在失敗下滾。</summary>
    public bool IsRollingBack { get; private set; }

    /// <summary>下滾已經滾進平面（連續穩定、且移動夠遠）。控制器靠這個決定何時重置。</summary>
    public bool RollbackReachedFlat { get; private set; }

    /// <summary>下滾開始後石頭已經移動的距離 (公尺)。</summary>
    public float RollbackDistance => IsRollingBack || _rollbackStartSet ? Vector3.Distance(transform.position, _rollbackStartPos) : 0f;

    private float _rollbackFallbackDirX = -1f;
    private readonly RaycastHit[] _slopeHitBuf = new RaycastHit[8];
    private Vector3 _rollbackStartPos;
    private bool _rollbackStartSet;
    private float _rollbackFlatTimer;
    private Rigidbody _rollbackPlayerRb;
    private float _rollbackPlayerContactTime = -999f;
    private float _nextRollbackLog = 0f;

    /// <summary>
    /// 開始失敗下滾。playerTransform 只用來決定「平地或空中時往哪邊滾」的備援方向：
    /// 玩家把石頭往坡上推，所以她在坡下，朝她的方向就是下坡。
    /// </summary>
    public void BeginRollback(Transform playerTransform)
    {
        if (rb == null) rb = GetComponent<Rigidbody>();
        IsRollingBack = true;
        _pusher = null;
        _pusherRb = null;
        _lastPushTime = -1f;
        SetPushedState(false);

        float dir = 0f;
        if (playerTransform != null) dir = Mathf.Sign(playerTransform.position.x - transform.position.x);
        if (Mathf.Approximately(dir, 0f) && rb != null) dir = -Mathf.Sign(rb.linearVelocity.x);
        _rollbackFallbackDirX = Mathf.Approximately(dir, 0f) ? -1f : dir;

        _rollbackStartPos = transform.position;
        _rollbackStartSet = true;
        _rollbackFlatTimer = 0f;
        RollbackReachedFlat = false;
        _rollbackPlayerContactTime = -999f;
        _rollbackPlayerRb = null;
        if (playerTransform != null)
        {
            _rollbackPlayerRb = playerTransform.GetComponent<Rigidbody>();
            if (_rollbackPlayerRb == null) _rollbackPlayerRb = playerTransform.GetComponentInParent<Rigidbody>();
        }
    }

    public void EndRollback()
    {
        IsRollingBack = false;
        RollbackReachedFlat = false;
        _rollbackStartSet = false;
        _rollbackPlayerRb = null;
    }

    /// <summary>
    /// 目前腳下坡面的「下坡方向」（XY 平面單位向量）。從石頭中心往下打射線取地面法線，
    /// 切線 t = (n.y, -n.x)，取 y 為負的那一邊。平地、空中（打不到地面）回傳 false。
    /// 地面判定排除自己、玩家、狼與 Trigger，跟推石邏輯用同一批排除對象。
    /// </summary>
    private bool TryGetDownhillDirection(out Vector3 dir)
    {
        dir = Vector3.zero;
        if (!TryGetGroundNormal(out Vector3 normal)) return false;

        Vector3 t = new Vector3(normal.y, -normal.x, 0f);
        if (t.y > 0f) t = -t;
        if (t.sqrMagnitude < 0.0001f || Mathf.Abs(t.y) < 0.02f) return false;   // 幾乎平的
        dir = t.normalized;
        return true;
    }

    /// <summary>石頭正下方的地面法線（排除自己、玩家、狼、Trigger）。打不到地面（空中）回傳 false。</summary>
    private bool TryGetGroundNormal(out Vector3 normal)
    {
        normal = Vector3.up;
        int n = Physics.RaycastNonAlloc(transform.position, Vector3.down, _slopeHitBuf, radius + 1.0f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        bool found = false;
        for (int i = 0; i < n; i++)
        {
            Collider c = _slopeHitBuf[i].collider;
            if (c == null || c.transform == transform || c.transform.IsChildOf(transform)) continue;
            if (c.CompareTag("Player") || c.GetComponentInParent<PlayerMovement>() != null) continue;
            if (c.GetComponentInParent<WolfEnemy>() != null) continue;
            if (_slopeHitBuf[i].distance < best)
            {
                best = _slopeHitBuf[i].distance;
                normal = new Vector3(_slopeHitBuf[i].normal.x, _slopeHitBuf[i].normal.y, 0f).normalized;
                found = true;
            }
        }
        return found;
    }

    private void RollbackStep()
    {
        if (rb == null || rb.isKinematic) return;

        Vector3 v = rb.linearVelocity;
        float dt = Time.fixedDeltaTime;
        Vector3 newV;

        // ── 判斷「滾到平面了」：地面法線夾角夠小、連續穩定、而且已經滾夠遠。單幀法線抖動不算 ──
        bool groundFound = TryGetGroundNormal(out Vector3 groundNormal);
        float groundAngle = groundFound ? Vector3.Angle(Vector3.up, groundNormal) : 90f;
        if (groundFound && groundAngle <= rollbackFlatAngle) _rollbackFlatTimer += dt;
        else _rollbackFlatTimer = 0f;
        if (!RollbackReachedFlat && _rollbackFlatTimer >= rollbackFlatStableSeconds && RollbackDistance >= rollbackMinDistance)
        {
            RollbackReachedFlat = true;
        }

        if (RollbackReachedFlat)
        {
            // 到平面了：水平減速到停（垂直交給重力）
            float nextX = Mathf.MoveTowards(v.x, 0f, Mathf.Max(0.1f, rollbackFlatBrake) * dt);
            newV = new Vector3(nextX, v.y, 0f);
        }
        else if (TryGetDownhillDirection(out Vector3 downhill))
        {
            // 在坡上：整個速度向量（含 y）貼著坡面往下逼近，才不會飛離坡面
            Vector3 target = downhill * rollbackSpeed;
            Vector3 next = Vector3.MoveTowards(new Vector3(v.x, v.y, 0f), target, rollbackAcceleration * dt);
            newV = new Vector3(next.x, next.y, 0f);
        }
        else
        {
            // 平地或空中：只動水平，垂直交給重力
            float nextX = Mathf.MoveTowards(v.x, _rollbackFallbackDirX * rollbackSpeed, rollbackAcceleration * dt);
            newV = new Vector3(nextX, v.y, 0f);
        }
        rb.linearVelocity = newV;

        if (Application.isEditor && Time.time >= _nextRollbackLog)
        {
            _nextRollbackLog = Time.time + 0.4f;
            Vector3 pp = _rollbackPlayerRb != null ? _rollbackPlayerRb.position : Vector3.zero;
            Vector3 pv = _rollbackPlayerRb != null ? _rollbackPlayerRb.linearVelocity : Vector3.zero;
            Debug.Log($"【下滾診斷】石頭 ({transform.position.x:F2},{transform.position.y:F2}) v=({newV.x:F2},{newV.y:F2}) | " +
                      $"玩家 ({pp.x:F2},{pp.y:F2}) v=({pv.x:F2},{pv.y:F2}) | 接觸距今 {Time.time - _rollbackPlayerContactTime:F2}s | " +
                      $"地面夾角 {(groundFound ? groundAngle.ToString("F1") : "無")}° 平面計時 {_rollbackFlatTimer:F2} 已滾 {RollbackDistance:F1}m 到平面={RollbackReachedFlat}");
        }

        // ── 帶著玩家一起走 ──
        // Root Cause（實機 log：玩家整段下滾只位移約 5 公尺、速度 0.3～1.5 m/s，最後靠逾時重置）：
        //   玩家每幀被 PlayerMovement 重寫速度，被押的速度是「石頭水平速度投影到坡面」＝石頭速度的 0.82 倍
        //   （水平分量只剩 0.67 倍）。石頭比玩家快，每幀都撞上她，而玩家質量 10、石頭 300 卻被她的速度覆寫擋住，
        //   接觸求解把石頭拉回她的速度 → 石頭 = 0.67 × 石頭 → 速度收斂到接近 0，看起來像「被鎖住然後重生」。
        // 修法：接觸中的玩家速度直接等於石頭速度，兩者沒有相對速度，就不會互相拖慢。
        //   只在 FixedUpdate、物理步進前寫入；玩家自己的 Update 之後怎麼改，下一個物理步又會被蓋回來。
        if (_rollbackPlayerRb != null && !_rollbackPlayerRb.isKinematic && Time.time - _rollbackPlayerContactTime < 0.25f)
        {
            // ★1004 坡腳凹角：順坡向下的速度會把玩家的底角直接頂進平地地板，卡在夾角。
            //   往前掃一小段，前面有地形（不是石頭、不是 Trigger）就把速度沿接觸面滑開：
            //   碰到平地 → 變成純水平，順勢被石頭押著沿地板往前；沒有障礙時完全等於原本的 newV。
            Vector3 carry = newV * Mathf.Max(0.1f, rollbackPlayerCarryMultiplier);
            Vector3 dir3 = new Vector3(carry.x, carry.y, 0f);
            float dist = dir3.magnitude * Time.fixedDeltaTime * 2f + 0.08f;
            if (dir3.sqrMagnitude > 0.01f
                && _rollbackPlayerRb.SweepTest(dir3.normalized, out RaycastHit hit, dist, QueryTriggerInteraction.Ignore)
                && hit.collider != null
                && hit.collider.attachedRigidbody != rb
                && !hit.collider.transform.IsChildOf(transform)
                && hit.collider.GetComponentInParent<WolfEnemy>() == null
                && Vector3.Dot(hit.normal, dir3) < 0f)
            {
                carry = Vector3.ProjectOnPlane(dir3, new Vector3(hit.normal.x, hit.normal.y, 0f).normalized);
                carry.z = 0f;
                float minCarryX = Mathf.Abs(newV.x) * Mathf.Max(0.1f, rollbackPlayerCarryMultiplier) * 0.9f;
                if (Mathf.Abs(carry.x) < minCarryX) carry.x = Mathf.Sign(newV.x) * minCarryX;
            }
            _rollbackPlayerRb.linearVelocity = carry;
        }
    }
    // ─────────────────────────────────────────────────────────────────────

    // ───────── ★1017 坡上沒人推：先停一下、再慢慢往下滾（不再像冰面一樣整顆滑回坡底）─────────
    // Root Cause（M 10-17：「被狼咬一口後石球被鎖住、無法再往上爬，直到被石球推到地面重新開始」
    //   「巨石滾落的速度與狼的退後速度差不多，導致一來一往難以爬上山坡」）：
    //   石頭是無摩擦材質（Start 的 RockNoFrictionMaterial），沒人推時 FixedUpdate 完全不管速度，
    //   34.6° 的坡等於冰面：每秒加速約 5.5 m/s，一放手（被咬、回頭看狼）就整顆滑回坡底，
    //   還把她一起押下去（OnCollisionStay 把石頭速度整個傳給她）；滑下來的速度跟狼回看時的退後速度（2.5～5）差不多，
    //   她回頭嚇狼、石頭就把她推向狼，再回頭推、狼又上來，一來一往。
    // 修法：被推過之後，沒人推時由這裡接管——坡上先停 slopeIdleHoldSeconds 秒，再以 slopeIdleRollSpeed 慢慢往下滾
    //   （比狼退後、比她走路都慢很多）；平地上沒人推就煞停。她一推回來就照原本的推石邏輯，失敗下滾（Rollback）也照舊。
    [Header("★1017 坡上沒人推：先停一下、再慢慢往下滾")]
    [Tooltip("打勾＝被推過之後、沒人推時由程式控制（坡上先停、再慢慢往下滾；平地煞停）。\n取消＝原本：無摩擦，放手就順坡滑回坡底")]
    public bool controlIdleOnSlope = true;
    [Tooltip("放手後在坡上先停住幾秒（被咬、回頭看狼都不會馬上滑走）")]
    public float slopeIdleHoldSeconds = 1f;
    [Tooltip("停完之後往下滾的速度（沿坡，公尺／秒）。要比狼回看時的退後速度（2.5～5）、她走路（約 4.9）慢很多")]
    public float slopeIdleRollSpeed = 0.8f;
    [Tooltip("往下滾的加速度（公尺／秒²）")]
    public float slopeIdleRollAccel = 1.5f;
    [Tooltip("平地上沒人推時的煞車（公尺／秒²）。原本沒有摩擦，放手後會一直滑")]
    public float idleFlatBrake = 4f;
    [Tooltip("★1024 玩家放手後石頭收速度的煞車（公尺／秒²）。比推的時候的 boulderBraking 柔，放手後會多滾一小段")]
    public float releaseBrake = 6f;
    [Tooltip("坡度超過這個角度才算在坡上（度）")]
    public float slopeIdleMinAngle = 6f;

    // ★1115 坡上沒人推時照重力滾（M 11-15：「巨石不受外力往下滾的速度太慢，看起來像飄起來」）
    //   原本固定 0.8 m/s、加速度 1.5 m/s²，34.6° 的坡上一顆巨石慢慢飄下來，完全沒有重量。
    //   改成真實滾動的球：沿坡加速度 = g × sin(坡度) × 5/7（實心球滾動，有一部分重力拿去轉動），34.6° 約 4 m/s²，
    //   一路加速到 idleRollMaxSpeed。停住的那一下（slopeIdleHoldSeconds）照舊。
    [Tooltip("打勾＝坡上沒人推時照重力加速往下滾（加速度跟坡度走、越滾越快）；取消＝用上面的固定 Slope Idle Roll Speed／Accel")]
    public bool idleRollUseGravity = true;
    [Tooltip("照重力滾時的加速度倍率。1＝真實滾動的球（34.6° 約 4 m/s²）；想更快就調大")]
    [Range(0.2f, 2f)] public float idleRollGravityScale = 1f;
    [Tooltip("照重力滾時，沿坡最快幾公尺／秒")]
    public float idleRollMaxSpeed = 6f;

    private float _idleSince = -1f;
    private bool _everPushed;

    /// <summary>石頭正下方的地面（排除自己、玩家、狼、Trigger），連距離一起。</summary>
    private bool TryGetGroundNormalDist(out Vector3 normal, out float dist)
    {
        normal = Vector3.up;
        dist = float.MaxValue;
        int n = Physics.RaycastNonAlloc(transform.position, Vector3.down, _slopeHitBuf, radius * 2f + 1.0f, ~0, QueryTriggerInteraction.Ignore);
        bool found = false;
        for (int i = 0; i < n; i++)
        {
            Collider c = _slopeHitBuf[i].collider;
            if (c == null || c.transform == transform || c.transform.IsChildOf(transform)) continue;
            if (c.CompareTag("Player") || c.GetComponentInParent<PlayerMovement>() != null) continue;
            if (c.GetComponentInParent<WolfEnemy>() != null) continue;
            if (_slopeHitBuf[i].distance < dist)
            {
                dist = _slopeHitBuf[i].distance;
                normal = new Vector3(_slopeHitBuf[i].normal.x, _slopeHitBuf[i].normal.y, 0f).normalized;
                found = true;
            }
        }
        return found;
    }

    /// <summary>★1017 沒人推的時候（被推過之後）：坡上先停、再慢慢往下滾；平地煞停；離地交給重力。</summary>
    private void IdleStep()
    {
        if (!controlIdleOnSlope || !_everPushed || rb == null || rb.isKinematic) { _idleSince = -1f; return; }
        // 貼著地面才管（坡上正下方到地面的距離是 半徑 ÷ cos(坡度)）；離地（彈起來、掉下去）交給重力
        if (!TryGetGroundNormalDist(out Vector3 n, out float dist) || dist > radius / Mathf.Max(0.5f, n.y) + 0.25f) { _idleSince = -1f; return; }
        if (_idleSince < 0f) _idleSince = Time.time;

        float dt = Time.fixedDeltaTime;
        Vector3 v = rb.linearVelocity;
        v.z = 0f;
        if (Vector3.Angle(Vector3.up, n) >= slopeIdleMinAngle)
        {
            Vector3 downhill = new Vector3(n.y, -n.x, 0f);
            if (downhill.y > 0f) downhill = -downhill;
            downhill.Normalize();
            bool holding = Time.time - _idleSince < slopeIdleHoldSeconds;
            float rollSpeed = slopeIdleRollSpeed, rollAccel = slopeIdleRollAccel;
            if (idleRollUseGravity)
            {
                // ★1115 沿坡的重力分量：n 是單位法線，sin(坡度) = √(1 − n.y²)
                float sinSlope = Mathf.Sqrt(Mathf.Max(0f, 1f - n.y * n.y));
                rollAccel = Physics.gravity.magnitude * sinSlope * (5f / 7f) * idleRollGravityScale;
                rollSpeed = idleRollMaxSpeed;
            }
            Vector3 target = holding ? Vector3.zero : downhill * Mathf.Max(0f, rollSpeed);
            // 整個速度（含 y）沿坡逼近目標：加速照 rollAccel、收速度用 releaseBrake，不會飛離坡面
            float rate = target.sqrMagnitude > v.sqrMagnitude ? rollAccel : Mathf.Max(rollAccel, releaseBrake);   // ★1024 放手收速度用比較柔的 releaseBrake
            Vector3 next = Vector3.MoveTowards(v, target, Mathf.Max(0.1f, rate) * dt);
            rb.linearVelocity = new Vector3(next.x, next.y, 0f);
        }
        else
        {
            rb.linearVelocity = new Vector3(Mathf.MoveTowards(v.x, 0f, Mathf.Max(0.1f, idleFlatBrake) * dt), v.y, 0f);
        }
    }

    void FixedUpdate()
    {
        if (rb != null && rb.isKinematic) _everPushed = false;   // ★1017 被收回樓頂（拉桿重置）＝重新開始，還沒被推過
        if (IsRollingBack) { _idleSince = -1f; RollbackStep(); return; }   // ★1002 失敗下滾：整段接管，不跑玩家推石邏輯
        if (rb == null || rb.isKinematic || _pusher == null) { SetPushedState(false); IdleStep(); HoldAgainstUnheldPush(); return; }
        if (Time.time - _lastPushTime > PushGraceTime) { _pusher = null; SetPushedState(false); IdleStep(); HoldAgainstUnheldPush(); return; }
        if (!_pusher.isGrounded) { SetPushedState(false); return; }   // 空中不接續推力
        _idleSince = -1f;   // ★1017 有人在推（或剛放手 0.15 秒的緩衝內）：不算放手

        // 最近還在推：玩家仍往石頭那邊推、而且就在旁邊，巨石才繼續跟，別在剛分開時往回滑
        float input = _pusher.CurrentMoveInput;
        float dirToRock = Mathf.Sign(transform.position.x - _pusher.transform.position.x);
        float gap = Mathf.Abs(transform.position.x - _pusher.transform.position.x) - radius;
        bool stillPushing = Mathf.Abs(input) > 0.05f && Mathf.Sign(input) == dirToRock && gap < 1.5f
                            && _pusher.BoulderPushKeyHeld;   // ★1115 推的途中放開 Shift＝不推了（巨石照放手煞車）
        SetPushedState(stillPushing);   // ★1001 只回報狀態，不改變任何既有判定

        // ★0920 重量感：目標速度不再「當幀直接指定」，改成用加速度／減速度逼近。
        //   玩家停手時巨石會自己滑一小段，起步也要一點時間，質量才有存在感。
        //   垂直速度完全不碰，一律交給重力與地面。
        // ★1018 坡上放手（轉身看狼、停手）：沿坡面煞車，不再只煞 X。
        //   Root Cause：推的時候石頭速度是沿坡面的 (vx, vy)（35° 坡約 (4.9, 3.4)）。放手後原本只把 X 逼向 0、Y 完全不碰，
        //   速度方向很快偏離坡面（變成幾乎直直往上），無摩擦的石頭就離開坡面彈起一小段、再落回來，
        //   看起來就是「玩家一轉身，石頭往上反彈一下」。改成：整個速度投影到坡面切線上，沿切線逼近 0，不會離開坡面。
        //   推的時候（stillPushing）完全照舊；平地、離地也照舊。
        if (!stillPushing
            && TryGetGroundNormalDist(out Vector3 gn, out float gd)
            && gd <= radius / Mathf.Max(0.5f, gn.y) + 0.25f
            && Vector3.Angle(Vector3.up, gn) >= slopeIdleMinAngle)
        {
            Vector3 tan = new Vector3(gn.y, -gn.x, 0f).normalized;
            float vt = Vector3.Dot(rb.linearVelocity, tan);
            vt = Mathf.MoveTowards(vt, 0f, Mathf.Max(0.1f, releaseBrake) * Time.fixedDeltaTime);   // ★1024 放手收速度用比較柔的 releaseBrake
            rb.linearVelocity = tan * vt;
            return;
        }

        float target = stillPushing ? _targetPushSpeedX : 0f;
        float current = rb.linearVelocity.x;
        rb.linearVelocity = new Vector3(ApproachPushSpeed(current, target, Time.fixedDeltaTime), rb.linearVelocity.y, 0f);
    }

    /// <summary>朝目標水平速度逼近：加速用 boulderAcceleration，收速度（含反向）用 boulderBraking。</summary>
    private float ApproachPushSpeed(float current, float target, float dt)
    {
        bool speedingUp = Mathf.Abs(target) > Mathf.Abs(current) && (Mathf.Abs(current) < 0.01f || Mathf.Sign(target) == Mathf.Sign(current));
        float rate = speedingUp ? boulderAcceleration : boulderBraking;
        if (rate <= 0f) rate = 10f;
        return Mathf.MoveTowards(current, target, rate * dt);
    }

    /// <summary>
    /// 玩家這一刻想把巨石推到多快（水平，帶正負號）。只是「目標」，實際速度由加速度逼近。
    /// ★0919 只取玩家的水平速度，垂直永遠交給重力：0916 那版連垂直一起抄，玩家一跳巨石就跟著飛。
    /// </summary>
    private float GetPushTargetSpeedX(PlayerMovement pm, Rigidbody playerRb)
    {
        // ★0920 fallback 也要照坡度折算。
        //   玩家在斜坡上是「沿著坡面」走，baseSpeed 6.0 指的是坡面上的速度，
        //   換算成世界水平只有 6 × cos(35°) ≈ 4.91。原本 fallback 直接拿 6.0，
        //   一旦觸發，巨石的目標就比玩家實際水平速度快約 1.1 m/s：
        //   石頭衝到前面 → gap > 1.5 判定沒在推 → 煞車 → 無摩擦往回滑 → 撞回玩家，
        //   正是 0916 上坡抖動的那個迴圈。改成用玩家腳下坡度折算後才當備援值。
        // ★1001 fallback 改用 pm.CommandedHorizontalSpeed（玩家這一幀實際寫進剛體的世界水平速度）。
        //
        // Root Cause：原本是 pm.CurrentMoveInput × pm.BaseSpeed × cos(坡度)。BaseSpeed 固定 6，
        // 完全不理「咬住幾隻狼的等比減速」也不理「狼的沿坡向下拖曳」。
        // 於是只要玩家被石頭頂住、物理把她的實際 vx 吃到 0.1 以下，fallback 就會把巨石的目標
        // 拉回「沒有狼、滿速」的 4.94，巨石突然加速衝開 → gap > 1.5 判定沒在推 → 煞車 →
        // 零摩擦在 34.6° 坡上往回滑 → 撞回玩家，正是 0916 上坡抖動的那個迴圈。
        // 咬 3 隻狼時落差可達 4.0 倍（玩家 1.23 vs fallback 4.94）。
        //
        // 為什麼不用 pm.currentSpeed：那只含「咬住幾隻狼」的等比減速，不含拖曳、不含坡度折算、不含風。
        // CommandedHorizontalSpeed 是 PlayerMovement 自己算完所有因素後寫進剛體的那個值，
        // 語意上就是「她現在真的推得出多快」，而且已經是世界水平方向，不需要再乘 cos。
        float fallbackX = pm.CommandedHorizontalSpeed;

        // 防呆：若該值因故為 0（例如這一幀還沒跑過 Update），退回原本的算法，不要讓巨石整個停住
        if (Mathf.Abs(fallbackX) < 0.0001f)
        {
            fallbackX = pm.CurrentMoveInput * pm.BaseSpeed * GetPlayerSlopeHorizontalFactor(pm);
        }

        float vx = playerRb != null ? playerRb.linearVelocity.x : fallbackX;
        // 玩家被石頭頂住時物理可能把她的速度吃掉，這時退回她的指令速度，免得兩邊都停住推不動
        if (Mathf.Abs(vx) < 0.1f) vx = fallbackX;
        return Mathf.Clamp(vx, -boulderMaxSpeed, boulderMaxSpeed);
    }

    /// <summary>
    /// 玩家腳下坡度把「沿坡速度」折成「世界水平速度」的係數（平地或離地＝1；35° 坡＝0.819）。
    /// 角度範圍跟 PlayerMovement 判定「正在斜坡上走」的條件一致（0.5°～60°），超過就當平地模式。
    /// </summary>
    private static float GetPlayerSlopeHorizontalFactor(PlayerMovement pm)
    {
        if (pm == null || !pm.isGrounded) return 1f;
        float a = pm.GroundSlopeAngle;
        if (a <= 0.5f || a >= 60f) return 1f;
        return Mathf.Cos(a * Mathf.Deg2Rad);
    }

    // ───────── ★1002 玩家↔巨石距離診斷（只印 Log，不改任何數值）─────────
    // 山坡上「人跟石頭看起來隔很遠」還沒有實測證據，所以先不動 Collider。
    // 勾起來後在平地與山坡各推一小段，把 Console 裡的「【推石間距】」貼回來，就能看出接觸點在玩家 Collider 的哪個位置。
    [Header("★1002 診斷")]
    [Tooltip("勾選＝推石時每 0.5 秒印一行：玩家與巨石的 Collider 範圍、中心水平距離、實際接觸點、坡度")]
    public bool debugPushGapLog = false;
    private float _nextPushGapLog = 0f;

    private void LogPushGap(Collision collision, PlayerMovement pm)
    {
        if (Time.time < _nextPushGapLog) return;
        _nextPushGapLog = Time.time + 0.5f;

        Collider pc = collision.collider;
        Bounds pb = pc != null ? pc.bounds : new Bounds();
        Vector3 contact = collision.contactCount > 0 ? collision.GetContact(0).point : Vector3.zero;
        Vector3 normal = collision.contactCount > 0 ? collision.GetContact(0).normal : Vector3.zero;
        SpriteRenderer psr = pm.GetComponentInChildren<SpriteRenderer>();
        string visual = psr != null ? $"玩家外觀範圍 x[{psr.bounds.min.x:F2},{psr.bounds.max.x:F2}] y[{psr.bounds.min.y:F2},{psr.bounds.max.y:F2}]" : "玩家外觀 無";
        float dx = transform.position.x - pm.transform.position.x;
        float dxBounds = transform.position.x - pb.center.x;
        Debug.Log($"【推石間距】坡度 {pm.GroundSlopeAngle:F1}° | 玩家 pivot x={pm.transform.position.x:F2} y={pm.transform.position.y:F2} | " +
                  $"玩家Collider 中心 ({pb.center.x:F2},{pb.center.y:F2}) 寬 {pb.size.x:F2} 高 {pb.size.y:F2} | " +
                  $"巨石 中心 ({transform.position.x:F2},{transform.position.y:F2}) 半徑 {radius:F2} | " +
                  $"中心水平距 pivot {dx:F2} / Collider {dxBounds:F2} | gap(判定用) {Mathf.Abs(dx) - radius:F2} | " +
                  $"接觸點 ({contact.x:F2},{contact.y:F2}) 相對玩家Collider頂部 {(contact.y - pb.max.y):F2} 右緣 {(contact.x - pb.max.x):F2} | 接觸法線 ({normal.x:F2},{normal.y:F2}) | Collider範圍 x[{pb.min.x:F2},{pb.max.x:F2}] y[{pb.min.y:F2},{pb.max.y:F2}] | {visual}");
    }

    private void OnCollisionStay(Collision collision)
    {
        if (collision.gameObject.CompareTag("Player") || collision.gameObject.GetComponentInParent<PlayerMovement>() != null)
        {
            PlayerMovement pm = collision.gameObject.GetComponent<PlayerMovement>();
            if (pm == null) pm = collision.gameObject.GetComponentInParent<PlayerMovement>();
            if (pm != null) { _lastPlayerTouch = pm.transform; _lastPlayerTouchTime = Time.time; }   // ★1012 視覺補償用
            // 編輯器內推石時一律記錄（0.5 秒一行，只在玩家按著前進時），不需要先去 Inspector 勾；打包後不會有
            if ((debugPushGapLog || Application.isEditor) && pm != null && !IsRollingBack && Mathf.Abs(pm.CurrentMoveInput) > 0.05f) LogPushGap(collision, pm);
            if (pm != null && rb != null && !rb.isKinematic)
            {
                // ★1002 失敗下滾中：不登記推石者（玩家推不回去），只把石頭的水平速度傳給玩家，押著她下坡
                if (IsRollingBack)
                {
                    _rollbackPlayerContactTime = Time.time;
                    pm.ApplyExternalSlopePush(new Vector3(rb.linearVelocity.x * Mathf.Max(0.1f, rollbackPlayerCarryMultiplier), 0f, 0f));
                    return;
                }

                // ★0919 人在空中就不算在推：跳起來、從石頭上跳開時，巨石不該跟著動
                // ★1115 要按住 Shift 才推；沒按就記下「被她頂著」（FixedUpdate 不讓她頂走巨石），然後照沒按鍵那樣把巨石的速度傳給她
                bool towardRock = Mathf.Abs(pm.CurrentMoveInput) > 0.05f
                                  && Mathf.Sign(pm.CurrentMoveInput) == Mathf.Sign(transform.position.x - pm.transform.position.x);
                if (towardRock && !pm.BoulderPushKeyHeld) _unheldTouchTime = Time.time;
                if (Mathf.Abs(pm.CurrentMoveInput) > 0.05f && pm.isGrounded && pm.BoulderPushKeyHeld)
                {
                    // ★0920 這裡只登記「玩家想把石頭推到多快」，實際速度統一在 FixedUpdate 用加速度逼近。
                    //   原本在這裡直接指定速度，等於每幀瞬間同步，石頭才會完全沒有重量。
                    Rigidbody playerRb = collision.rigidbody != null ? collision.rigidbody : pm.GetComponent<Rigidbody>();
                    _pusher = pm;
                    _pusherRb = playerRb;
                    _targetPushSpeedX = GetPushTargetSpeedX(pm, playerRb);
                    _lastPushTime = Time.time;
                    _everPushed = true;   // ★1017 推過之後，沒人推時才由 IdleStep 接管（巨石還沒被推過＝照原本，例如剛放下、滾到起點）
                }
                else
                {
                    // 玩家停步/被撞擊時：將巨石水平滾動速度傳遞給主角，讓主角在平地或斜坡夾角順暢滑開，化解互頂死鎖震顫
                    pm.ApplyExternalSlopePush(new Vector3(rb.linearVelocity.x, 0f, 0f));
                }
            }
        }
    }
}

/// <summary>★1018 標記：玩家身上已經有「推石專用圓頭膠囊」（RollingRockVisual.EnsureRoundPushCollider 加的），避免重複加。</summary>
public class RockPushCapsuleTag : MonoBehaviour
{
    public CapsuleCollider capsule;
}
