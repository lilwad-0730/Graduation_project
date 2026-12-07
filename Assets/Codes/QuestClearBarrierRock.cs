using System.Collections;
using UnityEngine;
using Unity.Cinemachine;

/// <summary>
/// 通關封鎖巨石組件 (Quest Clear Barrier Rock)
/// 1. 【收集判定】：在 Inspector 拖入所需收集的通關物件 (如日誌 Note Paper)。全部收集完畢時自動觸發通關解鎖。
/// 2. 【鏡頭特寫】：平滑將攝影機移至巨石特寫，凍結玩家操作，確保玩家清楚看見通道開啟。
/// 3. 【消散演出】：巨石微震、播放瓦解音效、粒子微光爆發、縮小塌陷並【100% 徹底消除所有碰撞體】。
/// 4. 【鏡頭回歸】：特寫結束後鏡頭平滑切回主角，解除玩家控制，通關傳送門正式開啟！
/// </summary>
public class QuestClearBarrierRock : MonoBehaviour
{
    [Header("📖 日誌通關條件（企劃定案：收齊日誌 → 巨石碎開）")]
    [Tooltip("開啟後，撿到指定張數的日誌卡（StoryCardNoteHook D1~Dn）巨石就消散；下面的 requiredItems 清單只在關閉時作為備用條件")]
    public bool clearByDiaryCount = true;

    [Tooltip("需要收齊幾張日誌卡。\n★這是「全場景撿了幾張」的總數，不管撿的是哪幾張。\n數字跟場景實際張數對不上很容易出包，建議改用下面的 requiredItems 清單（把 clearByDiaryCount 關掉）")]
    public int requiredDiaryCount = 3;

    [Header("📋 備用：通關所需收集品清單（clearByDiaryCount 關閉時才看這個）")]
    [Tooltip("請將場景中所有需收集的物件 (如 Note Paper、日記等) 拖入此清單")]
    public GameObject[] requiredItems;

    [Header("★1016 撿到 requiredDiaryCount 張日誌也開（跟清單二擇一，先達成的算）")]
    [Tooltip("水下場景目前是 clearByDiaryCount 關著、requiredItems 要收齊 6 樣（其中一張在左邊石牆外的窄縫、一張沒有卡），實玩要一個半小時。\n" +
             "打開＝requiredItems 收齊，或撿到 requiredDiaryCount 張日誌卡（D1~D3，任意三張紙），哪個先達成都開巨石（企劃定案「收齊日誌 → 巨石碎開」）。\n" +
             "關掉＝原本（只看 clearByDiaryCount 的設定）")]
    public bool alsoClearByDiaryCount = true;

    [Header("★1208 最後一張日誌一定要撿到才開")]
    [Tooltip("打開＝光是撿滿張數還不夠，巨石旁最後那張紙也要真的撿到。\n" +
"原本任意 3 張就算數：上層撿滿後游到巨石 28 公尺內就開了，最後那張紙（離巨石約 23 公尺）和光球都還沒碰到。")]
    public bool requireFinalDiary = true;
    [Tooltip("最後那張紙（可留空：自動挑 requiredItems 裡離這顆巨石最近的）")]
    public GameObject finalDiary;

    private CollectibleNote _finalNote;
    private bool _hasFinalNote;

    [Header("🎬 鏡頭特寫演出設定")]
    [Tooltip("鏡頭由主角移向巨石的平滑過渡時間 (秒)")]
    public float cameraPanToRockDuration = 1.0f;

    [Tooltip("鏡頭抵達巨石後的特寫停留觀察時間 (秒)")]
    public float cameraHoldDuration = 0.5f;

    [Tooltip("巨石消失後，鏡頭由巨石平滑回歸主角的時間 (秒)")]
    public float cameraPanBackDuration = 1.0f;

    [Tooltip("特寫演出期間是否暫時凍結主角操作 (防止過場時被攻擊或亂跑掉落)")]
    public bool freezePlayerDuringCutscene = true;

    [Header("💥 巨石消散演出設定")]
    [Tooltip("巨石開始消散前的震動時間 (秒)")]
    public float rockShakeDuration = 0.4f;

    [Tooltip("巨石縮小塌陷/漸漸消散的時間 (秒)")]
    public float rockDisappearDuration = 0.8f;

    [Tooltip("巨石消散時播放的音效 (例如 水下_日誌破障.wav 或 瓦解音效)")]
    public AudioClip disappearSFX;
    [Range(0f, 1f)] public float sfxVolume = 1.0f;

