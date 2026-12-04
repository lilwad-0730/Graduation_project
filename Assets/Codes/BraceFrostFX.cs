using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// ★0905 硬撐的「表現」（不是代價）：按住 ⬇/S 石化時，畫面邊緣慢慢結一層淡淡的霜；放開就退掉。
/// 被動石化（風暴盒裡僵住）也結霜，而且更重一點——她不是選擇不動，是動不了。
/// Celeste 第四章的呼吸：撐＝閉氣、放開＝吐氣。純表現，不影響任何判定；沒有閉氣上限（被動石化三次死亡已經是代價）。
/// 顏色是骨白，不用冷藍——冷藍在本作是「他」的顏色（GDD §11）。
/// 由 DesertBeatDirector 自動生成；Canvas 排序 500，壓在提示條（9000）與文字卡（10000）底下。
///
/// ★1203 冰晶殘留（12/3 會議，M 的筆記；當晚 M 補充：不另外畫冰晶，用荒原原本就有的這層霜截一角來遮；
///   所有的霜都從畫面中間先融、往四邊退；角落的霜也慢慢融掉）：
///   她能動了以後，霜從畫面中間先融、往四邊退（slowThaw，平常的霜也是）。被風吹到的那一次，融到一角就留在那一角——
///   截原本那層霜的那個角（放大一點），越靠近畫面中心越透明、越模糊，越靠近角落越深；留一陣子再往角落慢慢融掉（scarsThawAway）。
///   依序 左上 → 右上 → 左下 → 右下；第五次這層霜蓋滿整個畫面（從四邊往中間結滿），只剩變黑的她（剪影）；
///   她能動了，整片霜從畫面中間先融開、往四邊退，融到她身上她才從黑色變回來。共五次。
///   「被風吹一次」＝一陣風裡她沒躲在掩體、結了霜（被動石化或自己按 S 硬撐都算），一陣風最多算一次。
///   重生不會清掉角落的霜。純表現，不影響任何判定。
///   整包關掉：windScars 取消勾選；霜要回到原本整片淡掉：slowThaw 取消勾選（兩個都取消＝0905 原本的樣子）。
/// ★1204（M 12/4「是被風吹五次後才觸發死亡…被風吹到一次就屏幕一角出現霜，緊貼在岩壁後面不算」「一直留到死」）：
///   「被吹到一次」改成看 PlayerPetrification 的石化次數（被動石化才算；躲在岩壁後面、按 S 硬撐都不算，沿用原本的判定）。
///   第 1～4 次留左上、右上、左下、右下，留到死；最後一次（＝死，荒原死亡套件把 3 次改成 5 次）整片霜只剩變黑的她。
///   重生（次數歸零）四個角全清、重新算（被鳥撞到也是：照原本黑屏重生，霜在黑幕裡清掉，M 12/4）。
///   被風吹第五次死之後的流程（滿屏的霜、兩個世界）在 DesertDeathKit 資料夾，這裡只提供
///   BeginDeathCover（蓋滿不退）、ResetForDeath（收掉）、Suppressed（兩個世界裡整層不畫）三個接口。
///   剪影的做法：第五次時另開一台只拍她的鏡頭（暫時把她的模型換到沒人用的圖層 31），畫到一張貼圖上、塗黑、疊在霜上面；
///   霜退掉就把圖層換回去、鏡頭拆掉。剪影畫不出來時（第一次會自己檢查一次）就不畫剪影，霜改淡一點讓她透出來。
/// </summary>
[DisallowMultipleComponent]
public class BraceFrostFX : MonoBehaviour
{
    [Range(0f, 1f)] public float maxAlpha = 0.5f;
    [Tooltip("按住幾秒結到最深")]
    public float rampSeconds = 2.2f;
    [Tooltip("放開幾秒退乾淨（slowThaw 取消勾選時用；打勾時看 thawSeconds）")]
    public float releaseSeconds = 0.45f;
    public Color frostColor = new Color(0.93f, 0.90f, 0.86f, 1f);
    [Tooltip("被動石化（僵住）時的加重倍率")]
    public float passivePetrifyBoost = 1.25f;
    public int canvasSortOrder = 500;

    [Header("★1203 霜慢慢融（M 12/3：所有的霜都從畫面中間先融、往四邊退）")]
    [Tooltip("打勾＝她能動之後，霜從畫面中間先融、往四邊退（平常的霜、角落的霜、第五次整片霜都是）。取消＝原本那樣整片淡掉（releaseSeconds）")]
    public bool slowThaw = true;
    [Tooltip("平常的霜：她能動之後，從中間融到四邊要幾秒")]
    public float thawSeconds = 2.0f;

    [Header("★1203／1204 冰晶殘留（被風吹到一次留一角：左上→右上→左下→右下，留到死；死的那一次只剩變黑的她）")]
    [Tooltip("打勾＝被風吹到一次（被動石化一次；躲在岩壁後面、按 S 硬撐不算），霜退掉時這層霜在螢幕一角留下來，留到死；最後一次（死）整片霜只剩變黑的她。取消＝回到原本（霜退乾淨）")]
    public bool windScars = true;
    [Tooltip("留在角落的霜，最深的地方（角落）有多濃（0～1）；往畫面中心越來越淡")]
    [Range(0f, 1f)] public float scarAlpha = 0.9f;
    [Tooltip("每個角留下來的霜占畫面寬、高的比例（往中心淡到看不見為止）")]
    public Vector2 scarSize = new Vector2(0.42f, 0.56f);
    [Tooltip("截原本那層霜的角落要放大幾倍（1＝原樣大小；越大，留下來的那一角越大片）")]
    [Range(1f, 4f)] public float scarCropZoom = 2.2f;
    [Tooltip("越靠近角落越深：1＝跟原本的霜一樣，越小越深（0.5＝明顯加深）")]
    [Range(0.2f, 1f)] public float scarDeepen = 0.5f;
    [Tooltip("越靠近畫面中心越模糊：往中心最多糊幾格（角落貼圖 384×288 的格子）")]
    [Range(0, 16)] public int scarBlurTexels = 6;
    [Tooltip("霜留下來的動畫秒數（霜從中間往四邊融的時候，這一角慢慢留下來）")]
    public float scarAppearSeconds = 1.0f;
    [Tooltip("連續好幾陣風都在硬撐（霜沒退）時，放開後一個一個留下來的間隔秒數")]
    public float scarStaggerSeconds = 0.3f;
    [Tooltip("打勾＝角落的霜留一陣子以後慢慢往角落融掉（M 12/3 的版本）。取消＝留到死（M 12/4：一直留到死）")]
    public bool scarsThawAway = false;
    [Tooltip("角落的霜留著幾秒才開始融")]
    public float scarHoldSeconds = 6f;
    [Tooltip("角落的霜往角落慢慢融掉要幾秒（靠畫面中間那一側先融）")]
    public float scarThawSeconds = 14f;

