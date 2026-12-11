using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Unity.Cinemachine;

/// <summary>
/// ★1211 玻璃館被書頭怪抓死的演出：
///   爪子打中、頓一下 → 她沿拋物線被打飛（空氣阻力、身體往後轉）→ 摔在玻璃上彈一下、滑停、仰躺
///   → 躺一下之後玻璃從她身下往外碎（★1211 跟怪物撞碎玻璃同一個樣式）→ 她、燭台、箱子跟碎片一起掉下去
///   → 怪物收爪站定 → 用登場那套吼叫（動作、吼聲、震動）→ 四周壓暗到全黑 → 照原本的流程重生。
///
/// 不改任何機關的狀態：碎玻璃與掉下去的東西都是「替身」，原本的圖只是暫時不畫，
/// 全黑之後打開、刪掉替身，才呼叫重生，所以存檔點前後哪些東西要保留的規則完全照舊。
/// 關掉：ShadowMonsterController 的 deathCinematic 取消打勾（回到原本的原地漸黑）。
/// </summary>
[DefaultExecutionOrder(32000)]   // 最後跑：鏡頭固定與她的位置要蓋過其他腳本
public class GlassHallDeathCinematic : MonoBehaviour
{
    // ── 時間軸（秒，從爪子打中那一刻起算）──
    const float HitStop = 0.08f;       // 打中的瞬間頓一下，力道才出得來

    // ★1211 被打飛改成真的拋物線：一開始最快、空氣阻力讓水平越飛越慢，高度照重力走；
    //   落地彈一下、在玻璃上滑一段停住，身體甩到仰躺時多晃過頭一點再回來。
    const float KnockDistance = 9f;    // 最後停下來的位置離原地最遠幾公尺（要飛出怪物面前；落點下面沒地板就近一點）
    const float KnockApex = 1.7f;      // 飛起來最高比原地高幾公尺
    const float KnockGravity = 30f;    // 被打飛時的重力（比真實大，動作才俐落、不飄）
    const float KnockDrag = 2.4f;      // 水平空氣阻力：越大越「一開始猛、後面急煞」
    const float AirTilt = 66f;         // 落地那一刻身體往後轉到幾度
    const float AirSpinDamp = 1.8f;    // 空中旋轉越轉越慢
    const float LieTilt = 90f;         // 最後仰躺的角度
    const float Bounce = 0.2f;         // 落地反彈係數（0＝黏在地上，1＝彈回一樣高）
    const float BounceKeep = 0.75f;    // 彈第二下時水平速度剩多少
    const float SkidFriction = 9f;     // 在玻璃上滑行的減速度（公尺／秒²），越小滑越遠
    const float LieHold = 0.22f;       // 停住之後躺一下，玻璃才垮

    const float WaveSpeed = 34f;       // 玻璃從她身下往外碎開的速度（公尺／秒）
    const float IdleAfterDrop = 0.25f; // 玻璃垮了多久後怪物收爪站定
    const float RoarAfterDrop = 0.9f;  // 玻璃垮了多久後開始吼叫動作（聲音、震動照動作的時間點出）
    const float FadeAfterRoar = 2.15f; // 吼聲出來多久後開始壓暗（要讓牠把臉轉正吼完）
    const float FadeSeconds = 1.05f;

    const float Gravity = 24f;         // 整個掉下去的燭台、箱子
    const float HerGravity = 15f;      // 跟玻璃碎片（物理重力＋往下的力道）差不多速度，看起來是一起掉
    const float HerMaxFall = 24f;
    const float HerSpinUp = 150f;      // 失去平衡往後翻：轉速慢慢加上去（度／秒²）
    const float HerMaxSpin = 110f;

    // ★1211 玻璃碎法跟怪物撞碎玻璃一樣（MonsterGlassBreaker → Destructible）：同樣的切片密度、不規則度、力道、消失時間
    const int BreakGrid = 6;           // 短邊切幾格（長邊照比例）
    const float BreakJitter = 0.35f;
    const float BreakForce = 2.5f;
    const float BreakDisappear = 2f;
    const int ShardBudget = 1600;      // 畫面裡同時最多幾塊（超過就切粗一點）

    public static GlassHallDeathCinematic Current { get; private set; }

    class Shard
    {
        public Transform t;
        public Vector3 vel, spin;
        public float start;     // 鬆開（開始掉）的時間；在這之前只是裂著、微微抖
        public Vector3 home;
        public Quaternion homeRot;
    }

    class Breaking
    {
        public SpriteRenderer src;
        public float at;
        public bool whole;     // true＝整個掉下去（燭台、箱子），false＝碎成片
        public bool done;
    }

