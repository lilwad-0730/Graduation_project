using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

/// <summary>
/// 我你他　片尾感謝名單（電影式上捲）
///
/// 翻完最後一頁再翻一次 → 黑幕 → 名單由下往上捲 → 停在標題卡。
///
/// 【怎麼用】
///   把這支掛在 Book 物件上（跟 PageBook 同一個），其他都不用設。
///   Canvas、黑幕、文字都在執行時自己建。名單內容已內建。
///
/// 【名單來源】
///   組員與指導老師：《文字施工單_給美術與程式》《Codex 任務書》兩份交叉核對一致。
///   素材與音樂：直接掃 Assets 目錄列出來的，不是猜的。
///   ★沒有寫在專案文件裡的人名，我不會自己加。要補請自己在 Inspector 加。
/// </summary>
[DisallowMultipleComponent]
public class EndCredits : MonoBehaviour
{
    // ══════════════════════════════════════════
    // 名單資料
    // ══════════════════════════════════════════
    public enum Kind
    {
        Title,      // 大標題，置中
        Section,    // 分類標，置中，小字灰色
        Name,       // 單獨一個名字，置中
        Role,       // 兩欄：左＝職務（右對齊）　右＝名字（左對齊）
        Paragraph,  // 整段文字，置中，會自動換行
        Gap,        // 空白，用 gap 控制高度
        Subtitle    // ★1211 大標題底下的小標（我一直都在），跟大標題同一個手寫體
    }

    [System.Serializable]
    public class Entry
    {
        public Kind kind = Kind.Name;
        [TextArea(1, 4)] public string left = "";
        [TextArea(1, 4)] public string right = "";
        public float gap = 40f;   // 只有 Kind.Gap 會用到
    }

    [Header("名單內容")]
    [Tooltip("優先讀 Resources 裡的這個文字檔（不用寫 .txt）。找不到才用下面的 entries")]
    public string creditsResource = "Credits";
    [Tooltip("creditsResource 找不到時才用這個。留空會用內建的")]
    public List<Entry> entries = new List<Entry>();

    // ══════════════════════════════════════════
    // 觸發
    // ══════════════════════════════════════════
    [Header("觸發")]
    [Tooltip("留空會自動在同物件或場景裡找 PageBook")]
    public PageBook book;
    [Tooltip("翻到最後一頁後，再按一次「下一頁」就開始捲名單")]
    public bool armOnLastPage = true;
    [Tooltip("大於 0＝到最後一頁後等這麼多秒自動開始（展場用）。0＝只等按鍵")]
    public float autoRollAfterSeconds = 0f;

    // ══════════════════════════════════════════
    // 結局流程（玻璃館結束 → 這裡）
    // ══════════════════════════════════════════
    [Header("結局流程")]
    [Tooltip("結尾漫畫的起始頁（0 起算）。★1023d 繪本在 061 之後插了 4 頁鏡中的她；★1024 結局改從 068 結-1「她停下來面對黑影」開始＝67（067 結-7 黑影追她已經在鏡牆碎掉後翻過、追逐也玩過了，不再重看）")]
    public int endingStartPage = 67;
    [Tooltip("結局模式下，翻到最後一頁後等這麼多秒自動捲名單（不必等玩家按鍵）")]
    public float endingAutoRollSeconds = 2.5f;
    [Tooltip("名單捲完後載入的場景。留空＝停在標題卡（展場模式）")]
    public string sceneAfterCredits = "MainMenuScene";
    [Tooltip("名單結束後、切回主選單前，全黑停留幾秒")]
    public float endingTailHold = 1.2f;
    [Tooltip("★1211 名單結束時，最後那張標題卡的字淡出成全黑要幾秒（被跳過時固定 0.6 秒）")]
    public float endingTextFadeOut = 2f;
    [Tooltip("★1211 切到主選單後，黑幕淡開露出主選單要幾秒。0＝直接切，不淡開")]
    public float menuFadeIn = 1.5f;
    [Tooltip("結局模式下，捲名單之前先播的文字卡（那是我的形狀 → 標題卡「育　言」）。留空＝不播")]
    public string endingCardId = "E1";

    /// <summary>
    /// ★由玻璃館結局設 true：進 Book 場景後直接跳到結尾漫畫，
    ///   翻完自動捲名單，名單結束回主選單。
    ///   自由翻閱（從主選單「製作名單和來源」進來）不受影響。
    /// </summary>
    public static bool EndingMode;

    /// <summary>
    /// ★1119e 玻璃館結局改成「倒下 → 結局漫畫 → 回玻璃館碎裂成光球 → 名單」：
    ///   漫畫是疊加載入的，翻完最後一頁時不捲名單，改呼叫這個（由 ShadowMonsterController 設定，呼叫一次後清掉）。
    /// </summary>
    public static System.Action ComicFinishedHook;
    /// <summary>★1119e 進 Book 場景後不翻漫畫、直接從全黑開始捲名單（光球飛向鏡頭全白之後用）。</summary>
    public static bool CreditsOnly;
    /// <summary>★1211 測試鍵 Shift+F10 進來的：只看名單，不清存檔進度。</summary>
    public static bool TesterPreview;
    private bool _startBlack;

