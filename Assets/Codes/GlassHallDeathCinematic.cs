using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Unity.Cinemachine;

/// <summary>
/// ★1211 玻璃館被書頭怪抓死的演出：
///   爪子打中 → 畫面裡的玻璃從她腳下往外一片片碎掉 → 她、燭台、箱子照重力掉下去（怪物與鏡頭不動）
///   → 畫面安靜一下 → 怪物吼叫、鏡頭跟著震 → 四周壓暗到全黑 → 照原本的流程重生。
///
/// 不改任何機關的狀態：碎玻璃與掉下去的東西都是「替身」，原本的圖只是暫時不畫，
/// 全黑之後打開、刪掉替身，才呼叫重生，所以存檔點前後哪些東西要保留的規則完全照舊。
/// 關掉：ShadowMonsterController 的 deathCinematic 取消打勾（回到原本的原地漸黑）。
/// </summary>
[DefaultExecutionOrder(32000)]   // 最後跑：鏡頭固定與她的位置要蓋過其他腳本
public class GlassHallDeathCinematic : MonoBehaviour
{
    // ── 時間軸（秒，從爪子打中那一刻起算）──
    const float BreakAt = 0.45f;       // 玻璃開始碎
    const float WaveSpeed = 28f;       // 碎裂往外擴散的速度（公尺／秒）
    const float CrackShake = 0.12f;    // 每片碎掉前抖多久
    const float RoarAnimAt = 1.7f;     // 怪物開始做吼叫動作（聲音照動作的時間點出）
    const float RoarShakeSeconds = 2.2f;
    const float FadeAfterRoar = 1.55f; // 吼聲出來多久後開始壓暗
    const float FadeSeconds = 1.15f;

    const float Gravity = 24f;
    const float HerGravity = 13f;      // 她掉得比碎玻璃慢一點，才看得清楚是她掉下去
    const float HerTumble = 85f;       // 墜落時往後翻（度／秒）
    const int MaxShards = 420;

    public static GlassHallDeathCinematic Current { get; private set; }

    class Shard
    {
        public Transform t;
        public Vector3 vel, spin;
        public float start;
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
    Transform _halo;        // 她身後一圈很淡的光，在怪物前面才認得出是她
    SpriteRenderer _haloSr;
    readonly List<Object> _temp = new List<Object>();

    float _t;
    float _breakSoundCooldown;
    int _breakSounds;
    AudioClip _breakClip;

    bool _falling, _fell;
    Vector3 _fallPos;
    Quaternion _fallRot;
    float _fallVel, _fallDrift, _fallAngle;
    Vector3 _fallPivot;     // 翻轉中心（身體中間）相對腳下位置

    bool _roarStarted, _roarSounded;
    float _roarSoundAt = -1f;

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
        Vector3 origin = _player.position;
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
            _breaking.Add(new Breaking { src = sr, whole = whole, at = BreakAt + dist / WaveSpeed });
        }
        _breaking.Sort((a, b) => a.at.CompareTo(b.at));

