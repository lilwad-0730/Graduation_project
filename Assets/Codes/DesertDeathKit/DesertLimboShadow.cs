using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// ★1204 荒原死亡套件・模組「她的影子」（兩個世界的下面）。
/// M 12/4：「主角形象正常，不用變黑，直接在上面的世界往前移動，去到高處，下方世界主角的影子就變大，在平地下方世界的影子就正常」。
/// 做法：兩個世界把她的模型放在圖層 31（DesertLimbo.PlayerLayer）；這裡另開一台小鏡頭只拍這一層，畫到一張貼圖上，
///   下面的白色世界放一張上下顛倒、塗黑的她（世界空間的 RawImage，跟冰晶剪影同一套做法），腳貼著上下兩個世界的分界。
///   站得越高影子越大：大小＝1＋高度÷growPerMeter（站在 3 公尺高約 2 倍）；往上長得快、落地後 0.25 秒縮回原本大小。
/// 拿掉：DesertLimboShadow.Enabled = false，或刪掉這個檔（下面的世界就沒有她的影子）。
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(20010)]   // 兩個世界放好鏡頭之後
public class DesertLimboShadow : MonoBehaviour
{
    public static bool Enabled = true;

    [Tooltip("站高幾公尺影子多 1 倍（3＝站在 3 公尺高，影子 2 倍）")]
    public float growPerMeter = 3f;
    public float maxScale = 2.6f;
    [Tooltip("影子變大／縮回要幾秒")]
    public float growSeconds = 0.12f;
    public float shrinkSeconds = 0.25f;
    public Color shadowColor = new Color(0.03f, 0.03f, 0.04f, 1f);
    [Tooltip("拍她的範圍是她身高的幾倍（正方形）")]
    public float captureHeights = 1.6f;
    public int textureSize = 256;
    [Tooltip("影子在下面世界的排序（背景 -100、鳥影 -45）")]
    public int sortingOrder = -40;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot() { DesertDeathKit.AutoInstall(typeof(DesertLimboShadow), () => Enabled); }

    private DesertLimbo _limbo;
    private Camera _cap;
    private RenderTexture _rt;
    private GameObject _canvasGo;
    private RawImage _img;
    private float _captureSize = 3.6f;
    private float _scale = 1f, _vel;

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

