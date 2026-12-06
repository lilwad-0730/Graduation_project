using UnityEngine;

/// <summary>
/// ★1204 荒原死亡套件・模組「五次才死」（M 12/4：「是被風吹五次後才觸發死亡」）。
/// 只在荒原把 PlayerPetrification.maxPetrifyCount 改成 Hits（5）；離開荒原改回原本的值（Player.prefab 存的是 3）。
/// 什麼算一次＝被動石化（沒躲在岩壁後面、沒按 S 硬撐，被風吹到），沿用原本的判定，這裡不改。
/// 拿掉：DesertFiveHits.Enabled = false，或刪掉這個檔（就回到 3 次）。
/// </summary>
[DisallowMultipleComponent]
public class DesertFiveHits : MonoBehaviour
{
    /// <summary>★1206 M：「結合風吹四次就死掉」→ 關掉，次數照 Player.prefab 的 maxPetrifyCount（4）。要改回 5 次再打開。</summary>
    public static bool Enabled = false;
    /// <summary>被吹到幾次才死。</summary>
    public static int Hits = 5;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot() { DesertDeathKit.AutoInstall(typeof(DesertFiveHits), () => Enabled); }

    private PlayerPetrification _pet;
    private int _original = -1;
    private float _nextFind;

    private void Update()
    {
        if (!Enabled) { Restore(); return; }
        if (_pet == null)
        {
            if (Time.unscaledTime < _nextFind) return;
            _nextFind = Time.unscaledTime + 0.5f;
            _pet = FindAnyObjectByType<PlayerPetrification>();
            if (_pet == null) return;
            _original = _pet.maxPetrifyCount;
            Debug.Log($"❄️【荒原死亡套件】五次才死：荒原裡石化 {_original} 次死 → {Hits} 次。");
        }
        if (_pet.maxPetrifyCount != Hits) _pet.maxPetrifyCount = Mathf.Clamp(Hits, 1, 10);
    }

    private void Restore()
    {
        if (_pet != null && _original > 0) _pet.maxPetrifyCount = _original;
        _pet = null;
    }

    private void OnDisable() { Restore(); }
}
