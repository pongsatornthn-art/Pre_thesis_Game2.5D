using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// เครื่องมือติดตั้งตะเกียง (PlayerLantern) และจุดเก็บตะเกียง (LanternPickup) แบบคลิกเดียว:
///   • Tools > Lantern > ติดตั้งตะเกียงบน Player
///   • Tools > Lantern > วางจุดเก็บตะเกียง (Lantern Pickup) ในซีนนี้
/// </summary>
public static class LanternSetupTool
{
    [MenuItem("Tools/Lantern/ติดตั้งตะเกียงบน Player", false, 10)]
    public static void InstallLanternOnPlayer()
    {
        PlayerMovement pm = Object.FindFirstObjectByType<PlayerMovement>();
        if (pm == null)
        {
            EditorUtility.DisplayDialog("Lantern Setup", "ไม่พบ Player (PlayerMovement) ในซีนที่เปิดอยู่\nกรุณาเปิดซีนหลัก (เช่น Scene_test02) ก่อนแล้วกดใหม่", "ตกลง");
            return;
        }

        Undo.IncrementCurrentGroup();
        const string undoName = "Install PlayerLantern";

        PlayerLantern lantern = pm.GetComponent<PlayerLantern>();
        bool added = false;
        if (lantern == null)
        {
            lantern = Undo.AddComponent<PlayerLantern>(pm.gameObject);
            added = true;
        }
        else
        {
            Undo.RecordObject(lantern, undoName);
        }

        bool hadRig = pm.transform.Find("LanternRig") != null;
        lantern.EnsureLights();
        Transform rig = pm.transform.Find("LanternRig");
        if (!hadRig && rig != null)
            Undo.RegisterCreatedObjectUndo(rig.gameObject, undoName);

        EditorUtility.SetDirty(lantern);
        EditorUtility.SetDirty(pm.gameObject);
        EditorSceneManager.MarkSceneDirty(pm.gameObject.scene);
        Selection.activeGameObject = pm.gameObject;
        EditorGUIUtility.PingObject(pm.gameObject);
        Undo.SetCurrentGroupName(undoName);

        string unlockState = lantern.startUnlocked
            ? "เปิดให้ใช้ได้ทันที (ถ้าอยากให้ต้องเดินเก็บก่อน กดเมนู \"วางจุดเก็บตะเกียง\" หรือเอาติ๊ก Start Unlocked ออก)"
            : "ล็อกไว้จนกว่าจะเดินไปเก็บ Lantern_Pickup";

        string msg = (added ? "ติดตั้ง PlayerLantern บน Player เรียบร้อย!" : "ตรวจพบ PlayerLantern อยู่แล้ว — ตรวจสอบและสร้างไฟให้ครบแล้ว!") +
                     $"\nสถานะปลดล็อก: {unlockState}" +
                     "\n\nการควบคุมหลังเก็บตะเกียง:\n• กด [F] = เปิด/ปิดตะเกียง\n• กด [Q] ค้าง (หรือ คลิกขวาค้าง ตอนไม่ได้ถือปืน) = ชูตะเกียงส่องแสงจ้า 60°\n\n(อย่าลืมกด Ctrl+S เซฟซีนด้วยนะครับ)";

        Debug.Log("[LanternSetupTool] " + msg.Replace("\n", " | "), pm.gameObject);
        EditorUtility.DisplayDialog("Lantern Setup", msg, "ตกลง");
    }

    [MenuItem("Tools/Lantern/วางจุดเก็บตะเกียง (Lantern Pickup) ในซีนนี้", false, 11)]
    public static void CreateLanternPickupInScene()
    {
        Scene scene = SceneManager.GetActiveScene();
        Vector3 spawnPos = ComputePickupPosition(scene);

        Undo.IncrementCurrentGroup();
        const string undoName = "Create Lantern Pickup";

        GameObject root = new GameObject("Lantern_Pickup");
        SceneManager.MoveGameObjectToScene(root, scene);
        Undo.RegisterCreatedObjectUndo(root, undoName);
        root.transform.position = spawnPos;

        SphereCollider trigger = root.AddComponent<SphereCollider>();
        trigger.isTrigger = true;
        trigger.radius = 1.65f;
        trigger.center = new Vector3(0f, 0.45f, 0f);

        root.AddComponent<SaveableEntity>();
        LanternPickup pickup = root.AddComponent<LanternPickup>();

        // โมเดลตะเกียงชั่วคราว (เปลี่ยนเป็นอาร์ตจริงทีหลังได้ง่ายๆ ในลูก Visual)
        GameObject visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);
        visual.transform.localPosition = new Vector3(0f, 0.35f, 0f);

        // ฐานโลหะเข้ม
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        body.name = "Base";
        body.transform.SetParent(visual.transform, false);
        body.transform.localPosition = new Vector3(0f, -0.14f, 0f);
        body.transform.localScale = new Vector3(0.24f, 0.05f, 0.24f);
        Object.DestroyImmediate(body.GetComponent<Collider>());
        ApplyTempMaterial(body.GetComponent<Renderer>(), "M_LanternTemp_Metal", new Color(0.16f, 0.14f, 0.12f), emissive: false);

        // ฝาตะเกียงด้านบน
        GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        cap.name = "Cap";
        cap.transform.SetParent(visual.transform, false);
        cap.transform.localPosition = new Vector3(0f, 0.16f, 0f);
        cap.transform.localScale = new Vector3(0.22f, 0.045f, 0.22f);
        Object.DestroyImmediate(cap.GetComponent<Collider>());
        ApplyTempMaterial(cap.GetComponent<Renderer>(), "M_LanternTemp_Metal", new Color(0.16f, 0.14f, 0.12f), emissive: false);

