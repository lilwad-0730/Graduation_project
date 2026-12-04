using System.Collections;
using UnityEngine;

/// <summary>
/// ★1204 荒原死亡套件・模組「結冰」（M 12/4：「以滿屏的霜代替屏幕全黑」）。
/// 被風吹第五次死的那一刻：整片霜蓋滿、只剩黑色的她（BraceFrostFX 的第五次那一刻），停一下，
/// 再整個變成滿屏的霜（取代原本的黑屏）。之後交給下一個模組（兩個世界）或直接回復活點。
/// 拿掉：DesertDeathFreeze.Enabled = false，或刪掉這個檔（死掉時直接變成滿屏的霜，沒有「只剩黑色的她」那一下）。
/// </summary>
[DisallowMultipleComponent]
public class DesertDeathFreeze : MonoBehaviour, DesertDeathKit.IDeathStage
{
    public static bool Enabled = true;

    [Tooltip("整片霜蓋滿後，只剩黑色的她停多久（秒）")]
    public float holdSeconds = 1.2f;
    [Tooltip("變成滿屏的霜要幾秒")]
    public float whiteSeconds = 0.9f;

    public int Order { get { return 10; } }
    public bool StageActive { get { return Enabled && isActiveAndEnabled; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot() { DesertDeathKit.AutoInstall(typeof(DesertDeathFreeze), () => Enabled); }

    private void OnEnable() { DesertDeathKit.Register(this); }
    private void OnDisable() { DesertDeathKit.Unregister(this); }

    public IEnumerator Run(DesertDeathKit.Context ctx)
    {
        float rise = BraceFrostFX.BeginDeathCover();   // 還要幾秒才蓋滿（找不到 BraceFrostFX 就是 -1）
        float wait = (rise >= 0f ? rise : 0f) + Mathf.Max(0f, holdSeconds);
        float t = 0f;
        while (t < wait) { t += Time.unscaledDeltaTime; yield return null; }
        yield return DesertDeathKit.FadeWhite(1f, whiteSeconds);
        BraceFrostFX.ResetForDeath();                   // 滿屏的霜底下：把整片霜、剪影、四個角收掉（重生後重新算）
    }

    public void AfterRespawn(DesertDeathKit.Context ctx) { BraceFrostFX.ResetForDeath(); }
}
