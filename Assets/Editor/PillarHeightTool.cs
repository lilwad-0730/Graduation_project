using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// ★1206 荒原岩柱高度工具：量每根岩柱「碰撞箱頂」高出旁邊地面多少，跟主角跳得多高比；
/// 也可以把每根岩柱等比例縮放（底部貼地不動），讓柱頂＝主角最高跳躍高度 − marginBelowJump。
/// 選單：Tools/Desert/Report Pillar Heights、Tools/Desert/Set Pillar Heights To Jump
/// </summary>
public static class PillarHeightTool
{
    /// <summary>柱頂比主角跳躍最高點（腳底）低多少公尺</summary>
    public const float marginBelowJump = 0.45f;

    [MenuItem("Tools/Desert/Report Pillar Heights")]
    public static void Report() => Process(false);

    [MenuItem("Tools/Desert/Set Pillar Heights To Jump")]
    public static void Apply() => Process(true);

    static void Process(bool apply)
    {
        Physics.SyncTransforms();
        float apex = JumpApex(out string jumpInfo);
        float target = apex - marginBelowJump;
        var log = new StringBuilder();
        log.AppendLine($"🪨【岩柱高度】主角跳躍最高點（腳底離地）≈ {apex:F2} m（{jumpInfo}）；目標柱高 = {target:F2} m");

        foreach (WindShelter ws in Object.FindObjectsByType<WindShelter>(FindObjectsInactive.Exclude, FindObjectsSortMode.InstanceID))
        {
            if (!TrySolid(ws, out Bounds solid)) { log.AppendLine($"  {ws.name}: 沒有實體碰撞箱，跳過"); continue; }
            float ground = GroundY(ws, solid);
            if (float.IsNaN(ground)) { log.AppendLine($"  {ws.name}: 找不到旁邊的地面，跳過"); continue; }
            float h = solid.max.y - ground;
            string line = $"  {ws.name,-22} x={ws.transform.position.x,7:F2} 地面={ground:F2} 柱頂={solid.max.y:F2} 高={h:F2}（離跳躍最高點 {apex - h:F2}）";

            if (apex <= 0f) { line += "  ← 找不到主角，未縮放"; log.AppendLine(line); continue; }
            if (apex - h < 0.3f) line += "  ⚠跳不上去或很勉強";
            if (apply && Mathf.Abs(h - target) > 0.02f)
            {
                // 以「碰撞箱底」為支點等比例縮放：底部位置不變，高度變成 target
                float bottom = solid.min.y;
                float k = (ground + target - bottom) / Mathf.Max(0.01f, solid.max.y - bottom);   // 新柱頂＝地面＋目標高
                Transform t = ws.transform;
                Undo.RecordObject(t, "Set pillar height");
                Vector3 p = t.position;
                t.localScale *= k;
                t.position = new Vector3(p.x, bottom + (p.y - bottom) * k, p.z);
                Physics.SyncTransforms();
                TrySolid(ws, out Bounds after);
                line += $"  → 縮放 ×{k:F3}，新柱頂={after.max.y:F2}，新高={after.max.y - ground:F2}，寬 {solid.size.x:F2}→{after.size.x:F2}";
            }
            log.AppendLine(line);
        }
        if (apply) EditorSceneManager.MarkAllScenesDirty();
        Debug.Log(log.ToString());
    }

    /// <summary>列出場景裡所有實體（非 Trigger）碰撞箱：名稱、範圍（含 Z），找會擋到主角的東西。</summary>
    [MenuItem("Tools/Desert/Report Solid Colliders")]
    public static void ReportSolidColliders()
    {
        Physics.SyncTransforms();
        var sb = new StringBuilder("🧱【實體碰撞箱一覽】\n");
        foreach (Collider c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude, FindObjectsSortMode.InstanceID))
        {
            if (c.isTrigger || !c.enabled) continue;
            Bounds b = c.bounds;
            string path = c.transform.parent != null ? c.transform.parent.name + "/" + c.name : c.name;
            sb.AppendLine($"  {c.GetType().Name,-15} {path,-45} x[{b.min.x:F2},{b.max.x:F2}] y[{b.min.y:F2},{b.max.y:F2}] z[{b.min.z:F2},{b.max.z:F2}] layer={LayerMask.LayerToName(c.gameObject.layer)}");
        }
        Debug.Log(sb.ToString());
    }

    static bool TrySolid(WindShelter ws, out Bounds solid)
    {
        solid = default; bool any = false;
        foreach (Collider c in ws.GetComponentsInChildren<Collider>(false))
        {
            if (c.isTrigger || !c.enabled) continue;
            if (!any) { solid = c.bounds; any = true; } else solid.Encapsulate(c.bounds);
        }
        return any;
    }

    /// <summary>在岩柱左右兩側各往下打一條線，取「不是岩柱、不是主角、不是 Trigger」的最高命中點＝地面。</summary>
    static float GroundY(WindShelter ws, Bounds solid)
    {
        float sum = 0f; int n = 0;
        foreach (float x in new[] { solid.min.x - 0.6f, solid.max.x + 0.6f })
        {
            Vector3 from = new Vector3(x, solid.max.y + 6f, 0f);
            float best = float.NegativeInfinity;
            foreach (RaycastHit hit in Physics.RaycastAll(from, Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<WindShelter>() != null) continue;
                if (hit.collider.GetComponentInParent<PlayerMovement>() != null) continue;
                if (hit.point.y > best) best = hit.point.y;
            }
            if (!float.IsNegativeInfinity(best)) { sum += best; n++; }
        }
        return n > 0 ? sum / n : float.NaN;
    }

    /// <summary>照 PlayerMovement 起跳方式（VelocityChange jumpForce）＋重力＋剛體阻力，逐物理步模擬出最高點。</summary>
    static float JumpApex(out string info)
    {
        info = "找不到主角";
        PlayerMovement pm = Object.FindFirstObjectByType<PlayerMovement>();
        if (pm == null) return -1f;
        Rigidbody rb = pm.GetComponent<Rigidbody>();
        float damping = rb != null ? rb.linearDamping : 0f;
        float g = Mathf.Abs(Physics.gravity.y), dt = Time.fixedDeltaTime;
        float v = pm.jumpForce, y = 0f, top = 0f;
        for (int i = 0; i < 2000 && (v > 0f || i < 2); i++)
        {
            v -= g * dt;
            v *= 1f / (1f + damping * dt);
            y += v * dt;
            top = Mathf.Max(top, y);
        }
        info = $"jumpForce {pm.jumpForce}、阻力 {damping}、重力 {g}";
        return top;
    }
}
