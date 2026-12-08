using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// ★1208 外接螢幕試玩：遊戲視窗沒焦點（主螢幕在做別的事）時照樣跑、照樣能用手把玩。
///
///  - 遊戲不暫停（Application.runInBackground）。
///  - 新輸入系統在背景也收輸入（IgnoreFocus），但沒焦點時把鍵盤、滑鼠停掉，只留手把：
///    不然你在主螢幕打字、移滑鼠，遊戲的按鍵提示會被切成鍵盤圖示（InputPrompt 讀的是 Mouse.current）。
///  - 鍵盤本來就只送給有焦點的視窗，所以要用鍵盤試玩得點一下遊戲視窗；手把不用。
///
/// 關掉：Enabled = false（回到切走就暫停）。
/// </summary>
public static class BackgroundPlay
{
    public static bool Enabled = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Boot()
    {
        if (!Enabled) return;
        Application.runInBackground = true;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        Application.focusChanged += OnFocusChanged;
        OnFocusChanged(Application.isFocused);
    }

    private static void OnFocusChanged(bool focused)
    {
        SetEnabled(Keyboard.current, focused);
        SetEnabled(Mouse.current, focused);
    }

    private static void SetEnabled(InputDevice d, bool on)
    {
        if (d == null || d.enabled == on) return;
        if (on) InputSystem.EnableDevice(d);
        else InputSystem.DisableDevice(d);
    }
}
