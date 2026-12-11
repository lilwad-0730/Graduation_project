using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ★1211 水下彩蛋：照片相簿翻完最後一張之後，放一小段煙火（約 7 秒）再回到遊戲。
/// 煙火本體沿用 EasterEggAlbumShowFx.cs；這裡只管什麼時候放哪一發。
/// </summary>
public partial class EasterEggAlbum
{
    // x＝第幾秒升空，y＝用煙火表（Shells）的第幾發。升空後 0.75 秒炸開，配音效檔對好的
    private static readonly Vector2[] AfterPhotoLaunches =
    {
        new Vector2(0.50f, 0), new Vector2(0.75f, 1), new Vector2(1.60f, 2), new Vector2(2.20f, 3), new Vector2(2.90f, 6),
        new Vector2(3.30f, 7), new Vector2(4.10f, 5), new Vector2(4.40f, 4), new Vector2(4.90f, 8),
    };
    private const float AfterPhotoSeconds = 7.2f;

    private IEnumerator FireworksAfterPhotos()
    {
        _dotSprite = Radial(64, 2.4f, 0.35f);
        _glowSprite = Radial(128, 2.2f, 0f);
        PrepareFx();

        // 紙底轉成夜色（墊在照片下面，照片本身保持亮），煙火才看得到
        Image dim = NewUI<Image>("Dim", transform);
        Stretch(dim.rectTransform);
        dim.color = Color.clear;
        dim.transform.SetSiblingIndex(_photoGroup.transform.GetSiblingIndex());
        _counter.gameObject.SetActive(false);
        BuildFireLayer();
        _hint.transform.SetAsLastSibling();   // 祝賀詞留在最上面
        Color hintFrom = _hint.color;

        AudioClip clip = Resources.Load<AudioClip>("Sfx/EasterEgg_Fireworks");
        if (clip != null)
        {
            AudioSource a = gameObject.AddComponent<AudioSource>();
            a.clip = clip;
            a.spatialBlend = 0f;
            a.ignoreListenerPause = true;
            a.Play();
        }

        float t = 0f, prev = -1f;
        while (t < AfterPhotoSeconds)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            t += dt;
            Time.timeScale = 0f;
            float k = Smooth(0f, 0.8f, t);
            dim.color = new Color(0.025f, 0.02f, 0.045f, 0.96f * k);
            _hint.color = Color.Lerp(hintFrom, Cream, k);

            foreach (Vector2 shot in AfterPhotoLaunches)
                if (Crossed(prev, t, shot.x)) Launch((int)shot.y);
            UpdateRockets(dt);
            UpdateFires(dt);
            prev = t;
            yield return null;
        }
    }
}
