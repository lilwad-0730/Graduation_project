using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// ★1206 設定選單「操作」分頁：最後一次用手把就換成手把說明圖（PadGuide），用鍵盤滑鼠就顯示原本的鍵盤說明。
///
///  分頁切換（SettingsCategorySwitcher）會直接 SetActive 這頁底下每個子物件，所以這裡不碰 SetActive，只切 Renderer／文字的 enabled，
///  兩邊不會互相蓋掉；疊層（SettingsPopupOverlayPresenter）也是看 enabled 決定畫不畫。
///  鍵盤說明＝名字含「guide_ keyboard」的圖和字；手把說明＝子物件 PadGuide。
/// </summary>
public sealed class GuideInputModeSwitcher : MonoBehaviour
{
    private const string KeyboardTag = "guide_ keyboard";

    private readonly List<SpriteRenderer> _kbSprites = new List<SpriteRenderer>();
    private readonly List<TMP_Text> _kbTexts = new List<TMP_Text>();
    private SpriteRenderer _pad;
    private bool? _shownPad;

    private void Awake()
    {
        foreach (SpriteRenderer r in GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (r.gameObject.name == "PadGuide") _pad = r;
            else if (r.gameObject.name.Contains(KeyboardTag)) _kbSprites.Add(r);
        }
        foreach (TMP_Text t in GetComponentsInChildren<TMP_Text>(true))
            if (t.gameObject.name.Contains(KeyboardTag)) _kbTexts.Add(t);
        if (_pad == null) Debug.LogWarning("【操作說明】Guide 底下找不到 PadGuide，手把時仍顯示鍵盤說明。");
    }

    private void OnEnable() { _shownPad = null; Apply(); }

    // 在疊層（執行順序 10001）複製畫面之前切好
    private void LateUpdate() { Apply(); }

    private void Apply()
    {
        bool pad = InputPrompt.IsPad && _pad != null;
        if (_shownPad == pad) return;
        _shownPad = pad;
        if (_pad != null) _pad.enabled = pad;
        foreach (SpriteRenderer r in _kbSprites) if (r != null) r.enabled = !pad;
        foreach (TMP_Text t in _kbTexts) if (t != null) t.enabled = !pad;
    }
}
