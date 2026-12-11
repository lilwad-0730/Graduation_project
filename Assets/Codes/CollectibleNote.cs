using System.Collections;
using UnityEngine;

public class CollectibleNote : MonoBehaviour
{
    [Header("拾取設定")]
    [Tooltip("塌縮消失的時間(秒)")]
    public float shrinkDuration = 0.35f;

    [Tooltip("觸發碰撞箱相對於圖片尺寸的倍率。\n" +
             "1 = 完全等於整張圖片的邊界 (含透明留白)；\n" +
             "若圖片四周留白很多，觸發範圍會比看到的紙大一圈，玩家會覺得「還沒碰到就被撿走」，\n" +
             "此時把這個值調小 (例如 0.6) 讓觸發框貼合實際看得到的紙")]
    [Range(0.1f, 1f)]
    public float colliderSizeMultiplier = 1f;
    [Tooltip("★1024 觸發框世界尺寸下限（公尺）。再小的紙也至少這麼大，不用貼到臉上才撿得到")]
    public float minTriggerWorldSize = 1.2f;
    [Tooltip("★1024 觸發框世界尺寸上限（公尺）。再大或留白再多的紙也不超過這麼大，不會離很遠就撿到")]
    public float maxTriggerWorldSize = 2.4f;

    [Header("★1013 水下提示")]
    [Tooltip("水下場景裡，日誌四周加一圈暖黃奶油色的微光（跟冰冷水底對比，代表安心）")]
    public bool warmGlow = true;

    private bool _isCollected = false;
    public bool IsCollected => _isCollected;

    void Start()
    {
        // ★1125 這張紙這一輪已經撿過了（場景重載、重生後復活的紙）→ 直接拿掉，不再出現、不再算
        if (StoryCardNoteHook.WasPicked(transform.position))
        {
            if (transform.parent != null && transform.parent.name.EndsWith("_Parent")) Destroy(transform.parent.gameObject);
            else Destroy(gameObject);
            return;
        }
        FitColliderToSprite();
        if (warmGlow) UnderwaterHintGlow.AddNoteGlow(gameObject);
    }

    /// <summary>
    /// 精確將觸發碰撞箱對齊圖片的實際視覺邊界
    /// </summary>
    public void FitColliderToSprite()
    {
        BoxCollider box = GetComponent<BoxCollider>();
        SpriteRenderer sr = GetComponent<SpriteRenderer>();
        // 沒有圖片的外層容器（_Parent）不補預設 1x1x1 的觸發盒，免得比紙大一圈、提早觸發
        if (box == null && (sr == null || sr.sprite == null)) return;
        if (box == null)
        {
            box = gameObject.AddComponent<BoxCollider>();
        }

        box.isTrigger = true;

        if (sr != null && sr.sprite != null)
        {
            // 將碰撞箱的中心與 X/Y 大小完全貼合圖片邊界
            Vector3 spriteSize = sr.sprite.bounds.size;
            Vector3 spriteCenter = sr.sprite.bounds.center;

            box.center = spriteCenter;
            // X, Y 與圖片尺寸 100% 相同；Z 軸給予適當厚度(如 20f)，確保能捕捉到主角的 3D 碰撞箱
            float zThicknessInLocal = 20f;
            if (transform.lossyScale.z > 0f)
            {
                zThicknessInLocal = 1.2f / transform.lossyScale.z;
            }

            // ★1024 觸發框統一尺寸：每張紙的圖片留白、縮放都不同，貼著圖片大小會變成有的紙離很遠就撿到、有的要貼很近。
            //   把觸發框的「世界尺寸」夾在 [minTriggerWorldSize, maxTriggerWorldSize] 之間，大紙不會判太大、小紙不會判太小。
            float sx = Mathf.Abs(transform.lossyScale.x) > 0.001f ? Mathf.Abs(transform.lossyScale.x) : 1f;
            float sy = Mathf.Abs(transform.lossyScale.y) > 0.001f ? Mathf.Abs(transform.lossyScale.y) : 1f;
            float worldW = Mathf.Clamp(spriteSize.x * colliderSizeMultiplier * sx, minTriggerWorldSize, maxTriggerWorldSize);
            float worldH = Mathf.Clamp(spriteSize.y * colliderSizeMultiplier * sy, minTriggerWorldSize, maxTriggerWorldSize);
            box.size = new Vector3(worldW / sx, worldH / sy, zThicknessInLocal);
            if (Application.isPlaying && Application.isEditor)
                Debug.Log($"【日誌觸發框】{name}：圖片世界尺寸 {spriteSize.x * sx:F2}×{spriteSize.y * sy:F2} → 觸發框 {worldW:F2}×{worldH:F2}");
        }
    }

