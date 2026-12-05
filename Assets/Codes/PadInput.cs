using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// ★1115 手把支援（只讀手把，沒接手把＝全部回傳「沒按」，鍵盤操作完全不受影響）。
///
///  用 Unity 的 Input System（Gamepad.current）讀，所以 Xbox、PlayStation、Switch Pro 的按鈕位置都一樣，不用管各家編號不同。
///  專案的輸入設定是「兩套都開」（Both），原本的鍵盤程式照舊，這裡只是「另外多一條路」，各處用 || 接上去。
///
///  對照（以 Xbox 命名，PlayStation 對應位置）：
///   ・左搖桿／十字鍵左右　　　走（原本 Horizontal 軸就吃搖桿，這裡補十字鍵）
///   ・Y（三角）　　　　　　　 跳／游泳往上（★1205 原本是 A）
///   ・X（方塊）　　　　　　　 抓住拖動（＝鍵盤左 Shift）、也算「按住 Shift 推石」
///   ・B（圈）　　　　　　　　 點燭火（玻璃館）＋硬撐石化（荒原）——只有這兩關有作用，其他關卡 B 不做事（★1205 原本是盾牌／Y）
///   ・A（叉）　　　　　　　　 只用在主選單確定（遊戲裡不用）
///   ・搖桿／十字鍵 下　　　　 游泳往下（★1205 硬撐改成只用 B，不再用搖桿往下）
///   ・盾牌：1008 會議已取消（shieldEnabled 關），★1205 連手把的 B 綁定也拿掉
///   ・搖桿／十字鍵 上　　　　 游泳往上、選單往上
///   ・Start　　　　　　　　　 選單返回（＝Esc）
/// </summary>
public static class PadInput
{
    private const float Dead = 0.5f;

    private static Gamepad Pad => Gamepad.current;

    /// <summary>★1205 舊輸入的 joystick button 編號備援：只有新輸入系統沒認到手把時才算（認到了就只看標準位置，PlayStation 等編號不同的手把不會按錯鈕）。</summary>
    private static bool LegacyPad(bool v) { return Pad == null && v; }

    public static bool Connected => Pad != null;

    // ── 走 ──
    /// <summary>十字鍵左右（搖桿已由 Input.GetAxis("Horizontal") 處理，這裡只補十字鍵）。-1／0／1。</summary>
    public static float DpadHorizontal
    {
        get
        {
            Gamepad p = Pad; if (p == null) return 0f;
            if (p.dpad.right.isPressed) return 1f;
            if (p.dpad.left.isPressed) return -1f;
            return 0f;
        }
    }

    /// <summary>★1205 左搖桿左右（新輸入系統直接讀，-1～1，有死區）。原本只靠舊輸入的 Horizontal 軸，那條路斷掉時搖桿就整個沒反應，這裡當備援。</summary>
    public static float StickHorizontal
    {
        get
        {
            Gamepad p = Pad; if (p == null) return 0f;
            float x = p.leftStick.x.ReadValue();
            return Mathf.Abs(x) < 0.25f ? 0f : x;
        }
    }

    // ── 跳／確定 ──
    // ★1205 跳改成 Y（buttonNorth）；另外多接舊輸入的 joystick button 3（Xbox 的 Y），認不到標準手把時也能跳
    public static bool JumpDown => (Pad != null && Pad.buttonNorth.wasPressedThisFrame) || LegacyPad(Input.GetKeyDown(KeyCode.JoystickButton3));
    public static bool JumpHeld => (Pad != null && Pad.buttonNorth.isPressed) || LegacyPad(Input.GetKey(KeyCode.JoystickButton3));
    /// <summary>主選單確定：A 或 Y 都行（遊戲裡 A 不做事，所以不會跟任何動作衝突）。</summary>
    public static bool MenuConfirmDown => JumpDown || (Pad != null && Pad.buttonSouth.wasPressedThisFrame) || LegacyPad(Input.GetKeyDown(KeyCode.JoystickButton0));

    // ── 抓取（＝Shift）──
    // 同跳躍：另外多接舊輸入的 joystick button 2（Xbox 的 X）
    public static bool GrabDown => (Pad != null && Pad.buttonWest.wasPressedThisFrame) || LegacyPad(Input.GetKeyDown(KeyCode.JoystickButton2));
    public static bool GrabUp => (Pad != null && Pad.buttonWest.wasReleasedThisFrame) || LegacyPad(Input.GetKeyUp(KeyCode.JoystickButton2));
    public static bool GrabHeld => (Pad != null && Pad.buttonWest.isPressed) || LegacyPad(Input.GetKey(KeyCode.JoystickButton2));