    ShadowMonsterController _monster;
    PlayerMovement _pm;
    PlayerRespawnSystem _respawn;
    Transform _player;
    Camera _cam;
    Behaviour _brain;
    Vector3 _camHome;
    bool _camFrozen;

    readonly List<Breaking> _breaking = new List<Breaking>();
    readonly List<Shard> _shards = new List<Shard>();
    readonly List<Renderer> _hidden = new List<Renderer>();
    readonly List<Light> _lightsOff = new List<Light>();
    readonly List<Renderer> _hints = new List<Renderer>();   // 物件上方的按鍵提示（它們自己管開關，演出時只要壓住）
    Light _herLight;        // 跟著她的一盞小燈，在怪物前面才認得出是她
    readonly List<Object> _temp = new List<Object>();

    float _t;
    float _breakSoundCooldown;
    int _breakSounds;
    AudioClip _breakClip;
    readonly List<GameObject> _shatterRoots = new List<GameObject>();
    int _shardCount;

    bool _falling, _fell;
    Vector3 _knockFrom, _knockTo;
    float _knockDir = 1f;

    // ★1211 被打飛的軌跡（PlanKnock 算好，MoveHer 照著走）
    float _v0x, _v0y, _drop;       // 起飛速度、仰躺時身體中心比站著低多少
    float _airT, _hopT, _skidT;    // 空中、彈一下、滑行各多久
    float _touchX, _hopX;          // 落地點、彈完那一點離原地多遠
    float _vTouchX, _vHopY, _vSkidX;
    float _landAt, _restAt, _dropAt, _idleAt, _roarAt;

    // ★1211 躺在玻璃上要貼地：她的根物件在身體中間（不在腳底），不能用「身體中心往下挪一點」去猜。
    //   改成量她模型實際的點：任何角度下最低的那一點，擺到地板表面（再保留她站著時腳底和地板的那點差距）。
    Vector3[] _bodyPts;     // 模型頂點（抽樣）相對於翻轉中心的位置，量的是被打中那一刻的姿勢
    float _standGap;        // 站著時：最低點 − 地板（站著看起來是對的，躺下維持一樣的關係）
    float _floorRest = float.NaN;
    Vector3 _fallPos;
    Quaternion _fallRot;
    float _fallVel, _fallDrift, _fallAngle, _fallSpin;
    Vector3 _fallPivot;     // 翻轉中心（身體中間）相對腳下位置

    bool _idled, _roarStarted;
    float _roarStartAt, _roarSoundAt = -1f;

    Image _vignette, _black;
    bool _handedOff;

    /// <summary>開始演出。回傳 false＝沒辦法演（缺玩家、鏡頭或重生系統），呼叫端照原本的方式重生。</summary>
    public static bool TryPlay(ShadowMonsterController monster, PlayerMovement pm, PlayerRespawnSystem respawn)
    {
        if (Current != null) return true;   // 已經在演：不要再重生一次
        Camera cam = Camera.main;
        if (pm != null && pm.GetComponent<PlayerRespawnSystem>() != null) respawn = pm.GetComponent<PlayerRespawnSystem>();   // 要用掛在她身上的那一個
        if (monster == null || pm == null || respawn == null || cam == null || PlayerRespawnSystem.IsAnyRespawning) return false;

        GlassHallDeathCinematic c = new GameObject("[玻璃館死亡演出]").AddComponent<GlassHallDeathCinematic>();
        c._monster = monster;
        c._pm = pm;
        c._respawn = respawn;
        c._player = pm.transform;
        c._cam = cam;
        Current = c;
        try { c.Prepare(); }
        catch (System.Exception e)
        {
            Debug.LogWarning("【玻璃館死亡演出】開始失敗，改走原本的重生：" + e);
            c.Restore();
            Current = null;
            Destroy(c.gameObject);
            return false;
        }
        return true;
    }