    // ══════════════════════════════════════════
    // 版面
    // ══════════════════════════════════════════
    [Header("版面")]
    [Tooltip("#0B0C16 夜空色，與繪本背景同色")]
    public Color bgColor = new Color(0.043f, 0.047f, 0.086f, 1f);
    [Tooltip("#E8E0D2 骨白")]
    public Color textColor = new Color(0.9098f, 0.8784f, 0.8235f, 1f);
    [Tooltip("分類標的顏色，比正文暗一階")]
    public Color sectionColor = new Color(0.9098f, 0.8784f, 0.8235f, 0.55f);
    [Tooltip("留空會依序找：Resources 裡的 TMP 字型 → Resources 裡的 .ttf（執行時現做 SDF 字型）")]
    public TMP_FontAsset fontAsset;
    [Tooltip("備援 1：Resources 裡的 TMP_FontAsset 路徑（不用副檔名）")]
    public string fontTmpResource = "";
    [Tooltip("備援 2：Resources 裡的 .ttf 路徑（不用副檔名）。執行時用它現做動態 SDF 字型，中文一定有")]
    public string fontTtfResource = "Fonts/ChenYuluoyan-2.0-Thin";

    [Tooltip("★1211 大標題（育言）以外的字用這個（霞鶩文楷）。大標題仍用上面的手寫體。留空＝全部手寫體")]
    public TMP_FontAsset bodyFont;

    public float titleSize = 180f;
    public float sectionSize = 46f;
    public float nameSize = 66f;
    public float roleSize = 50f;
    public float paragraphSize = 42f;
    [Tooltip("★1211 標題底下那行小字（我一直都在）")]
    public float subtitleSize = 70f;
    public float subtitleSpacing = 36f;
    [Tooltip("小標往上靠向大標題多少像素")]
    public float subtitleLift = -22f;

    [Tooltip("大標題的字元間距。片尾標題拉開比較有分量")]
    public float titleSpacing = 3f;
    [Tooltip("分類標的字元間距")]
    public float sectionSpacing = 50f;

    [Tooltip("名單總寬。1920 畫布左右各留 360 安全邊")]
    public float contentWidth = 1800f;
    [Tooltip("★1211 打勾＝「職務｜名字」上下排置中；不打勾＝原本的左右兩欄（字大的時候會擠不下）")]
    public bool stackRoles = false;
    [Tooltip("Role 兩欄中間的間距")]
    public float columnGap = 60f;
    [Tooltip("每一行之間的基本行距")]
    public float rowSpacing = 20f;

    // ══════════════════════════════════════════
    // 捲動
    // ══════════════════════════════════════════
    [Header("捲動")]
    [Tooltip("每秒捲幾像素（1080 基準）。電影片尾大約 70–110")]
    public float scrollSpeed = 105f;
    [Tooltip("黑幕淡入秒數")]
    public float curtainIn = 1.5f;
    [Tooltip("名單開始捲之前先停幾秒全黑")]
    public float leadIn = 1.2f;
    [Tooltip("捲到最後一張標題卡置中後，停留幾秒")]
    public float tailHold = 5f;
    [Tooltip("最後淡出秒數。0＝停在標題卡不淡出（展場建議 0）")]
    public float fadeOut = 3f;

    // ══════════════════════════════════════════
    // 跳過
    // ══════════════════════════════════════════
    [Header("跳過")]
    public bool allowSkip = true;
    [Tooltip("開始後這麼多秒內按鍵無效，防誤觸")]
    public float minBeforeSkip = 2f;

    // ══════════════════════════════════════════
    // ★1211 玩家操作：W／S（搖桿上下）捲動，D／→（搖桿往右）離開
    // ══════════════════════════════════════════
    [Header("玩家操作")]
    [Tooltip("按住 W／S（↑↓、搖桿或十字鍵上下）時，在自動捲動之外再加減這麼多像素／秒。比 scrollSpeed 大，按住 W 才會往回捲")]
    public float manualScrollSpeed = 600f;
    [Tooltip("打勾＝捲到最後停在標題卡，要按 D／→／搖桿往右才離開；不打勾＝照舊停 tailHold 秒後自己離開")]
    public bool waitForExitKey = true;
    [Tooltip("waitForExitKey 打勾時：停在最後、這麼多秒沒人操作就自己離開（展場用，免得卡住下一位）。0＝一直等")]
    public float idleExitSeconds = 30f;
    [Tooltip("畫面右下角顯示操作提示")]
    public bool showControlsHint = true;
    public float hintSize = 30f;
    [Tooltip("跳過之後要做什麼")]
    public bool returnToFirstPageOnSkip = true;

    // ══════════════════════════════════════════
    // 內部
    // ══════════════════════════════════════════
    private Canvas _canvas;
    private Image _curtain;
    private RectTransform _container;
    private bool _built;
    private bool _armed;
    private bool _rolling;
    private float _armedAt;
    private float _lastEntryCenter;   // 最後一張標題卡的中心，離 container 頂端多遠
    private float _totalHeight;
    private TMP_FontAsset _font;      // 實際使用的字型（見 ResolveFont）

    public bool IsRolling { get { return _rolling; } }

    private void Awake()
    {
        LoadCredits();
        if (book == null) book = GetComponent<PageBook>();
        if (book == null) book = Object.FindObjectOfType<PageBook>();
    }

