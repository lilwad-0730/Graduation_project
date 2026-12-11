using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

/// <summary>
/// 我你他　過場文字卡播放器
///
/// 規格出處：《我你他_文字卡_視覺與擺放_施工單 v1.1》
/// 文字出處：0826 週報附件《我，你，他　故事與全部文字》2026-08-25
///
/// 【怎麼用】
///   場景切換時（SceneTransitionZone 黑屏之後、LoadScene 之前）：
///       yield return StoryCardPlayer.Instance.Play("M4", true);
///   同場景播卡（M1 / M2，不換場景）：
///       yield return StoryCardPlayer.Instance.Play("M1");
///
/// 【不用做任何場景設定】
///   Canvas、黑幕、文字都在執行時自己建。26 頁內容已內建，
///   要改字就在 Inspector 改，或改 BuildDefaultCards()。
///
/// 【日誌照片頁】
///   水下 D1–D3 撿日誌時，會先出一頁「夾在日誌裡的舊照片」
///   （照片＋日期，照片在畫面正中），再出原句文字頁。
///   ★11/25 拿掉頁面下方的筆刷符號（玩家看起來像「1」）：三頁的 glyphResource 都留空。
///   素材放 Assets/Resources/Diary/（diary_photo_1..3、diary_glyph_1..3、
///   diary_paper）。缺哪個檔就自動略過哪個，永遠不會卡住流程。
///   要換成 AI 生成的正式照片：同檔名覆蓋 PNG 即可，程式不用動。
/// </summary>
[DisallowMultipleComponent]
public class StoryCardPlayer : MonoBehaviour
{
    // ══════════════════════════════════════════
    // 卡片資料
    // ══════════════════════════════════════════
    public enum CardStyle { Curtain, Paper, Overlay }

    [System.Serializable]
    public class Card
    {
        public string cardId = "";
        [Tooltip("Curtain＝黑幕過場卡；Paper＝紙底日誌卡（水下 D1–D3）；Overlay＝字疊在演出上（幕只壓暗，不全黑）")]
        public CardStyle style = CardStyle.Curtain;
        [TextArea(2, 6)] public string[] pages = new string[0];
        [Tooltip("每頁最短停留秒數（0＝照字數公式）。標題卡這種字少卻要停久的用這個")]
        public float minHoldSeconds = 0f;
    }

    [Header("卡片內容（每一格＝一頁，頁內用換行分行）")]
    public List<Card> cards = new List<Card>();

    // ══════════════════════════════════════════
    // 版面（施工單第三節）
    // ══════════════════════════════════════════
    [Header("版面")]
    [Tooltip("#0D1128 近黑偏藍＝夜空色")]
    public Color bgColor = new Color(0.0510f, 0.0667f, 0.1569f, 1f);
    [Tooltip("#E8E0D2 骨白＝主角衣服色")]
    public Color textColor = new Color(0.9098f, 0.8784f, 0.8235f, 1f);
    [Tooltip("留空則用 TMP 預設字型。建議 Chinese_Dynamic_SDF（開發）／Chinese_Static_SDF（出貨）")]
    public TMP_FontAsset fontAsset;
    [Tooltip("fontAsset 沒指定時，從 Resources 這個路徑載字型（可留空）")]
    public string fontResourcePath = "";
    public float fontSize = 48f;
    [Tooltip("置中故事文字是否加上淡淡的柔和陰影（TMP SDF Underlay）")]
    public bool textShadow = true;
    [Tooltip("陰影顏色（含透明度）。越透明越淡")]
    public Color textShadowColor = new Color(0f, 0f, 0f, 0.35f);
    [Tooltip("陰影偏移（TMP Underlay 單位，範圍 -1..1）。X 正＝向右，Y 負＝向下")]
    public Vector2 textShadowOffset = new Vector2(0.6f, -0.6f);
    [Range(0f, 1f), Tooltip("陰影柔化程度。越大越模糊")]
    public float textShadowSoftness = 0.45f;
    [Tooltip("陰影膨脹量。越大陰影越粗")]
    public float textShadowDilate = 0.1f;
    [Tooltip("TMP lineSpacing。65 ＝ 1.65 倍行距")]
    public float lineSpacing = 65f;
    [Tooltip("TMP characterSpacing。2 ＝ +2%")]
    public float characterSpacing = 2f;
    [Tooltip("文字方塊寬度。1920 畫布左右各留 360 安全邊")]
    public float blockWidth = 1200f;
    [Range(0f, 1f), Tooltip("文字方塊中心在畫面高度的幾成。0.55 ＝ 略低於中線")]
    public float verticalPercent = 0.55f;
    [Tooltip("要比 SceneTransitionController 的 9999 大，否則轉場碎片會蓋住文字")]
    public int sortingOrder = 10000;

    [Header("紙卡樣式（日誌 D1–D3 用）")]
    [Tooltip("紙紋圖。留空就用下面的純色紙，一樣能跑")]
    public Sprite paperSprite;
    [Tooltip("沒有紙紋圖時的紙色")]
    public Color paperColor = new Color(0.937f, 0.898f, 0.808f, 1f);
    [Tooltip("紙上的墨色")]
    public Color paperInkColor = new Color(0.169f, 0.157f, 0.133f, 1f);
    [Tooltip("紙卡沒指定紙紋圖時，自動從 Resources 這個路徑載（留空＝不載，用純色）")]
    public string paperResourcePath = "Diary/diary_paper";

    [Header("疊字樣式（Overlay：字疊在演出上，不全黑）")]
    [Range(0f, 1f), Tooltip("Overlay 卡的幕透明度。0.62＝畫面壓暗六成，龍捲風／沉水／廢墟落點還看得到。1＝等同黑幕")]
    public float overlayAlpha = 0.62f;

    [Header("★1019 Overlay 卡放到她後面（M：文字卡「放到背景去」）")]
    [Tooltip("M1～M4 這種疊在演出上的卡，改畫在她後面：她擋到的字就被她擋住（她是實心模型），不再變淡。黑幕卡、日誌紙卡照舊在最上層")]
    public bool overlayBehindPlayer = true;
    [Tooltip("字的平面在她後面幾公尺")]
    public float behindDistance = 0.6f;

    private bool _wantBehind;
    private bool _behind;
    private Camera _behindCam;
    private Transform _behindPlayer;
    private float _nextBehindLookup;

    /// <summary>目前這張卡是不是畫在她後面。</summary>
    public bool IsBehindPlayer { get { return _behind; } }

    [Tooltip("卡畫在她後面時：每一頁開始時，字如果會被她擋到，整段字往下（放不下就往上）挪開，她跟字都看得清楚。字本身不改")]
    public bool avoidPlayerWhenBehind = true;
    [Tooltip("挪開時字跟她之間至少留多少（畫布單位，畫面高＝1080）")]
    public float avoidMargin = 28f;

    private float _labelBaseY = float.NaN;   // 這一頁字的位置（NaN＝照 verticalPercent）
    private string _currentCardId = "";

    // ══════════════════════════════════════════
    // 日誌照片頁（水下 D1–D3：先照片，再原句）
    // ══════════════════════════════════════════
    [System.Serializable]
    public class DiaryPhotoPage
    {
        public string cardId = "";
        [Tooltip("Resources 路徑，不含副檔名。例：Diary/diary_photo_1")]
        public string photoResource = "";
        [Tooltip("Resources 路徑，頁面下方的筆刷符號（透明 PNG）。留空＝不顯示")]
        public string glyphResource = "";
        [Tooltip("寫在相紙白邊上的日期。由遊戲字型顯示，不烙進圖片，改這裡就好")]
        public string dateText = "";
        [Tooltip("整張相片的微傾角（度），像隨手夾進日誌的樣子")]
        public float tiltDegrees = 0f;
        [Tooltip("這一份日誌用的紙紋（Resources 路徑）。日誌隨閱讀順序老化：摺痕→狐斑→水漬與裂縫。留空＝用共用 paperResourcePath")]
        public string paperResource = "";
    }

