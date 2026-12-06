using UnityEngine;

/// <summary>
/// ★1205 荒原死亡套件・「兩個世界」用到的遊戲現有素材（只放參照，不複製檔案）。
/// M 12/5：「不要自己製作，用已經有的東西進行製作」。
/// 資產：Assets/Resources/DesertLimbo/DesertLimboArtRefs.asset，指向原本的檔：
///   遠景＝廢墟的霧山 ruined/2.png、地面條＝廢墟的 loopable grounds、石台＝廢墟的浮石、
///   鳥影＝荒原遠方鳥群的 bird_far_a／bird_far_b、光球＝遊戲的引導光 FairyLight（只用外觀，程式會拿掉它的腳本）。
/// 任何一格空著，DesertLimbo／DesertLimboBirds 就照原本的做法（漸層、灰色方塊、自畫的鳥、光暈圖）。
/// </summary>
public class DesertLimboArtRefs : ScriptableObject
{
    [Tooltip("上面世界的遠景：廢墟的霧山")]
    public Texture2D farMountains;
    [Tooltip("上面世界的地面條：廢墟的 loopable grounds（只用中間不透明的那一條）")]
    public Texture2D groundStrip;
    [Tooltip("石台：廢墟的浮石（頂面是平的）")]
    public Texture2D stepSlab;
    [Tooltip("下面世界的鳥影：荒原遠方鳥群的拍翅兩格")]
    public Texture2D birdFrameA;
    public Texture2D birdFrameB;
    [Tooltip("光球：遊戲的引導光 FairyLight")]
    public GameObject orbPrefab;

    private static DesertLimboArtRefs _cached;
    private static bool _loaded;

    public static DesertLimboArtRefs Get()
    {
        if (!_loaded)
        {
            _cached = Resources.Load<DesertLimboArtRefs>(DesertLimbo.ArtFolder + "DesertLimboArtRefs");
            _loaded = true;
        }
        return _cached;
    }
}