    private void Start()
    {
        // ★結局模式：從玻璃館進來，直接翻到結尾漫畫，並讓名單自動接上
        if (!EndingMode || book == null) return;

        if (CreditsOnly)
        {
            // ★1119e 漫畫已經看過了：直接從全黑捲名單（白幕淡掉後底下就是黑幕）
            CreditsOnly = false;
            ExhibitMode ex = book.GetComponent<ExhibitMode>();
            if (ex == null) ex = Object.FindObjectOfType<ExhibitMode>();
            if (ex != null) ex.enabled = false;
            BookTransitionManager.isChapterMode = false;
            armOnLastPage = false;
            _startBlack = true;
            StartCoroutine(Roll());
            Debug.Log("🎬【結局】★1119e 漫畫已看過，直接捲名單 → " + sceneAfterCredits);
            return;
        }

        // 1　關掉畢展自動翻頁：不然玩家看得慢一點就被丟回第一頁，結局毀了
        ExhibitMode exhibit = book.GetComponent<ExhibitMode>();
        if (exhibit == null) exhibit = Object.FindObjectOfType<ExhibitMode>();
        if (exhibit != null) exhibit.enabled = false;

        // 2　清掉章節轉場殘留狀態：避免翻到最後一頁被判成「章節結束」而跳關
        BookTransitionManager.isChapterMode = false;
        BookTransitionManager.chapterEndPage = -1;
        BookTransitionManager.nextSceneAfterBook = "";

        // 3　跳到結尾漫畫，並讓名單在最後一頁後自動接上
        if (endingStartPage >= 0 && endingStartPage < book.PageCount)
        {
            book.GoTo(endingStartPage, false);
            // 鎖住往前翻下限：結局只能在結尾漫畫範圍內前後翻，Home 也只回到結尾第一頁
            book.minPage = endingStartPage;
        }
        if (endingAutoRollSeconds > 0f) autoRollAfterSeconds = endingAutoRollSeconds;
        armOnLastPage = true;

        Debug.Log("🎬【結局】已跳至結尾漫畫第 " + (endingStartPage + 1) + " 頁，翻完自動捲名單 → " + sceneAfterCredits);
    }

    /// <summary>
    /// 讀名單。優先序：Resources/Credits.txt → Inspector 的 entries → 程式內建。
    /// 要改名單，改 Resources/Credits.txt 就好，不用碰程式。
    /// </summary>
    public void LoadCredits()
    {
        if (!string.IsNullOrEmpty(creditsResource))
        {
            TextAsset ta = Resources.Load<TextAsset>(creditsResource);
            if (ta != null && !string.IsNullOrEmpty(ta.text))
            {
                List<Entry> parsed = Parse(ta.text);
                if (parsed.Count > 0)
                {
                    entries = parsed;
                    return;
                }
                Debug.LogWarning("[EndCredits] Resources/" + creditsResource + " 讀到了但解析結果是空的，改用內建名單。");
            }
        }
        if (entries == null || entries.Count == 0) entries = BuildDefaultCredits();
    }

    /// <summary>
    /// 名單模板語法：
    ///   #  大標題　　　　例：# 我　你　他
    ///   ## 大標題底下的小標　例：## 我一直都在
    ///   &gt;  分類標　　　　例：&gt; 組　員
    ///   ~  段落（會自動換行）
    ///   |  兩欄：職務 | 名字
    ///   //  這行是註解，不會顯示
    ///   空行 一行＝一段空白，連續空行會疊加
    ///   其他 都當成一個名字，置中
    /// </summary>
    public static List<Entry> Parse(string raw)
    {
        List<Entry> L = new List<Entry>();
        if (string.IsNullOrEmpty(raw)) return L;

        string[] rows = raw.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
        int blanks = 0;

        for (int i = 0; i < rows.Length; i++)
        {
            string s = rows[i].Trim();

            if (s.Length == 0) { blanks++; continue; }
            if (s.StartsWith("//")) continue;

            if (blanks > 0)
            {
                Entry g = new Entry();
                g.kind = Kind.Gap;
                g.gap = 60f * blanks;      // 一個空行＝60px
                L.Add(g);
                blanks = 0;
            }

            Entry e = new Entry();
            if (s.StartsWith("##"))
            {
                e.kind = Kind.Subtitle; e.left = s.Substring(2).Trim();
            }
            else if (s.StartsWith("#"))
            {
                e.kind = Kind.Title; e.left = s.Substring(1).Trim();
            }
            else if (s.StartsWith(">"))
            {
                e.kind = Kind.Section; e.left = s.Substring(1).Trim();
            }
            else if (s.StartsWith("~"))
            {
                e.kind = Kind.Paragraph; e.left = s.Substring(1).Trim();
            }
            else if (s.IndexOf('|') >= 0)
            {
                int p = s.IndexOf('|');
                e.kind = Kind.Role;
                e.left = s.Substring(0, p).Trim();
                e.right = s.Substring(p + 1).Trim();
            }
            else
            {
                e.kind = Kind.Name; e.left = s;
            }
            L.Add(e);
        }
        return L;
    }

    private void OnEnable()
    {
        if (book != null) book.OnPageChanged += HandlePageChanged;
    }

    private void OnDisable()
    {
        if (book != null) book.OnPageChanged -= HandlePageChanged;
    }