    [Tooltip("打勾＝第五次這層霜蓋滿整個畫面，只剩變黑的她")]
    public bool finalCover = true;
    [Range(0f, 1f)] public float finalCoverAlpha = 0.97f;
    [Tooltip("第五次：霜蓋滿整個畫面要幾秒")]
    public float finalRampSeconds = 0.8f;
    [Tooltip("第五次：最少蓋住幾秒（她很快就能動，也要看得到這一刻）")]
    public float finalMinHoldSeconds = 2.0f;
    [Tooltip("第五次：她能動之後，整片霜融掉要幾秒（slowThaw：從畫面中間先融、往四邊退，融到她身上她才從黑色變回來）")]
    public float finalReleaseSeconds = 4.0f;
    [Tooltip("剪影（變黑的她）的顏色")]
    public Color figureColor = new Color(0.035f, 0.035f, 0.045f, 1f);
    [Tooltip("打勾＝第五次以後每被風吹到一次都蓋滿整個畫面。取消＝只有第五次（照 12/3 會議「共五次」）")]
    public bool repeatFinalCover = false;
    [Tooltip("畫剪影時暫時借用的圖層。專案的 Tags and Layers 只命名到 6，31 沒有人用")]
    [Range(8, 31)] public int figureLayer = 31;
    [Tooltip("剪影鏡頭的寬最多幾像素（全螢幕太大時等比例縮小）")]
    public int figureMaxWidth = 1920;

    private PlayerPetrification _pet;
    private RawImage _img;
    private Texture2D _tex;
    private float _level = 0f;
    private float _thaw = 0f;      // ★1203 平常的霜融到哪裡：0＝還沒融，1＝融完（從中間往四邊）
    private float _boost = 1f;     // ★1203 融的時候沿用結霜時的加重倍率（一放開不會突然變淡）
    private float _nextFind = 0f;

    // ── ★1203 狀態 ──
    private static readonly string[] CornerNames = { "左上", "右上", "左下", "右下" };
    private readonly RawImage[] _scarImg = new RawImage[4];
    private readonly Texture2D[] _scarTex = new Texture2D[4];
    private readonly float[] _scarT = { -1f, -1f, -1f, -1f };   // 出現動畫 0→1；-1＝沒有（還沒留下或已經融掉）
    private readonly float[] _scarAge = new float[4];            // 留下來以後過了幾秒（留著 → 往角落融）
    private int _hits;             // 被風吹到幾次（＝PlayerPetrification 的石化次數）
    private int _lastCount;        // ★1204 上一格看到的石化次數
    private Canvas _canvas;
    private static BraceFrostFX s_inst;
    /// <summary>★1204 荒原死亡套件：死掉時整片霜蓋住不退（一直到 ResetForDeath）。</summary>
    public static bool HoldForDeath;
    /// <summary>★1204 荒原死亡套件：兩個世界裡整層不畫（這層霜、四個角、整片霜）。</summary>
    public static bool Suppressed;
    private int _scarsShown;       // 已經留下的角
    private int _pendingScars;     // 被吹到了、等霜退掉才留下的角
    private float _nextScarAt;

    private enum FinalPhase { None, Rising, Holding, Releasing }
    private FinalPhase _final = FinalPhase.None;
    private float _finalLevel, _finalHold, _finalThaw;
    private RawImage _coverImg, _figImg;
    private Texture2D _coverTex;
    private byte[] _coverBase;     // 整片霜每一格原本的透明度
    private float[] _coverDist;    // 每一格離畫面中間多遠（以畫面高為 1；加一點霜紋，融的邊不是正圓）
    private Color32[] _coverWork;
    private float _coverMaxDist = 1.1f, _coverAspect = 16f / 9f;
    private Color32[] _frostPx;   // 原本那層霜的像素（截角落用，第一次要用時才讀）

    // 剪影鏡頭
    private Camera _figCam, _figMain;
    private RenderTexture _figRT;
    private readonly List<GameObject> _figGos = new List<GameObject>();
    private readonly List<int> _figLayers = new List<int>();
    private readonly List<Renderer> _figRends = new List<Renderer>();
    private bool _figOk, _figChecking, _figSubscribed;
    private int _figSerial;
    private bool _capValid;
    private Vector3 _capPos;
    private Quaternion _capRot;
    private bool _capOrtho;
    private float _capSize, _capFov, _capNear, _capFar, _capAspect;
    private Matrix4x4 _capView, _capProj;

    public static BraceFrostFX Install()
    {
        BraceFrostFX existing = FindFirstObjectByType<BraceFrostFX>();
        if (existing != null) return existing;
        GameObject go = new GameObject("BraceFrostFX (自動生成)");
        return go.AddComponent<BraceFrostFX>();
    }

    private void Awake()
    {
        s_inst = this;
        Canvas canvas = gameObject.AddComponent<Canvas>();
        _canvas = canvas;
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = canvasSortOrder;
        gameObject.AddComponent<CanvasScaler>();

        GameObject imgGo = new GameObject("Frost");
        imgGo.transform.SetParent(transform, false);
        _img = imgGo.AddComponent<RawImage>();
        _img.raycastTarget = false;
        _tex = BuildVignette(256);
        _img.texture = _tex;
        _img.color = new Color(frostColor.r, frostColor.g, frostColor.b, 0f);

        RectTransform rt = _img.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        BuildScarLayers();   // ★1203 疊在霜上面：四個角 → 整片霜 → 剪影（先藏著）
    }

