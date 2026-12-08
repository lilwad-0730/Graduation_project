using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// ★1208 外接螢幕試玩：遊戲視窗沒焦點（主螢幕在做別的事）時照樣跑、照樣能用手把玩。
///
///  - 遊戲不暫停（Application.runInBackground）。
///  - 新輸入系統在背景也收輸入（IgnoreFocus），但沒焦點時把鍵盤、滑鼠停掉，只留手把：
///    不然你在主螢幕打字、移滑鼠，遊戲的按鍵提示會被切成鍵盤圖示（InputPrompt 讀的是 Mouse.current）。
///  - 鍵盤本來就只送給有焦點的視窗，所以要用鍵盤試玩得點一下遊戲視窗；手把不用。
///  - ★1208b 手把只操作遊戲：沒焦點時一動手把（按鍵或搖桿），就把遊戲視窗拉回前景，
///    不然有焦點的那個視窗（瀏覽器、檔案總管等會吃手把的程式）也會跟著動。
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

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        GameObject go = new GameObject("[BackgroundPlay 手把搶焦點]");
        go.hideFlags = HideFlags.HideInHierarchy;
        Object.DontDestroyOnLoad(go);
        go.AddComponent<PadFocusGrabber>();
#endif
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

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    /// <summary>遊戲沒焦點時，手把一有動作就把遊戲視窗拉回前景（只在 Windows 正式版）。</summary>
    private class PadFocusGrabber : MonoBehaviour
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern System.IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(System.IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool BringWindowToTop(System.IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(System.IntPtr h, int cmd);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsIconic(System.IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(System.IntPtr h, out uint pid);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();

        private System.IntPtr _hwnd;
        private float _nextTry;

        private void Update()
        {
            if (Application.isFocused) { RememberOwnWindow(); return; }
            if (Time.unscaledTime < _nextTry || !AnyPadActivity()) return;
            _nextTry = Time.unscaledTime + 0.5f;
            GrabFocus();
        }

        /// <summary>有焦點時記下自己的視窗（前景視窗屬於這個程式才算）。</summary>
        private void RememberOwnWindow()
        {
            if (_hwnd != System.IntPtr.Zero) return;
            System.IntPtr fg = GetForegroundWindow();
            if (fg == System.IntPtr.Zero) return;
            GetWindowThreadProcessId(fg, out uint pid);
            if (pid == GetCurrentProcessId()) _hwnd = fg;
        }

        private static bool AnyPadActivity()
        {
            foreach (Gamepad p in Gamepad.all)
            {
                if (p == null) continue;
                if (p.leftStick.ReadValue().sqrMagnitude > 0.25f || p.rightStick.ReadValue().sqrMagnitude > 0.25f) return true;
                if (p.dpad.ReadValue().sqrMagnitude > 0.25f) return true;
                if (p.buttonSouth.isPressed || p.buttonNorth.isPressed || p.buttonEast.isPressed || p.buttonWest.isPressed) return true;
                if (p.leftShoulder.isPressed || p.rightShoulder.isPressed || p.leftTrigger.isPressed || p.rightTrigger.isPressed) return true;
                if (p.startButton.isPressed || p.selectButton.isPressed || p.leftStickButton.isPressed || p.rightStickButton.isPressed) return true;
            }
            return false;
        }

        private void GrabFocus()
        {
            System.IntPtr hwnd = _hwnd != System.IntPtr.Zero ? _hwnd : System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
            if (hwnd == System.IntPtr.Zero) return;
            if (IsIconic(hwnd)) ShowWindow(hwnd, 9);   // SW_RESTORE

            // Windows 不讓背景程式直接搶前景：暫時把輸入接到目前前景視窗的執行緒上，SetForegroundWindow 才會成功
            uint fgThread = GetWindowThreadProcessId(GetForegroundWindow(), out _);
            uint myThread = GetCurrentThreadId();
            bool attached = fgThread != 0 && fgThread != myThread && AttachThreadInput(myThread, fgThread, true);
            BringWindowToTop(hwnd);
            SetForegroundWindow(hwnd);
            if (attached) AttachThreadInput(myThread, fgThread, false);
        }
    }
#endif
}
