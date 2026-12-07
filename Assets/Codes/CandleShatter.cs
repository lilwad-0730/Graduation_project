using System.Collections;
using UnityEngine;

/// <summary>
/// ★1207 燭台打到書頭怪（燭火攻擊生效）之後碎掉，碎法照玻璃平台：
///   Destructible 把圖片切成上百片細小玻璃切片噴開＋GlassShatterFX 的冰藍閃光、主碎片、細碎屑。
///
/// 為什麼不直接把這兩個元件掛在燭台上：GlassShatterFX 被玩家碰到就會自己碎（燭台本身有觸發碰撞框，重生後她走過去就會碎掉），
/// 兩個元件的重置也會把燭台所有圖、碰撞框打開，跟燭火自己的重置規則（存檔點前面的燭台保持已完成）打架。
/// 所以做法是：在燭台原地放一個一模一樣的「替身」（只有圖，沒有碰撞框），燭台本體立刻藏起來，替身抖一下後照玻璃平台的流程碎掉，幾秒後自己刪掉。
/// 燭台本體的顯示／重置照舊由 CandleCollectible 管。
/// </summary>
public static class CandleShatter
{
    /// <summary>在燭台原地生成替身並碎掉。回傳替身（重置時可以先刪掉）；燭台沒有圖就回傳 null。</summary>
    public static GameObject Play(Component candle, float shakeSeconds)
    {
        if (candle == null) return null;
        SpriteRenderer src = candle.GetComponent<SpriteRenderer>();
        if (src == null || src.sprite == null) return null;

        GameObject go = new GameObject(candle.name + "_Shatter");
        go.transform.SetPositionAndRotation(src.transform.position, src.transform.rotation);
        go.transform.localScale = src.transform.lossyScale;

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = src.sprite;            // 燭台有動畫：用這一幀的圖
        sr.flipX = src.flipX;
        sr.flipY = src.flipY;
        sr.color = src.color;
        sr.sharedMaterial = src.sharedMaterial;
        sr.sortingLayerID = src.sortingLayerID;
        sr.sortingOrder = src.sortingOrder;

        // 碎裂切片：設定（含碎裂音效）照場景裡玻璃平台那一顆 Destructible
        Destructible dest = go.AddComponent<Destructible>();
        Destructible refDest = FindGlassPlatformDestructible();
        if (refDest != null) JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(refDest), dest);
        else dest.shatterSFX = null;   // 找不到玻璃平台：不要用 Destructible 在編輯器裡預設的荒原石柱音效
        dest.keepShatteredOnReset = false;
        dest.shatterOnCollision = false;

        // 閃光＋碎片粒子：AddComponent 時 Awake 會照替身的圖大小建好
        GlassShatterFX fx = go.AddComponent<GlassShatterFX>();

        CandleShatterRunner run = go.AddComponent<CandleShatterRunner>();
        run.Begin(fx, Mathf.Max(0f, shakeSeconds));
        return go;
    }

    private static Destructible FindGlassPlatformDestructible()
    {
        GlassShatterFX[] all = Object.FindObjectsByType<GlassShatterFX>(FindObjectsInactive.Include);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null || all[i].GetComponent<CandleShatterRunner>() != null) continue;
            Destructible d = all[i].GetComponent<Destructible>();
            if (d != null) return d;
        }
        return null;
    }
}

/// <summary>★1207 燭台碎裂替身：抖一下 → 照玻璃平台碎掉 → 幾秒後刪掉自己。</summary>
public class CandleShatterRunner : MonoBehaviour
{
    private GlassShatterFX _fx;
    private float _shake;

    public void Begin(GlassShatterFX fx, float shakeSeconds)
    {
        _fx = fx;
        _shake = shakeSeconds;
        StartCoroutine(Run());
    }

    private IEnumerator Run()
    {
        Vector3 home = transform.position;
        float t = 0f;
        while (t < _shake)
        {
            t += Time.deltaTime;
            Vector3 o = Random.insideUnitSphere * (_fx != null ? _fx.shakeIntensity * 1.6f : 0.08f);
            o.z = 0f;
            transform.position = home + o;
            yield return null;
        }
        transform.position = home;
        if (_fx != null) _fx.ExecuteShatter();
        // 切片由 Destructible 自己淡出刪掉；粒子最長約 1.3 秒，留 3 秒再刪替身
        Destroy(gameObject, 3f);
    }
}