        // แก้วไฟเรืองแสงสีเหลืองส้ม ให้เห็นชัดในความมืด
        GameObject flame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        flame.name = "FlameGlow";
        flame.transform.SetParent(visual.transform, false);
        flame.transform.localPosition = new Vector3(0f, 0.01f, 0f);
        flame.transform.localScale = new Vector3(0.18f, 0.24f, 0.18f);
        Object.DestroyImmediate(flame.GetComponent<Collider>());
        ApplyTempMaterial(flame.GetComponent<Renderer>(), "M_LanternTemp_Glow", new Color(1f, 0.78f, 0.28f), emissive: true);

        // Point light อุ่นๆ ล่อสายตา
        GameObject lightGo = new GameObject("Pickup_GlowLight");
        lightGo.transform.SetParent(visual.transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 0.1f, 0f);
        Light glow = lightGo.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = new Color(1f, 0.72f, 0.32f);
        glow.intensity = pickup.glowBaseIntensity;
        glow.range = 4.5f;
        glow.shadows = LightShadows.None;

        pickup.visualRoot = visual;
        pickup.glowLight = glow;

        // ถ้าในซีนนี้มี PlayerLantern อยู่แล้ว ให้ปิด startUnlocked อัตโนมัติเพื่อให้ต้องเดินเก็บก่อนจริง
        bool disabledAutoUnlock = false;
        PlayerLantern existingLantern = Object.FindFirstObjectByType<PlayerLantern>();
        if (existingLantern != null && existingLantern.startUnlocked)
        {
            Undo.RecordObject(existingLantern, undoName);
            existingLantern.startUnlocked = false;
            EditorUtility.SetDirty(existingLantern);
            disabledAutoUnlock = true;
        }

        EditorUtility.SetDirty(root);
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = root;
        EditorGUIUtility.PingObject(root);
        if (SceneView.lastActiveSceneView != null)
            SceneView.lastActiveSceneView.FrameSelected();
        Undo.SetCurrentGroupName(undoName);

        string extra = disabledAutoUnlock
            ? "\n• ปิด Start Unlocked บน PlayerLantern ให้แล้ว (ต้องเดินเก็บก่อนถึงจะใช้ได้)"
            : "\n• เช็ค PlayerLantern บนตัว Player ด้วยว่าเอาติ๊ก Start Unlocked ออกแล้วหรือยัง (ค่าเริ่มต้นตอนนี้คือปิดอยู่แล้ว)";

        EditorUtility.DisplayDialog(
            "สร้างจุดเก็บตะเกียงแล้ว",
            $"วาง \"Lantern_Pickup\" ในซีน \"{scene.name}\" เรียบร้อยครับ\n" +
            "ลากไปวางตรงตำแหน่งที่ต้องการได้เลย (เช่น ข้างบันไดหรือบนโต๊ะ)" +
            extra +
            "\n\n• เดินไปใกล้แล้วกด [E] เก็บ → เปิดใช้ตะเกียงได้ทันที ([F] เปิด/ปิด · [Q]/คลิกขวา ชูส่องจ้า)" +
            "\n• กด Ctrl+S เซฟซีนด้วยนะครับ",
            "ตกลง"
        );
    }

    private static Vector3 ComputePickupPosition(Scene scene)
    {
        // ถ้ามีจุดเกิดลงห้องใต้ดินในซีนนี้ วางใกล้จุดลงบันได (ห่าง 2 ม. ให้เดินเห็นทันที)
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            AreaSpawnPoint sp = root.GetComponentInChildren<AreaSpawnPoint>(true);
            if (sp != null && sp.gameObject.name.IndexOf("Basement", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return SnapDownToFloor(sp.transform.position + new Vector3(1.8f, 0.5f, 1.0f));
        }

        // ถ้ามี Player ในซีนนี้ วางตรงหน้า Player เล็กน้อย
        PlayerMovement pm = Object.FindFirstObjectByType<PlayerMovement>();
        if (pm != null && pm.gameObject.scene == scene)
            return SnapDownToFloor(pm.transform.position + pm.transform.forward * 2.2f + Vector3.up * 0.5f);

        // Fallback: กลางมุมกล้อง Scene View
        if (SceneView.lastActiveSceneView != null)
            return SnapDownToFloor(SceneView.lastActiveSceneView.pivot + Vector3.up * 0.5f);

        return Vector3.zero;
    }

    private static Vector3 SnapDownToFloor(Vector3 probe)
    {
        if (Physics.Raycast(probe + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 6f, ~0, QueryTriggerInteraction.Ignore))
            return hit.point;
        return new Vector3(probe.x, Mathf.Max(0f, probe.y - 0.5f), probe.z);
    }

    private static void ApplyTempMaterial(Renderer renderer, string matName, Color color, bool emissive)
    {
        if (renderer == null) return;
        const string folder = "Assets/Map/Basement/LanternTemp";
        string assetPath = $"{folder}/{matName}.mat";

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (mat == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (shader == null) return;

            if (!AssetDatabase.IsValidFolder("Assets/Map")) AssetDatabase.CreateFolder("Assets", "Map");
            if (!AssetDatabase.IsValidFolder("Assets/Map/Basement")) AssetDatabase.CreateFolder("Assets/Map", "Basement");
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Map/Basement", "LanternTemp");

            mat = new Material(shader) { color = color };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (emissive && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * 2.2f);
            }
            AssetDatabase.CreateAsset(mat, assetPath);
        }

        renderer.sharedMaterial = mat;
    }
}
