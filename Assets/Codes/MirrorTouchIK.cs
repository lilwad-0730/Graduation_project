using UnityEngine;

/// <summary>
/// ★1211 鏡牆演出：她把右手貼在鏡面上。
/// 由 MirrorWallAbsorbCutscene 在演出時掛到主角的 Animator 物件上（OnAnimatorIK 一定要跟 Animator 在同一個物件）。
/// 手的高度、前後（從鏡頭看是深度方向，撫摸的動作）照動作檔走，只把左右位置釘在鏡面中線上：
/// 手舉起來時才慢慢貼上去，放下時慢慢離開，不會一下子吸過去。
/// PlayerAnimator 的 Main 層要開 IK Pass（Tools/★1211 設定鏡前揮手動作 會順便打開）。
/// </summary>
[DisallowMultipleComponent]
public class MirrorTouchIK : MonoBehaviour
{
    [Tooltip("總權重（演出控制：揮手開始淡入、結束淡出）")]
    public float masterWeight;
    [Tooltip("手腕要停在的世界 x（鏡面中線，已經扣掉手掌的厚度）")]
    public float glassX;
    [Tooltip("腳底的世界 y")]
    public float feetY;
    [Tooltip("頭頂骨頭離腳底的高度，用來判斷手舉到多高了")]
    public float headHeight = 2f;

    /// <summary>這一幀實際用了多少權重（0＝手沒貼著鏡子）</summary>
    public float AppliedWeight { get; private set; }

    private Animator _a;

    private void Awake() { _a = GetComponent<Animator>(); }

    private void OnAnimatorIK(int layerIndex)
    {
        if (_a == null || layerIndex != 0) return;
        Vector3 p = _a.GetIKPosition(AvatarIKGoal.RightHand);   // 動作檔這一幀的手腕位置
        float r = headHeight > 0.01f ? (p.y - feetY) / headHeight : 0f;
        // 動作裡手垂著時大約在頭高的 0.26、舉起來貼著時大約 0.73 以上
        float raise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.68f, r));
        float w = Mathf.Clamp01(masterWeight) * raise;
        AppliedWeight = w;
        if (w <= 0.001f)
        {
            _a.SetIKPositionWeight(AvatarIKGoal.RightHand, 0f);
            return;
        }
        Vector3 t = p;
        t.x = glassX;
        _a.SetIKPosition(AvatarIKGoal.RightHand, t);
        _a.SetIKPositionWeight(AvatarIKGoal.RightHand, w);
    }
}
