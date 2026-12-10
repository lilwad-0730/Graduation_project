using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Cinemachine;

/// <summary>
/// 我你他　過場文字卡掛鉤（換場景用・零改動版）
///
/// 用在會換場景的卡片 —— 施工單第二節的 M3、M4、M5。
///
/// 【怎麼用】
///   把這支腳本掛在「已經有 SceneTransitionZone 的那個物件」上，cardId 填 M3 / M4 / M5。
///   就這樣。不用改 SceneTransitionZone.cs 一個字。
///
/// 【它做了什麼】
///   Awake 時把同物件上的 SceneTransitionZone 停用，接管轉場：
///       鎖玩家 →（SinkWater 模式先下沉）→ 淡黑 → 播文字卡 → 設出生點 → 載場景
///   目標場景、出生點、淡出時間、下沉參數、音效，全部直接讀原本
///   SceneTransitionZone 上已經填好的值，不用重填。
///
/// 【什麼時候不要用這支】
///   如果你們願意改 SceneTransitionZone.cs 那六行（見《掛接說明》第二節），
///   那條路比較好 —— 它走的是原本測過的轉場流程，
///   剛體約束、IResettable、AudioManager 都照舊。
///   這支是為了「不想動既有程式」而存在的替代方案。
/// </summary>
[RequireComponent(typeof(SceneTransitionZone))]
[DisallowMultipleComponent]
public class StoryCardZoneHook : MonoBehaviour
{
    [Header("要播哪張卡")]
    [Tooltip("M3＝荒原→水下　M4＝水下→玻璃館　M5＝玻璃館→結局")]
    public string cardId = "M4";

    [Header("行為")]
    [Tooltip("勾起來才會接管。取消勾選＝完全不干涉，SceneTransitionZone 照原本跑")]
    public bool takeOver = true;

    [Header("文字卡之後接轉場漫畫")]
    [Tooltip("播完卡後先翻一段轉場漫畫再進下一關。-1＝依 cardId 自動（M3 荒原→水下自動接掉落段 042~048）；設 0 以上則用指定頁碼（0 起算）")]
    public int comicStartPage = -1;

    [Tooltip("轉場漫畫結束頁（0 起算，含）。僅在起始頁 >= 0 時生效")]
    public int comicEndPage = -1;

    public enum ExitStyle { Auto, Freeze, Descend }

    [Header("★1211 出口演出：沉入黑暗")]
    [Tooltip("Freeze＝原本的做法：碰到出口整個世界瞬間凍結、她定格在畫面正中間，字直接疊上去。\n" +
             "Descend＝沉入黑暗：鏡頭停在原地，她慢慢往下沉、沉出畫面，字在她消失時才浮現（世界不凍結，泡泡、光照樣在動）。\n" +
             "Auto＝水下（場景名含 underwater）用 Descend，其他照舊 Freeze")]
    public ExitStyle exitStyle = ExitStyle.Auto;
    [Tooltip("沉多久（秒）")]
    public float descendSeconds = 3.6f;
    [Tooltip("沉多深（公尺）。要比半個畫面高（約 7）才會沉出畫面")]
    public float descendDistance = 10f;
    [Tooltip("沉到第幾成時開始浮出文字（0～1）。0.55＝她沉到一半多、快離開畫面時字才出來")]
    [Range(0f, 1f)] public float cardStartAt = 0.55f;
    [Tooltip("下沉時左右輕輕飄的幅度（公尺）")]
    public float descendSway = 0.25f;

    private SceneTransitionZone _zone;
    private bool _fired;

    private void Awake()
    {
        _zone = GetComponent<SceneTransitionZone>();
        if (_zone == null)
        {
            Debug.LogWarning("[StoryCardZoneHook] 同一個物件上沒有 SceneTransitionZone，這支不會作用。");
            enabled = false;
            return;
        }

        EnsureColliderSetup();

        if (takeOver)
        {
            // 停用原本的轉場，由這支接管。
            // 停用的 MonoBehaviour 不會收到 OnTriggerEnter，所以不會兩邊同時觸發。
            _zone.enabled = false;
        }
    }

    private void Start()
    {
        EnsureColliderSetup();
    }