    private void Update()
    {
        if (_pet == null && Time.time >= _nextFind)
        {
            _pet = FindFirstObjectByType<PlayerPetrification>();
            _nextFind = Time.time + 1f;
        }

        if (_canvas != null && _canvas.enabled == Suppressed) _canvas.enabled = !Suppressed;   // ★1204 兩個世界裡整層不畫

        bool active = false, passive = false;
        if (_pet != null)
        {
            active = _pet.IsBracing;
            passive = _pet.isPetrified && !_pet.IsBracing;
        }
        bool on = active || passive;

        if (on)
        {
            _level = Mathf.MoveTowards(_level, 1f, Time.deltaTime / Mathf.Max(0.05f, rampSeconds));
            _thaw = Mathf.MoveTowards(_thaw, 0f, Time.deltaTime / Mathf.Max(0.05f, rampSeconds * 0.5f));   // ★1203 融到一半又僵住：霜從四邊長回來
            _boost = passive ? passivePetrifyBoost : 1f;
        }
        else if (_level > 0f)
        {
            if (slowThaw)
            {
                // ★1203 她能動了：霜從畫面中間先融、往四邊退（整層霜往外推出畫面），最後一點點才淡掉
                _thaw = Mathf.MoveTowards(_thaw, 1f, Time.deltaTime / Mathf.Max(0.05f, thawSeconds));
                if (_thaw >= 1f) { _level = 0f; _thaw = 0f; }
            }
            else
            {
                _boost = 1f;
                _thaw = 0f;
                _level = Mathf.MoveTowards(_level, 0f, Time.deltaTime / Mathf.Max(0.05f, releaseSeconds));
            }
        }

        if (_img != null)
        {
            float a = maxAlpha * _level * _level * _boost * (1f - SS(0.75f, 1f, _thaw));
            _img.color = new Color(frostColor.r, frostColor.g, frostColor.b, Mathf.Clamp01(a));
            SetFrostZoom(_thaw);
        }

        // ★1203 冰晶殘留
        if (windScars) UpdateWindScars(on);
        else HideScars();
    }

    // ═══════════════════════ ★1203 冰晶殘留 ═══════════════════════

    private void UpdateWindScars(bool on)
    {
        float dt = Time.deltaTime;

        // 1. ★1204 被吹到幾次＝PlayerPetrification 的石化次數（被動石化才算；躲在岩壁後面、按 S 硬撐都不算，沿用原本的判定）。
        //    次數變少（重生歸零）＝四個角全清、重新算。
        int count = _pet != null ? _pet.currentPetrifyCount : 0;
        if (count < _lastCount) ResetScarsAndFinal("石化次數歸零（重生）");
        else for (int c = _lastCount + 1; c <= count; c++) RegisterHit(c);
        _lastCount = count;

        // 2. 霜退掉（她又能動）→ 等著的角一個一個留下來
        if (_pendingScars > 0 && !on && Time.time >= _nextScarAt && _scarsShown < 4)
        {
            ShowScar(_scarsShown);
            _scarsShown++;
            _pendingScars--;
            _nextScarAt = Time.time + Mathf.Max(0f, scarStaggerSeconds);
        }

        // 3. 角落的霜：霜從中間往四邊融的時候這一角慢慢留下來；留一陣子以後再往角落慢慢融掉（靠畫面中間那一側先融）
        for (int i = 0; i < 4; i++)
        {
            RawImage img = _scarImg[i];
            if (img == null || _scarT[i] < 0f) continue;
            if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
            float alpha, scale = 1f;
            if (_scarT[i] < 1f)
            {
                _scarT[i] = Mathf.Min(1f, _scarT[i] + dt / Mathf.Max(0.05f, scarAppearSeconds));
                float t = _scarT[i];
                alpha = scarAlpha * t * t * (3f - 2f * t);
            }
            else if (scarsThawAway)
            {
                _scarAge[i] += dt;
                float m = Mathf.Clamp01((_scarAge[i] - Mathf.Max(0f, scarHoldSeconds)) / Mathf.Max(0.05f, scarThawSeconds));
                if (m >= 1f)
                {
                    _scarT[i] = -1f;
                    img.gameObject.SetActive(false);
                    Debug.Log($"❄️【冰晶殘留】{CornerNames[i]}角的霜融掉了。");
                    continue;
                }
                scale = Mathf.Lerp(1f, 0.12f, SS(0f, 1f, m));   // 往角落縮（樞紐在角落）：靠畫面中間那一側先融
                alpha = scarAlpha * (1f - SS(0.55f, 1f, m));
            }
            else alpha = scarAlpha;
            img.color = new Color(frostColor.r, frostColor.g, frostColor.b, alpha);
            img.rectTransform.localScale = new Vector3(scale, scale, 1f);
        }

        // 4. 第五次
        UpdateFinal(on, dt);
    }

    private void RegisterHit(int c)
    {
        _hits = c;
        int max = _pet != null ? Mathf.Max(1, _pet.maxPetrifyCount) : 5;
        if (c >= max)   // 最後一次＝死：整片霜只剩變黑的她（之後交給荒原死亡套件；沒有套件就照原本黑屏重生、霜在黑幕裡退掉）
        {
            if (finalCover && _final == FinalPhase.None)
            {
                Debug.Log($"❄️【冰晶殘留】被風吹到第 {c} 次（{c}/{max}，死）：霜蓋滿整個畫面，只剩變黑的她。");
                BeginFinal();
            }
            return;
        }
        int slot = c - 1;   // 第 1 次＝左上、第 2 次＝右上、第 3 次＝左下、第 4 次＝右下
        if (slot >= 0 && slot < 4 && slot == _scarsShown + _pendingScars)
        {
            _pendingScars++;
            EnsureScarTexture(slot);              // 她還僵著，先把貼圖做好，霜退掉時直接用
            if (slot == 3 && finalCover) PrepareFinalTextures();
            Debug.Log($"❄️【冰晶殘留】被風吹到第 {c} 次（{c}/{max}）：霜退掉時留在{CornerNames[slot]}角。");
        }
        else if (slot >= 4)
        {
            Debug.Log($"❄️【冰晶殘留】被風吹到第 {c} 次（{c}/{max}；四個角都滿了）。");
        }
    }