    [Tooltip("巨石消散時觸發的碎石/氣泡粒子特效 (選填)")]
    public ParticleSystem disappearParticles;

    private bool _hasTriggered = false;
    private Vector3 _initialLocalScale;
    private Vector3 _initialPosition;

    [Header("👀 演出時機（避免在玩家看不到的地方偷偷消失）")]
    [Tooltip("開啟後，條件達成還要等玩家靠近到下面的距離才播消散演出。\n" +
             "關閉則回到舊行為：條件一達成立刻演，不管玩家在不在附近")]
    public bool requireNearbyToPlay = true;

    [Tooltip("玩家距離這顆巨石多近才播演出 (世界單位)")]
    public float playNearbyDistance = 28f;

    // 演出期間暫時旁路鏡頭邊界系統的狀態
    private bool _cameraBypassHeld = false;
    private bool _prevSimpleBypass = false;
    private bool _prevConfinerBypass = false;

    private void Awake()
    {
        _initialLocalScale = transform.localScale;
        _initialPosition = transform.position;
    }

    /// <summary>
    /// 開場檢查設定會不會讓玩家永遠過不了關。
    /// ★0910 加這個的原因：曾經把條件改成「場景裡所有 CollectibleNote 都要撿」，
    ///   但水下有 14 張日誌、其中好幾張是玩家拿不到的裝飾／測試物件，
    ///   結果巨石永遠不開，整關直接卡死不能通關。
    ///   這種錯不會噴任何錯誤訊息，只會讓人以為「這顆石頭壞了」，所以一定要開場就吼出來。
    /// </summary>
    private void Start()
    {
        FindFinalNote();
        if (!clearByDiaryCount)
        {
            if (requiredItems == null || requiredItems.Length == 0)
            {
                Debug.LogError($"[{name}] 設定有問題：clearByDiaryCount 關著，但 requiredItems 清單是空的 → " +
                               "這顆巨石永遠不會消失，玩家過不了關！請把要收集的日誌拖進 requiredItems。");
            }
            else
            {
                int nulls = 0;
                foreach (var it in requiredItems) if (it == null) nulls++;
                if (nulls > 0)
                {
                    Debug.LogWarning($"[{name}] requiredItems 有 {nulls}/{requiredItems.Length} 個是空的（物件被刪掉或沒拖好），" +
                                     "空的會被當成已收集。確認一下清單是不是漏拖了。");
                }
                Debug.Log($"[{name}] 通關條件：requiredItems 清單裡的 {requiredItems.Length} 個物件全部收集完，巨石才會消散。");
            }
        }
        else
        {
            Debug.LogWarning($"[{name}] 目前用「日誌總張數」判定（收滿 {requiredDiaryCount} 張就開），" +
                             "這個數字跟場景實際張數對不上就會太早開或永遠不開。" +
                             "建議關掉 clearByDiaryCount，改用 requiredItems 清單指定要收哪幾個——那個不會算錯。");
        }
    }

    // ★1208 找出最後那張紙「看得到的那一份」。要記紙本身，不能看外層物件有沒有消失：
    //   最後那張的外層叫 test（名字不是 _Parent 結尾），撿完只有裡面的紙被刪掉、外層一直都在。
    private void FindFinalNote()
    {
        GameObject target = finalDiary;
        if (target == null && requiredItems != null)
        {
            float best = float.MaxValue;
            foreach (GameObject item in requiredItems)
            {
                if (item == null) continue;
                float d = (item.transform.position - transform.position).sqrMagnitude;
                if (d < best) { best = d; target = item; }
            }
        }
        if (target == null) return;
        foreach (CollectibleNote note in target.GetComponentsInChildren<CollectibleNote>(true))
        {
            SpriteRenderer sr = note.GetComponent<SpriteRenderer>();
            if (sr != null && sr.sprite != null) { _finalNote = note; _hasFinalNote = true; break; }
        }
        if (_hasFinalNote) Debug.Log($"[{name}] ★1208 最後一張日誌＝{target.name}（{_finalNote.transform.position.x:F1}, {_finalNote.transform.position.y:F1}），撿到它巨石才會開");
    }

    /// <summary>找不到指定的紙時回 true（不擋，免得整關卡死）。紙已經被刪掉＝撿過了。</summary>
    private bool FinalNoteCollected()
    {
        if (!requireFinalDiary || !_hasFinalNote) return true;
        return _finalNote == null || _finalNote.IsCollected;
    }

