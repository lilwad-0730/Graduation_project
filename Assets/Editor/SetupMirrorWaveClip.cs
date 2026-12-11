using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// ★1211 鏡牆演出「對著鏡子揮手」動作：
///   1. 匯入設定跟其他 momo 動作一樣（Humanoid、從這個模型建 Avatar），不循環、根骨鎖住（不會帶著角色位移或轉向）
///   2. 在主角的 PlayerAnimator 加一個 MirrorWave 狀態（沒有接任何轉換線，只有鏡牆演出會用 CrossFade 切進去）
/// 選單：Tools/★1211 設定鏡前揮手動作（重跑不會重複加）
/// </summary>
public static class SetupMirrorWaveClip
{
    public const string FbxPath = "Assets/Models/momo mirror_waving.fbx";
    public const string ControllerPath = "Assets/Models/PlayerAnimator.controller";
    public const string StateName = "MirrorWave";

    [MenuItem("Tools/★1211 分析揮手動作的手部軌跡")]
    public static void ProbeHands()
    {
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/momo Slow Run in place.fbx");
        AnimationClip clip = null;
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(FbxPath))
            if (o is AnimationClip c && c.name == StateName) clip = c;
        if (model == null || clip == null) { Debug.LogError("【手部軌跡】找不到模型或動作"); return; }
        GameObject go = (GameObject)Object.Instantiate(model);
        go.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            Animator a = go.GetComponent<Animator>();
            if (a == null) a = go.AddComponent<Animator>();
            Transform rh = a.GetBoneTransform(HumanBodyBones.RightHand), lh = a.GetBoneTransform(HumanBodyBones.LeftHand);
            Transform ru = a.GetBoneTransform(HumanBodyBones.RightUpperArm), lu = a.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            Transform head = a.GetBoneTransform(HumanBodyBones.Head);
            if (rh == null || lh == null) { Debug.LogError("【手部軌跡】模型不是人形骨架"); return; }
            for (float t = 0f; t <= clip.length + 0.001f; t += 0.25f)
            {
                clip.SampleAnimation(go, t);
                Vector3 r = go.transform.InverseTransformPoint(rh.position), l = go.transform.InverseTransformPoint(lh.position);
                Vector3 h = go.transform.InverseTransformPoint(head.position);
                Debug.Log($"【手部軌跡】t={t:F2} 右手(左右{r.x:F2} 高{r.y:F2} 前{r.z:F2}) 左手(左右{l.x:F2} 高{l.y:F2} 前{l.z:F2}) 頭(高{h.y:F2} 前{h.z:F2})");
            }
            clip.SampleAnimation(go, 0f);
            Vector3 su = go.transform.InverseTransformPoint(ru.position);
            float arm = Vector3.Distance(ru.position, a.GetBoneTransform(HumanBodyBones.RightLowerArm).position)
                      + Vector3.Distance(a.GetBoneTransform(HumanBodyBones.RightLowerArm).position, rh.position);
            Debug.Log($"【手部軌跡】長度={clip.length:F2}s 右肩(左右{su.x:F2} 高{su.y:F2} 前{su.z:F2}) 手臂長={arm:F2}（模型座標，未乘角色縮放）");
        }
        finally { Object.DestroyImmediate(go); }
    }

    [MenuItem("Tools/★1211 列出揮手 FBX 裡的所有動作段")]
    public static void ListTakes()
    {
        ModelImporter imp = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
        if (imp == null) { Debug.LogError("【揮手動作】找不到 " + FbxPath); return; }
        int i = 0;
        foreach (ModelImporterClipAnimation c in imp.defaultClipAnimations)
            Debug.Log("【揮手動作段】#" + (i++) + " " + c.takeName + "  " + c.firstFrame + "～" + c.lastFrame + " 格");
        Debug.Log("【揮手動作段】共 " + i + " 段");
    }

    /// <summary>用哪一段（importedTakeInfos 的索引）；-1＝自動挑最長的那段</summary>
    public static int TakeIndex = -1;

    [MenuItem("Tools/★1211 設定鏡前揮手動作")]
    public static void Run()
    {
        AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceSynchronousImport);
        ModelImporter imp = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
        if (imp == null) { Debug.LogError("【揮手動作】找不到 " + FbxPath); return; }

        imp.animationType = ModelImporterAnimationType.Human;
        imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        imp.importAnimation = true;
        imp.SaveAndReimport();

        // 挑動作段：其他 momo 動作用的都是名字叫「mixamo.com」的那段（其他是 Blender 匯出時留下的骨架殘段）；沒有才挑最長的
        ModelImporterClipAnimation[] defs = imp.defaultClipAnimations;
        int pick = TakeIndex;
        if (pick < 0 || pick >= defs.Length)
        {
            pick = -1;
            for (int i = 0; i < defs.Length; i++) if (defs[i].takeName == "mixamo.com") pick = i;
            if (pick < 0)
            {
                pick = 0;
                for (int i = 1; i < defs.Length; i++)
                    if (defs[i].lastFrame - defs[i].firstFrame > defs[pick].lastFrame - defs[pick].firstFrame) pick = i;
            }
        }
        List<ModelImporterClipAnimation> list = new List<ModelImporterClipAnimation>();
        foreach (ModelImporterClipAnimation c in new[] { defs[pick] })
        {
            Debug.Log("【揮手動作】用第 #" + pick + " 段：" + c.takeName + "（" + c.firstFrame + "～" + c.lastFrame + " 格）");
            c.name = StateName;
            c.loopTime = false;
            c.lockRootRotation = true;
            c.lockRootHeightY = true;
            c.lockRootPositionXZ = true;
            c.keepOriginalOrientation = true;
            c.keepOriginalPositionY = true;
            c.keepOriginalPositionXZ = true;
            list.Add(c);
        }
        imp.clipAnimations = list.ToArray();
        imp.SaveAndReimport();

        StringBuilder sb = new StringBuilder("【揮手動作】匯入完成：");
        AnimationClip clip = null;
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(FbxPath))
        {
            if (o is AnimationClip ac && !ac.name.StartsWith("__preview")) { clip = ac; sb.Append(" clip=" + ac.name + " 長度=" + ac.length.ToString("F2") + "s 人形=" + ac.humanMotion); }
            if (o is Avatar av) sb.Append(" avatar=" + av.name + " 有效=" + av.isValid + " 人形=" + av.isHuman);
        }
        Debug.Log(sb.ToString());
        if (clip == null) { Debug.LogError("【揮手動作】FBX 裡沒有動作"); return; }

        AnimatorController ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (ctrl == null) { Debug.LogError("【揮手動作】找不到 " + ControllerPath); return; }
        AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
        AnimatorState state = null;
        foreach (ChildAnimatorState cs in sm.states)
            if (cs.state.name == StateName) { state = cs.state; break; }
        if (state == null)
        {
            state = sm.AddState(StateName, new Vector3(600f, 400f, 0f));
            Debug.Log("【揮手動作】在 " + ControllerPath + " 加了狀態 " + StateName);
        }
        state.motion = clip;
        state.writeDefaultValues = true;
        state.iKOnFeet = false;
        // ★1211 手貼鏡面要用 IK：Main 層打開 IK Pass（沒有人設 IK 目標時不會有任何影響）
        AnimatorControllerLayer[] layers = ctrl.layers;
        if (!layers[0].iKPass)
        {
            layers[0].iKPass = true;
            ctrl.layers = layers;
            Debug.Log("【揮手動作】Main 層打開 IK Pass");
        }
        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        Debug.Log("【揮手動作】完成：狀態 " + StateName + " → " + clip.name);
    }
}