    /// <summary>★1204 四個角、整片霜全部收掉，重新算（重生、死掉時）。</summary>
    private void ResetScarsAndFinal(string why)
    {
        bool any = _scarsShown > 0 || _pendingScars > 0 || _final != FinalPhase.None;
        for (int i = 0; i < 4; i++)
        {
            _scarT[i] = -1f;
            _scarAge[i] = 0f;
            if (_scarImg[i] != null)
            {
                _scarImg[i].gameObject.SetActive(false);
                _scarImg[i].rectTransform.localScale = Vector3.one;
            }
        }
        _scarsShown = 0;
        _pendingScars = 0;
        _hits = 0;
        if (_final != FinalPhase.None) EndFinal();
        if (any) Debug.Log($"❄️【冰晶殘留】{why}：四個角、整片霜清掉，重新算。");
    }

    /// <summary>★1204（荒原死亡套件用）被風吹第五次死的那一刻：整片霜蓋滿、只剩黑色的她，蓋住不退。
    /// 回傳還要幾秒才蓋滿；荒原沒有這層霜（BraceFrostFX）就回 -1。</summary>
    public static float BeginDeathCover()
    {
        BraceFrostFX f = s_inst;
        if (f == null || !f.isActiveAndEnabled) return -1f;
        HoldForDeath = true;
        if (!f.finalCover) return 0f;
        if (f._final == FinalPhase.Releasing) f.EndFinal();
        if (f._final == FinalPhase.None)
        {
            f.BeginFinal();
            Debug.Log("❄️【冰晶殘留】死掉：霜蓋滿整個畫面，只剩變黑的她。");
        }
        return Mathf.Max(0f, 1f - f._finalLevel) * Mathf.Max(0.05f, f.finalRampSeconds);
    }

    /// <summary>★1204（荒原死亡套件用）在滿屏的霜底下收掉：整片霜、剪影、四個角、平常的霜都清掉，重新算。</summary>
    public static void ResetForDeath()
    {
        HoldForDeath = false;
        BraceFrostFX f = s_inst;
        if (f == null) return;
        f.ResetScarsAndFinal("死掉");
        f._level = 0f;
        f._thaw = 0f;
        f.SetFrostZoom(0f);
        if (f._img != null) f._img.color = new Color(f.frostColor.r, f.frostColor.g, f.frostColor.b, 0f);
        f._lastCount = f._pet != null ? f._pet.currentPetrifyCount : 0;
    }

    private void ShowScar(int i)
    {
        if (i < 0 || i > 3 || _scarImg[i] == null) return;
        EnsureScarTexture(i);
        _scarImg[i].texture = _scarTex[i];
        _scarT[i] = 0f;
        _scarAge[i] = 0f;
        _scarImg[i].rectTransform.localScale = Vector3.one;
        _scarImg[i].color = new Color(frostColor.r, frostColor.g, frostColor.b, 0f);
        _scarImg[i].gameObject.SetActive(true);
        Debug.Log($"❄️【冰晶殘留】霜退了，{CornerNames[i]}角的霜留下來（{i + 1}／4）。");
    }

    private void HideScars()
    {
        for (int i = 0; i < 4; i++)
            if (_scarImg[i] != null && _scarImg[i].gameObject.activeSelf) _scarImg[i].gameObject.SetActive(false);
        if (_final != FinalPhase.None) EndFinal();
    }

    private void EnsureScarTexture(int i)
    {
        if (i >= 0 && i < 4 && _scarTex[i] == null) _scarTex[i] = BuildCornerFromFrost(i);
    }

    private void PrepareFinalTextures()
    {
        if (_coverTex == null) { _coverTex = BuildCoverFill(); if (_coverImg != null) _coverImg.texture = _coverTex; }
    }

    // ── 第五次：整片霜＋剪影 ──

    private void BeginFinal()
    {
        PrepareFinalTextures();
        UpdateCoverThaw(-1f);   // 整片蓋滿（上一次融過的話重設）
        _final = FinalPhase.Rising;
        _finalLevel = 0f;
        _finalHold = 0f;
        _finalThaw = 0f;
        BeginFigure();
    }

    private void UpdateFinal(bool on, float dt)
    {
        switch (_final)
        {
            case FinalPhase.Rising:
                _finalHold += dt;
                _finalLevel = Mathf.MoveTowards(_finalLevel, 1f, dt / Mathf.Max(0.05f, finalRampSeconds));
                if (PlayerRespawnSystem.IsAnyRespawning && !HoldForDeath) StartFinalRelease();
                else if (_finalLevel >= 1f) _final = FinalPhase.Holding;
                break;
            case FinalPhase.Holding:
                _finalHold += dt;
                if (!HoldForDeath && (PlayerRespawnSystem.IsAnyRespawning || (!on && _finalHold >= finalMinHoldSeconds))) StartFinalRelease();
                break;
            case FinalPhase.Releasing:
                if (slowThaw)
                {
                    _finalThaw = Mathf.MoveTowards(_finalThaw, 1f, dt / Mathf.Max(0.05f, finalReleaseSeconds));
                    if (_finalThaw >= 1f) { EndFinal(); return; }
                }
                else
                {
                    _finalLevel = Mathf.MoveTowards(_finalLevel, 0f, dt / Mathf.Max(0.05f, finalReleaseSeconds));
                    if (_finalLevel <= 0f) { EndFinal(); return; }
                }
                break;
            default:
                return;
        }
        ApplyFinalVisuals();
    }

    private void StartFinalRelease()
    {
        if (_final == FinalPhase.Releasing) return;
        _final = FinalPhase.Releasing;
        Debug.Log(slowThaw ? $"❄️【冰晶殘留】她能動了：整片霜從畫面中間先融、往四邊退（{finalReleaseSeconds:F1} 秒）。"
                           : "❄️【冰晶殘留】她能動了：整片霜退掉。");
    }

