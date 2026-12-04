using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ★1204 荒原死亡套件・模組「鳥的影子」（兩個世界的下面）。
/// M 12/4：「鳥群變成黑影在下方世界」。鳥只在下面的白色世界裡，是黑色的影子，跟著她的影子慢慢飛、偶爾低飛掠過，不會傷人
/// （她已經死了，不會再死一次）。圖：Resources/DesertLimbo/bird_shadow.png（沒有就畫一個簡單的鳥形）。沒有眼睛、嘴、爪。
/// 拿掉：DesertLimboBirds.Enabled = false，或刪掉這個檔（下面的世界就只有她的影子）。
/// </summary>
[DisallowMultipleComponent]
public class DesertLimboBirds : MonoBehaviour
{
    public static bool Enabled = true;

    [Range(0, 30)] public int count = 9;
    [Tooltip("鳥影的大小（公尺寬）")]
    public Vector2 sizeRange = new Vector2(0.9f, 1.7f);
    [Tooltip("在下面世界的高度範圍（分界往下幾公尺）")]
    public Vector2 depthRange = new Vector2(1.4f, 6.2f);
    public Color color = new Color(0.04f, 0.04f, 0.05f, 0.9f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot() { DesertDeathKit.AutoInstall(typeof(DesertLimboBirds), () => Enabled); }

    private class Bird
    {
        public Transform t;
        public SpriteRenderer sr;
        public float offset, depth, phase, flap, speed, size, x;
    }

    private DesertLimbo _limbo;
    private readonly List<Bird> _birds = new List<Bird>();
    private Sprite _sprite;
    private Texture2D _tex;
    private GameObject _root;

    private void OnEnable()
    {
        DesertLimbo.Entered += OnEntered;
        DesertLimbo.Exited += OnExited;
        if (DesertLimbo.Active != null) OnEntered(DesertLimbo.Active);
    }

    private void OnDisable()
    {
        DesertLimbo.Entered -= OnEntered;
        DesertLimbo.Exited -= OnExited;
        Teardown();
    }

    private void OnDestroy()
    {
        if (_tex != null) Destroy(_tex);
    }

    private void OnEntered(DesertLimbo limbo)
    {
        if (!Enabled || limbo == null || limbo.Player == null) return;
        Teardown();
        _limbo = limbo;
        if (_sprite == null) _sprite = LoadOrMakeSprite();
        _root = new GameObject("[鳥的影子]");
        _root.transform.SetParent(transform, false);
        System.Random rnd = new System.Random(1204 + Time.frameCount);
        float px = limbo.Player.position.x;
        for (int i = 0; i < count; i++)
        {
            Bird b = new Bird();
            GameObject g = new GameObject("鳥影");
            g.layer = DesertLimbo.LimboLayer;
            g.transform.SetParent(_root.transform, false);
            b.t = g.transform;
            b.sr = g.AddComponent<SpriteRenderer>();
            b.sr.sprite = _sprite;
            b.sr.color = color;
            b.sr.sortingOrder = -45;
            b.offset = -14f + 30f * (float)rnd.NextDouble();
            b.depth = Mathf.Lerp(depthRange.x, depthRange.y, (float)rnd.NextDouble());
            b.phase = 6.283f * (float)rnd.NextDouble();
            b.flap = 5f + 4f * (float)rnd.NextDouble();
            b.speed = 0.6f + 0.8f * (float)rnd.NextDouble();
            b.size = Mathf.Lerp(sizeRange.x, sizeRange.y, (float)rnd.NextDouble());
            b.x = px + b.offset;
            _birds.Add(b);
        }
    }

    private void OnExited(DesertLimbo limbo) { Teardown(); }

    private void Teardown()
    {
        _birds.Clear();
        if (_root != null) Destroy(_root);
        _root = null;
        _limbo = null;
    }

    private void Update()
    {
        if (_limbo == null || _limbo.Player == null || _birds.Count == 0) return;
        float t = Time.time;
        float px = _limbo.Player.position.x;
        float horizon = _limbo.HorizonY;
        float z = _limbo.WorldZ + 6.8f;
        for (int i = 0; i < _birds.Count; i++)
        {
            Bird b = _birds[i];
            if (b.t == null) continue;
            // 跟著她的影子慢慢飛（會落後、會繞），偶爾低飛掠過她的影子
            float wander = Mathf.Sin(t * 0.21f * b.speed + b.phase) * 6f;
            float targetX = px + b.offset + wander;
            float prev = b.x;
            b.x = Mathf.Lerp(b.x, targetX, 1f - Mathf.Exp(-0.9f * b.speed * Time.deltaTime));
            float swoop = Mathf.Max(0f, Mathf.Sin(t * 0.35f * b.speed + b.phase * 1.7f)) ;
            float y = horizon - b.depth + 0.5f * Mathf.Sin(t * 0.9f * b.speed + b.phase) + swoop * swoop * 1.2f;
            b.t.position = new Vector3(b.x, y, z);
            float flap = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(t * b.flap + b.phase));
            b.t.localScale = new Vector3(b.size, b.size * flap, 1f);
            if (Mathf.Abs(b.x - prev) > 0.0005f) b.sr.flipX = b.x < prev;
        }
    }

    private Sprite LoadOrMakeSprite()
    {
        Texture2D t = Resources.Load<Texture2D>(DesertLimbo.ArtFolder + "bird_shadow");
        if (t != null) return Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), t.width);
        const int W = 64, H = 32;
        _tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
        Color32[] px = new Color32[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = (x + 0.5f) / W * 2f - 1f, v = (y + 0.5f) / H;
                float wing = 0.55f - 0.35f * Mathf.Abs(u) + 0.25f * u * u;   // 翅膀
                bool body = Mathf.Abs(u) < 0.12f && v > 0.25f && v < 0.7f;
                bool on = body || (v > wing - 0.12f && v < wing + 0.06f);
                px[y * W + x] = new Color32(255, 255, 255, (byte)(on ? 255 : 0));
            }
        _tex.SetPixels32(px);
        _tex.Apply();
        return Sprite.Create(_tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), W);
    }
}