    private void EnsureColliderSetup()
    {
        Collider col = GetComponent<Collider>();
        if (col != null)
        {
            col.isTrigger = true;
            if (col is BoxCollider box)
            {
                float lossyZ = transform.lossyScale.z != 0f ? Mathf.Abs(transform.lossyScale.z) : 1f;
                Vector3 size = box.size;
                size.z = Mathf.Max(size.z, 30f / lossyZ);
                box.size = size;

                Vector3 center = box.center;
                center.z = 0f;
                box.center = center;
            }
        }

        Collider2D col2d = GetComponent<Collider2D>();
        if (col2d != null)
        {
            col2d.isTrigger = true;
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        TryRun(other != null ? other.gameObject : null);
    }

    private void OnTriggerStay(Collider other)
    {
        TryRun(other != null ? other.gameObject : null);
    }

    private void OnCollisionEnter(Collision collision)
    {
        TryRun(collision != null ? collision.gameObject : null);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryRun(other != null ? other.gameObject : null);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        TryRun(other != null ? other.gameObject : null);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        TryRun(collision != null ? collision.gameObject : null);
    }

    private void TryRun(GameObject hitObj)
    {
        if (!takeOver || _fired || _zone == null) return;
        if (PlayerRespawnSystem.IsAnyRespawning) return;
        if (!IsPlayer(hitObj)) return;
        if (!_zone.FeetReady(hitObj)) return;   // ★1109g 腳還沒踩進水就先不觸發，下個物理步再試

        _fired = true;
        StartCoroutine(Run(hitObj));
    }

    private static bool IsPlayer(GameObject hitObj)
    {
        if (hitObj == null) return false;
        if (hitObj.CompareTag("Player")) return true;
        if (hitObj.name == "Player") return true;
        if (hitObj.transform.root != null && hitObj.transform.root.name.Contains("Player")) return true;
        return hitObj.GetComponentInParent<PlayerMovement>() != null ||
               hitObj.GetComponentInChildren<PlayerMovement>() != null;
    }

    private IEnumerator Run(GameObject hitObj)
    {
        GameObject playerObj = hitObj;
        PlayerMovement pm = hitObj != null ? hitObj.GetComponentInParent<PlayerMovement>() : null;
        if (pm == null && hitObj != null) pm = hitObj.GetComponentInChildren<PlayerMovement>();
        if (pm != null) playerObj = pm.gameObject;

        Rigidbody rb = playerObj != null ? playerObj.GetComponent<Rigidbody>() : null;

        // 1　鎖玩家輸入與物理
        if (pm != null) pm.isCutsceneFrozen = true;
        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        // 2　轉場音效（原本 SceneTransitionZone 上填的那個）
        if (_zone.transitionSFX != null && playerObj != null)
        {
            AudioSource.PlayClipAtPoint(_zone.transitionSFX, playerObj.transform.position, AudioManager.ScaleSfx(_zone.sfxVolume));
        }

        // 3　沉水模式：先讓她沉下去，再播卡
        if (_zone.transitionMode == SceneTransitionZone.TransitionMode.SinkWater && playerObj != null)
        {
            if (rb != null) rb.useGravity = false;
            // ★1106 電影式下沉改成「跟文字卡同時開始」（下面第 4 步一起啟動），這裡只有舊式下沉才先沉
            if (!_zone.cinematicSink) yield return Sink(playerObj.transform, _zone.sinkSpeed, _zone.targetSinkDepth);
        }

        // 4　淡黑 → 播文字卡 → 維持全黑
        //    ★播卡期間整個世界暫停（卡片全走 unscaled time）：09-04 log 她在綠洲讀 M3 讀到一半被鳥啄死、
        //      黑屏重生疊在半透明的卡上（老師看到的「破圖／被鳥群攻擊的畫面」）。暫停後鳥、風、風暴全停。
        float prevTimeScale = Time.timeScale;
        if (prevTimeScale <= 0f) prevTimeScale = 1f;
        // ★1106 綠洲電影式下沉：跟文字卡同時開始。文字卡本來就是疊在畫面上演（字在她後面），
        //   水波、下沉、變色、深藍就在字的後面一起發生，最後直接用深藍接漫畫，不再多一段獨立的下沉＋淡黑。
        OasisSinkFX cardFx = null;
        Coroutine freezeRamp = null;
        if (_zone.transitionMode == SceneTransitionZone.TransitionMode.SinkWater && _zone.cinematicSink && playerObj != null)
        {
            float est = StoryCardPlayer.Instance.EstimateSeconds(cardId);
            cardFx = OasisSinkFX.BeginCardSink(playerObj.transform, _zone.nextSceneName, est, _zone.cinematicDepth);
            freezeRamp = StartCoroutine(RampTimeDown(0.35f));   // 世界在入水那一下輕輕慢下來、停住（鳥與風暴一起凍結）
        }
        else if (UseDescend() && playerObj != null)
        {
            // ★1211 沉入黑暗：原本世界瞬間凍結、她定格在畫面正中間、字直接疊在她身上，看起來很怪。
            //   改成鏡頭停在原地、她慢慢沉出畫面，字在她快消失時才浮現；世界不凍結（泡泡、光、水草照樣在動）。
            //   這段期間關掉窒息死亡（不然有機會在出字時被判定窒息而重生）。
            if (UnderwaterSuffocationEffect.Instance != null) UnderwaterSuffocationEffect.Instance.enableSuffocationDeath = false;
            if (rb != null)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.isKinematic = true;   // 水下浮力物理會跳過運動學剛體，位置由下面的下沉協程控制
            }
            HoldCameraInPlace();
            StartCoroutine(DescendRoutine(playerObj.transform));
            yield return new WaitForSecondsRealtime(Mathf.Max(0f, descendSeconds) * cardStartAt);
        }
        else
        {
            Time.timeScale = 0f;
        }
        try
        {
            yield return StoryCardPlayer.Instance.Play(cardId, true, false);
        }
        finally
        {
            if (freezeRamp != null) StopCoroutine(freezeRamp);
            Time.timeScale = prevTimeScale;   // 一定要在載入下一個場景前恢復，繪本翻頁用的是 deltaTime
        }
        if (cardFx != null) cardFx.FinishCard();

        string targetScene = _zone.nextSceneName != null ? _zone.nextSceneName.Trim() : "";
        if (string.IsNullOrEmpty(targetScene))
        {
            Debug.LogError("[StoryCardZoneHook] SceneTransitionZone 的 nextSceneName 是空的，無法載入。");
            StoryCardPlayer.Instance.ReleaseCurtain();
            OasisSinkFX.CancelAll();
            if (rb != null) rb.isKinematic = false;
            if (pm != null) pm.isCutsceneFrozen = false;
            yield break;
        }

        // 停掉本關 BGM (若同物件的 SceneTransitionZone 啟用了 stopBgmOnTransition)
        // ★ 必須用立即硬關，不能用 StopBGM() 的淡出：
        //   淡出是協程且走 Time.deltaTime，而這支 Hook 本身就會播文字卡
        //   (StoryCardPlayer 播卡時會把 timeScale 設為 0)，新場景開場也可能有演出把時間停住。
        //   一旦時間停住，淡出就卡在半路——音量沒歸零、音軌也沒 Stop，
        //   上一關的音樂就一路播進下一關關不掉。此時畫面已全黑，硬關聽感無差別。
        if (_zone != null && _zone.stopBgmOnTransition && AudioManager.Instance != null)
        {
            AudioClip before = AudioManager.Instance.GetCurrentClip();
            AudioManager.Instance.StopAllBgmSourcesImmediate();
            Debug.Log($"[StoryCardZoneHook] 已立即停止本關 BGM (原本播放：{(before != null ? before.name : "無")})。");
        }

        // 5　卡片之後的轉場漫畫：M3（荒原→水下）自動接「掉落」段——池畔伸手、水面合上、一路下沉
        int comicFrom = comicStartPage;
        int comicTo = comicEndPage;
        if (comicFrom < 0 && cardId == "M3")
        {
            comicFrom = 41;   // 042_掉-1（頁碼 0 起算＝41）
            comicTo = 47;     // 048_掉-7
        }
        else if (comicFrom < 0 && cardId == "M4")
        {
            // ★1023 水下→玻璃館：穿水幕之後接「游」三頁——手碰水幕、穿過去、走進星空（M 10/23）
            comicFrom = 56;   // 057_游-1
            comicTo = 58;     // 059_游-3
        }
        if (comicFrom >= 0 && comicTo >= comicFrom)
        {
            Debug.Log("[StoryCardZoneHook] 文字卡 " + cardId + " 播完，接轉場漫畫 頁 " + (comicFrom + 1) + "~" + (comicTo + 1) + " ➔ " + targetScene);
            BookTransitionManager.OpenComicTransition(comicFrom, comicTo, targetScene, _zone.targetSpawnPointName);
            yield break;
        }

        // 6　沒有轉場漫畫：跨場景出生點（沿用原本填的值）→ 直接載入場景
        //    載完之後 StoryCardPlayer 會自己把黑幕淡掉，這裡不用管
        if (!string.IsNullOrEmpty(_zone.targetSpawnPointName))
        {
            PlayerRespawnSystem.QueueNextSceneSpawn(_zone.targetSpawnPointName);
        }

        Debug.Log("[StoryCardZoneHook] 文字卡 " + cardId + " 播完，載入場景 " + targetScene);
        SceneLoader.Load(targetScene);
    }