    private void EndFinal()
    {
        _final = FinalPhase.None;
        _finalLevel = 0f;
        _finalThaw = 0f;
        _level = 0f;           // 平常那層霜跟著一起融完了，不要再融一次
        _thaw = 0f;
        SetFrostZoom(0f);
        EndFigure();
        if (_coverImg != null) _coverImg.gameObject.SetActive(false);
        if (_figImg != null) _figImg.gameObject.SetActive(false);
    }

    private void ApplyFinalVisuals()
    {
        bool figShown = _figOk && _figImg != null && _figRT != null;
        float coverMax = (figShown || _figChecking) ? finalCoverAlpha : Mathf.Min(finalCoverAlpha, 0.8f);   // 沒有剪影時霜淡一點，讓她透出來

        if (_final == FinalPhase.Releasing && slowThaw)
        {
            // 她能動了：從畫面中間先融開，一圈一圈往四邊退；融到邊上時，四邊那層霜也一起往外推出去；融到她身上她才從黑色變回來
            float p = _finalThaw;
            float rho = Mathf.Lerp(-ThawSoftEdge, _coverMaxDist + ThawSoftEdge, p);
            UpdateCoverThaw(rho);
            if (_coverImg != null)
            {
                if (!_coverImg.gameObject.activeSelf) _coverImg.gameObject.SetActive(true);
                _coverImg.color = new Color(frostColor.r, frostColor.g, frostColor.b, coverMax);
            }
            if (_img != null)
            {
                float ea = 1f - SS(0.85f, 1f, p);
                if (ea > _img.color.a) _img.color = new Color(frostColor.r, frostColor.g, frostColor.b, ea);
                SetFrostZoom(SS(0.45f, 1f, p));
            }
            if (_figImg != null)
            {
                if (_figImg.gameObject.activeSelf != figShown) _figImg.gameObject.SetActive(figShown);
                if (figShown)
                {
                    float d = HerScreenDist();
                    float f = d < 0f ? 1f - SS(0.3f, 0.7f, p) : SS(rho - ThawSoftEdge, rho + ThawSoftEdge, d);
                    _figImg.color = new Color(figureColor.r, figureColor.g, figureColor.b, figureColor.a * f);
                }
            }
            return;
        }

        // 結冰：原本那層霜先加到最深（四邊），中間再跟著蓋滿（slowThaw 取消時，退的時候反過來：中間先淡、四邊最後）
        float edge = SS(0f, 0.5f, _finalLevel);
        float fill = SS(0.3f, 1f, _finalLevel);
        if (_img != null)
        {
            if (edge > _img.color.a) _img.color = new Color(frostColor.r, frostColor.g, frostColor.b, edge);
            SetFrostZoom(0f);
        }
        if (_coverImg != null)
        {
            if (!_coverImg.gameObject.activeSelf) _coverImg.gameObject.SetActive(true);
            _coverImg.color = new Color(frostColor.r, frostColor.g, frostColor.b, coverMax * fill);
        }
        if (_figImg != null)
        {
            if (_figImg.gameObject.activeSelf != figShown) _figImg.gameObject.SetActive(figShown);
            if (figShown) _figImg.color = new Color(figureColor.r, figureColor.g, figureColor.b, figureColor.a * fill);
        }
    }

    /// <summary>★1203 她（模型的中心）離畫面中間多遠：以畫面高為 1，跟整片霜融開的半徑同一個量法。算不出來回 -1。</summary>
    private float HerScreenDist()
    {
        if (_pet == null) return -1f;
        Vector3 c = _pet.transform.position;
        bool any = false;
        Bounds b = new Bounds();
        for (int i = 0; i < _figRends.Count; i++)
        {
            Renderer r = _figRends[i];
            if (r == null) continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        if (any) c = b.center;
        float vx, vy;
        if (_capValid)   // 用主鏡頭上一次真正畫的位置（跟剪影同一個）
        {
            Vector3 cs = _capView.MultiplyPoint(c);
            Vector4 cp = _capProj * new Vector4(cs.x, cs.y, cs.z, 1f);
            if (cp.w <= 0f) return -1f;
            vx = cp.x / cp.w * 0.5f + 0.5f;
            vy = cp.y / cp.w * 0.5f + 0.5f;
        }
        else
        {
            Camera main = _figMain != null ? _figMain : Camera.main;
            if (main == null) return -1f;
            Vector3 v = main.WorldToViewportPoint(c);
            if (v.z <= 0f) return -1f;
            vx = v.x;
            vy = v.y;
        }
        float dx = (vx - 0.5f) * _coverAspect, dy = vy - 0.5f;
        return Mathf.Sqrt(dx * dx + dy * dy);
    }

    // ── 剪影：只拍她的鏡頭 ──

    private void BeginFigure()
    {
        EndFigure();
        _figOk = false;
        _figChecking = false;
        Camera main = Camera.main;
        if (main == null || _pet == null || _figImg == null)
        {
            Debug.LogWarning("❄️【冰晶殘留】找不到主鏡頭或她，第五次不畫剪影（霜淡一點讓她透出來）。");
            return;
        }

        // 只拿她的模型（SkinnedMeshRenderer）；身上有碰撞體的物件不碰，免得動到物理判定
        foreach (SkinnedMeshRenderer r in _pet.GetComponentsInChildren<SkinnedMeshRenderer>(false))
        {
            if (r == null || !r.enabled) continue;
            GameObject g = r.gameObject;
            if (g.GetComponent<Collider>() != null || _figGos.Contains(g)) continue;
            _figGos.Add(g);
            _figLayers.Add(g.layer);
            _figRends.Add(r);
        }
        if (_figGos.Count == 0)
        {
            Debug.LogWarning("❄️【冰晶殘留】她身上找不到可以畫剪影的模型，第五次不畫剪影。");
            return;
        }

        int pw = Mathf.Max(64, main.pixelWidth), ph = Mathf.Max(64, main.pixelHeight);
        if (figureMaxWidth > 64 && pw > figureMaxWidth)
        {
            ph = Mathf.Max(64, Mathf.RoundToInt(ph * (figureMaxWidth / (float)pw)));
            pw = figureMaxWidth;
        }
        _figRT = new RenderTexture(pw, ph, 24, RenderTextureFormat.ARGB32);
        _figRT.name = "FrostFigureRT (自動生成)";
        _figRT.antiAliasing = 1;
        _figRT.Create();

        GameObject cg = new GameObject("FrostFigureCam (自動生成)");
        _figCam = cg.AddComponent<Camera>();
        _figCam.clearFlags = CameraClearFlags.SolidColor;
        _figCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        _figCam.cullingMask = 1 << figureLayer;
        _figCam.allowHDR = false;          // HDR 的中間貼圖沒有透明度，剪影會變成整片
        _figCam.allowMSAA = false;
        _figCam.useOcclusionCulling = false;
        _figCam.depth = main.depth - 1f;   // 在主鏡頭之前畫（主鏡頭仍是最後一台），用上一格主鏡頭的位置
        _figCam.targetTexture = _figRT;
        UniversalAdditionalCameraData ud = _figCam.GetUniversalAdditionalCameraData();
        if (ud != null)
        {
            ud.renderType = CameraRenderType.Base;
            ud.renderPostProcessing = false;
            ud.renderShadows = false;
            ud.antialiasing = AntialiasingMode.None;
            ud.requiresColorOption = CameraOverrideOption.Off;
            ud.requiresDepthOption = CameraOverrideOption.Off;
        }

        _figMain = main;
        CaptureMainView(main);
        ApplyCapturedView();
        if (!_figSubscribed)
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            _figSubscribed = true;
        }
        for (int i = 0; i < _figGos.Count; i++) _figGos[i].layer = figureLayer;

        _figImg.texture = _figRT;
        RectTransform rt = _figImg.rectTransform;
        Rect vr = main.rect;
        rt.anchorMin = new Vector2(vr.xMin, vr.yMin);
        rt.anchorMax = new Vector2(vr.xMax, vr.yMax);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        _figChecking = true;
        StartCoroutine(CheckFigure(++_figSerial));
        Debug.Log($"❄️【冰晶殘留】剪影鏡頭開了（{pw}×{ph}，她的模型 {_figGos.Count} 個暫時換到圖層 {figureLayer}）。");
    }

