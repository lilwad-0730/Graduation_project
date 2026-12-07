using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// ★1205 手把開關遊戲中的設定選單：按 Start（手把中間右邊那顆，有的手把印成齒輪）＝跟點右上角齒輪一樣；
/// 設定開著時按 Start、B 或 X 關掉。只在關卡裡有效（主選單、繪本、轉場中不動）；沒接手把時完全不做事。
/// 設定本體不改，只是替它多一個手把開關。
/// </summary>
public class InGameSettingsPad : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (FindAnyObjectByType<InGameSettingsPad>() != null) return;
        GameObject go = new GameObject("[手把開設定]");
        DontDestroyOnLoad(go);
        go.AddComponent<InGameSettingsPad>();
    }

    private GameObject _setting;
    private float _nextFind;

    /// <summary>★1208 演出、重生、故事卡、慢動作進行中不給用手把開設定：這些段落自己在控制時間，
    /// 中途插一個暫停進去會互相搶（亂按時遊戲停住的來源）。滑鼠的齒輪不受影響。</summary>
    private static bool InForcedSequence()
    {
        if (Time.timeScale < 0.99f) return true;
        if (PlayerRespawnSystem.IsAnyRespawning || StoryPageCard.IsPlaying) return true;
        if (MirrorWallAbsorbCutscene.IsAnyCutsceneRunning || ShadowMonsterController.IsAnyRevealRunning) return true;
        StoryCardPlayer cards = FindAnyObjectByType<StoryCardPlayer>();   // 不用 Instance：它找不到會自己生一個
        return cards != null && cards.IsPlaying;
    }

    private void Update()
    {
        if (!PadInput.Connected) return;
        string scene = SceneManager.GetActiveScene().name;
        if (!ProgressSave.IsGameplay(scene)) { _setting = null; return; }
        if (_setting == null)
        {
            if (Time.unscaledTime < _nextFind) return;
            _nextFind = Time.unscaledTime + 0.5f;
            foreach (PauseGameWhileActive p in FindObjectsByType<PauseGameWhileActive>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (p != null && p.gameObject.name == "SETTING") { _setting = p.gameObject; break; }
            if (_setting == null) return;
            if (_setting.GetComponent<InGameSettingsNav>() == null) _setting.AddComponent<InGameSettingsNav>();   // 設定裡面的手把操作（選項、滑桿、按鈕）
        }

        bool open = _setting.activeSelf;
        // ★1208 換場景轉場中，開關都不動（回主選單轉到一半又按掉，遊戲會在轉場底下繼續跑）
        var st = PixeLadder.EasyTransition.SceneTransitioner.Instance;
        if (st != null && st.IsTransitioning) return;
        if (!open)
        {
            if (!PadInput.BackDown) return;
            if (InForcedSequence()) return;
            _setting.SetActive(true);
            PadRumble.PlayUIPad(PadRumble.Settings.uiConfirm);   // ★1207 手把震動：開設定
        }
        else if (PadInput.MenuBackDown) { _setting.SetActive(false); PadRumble.PlayUIPad(PadRumble.Settings.uiBack); }   // ★1207 手把震動：關設定
    }
}