    // ── 其他動作 ──
    // ★1205 B（buttonEast）＝點燭火＋硬撐。只有玻璃館燭火（CandleAuraGlow）與荒原硬撐（PlayerPetrification）會讀，其他關卡沒人讀＝B 不做事
    public static bool CandleDown => (Pad != null && Pad.buttonEast.wasPressedThisFrame) || LegacyPad(Input.GetKeyDown(KeyCode.JoystickButton1));
    public static bool BraceHeld => (Pad != null && Pad.buttonEast.isPressed) || LegacyPad(Input.GetKey(KeyCode.JoystickButton1));
    public static bool BackDown => Pad != null && Pad.startButton.wasPressedThisFrame;

    // ── 上下（游泳、硬撐）──
    public static bool DownHeld
    {
        get { Gamepad p = Pad; return p != null && (p.leftStick.y.ReadValue() < -Dead || p.dpad.down.isPressed); }
    }
    public static bool UpHeld
    {
        get { Gamepad p = Pad; return p != null && (p.leftStick.y.ReadValue() > Dead || p.dpad.up.isPressed); }
    }

    /// <summary>選單上下：搖桿或十字鍵往下／往上「推一下」回傳 +1／-1（邊緣觸發，按住不連跳），其他回傳 0。</summary>
    public static int MenuStep
    {
        get
        {
            Gamepad p = Pad; if (p == null) return 0;
            if (Time.frameCount != _stepFrame)   // 同一幀被問幾次都是同一個答案
            {
                _stepFrame = Time.frameCount;
                float y = p.leftStick.y.ReadValue();
                int dir = (y < -Dead || p.dpad.down.isPressed) ? 1 : ((y > Dead || p.dpad.up.isPressed) ? -1 : 0);
                _stepResult = (dir != 0 && dir != _prevDir) ? dir : 0;
                _prevDir = dir;
            }
            return _stepResult;
        }
    }
    private static int _prevDir, _stepResult, _stepFrame = -1;

    // ── ★1205 選單用（設定頁／名單頁的手把操作）──
    /// <summary>選單左右（搖桿或十字鍵，-1～1）。</summary>
    public static float MenuAxisX
    {
        get
        {
            Gamepad p = Pad; if (p == null) return 0f;
            if (p.dpad.right.isPressed) return 1f;
            if (p.dpad.left.isPressed) return -1f;
            return p.leftStick.x.ReadValue();
        }
    }
    /// <summary>選單上下（往上是正，搖桿或十字鍵）。</summary>
    public static float MenuAxisY
    {
        get
        {
            Gamepad p = Pad; if (p == null) return 0f;
            if (p.dpad.up.isPressed) return 1f;
            if (p.dpad.down.isPressed) return -1f;
            return p.leftStick.y.ReadValue();
        }
    }
    /// <summary>選單返回：X、B 或 Start（遊戲裡 X 是抓取、B 是燭火／硬撐，選單裡沒有這些動作，所以不衝突）。</summary>
    public static bool MenuBackDown => BackDown || (Pad != null && (Pad.buttonWest.wasPressedThisFrame || Pad.buttonEast.wasPressedThisFrame));
    /// <summary>設定頁切分頁：LB＝-1、RB＝+1。</summary>
    public static int MenuTabStep
    {
        get
        {
            Gamepad p = Pad; if (p == null) return 0;
            if (p.leftShoulder.wasPressedThisFrame) return -1;
            if (p.rightShoulder.wasPressedThisFrame) return 1;
            return 0;
        }
    }

    /// <summary>任何手把動作正在進行（給「玩家有沒有在操作」這類判斷用）。</summary>
    public static bool AnyHeld
    {
        get
        {
            Gamepad p = Pad; if (p == null) return false;
            return p.buttonSouth.isPressed || p.buttonWest.isPressed || p.buttonEast.isPressed || p.buttonNorth.isPressed
                || Mathf.Abs(p.leftStick.x.ReadValue()) > 0.2f || Mathf.Abs(p.leftStick.y.ReadValue()) > 0.2f
                || p.dpad.ReadValue().sqrMagnitude > 0.01f;
        }
    }
}