    private void HandlePageChanged(int idx)
    {
        if (!armOnLastPage || book == null) return;
        bool last = idx >= book.PageCount - 1;
        if (last && !_armed && !_rolling)
        {
            _armed = true;
            _armedAt = Time.unscaledTime;
        }
        else if (!last)
        {
            _armed = false;   // 往回翻就取消
        }
    }

    private void Update()
    {
        if (_rolling || !_armed || book == null) return;
        if (book.IsBusy) return;

        bool go = autoRollAfterSeconds > 0f && Time.unscaledTime - _armedAt >= autoRollAfterSeconds;
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!go && NextPressed()) go = true;
#endif
        if (!go) return;

        if (EndingMode && ComicFinishedHook != null)
        {
            // ★1119e 漫畫翻完：回玻璃館（碎裂成光球），名單之後才捲
            var hook = ComicFinishedHook;
            ComicFinishedHook = null;
            _armed = false;
            armOnLastPage = false;
            Debug.Log("🎬【結局】★1119e 結局漫畫翻完，回玻璃館");
            hook();
            return;
        }
        StartCoroutine(Roll());
    }

#if ENABLE_LEGACY_INPUT_MANAGER
    /// <summary>跟 PageBook 一樣的「下一頁」輸入。</summary>
    private static bool NextPressed()
    {
        if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D) ||
            Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.PageDown)) return true;
        if (Input.GetMouseButtonDown(0)) return true;
        if (Input.mouseScrollDelta.y < -0.01f) return true;
        // ★1208 手把：跟 PageBook 一樣的下一頁
        if (PadInput.MenuConfirmDown || PadInput.MenuTabStep > 0) return true;
        return false;
    }
#endif

    // ══════════════════════════════════════════
    // 播放
    // ══════════════════════════════════════════
    public IEnumerator Roll()
    {
        if (_rolling) yield break;
        _rolling = true;
        _armed = false;

        if (EndingMode && !TesterPreview) ProgressSave.ClearAfterEnding();   // ★1211 破關：主選單不再顯示「繼續」

        Build();
        _canvas.enabled = true;
        SetContainerY(-540f);

        // 黑幕淡入（★1119e 只播名單＝一開始就全黑）
        if (_startBlack) SetCurtainAlpha(1f);
        else
        {
            SetCurtainAlpha(0f);
            yield return Fade(0f, 1f, curtainIn);
        }

        // ★結局黑幕卡（人稱階梯的收束）：「那是我的形狀」→ 標題卡「育　言」→ 才捲名單。
        //   畫面此時已全黑，卡片不做黑幕進出；播完瞬間收掉它的層，底下就是我們的黑幕，接得無縫。
        if (EndingMode && !string.IsNullOrEmpty(endingCardId)
            && StoryCardPlayer.Instance != null && StoryCardPlayer.Instance.HasCard(endingCardId))
        {
            StoryCardPlayer.Instance.SetSortingOrder(10001);   // 名單 canvas 也是 10000，卡片要在它上面
            yield return StoryCardPlayer.Instance.Play(endingCardId, false, false);
            StoryCardPlayer.Instance.ReleaseCurtain();
        }

        yield return Wait(leadIn);

        // 由下往上捲，停在最後一張標題卡置中。
        // ★1211 W／S（搖桿上下）可以加速或往回捲；D／→（搖桿往右）離開，其他鍵不再跳過
        float from = -540f;
        float to = _lastEntryCenter;
        float y = from;
        float started = Time.unscaledTime;
        float lastInput = started;
        float atEndFor = 0f;
        _padRightPrev = true;   // 進來時搖桿若本來就推著右，要先放開才算
        RefreshHintText();      // 這時才看有沒有接手把，提示顯示對應的按法

        while (true)
        {
            float dt = Time.unscaledDeltaTime;
            int dir = ScrollInput();
            bool exit = ExitPressed();
            if (dir != 0 || exit) lastInput = Time.unscaledTime;

            if (exit && allowSkip && Time.unscaledTime - started >= minBeforeSkip)
            {
                yield return Finish(true);
                yield break;
            }

            y = Mathf.Clamp(y + (scrollSpeed + dir * manualScrollSpeed) * dt, from, to);
            SetContainerY(y);

            if (y >= to - 0.01f)
            {
                atEndFor += dt;
                if (!waitForExitKey && atEndFor >= tailHold) break;
                if (waitForExitKey && idleExitSeconds > 0f && Time.unscaledTime - lastInput >= idleExitSeconds) break;
            }
            else atEndFor = 0f;

            yield return null;
        }

        yield return Finish(false);
    }

    private bool _padRightPrev;

    /// <summary>★1211 +1＝往下看（S／↓／搖桿下），-1＝往回看（W／↑／搖桿上），0＝沒按。</summary>
    private int ScrollInput()
    {
        int d = 0;
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) d += 1;
        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) d -= 1;