    /// <summary>
    /// 在 Scene 視窗畫出實際的觸發範圍，方便直接目視比對「觸發框」與「看得到的紙」差多少。
    /// 若框明顯比紙大一圈，就是圖片四周留白造成的，把 colliderSizeMultiplier 調小即可。
    /// </summary>
    private void OnDrawGizmosSelected()
    {
        BoxCollider box = GetComponent<BoxCollider>();
        if (box == null) return;

        Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.9f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(box.center, box.size);
    }

    void OnTriggerEnter(Collider other) { TryPickBy(other); }
    void OnTriggerStay(Collider other) { TryPickBy(other); }

    private void TryPickBy(Collider other)
    {
        if (_isCollected) return;
        if (PlayerRespawnSystem.IsAnyRespawning) return;   // 重生黑幕中被傳送經過不算

        // 必須是主角的碰撞箱接觸到便條紙邊界才觸發
        if (other.CompareTag("Player") || other.name == "Player" || other.GetComponentInParent<PlayerMovement>() != null)
        {
            if (!ReallyTouching(other)) return;
            CollectItem();
        }
    }

    /// <summary>
    /// ★1125 玩家的身體框很大（約 2×3 公尺），再加上紙的觸發框，離紙還有一個身位就被撿走，看起來像「提早觸發」。
    /// 觸發框只負責「在附近」，真的撿到要玩家身體（縮小一圈）碰到看得見的那張紙（外加一點點寬容）。
    /// </summary>
    private bool ReallyTouching(Collider player)
    {
        SpriteRenderer sr = GetComponent<SpriteRenderer>();
        if (sr == null || sr.sprite == null) return true;
        Bounds paper = sr.bounds;
        paper.Expand(new Vector3(0.35f, 0.35f, 0f));
        Bounds body = player.bounds;
        body.size = new Vector3(body.size.x * 0.6f, body.size.y * 0.7f, body.size.z);
        return paper.min.x <= body.max.x && paper.max.x >= body.min.x
            && paper.min.y <= body.max.y && paper.max.y >= body.min.y;
    }

    public void CollectItem()
    {
        if (_isCollected) return;
        _isCollected = true;
        // ★1208 水下撿紙原本的數值在 Xbox 手把上摸不到，水下加倍；其他關卡照舊
        if (!PadRumble.InDesert) PadRumble.Play(PadRumble.InUnderwater ? PadRumble.Settings.noteCollected.Scaled(2f) : PadRumble.Settings.noteCollected);   // ★1207 手把震動：撿到紙條／日誌（_isCollected 擋住重複）
        // ★1211 彩蛋紙：只打開相簿，不算日誌、不出卡、不緩解窒息、不記存檔點
        if (EasterEggAlbum.IsEggNote(this))
        {
            EasterEggAlbum.Open(FindAnyObjectByType<PlayerMovement>());
            StartCoroutine(ShrinkAndDestroyRoutine());
            return;
        }
        StoryCardNoteHook.OnNotePicked(this);   // ★1125 日誌張數／日誌卡只從這裡算，撿到才算、每張只算一次
        UnderwaterCheckpoint.MarkHere(this, "撿到日誌 " + gameObject.name);
        UnderwaterMemoryPulseDirector.NotifyNoteCollected(transform.position);

        // ★1013 窒息黑圈放大：外層容器沒有觸發盒了，改由紙被撿到時通知
        NoteRelief relief = GetComponentInParent<NoteRelief>();
        if (relief != null) relief.AbsorbFromNote();

        StartCoroutine(ShrinkAndDestroyRoutine());
    }

    private IEnumerator ShrinkAndDestroyRoutine()
    {
        Vector3 initialScale = transform.localScale;
        float elapsed = 0f;

        SpriteRenderer sr = GetComponent<SpriteRenderer>();
        Color initialColor = sr != null ? sr.color : Color.white;

        while (elapsed < shrinkDuration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / shrinkDuration;
            
            // 向中央塌縮 (EaseIn 效果)
            float scaleT = Mathf.Clamp01(1f - (t * t)); 

            transform.localScale = initialScale * scaleT;

            if (sr != null)
            {
                Color c = initialColor;
                c.a = Mathf.Lerp(initialColor.a, 0f, t);
                sr.color = c;
            }

            yield return null;
        }

        // 動畫結束後銷毀父物件(連同定位容器)或本物件
        if (transform.parent != null && transform.parent.name.EndsWith("_Parent"))
        {
            Destroy(transform.parent.gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }
}
