using UnityEditor;
using UnityEngine;

/// <summary>
/// เครื่องมือช่วยตั้งค่าจุดหลบซ่อน (ตู้ล็อกเกอร์ / ใต้โต๊ะ) ในคลิกเดียว:
///   เลือกโมเดลตู้หรือโต๊ะใน Scene แล้วกด Tools > Stealth > สร้างจุดแอบ...
///   จะสร้าง HidingSpot + HideCamera + HidePoint + ExitPoint และผูกช่องให้ครบ (Ctrl+Z ได้)
/// </summary>
public static class HidingSpotCreator
{
    [MenuItem("Tools/Stealth/สร้างจุดแอบ: ตู้ล็อกเกอร์ (Locker)", false, 10)]
    public static void CreateLockerSpot() => SetupSpot(HidingSpot.SpotType.Locker);

    [MenuItem("Tools/Stealth/สร้างจุดแอบ: ใต้โต๊ะ (Under Table)", false, 11)]
    public static void CreateUnderTableSpot() => SetupSpot(HidingSpot.SpotType.UnderTable);

    [MenuItem("Tools/Stealth/สร้างตัวปรับมุมมอง PTSD (Darkwood Vision)", false, 30)]
    public static void CreateOrSelectVisionLimiter()
    {
        PTSDVisionLimiter existing = Object.FindFirstObjectByType<PTSDVisionLimiter>();
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            EditorGUIUtility.PingObject(existing.gameObject);
            return;
        }

        GameObject go = new GameObject("PTSD_VisionLimiter");
        Undo.RegisterCreatedObjectUndo(go, "Create PTSD Vision Limiter");
        go.AddComponent<PTSDVisionLimiter>();
        Selection.activeGameObject = go;
        EditorGUIUtility.PingObject(go);
    }

    private static void SetupSpot(HidingSpot.SpotType type)
    {
        Undo.IncrementCurrentGroup();
        string undoName = type == HidingSpot.SpotType.Locker
            ? "Create Locker Hiding Spot"
            : "Create Under-Table Hiding Spot";

        GameObject target = Selection.activeGameObject;
        if (target == null || EditorUtility.IsPersistent(target))
        {
            target = new GameObject(type == HidingSpot.SpotType.Locker ? "HidingSpot_Locker" : "HidingSpot_UnderTable");
            Undo.RegisterCreatedObjectUndo(target, undoName);
            if (SceneView.lastActiveSceneView != null)
                target.transform.position = SceneView.lastActiveSceneView.pivot;
        }

        HidingSpot spot = target.GetComponent<HidingSpot>();
        if (spot == null) spot = Undo.AddComponent<HidingSpot>(target);
        else Undo.RecordObject(spot, undoName);

        spot.spotType = type;
        spot.ApplyTypeDefaults();

        // คำนวณขอบเขตโมเดล (ถ้ามี) เพื่อวางจุดแอบ/กล้อง/จุดออกในตำแหน่งเริ่มต้นที่ใกล้เคียงจริง
        Bounds bounds;
        bool hasBounds = TryGetWorldBounds(target, out bounds);
        float floorY = hasBounds ? bounds.min.y : target.transform.position.y;
        Vector3 centerXZ = hasBounds
            ? new Vector3(bounds.center.x, floorY, bounds.center.z)
            : target.transform.position;

        float eyeHeight = type == HidingSpot.SpotType.Locker ? 1.35f : 0.45f;
        float exitDistance = hasBounds
            ? Mathf.Max(bounds.extents.x, bounds.extents.z) + 0.75f
            : 1.15f;

        if (spot.hidePoint == null)
        {
            GameObject hp = new GameObject("HidePoint");
            Undo.RegisterCreatedObjectUndo(hp, undoName);
            hp.transform.SetParent(target.transform, false);
            hp.transform.position = centerXZ;
            hp.transform.rotation = target.transform.rotation;
            spot.hidePoint = hp.transform;
        }

        if (spot.hideCamera == null)
        {
            GameObject camGo = new GameObject("HideCamera");
            Undo.RegisterCreatedObjectUndo(camGo, undoName);
            camGo.transform.SetParent(target.transform, false);
            camGo.transform.position = centerXZ + Vector3.up * eyeHeight + target.transform.forward * 0.12f;
            camGo.transform.rotation = target.transform.rotation;

            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 62f;
            cam.nearClipPlane = 0.05f;
            camGo.AddComponent<AudioListener>();
            camGo.SetActive(false);

            spot.hideCamera = camGo;
        }

        if (spot.exitPoint == null)
        {
            GameObject ep = new GameObject("ExitPoint");
            Undo.RegisterCreatedObjectUndo(ep, undoName);
            ep.transform.SetParent(target.transform, false);
            ep.transform.position = centerXZ + target.transform.forward * exitDistance;
            ep.transform.rotation = target.transform.rotation;
            spot.exitPoint = ep.transform;
        }

        EditorUtility.SetDirty(spot);
        Selection.activeGameObject = target;
        EditorGUIUtility.PingObject(target);
        Undo.SetCurrentGroupName(undoName);

        Debug.Log($"[HidingSpotCreator] ตั้งค่าจุดแอบ ({type}) ที่ '{target.name}' เรียบร้อย — ปรับมุมกล้องที่ลูก 'HideCamera' และตำแหน่งออกที่ 'ExitPoint' ได้เลย", target);
    }

    private static bool TryGetWorldBounds(GameObject go, out Bounds combined)
    {
        combined = default;
        bool any = false;
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer) continue;
            if (!any) { combined = r.bounds; any = true; }
            else combined.Encapsulate(r.bounds);
        }
        return any;
    }
}