    [Header("日誌照片頁（清單留空＝用內建的 D1–D3 三張）")]
    public bool diaryPhotoEnabled = true;
    [Tooltip("照片頁停留秒數（固定值，不吃字數公式；一樣可按鍵跳過）")]
    public float diaryPhotoHold = 4.2f;
    public List<DiaryPhotoPage> diaryPhotoPages = new List<DiaryPhotoPage>();

    [Header("演出（都可以歸零關掉）")]
    [Tooltip("照片頁進場的「放下照片」感：淡入時從下方這麼多像素落定，傾角同步回正")]
    public float photoSettlePixels = 26f;
    [Tooltip("筆刷符號比照片慢多少秒出現（先看照片，才看見她畫的記號）")]
    public float glyphDelay = 0.2f;
    [Tooltip("每一頁文字在顯示期間緩慢上浮的像素數。很小，像呼吸。0＝關")]
    public float pageDriftPixels = 4f;

    // ══════════════════════════════════════════
    // 時序（施工單第四節）
    // ══════════════════════════════════════════
    [Header("時序　一頁＝淡入→停留→淡出→空白")]
    public float fadeIn = 0.5f;
    public float fadeOut = 0.5f;
    public float gap = 0.3f;

    [Header("停留　T ＝ holdBase ＋ holdPerChar × 該頁字數")]
    public float holdBase = 0.9f;
    public float holdPerChar = 0.15f;
    public float holdMin = 2.0f;
    public float holdMax = 6.5f;

    [Header("黑幕進出")]
    public float curtainIn = 0.8f;
    [Tooltip("最後一頁淡出後，全黑停多久")]
    public float curtainTailHold = 0.5f;
    public float curtainOut = 0.8f;

    // ══════════════════════════════════════════
    // 跳過（施工單第四節）
    // ══════════════════════════════════════════
    [Header("跳過")]
    public bool allowSkip = true;
    [Tooltip("單頁最短顯示秒數，這之內按鍵無效（防誤觸）")]
    public float minShowBeforeSkip = 1.0f;
    [Tooltip("長按這個鍵可跳過整段。給展場工作人員重置用，不對玩家說明")]
    public KeyCode skipAllKey = KeyCode.Escape;
    public float skipAllHoldSeconds = 1.5f;

    // ══════════════════════════════════════════
    // 內部狀態
    // ══════════════════════════════════════════
    private static StoryCardPlayer _instance;
    private Canvas _canvas;
    private Image _curtain;
    private TextMeshProUGUI _label;
    private CanvasGroup _labelGroup;
    private RectTransform _labelRect;
    private bool _built;
    private bool _playing;
    private bool _skipRest;
    private bool _paper;   // 這一次播放是不是紙卡

    // 照片頁
    private DiaryPhotoPage _pendingPhoto;   // 這一次播放要先出的照片頁（沒有＝null）
    private CanvasGroup _photoGroup;
    private Image _photoImg;
    // 相片停的位置（1920×1080 參考解析度）。★11/25 拿掉筆刷符號後，相片從 (0,150) 移到畫面正中。
    // 不是 (0,0)：相片圖切出來的範圍連陰影一起算（陰影偏右下），
    // 往右 7、往下 10，相紙本身才會剛好在正中間（三張圖一樣）。
    private static readonly Vector2 PhotoRestPos = new Vector2(7f, -10f);
    private Image _glyphImg;
    private TextMeshProUGUI _dateLabel;
    private bool _photoBuilt;
    private bool _paperLoadTried;
    private Sprite _activePaperSprite;   // 這一次播放實際用的紙紋（每份日誌可以不同）
    private int _driftToken;             // 換頁時遞增，讓上一頁的緩升協程自己停下
    private bool _pausedByMe;            // 這次的 Time.timeScale=0 是不是我設的
    private static readonly Dictionary<string, Sprite> _spriteCache = new Dictionary<string, Sprite>();

    /// <summary>正在播卡片。轉場程式可以用這個判斷要不要放行。</summary>
    public bool IsPlaying { get { return _playing; } }

    /// <summary>
    /// ★1106 估算一張卡從開始到最後一頁淡出的秒數（黑幕淡入＋每頁淡入／停留／淡出＋頁間空白）。
    /// 讓同時進行的演出（綠洲下沉）可以把節奏排成「剛好跟字一起結束」。不含最後 0.35 秒的交接。
    /// </summary>
    public float EstimateSeconds(string cardId)
    {
        Card c = FindCard(cardId);
        if (c == null || c.pages == null || c.pages.Length == 0) return 6f;
        float s = curtainIn;
        for (int i = 0; i < c.pages.Length; i++)
        {
            string pg = c.pages[i] != null ? c.pages[i] : "";
            s += fadeIn + Mathf.Max(HoldSecondsFor(pg), c.minHoldSeconds) + fadeOut;
            if (i < c.pages.Length - 1) s += gap;
        }
        return Mathf.Max(3f, s);
    }

