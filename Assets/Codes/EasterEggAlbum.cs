using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// ★1211 水下彩蛋相簿：碰到 note paper_easter_egg（名字裡有 easter_egg 的日誌紙）就打開。
///
/// 跟闖關機制完全分開：不算日誌張數、不出 D 卡、不給呼吸緩解、不記存檔點、不被呼吸引導指過去（見 CollectibleNote.CollectItem）。
/// 畫面照日誌照片頁：日誌紙紋鋪底、相紙白邊加陰影的照片在正中、落定進場。
/// 照片放 Resources/EasterEgg/egg_photo_1..N（數字＝順序，從 1 開始連號，缺號就停），
/// 玩家按任一鍵（Esc 除外）／手把 A 才翻下一張，最後一張再按就闔上。翻相簿時世界暫停。
/// </summary>
public partial class EasterEggAlbum : MonoBehaviour
{
    public static bool IsPlaying { get; private set; }
    public static bool IsEggNote(Component c) { return c != null && c.name.Contains("easter_egg"); }

    private const string PhotoPath = "EasterEgg/egg_photo_";
    private const string PaperPath = "Diary/diary_paper";
    private const string LastPageText = "慶祝！莊宗嚴教授在南大服務第20週年！";   // 最後一張照片底下（取代「按任意鍵　闔上」）
    private static readonly Color Ink = new Color(0.169f, 0.157f, 0.133f, 1f);
    private const float MinShow = 0.6f;     // 每張至少停這麼久才吃按鍵（防連按跳過）
    private const float SettlePixels = 26f;

    private CanvasGroup _root, _photoGroup;
    private Image _photo;
    private TextMeshProUGUI _counter, _hint;

    public static void Open(PlayerMovement pm)
    {
        if (IsPlaying) return;
        GameObject go = new GameObject("EasterEggAlbum");
        EasterEggAlbum album = go.AddComponent<EasterEggAlbum>();
        album.StartCoroutine(album.Run(pm));
    }

    /// <summary>★1211 隱藏版：全自動的華麗播映（EasterEggAlbumShow.cs）。只有玻璃館的隱藏光球會叫（GlassHallSecretRoute）。</summary>
    public static void OpenShow(PlayerMovement pm)
    {
        if (IsPlaying) return;
        GameObject go = new GameObject("EasterEggAlbum");
        EasterEggAlbum album = go.AddComponent<EasterEggAlbum>();
        album.StartCoroutine(album.RunShow(pm));
    }

    private IEnumerator Run(PlayerMovement pm)
    {
        IsPlaying = true;
        _forceNext = false;
        float prevScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;
        if (pm != null) pm.isCutsceneFrozen = true;
        try
        {
            Build();
            int count = 0;
            while (Resources.Load<Texture2D>(PhotoPath + (count + 1)) != null) count++;
            Debug.Log("【彩蛋相簿】打開，共 " + count + " 張");

            yield return Fade(_root, 0f, 1f, 0.6f);
            for (int i = 1; i <= count; i++)
            {
                _photo.sprite = LoadSprite(PhotoPath + i);
                _counter.text = i + " / " + count;
                bool last = i == count;
                _hint.text = last ? LastPageText : InputPrompt.Pick("按任意鍵　下一張", "按 A　下一張");
                _hint.fontSize = last ? 38f : 30f;   // 最後一張的祝賀詞大一點、深一點
                _hint.alpha = last ? 0.9f : 0.55f;
                float tilt = (i % 2 == 0 ? 1f : -1f) * 1.2f;
                yield return SettleIn(tilt);
                _forceNext = false;   // 測試選單在換頁動畫中按的不算（跟真的按鍵一樣）
                float t = 0f;
                while (!(t >= MinShow && NextPressed())) { t += Time.unscaledDeltaTime; yield return null; }
                if (i < count) yield return Fade(_photoGroup, 1f, 0f, 0.25f);
            }
            yield return FireworksAfterPhotos();   // ★1211 翻完放煙火（EasterEggAlbumFireworks.cs）
            yield return Fade(_root, 1f, 0f, 0.6f);
        }
        finally
        {
            Time.timeScale = prevScale;
            if (pm != null) pm.isCutsceneFrozen = false;
            IsPlaying = false;
            Destroy(gameObject);
        }
    }