#endif
        if (PadInput.DownHeld) d += 1;
        if (PadInput.UpHeld) d -= 1;
        return Mathf.Clamp(d, -1, 1);
    }

    /// <summary>★1211 離開：D／→，或搖桿／十字鍵往右推一下（邊緣觸發，推著不放不會連發）。</summary>
    private bool ExitPressed()
    {
        bool padRight = PadInput.MenuAxisX > 0.5f && Mathf.Abs(PadInput.MenuAxisX) > Mathf.Abs(PadInput.MenuAxisY);
        bool padEdge = padRight && !_padRightPrev;
        _padRightPrev = padRight;
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow)) return true;
#endif
        return padEdge;
    }

    /// <summary>
    /// 離開 Ending ➔ 載入 MainMenu 之前的最終清理程序：
    /// 確保 TimeScale、演出鎖定旗標、重生狀態、StoryCard 黑幕與滑鼠游標 100% 恢復初始正常狀態！
    /// </summary>
    public static void FinalEndingCleanup()
    {
        EndingMode = false;
        ComicFinishedHook = null;
        CreditsOnly = false;
        TesterPreview = false;
        Time.timeScale = 1f;

        PlayerRespawnSystem.IsAnyRespawning = false;
        MirrorWallAbsorbCutscene.IsAnyCutsceneRunning = false;
        if (ShadowMonsterController.Instance != null)
        {
            ShadowMonsterController.Instance.ResetToInitialState();
        }
        BookTransitionManager.ResetTransientState();

        if (StoryCardPlayer.Instance != null)
        {
            StoryCardPlayer.Instance.ForceStopAll();
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        Debug.Log("🧹【結局清理】已完成離開 Ending ➔ MainMenu 的全域狀態重置 (TimeScale, EndingMode, CutsceneFlags, StoryCard, Cursor)！");
    }

    private IEnumerator Finish(bool skipped)
    {
        // ★結局模式：名單結束（含被跳過）→ 維持全黑直接切主選單，
        //   不淡出、不露出繪本最後一頁，收得乾淨。
        if (EndingMode)
        {
            _rolling = false;
            FinalEndingCleanup();
            if (!string.IsNullOrEmpty(sceneAfterCredits))
            {
                // ★1211 轉場：字先淡出成全黑 → 停一下 → 換場景，主選單從黑幕淡開（不再硬切）
                yield return FadeText(1f, 0f, skipped ? 0.6f : endingTextFadeOut);
                yield return Wait(endingTailHold);
                if (menuFadeIn > 0f) EndCreditsMenuFade.Begin(bgColor, menuFadeIn);
                FinalEndingCleanup();
                // ★1011 回主選單統一走 GameFlow（會把這一輪留下來的狀態全部清掉，遊戲才能循環）
                if (sceneAfterCredits == GameFlow.MenuSceneName) GameFlow.ReturnToMainMenu("結局名單結束");
                else SceneManager.LoadScene(sceneAfterCredits);
                yield break;
            }
        }

        if (fadeOut > 0f || skipped)
        {
            yield return Fade(1f, 0f, skipped ? 0.6f : fadeOut);
            _canvas.enabled = false;
        }
        // fadeOut = 0 且沒被跳過 → 停在標題卡，展場就讓它停著
        _rolling = false;

        if (returnToFirstPageOnSkip && skipped && book != null)
        {
            book.GoTo(0, false);
        }
    }

    private IEnumerator Fade(float a, float b, float dur)
    {
        if (dur <= 0f) { SetCurtainAlpha(b); yield break; }
        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            SetCurtainAlpha(Mathf.Lerp(a, b, Mathf.Clamp01(t / dur)));
            yield return null;
        }
        SetCurtainAlpha(b);
    }

    /// <summary>★1211 只淡名單文字，黑幕維持不動。</summary>
    private IEnumerator FadeText(float a, float b, float dur)
    {
        CanvasGroup g = _container != null ? _container.GetComponent<CanvasGroup>() : null;
        if (g == null) yield break;
        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            g.alpha = Mathf.Lerp(a, b, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / dur)));
            if (_hintGroup != null) _hintGroup.alpha = Mathf.Min(_hintGroup.alpha, g.alpha);
            yield return null;
        }
        g.alpha = b;
        if (_hintGroup != null) _hintGroup.alpha = Mathf.Min(_hintGroup.alpha, b);
    }

    private IEnumerator Wait(float s)
    {
        float t = 0f;
        while (t < s) { t += Time.unscaledDeltaTime; yield return null; }
    }

    private void SetCurtainAlpha(float a)
    {
        if (_curtain != null) _curtain.color = new Color(bgColor.r, bgColor.g, bgColor.b, a);
        if (_container != null)
        {
            // 文字跟著黑幕一起淡，避免文字浮在半透明底上
            CanvasGroup g = _container.GetComponent<CanvasGroup>();
            if (g != null) g.alpha = a;
        }
        if (_hintGroup != null) _hintGroup.alpha = a;
    }

    private void SetContainerY(float y)
    {
        if (_container != null) _container.anchoredPosition = new Vector2(0f, y);
    }

    /// <summary>
    /// 決定片尾用哪個字型。順序：
    ///   1  Inspector 指定的 fontAsset
    ///   2  Resources 裡的 TMP_FontAsset（fontTmpResource）
    ///   3  Resources 裡的 .ttf（fontTtfResource）→ 執行時現做動態 SDF 字型。
    ///      繪本專案沒有中文 TMP 字型資產，走的就是這條：
    ///      只要 Assets/Resources/Fonts/ 裡有 ttf，中文就一定顯示得出來。
    /// </summary>
    private void ResolveFont()
    {
        if (_font != null) return;

        _font = fontAsset;

        if (_font == null && !string.IsNullOrEmpty(fontTmpResource))
        {
            _font = Resources.Load<TMP_FontAsset>(fontTmpResource);
        }

        if (_font == null && !string.IsNullOrEmpty(fontTtfResource))
        {
            Font src = Resources.Load<Font>(fontTtfResource);
            if (src != null)
            {
                // 2048 動態圖集＋允許多張：名單 172 個不重複中文綽綽有餘
                _font = TMP_FontAsset.CreateFontAsset(
                    src, 64, 8,
                    UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
                    2048, 2048,
                    AtlasPopulationMode.Dynamic, true);
            }
        }

        if (_font == null)
        {
            Debug.LogWarning("[EndCredits] 找不到任何中文字型，會用 TMP 預設字型（中文將顯示為方框）。" +
                             "請確認 Resources/" + fontTtfResource + ".ttf 存在。");
        }
    }

    // ══════════════════════════════════════════
    // 建畫面
    // ══════════════════════════════════════════
    private void Build()
    {
        if (_built) return;
        ResolveFont();

        GameObject canvasGo = new GameObject("EndCreditsCanvas");
        canvasGo.transform.SetParent(transform, false);
        _canvas = canvasGo.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 10000;

        CanvasScaler sc = canvasGo.AddComponent<CanvasScaler>();
        sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        sc.referenceResolution = new Vector2(1920f, 1080f);
        sc.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        sc.matchWidthOrHeight = 0.5f;

        GameObject curtainGo = new GameObject("Curtain");
        curtainGo.transform.SetParent(canvasGo.transform, false);
        _curtain = curtainGo.AddComponent<Image>();
        _curtain.raycastTarget = true;
        _curtain.color = new Color(bgColor.r, bgColor.g, bgColor.b, 0f);
        // ★AddComponent<Image>() 已自動加上 RectTransform，再 Add 一次會回傳 null，
        //   黑幕就會停在預設 100×100。改用既有的 rectTransform。
        RectTransform cr = _curtain.rectTransform;
        if (cr != null)
        {
            cr.anchorMin = new Vector2(0f, 0f);
            cr.anchorMax = new Vector2(1f, 1f);
            cr.offsetMin = new Vector2(0f, 0f);
            cr.offsetMax = new Vector2(0f, 0f);
        }

        GameObject cont = new GameObject("CreditsContent");
        cont.transform.SetParent(canvasGo.transform, false);
        _container = cont.AddComponent<RectTransform>();
        cont.AddComponent<CanvasGroup>();
        if (_container != null)
        {
            _container.anchorMin = new Vector2(0.5f, 0.5f);
            _container.anchorMax = new Vector2(0.5f, 0.5f);
            _container.pivot = new Vector2(0.5f, 1f);   // 頂端對齊，方便往上推
            _container.sizeDelta = new Vector2(contentWidth, 0f);
        }

        LayoutRows();
        BuildHint(canvasGo.transform);
        _canvas.enabled = false;
        _built = true;
    }

    private CanvasGroup _hintGroup;
    private TextMeshProUGUI _hint;

    /// <summary>★1211 右下角操作提示（W／S 捲動、D 離開），跟名單文字一起淡入淡出。</summary>
    private void BuildHint(Transform parent)
    {
        if (!showControlsHint) return;
        GameObject go = new GameObject("ControlsHint");
        go.transform.SetParent(parent, false);
        _hintGroup = go.AddComponent<CanvasGroup>();
        _hintGroup.alpha = 0f;
        _hintGroup.blocksRaycasts = false;
        _hint = go.AddComponent<TextMeshProUGUI>();
        TMP_FontAsset f = bodyFont != null ? bodyFont : _font;
        if (f != null) _hint.font = f;
        _hint.fontSize = hintSize;
        _hint.color = sectionColor;
        _hint.alignment = TextAlignmentOptions.BottomRight;
        _hint.raycastTarget = false;
        RectTransform r = _hint.rectTransform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(1f, 0f);
        r.sizeDelta = new Vector2(1000f, 80f);
        r.anchoredPosition = new Vector2(-60f, 44f);
        RefreshHintText();
    }

    private void RefreshHintText()
    {
        if (_hint == null) return;
        string leave = EndingMode ? "回主選單" : "離開";
        _hint.text = PadInput.Connected
            ? "搖桿上下　捲動　　往右　" + leave
            : "W／S　捲動　　D　" + leave;
    }

    /// <summary>把 entries 排成一列一列，回填總高與最後一張卡的中心位置。</summary>
    private void LayoutRows()
    {
        float y = 0f;
        float lastCenter = 0f;
        float titleTop = 0f;

        for (int i = 0; i < entries.Count; i++)
        {
            Entry e = entries[i];
            if (e == null) continue;

            if (e.kind == Kind.Gap)
            {
                y += e.gap;
                continue;
            }

            if (e.kind == Kind.Subtitle) y -= rowSpacing + subtitleLift;

            float h;
            if (e.kind == Kind.Role && stackRoles)
            {
                // ★1211 字放大後左右兩欄擠不下：改成上下排，上面職務／曲名（小、暗），下面名字
                float hTop = MakeText(e.left, roleSize * 0.7f, sectionColor, TextAlignmentOptions.Center, 0f, y, contentWidth);
                float hName = MakeText(e.right, roleSize, textColor, TextAlignmentOptions.Center, 0f, y + hTop, contentWidth);
                h = hTop + hName + rowSpacing;
            }
            else if (e.kind == Kind.Role)
            {
                float colW = (contentWidth - columnGap) * 0.5f;
                float hL = MakeText(e.left, roleSize, textColor, TextAlignmentOptions.Right,
                                    -(colW + columnGap) * 0.5f, y, colW);
                float hR = MakeText(e.right, roleSize, textColor, TextAlignmentOptions.Left,
                                    (colW + columnGap) * 0.5f, y, colW);
                h = Mathf.Max(hL, hR);
            }
            else
            {
                float size = e.kind == Kind.Title ? titleSize
                           : e.kind == Kind.Subtitle ? subtitleSize
                           : e.kind == Kind.Section ? sectionSize
                           : e.kind == Kind.Name ? nameSize
                           : paragraphSize;
                Color col = e.kind == Kind.Section ? sectionColor : textColor;
                if (e.kind == Kind.Subtitle) col.a *= 0.8f;
                float sp = e.kind == Kind.Title ? titleSpacing
                         : e.kind == Kind.Subtitle ? subtitleSpacing
                         : e.kind == Kind.Section ? sectionSpacing : 0f;
                h = MakeText(e.left, size, col, TextAlignmentOptions.Center, 0f, y, contentWidth, sp,
                             e.kind == Kind.Title || e.kind == Kind.Subtitle);
            }

            if (e.kind == Kind.Title) { titleTop = y; lastCenter = y + h * 0.5f; }
            else if (e.kind == Kind.Subtitle) lastCenter = (titleTop + y + h) * 0.5f;   // 最後停住時兩行一起置中

            y += h + rowSpacing;
        }

        _totalHeight = y;
        // 沒有標題卡就停在整份名單的底
        _lastEntryCenter = lastCenter > 0f ? lastCenter : _totalHeight;
        if (_container != null) _container.sizeDelta = new Vector2(contentWidth, _totalHeight);
    }

    /// <summary>建一個文字列，回傳它的高度。</summary>
    private float MakeText(string text, float size, Color col, TextAlignmentOptions align,
                           float x, float yTop, float width, float charSpacing = 0f, bool isTitle = false)
    {
        GameObject go = new GameObject("Row");
        go.transform.SetParent(_container != null ? _container.transform : transform, false);

        TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
        if (t == null) return size * 1.4f;   // Editor 外的保險

        TMP_FontAsset f = (!isTitle && bodyFont != null) ? bodyFont : _font;
        if (f != null) t.font = f;
        t.text = text != null ? text : "";
        t.fontSize = size;
        t.color = col;
        t.alignment = align;
        t.enableWordWrapping = true;
        t.overflowMode = TextOverflowModes.Overflow;
        t.raycastTarget = false;
        t.lineSpacing = 20f;
        t.characterSpacing = charSpacing;

        // ★同上：TextMeshProUGUI 已帶 RectTransform。之前這裡回傳 null，
        //   每一列名單的位置與寬度都沒被設定，全部疊在同一個點上。
        RectTransform r = t.rectTransform;
        if (r != null)
        {
            r.anchorMin = new Vector2(0.5f, 1f);
            r.anchorMax = new Vector2(0.5f, 1f);
            r.pivot = new Vector2(0.5f, 1f);
            r.sizeDelta = new Vector2(width, 0f);
            r.anchoredPosition = new Vector2(x, -yTop);
        }

        t.ForceMeshUpdate();
        float h = t.preferredHeight;
        if (h <= 0f) h = size * 1.4f;
        if (r != null) r.sizeDelta = new Vector2(width, h);
        return h;
    }

    // ══════════════════════════════════════════
    // 內建名單
    //   組員與指導老師：《文字施工單_給美術與程式》《Codex 任務書》交叉核對一致
    //   素材與音樂：掃 Assets 目錄列出來的
    //   ★沒有寫在專案文件裡的人名，這裡不會出現。要補請在 Inspector 加。
    // ══════════════════════════════════════════
    [ContextMenu("重新載入內建名單")]
    private void ReloadDefault() { entries = BuildDefaultCredits(); }

    public static List<Entry> BuildDefaultCredits()
    {
        List<Entry> L = new List<Entry>();

        Add(L, Kind.Gap, "", 420f);
        Add(L, Kind.Title, "育　言");
        Add(L, Kind.Gap, "", 260f);

        Add(L, Kind.Section, "組　員");
        Add(L, Kind.Name, "江啟強");
        Add(L, Kind.Name, "陳修毅");
        Add(L, Kind.Name, "王翊安");
        Add(L, Kind.Gap, "", 160f);

        Add(L, Kind.Section, "指導老師");
        Add(L, Kind.Name, "莊宗嚴");
        Add(L, Kind.Gap, "", 220f);

        Add(L, Kind.Section, "音樂與音效");
        AddRole(L, "原創音樂・音效", "王翊安");   // ★1024 跟主選單名單一致
        Add(L, Kind.Gap, "", 60f);
        AddRole(L, "Shadows and Dust", "Scott Buckley");
        AddRole(L, "Eyes In The Void", "Scott Buckley");   // ★1211 Echoes 沒用到、拿掉；補玻璃館追逐曲
        AddRole(L, "The Last Tears", "Ashot Danielyan");
        AddRole(L, "Introspective Sad Ambient Piano", "Ashot Danielyan");
        Add(L, Kind.Gap, "", 220f);

        Add(L, Kind.Section, "字　型");
        AddRole(L, "辰宇落雁體 ChenYuluoyan", "劉韋辰・王立宇");   // ★1024 字型檔是辰宇落雁體（OFL），不是芫荽
        AddRole(L, "源泉圓體 GenSenRounded2 TW", "ButTaiwan");
        AddRole(L, "Mamelon", "MJ-WORK");
        AddRole(L, "宇文天穹 UoqMunThenKhung", "Moonlit Owen");
        AddRole(L, "霞鶩文楷 LXGW WenKai TC", "LXGW");
        Add(L, Kind.Gap, "", 220f);

        Add(L, Kind.Section, "使用素材");
        Add(L, Kind.Name, "BubbleR");
        Add(L, Kind.Name, "CloudSea");
        Add(L, Kind.Name, "Easy Transition");
        Add(L, Kind.Name, "FreeParallax");
        Add(L, Kind.Name, "MonsterMutant 7");
        Add(L, Kind.Name, "PolyOne　Rocks Stylized");
        Add(L, Kind.Name, "Rock Pack Free");
        Add(L, Kind.Name, "Stylized Environment VFX");
        Add(L, Kind.Name, "living birds");
        Add(L, Kind.Name, "EzTornado");
        Add(L, Kind.Name, "Book Head Monster");
        Add(L, Kind.Gap, "", 220f);

        Add(L, Kind.Section, "開發工具");
        Add(L, Kind.Name, "Unity 6");
        Add(L, Kind.Name, "TextMesh Pro　Cinemachine");
        Add(L, Kind.Name, "DOTween　Demigiant");
        Add(L, Kind.Name, "Hyper3D Rodin");
        Add(L, Kind.Gap, "", 300f);

        // ★這一段是規格明訂不可刪的，見《文字施工單_給美術與程式》
        Add(L, Kind.Paragraph,
            "本作插圖以生成式 AI 依團隊撰寫之提示詞產生，\n" +
            "並由團隊進行構圖審核、迭代修正與後製。");
        Add(L, Kind.Gap, "", 40f);
        Add(L, Kind.Paragraph, "音樂與音效為團隊自製。");
        // ※ 若採用上面「音樂與音效」段列出的四首授權曲，
        //   這一行建議改成：「音樂與音效除上列授權曲外，為團隊自製。」
        //   由企劃拍板，我沒有自己改。

        Add(L, Kind.Gap, "", 400f);
        Add(L, Kind.Title, "育　言");
        Add(L, Kind.Gap, "", 400f);

        return L;
    }

    private static void Add(List<Entry> L, Kind k, string text, float gap = 40f)
    {
        Entry e = new Entry();
        e.kind = k; e.left = text; e.right = ""; e.gap = gap;
        L.Add(e);
    }

    private static void AddRole(List<Entry> L, string role, string who)
    {
        Entry e = new Entry();
        e.kind = Kind.Role; e.left = role; e.right = who; e.gap = 0f;
        L.Add(e);
    }
}