    // ── 演出期間定住玩家 (作法與 GuidanceLight.BeginPlayerHold 一致) ──
    private bool _holdingPlayer;
    private bool _breathHeld;

    /// <summary>
    /// 演出期間定住玩家。
    /// ★ 只設 isCutsceneFrozen 是不夠的：那只擋住鍵盤輸入，
    ///   PlayerMovement 的水下浮力 FixedUpdate 進入條件只有
    ///   「isUnderwater && rb != null && !rb.isKinematic」，完全不看演出狀態，
    ///   所以玩家會在鏡頭飛去看巨石的這幾秒內於畫面外持續下沉，
    ///   而這顆巨石在 Y≈-117，該深度自然沉降約 13 單位/秒，
    ///   演出全長約 3.7 秒等於沉掉近 50 單位，底下就是 DeathZone。
    ///   窒息計時同時也還在跑，殘氧不多時會直接在演出中溺斃。
    /// </summary>
    /// ★0909：剛體約束的存檔／還原改由 PlayerCutsceneHold 統一管。
    ///   原本這裡跟 GuidanceLight 各存各的，收完最後一張日誌時
    ///   光絮演出跟這段巨石演出會前後腳發生，後放手的那個會把「FreezeAll」
    ///   當成正常狀態還原回去，玩家從此定住不能動。
    private void HoldPlayer(PlayerMovement pm)
    {
        if (pm == null || _holdingPlayer) return;
        _holdingPlayer = true;
        PlayerCutsceneHold.Acquire(pm, freezeAnimator: false);

        if (UnderwaterSuffocationEffect.Instance != null && !_breathHeld)
        {
            UnderwaterSuffocationEffect.Instance.SetHold(true);
            _breathHeld = true;
        }
    }

    /// <summary>還原玩家。演出結束或中途被停用都會走到這裡。</summary>
    private void ReleasePlayer()
    {
        if (_breathHeld && UnderwaterSuffocationEffect.Instance != null)
        {
            UnderwaterSuffocationEffect.Instance.SetHold(false);
        }
        _breathHeld = false;

        if (_holdingPlayer)
        {
            _holdingPlayer = false;
            PlayerCutsceneHold.Release();
        }
    }

    private Transform _cachedPlayer;