        foreach (Destructible d in FindObjectsByType<Destructible>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (d.shatterSFX != null && d.GetComponent<GlassShatterFX>() != null) { _breakClip = d.shatterSFX; break; }

        foreach (SpriteRenderer sr in FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            for (Transform t = sr.transform; t != null; t = t.parent)
                if (t.name.EndsWith("提示]")) { _hints.Add(sr); break; }

        BuildOverlay();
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

        if (_t >= BreakAt && !_camFrozen) FreezeCamera();
        if (_t >= BreakAt + CrackShake && !_falling) BeginFall();

        foreach (Breaking b in _breaking)
            if (!b.done && _t >= b.at + CrackShake) Break(b);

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

        if (_falling && _player != null)
        {
            float dt = Time.deltaTime;
            _fallVel -= HerGravity * dt;
            _fallPos.y += _fallVel * dt;
            _fallPos.x += _fallDrift * dt;
            _fallAngle += HerTumble * dt * Mathf.Sign(_fallDrift);
            Quaternion tumble = Quaternion.AngleAxis(-_fallAngle, Vector3.forward);
            Vector3 pos = _fallPos + _fallPivot - tumble * _fallPivot;
            _player.position = pos;
            _player.rotation = tumble * _fallRot;
            Rigidbody rb = _pm.GetComponent<Rigidbody>();
            if (rb != null) { rb.position = pos; rb.rotation = _player.rotation; }

            if (_halo != null)
            {
                _halo.position = _fallPos + _fallPivot + new Vector3(0f, 0f, 1.2f);
                _haloSr.color = new Color(1f, 0.9f, 0.78f, 0.28f * Mathf.Clamp01((_t - BreakAt) / 0.4f));
            }
        }

        if (_camFrozen && _cam != null)
        {
            Vector3 offset = Vector3.zero;
            if (_roarSoundAt >= 0f)
            {
                float u = (_t - _roarSoundAt) / RoarShakeSeconds;
                if (u >= 0f && u < 1f)
                {
                    // 一開始衝上來、之後慢慢收掉
                    float k = Mathf.Clamp01(u / 0.08f) * (1f - u) * (1f - u);
                    float amp = ViewHeight() * 0.016f * k;
                    offset.x = (Mathf.PerlinNoise(_t * 23f, 0.3f) - 0.5f) * 2f * amp;
                    offset.y = (Mathf.PerlinNoise(0.7f, _t * 27f) - 0.5f) * 2f * amp;
                }
            }
            _cam.transform.position = _camHome + offset;
        }
    }

    void FreezeCamera()
    {
        _camFrozen = true;
        _camHome = _cam.transform.position;
        CinemachineBrain brain = _cam.GetComponent<CinemachineBrain>();
        if (brain != null && brain.enabled) { brain.enabled = false; _brain = brain; }
    }

    void BeginFall()
    {
        _falling = _fell = true;
        _fallPos = _player.position;
        _fallRot = _player.rotation;
        _fallVel = 2.5f;   // 地板一碎先被震起來一點點，再往下掉
        _fallDrift = Mathf.Sign(_player.position.x - _monster.transform.position.x) * 1.4f;   // 往遠離怪物的方向飄
        Collider col = _pm.GetComponent<Collider>();
        _fallPivot = col != null ? col.bounds.center - _player.position : Vector3.up;
        _fallPivot.z = 0f;

        // 怪物離鏡頭比她近，原地掉會整個被擋住：挪到怪物前面（鏡頭是正交的，前後挪不會變大小）
        float front = _monster.transform.position.z;
        foreach (Renderer r in _monster.GetComponentsInChildren<Renderer>())
            if (r.enabled && !(r is ParticleSystemRenderer)) front = Mathf.Min(front, r.bounds.min.z);
        if (_cam.orthographic) _fallPos.z = Mathf.Max(front - 1.5f, _cam.transform.position.z + 8f);

        _respawn.BeginCinematicFall();
        BuildHalo();
    }

    void BuildHalo()
    {
        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        Color[] px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f) / size * 2f - 1f, ny = (y + 0.5f) / size * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(nx * nx + ny * ny));
                px[y * size + x] = new Color(1f, 1f, 1f, a * a);
            }
        tex.SetPixels(px);
        tex.Apply();
        Sprite sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size / 7f);   // 直徑 7 公尺
        GameObject go = new GameObject("halo");
        _halo = go.transform;
        _halo.position = _fallPos + _fallPivot + new Vector3(0f, 0f, 1.2f);
        _haloSr = go.AddComponent<SpriteRenderer>();
        _haloSr.sprite = sp;
        _haloSr.color = Color.clear;
        _temp.Add(tex);
        _temp.Add(sp);
        _temp.Add(go);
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

        if (!b.whole && _breakSounds < 5 && _breakSoundCooldown <= 0f)
        {
            _breakSounds++;
            _breakSoundCooldown = 0.11f;
            if (_breakClip != null && AudioManager.Instance != null) AudioManager.Instance.PlaySFX(_breakClip, _breakSounds == 1 ? 1f : 0.6f);
            if (_breakSounds <= 2) PadRumble.PlayExclusive(PadRumble.Settings.glassShatter);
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
            vel = new Vector3(side * Random.Range(0.3f, 1.2f), Random.Range(0.8f, 2.2f), 0f),
            spin = new Vector3(0f, 0f, -side * Random.Range(40f, 110f)),
            start = _t
        });
    }

    void Shatter(SpriteRenderer src)
    {
        Sprite sprite = src.sprite;
        Texture2D tex = sprite.texture;
        Rect rect = sprite.textureRect;
        Bounds bd = src.bounds;
        if (tex == null || bd.size.x <= 0f || bd.size.y <= 0f) return;

        int rows = bd.size.y > bd.size.x ? 7 : 3;
        int cols = Mathf.Clamp(Mathf.RoundToInt(rows * bd.size.x / bd.size.y), 3, 16);
        if (_shards.Count + cols * rows > MaxShards) { cols = Mathf.Max(3, cols / 2); rows = Mathf.Max(2, rows / 2); }
        if (_shards.Count > MaxShards) return;

        Material mat = new Material(src.sharedMaterial) { mainTexture = tex };
        _temp.Add(mat);

        Vector2[,] grid = new Vector2[cols + 1, rows + 1];
        for (int x = 0; x <= cols; x++)
            for (int y = 0; y <= rows; y++)
            {
                float ox = (x > 0 && x < cols) ? Random.Range(-0.4f, 0.4f) / cols : 0f;
                float oy = (y > 0 && y < rows) ? Random.Range(-0.4f, 0.4f) / rows : 0f;
                grid[x, y] = new Vector2((float)x / cols + ox, (float)y / rows + oy);
            }

        Color col = src.color;
        for (int x = 0; x < cols; x++)
            for (int y = 0; y < rows; y++)
            {
                Vector2[] p = { grid[x, y], grid[x, y + 1], grid[x + 1, y + 1], grid[x + 1, y] };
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
                _temp.Add(m);

                GameObject go = new GameObject("shard");
                go.transform.position = new Vector3(bd.min.x + c.x * bd.size.x, bd.min.y + c.y * bd.size.y, bd.center.z);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.sortingLayerID = src.sortingLayerID;
                mr.sortingOrder = src.sortingOrder;
                _temp.Add(go);

                _shards.Add(new Shard
                {
                    t = go.transform,
                    vel = new Vector3((c.x - 0.5f) * Random.Range(1f, 4f) + Random.Range(-0.8f, 0.8f), Random.Range(-1f, 3.5f), 0f),
                    spin = new Vector3(Random.Range(-220f, 220f), Random.Range(-220f, 220f), Random.Range(-180f, 180f)),
                    start = _t + Random.Range(0f, 0.18f)   // 同一片裡的碎塊不是同時鬆開
                });
            }
    }

    void UpdateShards(float dt)
    {
        for (int i = 0; i < _shards.Count; i++)
        {
            Shard s = _shards[i];
            if (s.t == null || _t < s.start) continue;
            s.vel.y -= Gravity * dt;
            s.t.position += s.vel * dt;
            s.t.Rotate(s.spin * dt, Space.World);
        }
    }

    // ── 吼叫 ──

    void UpdateRoar()
    {
        if (!_roarStarted && _t >= RoarAnimAt)
        {
            _roarStarted = true;
            float delay = _monster.BeginDeathRoarAnim();
            _roarSoundAt = _t + delay;
        }
        if (_roarStarted && !_roarSounded && _t >= _roarSoundAt)
        {
            _roarSounded = true;
            _monster.PlayDeathRoarSound();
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
        if (_halo != null) Destroy(_halo.gameObject);
        foreach (Shard s in _shards) if (s.t != null) Destroy(s.t.gameObject);
        _shards.Clear();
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