    private bool UseDescend()
    {
        if (_zone != null && _zone.transitionMode == SceneTransitionZone.TransitionMode.SinkWater) return false;
        if (exitStyle == ExitStyle.Descend) return true;
        if (exitStyle == ExitStyle.Freeze) return false;
        string sceneName = SceneManager.GetActiveScene().name;
        return sceneName != null && sceneName.ToLowerInvariant().Contains("underwater");
    }

    /// <summary>★1211 鏡頭停在原地：每台虛擬鏡頭改跟一個釘在目前位置的點（不再跟著她往下）</summary>
    private void HoldCameraInPlace()
    {
        foreach (CinemachineCamera vcam in FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None))
        {
            if (vcam == null || !vcam.isActiveAndEnabled) continue;
            Transform follow = vcam.Follow != null ? vcam.Follow : vcam.Target.TrackingTarget;
            if (follow == null) continue;
            GameObject anchor = new GameObject("★1211_出口鏡頭定點");
            anchor.transform.position = follow.position;
            vcam.Follow = anchor.transform;
            var t = vcam.Target;
            t.TrackingTarget = anchor.transform;
            vcam.Target = t;
        }
    }

    /// <summary>★1211 她慢慢沉下去：先慢後快（像失去浮力），左右輕輕飄。用 unscaled 時間，不受世界暫停影響</summary>
    private IEnumerator DescendRoutine(Transform t)
    {
        if (t == null) yield break;
        Vector3 start = t.position;
        float dur = Mathf.Max(0.3f, descendSeconds);
        float extra = 0f;   // 沉完之後照樣慢慢往下，免得字播到一半她又停在畫面邊緣
        float e = 0f;
        float seed = Random.Range(0f, 10f);
        while (t != null)
        {
            e += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(e / dur);
            float down = descendDistance * k * k;               // 先慢後快
            if (e > dur) extra += descendDistance * 2f / dur * Time.unscaledDeltaTime;   // 結束時的速度繼續沉
            float sway = descendSway * Mathf.Sin(e * 1.3f + seed) * Mathf.Min(1f, k * 3f);
            t.position = new Vector3(start.x + sway, start.y - down - extra, start.z);
            yield return null;
        }
    }

    private IEnumerator RampTimeDown(float seconds)
    {
        float from = Time.timeScale;
        float t = 0f;
        while (t < seconds)
        {
            t += Time.unscaledDeltaTime;
            // ★入水停格（hit-stop）：接觸水面的瞬間（0.03 秒）幾乎凍住，停約 0.12 秒讓那一下有重量，再順順地收到完全靜止
            float ts;
            if (t < 0.03f) ts = Mathf.Lerp(from, 0.05f, t / 0.03f);
            else if (t < 0.15f) ts = 0.05f;
            else ts = Mathf.Lerp(0.05f, 0f, Mathf.SmoothStep(0f, 1f, (t - 0.15f) / Mathf.Max(0.05f, seconds - 0.15f)));
            Time.timeScale = ts;
            yield return null;
        }
        Time.timeScale = 0f;
    }

    private IEnumerator Sink(Transform t, float speed, float depth)
    {
        if (t == null) yield break;
        float sunk = 0f;
        float s = speed > 0f ? speed : 1.2f;
        while (sunk < depth)
        {
            float step = s * Time.deltaTime;
            sunk += step;
            t.position = new Vector3(t.position.x, t.position.y - step, t.position.z);
            yield return null;
        }
    }
}