    public static StoryCardPlayer Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = Object.FindObjectOfType<StoryCardPlayer>();
            }
            if (_instance == null)
            {
                GameObject go = new GameObject("StoryCardPlayer");
                _instance = go.AddComponent<StoryCardPlayer>();
            }
            return _instance;
        }
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Object.Destroy(gameObject);
            return;
        }
        _instance = this;
        Object.DontDestroyOnLoad(gameObject);

        if (cards == null || cards.Count == 0)
        {
            cards = BuildDefaultCards();
        }
        if (diaryPhotoPages == null || diaryPhotoPages.Count == 0)
        {
            diaryPhotoPages = BuildDefaultDiaryPhotoPages();
        }
        AutoHookCollectibleNotes();
    }

    /// <summary>
    /// 幫場景裡每一張日誌紙（CollectibleNote）自動補上 StoryCardNoteHook：
    /// 撿到第 1／2／3 張 → D1／D2／D3。組員之後加紙也不用手掛。
    /// </summary>
    private static void AutoHookCollectibleNotes()
    {
        CollectibleNote[] notes = Object.FindObjectsByType<CollectibleNote>(FindObjectsSortMode.None);
        for (int i = 0; i < notes.Length; i++)
        {
            if (notes[i] != null && notes[i].GetComponent<StoryCardNoteHook>() == null)
            {
                notes[i].gameObject.AddComponent<StoryCardNoteHook>();
            }
        }
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        // ★播放旗標一定要歸零：PlayerMovement 現在會依這個旗標硬鎖玩家，
        //   協程被中途砍掉的話旗標會留在 true，玩家就永遠動不了。
        _playing = false;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        // ★安全網三：播放器被關掉或銷毀時，絕不把世界留在暫停狀態
        ReleaseTimePause(1f);
    }

    /// <summary>
    /// ★關鍵：Play(cardId, true) 播完會維持全黑，把畫面交給呼叫端載入場景。
    /// 這支 Canvas 是 DontDestroyOnLoad，如果沒人收，新場景會一直黑著。
    /// 所以新場景載完就自己把黑幕淡掉，呼叫端不用做任何事。
    /// </summary>
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // ★安全網二：換場景時若還停著卻沒在播卡，立刻解除（避免整個遊戲凍住）
        if (_pausedByMe && !_playing) ReleaseTimePause(1f);

        // 播放器是 DontDestroyOnLoad：新場景的日誌紙也要補掛鉤；有日誌的關卡重新載入時，日誌張數從 0 算
        if (Object.FindFirstObjectByType<CollectibleNote>() != null) StoryCardNoteHook.ResetCount();
        AutoHookCollectibleNotes();

        if (_playing) return;
        if (!_built || _canvas == null || !_canvas.enabled) return;
        StartCoroutine(AutoReleaseRoutine());
    }

    private IEnumerator AutoReleaseRoutine()
    {
        yield return WaitUnscaled(curtainTailHold);
        yield return FadeCurtain(1f, 0f, curtainOut);
        SetCurtainAlpha(0f);
        if (_canvas != null) _canvas.enabled = false;
    }

    // ══════════════════════════════════════════
    // 對外唯一入口
    // ══════════════════════════════════════════

    /// <summary>
    /// 播一張卡。
    /// </summary>
    /// <param name="cardId">M1 / M2 / M3 / M4 / M5</param>
    /// <param name="screenAlreadyBlack">
    /// 呼叫端已經把畫面蓋黑了（例如 SceneTransitionZone 的 fadeImage）。
    /// true 時不做黑幕淡入淡出，播完維持全黑交還給呼叫端。
    /// </param>
    public IEnumerator Play(string cardId, bool screenAlreadyBlack)
    {
        // 畫面已經是黑的 → 兩頭都不做黑幕；否則兩頭都做
        yield return Play(cardId, !screenAlreadyBlack, !screenAlreadyBlack);
    }

    /// <summary>
    /// 完整版：分別控制黑幕的進與出。
    /// (true,  true )　同場景播卡：自己淡入、自己淡出　　　　　　StoryCardTrigger
    /// (false, false)　呼叫端已經黑屏：播完維持黑，交還呼叫端　 SceneTransitionZone 六行版
    /// (true,  false)　自己淡入黑幕，播完維持黑，接著載場景　　 StoryCardZoneHook 零改動版
    /// </summary>
    public IEnumerator Play(string cardId, bool curtainFadeIn, bool curtainFadeOut)
    {
        Card card = FindCard(cardId);
        if (card == null || card.pages == null || card.pages.Length == 0)
        {
            Debug.LogWarning("[StoryCardPlayer] 找不到卡片或卡片是空的：" + cardId);
            yield break;
        }
        _paper = card.style == CardStyle.Paper;
        _pendingPhoto = (_paper && diaryPhotoEnabled) ? FindDiaryPhoto(cardId) : null;
        // Overlay：幕只到 overlayAlpha，畫面在字後面繼續演；其他樣式照舊全遮
        float curtainMax = card.style == CardStyle.Overlay ? Mathf.Clamp01(overlayAlpha) : 1f;
        _wantBehind = card.style == CardStyle.Overlay && overlayBehindPlayer;   // ★1019
        _currentCardId = cardId;
        yield return PlayPages(card.pages, curtainFadeIn, curtainFadeOut, curtainMax, card.minHoldSeconds);
    }

    public IEnumerator Play(string cardId)
    {
        yield return Play(cardId, true, true);
    }

    /// <summary>
    /// ★給觸發器用的版本：協程掛在播放器（DontDestroyOnLoad）自己身上。
    /// 呼叫端的 GameObject 就算在換場景時被銷毀，卡片仍會播完、黑幕仍會收掉。
    /// 直接 yield return Instance.Play(...) 的話，宿主一死畫面會永遠卡黑。
    /// </summary>
    public Coroutine PlayDetached(string cardId, bool curtainFadeIn, bool curtainFadeOut)
    {
        return StartCoroutine(Play(cardId, curtainFadeIn, curtainFadeOut));
    }

    /// <summary>
    /// ★宿主可能當場被銷毀時用這個（例：撿到會消失的日誌紙）：
    /// 凍結與解凍都由播放器自己管，卡片播完一定會把玩家還回來。
    /// </summary>
    public Coroutine PlayFrozen(string cardId, PlayerMovement pm)
    {
        return StartCoroutine(PlayFrozenRoutine(cardId, pm));
    }

    private IEnumerator PlayFrozenRoutine(string cardId, PlayerMovement pm)
    {
        if (pm != null) pm.isCutsceneFrozen = true;
        // ★世界暫停：撿紙引發的其他演出（巨石消散特寫、窒息計時、紙的縮小動畫）
        //   全部等卡片播完才繼續，玩家一段都不會錯過。
        //   卡片本身全走 unscaledDeltaTime，暫停中照播。
        float prevTimeScale = Time.timeScale;
        if (prevTimeScale <= 0f) prevTimeScale = 1f;   // 別把別人設的 0 記成常態
        Time.timeScale = 0f;
        _pausedByMe = true;
        try
        {
            yield return Play(cardId, true, true);
        }
        finally
        {
            // ★安全網一：不管正常結束、被中止還是拋例外，一定還原
            ReleaseTimePause(prevTimeScale);
            if (pm != null) pm.isCutsceneFrozen = false;
        }
    }

    /// <summary>把暫停的世界還回去。重複呼叫安全。</summary>
    private void ReleaseTimePause(float restoreTo)
    {
        if (!_pausedByMe) return;
        _pausedByMe = false;
        Time.timeScale = restoreTo > 0f ? restoreTo : 1f;
    }

    public IEnumerator PlayPages(string[] pages, bool curtainFadeIn, bool curtainFadeOut, float curtainMax = 1f, float minHold = 0f)
    {
        curtainMax = Mathf.Clamp(curtainMax, 0.05f, 1f);
        if (pages == null || pages.Length == 0) yield break;

        _playing = true;
        _skipRest = false;
        EnsureBuilt();

        // 紙卡第一次播放時，若沒手動指定紙紋圖，試著從 Resources 載一張
        if (_paper && paperSprite == null && !_paperLoadTried && !string.IsNullOrEmpty(paperResourcePath))
        {
            _paperLoadTried = true;
            paperSprite = LoadSpriteFromResources(paperResourcePath);
        }
        // 這一份日誌若指定了自己的紙紋（日誌隨閱讀順序老化），這一次播放用它
        _activePaperSprite = _paper ? paperSprite : null;
        if (_paper && _pendingPhoto != null && !string.IsNullOrEmpty(_pendingPhoto.paperResource))
        {
            Sprite perCardPaper = LoadSpriteFromResources(_pendingPhoto.paperResource);
            if (perCardPaper != null) _activePaperSprite = perCardPaper;
        }

        _canvas.enabled = true;
        // ★1019 Overlay 卡：整張卡（幕＋字）畫在她後面；其他卡照舊在最上層
        if (_wantBehind) { _wantBehind = false; if (!EnterBehind()) ExitBehind(); }
        else ExitBehind();
        if (_curtain != null) _curtain.sprite = _paper ? _activePaperSprite : null;
        if (_label != null) _label.color = _paper ? paperInkColor : textColor;
        SetCurtainAlpha(curtainFadeIn ? 0f : curtainMax);
        SetLabelAlpha(0f);
        _label.text = "";

        // 黑幕淡入（Overlay 只淡到 curtainMax）
        if (curtainFadeIn && curtainIn > 0f)
        {
            yield return FadeCurtain(0f, curtainMax, curtainIn);
        }
        SetCurtainAlpha(curtainMax);

        // ── 照片頁（只有日誌卡有；照片缺檔就跳過，只播文字，不卡流程）──
        DiaryPhotoPage photoCfg = _pendingPhoto;
        _pendingPhoto = null;
        if (photoCfg != null && !_skipRest)
        {
            Sprite photo = LoadSpriteFromResources(photoCfg.photoResource);
            if (photo == null)
            {
                Debug.LogWarning("[StoryCardPlayer] 找不到日誌照片資源 Resources/" + photoCfg.photoResource + "，這次只播文字。");
            }
            else
            {
                EnsurePhotoBuilt();
                _photoImg.sprite = photo;
                _photoImg.rectTransform.localRotation = Quaternion.Euler(0f, 0f, photoCfg.tiltDegrees);
                Sprite glyph = LoadSpriteFromResources(photoCfg.glyphResource);
                _glyphImg.sprite = glyph;
                _glyphImg.enabled = glyph != null;
                _dateLabel.text = photoCfg.dateText != null ? photoCfg.dateText : "";
                if (_label != null && _label.font != null) _dateLabel.font = _label.font;

                // 符號慢半拍：先看照片，才看見她畫的記號
                if (glyph != null && glyphDelay > 0.001f)
                {
                    Color gc = _glyphImg.color;
                    _glyphImg.color = new Color(gc.r, gc.g, gc.b, 0f);
                    StartCoroutine(FadeImageAlpha(_glyphImg, 1f, 0.5f, glyphDelay));
                }
                else if (glyph != null)
                {
                    Color gc = _glyphImg.color;
                    _glyphImg.color = new Color(gc.r, gc.g, gc.b, 1f);
                }

                yield return PhotoSettleIn(photoCfg.tiltDegrees);
                yield return Hold(diaryPhotoHold);
                yield return FadeGroup(_photoGroup, 1f, 0f, fadeOut);
                SetGroupAlpha(_photoGroup, 0f);
                if (!_skipRest) yield return WaitUnscaled(gap);
            }
        }

        for (int i = 0; i < pages.Length; i++)
        {
            if (_skipRest) break;

            string page = pages[i] != null ? pages[i] : "";
            _label.text = page;
            try
            {
                _label.ForceMeshUpdate();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[StoryCardPlayer] ForceMeshUpdate 警告: {ex.Message}");
            }

            // ★1019 卡畫在她後面：這一頁的字如果會被她擋到，整段挪到她下面（放不下就上面）
            _labelBaseY = (_behind && avoidPlayerWhenBehind) ? AvoidPlayerY(i) : DefaultLabelY();
            if (_labelRect != null) _labelRect.anchoredPosition = new Vector2(0f, _labelBaseY);

            // 這一頁的緩升（換頁或跳過時 token 一變就自己停）
            _driftToken++;
            if (pageDriftPixels > 0.01f && _labelRect != null)
            {
                StartCoroutine(DriftLabel(_driftToken, fadeIn + Mathf.Max(HoldSecondsFor(page), minHold) + fadeOut));
            }

            yield return FadeLabel(0f, 1f, fadeIn);
            yield return Hold(Mathf.Max(HoldSecondsFor(page), minHold));
            yield return FadeLabel(1f, 0f, fadeOut);

            if (i < pages.Length - 1)
            {
                yield return WaitUnscaled(gap);
            }
        }

        SetLabelAlpha(0f);
        _label.text = "";
        _driftToken++;   // 停掉最後一頁的緩升
        _labelBaseY = float.NaN;
        if (_labelRect != null)
        {
            _labelRect.anchoredPosition = new Vector2(0f, (0.5f - verticalPercent) * 1080f);
        }

        // 交還畫面
        if (curtainFadeOut)
        {
            yield return WaitUnscaled(curtainTailHold);
            if (curtainOut > 0f)
            {
                yield return FadeCurtain(curtainMax, 0f, curtainOut);
            }
            SetCurtainAlpha(0f);
            _canvas.enabled = false;
            ExitBehind();
        }
        else
        {
            // 維持全黑，讓呼叫端接手載入場景。
            // Overlay 卡此時只有 curtainMax 的暗度 → 先補到全黑，交接才不會露出半透明的畫面。
            if (_behind)
            {
                // ★1019 卡畫在她後面（M2／M3／M4）：直接切回最上層的話，她會「啪」一下變暗。
                //   改成最上層另淡入一張黑，「她＋畫面」一起暗到全黑，全黑之後才把卡片收回最上層。
                yield return FadeHandoff(0f, 1f, 0.35f);
                ExitBehind();
                SetCurtainAlpha(1f);
                SetHandoffAlpha(0f);   // 同一幀：卡片的黑幕已經全黑在最上層，看不出交換
            }
            else
            {
                ExitBehind();
                if (curtainMax < 0.999f)
                {
                    yield return FadeCurtain(curtainMax, 1f, 0.35f);
                }
            }
            SetCurtainAlpha(1f);
            // 新場景載完後 OnSceneLoaded 會自己把黑幕淡掉。
            _canvas.enabled = true;
        }

        _playing = false;
    }

    // ══════════════════════════════════════════
    // ★1019 卡片畫在她後面（Overlay 卡）
    //   畫布改成「跟著主鏡頭」（ScreenSpaceCamera），平面放在她後面 behindDistance 公尺。
    //   她是實心的 3D 模型、會寫深度，所以她擋到的字自然被擋住；背景（雲、廢墟、龍捲風）照樣被字和幕蓋住。
    //   要全黑交接（換場景）前一定先回到最上層（ExitBehind），黑幕才蓋得住她。
    // ══════════════════════════════════════════
    private bool EnterBehind()
    {
        if (_canvas == null) return false;
        Camera cam = Camera.main;
        Transform p = FindBehindPlayer();
        if (cam == null || p == null) return false;
        float d = Vector3.Dot(p.position - cam.transform.position, cam.transform.forward) + behindDistance;
        if (d <= cam.nearClipPlane + 0.05f || d >= cam.farClipPlane - 0.05f) return false;
        _canvas.renderMode = RenderMode.ScreenSpaceCamera;
        _canvas.worldCamera = cam;
        _canvas.planeDistance = d;
        _canvas.sortingOrder = sortingOrder;
        _behind = true;
        _behindCam = cam;
        return true;
    }

    private void ExitBehind()
    {
        if (!_behind || _canvas == null) { _behind = false; return; }
        _behind = false;
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.worldCamera = null;
        _canvas.sortingOrder = sortingOrder;
    }

    // ★1019 交接黑幕：卡在她後面時，要全黑交接用。獨立一張最上層的畫布（比卡片高一層），只在那 0.35 秒出現。
    private Canvas _handoffCanvas;
    private Image _handoffImg;

    private void EnsureHandoffBuilt()
    {
        if (_handoffCanvas != null) return;
        GameObject go = new GameObject("StoryCardHandoff");
        go.transform.SetParent(transform, false);   // 跟 StoryCardCanvas 並排（不是它的子物件），才會是獨立的最上層畫布
        _handoffCanvas = go.AddComponent<Canvas>();
        _handoffCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _handoffCanvas.sortingOrder = sortingOrder + 1;
        GameObject imgGo = new GameObject("Black");
        imgGo.transform.SetParent(go.transform, false);
        _handoffImg = imgGo.AddComponent<Image>();
        _handoffImg.color = new Color(bgColor.r, bgColor.g, bgColor.b, 0f);
        _handoffImg.raycastTarget = false;
        RectTransform r = _handoffImg.rectTransform;
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = Vector2.zero;
        r.offsetMax = Vector2.zero;
        _handoffCanvas.enabled = false;
    }

    private IEnumerator FadeHandoff(float from, float to, float duration)
    {
        EnsureHandoffBuilt();
        _handoffCanvas.sortingOrder = sortingOrder + 1;
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            SetHandoffAlpha(Mathf.Lerp(from, to, Mathf.Clamp01(t / Mathf.Max(0.001f, duration))));
            yield return null;
        }
        SetHandoffAlpha(to);
    }

    private void SetHandoffAlpha(float a)
    {
        if (_handoffImg == null) return;
        _handoffImg.color = new Color(bgColor.r, bgColor.g, bgColor.b, a);
        _handoffCanvas.enabled = a > 0.001f;
    }

    private float DefaultLabelY()
    {
        return (0.5f - verticalPercent) * 1080f;
    }

    /// <summary>
    /// ★1019 卡畫在她後面時，她站在字的位置就會擋掉幾個字（實測：風暴 M2 她在畫面正中間，擋掉「我只」「的不」）。
    /// 每一頁開始時看她在畫面上的範圍：字的那一塊會碰到她，就整段挪到她下面；下面放不下才放上面；都放不下就照舊。
    /// 只挪位置，字一個都不改。
    /// </summary>
    private float AvoidPlayerY(int pageIndex)
    {
        float y0 = DefaultLabelY();
        if (_label == null || _labelRect == null || _canvas == null) return y0;
        Camera cam = _behindCam != null ? _behindCam : Camera.main;
        Transform p = FindBehindPlayer();
        if (cam == null || p == null) return y0;

        // 她的模型（只算網格，不算泡泡粒子之類）在世界裡的範圍
        Bounds wb = new Bounds();
        bool has = false;
        foreach (Renderer r in p.GetComponentsInChildren<Renderer>())
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) continue;
            if (!has) { wb = r.bounds; has = true; }
            else wb.Encapsulate(r.bounds);
        }
        if (!has) return y0;

        // 投到畫布座標（畫布中心＝0，往上為正）
        RectTransform canvasRt = _canvas.transform as RectTransform;
        if (canvasRt == null) return y0;
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 max = new Vector2(float.MinValue, float.MinValue);
        Vector3 c = wb.center, e = wb.extents;
        for (int k = 0; k < 8; k++)
        {
            Vector3 corner = c + new Vector3((k & 1) == 0 ? -e.x : e.x, (k & 2) == 0 ? -e.y : e.y, (k & 4) == 0 ? -e.z : e.z);
            Vector3 sp = cam.WorldToScreenPoint(corner);
            Vector2 lp;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, sp, cam, out lp)) continue;
            min = Vector2.Min(min, lp);
            max = Vector2.Max(max, lp);
        }
        if (min.x > max.x) return y0;
        Rect her = Rect.MinMaxRect(min.x - avoidMargin, min.y - avoidMargin, max.x + avoidMargin, max.y + avoidMargin);

        // 這一頁的字實際佔的範圍（label 自己的座標；label 錨在畫布中心）
        Bounds tb = _label.textBounds;
        if (tb.size.x <= 0.01f || tb.size.y <= 0.01f) return y0;
        if (!TextRectAt(tb, y0).Overlaps(her)) return y0;

        float halfH = canvasRt.rect.height * 0.5f - 40f;   // 上下各留一點邊
        float below = her.yMin - tb.max.y;                 // 字的頂端貼在她腳下（含留白）
        float above = her.yMax - tb.min.y;                 // 字的底端貼在她頭上（含留白）
        bool okBelow = below + tb.min.y >= -halfH;
        bool okAbove = above + tb.max.y <= halfH;
        float y = y0;
        if (okBelow && okAbove) y = Mathf.Abs(below - y0) <= Mathf.Abs(above - y0) ? below : above;
        else if (okBelow) y = below;
        else if (okAbove) y = above;
        if (!Mathf.Approximately(y, y0))
            Debug.Log($"【文字卡】★1019 {_currentCardId} 第 {pageIndex + 1} 頁：她站在字的位置，整段字往{(y < y0 ? "下" : "上")}挪 {Mathf.Abs(y - y0):F0}（畫面高 1080 計），她跟字都不被擋");
        else
            Debug.Log($"【文字卡】★1019 {_currentCardId} 第 {pageIndex + 1} 頁：她太大、上下都放不下，字照原位");
        return y;
    }

    private static Rect TextRectAt(Bounds tb, float y)
    {
        return Rect.MinMaxRect(tb.min.x, y + tb.min.y, tb.max.x, y + tb.max.y);
    }

    private Transform FindBehindPlayer()
    {
        if (_behindPlayer == null && Time.unscaledTime >= _nextBehindLookup)
        {
            _nextBehindLookup = Time.unscaledTime + 0.25f;
            PlayerMovement pm = FindAnyObjectByType<PlayerMovement>();
            if (pm != null) _behindPlayer = pm.transform;
        }
        return _behindPlayer;
    }

    private void LateUpdate()
    {
        if (!_behind || _canvas == null) return;
        Camera cam = Camera.main;
        if (cam == null) { ExitBehind(); return; }
        if (cam != _behindCam) { _canvas.worldCamera = cam; _behindCam = cam; }
        Transform p = FindBehindPlayer();
        if (p == null) return;
        float d = Vector3.Dot(p.position - cam.transform.position, cam.transform.forward) + behindDistance;
        if (d > cam.nearClipPlane + 0.05f && d < cam.farClipPlane - 0.05f) _canvas.planeDistance = d;
    }

    /// <summary>改層級（結局名單的 canvas 也是 10000，卡片要壓在它上面時先叫這個）。</summary>
    public void SetSortingOrder(int order)
    {
        sortingOrder = order;
        if (_canvas != null) _canvas.sortingOrder = order;
    }

    /// <summary>把維持中的黑幕「淡出」收掉（前導序列用；ReleaseCurtain 是瞬間版）。</summary>
    public void ReleaseCurtainSmooth()
    {
        if (_canvas == null || !_canvas.enabled || _playing) return;
        StartCoroutine(AutoReleaseRoutine());
    }

    /// <summary>呼叫端載入完場景後叫這個，把黑幕收掉。</summary>
    public void ReleaseCurtain()
    {
        if (_canvas != null)
        {
            ExitBehind();
            SetCurtainAlpha(0f);
            SetLabelAlpha(0f);
            SetGroupAlpha(_photoGroup, 0f);
            if (_curtain != null) _curtain.raycastTarget = false;
            _canvas.enabled = false;
        }
        SetHandoffAlpha(0f);   // ★1019 交接黑幕也收掉（中途被 ForceStopAll 砍掉時不會留一張黑）
    }

    /// <summary>強制停止所有卡片播放與黑幕，恢復 TimeScale 與點擊穿透</summary>
    public void ForceStopAll()
    {
        StopAllCoroutines();
        _playing = false;
        _pausedByMe = false;
        Time.timeScale = 1f;
        ReleaseCurtain();
    }

    public bool HasCard(string cardId)
    {
        return FindCard(cardId) != null;
    }

    private Card FindCard(string cardId)
    {
        if (string.IsNullOrEmpty(cardId) || cards == null) return null;
        for (int i = 0; i < cards.Count; i++)
        {
            if (cards[i] != null && cards[i].cardId == cardId) return cards[i];
        }
        return null;
    }

    private DiaryPhotoPage FindDiaryPhoto(string cardId)
    {
        if (string.IsNullOrEmpty(cardId) || diaryPhotoPages == null) return null;
        for (int i = 0; i < diaryPhotoPages.Count; i++)
        {
            DiaryPhotoPage p = diaryPhotoPages[i];
            if (p != null && p.cardId == cardId && !string.IsNullOrEmpty(p.photoResource)) return p;
        }
        return null;
    }

    /// <summary>
    /// 從 Resources 載圖。先試 Sprite（Sprite 型匯入），
    /// 不行再載 Texture2D 執行時包成 Sprite——所以 PNG 用預設匯入設定就能用。
    /// 找不到會把 null 記進快取，之後不再重找。
    /// </summary>
    private static Sprite LoadSpriteFromResources(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        Sprite s;
        if (_spriteCache.TryGetValue(path, out s)) return s;
        s = Resources.Load<Sprite>(path);
        if (s == null)
        {
            Texture2D t = Resources.Load<Texture2D>(path);
            if (t != null)
            {
                s = Sprite.Create(t, new Rect(0f, 0f, t.width, t.height), new Vector2(0.5f, 0.5f), 100f);
            }
        }
        _spriteCache[path] = s;
        return s;
    }

    // ══════════════════════════════════════════
    // 時序計算
    // ══════════════════════════════════════════
    public float HoldSecondsFor(string page)
    {
        int n = CountChars(page);
        float t = holdBase + holdPerChar * n;
        return Mathf.Clamp(t, holdMin, holdMax);
    }

    private static int CountChars(string page)
    {
        if (string.IsNullOrEmpty(page)) return 0;
        int n = 0;
        for (int i = 0; i < page.Length; i++)
        {
            char c = page[i];
            if (c != '\n' && c != '\r') n++;
        }
        return n;
    }

    // ══════════════════════════════════════════
    // 等待與淡入淡出　★全部用 unscaledDeltaTime
    //   轉場時 Time.timeScale 可能被設 0，用 deltaTime 會卡死在第一頁
    // ══════════════════════════════════════════
    private IEnumerator Hold(float seconds)
    {
        float t = 0f;
#if ENABLE_LEGACY_INPUT_MANAGER
        float holdKeyTime = 0f;
#endif
        while (t < seconds)
        {
            t += Time.unscaledDeltaTime;

#if ENABLE_LEGACY_INPUT_MANAGER
            if (allowSkip)
            {
                if (Input.GetKey(skipAllKey))
                {
                    holdKeyTime += Time.unscaledDeltaTime;
                    if (holdKeyTime >= skipAllHoldSeconds)
                    {
                        _skipRest = true;
                        yield break;
                    }
                }
                else
                {
                    holdKeyTime = 0f;
                }

                if (t >= minShowBeforeSkip && Input.anyKeyDown)
                {
                    yield break;
                }
            }
#endif
            yield return null;
        }
    }

    private IEnumerator WaitUnscaled(float seconds)
    {
        float t = 0f;
        while (t < seconds)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }
    }

    private IEnumerator FadeLabel(float from, float to, float duration)
    {
        if (duration <= 0f) { SetLabelAlpha(to); yield break; }
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            SetLabelAlpha(Mathf.Lerp(from, to, Mathf.Clamp01(t / duration)));
            yield return null;
        }
        SetLabelAlpha(to);
    }

    private IEnumerator FadeCurtain(float from, float to, float duration)
    {
        if (duration <= 0f) { SetCurtainAlpha(to); yield break; }
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            SetCurtainAlpha(Mathf.Lerp(from, to, Mathf.Clamp01(t / duration)));
            yield return null;
        }
        SetCurtainAlpha(to);
    }

    /// <summary>
    /// 照片頁進場：「把照片放下來」。
    /// 淡入的同時，照片從下方 photoSettlePixels 落定、傾角從放大值回正（ease-out）。
    /// </summary>
    private IEnumerator PhotoSettleIn(float tiltDeg)
    {
        RectTransform pr = _photoImg != null ? _photoImg.rectTransform : null;
        float dur = fadeIn > 0f ? fadeIn : 0.001f;
        float drop = photoSettlePixels;
        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / dur);
            float e = 1f - (1f - k) * (1f - k);   // ease-out
            if (_photoGroup != null) _photoGroup.alpha = k;
            if (pr != null && drop > 0.01f)
            {
                pr.anchoredPosition = new Vector2(PhotoRestPos.x, PhotoRestPos.y - drop * (1f - e));
                pr.localRotation = Quaternion.Euler(0f, 0f, tiltDeg * (1f + 0.7f * (1f - e)));
            }
            yield return null;
        }
        if (_photoGroup != null) _photoGroup.alpha = 1f;
        if (pr != null)
        {
            pr.anchoredPosition = PhotoRestPos;
            pr.localRotation = Quaternion.Euler(0f, 0f, tiltDeg);
        }
    }

    /// <summary>把一張 Image 的 alpha 從 0 淡到 to（等 delay 秒才開始）。給符號慢半拍用。</summary>
    private IEnumerator FadeImageAlpha(Image img, float to, float duration, float delay)
    {
        if (img == null) yield break;
        Color c = img.color;
        float t = 0f;
        while (t < delay) { t += Time.unscaledDeltaTime; yield return null; }
        t = 0f;
        float dur = duration > 0f ? duration : 0.001f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            if (img == null) yield break;
            img.color = new Color(c.r, c.g, c.b, Mathf.Lerp(0f, to, Mathf.Clamp01(t / dur)));
            yield return null;
        }
        img.color = new Color(c.r, c.g, c.b, to);
    }

    /// <summary>一頁文字顯示期間的緩升：整段時間內勻速上浮 pageDriftPixels 像素，像呼吸。</summary>
    private IEnumerator DriftLabel(int token, float duration)
    {
        if (_labelRect == null || duration <= 0f) yield break;
        float baseY = float.IsNaN(_labelBaseY) ? DefaultLabelY() : _labelBaseY;   // ★1019 挪開過就從新位置緩升
        float t = 0f;
        while (t < duration && token == _driftToken)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / duration);
            _labelRect.anchoredPosition = new Vector2(0f, baseY - pageDriftPixels * 0.5f + pageDriftPixels * k);
            yield return null;
        }
    }

    private IEnumerator FadeGroup(CanvasGroup g, float from, float to, float duration)
    {
        if (g == null) yield break;
        if (duration <= 0f) { g.alpha = to; yield break; }
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            g.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(t / duration));
            yield return null;
        }
        g.alpha = to;
    }

    private static void SetGroupAlpha(CanvasGroup g, float a)
    {
        if (g != null) g.alpha = a;
    }

    private void SetLabelAlpha(float a)
    {
        if (_labelGroup != null) _labelGroup.alpha = a;
    }

    private void SetCurtainAlpha(float a)
    {
        if (_curtain != null)
        {
            Color c = _paper
                ? (_activePaperSprite != null ? Color.white : paperColor)
                : bgColor;
            _curtain.color = new Color(c.r, c.g, c.b, a);
        }
    }

    // ══════════════════════════════════════════
    // 建畫面（照 SceneTransitionController 的做法）
    // ══════════════════════════════════════════
    private void EnsureBuilt()
    {
        if (_built) return;

        GameObject canvasGo = new GameObject("StoryCardCanvas");
        canvasGo.transform.SetParent(transform, false);

        _canvas = canvasGo.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = sortingOrder;

        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // 黑幕：整面，吃掉點擊
        GameObject curtainGo = new GameObject("Curtain");
        curtainGo.transform.SetParent(canvasGo.transform, false);
        _curtain = curtainGo.AddComponent<Image>();
        _curtain.color = new Color(bgColor.r, bgColor.g, bgColor.b, 0f);
        _curtain.raycastTarget = true;
        // ★ AddComponent<Image>() / AddComponent<TextMeshProUGUI>() 會自動把 Transform
        //   換成 RectTransform。這時再 AddComponent<RectTransform>() 會失敗並回傳 null，
        //   下面整段設定就被 if 擋掉——黑幕會停在預設的 100×100 置中小方塊，
        //   看起來就是「沒有蓋滿全螢幕、也看不出淡入淡出」。改用既有的 rectTransform。
        RectTransform cr = _curtain.rectTransform;
        if (cr != null)
        {
            cr.anchorMin = new Vector2(0f, 0f);
            cr.anchorMax = new Vector2(1f, 1f);
            cr.offsetMin = new Vector2(0f, 0f);
            cr.offsetMax = new Vector2(0f, 0f);
        }

        // 文字
        GameObject labelGo = new GameObject("StoryCardText");
        labelGo.transform.SetParent(canvasGo.transform, false);
        _label = labelGo.AddComponent<TextMeshProUGUI>();
        _labelGroup = labelGo.AddComponent<CanvasGroup>();
        if (_labelGroup != null) _labelGroup.alpha = 0f;

        ApplyTextStyle();

        // ★同上：TextMeshProUGUI 已經帶了 RectTransform，不能再 AddComponent。
        _labelRect = _label.rectTransform;
        if (_labelRect != null)
        {
            _labelRect.anchorMin = new Vector2(0.5f, 0.5f);
            _labelRect.anchorMax = new Vector2(0.5f, 0.5f);
            _labelRect.pivot = new Vector2(0.5f, 0.5f);
            _labelRect.sizeDelta = new Vector2(blockWidth, 540f);
            // 0.55 ＝ 中心略低於中線
            _labelRect.anchoredPosition = new Vector2(0f, (0.5f - verticalPercent) * 1080f);
        }

        _canvas.enabled = false;
        _built = true;
    }

    /// <summary>
    /// 照片頁的三件東西：相片（含烙好的白邊）、白邊上的日期、頁面下方的筆刷符號。
    /// （★11/25 起三頁都不放筆刷符號，相片在畫面正中；符號的物件還在，glyphResource 有填才會顯示）
    /// 位置全部照 1920×1080 參考解析度排，CanvasScaler 會自己縮。
    /// </summary>
    private void EnsurePhotoBuilt()
    {
        if (_photoBuilt) return;
        EnsureBuilt();

        GameObject rootGo = new GameObject("DiaryPhotoPage");
        rootGo.transform.SetParent(_canvas.transform, false);
        RectTransform rootRect = rootGo.AddComponent<RectTransform>();
        if (rootRect != null)
        {
            rootRect.anchorMin = new Vector2(0.5f, 0.5f);
            rootRect.anchorMax = new Vector2(0.5f, 0.5f);
            rootRect.pivot = new Vector2(0.5f, 0.5f);
            rootRect.sizeDelta = new Vector2(0f, 0f);
            rootRect.anchoredPosition = new Vector2(0f, 0f);
        }
        _photoGroup = rootGo.AddComponent<CanvasGroup>();
        if (_photoGroup != null) _photoGroup.alpha = 0f;

        // 相片（1024×1024 的圖裡已含相紙白邊與陰影），整張微傾
        GameObject photoGo = new GameObject("DiaryPhoto");
        photoGo.transform.SetParent(rootGo.transform, false);
        _photoImg = photoGo.AddComponent<Image>();
        _photoImg.raycastTarget = false;
        _photoImg.preserveAspect = true;
        RectTransform pr = _photoImg.rectTransform;
        if (pr != null)
        {
            pr.anchorMin = new Vector2(0.5f, 0.5f);
            pr.anchorMax = new Vector2(0.5f, 0.5f);
            pr.pivot = new Vector2(0.5f, 0.5f);
            pr.sizeDelta = new Vector2(720f, 720f);
            pr.anchoredPosition = PhotoRestPos;
        }

        // 日期：寫在相紙下緣白邊上，跟著相片一起微傾
        GameObject dateGo = new GameObject("DiaryDate");
        dateGo.transform.SetParent(photoGo.transform, false);
        _dateLabel = dateGo.AddComponent<TextMeshProUGUI>();
        _dateLabel.raycastTarget = false;
        _dateLabel.alignment = TextAlignmentOptions.Center;
        _dateLabel.fontSize = 34f;
        _dateLabel.characterSpacing = 6f;
        _dateLabel.color = new Color(paperInkColor.r, paperInkColor.g, paperInkColor.b, 0.88f);
        RectTransform dr = _dateLabel.rectTransform;
        if (dr != null)
        {
            dr.anchorMin = new Vector2(0.5f, 0.5f);
            dr.anchorMax = new Vector2(0.5f, 0.5f);
            dr.pivot = new Vector2(0.5f, 0.5f);
            dr.sizeDelta = new Vector2(620f, 70f);
            dr.anchoredPosition = new Vector2(0f, -241f);
        }

        // 筆刷符號：頁面下方置中，不跟相片傾斜
        GameObject glyphGo = new GameObject("DiaryGlyph");
        glyphGo.transform.SetParent(rootGo.transform, false);
        _glyphImg = glyphGo.AddComponent<Image>();
        _glyphImg.raycastTarget = false;
        _glyphImg.preserveAspect = true;
        RectTransform gr = _glyphImg.rectTransform;
        if (gr != null)
        {
            gr.anchorMin = new Vector2(0.5f, 0.5f);
            gr.anchorMax = new Vector2(0.5f, 0.5f);
            gr.pivot = new Vector2(0.5f, 0.5f);
            gr.sizeDelta = new Vector2(264f, 264f);
            gr.anchoredPosition = new Vector2(0f, -330f);
        }

        _photoBuilt = true;
    }

    private static StoryCardFontConfig _fontConfig;

    private void ApplyTextStyle()
    {
        if (_label == null) return;

        // 文字卡專用字型：優先用 Resources/StoryCardFontConfig 指定的字型（不動共用的 fontAsset 欄位）
        if (_fontConfig == null) _fontConfig = Resources.Load<StoryCardFontConfig>("StoryCardFontConfig");
        TMP_FontAsset f = _fontConfig != null ? _fontConfig.font : null;
        if (f == null || f.atlasTextures == null || f.atlasTextures.Length == 0 || f.atlasTextures[0] == null)
        {
            f = fontAsset;
        }
        // 檢查字型是否有效（防範 m_AtlasTextures 未指派拋出例外崩潰）
        bool isFontValid = f != null && f.atlasTextures != null && f.atlasTextures.Length > 0 && f.atlasTextures[0] != null;

        if (!isFontValid)
        {
            if (!string.IsNullOrEmpty(fontResourcePath))
            {
                f = Resources.Load<TMP_FontAsset>(fontResourcePath);
            }
            if (f == null || f.atlasTextures == null || f.atlasTextures.Length == 0 || f.atlasTextures[0] == null)
            {
                f = Resources.Load<TMP_FontAsset>("Msjh_SDF");
            }
            if (f == null || f.atlasTextures == null || f.atlasTextures.Length == 0 || f.atlasTextures[0] == null)
            {
                f = Resources.Load<TMP_FontAsset>("UI/GenSenRounded2TW-L SDF");
            }
            if (f == null || f.atlasTextures == null || f.atlasTextures.Length == 0 || f.atlasTextures[0] == null)
            {
                f = TMPro.TMP_Settings.defaultFontAsset;
            }
        }

        if (f != null) _label.font = f;

        _label.color = textColor;
        _label.fontSize = fontSize;
        _label.alignment = TextAlignmentOptions.Center;
        _label.lineSpacing = lineSpacing;
        _label.characterSpacing = characterSpacing;
        // ★分頁是手排的，開自動換行會把手排的結果拆掉
        _label.enableWordWrapping = false;
        _label.overflowMode = TextOverflowModes.Overflow;
        _label.raycastTarget = false;

        // 陰影只寫在這個 label 自己的材質實例（fontMaterial 會回傳實例）；
        // 不能動字型資產的共用材質，因為語音字幕也用同一個 LXGW 字型。
        // 必須在指定字型之後做，因為換字型會重置材質。
        ShaderUtilities.GetShaderPropertyIDs();
        Material m = _label.fontMaterial;
        if (m != null && m.HasProperty(ShaderUtilities.ID_UnderlayColor))
        {
            if (textShadow)
            {
                m.EnableKeyword(ShaderUtilities.Keyword_Underlay);
                m.SetColor(ShaderUtilities.ID_UnderlayColor, textShadowColor);
                m.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, textShadowOffset.x);
                m.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, textShadowOffset.y);
                m.SetFloat(ShaderUtilities.ID_UnderlaySoftness, textShadowSoftness);
                m.SetFloat(ShaderUtilities.ID_UnderlayDilate, textShadowDilate);
            }
            else
            {
                m.DisableKeyword(ShaderUtilities.Keyword_Underlay);
            }
            _label.UpdateMeshPadding(); // Underlay 需要額外的網格邊距
            _label.SetMaterialDirty();
        }
    }

    // ══════════════════════════════════════════
    // 內建的 26 頁
    //   出處：0826 週報附件《故事與全部文字》——原句照登，一字未改（撰稿者指示）
    //   分頁：施工單第五節，手排，不要改成自動斷行
    // ══════════════════════════════════════════
    [ContextMenu("重新載入內建 26 頁")]
    private void ReloadDefaultCards()
    {
        cards = BuildDefaultCards();
    }

    /// <summary>★1031 晚：標題卡「育　言」後面要不要接兩頁謎底（育＝她、言＝陪在她身邊的人、那道光＝他）。關掉＝只剩標題卡。</summary>
    public static bool RevealNameAfterTitle = true;

    public static List<Card> BuildDefaultCards()
    {
        List<Card> list = new List<Card>();

        // ★ 短句版（0902 教授回饋：字太多像小說，改用畫面＋短句）
        //   26 頁 575 字 → 11 頁約 120 字；每頁最多 2 行、每行 ≤9 字。
        //   M1–M4 用 Overlay：字疊在演出上（落地的廢墟、龍捲風、綠洲水邊、水下），不全黑。
        //   M5 維持黑幕，因為它接的是全黑的結局繪本。
        //   撰稿者 8/29 原稿（26 頁）留檔於專案文件《文字卡短句版_實裝與原稿留檔_0903》，git 歷史亦可查。

        // ── M0　前導序列最後一張（主選單 → 棉花堡）：v1.0 TXT-01，唯一的開場字 ──
        list.Add(NewCard("M0", new string[] {
            "一直往前走\n雲一直都在"
        }));

        // ── M1　棉花堡 → 廢墟 ──
        list.Add(NewCard("M1", new string[] {
            "一切都是好的。\n孩子，是愛的結晶。"
        }, CardStyle.Overlay));

        // ── M2　廢墟 → 荒原（疊在龍捲風上）──
        list.Add(NewCard("M2", new string[] {
            "日復一日\n沒有人能代替我",
            "我只是累了\n真的不對嗎"
        }, CardStyle.Overlay));

        // ── M3　荒原 → 潛入水下（疊在綠洲水邊）──
        list.Add(NewCard("M3", new string[] {
            "還在往前走\n已經忘了要去哪",
            "前面，會是我的依靠嗎"
        }, CardStyle.Overlay));

        // ── M4　水下 → 星空玻璃館 ──
        list.Add(NewCard("M4", new string[] {
            "有東西經過\n牠沒有看我一眼",
            "最暗的地方\n還有一道光"
        }, CardStyle.Overlay));

        // ── M5　星空玻璃館 → 結局（黑幕，接全黑的結局繪本）──
        list.Add(NewCard("M5", new string[] {
            "原來\n我也可以求救"
        }));

        // ── E1　結局（v1.0 TXT-07 ＋ 標題卡）──
        //    ★1021 M：拆成兩張，字一個不動。
        //    E1a「那是我的形狀」：結局繪本翻離第 070 頁（黑影散成光做的孩子）之後播，「那」才有所指（PageBookAutoTurn.endingCardAfterIndex）。
        //    E1 只剩標題卡「我　你　他」：翻完結尾漫畫、捲名單之前，由 EndCredits 播（Book 場景的 endingCardId 仍是 E1）。停 4 秒。
        //    人稱階梯收束：只剩「我」→ 三個字分開＝三個都是她。
        list.Add(NewCard("E1a", new string[] {
            "那是我的形狀"
        }));
        // ★1031 M：遊戲定名「育言」，「我你他」整個拿掉（10/29 會議）；標題卡改「育　言」。
        // ★1031 晚 審核：謎底（育＝她、言＝陪在她身邊的人、那道光＝他）原本只在簡報第 10 頁和展板上，
        //    攤位上只玩遊戲、沒聽簡報的人讀不到。標題卡後面補兩頁把它講完；字照簡報，不加句號、手排斷行（跟其他卡一樣）。
        //    不想要就把 RevealNameAfterTitle 關掉（一行）。每頁最短停 4 秒。
        Card ending = NewCard("E1", RevealNameAfterTitle
            ? new string[] {
                "育　言",
                "育，是產後憂鬱媽媽\n言，是陪在她身邊的人",   // ★1211 「她」改成「產後憂鬱媽媽」
                "而一路帶她走的那道光，\n就是伴侶。"   // ★1211 原本「一路帶她走的那道光\n就是他」
            }
            : new string[] {
                "育　言"
            });
        ending.minHoldSeconds = 4.0f;
        list.Add(ending);

        // ── D1–D3　水下日誌（紙底卡）＝日誌上真的寫的字，不是獨白 ──
        //    照片頁先出，再出這幾行。「內心破開」改由收齊三張後巨石碎裂的畫面承擔。
        list.Add(NewPaperCard("D1", new string[] {
            "三點十分　醒\n四點零五　醒\n天亮了"
        }));
        list.Add(NewPaperCard("D2", new string[] {
            "寫下來就會好一點"
        }));
        list.Add(NewPaperCard("D3", new string[] {
            "今天很好"
        }));
        return list;
    }

    /// <summary>
    /// 內建的三頁日誌照片設定。
    /// 出場順序照撰稿者指定：1 → 3 → 2
    /// （夕陽共舞 → 年節全家福 → 窗光裡抱著孩子——
    /// 　最後一份日誌「我的內心好像有什麼破開了。」配的是抱著孩子那張）。
    /// 日期是占位值；改日期或換圖直接改這裡，
    /// 或在 Inspector 的 Diary Photo Pages 清單裡改。
    /// </summary>
    public static List<DiaryPhotoPage> BuildDefaultDiaryPhotoPages()
    {
        List<DiaryPhotoPage> list = new List<DiaryPhotoPage>();

        DiaryPhotoPage d1 = new DiaryPhotoPage();
        d1.cardId = "D1";
        d1.photoResource = "Diary/diary_photo_1";   // 夕陽草原，兩個人在跳舞
        d1.glyphResource = "";   // ★11/25 拿掉（原本 Diary/diary_glyph_1，兩形依偎；遊戲裡看起來像「1」）
        d1.dateText = "1998.6.21";
        d1.tiltDegrees = -2.4f;
        d1.paperResource = "Diary/diary_paper_1";   // 平整微黃，一道攤平的摺痕
        list.Add(d1);

        DiaryPhotoPage d2 = new DiaryPhotoPage();
        d2.cardId = "D2";
        d2.photoResource = "Diary/diary_photo_3";   // 全家福，光帶橫過整排臉
        d2.glyphResource = "";   // ★11/25 拿掉（原本 Diary/diary_glyph_3，一排形，唯獨她那形有鬆脫的線頭）
        d2.dateText = "2004.1.22";
        d2.tiltDegrees = 1.8f;
        d2.paperResource = "Diary/diary_paper_2";   // 十字摺痕、狐斑增生
        list.Add(d2);

        DiaryPhotoPage d3 = new DiaryPhotoPage();
        d3.cardId = "D3";
        d3.photoResource = "Diary/diary_photo_2";   // 窗光裡的三個人（她抱著孩子）
        d3.glyphResource = "";   // ★11/25 拿掉（原本 Diary/diary_glyph_2，三形，小的被抱著）
        d3.dateText = "2003.11.3";
        d3.tiltDegrees = -1.2f;
        d3.paperResource = "Diary/diary_paper_3";   // 乾水漬、邊角最深、右緣裂縫透光
        list.Add(d3);

        return list;
    }

    private static Card NewPaperCard(string id, string[] pages)
    {
        Card c = NewCard(id, pages);
        c.style = CardStyle.Paper;
        return c;
    }

    private static Card NewCard(string id, string[] pages, CardStyle style = CardStyle.Curtain)
    {
        Card c = new Card();
        c.cardId = id;
        c.pages = pages;
        c.style = style;
        return c;
    }
}