/// <summary>
/// ★1211 片尾 → 主選單的轉場：換場景前蓋一層全黑（跨場景保留），主選單載入好之後慢慢淡開，然後刪掉自己。
/// 不擋點擊（raycastTarget 關掉），萬一卡住也不會讓主選單按不動；15 秒內沒換到場景也會自己淡開收掉。
/// </summary>
public class EndCreditsMenuFade : MonoBehaviour
{
    private Image _img;
    private Color _color;
    private float _fadeIn;
    private bool _sceneChanged;

    public static void Begin(Color color, float fadeIn)
    {
        GameObject go = new GameObject("★1211_EndCreditsMenuFade");
        DontDestroyOnLoad(go);
        Canvas c = go.AddComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = 32000;   // 蓋過名單（10000）和主選單所有 UI

        GameObject imgGo = new GameObject("Black");
        imgGo.transform.SetParent(go.transform, false);
        Image img = imgGo.AddComponent<Image>();
        img.raycastTarget = false;
        img.color = new Color(color.r, color.g, color.b, 1f);
        RectTransform r = img.rectTransform;
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = Vector2.zero; r.offsetMax = Vector2.zero;

        EndCreditsMenuFade f = go.AddComponent<EndCreditsMenuFade>();
        f._img = img; f._color = color; f._fadeIn = fadeIn;
    }

    private void OnEnable() { SceneManager.activeSceneChanged += OnSceneChanged; }
    private void OnDisable() { SceneManager.activeSceneChanged -= OnSceneChanged; }
    private void OnSceneChanged(Scene from, Scene to) { _sceneChanged = true; }

    private IEnumerator Start()
    {
        float waited = 0f;
        while (!_sceneChanged && waited < 15f) { waited += Time.unscaledDeltaTime; yield return null; }
        // 等主選單自己的 Start 跑完、第一幀畫出來再淡開
        yield return null;
        yield return null;

        float t = 0f;
        while (t < _fadeIn)
        {
            t += Time.unscaledDeltaTime;
            float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / _fadeIn));
            if (_img != null) _img.color = new Color(_color.r, _color.g, _color.b, a);
            yield return null;
        }
        Destroy(gameObject);
    }
}