    /// <summary>玩家是否已經靠近到看得見這顆巨石的距離</summary>
    private bool IsPlayerNearby()
    {
        if (_cachedPlayer == null)
        {
            PlayerMovement pm = Object.FindFirstObjectByType<PlayerMovement>();
            if (pm != null) _cachedPlayer = pm.transform;
            else
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) _cachedPlayer = p.transform;
            }
        }

        if (_cachedPlayer == null) return true;   // 找不到玩家就別擋著，照舊演出

        return Vector3.Distance(_cachedPlayer.position, transform.position) <= playNearbyDistance;
    }

    /// <summary>還原鏡頭邊界系統。演出正常結束或中途被停用都會走到這裡，避免邊界永久停在旁路狀態。</summary>
    private void RestoreCameraBypass()
    {
        if (!_cameraBypassHeld) return;
        _cameraBypassHeld = false;
        SimpleCameraBounds.isBypassed = _prevSimpleBypass;
        CinemachineCameraConfiner3D.isBypassed = _prevConfinerBypass;
    }

    private void OnDisable()
    {
        // 演出最後會 SetActive(false)，那時已經還原過了，這裡只處理被中斷的情況
        RestoreCameraBypass();
        ReleasePlayer();   // 絕不能讓玩家永遠停在 FreezeAll / 窒息暫停狀態
    }

    private void Update()
    {
        if (_hasTriggered) return;


        bool byDiary = (clearByDiaryCount || alsoClearByDiaryCount) && StoryCardNoteHook.PickedCount >= Mathf.Max(1, requiredDiaryCount)
                       && FinalNoteCollected();
        bool byItems = !clearByDiaryCount && CheckAllItemsCollected();
        if (byDiary || byItems)
        {
            // ★ 條件達成不代表現在該演。日誌散落全關卡，玩家很可能是在離這顆巨石很遠的地方
            //   撿到最後一張，這時演出會「特寫」一顆在畫面外的石頭，玩家什麼都看不到，
            //   石頭卻已經默默消失了——看起來就像這顆巨石根本沒有機制。
            //   改成等玩家真的靠近、看得到它的時候才演。
            if (requireNearbyToPlay && !IsPlayerNearby()) return;

            _hasTriggered = true;
            if (byDiary)
                Debug.Log($"🎉【通關條件達成】日誌已收齊 {StoryCardNoteHook.PickedCount}/{requiredDiaryCount} 張！啟動封鎖巨石 '{name}' 消散特寫演出！");
            else
                Debug.Log($"🎉【通關條件達成】所有收集品已收集完畢！啟動封鎖巨石 '{name}' 消散特寫演出！");
            StartCoroutine(ClearCutsceneRoutine());
        }
    }

    /// <summary>
    /// 檢查清單中的所有通關物件是否皆已被收集 (被銷毀、停用或吸收)
    /// </summary>
    private bool CheckAllItemsCollected()
    {
        if (requiredItems == null || requiredItems.Length == 0) return false;

        foreach (var item in requiredItems)
        {
            if (item != null && item.activeInHierarchy)
            {
                // 若物件依然存在且處於 Active 狀態，代表尚未收集完畢
                return false;
            }
        }

        return true;
    }

    private IEnumerator ClearCutsceneRoutine()
    {
        // ★ 0. 先等文字卡播完再開始演出。
        //   收齊最後一張日誌的「同一瞬間」，StoryCardNoteHook 會播該張日誌的文字卡，
        //   而 StoryCardPlayer.PlayFrozen 會把 Time.timeScale 設為 0。
        //   本演出全程使用 Time.deltaTime 與 WaitForSeconds，timeScale = 0 時會整個停住，
        //   等於鏡頭已經被本演出接管、卻卡在原地不動，玩家在卡片後面什麼都看不到，
        //   看起來就像「這顆巨石根本沒有機制」。改成等卡片播完再開始，兩段演出依序播放。
        if (StoryCardPlayer.Instance != null)
        {
            // ★1126 最後兩張日誌靠太近、還有一張卡沒翻 → 先在這裡補出，三張一定都看得到
            while (StoryCardPlayer.Instance.IsPlaying) yield return null;
            if (StoryCardNoteHook.FlushPending()) yield return null;
            while (StoryCardPlayer.Instance.IsPlaying)
            {
                yield return null;
            }
            // 卡片收尾 (解凍、timeScale 還原) 需要一點時間，讓它先落定再接手鏡頭
            yield return new WaitForSecondsRealtime(0.15f);
        }

        // ★ 演出期間旁路鏡頭邊界系統。
        //   水下場景的 SimpleCameraBounds 開著 autoFitSceneHeightAndLockY (橫向捲軸鎖定)，
        //   會在 LateUpdate 每幀把相機 Y 鎖回區域中心、X 夾在邊界內，
        //   本演出移動 Cinemachine 目標的效果會被它整個蓋掉，鏡頭實際上飛不到巨石身上。
        //   這兩個 isBypassed 是那兩支腳本本來就為過場演出開放的公開開關，
        //   只是暫時借用，不更動它們的任何邏輯。
        _prevSimpleBypass = SimpleCameraBounds.isBypassed;
        _prevConfinerBypass = CinemachineCameraConfiner3D.isBypassed;
        _cameraBypassHeld = true;
        SimpleCameraBounds.isBypassed = true;
        CinemachineCameraConfiner3D.isBypassed = true;

        // 1. 尋找主角
        PlayerMovement pm = Object.FindFirstObjectByType<PlayerMovement>();
        Transform playerTrans = pm != null ? pm.transform : GameObject.FindGameObjectWithTag("Player")?.transform;

        if (freezePlayerDuringCutscene && pm != null)
        {
            HoldPlayer(pm);
        }

        Vector3 rockTargetPos = transform.position;
        Vector3 playerPos = playerTrans != null ? playerTrans.position : rockTargetPos;

        // 2. 建立鏡頭平滑過渡 Dummy Target
        GameObject dummyCameraTarget = new GameObject("[Cutscene_CameraFocusTarget]");
        dummyCameraTarget.transform.position = playerPos;

        // 尋找主相機與 Cinemachine
        SetCinemachineTarget(dummyCameraTarget.transform);

        // 3. 鏡頭平滑從主角移向巨石
        float timer = 0f;
        while (timer < cameraPanToRockDuration)
        {
            timer += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, timer / cameraPanToRockDuration);
            dummyCameraTarget.transform.position = Vector3.Lerp(playerPos, rockTargetPos, t);
            yield return null;
        }
        dummyCameraTarget.transform.position = rockTargetPos;

        // 4. 特寫停留片刻
        if (cameraHoldDuration > 0f)
        {
            yield return new WaitForSeconds(cameraHoldDuration);
        }

        // 5. 巨石震動與消散演出
        PadRumble.Play(PadRumble.Settings.barrierRockClear);   // ★1207 手把震動：擋路巨石開始震動消散的悶響（_hasTriggered 擋住，演出只走一遍）
        if (disappearSFX != null)
        {
            AudioSource.PlayClipAtPoint(disappearSFX, transform.position, AudioManager.ScaleSfx(sfxVolume));
        }

        if (disappearParticles != null)
        {
            disappearParticles.Play();
        }

        // 巨石微震
        timer = 0f;
        while (timer < rockShakeDuration)
        {
            timer += Time.deltaTime;
            Vector3 shakeOffset = Random.insideUnitSphere * 0.15f;
            transform.position = _initialPosition + shakeOffset;
            yield return null;
        }
        transform.position = _initialPosition;

        // 立即全面關閉本巨石身上所有碰撞體 (包括 MeshCollider 與 BoxCollider)
        Collider[] allCols = GetComponentsInChildren<Collider>(true);
        foreach (var col in allCols)
        {
            if (col != null) col.enabled = false;
        }

        // 巨石縮小塌陷並漸漸消失
        timer = 0f;
        while (timer < rockDisappearDuration)
        {
            timer += Time.deltaTime;
            float t = Mathf.Clamp01(timer / rockDisappearDuration);
            // 指數塌陷 Ease-In
            float scaleT = Mathf.Clamp01(1f - Mathf.Pow(t, 2.5f));
            transform.localScale = _initialLocalScale * scaleT;
            yield return null;
        }

        transform.localScale = Vector3.zero;

        MeshRenderer mr = GetComponent<MeshRenderer>();
        if (mr != null) mr.enabled = false;

        // 6. 鏡頭平滑從巨石拉回主角
        if (playerTrans != null)
        {
            playerPos = playerTrans.position;
            timer = 0f;
            while (timer < cameraPanBackDuration)
            {
                timer += Time.deltaTime;
                float t = Mathf.SmoothStep(0f, 1f, timer / cameraPanBackDuration);
                dummyCameraTarget.transform.position = Vector3.Lerp(rockTargetPos, playerPos, t);
                yield return null;
            }
        }

        // 7. 還原鏡頭追蹤目標給主角，並銷毀 Dummy Target
        SetCinemachineTarget(playerTrans);
        Destroy(dummyCameraTarget);

        // 還原鏡頭邊界系統 (借用結束)
        RestoreCameraBypass();

        // 8. 解除主角操作鎖定 (還原剛體約束、重力與窒息計時)
        ReleasePlayer();

        // 徹底將此封鎖巨石停用，保證通道 100% 暢通無阻
        gameObject.SetActive(false);

        Debug.Log($"✨【通關解鎖完成】封鎖巨石已完全消除，鏡頭已回歸主角，通道暢通！");
    }

    private void SetCinemachineTarget(Transform target)
    {
        if (target == null) return;

        // 支援 Unity 6 新版 CinemachineCamera (3.x)
        var vcams = Object.FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None);
        foreach (var vcam in vcams)
        {
            if (vcam != null)
            {
                var t = vcam.Target;
                t.TrackingTarget = target;
                vcam.Target = t;
                vcam.Follow = target;
            }
        }

        // 支援舊版 CinemachineVirtualCamera
        var vcamsLegacy = Object.FindObjectsByType<CinemachineVirtualCamera>(FindObjectsSortMode.None);
        foreach (var vcam in vcamsLegacy)
        {
            if (vcam != null)
            {
                vcam.Follow = target;
                vcam.LookAt = target;
            }
        }
    }

    private void OnDrawGizmos()
    {
        // ★ 緊密貼合巨石 3D 模型線框繪製，絕無多餘方塊外框誤導視野
        Gizmos.color = new Color(0.85f, 0.25f, 1f, 0.85f);
        MeshFilter mf = GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null)
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireMesh(mf.sharedMesh);
            Gizmos.matrix = Matrix4x4.identity;
        }
        else
        {
            Gizmos.DrawWireSphere(transform.position, 1.0f);
        }

        #if UNITY_EDITOR
        UnityEditor.Handles.Label(transform.position + Vector3.up * 1.5f, $"🪨 通關封鎖巨石 (剩餘收集品: {(requiredItems != null ? requiredItems.Length : 0)})");
        #endif
    }
}