    void Prepare()
    {
        PlanKnock();
        Vector3 origin = _knockTo;   // 裂痕從她摔下去的地方往外擴散
        foreach (SpriteRenderer sr in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
        {
            if (sr == null || !sr.enabled || sr.sprite == null || sr.color.a < 0.03f) continue;
            if (sr.transform.IsChildOf(_player) || sr.transform.IsChildOf(_monster.transform)) continue;
            if (!OnScreen(sr.bounds)) continue;
            bool whole = sr.GetComponent<CandleCollectible>() != null || sr.GetComponent<MirrorCrate>() != null
                         || sr.name.StartsWith("spritesheet-table");
            if (!whole && !IsGlass(sr)) continue;

            Vector3 near = sr.bounds.ClosestPoint(new Vector3(origin.x, origin.y, sr.bounds.center.z));
            float dist = Vector2.Distance(near, origin);
            _breaking.Add(new Breaking { src = sr, whole = whole, at = _dropAt + dist / WaveSpeed });
        }
        _breaking.Sort((a, b) => a.at.CompareTo(b.at));

        foreach (Destructible d in FindObjectsByType<Destructible>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (d.shatterSFX != null && d.GetComponent<GlassShatterFX>() != null) { _breakClip = d.shatterSFX; break; }

        foreach (SpriteRenderer sr in FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            for (Transform t = sr.transform; t != null; t = t.parent)
                if (t.name.EndsWith("提示]")) { _hints.Add(sr); break; }

        BuildOverlay();
        FreezeCamera();
        BeginKnock();
        Debug.Log("💥【玻璃館死亡演出】開始：畫面裡有 " + _breaking.Count + " 個東西會碎／掉下去");
    }

    static bool IsGlass(SpriteRenderer sr)
    {
        if (sr.GetComponent<GlassShatterFX>() != null || sr.GetComponent<AtmosphericCrackFloor>() != null
            || sr.GetComponent<BreakableGlassFloor>() != null || sr.GetComponent<Destructible>() != null) return true;
        string n = sr.name.ToLowerInvariant();
        return n.StartsWith("glass floor") || n.StartsWith("glass platform") || n.StartsWith("glass wall") || n.StartsWith("mirror wall");
    }

    bool OnScreen(Bounds b)
    {
        Vector3 a = _cam.WorldToViewportPoint(b.min);
        Vector3 z = _cam.WorldToViewportPoint(b.max);
        if (a.z < 0f && z.z < 0f) return false;
        return Mathf.Max(a.x, z.x) > -0.1f && Mathf.Min(a.x, z.x) < 1.1f && Mathf.Max(a.y, z.y) > -0.1f && Mathf.Min(a.y, z.y) < 1.1f;
    }

    float ViewHeight()
    {
        if (_cam.orthographic) return _cam.orthographicSize * 2f;
        float d = Mathf.Abs(_cam.transform.position.z - _player.position.z);
        return 2f * d * Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
    }

    void Update()
    {
        if (_handedOff) return;
        // 演到一半被別的原因重生了：收乾淨就好
        if (PlayerRespawnSystem.IsAnyRespawning) { Restore(); Destroy(gameObject); return; }

        float dt = Time.deltaTime;
        _t += dt;
        _breakSoundCooldown -= dt;

        if (_t >= _landAt && !_landed) Land();
        if (_t >= _dropAt && !_falling) BeginDrop();

        foreach (Breaking b in _breaking)
            if (!b.done && _t >= b.at) Break(b);

        UpdateShards(dt);
        UpdateRoar();
        UpdateFade();
    }

    void LateUpdate()
    {
        if (_handedOff) return;
        // 其他腳本可能每幀把圖打開（燭光、閃爍），這裡壓住
        for (int i = 0; i < _hidden.Count; i++) if (_hidden[i] != null) _hidden[i].enabled = false;
        for (int i = 0; i < _hints.Count; i++) if (_hints[i] != null) _hints[i].enabled = false;

        if (_fell && _player != null) MoveHer();

        if (_camFrozen && _cam != null) _cam.transform.position = _camHome;
    }

    void FreezeCamera()
    {
        _camFrozen = true;
        _camHome = _cam.transform.position;
        CinemachineBrain brain = _cam.GetComponent<CinemachineBrain>();
        if (brain != null && brain.enabled) { brain.enabled = false; _brain = brain; }
    }

    /// <summary>
    /// 算她會被打到哪裡、怎麼飛：往遠離怪物的方向，落地點和滑停的地方下面都要有地板（沒有就飛近一點）。
    /// ★1211 軌跡是解出來的：先定最高點 → 空中時間；再反推起飛的水平速度，讓「落地＋彈一下＋滑行」剛好停在選好的位置。
    /// </summary>
    void PlanKnock()
    {
        Vector3 from = _player.position;
        _knockDir = from.x >= _monster.transform.position.x ? 1f : -1f;
        Collider col = _pm.GetComponent<Collider>();
        _fallPivot = col != null ? col.bounds.center - _player.position : Vector3.up;
        _fallPivot.z = 0f;
        _knockFrom = from;

        SampleBody(col);
        float feetY = col != null ? col.bounds.min.y : from.y - 1f;
        float floorStart = FloorY(from.x, feetY);
        _standGap = Mathf.Clamp(from.y + _fallPivot.y + MinRel(0f) - floorStart, -0.3f, 0.3f);

        // 先用起點的地板高度解一次，選好落點後換成落點的地板高度再解一次（兩邊地板高度不同時，落地才不會差一截）
        _v0y = Mathf.Sqrt(2f * KnockGravity * KnockApex);
        _floorRest = floorStart;
        float rest = PickRest(from);
        _floorRest = FloorY(from.x + _knockDir * rest, feetY);
        rest = PickRest(from);

        _knockTo = from + Along(rest);
        _landAt = HitStop + _airT;
        _restAt = _landAt + _hopT + _skidT;
        _dropAt = _restAt + LieHold;
        _idleAt = _dropAt + IdleAfterDrop;
        _roarAt = _dropAt + RoarAfterDrop;
    }

    Vector3 Along(float d) { return new Vector3(_knockDir * d, 0f, 0f); }

    /// <summary>照目前的地板高度算空中時間，再找最遠、而且落地點和停的地方都有地板的距離。</summary>
    float PickRest(Vector3 from)
    {
        _drop = -LieY(AirTilt);   // 落地那一刻（轉到 AirTilt）身體要比起飛時低多少
        _airT = (_v0y + Mathf.Sqrt(Mathf.Max(0f, _v0y * _v0y + 2f * KnockGravity * _drop))) / KnockGravity;
        for (float d = KnockDistance; d > 1.2f; d -= 0.4f)
        {
            float r = SolveKnock(d);
            if (HasFloor(from + Along(_touchX)) && HasFloor(from + Along(r))) return r;
        }
        return SolveKnock(1.2f);   // 附近都沒地板：只退一小步
    }

    /// <summary>身體轉了 angle 度、最低點剛好貼在落點地板上時，_fallPos.y 要比起飛時高多少（通常是負的）。</summary>
    float LieY(float angle)
    {
        float centerY = _floorRest + _standGap - MinRel(angle);
        return centerY - _fallPivot.y - _knockFrom.y;
    }

    /// <summary>身體繞翻轉中心轉 angle 度之後，最低的那一點比翻轉中心低多少（負值）。</summary>
    float MinRel(float angle)
    {
        Quaternion q = Quaternion.AngleAxis(-angle * _knockDir, Vector3.forward);
        if (_bodyPts == null || _bodyPts.Length == 0) return (q * new Vector3(0f, -1f, 0f)).y;
        float min = float.PositiveInfinity;
        for (int i = 0; i < _bodyPts.Length; i++) min = Mathf.Min(min, (q * _bodyPts[i]).y);
        return min;
    }

    /// <summary>腳底附近往下找地板表面（她自己、怪物、觸發區不算）。找不到就用 fallback。</summary>
    float FloorY(float x, float fallback)
    {
        float best = float.NegativeInfinity;
        Vector3 o = new Vector3(x, fallback + 1f, _player.position.z);
        foreach (RaycastHit h in Physics.RaycastAll(o, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(_player) || h.collider.transform.IsChildOf(_monster.transform)) continue;
            best = Mathf.Max(best, h.point.y);
        }
        return float.IsNegativeInfinity(best) ? fallback : best;
    }

    /// <summary>把她模型（SkinnedMeshRenderer）目前的姿勢烘成頂點，抽樣存下相對翻轉中心的位置。</summary>
    void SampleBody(Collider col)
    {
        Vector3 c = _player.position + _fallPivot;
        List<Vector3> pts = new List<Vector3>();
        foreach (SkinnedMeshRenderer smr in _player.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (smr == null || !smr.enabled || smr.sharedMesh == null) continue;
            Mesh m = new Mesh();
            smr.BakeMesh(m);
            Vector3[] v = m.vertices;
            Destroy(m);
            if (v.Length == 0) continue;
            // BakeMesh 的頂點有沒有含縮放，各版本說法不一：兩種換算都試，挑跟畫面上外框高度比較吻合的那個
            Matrix4x4 a = smr.transform.localToWorldMatrix;
            Matrix4x4 b = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
            float target = smr.bounds.size.y;
            Matrix4x4 use = Mathf.Abs(HeightOf(v, a) - target) <= Mathf.Abs(HeightOf(v, b) - target) ? a : b;
            int step = Mathf.Max(1, v.Length / 2000);
            for (int i = 0; i < v.Length; i += step) pts.Add(use.MultiplyPoint3x4(v[i]) - c);
        }
        if (pts.Count == 0 && col != null)
        {
            // 沒有模型可量：用碰撞盒的四個角（只是備案）
            Bounds bd = col.bounds;
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sy in new[] { -1f, 1f })
                    pts.Add(new Vector3(bd.center.x + sx * bd.extents.x * 0.35f, bd.center.y + sy * bd.extents.y, c.z) - c);
        }
        _bodyPts = pts.ToArray();
    }

    static float HeightOf(Vector3[] v, Matrix4x4 m)
    {
        float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
        int step = Mathf.Max(1, v.Length / 500);
        for (int i = 0; i < v.Length; i += step) { float y = m.MultiplyPoint3x4(v[i]).y; lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y); }
        return hi - lo;
    }

    /// <summary>找落地點，讓最後停下來的地方離原地 rest 公尺（停的位置跟落地點成正比遞增，二分搜尋就好）。回傳實際停的距離。</summary>
    float SolveKnock(float rest)
    {
        float lo = 0f, hi = rest;
        for (int i = 0; i < 24; i++)
        {
            float m = (lo + hi) * 0.5f;
            if (RestFromTouch(m) > rest) hi = m; else lo = m;
        }
        return RestFromTouch(lo);
    }

    /// <summary>落地點在 touch 公尺時：算出起飛速度、落地速度、彈跳和滑行，回傳停下來的位置。</summary>
    float RestFromTouch(float touch)
    {
        float k = KnockDrag, g = KnockGravity;
        _touchX = touch;
        _v0x = touch * k / (1f - Mathf.Exp(-k * _airT));      // 有空氣阻力時，要飛 touch 公尺需要的起飛速度
        _vTouchX = _v0x * Mathf.Exp(-k * _airT);
        float vyTouch = _v0y - g * _airT;                      // 落地時往下的速度（負的）
        _vHopY = Bounce * -vyTouch;
        _hopT = 2f * _vHopY / g;
        _hopX = touch + _vTouchX / k * (1f - Mathf.Exp(-k * _hopT));
        _vSkidX = _vTouchX * Mathf.Exp(-k * _hopT) * BounceKeep;
        _skidT = _vSkidX / SkidFriction;
        return _hopX + _vSkidX * _vSkidX / (2f * SkidFriction);
    }

    bool HasFloor(Vector3 feet)
    {
        foreach (RaycastHit h in Physics.RaycastAll(feet + Vector3.up * 1.5f, Vector3.down, 3.5f, ~0, QueryTriggerInteraction.Ignore))
            if (!h.collider.transform.IsChildOf(_player) && !h.collider.transform.IsChildOf(_monster.transform)) return true;
        return false;
    }

    void BeginKnock()
    {
        _fell = true;
        _fallRot = _player.rotation;

        // 怪物離鏡頭比她近，原地掉會整個被擋住：挪到怪物前面（鏡頭是正交的，前後挪不會變大小）
        float front = _monster.transform.position.z;
        foreach (Renderer r in _monster.GetComponentsInChildren<Renderer>())
            if (r.enabled && !(r is ParticleSystemRenderer)) front = Mathf.Min(front, r.bounds.min.z);
        if (_cam.orthographic) _knockFrom.z = _knockTo.z = Mathf.Max(front - 1.5f, _cam.transform.position.z + 8f);
        _fallPos = _knockFrom;

        _respawn.BeginCinematicFall();

        GameObject go = new GameObject("herLight");
        _herLight = go.AddComponent<Light>();
        _herLight.type = LightType.Point;
        _herLight.color = new Color(1f, 0.9f, 0.78f);
        _herLight.range = 5f;
        _herLight.intensity = 3.2f;
        _temp.Add(go);

        if (ScreenFeedbackManager.Instance != null) ScreenFeedbackManager.Instance.TriggerShake(0.35f, 0.85f);
    }

    /// <summary>她這一幀在哪：被打飛的弧線 → 摔在裂開的玻璃上 → 地板垮了往下掉。</summary>
    void MoveHer()
    {
        float dt = Time.deltaTime;
        if (_falling)
        {
            _fallVel = Mathf.Max(_fallVel - HerGravity * dt, -HerMaxFall);
            _fallPos.y += _fallVel * dt;
            _fallPos.x += _fallDrift * dt;
            _fallSpin = Mathf.Min(_fallSpin + HerSpinUp * dt, HerMaxSpin);
            _fallAngle += _fallSpin * dt;
        }
        else
        {
            float tau = _t - HitStop;
            float x, y, a;
            if (tau <= 0f) { x = 0f; y = 0f; a = 0f; }          // 打中頓一下
            else if (tau < _airT)
            {
                // 空中：水平有空氣阻力（指數減速），高度是拋物線；身體往後轉，越轉越慢
                x = _v0x / KnockDrag * (1f - Mathf.Exp(-KnockDrag * tau));
                y = _v0y * tau - 0.5f * KnockGravity * tau * tau;
                a = AirTilt * (1f - Mathf.Exp(-AirSpinDamp * tau)) / (1f - Mathf.Exp(-AirSpinDamp * _airT));
            }
            else
            {
                // 落地：彈一下 → 在玻璃上滑停；身體甩到仰躺，多晃過頭一點再回來（阻尼彈簧）
                float s = tau - _airT;
                a = LieTilt - (LieTilt - AirTilt) * Mathf.Exp(-10f * s) * Mathf.Cos(16f * s);
                y = LieY(a);   // ★1211 照這一幀的角度，讓身體最低點貼在玻璃上（不會浮起來）
                if (s < _hopT)
                {
                    x = _touchX + _vTouchX / KnockDrag * (1f - Mathf.Exp(-KnockDrag * s));
                    y += _vHopY * s - 0.5f * KnockGravity * s * s;
                }
                else
                {
                    float u = Mathf.Min(s - _hopT, _skidT);
                    x = _hopX + _vSkidX * u - 0.5f * SkidFriction * u * u;
                }
            }
            _fallPos = _knockFrom + new Vector3(_knockDir * x, y, 0f);
            _fallAngle = a;
        }
        Pose();
    }

    void Pose()
    {
        // 往右飛就順時針仰、往左飛就逆時針仰
        Quaternion tumble = Quaternion.AngleAxis(-_fallAngle * _knockDir, Vector3.forward);
        Vector3 pos = _fallPos + _fallPivot - tumble * _fallPivot;
        _player.position = pos;
        _player.rotation = tumble * _fallRot;
        Rigidbody rb = _pm.GetComponent<Rigidbody>();
        if (rb != null) { rb.position = pos; rb.rotation = _player.rotation; }
        if (_herLight != null) _herLight.transform.position = _fallPos + _fallPivot + new Vector3(-0.6f, 1.2f, -2.5f);
    }

    bool _landed;
    void Land()
    {
        _landed = true;
        if (ScreenFeedbackManager.Instance != null) ScreenFeedbackManager.Instance.TriggerShake(0.22f, 0.5f);
        PadRumble.PlayExclusive(PadRumble.Settings.hardLanding);   // ★1211 這下只是摔在玻璃上，玻璃要等她躺停才碎
    }

    void BeginDrop()
    {
        _falling = true;
        // _fallPos 維持她躺停的位置（MoveHer 上一幀算好的）
        _fallVel = -1f;    // 腳下一空就往下掉，跟碎片一起
        _fallSpin = 0f;
        _fallDrift = 0f;   // 已經滑停了，沒有餘勢

        // 垮掉的那一下
        if (_breakClip != null && AudioManager.Instance != null) AudioManager.Instance.PlaySFX(_breakClip, 1f);
        PadRumble.PlayExclusive(PadRumble.Settings.glassShatter);
    }

    // ── 碎裂 ──

    void Break(Breaking b)
    {
        b.done = true;
        SpriteRenderer src = b.src;
        if (src == null || !src.enabled) return;

        if (b.whole) DropWhole(src);
        else Shatter(src);

        Hide(src);
        foreach (Renderer r in src.GetComponentsInChildren<Renderer>())
            if (r != src && r.enabled) Hide(r);
        foreach (Light l in src.GetComponentsInChildren<Light>())
            if (l.enabled) { l.enabled = false; _lightsOff.Add(l); }

        if (!b.whole && _breakSounds < 4 && _breakSoundCooldown <= 0f)
        {
            _breakSounds++;
            _breakSoundCooldown = 0.16f;
            if (_breakClip != null && AudioManager.Instance != null) AudioManager.Instance.PlaySFX(_breakClip, _breakSounds == 1 ? 0.5f : 0.35f);
        }
    }

    void Hide(Renderer r)
    {
        r.enabled = false;
        _hidden.Add(r);
    }

    void DropWhole(SpriteRenderer src)
    {
        GameObject go = new GameObject(src.name + "_falling");
        go.transform.position = src.bounds.center;
        GameObject img = new GameObject("img");
        img.transform.SetPositionAndRotation(src.transform.position, src.transform.rotation);
        img.transform.localScale = src.transform.lossyScale;
        img.transform.SetParent(go.transform, true);
        SpriteRenderer sr = img.AddComponent<SpriteRenderer>();
        sr.sprite = src.sprite;
        sr.flipX = src.flipX;
        sr.flipY = src.flipY;
        sr.color = src.color;
        sr.sharedMaterial = src.sharedMaterial;
        sr.sortingLayerID = src.sortingLayerID;
        sr.sortingOrder = src.sortingOrder;
        _temp.Add(go);
        float side = Mathf.Sign(src.bounds.center.x - _player.position.x);
        _shards.Add(new Shard
        {
            t = go.transform,
            vel = new Vector3(side * Random.Range(0.2f, 0.8f), 0f, 0f),
            spin = new Vector3(0f, 0f, -side * Random.Range(30f, 80f)),
            start = _t + Random.Range(0.02f, 0.1f),   // 腳下的玻璃碎了它就跟著掉
            home = go.transform.position,
            homeRot = go.transform.rotation
        });
    }

    /// <summary>
    /// ★1211 跟怪物撞碎玻璃同一個樣式（Destructible.ShatterSpriteToMicroGlassQuads ＋ ShatteredObject）：
    ///   依長寬比切成細小不規則四邊形、每塊是真的剛體自由落下＋自轉，2 秒後縮小消失。
    ///   這裡另外做一份替身碎片，不去動原本玻璃身上的 Destructible（不然機關狀態會被改掉）。
    /// </summary>
    void Shatter(SpriteRenderer src)
    {
        Sprite sprite = src.sprite;
        Texture2D tex = sprite.texture;
        Rect rect = sprite.textureRect;
        Bounds bd = src.bounds;
        if (tex == null || bd.size.x <= 0f || bd.size.y <= 0f) return;

        int rows = BreakGrid;
        int cols = Mathf.Clamp(Mathf.RoundToInt(rows * Mathf.Max(0.1f, bd.size.x / Mathf.Max(0.01f, bd.size.y))), 6, 60);
        if (_shardCount + rows * cols > ShardBudget)
        {
            // 畫面裡碎片太多：遠的這幾片切粗一點（波是由近往遠，近的那幾片一定是完整密度）
            rows = 3;
            cols = Mathf.Clamp(cols / 3, 3, 20);
        }
        _shardCount += rows * cols;

        Material mat = new Material(src.sharedMaterial) { mainTexture = tex };
        _temp.Add(mat);

        GameObject root = new GameObject(src.name + "_死亡演出碎片");
        root.transform.position = bd.center;
        _shatterRoots.Add(root);

        Vector2[,] grid = new Vector2[cols + 1, rows + 1];
        for (int x = 0; x <= cols; x++)
            for (int y = 0; y <= rows; y++)
            {
                float ox = (x > 0 && x < cols) ? Random.Range(-BreakJitter, BreakJitter) / cols : 0f;
                float oy = (y > 0 && y < rows) ? Random.Range(-BreakJitter, BreakJitter) / rows : 0f;
                grid[x, y] = new Vector2(Mathf.Clamp01((float)x / cols + ox), Mathf.Clamp01((float)y / rows + oy));
            }

        Color col = src.color;
        for (int x = 0; x < cols; x++)
            for (int y = 0; y < rows; y++)
            {
                Vector2[] p = { grid[x, y], grid[x + 1, y], grid[x + 1, y + 1], grid[x, y + 1] };
                Vector2 c = (p[0] + p[1] + p[2] + p[3]) * 0.25f;
                Vector3[] v = new Vector3[4];
                Vector2[] uv = new Vector2[4];
                for (int i = 0; i < 4; i++)
                {
                    v[i] = new Vector3((p[i].x - c.x) * bd.size.x, (p[i].y - c.y) * bd.size.y, 0f);
                    float u = src.flipX ? 1f - p[i].x : p[i].x;
                    uv[i] = new Vector2((rect.x + u * rect.width) / tex.width, (rect.y + p[i].y * rect.height) / tex.height);
                }
                Mesh m = new Mesh { vertices = v, uv = uv, triangles = new[] { 0, 1, 2, 0, 2, 3 }, colors = new[] { col, col, col, col } };
                m.RecalculateNormals();
                m.RecalculateBounds();
                _temp.Add(m);

                GameObject go = new GameObject("shard");
                go.transform.SetParent(root.transform);
                go.transform.position = new Vector3(bd.min.x + c.x * bd.size.x, bd.min.y + c.y * bd.size.y, bd.center.z + Random.Range(-0.02f, 0.02f));
                go.AddComponent<MeshFilter>().sharedMesh = m;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.sortingLayerID = src.sortingLayerID;
                mr.sortingOrder = src.sortingOrder + 1;

                go.AddComponent<BoxCollider>().isTrigger = true;
                Rigidbody rb = go.AddComponent<Rigidbody>();
                rb.useGravity = true;
                rb.constraints = RigidbodyConstraints.FreezePositionZ;
                Vector3 fall = new Vector3(Random.Range(-0.2f, 0.2f), Random.Range(-0.8f, -0.2f), 0f);
                rb.AddForce(fall * (BreakForce * Random.Range(0.5f, 1f)), ForceMode.Impulse);
                rb.AddTorque(Random.insideUnitSphere * Random.Range(2f, 6f), ForceMode.Impulse);
            }

        // 跟怪物撞碎時一樣：再給一次往四周散開的力道，2 秒後縮小消失、自己刪掉
        ShatteredObject so = root.AddComponent<ShatteredObject>();
        so.disappearDelay = BreakDisappear;
        so.explosionForce = BreakForce;
    }

    void UpdateShards(float dt)
    {
        for (int i = 0; i < _shards.Count; i++)
        {
            Shard s = _shards[i];
            if (s.t == null) continue;
            if (_t < s.start) continue;   // 燭台、箱子：腳下的玻璃碎了才開始掉
            s.vel.y -= Gravity * dt;
            s.t.position += s.vel * dt;
            s.t.Rotate(s.spin * dt, Space.World);
        }
    }

    // ── 吼叫 ──

    void UpdateRoar()
    {
        if (!_idled && _t >= _idleAt)
        {
            _idled = true;
            _monster.BeginDeathIdle();
        }
        if (!_roarStarted && _t >= _roarAt)
        {
            _roarStarted = true;
            _roarStartAt = _t;
            _monster.BeginDeathRoarAnim();
        }
        if (_roarStarted && _roarSoundAt < 0f && _monster.DeathRoarReady(_t - _roarStartAt))
        {
            _roarSoundAt = _t;
            _monster.PlayDeathRoarFx();
        }
    }

    // ── 轉場 ──

    void UpdateFade()
    {
        if (_roarSoundAt < 0f) return;
        float u = Mathf.Clamp01((_t - _roarSoundAt - FadeAfterRoar) / FadeSeconds);
        if (u <= 0f) return;
        Color c = _respawn.CurrentAbyssColor;
        // 先從四周壓暗，最後整個蓋滿
        _vignette.color = new Color(c.r, c.g, c.b, Mathf.SmoothStep(0f, 1f, u * 1.6f));
        _black.color = new Color(c.r, c.g, c.b, Mathf.SmoothStep(0f, 1f, (u - 0.3f) / 0.7f));
        if (u >= 1f) StartCoroutine(HandOff());
    }

    /// <summary>全黑了：先把場景原樣放回去，再走原本的重生；等重生自己的黑幕蓋滿才拿掉這層。</summary>
    System.Collections.IEnumerator HandOff()
    {
        if (_handedOff) yield break;
        _handedOff = true;
        Restore();

        _respawn.TriggerRespawn();
        if (_pm != null) _pm.isCutsceneFrozen = false;   // 跟原本抓到人之後的順序一樣
        yield return new WaitForSecondsRealtime(_respawn.fadeDuration + 0.15f);
        if (_vignette != null) _vignette.enabled = false;
        if (_black != null) _black.enabled = false;

        yield return new WaitForSecondsRealtime(Mathf.Max(0f, 1.5f - _respawn.fadeDuration - 0.15f));
        if (_monster != null) _monster.ResetToInitialState();
        Destroy(gameObject);
    }

    void BuildOverlay()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;

        const int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        Color[] px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f) / size * 2f - 1f, ny = (y + 0.5f) / size * 2f - 1f;
                float a = Mathf.Clamp01((Mathf.Sqrt(nx * nx + ny * ny) - 0.2f) / 0.95f);
                px[y * size + x] = new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
            }
        tex.SetPixels(px);
        tex.Apply();
        Sprite sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        _temp.Add(tex);
        _temp.Add(sp);

        _vignette = MakeLayer("vignette", sp);
        _black = MakeLayer("black", null);
    }

    Image MakeLayer(string name, Sprite sprite)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(transform, false);
        Image img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.color = Color.clear;
        img.raycastTarget = false;
        RectTransform r = img.rectTransform;
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
        return img;
    }

    // ── 收尾 ──

    bool _restored;
    void Restore()
    {
        if (_restored) return;
        _restored = true;
        _falling = false;
        if (_fell && _player != null)
        {
            _player.rotation = _fallRot;
            Rigidbody rb = _pm != null ? _pm.GetComponent<Rigidbody>() : null;
            if (rb != null) rb.rotation = _fallRot;
        }
        foreach (Renderer r in _hidden) if (r != null) r.enabled = true;
        foreach (Light l in _lightsOff) if (l != null) l.enabled = true;
        _hidden.Clear();
        _lightsOff.Clear();
        _hints.Clear();
        if (_herLight != null) Destroy(_herLight.gameObject);
        foreach (Shard s in _shards) if (s.t != null) Destroy(s.t.gameObject);
        _shards.Clear();
        foreach (GameObject g in _shatterRoots) if (g != null) Destroy(g);
        _shatterRoots.Clear();
        if (_camFrozen && _cam != null) _cam.transform.position = _camHome;
        _camFrozen = false;
        if (_brain != null) _brain.enabled = true;
        _brain = null;
    }

    void OnDestroy()
    {
        Restore();
        foreach (Object o in _temp) if (o != null) Destroy(o);
        _temp.Clear();
        if (Current == this) Current = null;
    }
}