    private void EndFigure()
    {
        if (_figSubscribed)
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            _figSubscribed = false;
        }
        for (int i = 0; i < _figGos.Count; i++)
            if (_figGos[i] != null) _figGos[i].layer = _figLayers[i];
        _figGos.Clear();
        _figLayers.Clear();
        _figRends.Clear();
        if (_figCam != null)
        {
            _figCam.targetTexture = null;
            Destroy(_figCam.gameObject);
            _figCam = null;
        }
        if (_figRT != null)
        {
            _figRT.Release();
            Destroy(_figRT);
            _figRT = null;
        }
        if (_figImg != null) _figImg.texture = null;
        _figMain = null;
        _capValid = false;
        _figOk = false;
        _figChecking = false;
    }

    /// <summary>主鏡頭開始畫的時候記下它真正用的位置與鏡頭（Cinemachine 邊界、緊張時鏡頭拉近都是這時候才改的）；
    /// 剪影鏡頭開始畫的時候套上去。剪影鏡頭排在主鏡頭前面，所以用的是上一格的主鏡頭（她僵著，看不出差別）。</summary>
    private void OnBeginCameraRendering(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam == null) return;
        if (cam == _figMain) CaptureMainView(cam);
        else if (cam == _figCam && _capValid) ApplyCapturedView();
    }

    private void CaptureMainView(Camera cam)
    {
        Transform t = cam.transform;
        _capPos = t.position;
        _capRot = t.rotation;
        _capOrtho = cam.orthographic;
        _capSize = cam.orthographicSize;
        _capFov = cam.fieldOfView;
        _capNear = cam.nearClipPlane;
        _capFar = cam.farClipPlane;
        _capAspect = cam.aspect;
        _capView = cam.worldToCameraMatrix;
        _capProj = cam.projectionMatrix;
        _capValid = true;
    }

    private void ApplyCapturedView()
    {
        if (_figCam == null || !_capValid) return;
        _figCam.transform.SetPositionAndRotation(_capPos, _capRot);
        _figCam.orthographic = _capOrtho;
        _figCam.orthographicSize = _capSize;
        _figCam.fieldOfView = _capFov;
        _figCam.nearClipPlane = _capNear;
        _figCam.farClipPlane = _capFar;
        _figCam.aspect = _capAspect;
        _figCam.worldToCameraMatrix = _capView;
        _figCam.projectionMatrix = _capProj;
    }

    /// <summary>剪影畫出來後檢查一次：有她、而且背景是透明的才用；不然退回「不畫剪影、霜淡一點」。</summary>
    private IEnumerator CheckFigure(int serial)
    {
        yield return null;
        yield return null;
        yield return new WaitForEndOfFrame();
        if (serial != _figSerial || _figRT == null) yield break;

        int solid = 0, total = 0;
        RenderTexture prev = RenderTexture.active;
        Texture2D t = null;
        try
        {
            t = new Texture2D(_figRT.width, _figRT.height, TextureFormat.RGBA32, false);
            RenderTexture.active = _figRT;
            t.ReadPixels(new Rect(0, 0, _figRT.width, _figRT.height), 0, 0, false);
            Color32[] px = t.GetPixels32();
            total = px.Length;
            for (int i = 0; i < px.Length; i++) if (px[i].a > 127) solid++;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("❄️【冰晶殘留】剪影檢查失敗：" + e.Message);
            solid = 0;
        }
        finally
        {
            RenderTexture.active = prev;
            if (t != null) Destroy(t);
        }

        float frac = total > 0 ? solid / (float)total : 0f;
        _figOk = solid >= 20 && frac < 0.3f;
        _figChecking = false;
        if (_figOk)
            Debug.Log($"❄️【冰晶殘留】剪影檢查通過（她占畫面 {frac * 100f:F2}%）。");
        else
        {
            Debug.LogWarning($"❄️【冰晶殘留】剪影畫不出來（不透明像素 {solid}／{total}），改成不畫剪影、霜淡一點讓她透出來。");
            EndFigure();
        }
    }

    // ── 版面 ──

    private void BuildScarLayers()
    {
        // 四個角：每個角的貼圖就是畫面上那一角的樣子（截原本那層霜的那一角），方向跟畫面一樣，不用翻
        Vector2[] pivots = { new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(1f, 0f) };
        float sx = ScarSizeX, sy = ScarSizeY;
        for (int i = 0; i < 4; i++)
        {
            RawImage img = MakeLayer("Scar_" + CornerNames[i]);
            RectTransform rt = img.rectTransform;
            Vector2 p = pivots[i];
            rt.anchorMin = new Vector2(p.x > 0.5f ? 1f - sx : 0f, p.y > 0.5f ? 1f - sy : 0f);
            rt.anchorMax = new Vector2(p.x > 0.5f ? 1f : sx, p.y > 0.5f ? 1f : sy);
            rt.pivot = p;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            img.uvRect = new Rect(0f, 0f, 1f, 1f);
            _scarImg[i] = img;
        }
        _coverImg = MakeLayer("FinalCover");
        StretchFull(_coverImg.rectTransform);
        _figImg = MakeLayer("FinalFigure");
        StretchFull(_figImg.rectTransform);
    }

    private RawImage MakeLayer(string name)
    {
        GameObject g = new GameObject(name);
        g.transform.SetParent(transform, false);
        RawImage img = g.AddComponent<RawImage>();
        img.raycastTarget = false;
        img.color = new Color(1f, 1f, 1f, 0f);
        g.SetActive(false);
        return img;
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    /// <summary>邊緣結霜：中央透明，往四角越來越白，加一點不規則的霜紋。</summary>
    private static Texture2D BuildVignette(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "Procedural_FrostVignette";
        tex.hideFlags = HideFlags.HideAndDontSave;
        tex.wrapMode = TextureWrapMode.Clamp;
        Color32[] px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = (y + 0.5f) / size * 2f - 1f;
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v) / 1.4142f;          // 0＝中心，1＝角落
                float edge = Mathf.Clamp01((r - 0.38f) / 0.62f);
                float a = Mathf.Pow(edge, 1.7f);
                float frost = Mathf.PerlinNoise(u * 6.3f + 3.1f, v * 6.3f + 7.7f);   // 霜紋
                a *= 0.75f + 0.5f * frost;
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(a)));
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    // ═══════════════════════ ★1203 截原本那層霜的角落 ═══════════════════════

    private const int CornerW = 384, CornerH = 288;   // 跟角落區塊差不多同比例（畫面 42%×56% 在 16:9 上約 4:3）

    private float ScarSizeX { get { return Mathf.Clamp(scarSize.x, 0.05f, 0.5f); } }
    private float ScarSizeY { get { return Mathf.Clamp(scarSize.y, 0.05f, 0.6f); } }

    private static float SS(float e0, float e1, float x)
    {
        float t = Mathf.Clamp01((x - e0) / (e1 - e0));
        return t * t * (3f - 2f * t);
    }

    /// <summary>原本那層霜（_tex，整張拉滿畫面）在畫面座標 (u,v)（0～1，原點左下）的透明度；雙線性取樣，跟畫面上看到的一樣。</summary>
    private float FrostAlphaAt(float u, float v)
    {
        if (_tex == null) return 0f;
        if (_frostPx == null) _frostPx = _tex.GetPixels32();
        int w = _tex.width, h = _tex.height;
        float fx = Mathf.Clamp(u * w - 0.5f, 0f, w - 1f), fy = Mathf.Clamp(v * h - 0.5f, 0f, h - 1f);
        int x0 = (int)fx, y0 = (int)fy;
        int x1 = Mathf.Min(x0 + 1, w - 1), y1 = Mathf.Min(y0 + 1, h - 1);
        float tx = fx - x0, ty = fy - y0;
        float a0 = Mathf.Lerp(_frostPx[y0 * w + x0].a, _frostPx[y0 * w + x1].a, tx);
        float a1 = Mathf.Lerp(_frostPx[y1 * w + x0].a, _frostPx[y1 * w + x1].a, tx);
        return Mathf.Lerp(a0, a1, ty) / 255f;
    }

    /// <summary>
    /// 一個角留下來的霜：截原本那層霜的那一角（以畫面角落為中心放大 scarCropZoom 倍），不另外畫冰晶。
    /// 越靠近角落越深（scarDeepen）；越靠近畫面中心越模糊（scarBlurTexels）、越透明，到區塊邊緣淡到 0（不會有切邊）。
    /// 貼圖方向跟畫面一樣（左下是 (0,0)），直接貼在那一角。
    /// </summary>
    private Texture2D BuildCornerFromFrost(int i)
    {
        bool right = i == 1 || i == 3, top = i == 0 || i == 1;
        float sx = ScarSizeX, sy = ScarSizeY;
        float zoom = Mathf.Max(1f, scarCropZoom);
        float deepen = Mathf.Clamp(scarDeepen, 0.2f, 1f);
        float cu = right ? 1f : 0f, cv = top ? 1f : 0f;   // 畫面的那個角
        const int W = CornerW, H = CornerH;
        int n = W * H;
        float[] a = new float[n];
        float[] dist = new float[n];
        for (int y = 0; y < H; y++)
        {
            float fy = (y + 0.5f) / H;
            float dv = top ? 1f - fy : fy;               // 0＝畫面的上／下緣，1＝區塊靠畫面中心的那一邊
            float sv = top ? 1f - dv * sy : dv * sy;     // 這一格在畫面上的位置
            for (int x = 0; x < W; x++)
            {
                float fx = (x + 0.5f) / W;
                float du = right ? 1f - fx : fx;
                float su = right ? 1f - du * sx : du * sx;
                float f = FrostAlphaAt(cu + (su - cu) / zoom, cv + (sv - cv) / zoom);
                int k = y * W + x;
                a[k] = deepen < 0.999f ? Mathf.Pow(f, deepen) : f;
                dist[k] = Mathf.Sqrt(du * du + dv * dv);   // 0＝角落，1 以上＝靠畫面中心
            }
        }
        float[] blur = BoxBlur(a, W, H, scarBlurTexels, 2);
        Color32[] px = new Color32[n];
        for (int k = 0; k < n; k++)
        {
            float d = dist[k];
            float v = Mathf.Lerp(a[k], blur[k], SS(0f, 0.9f, d)) * (1f - SS(0.18f, 1f, d));
            px[k] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(v)));
        }
        return MakeTexture(W, H, px, "FrostCorner_" + CornerNames[i]);
    }

    /// <summary>方框模糊（橫、直各一次算一輪），邊緣用最邊上的值。r＝半徑（格）。</summary>
    private static float[] BoxBlur(float[] src, int w, int h, int r, int passes)
    {
        float[] a = (float[])src.Clone();
        if (r <= 0 || passes <= 0) return a;
        float[] b = new float[a.Length];
        float inv = 1f / (2 * r + 1);
        for (int p = 0; p < passes; p++)
        {
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                float sum = 0f;
                for (int k = -r; k <= r; k++) sum += a[row + Mathf.Clamp(k, 0, w - 1)];
                for (int x = 0; x < w; x++)
                {
                    b[row + x] = sum * inv;
                    sum += a[row + Mathf.Min(x + r + 1, w - 1)] - a[row + Mathf.Max(x - r, 0)];
                }
            }
            for (int x = 0; x < w; x++)
            {
                float sum = 0f;
                for (int k = -r; k <= r; k++) sum += b[Mathf.Clamp(k, 0, h - 1) * w + x];
                for (int y = 0; y < h; y++)
                {
                    a[y * w + x] = sum * inv;
                    sum += b[Mathf.Min(y + r + 1, h - 1) * w + x] - b[Mathf.Max(y - r, 0) * w + x];
                }
            }
        }
        return a;
    }

    // ═══════════════════════ ★1203 霜慢慢融（從畫面中間先融、往四邊退） ═══════════════════════

    private const float FrostClearZoom = 0.36f;   // 原本那層霜在中心 0.38 以內是透明的：只看中間 0.36＝整個畫面都融了
    private const float ThawSoftEdge = 0.07f;     // 第五次融開的那一圈邊有多軟（以畫面高為 1）

    /// <summary>平常那層霜往外推：t＝0 原樣；t 越大，中間清掉的範圍越大，霜往四邊退，t＝1 整層推出畫面。</summary>
    private void SetFrostZoom(float t)
    {
        if (_img == null) return;
        float w = Mathf.Lerp(1f, FrostClearZoom, SS(0f, 1f, t));
        _img.uvRect = new Rect(0.5f - w * 0.5f, 0.5f - w * 0.5f, w, w);
    }

    /// <summary>第五次的整片霜：離畫面中間 rho 以內的融掉（邊軟、帶一點霜紋），外面的還結著。rho＜0＝整片蓋滿。</summary>
    private void UpdateCoverThaw(float rho)
    {
        if (_coverTex == null || _coverBase == null || _coverDist == null) return;
        int n = _coverBase.Length;
        if (_coverWork == null || _coverWork.Length != n) _coverWork = new Color32[n];
        float lo = rho - ThawSoftEdge, inv = 1f / (2f * ThawSoftEdge);
        for (int k = 0; k < n; k++)
        {
            float t = (_coverDist[k] - lo) * inv;
            float m = t <= 0f ? 0f : (t >= 1f ? 1f : t * t * (3f - 2f * t));
            _coverWork[k] = new Color32(255, 255, 255, (byte)(_coverBase[k] * m + 0.5f));
        }
        _coverTex.SetPixels32(_coverWork);
        _coverTex.Apply(false);
    }

    /// <summary>
    /// 第五次的整片霜：跟原本那層霜同一個霜紋（BuildVignette 同一組 Perlin 座標），只是中間也結滿，接近不透明。
    /// 跟畫面同比例；順便記下每一格離畫面中間多遠（融的時候用）。
    /// </summary>
    private Texture2D BuildCoverFill()
    {
        float asp = ViewAspect();
        const int W = 256;
        int H = Mathf.Clamp(Mathf.RoundToInt(W / asp), 64, 256);
        int n = W * H;
        Color32[] px = new Color32[n];
        _coverBase = new byte[n];
        _coverDist = new float[n];
        _coverAspect = asp;
        float maxD = 0f;
        for (int y = 0; y < H; y++)
        {
            float fv = (y + 0.5f) / H, v = fv * 2f - 1f;
            for (int x = 0; x < W; x++)
            {
                float fu = (x + 0.5f) / W, u = fu * 2f - 1f;
                float frost = Mathf.PerlinNoise(u * 6.3f + 3.1f, v * 6.3f + 7.7f);   // 霜紋（跟 BuildVignette 一樣）
                byte a = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(0.82f + 0.36f * frost));
                int k = y * W + x;
                px[k] = new Color32(255, 255, 255, a);
                _coverBase[k] = a;
                float dx = (fu - 0.5f) * asp, dy = fv - 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) + 0.14f * (Mathf.PerlinNoise(u * 4.1f + 21.3f, v * 4.1f + 5.9f) - 0.5f);   // 融的邊不要是正圓
                _coverDist[k] = d;
                if (d > maxD) maxD = d;
            }
        }
        _coverMaxDist = maxD;
        return MakeTexture(W, H, px, "Procedural_FrostFill");
    }

    /// <summary>畫面寬高比（主鏡頭；拿不到就用螢幕）。</summary>
    private static float ViewAspect()
    {
        Camera c = Camera.main;
        if (c != null && c.pixelHeight > 0) return Mathf.Clamp(c.pixelWidth / (float)c.pixelHeight, 1f, 3f);
        if (Screen.height > 0) return Mathf.Clamp(Screen.width / (float)Screen.height, 1f, 3f);
        return 16f / 9f;
    }

    private static Texture2D MakeTexture(int w, int h, Color32[] px, string name)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.name = name;
        tex.hideFlags = HideFlags.HideAndDontSave;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    private void OnDisable()
    {
        EndFigure();   // 她的圖層一定要換回去
    }

    private void OnDestroy()
    {
        if (s_inst == this) s_inst = null;
        HoldForDeath = false;
        Suppressed = false;
        EndFigure();
        if (_tex != null) Destroy(_tex);
        for (int i = 0; i < 4; i++) if (_scarTex[i] != null) Destroy(_scarTex[i]);
        if (_coverTex != null) Destroy(_coverTex);
    }
}