    private static bool _forceNext;
    /// <summary>測試選單用：當作玩家按了一下。</summary>
    public static void Next() { _forceNext = true; }

    private static bool NextPressed()
    {
        if (_forceNext) { _forceNext = false; return true; }
        return (Input.anyKeyDown && !Input.GetKeyDown(KeyCode.Escape)) || PadInput.MenuConfirmDown;
    }

    private IEnumerator SettleIn(float tilt)
    {
        RectTransform r = _photo.rectTransform;
        float t = 0f, dur = 0.45f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / dur), 3f);
            _photoGroup.alpha = k;
            r.anchoredPosition = new Vector2(0f, 10f - SettlePixels * (1f - k));
            r.localRotation = Quaternion.Euler(0f, 0f, tilt * (1f + 1.5f * (1f - k)));
            yield return null;
        }
        _photoGroup.alpha = 1f;
        r.anchoredPosition = new Vector2(0f, 10f);
        r.localRotation = Quaternion.Euler(0f, 0f, tilt);
    }

    private static IEnumerator Fade(CanvasGroup g, float from, float to, float dur)
    {
        for (float t = 0f; t < dur; t += Time.unscaledDeltaTime)
        {
            g.alpha = Mathf.Lerp(from, to, t / dur);
            yield return null;
        }
        g.alpha = to;
    }

    private void Build()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10050;   // 比故事卡（10000）高
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        _root = gameObject.AddComponent<CanvasGroup>();
        _root.alpha = 0f;

        Image paper = NewUI<Image>("Paper", transform);
        Stretch(paper.rectTransform);
        paper.sprite = LoadSprite(PaperPath);
        paper.color = paper.sprite != null ? Color.white : new Color(0.93f, 0.89f, 0.80f, 1f);

        GameObject pg = new GameObject("PhotoGroup", typeof(RectTransform));
        pg.transform.SetParent(transform, false);
        Stretch((RectTransform)pg.transform);
        _photoGroup = pg.AddComponent<CanvasGroup>();
        _photoGroup.alpha = 0f;   // 照片還沒放進去前不能露出空白框
        _photo = NewUI<Image>("Photo", pg.transform);
        _photo.preserveAspect = true;
        _photo.rectTransform.sizeDelta = new Vector2(1240f, 960f);   // 高 960 決定大小；寬一點，加寬的橫向照片才不會被縮小

        TMP_FontAsset font = LoadFont();
        _counter = NewText("Counter", font, 30f, new Vector2(760f, -470f), 0.6f);
        _hint = NewText("Hint", font, 30f, new Vector2(0f, -490f), 0.55f);
    }

    private TextMeshProUGUI NewText(string n, TMP_FontAsset font, float size, Vector2 pos, float alpha)
    {
        TextMeshProUGUI t = NewUI<TextMeshProUGUI>(n, transform);
        if (font != null) t.font = font;
        t.fontSize = size;
        t.characterSpacing = 6f;
        t.alignment = TextAlignmentOptions.Center;
        t.color = new Color(Ink.r, Ink.g, Ink.b, alpha);
        t.rectTransform.sizeDelta = new Vector2(1400f, 60f);
        t.rectTransform.anchoredPosition = pos;
        return t;
    }

    private static T NewUI<T>(string n, Transform parent) where T : Graphic
    {
        GameObject go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        T g = go.AddComponent<T>();
        g.raycastTarget = false;
        return g;
    }

    private static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = Vector2.zero; r.offsetMax = Vector2.zero;
    }

    private static Sprite LoadSprite(string path)
    {
        Sprite s = Resources.Load<Sprite>(path);
        if (s != null) return s;
        Texture2D t = Resources.Load<Texture2D>(path);
        return t != null ? Sprite.Create(t, new Rect(0f, 0f, t.width, t.height), new Vector2(0.5f, 0.5f), 100f) : null;
    }

    private static TMP_FontAsset LoadFont()
    {
        StoryCardFontConfig cfg = Resources.Load<StoryCardFontConfig>("StoryCardFontConfig");
        if (cfg != null && cfg.font != null) return cfg.font;
        return TMP_Settings.defaultFontAsset;
    }
}
