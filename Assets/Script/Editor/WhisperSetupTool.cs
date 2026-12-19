using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// เครื่องมือติดตั้ง Boss_02 Whisper (ผีห้องใต้ดิน) และอบ NavMesh สำหรับซีน Basement แบบคลิกเดียว
/// เมนู: Tools > Whisper (ผีห้องใต้ดิน)
/// </summary>
public static class WhisperSetupTool
{
    private const string BasementScenePath = "Assets/Scenes/Basement.unity";
    private const string LitSpriteMatPath = "Assets/Art/Lighting/Materials/M_SpriteCharacter_Lit.mat";
    private const string FallbackSpritePath = "Assets/Art/Enemy_Sprite/Idel_Left_Enemy/Idel_Left_Enemy_F1.png";
    private const string FallbackAnimSetPath = "Assets/Art/Enemy_Sprite/Enemy_Sprite_AnimSet.asset";

    [MenuItem("Tools/Whisper (ผีห้องใต้ดิน)/ติดตั้ง Boss_02 Whisper + อบ NavMesh ในซีนนี้", false, 10)]
    public static void InstallWhisperAndBakeNavMesh()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!string.Equals(scene.name, "Basement", System.StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(Directory.GetCurrentDirectory(), BasementScenePath)))
        {
            int choice = EditorUtility.DisplayDialogComplex(
                "ติดตั้ง Boss_02 Whisper",
                $"ซีนที่เปิดอยู่ตอนนี้คือ \"{scene.name}\" (ไม่ใช่ซีน Basement)\n\n" +
                "ต้องการเปิดซีน Basement แล้วติดตั้งผีห้องใต้ดินพร้อมอบ NavMesh ให้เลยไหม?",
                "เปิดซีน Basement แล้วติดตั้ง",
                "ยกเลิก",
                "ติดตั้งในซีนนี้เลย"
            );

            if (choice == 1) return;
            if (choice == 0)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(BasementScenePath, OpenSceneMode.Single);
            }
        }

        // 1. อบ NavMesh ให้ซีนห้องใต้ดินก่อน เพื่อให้ Whisper เดินหาทางได้ทันที
        NavMeshSurface surface = EnsureAndBakeNavMesh(scene);
        bool navMeshOk = surface != null && surface.navMeshData != null;

        // 2. ติดตั้งหรืออัปเดต Boss_02_Whisper
        WhisperAI existing = FindWhisperInScene(scene);
        GameObject whisperObj;
        bool created = false;

        if (existing != null)
        {
            whisperObj = existing.gameObject;
            AssignDefaultAudioAndVisuals(existing, scene);
            SnapToNavMeshIfPossible(whisperObj);
        }
        else
        {
            whisperObj = CreateWhisperObject(scene);
            created = true;
        }

        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = whisperObj;
        EditorGUIUtility.PingObject(whisperObj);
        if (SceneView.lastActiveSceneView != null)
            SceneView.lastActiveSceneView.FrameSelected();

        EditorUtility.DisplayDialog(
            "ติดตั้ง Boss_02 Whisper เสร็จแล้ว",
            $"{(created ? "สร้าง" : "อัปเดต")} \"{whisperObj.name}\" ในซีน \"{scene.name}\" เรียบร้อย\n" +
            $"สถานะ NavMesh: {(navMeshOk ? "อบสำเร็จและบันทึกไฟล์แล้ว" : "ไม่พบพื้นสำหรับอบ NavMesh (เช็ค Collider พื้น)")}\n\n" +
            "สรุปพฤติกรรมตาม GDD:\n" +
            "• Super Armor 100%: ปืนสั้นยิงไม่สตันและไม่ตาย\n" +
            "• ย่องอ้อมด้านหลัง + เสียงกระซิบ 3D เตือนในระยะ 8 ม.\n" +
            "• Zone 3 (ไกล): กดชูตะเกียง (Q / คลิกขวาตอนมือเปล่า) → ป้องหน้าแล้วหนี (0 DMG)\n" +
            "• Zone 2 (กลาง): ส่องทันแต่ช้า → พุ่งฟาด 1 ครั้ง (35 DMG + จอสั่น + เสียงหัวใจ) แล้วหนี\n" +
            "• Zone 1 (ประชิด): ล็อกตัว + Jumpscare ปิดฉาก (999 DMG)\n\n" +
            "กด Ctrl+S เพื่อเซฟซีน Basement · ระหว่างเทสกด F9 ดูสถานะ/ระยะได้ครับ",
            "ตกลง"
        );
    }

    [MenuItem("Tools/Whisper (ผีห้องใต้ดิน)/อบ NavMesh ซีนนี้ใหม่ (Rebake NavMesh)", false, 11)]
    public static void RebakeCurrentSceneNavMesh()
    {
        Scene scene = SceneManager.GetActiveScene();
        NavMeshSurface surface = EnsureAndBakeNavMesh(scene);
        EditorSceneManager.MarkSceneDirty(scene);

        if (surface != null && surface.navMeshData != null)
        {
            Selection.activeGameObject = surface.gameObject;
            EditorUtility.DisplayDialog(
                "อบ NavMesh เสร็จแล้ว",
                $"อบ NavMesh ให้ \"{scene.name}\" และบันทึกเป็น Asset เรียบร้อยแล้ว\nกด Ctrl+S เพื่อเซฟซีนครับ",
                "ตกลง"
            );
        }
        else
        {
            EditorUtility.DisplayDialog("อบ NavMesh ไม่สำเร็จ", "ไม่พบ Collider พื้นผิวที่ใช้อบได้ในซีนนี้", "ตกลง");
        }
    }

    // ───────────────────────── NavMesh Baking (Persistent Asset) ─────────────────────────

    private static NavMeshSurface EnsureAndBakeNavMesh(Scene scene)
    {
        NavMeshSurface surface = FindSurfaceInScene(scene);
        if (surface == null)
        {
            GameObject go = new GameObject($"{scene.name}_NavMeshSurface");
            SceneManager.MoveGameObjectToScene(go, scene);
            Undo.RegisterCreatedObjectUndo(go, "Create NavMeshSurface");
            surface = go.AddComponent<NavMeshSurface>();
        }
        else
        {
            Undo.RecordObject(surface, "Update NavMeshSurface");
        }

        // คำนวณกล่องขอบเขตเฉพาะ Collider ที่อยู่ในซีนนี้ เพื่อกันอบทับซีนอื่นกรณีเปิดหลายซีนพร้อมกัน
        Bounds sceneBounds = ComputeSceneColliderBounds(scene);
        surface.transform.position = sceneBounds.center;
        surface.transform.rotation = Quaternion.identity;
        surface.collectObjects = CollectObjects.Volume;
        surface.center = Vector3.zero;
        surface.size = sceneBounds.size + new Vector3(4f, 6f, 4f);
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.layerMask = (1 << 0) | (1 << 6); // Default + Wall (ข้าม IgnoreRaycast / Cover / UI / Player)
        surface.ignoreNavMeshAgent = true;
        surface.ignoreNavMeshObstacle = true;
        surface.overrideVoxelSize = true;
        surface.voxelSize = 0.1f;

        string oldAssetPath = surface.navMeshData != null ? AssetDatabase.GetAssetPath(surface.navMeshData) : null;

        // Build synchronously เพื่อให้ SamplePosition วางตัว Whisper ได้ทันที
        surface.BuildNavMesh();

        if (surface.navMeshData != null)
        {
            if (!string.IsNullOrEmpty(oldAssetPath) && File.Exists(Path.Combine(Directory.GetCurrentDirectory(), oldAssetPath)))
                AssetDatabase.DeleteAsset(oldAssetPath);

            string folder = GetNavMeshAssetFolder(scene);
            EnsureAssetFolder(folder);
            string assetPath = $"{folder}/NavMesh-{surface.gameObject.name}.asset";
            if (File.Exists(Path.Combine(Directory.GetCurrentDirectory(), assetPath)))
                AssetDatabase.DeleteAsset(assetPath);

            AssetDatabase.CreateAsset(surface.navMeshData, assetPath);
            EditorUtility.SetDirty(surface);
            AssetDatabase.SaveAssets();
            Debug.Log($"[WhisperSetupTool] อบและบันทึก NavMesh เรียบร้อยที่: {assetPath}", surface);
        }

        return surface;
    }

    private static Bounds ComputeSceneColliderBounds(Scene scene)
    {
        bool hasAny = false;
        Bounds total = new Bounds(Vector3.zero, Vector3.one * 20f);
        int mask = (1 << 0) | (1 << 6);

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Collider col in root.GetComponentsInChildren<Collider>(false))
            {
                if (col == null || col.isTrigger) continue;
                if (((1 << col.gameObject.layer) & mask) == 0) continue;
                if (col.GetComponentInParent<NavMeshAgent>() != null) continue;

                if (!hasAny)
                {
                    total = col.bounds;
                    hasAny = true;
                }
                else
                {
                    total.Encapsulate(col.bounds);
                }
            }
        }

        return total;
    }

    private static string GetNavMeshAssetFolder(Scene scene)
    {
        if (!string.IsNullOrEmpty(scene.path))
        {
            string dir = Path.GetDirectoryName(scene.path)?.Replace('\\', '/') ?? "Assets/Scenes";
            string name = Path.GetFileNameWithoutExtension(scene.path);
            return $"{dir}/{name}";
        }
        return "Assets/Scenes/NavMesh";
    }

    private static void EnsureAssetFolder(string assetFolderPath)
    {
        string normalized = assetFolderPath.Replace('\\', '/');
        if (AssetDatabase.IsValidFolder(normalized)) return;

        string[] parts = normalized.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = $"{current}/{parts[i]}";
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }

    // ───────────────────────── สร้าง GameObject Boss_02_Whisper ─────────────────────────

    private static GameObject CreateWhisperObject(Scene scene)
    {
        GameObject root = new GameObject("Boss_02_Whisper");
        SceneManager.MoveGameObjectToScene(root, scene);
        Undo.RegisterCreatedObjectUndo(root, "Create Boss_02_Whisper");

        Vector3 spawnPos = PickSmartSpawnPosition(scene);
        root.transform.position = spawnPos;

        CapsuleCollider col = root.AddComponent<CapsuleCollider>();
        col.radius = 0.42f;
        col.height = 1.85f;
        col.center = new Vector3(0f, 0.925f, 0f);

        NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
        agent.radius = 0.42f;
        agent.height = 1.9f;
        agent.speed = 2.5f;
        agent.acceleration = 16f;
        agent.angularSpeed = 360f;
        agent.autoBraking = false;
        agent.stoppingDistance = 0f;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;

        WhisperJumpscareUI jumpscareUI = root.AddComponent<WhisperJumpscareUI>();
        WhisperAI ai = root.AddComponent<WhisperAI>();
        ai.jumpscareUI = jumpscareUI;

        // Visual Sprite (ใช้ Lit Material เพื่อให้แสงตะเกียงส่องเห็นตัวผีในความมืดได้จริง)
        GameObject visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);
        visual.transform.localPosition = new Vector3(0f, 1.25f, 0f);
        visual.transform.localScale = new Vector3(0.25f, 0.25f, 0.25f);

        SpriteRenderer sr = visual.AddComponent<SpriteRenderer>();
        sr.sortingOrder = 20;
        sr.color = ai.baseTint;
        Material litMat = AssetDatabase.LoadAssetAtPath<Material>(LitSpriteMatPath);
        if (litMat != null) sr.sharedMaterial = litMat;

        Sprite fallbackSprite = AssetDatabase.LoadAssetAtPath<Sprite>(FallbackSpritePath);
        if (fallbackSprite != null) sr.sprite = fallbackSprite;

        Billboard billboard = visual.AddComponent<Billboard>();
        billboard.pitchTiltAmount = 0f;

        SpriteAnimSet fallbackAnim = AssetDatabase.LoadAssetAtPath<SpriteAnimSet>(FallbackAnimSetPath);
        if (fallbackAnim != null)
        {
            MonsterSpriteAnimator msa = visual.AddComponent<MonsterSpriteAnimator>();
            msa.animSet = fallbackAnim;
        }

        ai.spriteRenderer = sr;
        AssignDefaultAudioAndVisuals(ai, scene);

        return root;
    }

    private static void AssignDefaultAudioAndVisuals(WhisperAI ai, Scene scene)
    {
        Undo.RecordObject(ai, "Assign Whisper defaults");

        if (ai.spriteRenderer == null)
            ai.spriteRenderer = ai.GetComponentInChildren<SpriteRenderer>();

        if (ai.jumpscareUI == null)
            ai.jumpscareUI = ai.GetComponent<WhisperJumpscareUI>() ?? Undo.AddComponent<WhisperJumpscareUI>(ai.gameObject);

        if (ai.whisperLoopClip == null)
            ai.whisperLoopClip = LoadFirstAudio("Assets/Audio/SFX2/enemy/whispe.mp3", "Assets/Audio/SFX/PTSD/Whispering_Trim.wav");
        if (ai.whisperAlertClip == null)
            ai.whisperAlertClip = LoadFirstAudio("Assets/Audio/SFX/PTSD/Whisper_Short.wav", "Assets/Audio/SFX2/enemy/whispe.mp3");
        if (ai.footstepClip == null)
            ai.footstepClip = LoadFirstAudio("Assets/Audio/SFX/Enemy/Stalker_Step_Single.wav", "Assets/Audio/Sound/Stalker_Walk.wav");
        if (ai.repelScreechClip == null)
            ai.repelScreechClip = LoadFirstAudio("Assets/Audio/SFX/PTSD/Whisper_Short.wav", "Assets/Audio/SFX2/enemy/whispe.mp3");
        if (ai.normalStrikeClip == null)
            ai.normalStrikeClip = LoadFirstAudio("Assets/Audio/Sound/Hit_1.wav", "Assets/Audio/Sound/Hit_2.wav");
        if (ai.heartbeatClip == null)
            ai.heartbeatClip = LoadFirstAudio("Assets/Audio/Sound/Heartbeat_1.wav", "Assets/Audio/Sound/Breathe + Heartbeat_1.wav");
        if (ai.jumpscareClip == null)
            ai.jumpscareClip = LoadFirstAudio("Assets/Audio/SFX2/enemy/Chanted.mp3", "Assets/Audio/Sound/PTSD_In_1.wav");
        if (ai.superArmorBlockClip == null)
            ai.superArmorBlockClip = LoadFirstAudio("Assets/Audio/Sound/Miss_Atk_1.wav");

        EditorUtility.SetDirty(ai);
    }

    private static AudioClip LoadFirstAudio(params string[] paths)
    {
        foreach (string path in paths)
        {
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip != null) return clip;
        }
        return null;
    }

    private static Vector3 PickSmartSpawnPosition(Scene scene)
    {
        // พยายามวางห่างจากจุดเกิดผู้เล่น (Spawn_Basement_FromHouse) ~14-24 เมตร บนพื้น NavMesh เพื่อไม่ให้กัดทันทีที่ลงบันได
        Vector3? playerSpawn = null;
        Vector3 hallwayAnchor = Vector3.zero;
        bool hasHallway = false;

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (AreaSpawnPoint sp in root.GetComponentsInChildren<AreaSpawnPoint>(true))
            {
                playerSpawn = sp.transform.position;
                break;
            }

            foreach (Collider col in root.GetComponentsInChildren<Collider>(false))
            {
                if (col.isTrigger) continue;
                if (col.gameObject.name.IndexOf("Floor_Hallway", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (!hasHallway)
                    {
                        hallwayAnchor = col.bounds.center + Vector3.up * 0.2f;
                        hasHallway = true;
                    }
                    else if (playerSpawn.HasValue)
                    {
                        float curDist = Vector3.Distance(hallwayAnchor, playerSpawn.Value);
                        float candDist = Vector3.Distance(col.bounds.center, playerSpawn.Value);
                        if (candDist >= 12f && candDist <= 28f && (curDist < 12f || curDist > 28f))
                            hallwayAnchor = col.bounds.center + Vector3.up * 0.2f;
                    }
                }
            }
        }

        // ถ้ามีพื้นโถงทางเดินที่ห่างพอดีและอยู่บน NavMesh ใช้จุดนั้นเลย
        if (hasHallway && NavMesh.SamplePosition(hallwayAnchor, out NavMeshHit hallHit, 6f, NavMesh.AllAreas))
        {
            if (!playerSpawn.HasValue || Vector3.Distance(hallHit.position, playerSpawn.Value) >= 10f)
                return hallHit.position;
        }

        // ลองสุ่มรอบจุดเกิดผู้เล่นในระยะ 14–22 เมตรบน NavMesh
        if (playerSpawn.HasValue)
        {
            for (int deg = 0; deg < 360; deg += 30)
            {
                Vector3 dir = Quaternion.AngleAxis(deg, Vector3.up) * Vector3.forward;
                Vector3 probe = playerSpawn.Value + dir * 18f;
                if (NavMesh.SamplePosition(probe, out NavMeshHit hit, 8f, NavMesh.AllAreas))
                {
                    if (Vector3.Distance(hit.position, playerSpawn.Value) >= 10f)
                        return hit.position;
                }
            }

            if (NavMesh.SamplePosition(playerSpawn.Value, out NavMeshHit fallbackHit, 12f, NavMesh.AllAreas))
                return fallbackHit.position;
        }

        Bounds b = ComputeSceneColliderBounds(scene);
        if (NavMesh.SamplePosition(b.center, out NavMeshHit centerHit, 15f, NavMesh.AllAreas))
            return centerHit.position;

        return b.center;
    }

    private static void SnapToNavMeshIfPossible(GameObject go)
    {
        if (NavMesh.SamplePosition(go.transform.position, out NavMeshHit hit, 6f, NavMesh.AllAreas))
        {
            Undo.RecordObject(go.transform, "Snap Whisper to NavMesh");
            go.transform.position = hit.position;
        }
    }

    private static NavMeshSurface FindSurfaceInScene(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            NavMeshSurface s = root.GetComponentInChildren<NavMeshSurface>(true);
            if (s != null) return s;
        }
        return null;
    }

    private static WhisperAI FindWhisperInScene(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            WhisperAI w = root.GetComponentInChildren<WhisperAI>(true);
            if (w != null) return w;
        }
        return null;
    }
}
