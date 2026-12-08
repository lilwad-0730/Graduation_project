using System.Collections;
using UnityEngine;

/// <summary>
/// 地點語音觸發器：玩家走進這個範圍就播一段語音＋字幕（整場只播一次），跟光球路徑點無關。
/// ‧ 觸發時如果有別段語音正在播，會排隊等它播完（加一小段間隔）再播，不會切掉上一段。
/// ‧ 字幕樣式從指定的 GuidanceLight 複製（沒指定就自動找場景裡第一個），可再用倍率縮放字體大小。
/// ‧ 播放走 AudioManager.PlayVoice（語音專用音軌，播的時候其他聲音自動壓低）。
/// </summary>
[RequireComponent(typeof(Collider))]
public class VoiceLineTrigger : MonoBehaviour
{
    [Header("🎙 語音")]
    public AudioClip clip;
    [Range(0f, 1f)] public float volume = 1f;
    [Tooltip("語音播放時畫面下方顯示的字幕（留空＝不顯示）。可用換行分成兩行")]
    [TextArea(2, 4)] public string subtitle;

    [Header("字幕樣式")]
    [Tooltip("字幕樣式照抄這個 GuidanceLight 的 subtitleStyle（空的話開場自動找場景裡的 GuidanceLight）")]
    public GuidanceLight subtitleStyleSource;
    [Tooltip("字幕字體大小倍率（1 = 跟光球語音一樣大）")]
    [Range(0.5f, 2f)] public float subtitleSizeMultiplier = 1f;

    [Header("排隊")]
    [Tooltip("上一段語音還在播時，等它播完後再多等幾秒才播這段")]
    public float queueGapSeconds = 0.5f;

    private bool _fired;

    private void Awake()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    private void Start()
    {
        if (subtitleStyleSource == null) subtitleStyleSource = FindFirstObjectByType<GuidanceLight>();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (_fired || clip == null) return;
        if (other.CompareTag("Player") || other.GetComponentInParent<PlayerMovement>() != null)
        {
            _fired = true;
            StartCoroutine(PlayWhenFree());
        }
    }

    private IEnumerator PlayWhenFree()
    {
        // 別段語音還在播：等它播完再加一小段間隔
        if (AudioManager.Instance != null && AudioManager.Instance.IsVoicePlaying)
        {
            while (AudioManager.Instance != null && AudioManager.Instance.IsVoicePlaying) yield return null;
            yield return new WaitForSecondsRealtime(queueGapSeconds);
        }

        if (AudioManager.Instance != null) AudioManager.Instance.PlayVoice(clip, volume);
        else AudioSource.PlayClipAtPoint(clip, Camera.main != null ? Camera.main.transform.position : transform.position, AudioManager.ScaleSfx(volume));

        VoiceSubtitle.Style style = subtitleStyleSource != null ? subtitleStyleSource.subtitleStyle.Clone() : new VoiceSubtitle.Style();
        style.fontSize *= subtitleSizeMultiplier;
        VoiceSubtitle.Show(subtitle, clip.length, style);   // 字幕留空會直接略過
    }

    private void OnDrawGizmos()
    {
        Collider col = GetComponent<Collider>();
        if (col == null) return;
        Gizmos.color = new Color(0.3f, 0.7f, 1f, 0.3f);
        Gizmos.DrawCube(col.bounds.center, col.bounds.size);
        Gizmos.color = new Color(0.3f, 0.7f, 1f, 0.9f);
        Gizmos.DrawWireCube(col.bounds.center, col.bounds.size);
    }
}
