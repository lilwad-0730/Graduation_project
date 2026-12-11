using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// ★1211 玻璃館的隱藏彩蛋：只有「展示模式」開著、人在玻璃館時按 F1 才會出現。
/// 按下去：玻璃館重新載入 → 怪物收起來 → 她站到最右邊 → 玻璃一片片鋪出去 → 盡頭有顆光球，碰到就播隱藏版彩蛋。
///
/// 完全獨立：展示模式沒開時這支什麼都不做；改到的東西全是執行中的場景物件，離開關卡就沒了，不寫進場景檔和存檔。
/// 想整個拿掉，刪掉這個檔就好。
/// </summary>
public class GlassHallSecretRoute : MonoBehaviour
{
    private const string SceneName = "dark glasses";
    private const string LastTileName = "glass floor_0 (21)";   // 玻璃館最右邊那片
    private const int TileCount = 5;
    private const float TileGap = 11.33f;
    private const KeyCode Key = KeyCode.F1;

    private bool _busy;
    private AudioSource _audio;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        GameObject go = new GameObject("★1211_GlassHallSecretRoute");
        DontDestroyOnLoad(go);
        go.AddComponent<GlassHallSecretRoute>();
    }

    private void Update()
    {
        if (_busy || !DemoMode.Unlocked || !Input.GetKeyDown(Key)) return;
        if (SceneManager.GetActiveScene().name != SceneName || EasterEggAlbum.IsPlaying || Time.timeScale <= 0f) return;
        StartCoroutine(Open());
    }

    private IEnumerator Open()
    {
        _busy = true;
        Debug.LogWarning("【隱藏彩蛋】展示模式按了 F1：重新載入玻璃館，鋪路");
        SceneManager.LoadScene(SceneName);
        yield return null;
        yield return null;
        yield return new WaitForSecondsRealtime(0.6f);

        Scene scene = SceneManager.GetActiveScene();
        PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
        GameObject last = GameObject.Find(LastTileName);
        Collider lastCol = last != null ? last.GetComponent<Collider>() : null;
        Collider body = pm != null ? pm.GetComponent<Collider>() : null;
        if (scene.name != SceneName || lastCol == null || body == null)
        {
            Debug.LogWarning("【隱藏彩蛋】找不到主角或最右邊那片玻璃，取消");
            _busy = false;
            yield break;
        }

        // 怪物和牠的觸發區整個收起來（只是這次載入的關卡）
        foreach (ShadowMonsterTriggerZone z in FindObjectsByType<ShadowMonsterTriggerZone>(FindObjectsSortMode.None)) z.gameObject.SetActive(false);
        foreach (ShadowMonsterController m in FindObjectsByType<ShadowMonsterController>(FindObjectsSortMode.None)) m.gameObject.SetActive(false);

        Bounds floor = lastCol.bounds;
        float feet = pm.transform.position.y - body.bounds.min.y;
        Vector3 stand = new Vector3(floor.max.x - 3.5f, floor.max.y + feet + 0.05f, pm.transform.position.z);
        pm.WarpTo(stand);
        PlayerRespawnSystem respawn = FindFirstObjectByType<PlayerRespawnSystem>();
        if (respawn != null) respawn.SetSafeGroundPosition(stand);
        pm.isCutsceneFrozen = true;
        yield return new WaitForSeconds(1.4f);   // 等鏡頭跟過去

        // 後面一道看不見的牆（高到跳不過去），進了隱藏路就走不回玻璃館
        GameObject back = new GameObject("secret back wall");
        back.transform.position = new Vector3(stand.x - 4.5f, floor.max.y + 10f, stand.z);
        back.AddComponent<BoxCollider>().size = new Vector3(0.8f, 20f, 6f);

        List<Coroutine> laying = new List<Coroutine>();
        for (int i = 1; i <= TileCount; i++)
        {
            if (last == null) { _busy = false; yield break; }   // 中途換關了
            GameObject tile = Instantiate(last, last.transform.parent);
            tile.name = "secret glass " + i;
            laying.Add(StartCoroutine(Lay(tile, last.transform.position + Vector3.right * TileGap * i, i)));
            yield return new WaitForSeconds(0.28f);
        }
        foreach (Coroutine c in laying) yield return c;
        if (last == null) { _busy = false; yield break; }

        float end = floor.max.x + TileGap * TileCount;
        // 盡頭一道看不見的牆，走過頭不會掉下去
        GameObject wall = new GameObject("secret end wall");
        wall.transform.position = new Vector3(end + 0.5f, floor.max.y + 5f, stand.z);
        wall.AddComponent<BoxCollider>().size = new Vector3(1f, 12f, 6f);

        GameObject orb = BuildOrb(new Vector3(end - 4.5f, floor.max.y + 1.7f, stand.z));
        if (pm != null) pm.isCutsceneFrozen = false;
        _busy = false;
        StartCoroutine(WaitForTouch(orb, pm));
    }

    private IEnumerator Lay(GameObject tile, Vector3 target, int index)
    {
        Collider col = tile.GetComponent<Collider>();
        if (col != null) col.enabled = false;
        Quaternion rest = tile.transform.rotation;
        Chime(index);
        const float dur = 0.6f;
        for (float t = 0f; t < dur; t += Time.deltaTime)
        {
            if (tile == null) yield break;
            float k = t / dur;
            float back = 1f + 2.2f * Mathf.Pow(k - 1f, 3f) + 1.2f * Mathf.Pow(k - 1f, 2f);   // 衝過頭一點再坐回來
            tile.transform.position = target + new Vector3(0f, -6f * (1f - back), 0f);
            tile.transform.rotation = Quaternion.Euler(0f, 0f, -14f * (1f - k) * (1f - k)) * rest;
            yield return null;
        }
        if (tile == null) yield break;
        tile.transform.position = target;
        tile.transform.rotation = rest;
        if (col != null) col.enabled = true;
        PadRumble.Play(0.2f, 0.3f, 0.12f);
    }

    /// <summary>每鋪一片叮一聲，越後面音越高。</summary>
    private void Chime(int index)
    {
        if (_audio == null)
        {
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.spatialBlend = 0f;
        }
        const int rate = 44100;
        float[] steps = { 523.25f, 587.33f, 659.25f, 783.99f, 880f, 1046.5f };
        float f = steps[Mathf.Clamp(index - 1, 0, steps.Length - 1)] * 2f;
        float[] data = new float[rate];
        for (int i = 0; i < data.Length; i++)
        {
            float t = i / (float)rate;
            data[i] = (Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 6f) + 0.3f * Mathf.Sin(2f * Mathf.PI * f * 2.76f * t) * Mathf.Exp(-t * 12f))
                      * Mathf.Clamp01(t / 0.004f) * 0.22f;
        }
        AudioClip clip = AudioClip.Create("secret chime", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        _audio.PlayOneShot(clip, AudioManager.ScaleSfx(1f));
        Destroy(clip, 2f);
    }

    private static GameObject BuildOrb(Vector3 at)
    {
        GameObject orb = new GameObject("secret orb");
        orb.transform.position = at;
        Glow(orb.transform, "halo", 6.5f, new Color(1f, 0.74f, 0.36f, 0.40f), 2.2f, 0f, 40);
        Glow(orb.transform, "mid", 2.6f, new Color(1f, 0.84f, 0.52f, 0.75f), 1.8f, 0f, 41);
        Glow(orb.transform, "core", 1.1f, new Color(1f, 0.97f, 0.88f, 1f), 1.4f, 0.45f, 42);
        Light light = orb.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.80f, 0.48f);
        light.range = 12f;
        light.intensity = 4f;
        return orb;
    }

    private static void Glow(Transform parent, string name, float size, Color color, float power, float core, int order)
    {
        const int n = 128;
        Texture2D tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        Color[] px = new Color[n * n];
        float half = (n - 1) * 0.5f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                float a = d <= core ? 1f : Mathf.Pow(Mathf.Clamp01(1f - (d - core) / (1f - core)), power);
                px[y * n + x] = new Color(1f, 1f, 1f, a);
            }
        tex.SetPixels(px);
        tex.Apply();
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = Sprite.Create(tex, new Rect(0f, 0f, n, n), new Vector2(0.5f, 0.5f), n / size);
        sr.color = color;
        sr.sortingOrder = order;
    }

    private IEnumerator WaitForTouch(GameObject orb, PlayerMovement pm)
    {
        if (orb == null) yield break;
        Vector3 home = orb.transform.position;
        Transform halo = orb.transform.GetChild(0);
        while (orb != null && pm != null)
        {
            float t = Time.time;
            orb.transform.position = home + Vector3.up * Mathf.Sin(t * 1.8f) * 0.25f;
            halo.localScale = Vector3.one * (1f + 0.09f * Mathf.Sin(t * 3.1f));
            Vector3 d = pm.transform.position - orb.transform.position;
            if (Mathf.Abs(d.x) < 1.3f && Mathf.Abs(d.y) < 3f && !EasterEggAlbum.IsPlaying)
            {
                Destroy(orb);
                EasterEggAlbum.OpenShow(pm);
                yield break;
            }
            yield return null;
        }
    }
}