    private void OnEntered(DesertLimbo limbo)
    {
        if (!Enabled || limbo == null || limbo.Player == null) return;
        Teardown();
        _limbo = limbo;

        float h = limbo.PlayerCollider != null ? limbo.PlayerCollider.bounds.size.y : 2f;
        _captureSize = Mathf.Max(2.4f, h * Mathf.Max(1.1f, captureHeights));

        // 拍她的鏡頭（跟冰晶剪影同一套設定：透明背景、不用 HDR、不要後製與陰影）
        _rt = new RenderTexture(textureSize, textureSize, 24, RenderTextureFormat.ARGB32);
        _rt.name = "LimboShadowRT (自動生成)";
        _rt.antiAliasing = 1;
        _rt.Create();
        GameObject cg = new GameObject("[她的影子鏡頭]");
        cg.transform.SetParent(transform, false);
        _cap = cg.AddComponent<Camera>();
        _cap.orthographic = true;
        _cap.orthographicSize = _captureSize * 0.5f;
        _cap.clearFlags = CameraClearFlags.SolidColor;
        _cap.backgroundColor = new Color(0f, 0f, 0f, 0f);
        _cap.cullingMask = 1 << DesertLimbo.PlayerLayer;
        _cap.allowHDR = false;              // HDR 的中間貼圖沒有透明度，影子會變成整片
        _cap.allowMSAA = false;
        _cap.useOcclusionCulling = false;
        _cap.nearClipPlane = 0.1f;
        _cap.farClipPlane = 80f;
        Camera main = limbo.Cam != null ? limbo.Cam : Camera.main;
        _cap.depth = (main != null ? main.depth : 0f) - 1f;
        _cap.targetTexture = _rt;
        UniversalAdditionalCameraData ud = _cap.GetUniversalAdditionalCameraData();
        if (ud != null)
        {
            ud.renderType = CameraRenderType.Base;
            ud.renderPostProcessing = false;
            ud.renderShadows = false;
            ud.antialiasing = AntialiasingMode.None;
            ud.requiresColorOption = CameraOverrideOption.Off;
            ud.requiresDepthOption = CameraOverrideOption.Off;
        }

        // 影子：世界空間的畫布（1×1 公尺），上下顛倒、塗黑
        _canvasGo = new GameObject("[她的影子]");
        _canvasGo.layer = DesertLimbo.LimboLayer;
        _canvasGo.transform.SetParent(transform, false);
        Canvas cv = _canvasGo.AddComponent<Canvas>();
        cv.renderMode = RenderMode.WorldSpace;
        cv.worldCamera = main;
        cv.sortingOrder = sortingOrder;
        RectTransform crt = (RectTransform)_canvasGo.transform;
        crt.sizeDelta = Vector2.one;
        crt.pivot = new Vector2(0.5f, 0.5f);
        GameObject ig = new GameObject("Shadow");
        ig.layer = DesertLimbo.LimboLayer;
        ig.transform.SetParent(_canvasGo.transform, false);
        _img = ig.AddComponent<RawImage>();
        _img.raycastTarget = false;
        _img.texture = _rt;
        _img.uvRect = new Rect(0f, 1f, 1f, -1f);   // 上下顛倒：腳在上、頭朝下
        _img.color = shadowColor;
        RectTransform irt = _img.rectTransform;
        irt.anchorMin = Vector2.zero;
        irt.anchorMax = Vector2.one;
        irt.offsetMin = Vector2.zero;
        irt.offsetMax = Vector2.zero;

        _scale = 1f;
        _vel = 0f;
        Place(true);
        Debug.Log($"🕊️【她的影子】開了（拍 {_captureSize:F1} 公尺見方，圖層 {DesertLimbo.PlayerLayer}）。");
    }

    private void OnExited(DesertLimbo limbo) { Teardown(); }

    private void Teardown()
    {
        if (_cap != null) { _cap.targetTexture = null; Destroy(_cap.gameObject); }
        _cap = null;
        if (_img != null) _img.texture = null;
        _img = null;
        if (_canvasGo != null) Destroy(_canvasGo);
        _canvasGo = null;
        if (_rt != null) { _rt.Release(); Destroy(_rt); }
        _rt = null;
        _limbo = null;
    }

    private void LateUpdate()
    {
        Place(false);
    }

    private void Place(bool snap)
    {
        if (_limbo == null || _cap == null || _canvasGo == null || _limbo.Player == null) return;
        Bounds b = _limbo.PlayerCollider != null ? _limbo.PlayerCollider.bounds : new Bounds(_limbo.Player.position, Vector3.one * 2f);
        float feet = b.min.y;
        float x = b.center.x;
        float horizon = _limbo.HorizonY;
        float z = _limbo.WorldZ;

        // 拍她：方框底邊在腳下一點點、橫向置中
        float half = _captureSize * 0.5f;
        const float below = 0.1f;
        _cap.transform.SetPositionAndRotation(new Vector3(x, feet - below + half, z - 30f), Quaternion.identity);
        _cap.orthographicSize = half;

        // 站多高 → 影子多大（地面＝分界）
        float height = Mathf.Max(0f, feet - horizon);
        float target = Mathf.Min(maxScale, 1f + height / Mathf.Max(0.1f, growPerMeter));
        if (snap) { _scale = target; _vel = 0f; }
        else _scale = Mathf.SmoothDamp(_scale, target, ref _vel, target > _scale ? growSeconds : shrinkSeconds);

        // 影子：腳貼著分界（上緣往下 below×大小 就是腳）、頭朝下
        float size = _captureSize * _scale;
        _canvasGo.transform.SetPositionAndRotation(new Vector3(x, horizon + below * _scale - size * 0.5f, z + 7f), Quaternion.identity);
        _canvasGo.transform.localScale = new Vector3(size, size, 1f);
    }
}
