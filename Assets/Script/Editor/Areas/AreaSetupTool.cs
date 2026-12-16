using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// [2026-12-14] ตั้งระบบพื้นที่ + สร้างใต้ดินกล่องเทา — เมนู Tools → พื้นที่
///   1. ใส่ AreaService + ม่านดำ (ScreenFader) ใน prefab [CORE_SERVICES]  (ทุกซีนที่ใช้ prefab นี้ได้ด้วย)
///   2. สร้าง/อัปเดต ซีน Basement.unity — กล่องเทาตามผังร่าง (docs/BASEMENT_PLAN.md หัวข้อ 2) + ใส่ Build Settings
///      กดซ้ำได้: ลบแค่ [GREYBOX] แล้วสร้างใหม่ · ของอื่นในซีน (บันได/จุดเกิด/ของที่วางเอง) ไม่โดนแตะ
///   3. ใส่บันไดลง + จุดเกิดฝั่งบ้าน ในซีนที่เปิดอยู่ (ชั่วคราว: ตรงจุดเริ่มของผู้เล่น — ย้ายเองทีหลัง)
/// เครื่องมือ Editor ล้วน ไม่ติดไปในเกม · ซีนที่ยังไม่ได้เซฟ = ไม่ทำ (กันเซฟทับงาน)
/// </summary>
public static class AreaSetupTool
{
    private const string CorePrefabPath = "Assets/Script/pack/[CORE_SERVICES].prefab";
    private const string BasementScenePath = "Assets/Scenes/Basement.unity";
    private const string BasementArea = "Basement";
    private const string GreyboxRoot = "[GREYBOX]";
    private const string LinksRoot = "[AREA_LINKS]";
    private const string MatFolder = "Assets/Map/Basement/Greybox";

    private const string SpawnInBasement = "Basement_FromHouse";
    private const string SpawnInHouse = "House_FromBasement";

    // ───────── ผังจริง v2 จากฝ่ายดีไซน์ (2026-12-15 · พิกเซลจากรูปผัง 1221x807 · x ขวา y ลง) ─────────
    // ทางเดินหลักกว้าง 58px = 4 ม. (ห้องขัง 51px ≈ 3.5 ม.) · ทั้งชั้นราว 77 x 50 ม.
    // ห้อง A–D ยังไม่ได้กำหนดจากฝ่ายเนื้อเรื่อง — ธีมของประกอบใส่ไว้ก่อน (นาอนุญาต) เปลี่ยนได้ใน BuildProps
    // ช่องที่ไม่อยู่ในตาราง (รวมกากบาทแดง 2 จุดในรูป) = ถมดำทึบอัตโนมัติ
    // id ต่างกัน = มีกำแพงคั่น (ทางเดินแบ่งเป็นหลายชุด เพื่อให้มีประตูกลางทางเดินตามรูป)
    private const float S = 4f / 58f;
    private const float GridPx = 0.25f / S;    // ตาราง 0.25 ม.
    private const float WallHeight = 3.6f;
    private const float WallThick = 0.3f;
    private const float FloorThick = 0.2f;

    private static readonly (string id, float x0, float y0, float x1, float y1)[] Rects =
    {
        ("Room_A", 302, 84, 457, 212),          // บนซ้าย — ห้องช่าง (ชั่วคราว)
        ("Room_B", 486, 117, 630, 212),         // บนกลาง — ห้องเอกสาร (ชั่วคราว)
        ("Room_C", 92, 354, 280, 460),          // กลางซ้าย — ห้องเก็บของ (ชั่วคราว)
        ("Room_D", 361, 356, 541, 484),         // กลาง — โรงอาหาร (ชั่วคราว)
        ("Room_Nook", 1016, 311, 1123, 342),    // ห้องเล็กใต้ทางเข้า

        ("Hallway", 247, 253, 701, 311),        // ทางเดินหลัก (ฝั่งตะวันตก)
        ("Hallway", 356, 212, 400, 253),        // ช่องไปห้อง A
        ("Hallway", 535, 212, 582, 253),        // ช่องไปห้อง B
        ("Hallway", 427, 311, 473, 356),        // ช่องไปห้อง D

        ("Hallway_W", 102, 39, 145, 265),       // ทางเดินซ้ายแนวตั้ง (ปลายบน = ทางตัน)
        ("Hallway_W", 145, 125, 302, 153),      // ทางแคบไปข้างห้อง A
        ("Hallway_W", 53, 265, 247, 301),       // ทางเดินซ้าย
        ("Hallway_W", 158, 301, 202, 354),      // ช่องไปห้อง C

        ("Hallway_S", 655, 311, 701, 525),      // ขาลงขวา
        ("Hallway_S", 115, 484, 701, 525),      // ทางเดินล่าง
        ("Hallway_S", 393, 525, 441, 649),      // ทางลงห้องปั่นไฟ
        ("Hallway_Stub", 193, 525, 235, 622),   // ทางตันใต้ทางเดินล่าง
        ("Generator", 310, 649, 573, 759),      // ห้องเครื่องปั่นไฟ

        ("Hallway_E", 701, 253, 1123, 311),     // ทางเดินหลัก (ฝั่งตะวันออก)
        ("Hallway_E", 748, 84, 975, 125),       // ทางวนรอบห้องสอบสวน (บน)
        ("Hallway_E", 748, 125, 793, 253),      // (ซ้าย)
        ("Hallway_E", 930, 125, 975, 253),      // (ขวา)
        ("Hallway_E", 975, 311, 1016, 575),     // ทางเดินข้างห้องขัง (ปลายล่าง = ทางตัน)
        ("Hallway_E", 1123, 114, 1169, 342),    // ทางลงบันได
        ("Observation", 793, 125, 930, 253),
        ("Interrogation", 793, 125, 892, 217),

        ("Jail", 770, 427, 975, 459),           // ทางเดินคุก
        ("Cell_1", 770, 366, 821, 427), ("Cell_2", 821, 366, 872, 427), ("Cell_3", 872, 366, 924, 427), ("Cell_4", 924, 366, 975, 427),
        ("Cell_5", 770, 459, 821, 519), ("Cell_6", 821, 459, 872, 519), ("Cell_7", 872, 459, 924, 519), ("Cell_8", 924, 459, 975, 519),
    };

    // ประตู: จุดกลาง (px) · horizontal = อยู่บนกำแพงแนวนอน · กว้าง (ม.) · ≤1.8 ม. = มีกรอบเหล็ก
    private static readonly (float x, float y, bool horizontal, float width)[] Doors =
    {
        (378, 212, true, 1.6f), (302, 139, false, 1.6f),     // ห้อง A ↔ ทางเดินหลัก / ทางแคบซ้าย
        (560, 212, true, 1.6f),                               // ห้อง B
        (179, 354, true, 1.6f),                               // ห้อง C
        (450, 356, true, 1.6f), (452, 484, true, 1.6f),       // ห้อง D ↔ ทางเดินหลัก / ทางเดินล่าง
        (247, 282, false, 1.9f),                              // ทางเดินซ้าย ↔ ทางเดินหลัก
        (701, 281, false, 2.0f),                              // ประตูกลางทางเดินหลัก
        (678, 311, true, 2.0f),                               // ทางเดินหลัก ↔ ขาลงขวา
        (214, 525, true, 1.6f),                               // ทางตันใต้ทางเดินล่าง
        (417, 649, true, 1.9f),                               // ห้องปั่นไฟ
        (861, 253, true, 1.6f), (892, 140, false, 1.6f),     // ห้องสังเกตการณ์ ↔ ทางเดิน / ห้องสอบสวน
        (975, 443, false, 2.2f),                              // ทางเดินคุก ↔ ทางเดินข้าง
        (1055, 311, true, 5.4f), (1123, 326, false, 1.6f),   // ห้องเล็ก ↔ ทางเดิน / ทางลงบันได
        (795, 427, true, 1.4f), (846, 427, true, 1.4f), (898, 427, true, 1.4f), (949, 427, true, 1.4f),
        (795, 459, true, 1.4f), (846, 459, true, 1.4f), (898, 459, true, 1.4f), (949, 459, true, 1.4f),
    };

    private static readonly Vector2 SpawnBasementPx = new Vector2(1146, 200);
    private static readonly Rect StairsPx = new Rect(1123, 114, 46, 52);

    // ═════════════════ 1. [CORE_SERVICES] ═════════════════

    [MenuItem("Tools/พื้นที่/1. ใส่ระบบพื้นที่ใน [CORE_SERVICES]")]
    public static void SetupCoreServices()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(CorePrefabPath);
        try
        {
            bool changed = false;
            if (root.GetComponent<AreaService>() == null) { root.AddComponent<AreaService>(); changed = true; }
            if (root.GetComponentInChildren<ScreenFader>(true) == null) { BuildFader(root.transform); changed = true; }

            if (changed)
            {
                PrefabUtility.SaveAsPrefabAsset(root, CorePrefabPath);
                Debug.Log("[พื้นที่] ✔ ใส่ AreaService + ม่านดำ ScreenFader ใน [CORE_SERVICES] แล้ว");
            }
            else Debug.Log("[พื้นที่] [CORE_SERVICES] มีครบอยู่แล้ว");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void BuildFader(Transform parent)
    {
        var go = new GameObject("ScreenFader", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 999;   // บนสุด ทับ UI ทุกอย่าง
        go.AddComponent<CanvasScaler>();
        go.AddComponent<GraphicRaycaster>();
        CanvasGroup group = go.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        go.AddComponent<ScreenFader>();

        var black = new GameObject("Black", typeof(RectTransform));
        black.transform.SetParent(go.transform, false);
        var rt = (RectTransform)black.transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        Image img = black.AddComponent<Image>();
        img.color = Color.black;
        img.raycastTarget = true;
    }

    // ═════════════════ 2. ซีนใต้ดิน ═════════════════

    [MenuItem("Tools/พื้นที่/2. สร้าง-อัปเดต ใต้ดิน (กล่องเทา)")]
    public static void BuildBasement()
    {
        Scene main = SceneManager.GetActiveScene();
        if (main.path == BasementScenePath)
        {
            Debug.LogError("[พื้นที่] เปิดซีนหลัก (Scene_test02) ก่อน แล้วค่อยกด — เครื่องมือจะเปิดซีนใต้ดินซ้อนเอง");
            return;
        }
        if (main.isDirty)
        {
            Debug.LogError($"[พื้นที่] ซีน '{main.name}' ยังไม่ได้เซฟ — เซฟก่อน (Ctrl+S) แล้วกดใหม่");
            return;
        }

        bool existed = File.Exists(BasementScenePath);
        Scene bs = existed
            ? EditorSceneManager.OpenScene(BasementScenePath, OpenSceneMode.Additive)
            : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);

        try
        {
            SceneManager.SetActiveScene(bs);

            // จุดตั้งต้น: ใช้ของเดิม (กดซ้ำ) / ไม่มี = วางขวาของบ้าน ห่างออกไป
            Vector3 origin = Vector3.zero;
            bool hasOrigin = false;
            foreach (GameObject r in bs.GetRootGameObjects())
            {
                if (r.name != GreyboxRoot) continue;
                origin = r.transform.position;
                hasOrigin = true;
                Object.DestroyImmediate(r);
            }
            if (!hasOrigin) origin = ComputeOrigin(main);

            var root = new GameObject(GreyboxRoot);
            root.transform.position = origin;
            BuildGreybox(root.transform);
            BuildCameraBounds(root.transform);
            EnsureBasementLinks(bs, origin);

            if (!EditorSceneManager.SaveScene(bs, BasementScenePath))
            {
                Debug.LogError("[พื้นที่] เซฟซีนใต้ดินไม่สำเร็จ");
                return;
            }
            AddToBuildSettings(BasementScenePath);
            Debug.Log($"[พื้นที่] ✔ {(existed ? "อัปเดต" : "สร้าง")} {BasementScenePath} แล้ว (จุดตั้งต้น {origin}) · อยู่ใน Build Settings แล้ว");
        }
        finally
        {
            SceneManager.SetActiveScene(main);
            if (bs.IsValid() && bs.isLoaded) EditorSceneManager.CloseScene(bs, true);
        }
    }

    private static Vector3 ComputeOrigin(Scene main)
    {
        bool any = false;
        Bounds b = default;
        foreach (GameObject r in main.GetRootGameObjects())
        {
            foreach (Renderer ren in r.GetComponentsInChildren<Renderer>(true))
            {
                if (ren is ParticleSystemRenderer) continue;
                if (!any) { b = ren.bounds; any = true; }
                else b.Encapsulate(ren.bounds);
            }
        }
        if (!any) return new Vector3(300f, 0f, 0f);
        // ขวาของบ้าน ห่าง 60 ม. · ปัดเป็นหลักสิบ จำง่าย
        float x = Mathf.Ceil((b.max.x + 60f) / 10f) * 10f;
        float z = Mathf.Round(b.center.z / 10f) * 10f;
        return new Vector3(x, 0f, z);
    }

    private static Vector3 PxToLocal(float px, float py, float y = 0f) => new Vector3(px * S, y, -py * S);

    private static void BuildGreybox(Transform root)
    {

        Transform floors = Child(root, "Floors");
        Transform walls = Child(root, "Walls");
        Transform lights = Child(root, "Lights");

        // ── ตาราง: ช่องนี้เป็นของห้องไหน (สี่เหลี่ยมหลังทับก่อน) ──
        float maxX = 0f, maxY = 0f;
        foreach (var r in Rects) { maxX = Mathf.Max(maxX, r.x1); maxY = Mathf.Max(maxY, r.y1); }
        int nx = Mathf.CeilToInt((maxX + 10f) / GridPx);
        int ny = Mathf.CeilToInt((maxY + 10f) / GridPx);

        var names = new List<string>();
        var grid = new int[nx, ny];   // 0 = ว่าง · n = names[n-1]
        for (int i = 0; i < nx; i++)
        for (int j = 0; j < ny; j++)
        {
            float cx = (i + 0.5f) * GridPx, cy = (j + 0.5f) * GridPx;
            int id = 0;
            foreach (var r in Rects)
            {
                if (cx < r.x0 || cx >= r.x1 || cy < r.y0 || cy >= r.y1) continue;
                int idx = names.IndexOf(r.id);
                if (idx < 0) { names.Add(r.id); idx = names.Count - 1; }
                id = idx + 1;
            }
            grid[i, j] = id;
        }

        int Cell(int i, int j) => i < 0 || j < 0 || i >= nx || j >= ny ? 0 : grid[i, j];

        // ── พื้น: รวมช่องติดกันเป็นสี่เหลี่ยมใหญ่ · ลายตามห้อง (ต่อเนื่องข้ามชิ้น เพราะ UV คิดจากตำแหน่งจริง) ──
        var done = new bool[nx, ny];
        var roomPieces = new Dictionary<string, List<Rect>>();   // ชิ้นพื้นของแต่ละห้อง (px) → ใช้ทำหมอกดำปิดห้อง
        for (int j = 0; j < ny; j++)
        for (int i = 0; i < nx; i++)
        {
            int id = grid[i, j];
            if (id == 0 || done[i, j]) continue;

            int i1 = i;
            while (i1 + 1 < nx && grid[i1 + 1, j] == id && !done[i1 + 1, j]) i1++;
            int j1 = j;
            while (j1 + 1 < ny)
            {
                bool full = true;
                for (int k = i; k <= i1; k++) if (grid[k, j1 + 1] != id || done[k, j1 + 1]) { full = false; break; }
                if (!full) break;
                j1++;
            }
            for (int a = i; a <= i1; a++) for (int c = j; c <= j1; c++) done[a, c] = true;

            float px0 = i * GridPx, px1 = (i1 + 1) * GridPx, py0 = j * GridPx, py1 = (j1 + 1) * GridPx;
            if (!roomPieces.ContainsKey(names[id - 1])) roomPieces[names[id - 1]] = new List<Rect>();
            roomPieces[names[id - 1]].Add(Rect.MinMaxRect(px0, py0, px1, py1));
            Style st = StyleOf(names[id - 1]);
            Transform parent = Child(floors, names[id - 1]);
            TexturedBox(parent, $"Floor_{names[id - 1]}",
                PxToLocal((px0 + px1) * 0.5f, (py0 + py1) * 0.5f, -FloorThick * 0.5f),
                new Vector3((px1 - px0) * S, FloorThick, (py1 - py0) * S),
                new[] { FloorMat(st) }, _ => 0, FloorTile);
        }

        // ── ถมช่องว่าง (ไม่ใช่ห้อง) เป็นก้อนดำทึบสูงเท่าผนัง = ดิน/ปูนที่ขุดไม่ถึง · กล้องมองลงมาเห็นดำเรียบกลืนกับขอบบนผนัง ──
        // ต่ำกว่าผนัง 1 ซม. กันขอบบนซ้อนกันกระพริบ · ไม่มี collider (ผู้เล่นเข้าไม่ถึงอยู่แล้ว) · เลเยอร์ Wall ให้ระบบซ่อนของบังกล้องใช้ได้
        Transform voids = Child(root, "Void");
        Material voidMat = CapMat();
        var voidBlocks = new List<(GameObject go, float px0, float py0, float px1, float py1)>();
        var vdone = new bool[nx, ny];
        for (int j = 0; j < ny; j++)
        for (int i = 0; i < nx; i++)
        {
            if (grid[i, j] != 0 || vdone[i, j]) continue;
            int i1 = i;
            while (i1 + 1 < nx && grid[i1 + 1, j] == 0 && !vdone[i1 + 1, j]) i1++;
            int j1 = j;
            while (j1 + 1 < ny)
            {
                bool full = true;
                for (int k = i; k <= i1; k++) if (grid[k, j1 + 1] != 0 || vdone[k, j1 + 1]) { full = false; break; }
                if (!full) break;
                j1++;
            }
            for (int a = i; a <= i1; a++) for (int c = j; c <= j1; c++) vdone[a, c] = true;

            float px0 = i * GridPx, px1 = (i1 + 1) * GridPx, py0 = j * GridPx, py1 = (j1 + 1) * GridPx;
            // [2026-12-15] แยกแบบกำแพง: แท่นล่างเตี้ยเท่าฐานกำแพง (ผิวบนเทา = รอยตัด) ไม่ถูกซ่อน + ชิ้นบนที่ถูกซ่อน
            // เดิมซ่อนทั้งก้อน → เหลือช่องดำระหว่างฐานกำแพง 2 ฝั่ง ดูเหมือนกำแพงกลวง/ห้องลับ (นาเจอหน้าคุก)
            float h = WallHeight - 0.01f;
            Vector3 vc = PxToLocal((px0 + px1) * 0.5f, (py0 + py1) * 0.5f, 0f);
            Vector3 vs = new Vector3((px1 - px0) * S, 0f, (py1 - py0) * S);
            GameObject cut = Box(voids, "Void_Cut", vc + Vector3.up * (BaseH * 0.5f), new Vector3(vs.x, BaseH, vs.z), CutMat(), false);
            cut.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            GameObject vb = Box(voids, "Void", vc + Vector3.up * ((BaseH + h) * 0.5f),
                new Vector3(vs.x, h - BaseH, vs.z), voidMat, false);
            vb.layer = 6;
            vb.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            voidBlocks.Add((vb, px0, py0, px1, py1));
        }
        // พื้นดำรองใต้ทั้งหมด (กว้างเกินผังทุกด้าน) — ขอบนอกผัง/ตอนก้อนดำถูกซ่อน จะเห็นดำ ไม่เห็นสีพื้นหลังกล้อง
        {
            float w = nx * GridPx * S + 60f, d = ny * GridPx * S + 60f;
            GameObject g = Box(voids, "Void_Ground", PxToLocal(nx * GridPx * 0.5f, ny * GridPx * 0.5f, -FloorThick - 0.1f),
                new Vector3(w, 0.2f, d), voidMat, false);
            g.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ── กำแพง: ขอบระหว่างห้องต่างกัน (หรือห้อง↔ว่าง) ที่ไม่ใช่ประตู ──
        // แต่ละด้านของกำแพงใช้ลายของห้องฝั่งนั้น (กำแพงระหว่างห้องอิฐกับทางเดินปูน = ด้านหนึ่งอิฐ อีกด้านปูน)
        // ตัดเป็นท่อนใหม่ทุกครั้งที่คู่ห้อง 2 ฝั่งเปลี่ยน · ยื่นปลายครึ่งความหนาเฉพาะปลายที่ไม่ต่อกับกำแพงแนวเดียวกัน (กันผิวซ้อนกระพริบ)
        Material cap = CapMat();
        float half = WallThick * 0.5f;
        // กำแพงแนวนอน: (ชิ้น, ห้องฝั่งเหนือ a, เส้น py, ช่วง px) — ใช้หาว่ากำแพงไหน "อยู่ฝั่งกล้อง" ของห้องไหน
        var southWalls = new List<(GameObject go, int a, float linePy, float px0, float px1)>();
        // แนวกำแพงทุกท่อน (ไม่ยื่นปลาย · พิกัดใต้ [GREYBOX] แกน xz) → ใช้หาจุดวางเสา
        var segs = new List<(Vector2 p0, Vector2 p1)>();

        // แนวนอน (ระหว่างแถว j-1 [ฝั่ง +z] กับ j [ฝั่ง -z]) → เส้นที่ y = j*GridPx
        for (int j = 0; j <= ny; j++)
        {
            int start = -1, key = -1;
            for (int i = 0; i <= nx; i++)
            {
                int a = Cell(i, j - 1), b = Cell(i, j);
                bool wall = i < nx && IsWall(a, b, (i + 0.5f) * GridPx, j * GridPx, true);
                int k = wall ? a * 1000 + b : -1;
                if (start >= 0 && k != key)
                {
                    int sa = key / 1000, sb = key % 1000;
                    bool extL = !(start > 0 && IsWall(Cell(start - 1, j - 1), Cell(start - 1, j), (start - 0.5f) * GridPx, j * GridPx, true));
                    bool extR = !wall;
                    float x0 = start * GridPx * S - (extL ? half : 0f), x1 = i * GridPx * S + (extR ? half : 0f);
                    float z = -j * GridPx * S;
                    segs.Add((new Vector2(start * GridPx * S, z), new Vector2(i * GridPx * S, z)));
                    GameObject wp = WallPiece(walls, new Vector3((x0 + x1) * 0.5f, WallHeight * 0.5f, z), new Vector3(x1 - x0, WallHeight, WallThick),
                        names, sa, sb, true, cap);
                    southWalls.Add((wp, sa, j * GridPx, start * GridPx, i * GridPx));
                    start = -1;
                }
                if (wall && start < 0) { start = i; key = k; }
            }
        }
        // แนวตั้ง (ระหว่างคอลัมน์ i-1 [ฝั่ง -x] กับ i [ฝั่ง +x]) → เส้นที่ x = i*GridPx
        for (int i = 0; i <= nx; i++)
        {
            int start = -1, key = -1;
            for (int j = 0; j <= ny; j++)
            {
                int a = Cell(i - 1, j), b = Cell(i, j);
                bool wall = j < ny && IsWall(a, b, i * GridPx, (j + 0.5f) * GridPx, false);
                int k = wall ? a * 1000 + b : -1;
                if (start >= 0 && k != key)
                {
                    int sa = key / 1000, sb = key % 1000;
                    bool extTop = !(start > 0 && IsWall(Cell(i - 1, start - 1), Cell(i, start - 1), i * GridPx, (start - 0.5f) * GridPx, false));
                    bool extBot = !wall;
                    // py เพิ่ม = z ลด
                    float zTop = -start * GridPx * S + (extTop ? half : 0f), zBot = -j * GridPx * S - (extBot ? half : 0f);
                    float x = i * GridPx * S;
                    segs.Add((new Vector2(x, -start * GridPx * S), new Vector2(x, -j * GridPx * S)));
                    WallPiece(walls, new Vector3(x, WallHeight * 0.5f, (zTop + zBot) * 0.5f), new Vector3(WallThick, WallHeight, zTop - zBot),
                        names, sa, sb, false, cap);
                    start = -1;
                }
                if (wall && start < 0) { start = j; key = k; }
            }
        }

        // ── ช่องประตู: คานผนังเหนือช่อง + กรอบเหล็ก (ประตูทั่วไป) / ประตูซี่เหล็กเปิดค้าง (ห้องขัง) ──
        Transform kit = Child(root, "Kit");
        foreach (var d in Doors)
        {
            int jj = Mathf.RoundToInt((d.horizontal ? d.y : d.x) / GridPx);   // เส้นกำแพงที่ประตูอยู่
            int ci = Mathf.FloorToInt((d.horizontal ? d.x : d.y) / GridPx);   // ช่องกลางประตู (ตามแนว)
            int A(int t) => d.horizontal ? Cell(t, jj - 1) : Cell(jj - 1, t);
            int Bc(int t) => d.horizontal ? Cell(t, jj) : Cell(jj, t);
            bool Open(int t) => A(t) != Bc(t) && A(t) != 0 && Bc(t) != 0
                && !IsWall(A(t), Bc(t), d.horizontal ? (t + 0.5f) * GridPx : jj * GridPx, d.horizontal ? jj * GridPx : (t + 0.5f) * GridPx, d.horizontal);
            if (!Open(ci)) { Debug.LogWarning($"[พื้นที่] ประตูที่ ({d.x},{d.y}) ไม่ได้อยู่บนกำแพง — ข้าม"); continue; }
            int t0 = ci, t1 = ci;
            while (Open(t0 - 1)) t0--;
            while (Open(t1 + 1)) t1++;
            int a = A(ci), b = Bc(ci);
            float along0 = t0 * GridPx * S, along1 = (t1 + 1) * GridPx * S, line = jj * GridPx * S;
            float gap = along1 - along0, mid = (along0 + along1) * 0.5f;
            // ตำแหน่ง (ใต้ [GREYBOX]) จาก "ตามแนว" + "เส้นกำแพง" · แนวตั้ง: py เพิ่ม = z ลด
            Vector3 At(float y) => d.horizontal ? new Vector3(mid, y, -line) : new Vector3(line, y, -mid);
            Quaternion yaw = Quaternion.Euler(0f, d.horizontal ? 180f : 90f, 0f);   // FBX จาก Blender กลับด้าน → หมุน 180

            bool cellDoor = IsCellFront(names, a, b);
            if (cellDoor)
            {
                // ซี่เหล็กเหนือประตู (2.84 → เพดาน) + บานเปิดเข้าห้องขัง 75°
                GameObject top = Kit(kit, "Kit_CellBars_1m", At(DoorH), yaw, new Vector3(gap, (WallHeight - DoorH) / WallHeight, 1f), true);
                top.name = "CellBars_OverDoor";
                bool cellIsA = names[a - 1].StartsWith("Cell_");                    // a = ฝั่ง +z (แนวนอน)
                Vector3 hinge = d.horizontal ? new Vector3(along0 + 0.02f, 0f, -line) : new Vector3(line, 0f, -along0 - 0.02f);
                Quaternion open = Quaternion.Euler(0f, 180f + (cellIsA ? -75f : 75f), 0f);
                Kit(kit, "Kit_CellDoor_1m4", hinge, open, Vector3.one, true).name = "CellDoor_Open";
                continue;
            }

            // [2026-12-15 นา] ห้องทุกห้องมีบานประตูปิดไว้ (ไม่ล็อก) · ช่องทางเดินต่อทางเดิน = ไม่มีบาน
            string room = DoorRoomSide(names, a, b, out bool roomIsA);
            bool panel = room != null && gap <= 2.05f;
            bool framed = gap <= 1.8f || panel;
            float lintelBottom = framed ? DoorH + 0.14f : DoorH;
            Vector3 lsize = d.horizontal ? new Vector3(gap, WallHeight - lintelBottom, WallThick) : new Vector3(WallThick, WallHeight - lintelBottom, gap);
            Vector3 lc = At((WallHeight + lintelBottom) * 0.5f);
            GameObject lintel = WallPiece(walls, lc, lsize, names, a, b, d.horizontal, cap);
            lintel.name = $"Lintel_{names[a - 1]}|{names[b - 1]}";
            if (d.horizontal) southWalls.Add((lintel, a, jj * GridPx, t0 * GridPx, (t1 + 1) * GridPx));
            if (framed)
            {
                string model = gap < 1.5f ? "Kit_DoorFrame_1m4" : "Kit_DoorFrame_1m6";
                float w = gap < 1.5f ? 1.4f : 1.6f;
                Kit(kit, model, At(0f), yaw, new Vector3(gap / w, 1f, 1f), false).name = "DoorFrame";
                if (panel)
                {
                    float clear = gap - 2f * 0.08f * (gap / w) - 0.02f;          // ช่องในกรอบเหล็ก (เสากรอบ 8 ซม. ยืดตามสเกล)
                    Vector3 inward = d.horizontal ? new Vector3(0f, 0f, roomIsA ? 1f : -1f) : new Vector3(roomIsA ? -1f : 1f, 0f, 0f);
                    BuildDoorPanel(Child(root, "Doors"), room, At(0f), inward, clear, room == "Interrogation" || room == "Generator");
                }
            }
        }

        // ── บันไดไม้ขึ้นบ้าน: ขั้นแรกอยู่ปลายล่าง (ใต้) ของช่องบันได ขึ้นไปทางเหนือ ──
        Vector3 foot = PxToLocal(StairsPx.center.x, StairsPx.yMax, 0f) + new Vector3(0f, 0f, 0.05f);
        Kit(kit, "Kit_Stairs_Wood", foot, Quaternion.Euler(0f, 180f, 0f), Vector3.one, false).name = "Stairs_ToHouse";
        var block = new GameObject("Stairs_Blocker");            // กันเดินขึ้นบันได (ขึ้นด้วยการกดที่บันไดแทน)
        block.transform.SetParent(kit, false);
        block.transform.localPosition = foot + new Vector3(0f, WallHeight * 0.5f, 1.75f);
        block.AddComponent<BoxCollider>().size = new Vector3(2.6f, WallHeight, 3.4f);
        block.isStatic = true;

        // ── ซ่อนกำแพงฝั่งกล้อง: ใช้ RoomWallFade เดิมของบ้าน (ของปอ ไม่แก้โค้ด) · 1 ตัวต่อสี่เหลี่ยมในผัง ──
        // ผู้เล่นอยู่ในสี่เหลี่ยมไหน → กำแพงแนวนอนที่ขอบใต้ของสี่เหลี่ยมนั้น (ฝั่งกล้อง) หายไป แต่ยังบังแสง
        Transform fades = Child(root, "WallFade");
        int fi = 0;
        foreach (var r in Rects)
        {
            int rid = names.IndexOf(r.id) + 1;
            var list = new List<MeshRenderer>();
            foreach (var w in southWalls)
            {
                if (w.a != rid || Mathf.Abs(w.linePy - r.y1) > GridPx * 0.6f) continue;
                if (w.px1 <= r.x0 + 0.01f || w.px0 >= r.x1 - 0.01f) continue;
                MeshRenderer mr = w.go.GetComponent<MeshRenderer>();
                if (mr != null) list.Add(mr);
            }
            // ก้อนดำที่ติดใต้ห้องนี้ (ฝั่งกล้อง) บังเหมือนผนัง → ซ่อนพร้อมกัน
            foreach (var v in voidBlocks)
            {
                if (Mathf.Abs(v.py0 - Line(r.y1)) > GridPx * 0.6f) continue;
                if (v.px1 <= r.x0 + 0.01f || v.px0 >= r.x1 - 0.01f) continue;
                list.Add(v.go.GetComponent<MeshRenderer>());
            }
            if (list.Count == 0) continue;
            var t = new GameObject($"Fade_{r.id}_{fi++}") { layer = 2 };   // Ignore Raycast
            t.transform.SetParent(fades, false);
            t.transform.localPosition = PxToLocal((r.x0 + r.x1) * 0.5f, (r.y0 + r.y1) * 0.5f, 1.5f);
            BoxCollider tc = t.AddComponent<BoxCollider>();
            tc.isTrigger = true;
            tc.size = new Vector3((r.x1 - r.x0) * S, 3f, (r.y1 - r.y0) * S);
            t.AddComponent<RoomWallFade>().wallsToHide = list;
        }

        // ── เสา (แบบชั้น 1): มุม/จุดชนกำแพง · ขอบประตู · แทรกบนกำแพงยาว ──
        BuildPillars(Child(root, "Pillars"), segs);

        // ── หมอกดำปิดห้อง แบบชั้น 1 ──
        BuildRoomCovers(Child(root, "RoomCover"), roomPieces);

        // ── ไฟ: โคมห้อยวงแสงส้ม (Spot ส่องลง) ทุก ~7 ม. · คุมด้วย WorldLighting ของใต้ดินเอง (โลก PTSD ใช้ได้เหมือนบ้าน) ──
        BuildLamps(lights, names, Cell);

        // ── ของประกอบทีละห้อง (ธีมตาม BASEMENT_PLAN 3.2) ──
        BuildProps(Child(root, "Props"));
    }

    // ═════════════════ ของประกอบ ═════════════════
    // หมุน (yaw): 180 = หน้าหันลงใต้ (หากล้อง/หลังชิดผนังเหนือ) · 0 = หันขึ้นเหนือ · 90 = หันตะวันออก · 270 = หันตะวันตก
    // ทั้งของ Kit (Prop_*) และเฟอร์นิเจอร์บ้าน (Furn_*) หน้า = +Z ในโมเดล
    private const float PropScale = 1.25f;                  // เท่าเฟอร์นิเจอร์บ้าน
    private const string FurnFolder = "Assets/Prefab/Furniture";
    private static float M(float meters) => meters / S;     // เมตร → px ของผัง
    private const float HalfWall = 0.15f;
    /// <summary>เส้นในผัง (px) → เส้นผนังจริง (ช่องตารางนับเป็นของห้องเมื่อจุดกลางช่องอยู่ในสี่เหลี่ยม)</summary>
    private static float Line(float v) => Mathf.Ceil(v / GridPx - 0.5f) * GridPx;

    private static GameObject Prop(Transform p, string model, float px, float py, float yaw, bool collider = true, float y = 0f)
        => Kit(p, model, PxToLocal(px, py, y), Quaternion.Euler(0f, yaw, 0f), Vector3.one * PropScale, collider);

    private static GameObject Furn(Transform p, string prefab, float px, float py, float yaw)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{FurnFolder}/{prefab}.prefab");
        if (src == null) { Debug.LogError($"[พื้นที่] ไม่เจอพรีแฟบ {prefab}"); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
        go.transform.SetParent(p, false);
        go.transform.localPosition = PxToLocal(px, py);
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = Vector3.one * PropScale;
        foreach (Transform t in go.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
        return go;
    }

    /// <summary>ท่อเดินตามผนังเหนือ จาก px0 ถึง px1 (ยืดแกน X · ไม่ยืดแกนสูง ไม่งั้นทะลุเพดาน)</summary>
    private static void PipesNorth(Transform p, float px0, float px1, float wallPy)
    {
        float len = (px1 - px0) * S;
        Kit(p, "Prop_WallPipes_2m", PxToLocal((px0 + px1) * 0.5f, Line(wallPy) + M(HalfWall + 0.2f)), Quaternion.Euler(0f, 180f, 0f),
            new Vector3(len / 2f, 1f, PropScale), false).name = "WallPipes";
    }

    private static void BuildProps(Transform p)
    {
        // ระยะจากผนังถึงจุดกลางของ (ตามความลึกของชิ้น × 1.25)
        // (ผนังจริงอยู่บนเส้นตาราง 0.25 ม. ไม่ใช่เส้นในผังเป๊ะ → ปัดก่อน)
        float NorthOf(float wallPy, float depth) => Line(wallPy) + M(HalfWall + depth * PropScale * 0.5f + 0.1f);
        float SouthOf(float wallPy, float depth) => Line(wallPy) - M(HalfWall + depth * PropScale * 0.5f + 0.1f);
        float WestOf(float wallPx, float depth) => Line(wallPx) + M(HalfWall + depth * PropScale * 0.5f + 0.1f);
        float EastOf(float wallPx, float depth) => Line(wallPx) - M(HalfWall + depth * PropScale * 0.5f + 0.1f);
        const float Crate = 0.8f * 1.25f;

        // (ผัง v2 2026-12-15 · ธีมห้อง A–D ชั่วคราว รอฝ่ายเนื้อเรื่อง)
        // ── ห้อง A (บนซ้าย): ห้องช่าง · ประตูใต้ x378 · ประตูซ้าย y139 ──
        Prop(p, "Prop_Workbench", 340, NorthOf(84, 0.8f), 180f);
        Furn(p, "Furn_Shelf_Steel", 395, NorthOf(84, 0.45f), 180f);
        Furn(p, "Furn_Shelf_Steel", 395 + M(1.55f), NorthOf(84, 0.45f), 180f);
        float ax = EastOf(457, 0.8f);
        Prop(p, "Prop_Crate", ax, 150, 0f);
        Prop(p, "Prop_Crate", ax, 150 + M(Crate + 0.05f), 8f);
        Prop(p, "Prop_Crate_Small", ax, 150, -12f, true, Crate);
        Prop(p, "Prop_Barrel", WestOf(302, 0.6f), 185, 0f);
        Furn(p, "Furn_Table_Normal", 380, 150, 0f);
        Furn(p, "Furn_Chair", 380, 150 - M(0.9f), 180f);
        Prop(p, "Prop_Chair_Metal", 345, 165, 110f);

        // ── ห้อง B (บนกลาง): ห้องเอกสาร · ประตูใต้ x560 ──
        Furn(p, "Furn_Cabinet_Drawers", 505, NorthOf(117, 0.5f), 180f);
        Furn(p, "Furn_Cabinet_Drawers", 505 + M(1.55f), NorthOf(117, 0.5f), 180f);
        Furn(p, "Furn_Shelf_Steel", 600, NorthOf(117, 0.45f), 180f);
        Furn(p, "Furn_Desk_Office", 540, 165, 180f);
        Furn(p, "Furn_Chair_Work", 540, 165 - M(1.1f), 180f);
        Furn(p, "Furn_Shelf_Steel", WestOf(486, 0.45f), 170, 90f);
        Prop(p, "Prop_Crate_Small", EastOf(630, 0.55f), 190, -10f);

        // ── ห้อง C (กลางซ้าย): ห้องเก็บของ · ประตูบน x179 ──
        Furn(p, "Furn_Shelf_Steel", 112, NorthOf(354, 0.45f), 180f);
        Furn(p, "Furn_Cabinet_Storage", 235, NorthOf(354, 0.54f), 180f);
        Furn(p, "Furn_Shelf_Steel", 235 + M(1.65f), NorthOf(354, 0.45f), 180f);
        float cx = WestOf(92, 0.8f);
        Prop(p, "Prop_Crate", cx, 405, 0f);
        Prop(p, "Prop_Crate", cx + M(Crate + 0.05f), 405, -6f);
        Prop(p, "Prop_Crate", cx, 405 + M(Crate + 0.05f), 4f);
        Prop(p, "Prop_Crate_Small", cx, 405, 20f, true, Crate);
        Prop(p, "Prop_Barrel", 240, 430, 0f);
        Prop(p, "Prop_Barrel", 240 + M(0.8f), 430, 50f);
        Prop(p, "Prop_Barrel", 240 + M(0.4f), 430 + M(0.7f), 20f);

        // ── ห้อง D (กลาง): โรงอาหาร · ประตูบน x450 · ประตูล่าง x452 ──
        Furn(p, "Furn_Counter_Kitchen", 385, NorthOf(356, 0.64f), 180f);
        Furn(p, "Furn_Fridge_Old", 385 + M(1.22f * PropScale + 0.4f), NorthOf(356, 0.75f), 180f);
        Furn(p, "Furn_Table_Long", 470, 420, 0f);
        foreach (float dx in new[] { -0.9f, 0.9f })
        {
            Furn(p, "Furn_Chair_Dining", 470 + M(dx), 420 - M(1.05f), 180f);
            Furn(p, "Furn_Chair_Dining", 470 + M(dx), 420 + M(1.05f), 0f);
        }
        Furn(p, "Furn_Table_Normal", 395, 440, 0f);
        Furn(p, "Furn_Chair_Dining", 395, 440 - M(0.95f), 180f);
        Furn(p, "Furn_Chair_Dining", 395 + M(0.3f), 440 + M(1.0f), 20f);
        Prop(p, "Prop_Crate_Small", EastOf(541, 0.55f), 380, 15f);

        // ── ห้องเล็กใต้ทางเข้า: ลัง + ถัง ชิดปลายขวา ──
        Prop(p, "Prop_Crate", EastOf(1123, 0.8f) - M(1.6f), 327, 0f);      // หลบวงบานประตู (เปิดเข้ามา 1.3 ม.)
        Prop(p, "Prop_Crate_Small", EastOf(1123, 0.8f) - M(1.6f), 327, 12f, true, Crate);
        Prop(p, "Prop_Barrel", WestOf(1016, 0.6f), 327, 0f);

        // ── ห้องสังเกตการณ์ (ตัว L รอบห้องสอบสวน): บอร์ดหลักฐานผนังขวา ──
        Prop(p, "Prop_EvidenceBoard", Line(930) - M(HalfWall + 0.08f), 160, 270f, false);   // หลบเสากลางผนัง
        Furn(p, "Furn_Cabinet_Drawers", 812, NorthOf(217, 0.5f), 180f);   // ช่วงล่าง (เดิมบังประตูห้องสอบสวนมุมขวาบน)
        Furn(p, "Furn_Chair_Work", 905, 215, 80f);

        // ── ห้องสอบสวน: โต๊ะเหล็กกลางแสง + เก้าอี้แดง 2 ตัว ──
        Prop(p, "Prop_Table_Metal", 842, 170, 0f);
        Prop(p, "Prop_Chair_Metal", 842, 170 - M(0.95f), 180f);
        Prop(p, "Prop_Chair_Metal", 844, 170 + M(1.0f), -15f);
        Prop(p, "Prop_Bucket", 808, 140, 0f);

        // ── ห้องขัง: ฟูกชิดผนังหลัง + ถัง (ห้อง 3 ว่าง · ห้อง 7 มีลัง) ──
        (float x0, float x1)[] cols = { (770, 821), (821, 872), (872, 924), (924, 975) };
        for (int i = 0; i < 4; i++)
        {
            var c = cols[i];
            float mx = Line(c.x0) + M(HalfWall + 0.95f * PropScale + 0.12f);
            float bx = Line(c.x1) - M(HalfWall + 0.35f);
            if (i != 2)
            {   // ห้อง 1–4: ผนังหลัง = เหนือ (y 366)
                Prop(p, "Prop_Mattress", mx, NorthOf(366, 0.8f), i == 1 ? 6f : 0f);
                Prop(p, "Prop_Bucket", bx, Line(366) + M(HalfWall + 0.35f), 0f);
            }
            // ห้อง 5–8: ผนังหลัง = ใต้ (y 519)
            if (i == 2) { Prop(p, "Prop_Crate_Small", bx - M(0.3f), Line(519) - M(HalfWall + 0.7f), 25f); continue; }
            Prop(p, "Prop_Mattress", mx, SouthOf(519, 0.8f), 0f);
            if (i != 0) Prop(p, "Prop_Bucket", bx, Line(519) - M(HalfWall + 0.35f), 0f);
        }

        // ── ห้องปั่นไฟ (ชิ้นเด่น) · ประตูบน x417 ──
        Prop(p, "Prop_Generator", 505, Line(649) + M(HalfWall + 1.2f), 180f);
        Prop(p, "Prop_ElectricPanel", 340, Line(649) + M(HalfWall + 0.27f), 180f, false);
        PipesNorth(p, 440, 570, 649);
        Prop(p, "Prop_Barrel", WestOf(310, 0.8f), 725, 0f);
        Prop(p, "Prop_Barrel", WestOf(310, 0.8f) + M(0.75f), 732, 70f);
        Prop(p, "Prop_Barrel", WestOf(310, 0.8f), 725 - M(0.75f), 30f);
        Prop(p, "Prop_Barrel", EastOf(573, 0.6f), 720, 10f);              // หลบเสากลางผนัง (~y704)
        Prop(p, "Prop_Crate", EastOf(573, 0.8f), 720 + M(1.1f), 0f);
        Prop(p, "Prop_Bucket", 440, 735, 0f);

        // ── ทางเดิน: ท่อตามผนังเหนือ (เว้นช่องเปิด) + ของวางประปราย ──
        PipesNorth(p, 250, 354, 253);
        PipesNorth(p, 402, 533, 253);
        PipesNorth(p, 584, 698, 253);
        PipesNorth(p, 976, 1120, 253);
        PipesNorth(p, 750, 973, 84);
        Prop(p, "Prop_Barrel", WestOf(53, 0.6f), 283, 0f);
        Prop(p, "Prop_Crate", 124, NorthOf(39, 0.8f), 0f);                     // ทางตันซ้ายบน
        Prop(p, "Prop_Crate_Small", 124, NorthOf(39, 0.8f), -15f, true, Crate);
        Prop(p, "Prop_Bucket", 214, 605, 0f);                                   // ทางตันใต้ทางเดินล่าง
        Prop(p, "Prop_Barrel", 995, 560, 0f);                                   // ทางตันข้างห้องขัง
        Prop(p, "Prop_Crate", 640, NorthOf(253, 0.8f), 0f);
        Prop(p, "Prop_Crate", 640 + M(Crate + 0.05f), NorthOf(253, 0.8f), 7f);
        Prop(p, "Prop_Bucket", 600, 505, 0f);
    }

    /// <summary>
    /// [2026-12-15] หมอกดำปิดห้อง — ใช้ของชั้น 1 ตรงๆ: กล่อง Cube + Mat_BoxBlur (เบลอ+มืด ขอบนุ่ม) คุมด้วย RoomFader (ของปอ ไม่แก้โค้ด)
    /// อยู่นอกห้อง = เห็นห้องเป็นก้อนมืดเบลอ · เดินเข้าห้อง = ค่อยๆ จางหาย · ทางเดิน/ทางเดินคุกไม่ปิด
    /// 1 ห้อง = 1 RoomFader · Trigger = กรอบรวมของห้อง (ห้องสังเกตการณ์ตัว L กรอบจะทับห้องสอบสวนด้วย — อยู่ในห้องสอบสวนก็เห็นทั้งคู่ ตั้งใจ)
    /// </summary>
    private static void BuildRoomCovers(Transform parent, Dictionary<string, List<Rect>> pieces)
    {
        Material blur = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Mat_BoxBlur.mat");
        if (blur == null) { Debug.LogError("[พื้นที่] ไม่เจอ Mat_BoxBlur (หมอกดำของชั้น 1) — ข้ามหมอกปิดห้อง"); return; }
        foreach (var kv in pieces)
        {
            string id = kv.Key;
            bool room = id.StartsWith("Room_") || id.StartsWith("Cell_") || id == "Observation" || id == "Interrogation" || id == "Generator";
            if (!room) continue;

            var holder = new GameObject($"Cover_{id}") { layer = 2 };   // Ignore Raycast
            holder.transform.SetParent(parent, false);
            var fader = holder.AddComponent<RoomFader>();
            fader.blurPlanes = new List<MeshRenderer>();

            Rect all = kv.Value[0];
            foreach (Rect r in kv.Value)
            {
                all = Rect.MinMaxRect(Mathf.Min(all.xMin, r.xMin), Mathf.Min(all.yMin, r.yMin), Mathf.Max(all.xMax, r.xMax), Mathf.Max(all.yMax, r.yMax));
                // กล่องเบลอ: ในห้องพอดีผิวกำแพง · สูง 0.05 → 3.65 แบบชั้น 1
                GameObject box = Box(holder.transform, "BOXBlur", PxToLocal(r.center.x, r.center.y, 1.85f),
                    new Vector3(r.width * S - WallThick, 3.6f, r.height * S - WallThick), blur, false);
                box.layer = 2;
                box.isStatic = false;
                MeshRenderer mr = box.GetComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                fader.blurPlanes.Add(mr);
            }

            holder.transform.localPosition = PxToLocal(all.center.x, all.center.y, 1.5f);
            foreach (Transform c in holder.transform) c.localPosition -= holder.transform.localPosition;
            BoxCollider tc = holder.AddComponent<BoxCollider>();
            tc.isTrigger = true;
            tc.size = new Vector3(all.width * S - WallThick, 3f, all.height * S - WallThick);
        }
    }

    // ═════════════════ เสา ═════════════════
    private const float PillarW = 0.5f;          // กว้าง/ลึก (กำแพงหนา 0.3 → นูนออกข้างละ 0.1)
    private const float PillarH = WallHeight + 0.3f;   // โผล่พ้นกำแพง 0.3 ม. แบบชั้น 1
    private const float PillarGap = 4f;          // กำแพงยาวเกิน 6 ม. แทรกเสาทุก ~4 ม.
    private const float JambGap = 0.15f;         // ขอบประตู: เว้นให้กรอบเหล็ก (กินเข้ากำแพงข้างละ 0.14)

    /// <summary>
    /// [2026-12-15] เสาเหมือนชั้น 1 — บอกขนาดห้องให้ผู้เล่นเห็น
    /// ไม่อยู่ใน RoomWallFade (ไม่หายพร้อมกำแพง) · เลเยอร์ Wall + ตัวชน → CameraObstacleFader ของกล้องทำให้จางเองเฉพาะตอนเสาบังตัวผู้เล่น (เหมือนบ้าน)
    /// จุดวาง: ปลายกำแพงทุกท่อน — ชนกำแพงอื่น (มุม/T/กากบาท) = เสาตรงจุดนั้น · ปลายลอย (ขอบประตู) = ถอยเข้าในกำแพงครึ่งเสา ไม่กินช่องประตู
    /// </summary>
    private static void BuildPillars(Transform parent, List<(Vector2 p0, Vector2 p1)> segs)
    {
        Material mat = TexMat("Basement_Pillar", "BP_Concrete");
        var placed = new List<Vector2>();
        const float eps = 0.05f;

        bool OnSeg(Vector2 q, (Vector2 p0, Vector2 p1) sg)
        {
            Vector2 a = sg.p0, b = sg.p1;
            if (Mathf.Abs(a.x - b.x) < eps) return Mathf.Abs(q.x - a.x) < eps && q.y <= Mathf.Max(a.y, b.y) + eps && q.y >= Mathf.Min(a.y, b.y) - eps;
            return Mathf.Abs(q.y - a.y) < eps && q.x <= Mathf.Max(a.x, b.x) + eps && q.x >= Mathf.Min(a.x, b.x) - eps;
        }
        // minGap = ห่างจากเสาที่วางแล้วอย่างน้อยเท่านี้ (กันเสาเบิ้ล)
        void Put(Vector2 q, bool junction, float minGap)
        {
            foreach (Vector2 o in placed) if ((o - q).sqrMagnitude < minGap * minGap) return;
            // ประตูในผนังแคบ: เสามุมที่ชิดช่องประตูจะเบียดกรอบเหล็ก → ไม่วาง
            if (junction) foreach (var d in Doors)
            {
                float line = Line(d.horizontal ? d.y : d.x) * S, mid = (d.horizontal ? d.x : d.y) * S;
                float across = d.horizontal ? Mathf.Abs(q.y + line) : Mathf.Abs(q.x - line);
                float along = d.horizontal ? Mathf.Abs(q.x - mid) : Mathf.Abs(-q.y - mid);
                if (across < 0.2f && along < d.width * 0.5f + 0.14f + PillarW * 0.5f - 0.02f) return;
            }
            placed.Add(q);
            PillarBox(parent, new Vector3(q.x, PillarH * 0.5f, q.y), mat);
        }

        // แยกเป็น 3 รอบ: มุม/จุดชน ก่อน (สำคัญสุด) → ขอบประตู → แทรกกลางกำแพง
        // [2026-12-15 นาเจอ] มุมห้องติดประตู = เสามุม + เสาขอบประตูห่างกันไม่ถึงเมตร ดูเบิ้ล → ขอบประตูที่มีเสามุมใกล้ (< 1.1 ม.) ใช้เสามุมแทน
        var jambs = new List<Vector2>();
        var mids = new List<Vector2>();
        for (int k = 0; k < segs.Count; k++)
        {
            var sg = segs[k];
            float len = (sg.p1 - sg.p0).magnitude;
            Vector2 dir = (sg.p1 - sg.p0) / Mathf.Max(len, 1e-4f);
            foreach (int e in new[] { 0, 1 })
            {
                Vector2 q = e == 0 ? sg.p0 : sg.p1;
                bool joined = false;
                for (int m = 0; m < segs.Count && !joined; m++) if (m != k && OnSeg(q, segs[m])) joined = true;
                if (joined) Put(q, true, 0.35f);
                else if (len >= PillarW + JambGap) jambs.Add(q + (e == 0 ? dir : -dir) * (PillarW * 0.5f + JambGap));
            }
            if (len > 6f)
            {
                int n = Mathf.RoundToInt(len / PillarGap);
                for (int t = 1; t < n; t++) mids.Add(Vector2.Lerp(sg.p0, sg.p1, t / (float)n));
            }
        }
        foreach (Vector2 q in jambs) Put(q, false, 1.1f);
        foreach (Vector2 q in mids) Put(q, true, 1.6f);
    }

    /// <summary>กล่องเสา: ลายต่อหน้า (u 0→1 ทั้งหน้า · v = สูง/4 ม. แถวล่าง = พื้น) · หน้าบนใช้แถวบนสุดของลาย (สีหัวเสา) · วัสดุเดียว (ให้กล้องเฟดได้ทั้งต้น)</summary>
    private static void PillarBox(Transform parent, Vector3 center, Material mat)
    {
        var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
        Vector3 h = new Vector3(PillarW, PillarH, PillarW) * 0.5f;
        float vTop = PillarH / WallTile;
        foreach (Vector3 n in FaceNormals)
        {
            if (n.y < -0.5f) continue;                      // ไม่มีหน้าล่าง
            Vector3 up = Mathf.Abs(n.y) > 0.5f ? Vector3.forward : Vector3.up;
            Vector3 right = Vector3.Cross(up, -n);
            Vector3 c = Vector3.Scale(n, h), r = right * Mathf.Abs(Vector3.Dot(Vector3.Scale(right, h), right)), u = up * Mathf.Abs(Vector3.Dot(Vector3.Scale(up, h), up));
            int bi = verts.Count;
            Vector3[] q = { c - r - u, c - r + u, c + r + u, c + r - u };
            Vector2[] uv = n.y > 0.5f
                ? new[] { new Vector2(0.1f, 0.985f), new Vector2(0.1f, 0.995f), new Vector2(0.9f, 0.995f), new Vector2(0.9f, 0.985f) }   // หัวเสา
                : new[] { new Vector2(0f, 0f), new Vector2(0f, vTop), new Vector2(1f, vTop), new Vector2(1f, 0f) };
            for (int t = 0; t < 4; t++) { verts.Add(q[t]); norms.Add(n); uvs.Add(uv[t]); }
            tris.AddRange(new[] { bi, bi + 1, bi + 2, bi, bi + 2, bi + 3 });
        }
        var mesh = new Mesh { name = "Pillar" };
        mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
        mesh.RecalculateTangents(); mesh.RecalculateBounds();
        var go = new GameObject("Pillar") { layer = 6 };   // Wall → กล้องเฟดเมื่อบังผู้เล่น
        go.transform.SetParent(parent, false);
        go.transform.localPosition = center;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        go.AddComponent<BoxCollider>().size = h * 2f;
        go.isStatic = true;
    }

    private const float LampSpacing = 7f;

    private static void BuildLamps(Transform lights, List<string> names, System.Func<int, int, int> cell)
    {
        Material glow = GlowMat();
        var placed = new List<Vector3>();
        int k = 0;
        foreach (var r in Rects)
        {
            if (r.id.StartsWith("Cell_")) continue;                // ห้องขังมืด — แสงจากทางเดินคุกลอดซี่เข้าไป
            float w = (r.x1 - r.x0) * S, h = (r.y1 - r.y0) * S;
            int nx = Mathf.Max(1, Mathf.RoundToInt(w / LampSpacing)), nz = Mathf.Max(1, Mathf.RoundToInt(h / LampSpacing));
            int rid = names.IndexOf(r.id) + 1;
            for (int ix = 0; ix < nx; ix++)
            for (int iz = 0; iz < nz; iz++)
            {
                float px = r.x0 + (ix + 0.5f) * (r.x1 - r.x0) / nx, py = r.y0 + (iz + 0.5f) * (r.y1 - r.y0) / nz;
                if (cell(Mathf.FloorToInt(px / GridPx), Mathf.FloorToInt(py / GridPx)) != rid) continue;   // ตกไปห้องอื่น (เช่น ห้องสอบสวนในห้องสังเกตการณ์)
                Vector3 pos = PxToLocal(px, py, WallHeight);
                bool near = false;
                foreach (Vector3 q in placed) if ((q - pos).sqrMagnitude < 4f * 4f) { near = true; break; }
                if (near) continue;                                // ทางเดินที่ซ้อนกัน ไม่วางชิดกัน
                placed.Add(pos);

                var lamp = new GameObject($"Lamp_{r.id}_{k++}");
                lamp.transform.SetParent(lights, false);
                lamp.transform.localPosition = pos;
                Kit(lamp.transform, "Kit_Lamp_Shade", Vector3.zero, Quaternion.Euler(0f, 180f, 0f), Vector3.one, false);
                GameObject bulb = Kit(lamp.transform, "Kit_Lamp_Bulb", Vector3.zero, Quaternion.Euler(0f, 180f, 0f), Vector3.one, false);
                MeshRenderer bulbR = bulb.GetComponentInChildren<MeshRenderer>();
                bulbR.sharedMaterial = glow;
                foreach (MeshRenderer mr in lamp.GetComponentsInChildren<MeshRenderer>()) mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                var lgo = new GameObject("Lamp_Light");
                lgo.transform.SetParent(lamp.transform, false);
                lgo.transform.localPosition = new Vector3(0f, -0.76f, 0f);
                lgo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // ส่องลง
                Light l = lgo.AddComponent<Light>();
                l.type = LightType.Spot;
                l.spotAngle = 120f;
                l.innerSpotAngle = 55f;
                l.range = 7f;
                l.intensity = 9f;
                l.color = new Color(1f, 0.7f, 0.42f);
                l.shadows = LightShadows.Soft;
                l.shadowBias = 0.01f;
                l.shadowNormalBias = 0.05f;
                lgo.AddComponent<WorldLamp>().glowVisual = bulbR;
            }
        }

        // ตัวคุมแสงของใต้ดิน (แสงรอบตัวมืดกว่าบ้าน · ไม่มีแสงจันทร์)
        WorldLighting wl = lights.gameObject.AddComponent<WorldLighting>();
        var so = new SerializedObject(wl);
        so.FindProperty("lampsRoot").objectReferenceValue = lights;
        so.FindProperty("findPlayerAsShadowFocus").boolValue = true;
        so.FindProperty("real.ambient").colorValue = new Color(0.2f, 0.19f, 0.19f);
        so.FindProperty("ptsd.ambient").colorValue = new Color(0.1f, 0.075f, 0.085f);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>วัสดุหลอดเรืองแสง — สำเนาของ Furniture_Glow_MAT (ของบ้าน) แยกไฟล์ แก้ฝั่งใต้ดินไม่กระทบบ้าน</summary>
    private static Material GlowMat()
    {
        string path = $"{MatFolder}/Basement_LampGlow.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        if (!AssetDatabase.CopyAsset("Assets/Art/Furniture/Furniture_Glow_MAT.mat", path))
            return GetMat("Basement_LampGlow", new Color(1f, 0.8f, 0.55f));
        return AssetDatabase.LoadAssetAtPath<Material>(path);
    }

    /// <summary>
    /// ขอบเขตกล้อง (AreaCameraBounds) = พื้นที่ที่ผู้เล่นเดินได้ เลื่อนตามระยะกล้องของ VCam_Player (กล้องอยู่หลัง/บนผู้เล่น)
    /// ไม่มีกล่องนี้ = กล้องติดขอบบ้าน (บั๊ก 2026-12-14)
    /// </summary>
    private static void BuildCameraBounds(Transform root)
    {
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        foreach (var r in Rects) { x0 = Mathf.Min(x0, r.x0); y0 = Mathf.Min(y0, r.y0); x1 = Mathf.Max(x1, r.x1); y1 = Mathf.Max(y1, r.y1); }
        Vector3 a = PxToLocal(x0, y1), b = PxToLocal(x1, y0);   // มุมล่างซ้าย / บนขวา (z ของรูปกลับด้าน)

        // ระยะกล้องจากจุดเล็ง (ใช้ค่าของกล้องผู้เล่นในซีนหลัก) · หาไม่เจอ = กล้องสูง 22 ถอยหลัง 18 (ค่าที่บ้านใช้อยู่)
        Vector3 offset = new Vector3(0f, 22f, -18f);
        foreach (var f in Object.FindObjectsByType<Unity.Cinemachine.CinemachineFollow>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (f.name != "VCam_Player") continue;
            offset = f.FollowOffset;
            break;
        }

        float pad = 2f;
        Vector3 min = new Vector3(Mathf.Min(a.x, b.x) + offset.x - pad, -0.5f, Mathf.Min(a.z, b.z) + offset.z - pad);
        Vector3 max = new Vector3(Mathf.Max(a.x, b.x) + offset.x + pad, Mathf.Max(offset.y, 4f) + 2f, Mathf.Max(a.z, b.z) + offset.z + pad);

        var go = new GameObject("CameraBounds") { layer = 2 };   // Ignore Raycast เหมือนของบ้าน
        go.transform.SetParent(root, false);
        BoxCollider box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = (min + max) * 0.5f;
        box.size = max - min;
        go.AddComponent<AreaCameraBounds>();
    }

    // ═════════════════ ลายตามห้อง ═════════════════

    private enum Style { Concrete, Brick, Tile }
    private const string TexFolder = "Assets/Map/Basement/Textures";
    private const float WallTile = 4f;    // ลายผนัง 128px = 4 ม. (32 px/ม. ตั้งแต่ 2026-12-15)
    private const float FloorTile = 2f;   // ลายพื้น 64px = 2 ม.

    /// <summary>ห้องไหนใช้ลายอะไร (นาเลือก "ผสมตามห้อง" 2026-12-14) · ห้องใหม่ที่ไม่อยู่ในนี้ = ปูน</summary>
    private static Style StyleOf(string region)
    {
        if (region.StartsWith("Room_")) return Style.Brick;                    // ห้อง A–D
        if (region == "Jail" || region.StartsWith("Cell_") || region == "Interrogation" || region == "Observation") return Style.Tile;
        return Style.Concrete;                                                  // ทางเดิน · ห้องปั่นไฟ
    }

    private static Material WallMat(Style s) => TexMat("Basement_Wall_" + s, "BW_" + s);
    private static Material FloorMat(Style s) => TexMat("Basement_Floor_" + s, "BF_" + (s == Style.Brick ? "Terrazzo" : s.ToString()));
    private static Material CapMat() => GetMat("Basement_WallCap", new Color(0.085f, 0.085f, 0.085f));
    /// <summary>ผิวบนแท่นเตี้ยตอนก้อนดำถูกซ่อน — เทาปูนเข้ม ให้ดูเป็น "เนื้อปูนตันที่โดนตัด" ไม่ใช่ช่องว่าง</summary>
    private static Material CutMat() => GetMat("Basement_VoidCut", new Color(0.2f, 0.2f, 0.19f));

    private static Material TexMat(string matName, string texName)
    {
        string path = $"{MatFolder}/{matName}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        Texture2D tex = ImportTexture($"{TexFolder}/{texName}.png");
        if (m == null)
        {
            m = GetMat(matName, Color.white);
        }
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        m.mainTexture = tex;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.05f);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>ตั้งค่านำเข้าเหมือนผนังบ้าน (พิกเซลคม ไม่บีบอัด ไม่ mipmap) แต่ "วนซ้ำ" เพราะลายต่อกันยาว</summary>
    private static Texture2D ImportTexture(string path)
    {
        var imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp == null) { Debug.LogError($"[พื้นที่] ไม่เจอลาย {path}"); return null; }
        if (imp.filterMode != FilterMode.Point || imp.mipmapEnabled || imp.wrapMode != TextureWrapMode.Repeat
            || imp.textureCompression != TextureImporterCompression.Uncompressed)
        {
            imp.textureType = TextureImporterType.Default;
            imp.filterMode = FilterMode.Point;
            imp.mipmapEnabled = false;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    /// <summary>
    /// กำแพง 1 ท่อน: ด้านที่หันเข้าห้อง a ใช้ลายห้อง a · ด้านห้อง b ใช้ลายห้อง b · บน/ปลาย = สีทึบเข้ม
    /// horizontal: a = ฝั่ง +z · b = ฝั่ง -z  |  แนวตั้ง: a = ฝั่ง -x · b = ฝั่ง +x · (0 = ว่าง → ใช้ลายฝั่งตรงข้าม)
    /// </summary>
    private static GameObject WallPiece(Transform parent, Vector3 center, Vector3 size, List<string> names, int a, int b, bool horizontal, Material cap)
    {
        if (a > 0 && b > 0 && IsCellFront(names, a, b))
        {
            // หน้าห้องขัง = ซี่เหล็กแทนกำแพง (มองทะลุได้) · โมดูล 1 ม. ยืดให้พอดี + ตัวชนกล่องเดียวทั้งท่อน
            float len = horizontal ? size.x : size.z;
            int n = Mathf.Max(1, Mathf.RoundToInt(len));
            var holder = new GameObject($"CellBars_{names[a - 1]}|{names[b - 1]}");
            holder.transform.SetParent(parent, false);
            holder.transform.localPosition = new Vector3(center.x, 0f, center.z);
            holder.AddComponent<BoxCollider>().center = new Vector3(0f, WallHeight * 0.5f, 0f);
            holder.GetComponent<BoxCollider>().size = horizontal ? new Vector3(len, WallHeight, 0.12f) : new Vector3(0.12f, WallHeight, len);
            holder.isStatic = true;
            Quaternion yaw = Quaternion.Euler(0f, horizontal ? 180f : 90f, 0f);
            for (int k = 0; k < n; k++)
            {
                float off = -len * 0.5f + (k + 0.5f) * len / n;
                Vector3 p = horizontal ? new Vector3(off, 0f, 0f) : new Vector3(0f, 0f, off);
                Kit(holder.transform, "Kit_CellBars_1m", p, yaw, new Vector3(len / n, 1f, 1f), false);
            }
            return holder;
        }
        Style sa = a > 0 ? StyleOf(names[a - 1]) : StyleOf(names[b - 1]);
        Style sb = b > 0 ? StyleOf(names[b - 1]) : sa;
        Vector3 nA = horizontal ? Vector3.forward : Vector3.left;
        Vector3 nB = -nA;
        var mats = new[] { WallMat(sa), WallMat(sb), cap };
        string label = $"Wall_{(a > 0 ? names[a - 1] : "out")}|{(b > 0 ? names[b - 1] : "out")}";
        System.Func<Vector3, int> face = n => n == nA ? 0 : n == nB ? 1 : 2;

        // [2026-12-15] แยกฐานล่าง (บัว) ออกจากตัวกำแพง แบบชั้น 1 — ตอนซ่อนกำแพงฝั่งกล้อง ซ่อนแค่ชิ้นบน
        // ฐานยังเห็นเป็นเส้นบนพื้น ผู้เล่นรู้ว่าตรงนี้คือกำแพง ไม่ใช่ทางเปิด · คานเหนือประตู (ไม่แตะพื้น) ไม่ต้องแยก
        float bottom = center.y - size.y * 0.5f;
        if (bottom > 0.01f || size.y <= BaseH + 0.01f)
            return TexturedBox(parent, label, center, size, mats, face, WallTile);

        float top = center.y + size.y * 0.5f;
        TexturedBox(parent, label + "_Base", new Vector3(center.x, bottom + BaseH * 0.5f, center.z),
            new Vector3(size.x, BaseH, size.z), mats, face, WallTile);
        return TexturedBox(parent, label, new Vector3(center.x, (BaseH + top) * 0.5f, center.z),
            new Vector3(size.x, top - BaseH - bottom, size.z), mats, face, WallTile);   // ← ชิ้นนี้ที่ถูกซ่อน
    }

    /// <summary>ความสูงฐานกำแพง = บัวล่างที่วาดในลายผนัง (13px ที่ 32 px/ม. ≈ 0.4 ม.) · ลายต่อกันพอดีเพราะ UV คิดจากตำแหน่งจริง</summary>
    private const float BaseH = 0.4f;

    private const float DoorH = 2.84f;
    private const string KitFolder = "Assets/Map/Basement/Kit";

    /// <summary>ห้องขัง ↔ ทางเดินคุก = หน้าห้องขัง (ซี่เหล็ก)</summary>
    private static bool IsCellFront(List<string> names, int a, int b)
    {
        string na = names[a - 1], nb = names[b - 1];
        return (na.StartsWith("Cell_") && nb == "Jail") || (nb.StartsWith("Cell_") && na == "Jail");
    }

    /// <summary>ประตูนี้เปิดเข้าห้องไหน (null = ทางเดินต่อทางเดิน ไม่ใส่บาน) · ห้องติดห้อง → ห้องสำคัญ (สอบสวน/ปั่นไฟ) ก่อน</summary>
    private static string DoorRoomSide(List<string> names, int a, int b, out bool roomIsA)
    {
        string na = names[a - 1], nb = names[b - 1];
        bool IsRoom(string n) => !n.StartsWith("Hallway") && n != "Jail" && !n.StartsWith("Cell_");
        bool Heavy(string n) => n == "Interrogation" || n == "Generator";
        roomIsA = IsRoom(na) && (!IsRoom(nb) || Heavy(na) || !Heavy(nb) && string.CompareOrdinal(na, nb) < 0);
        if (roomIsA) return na;
        return IsRoom(nb) ? nb : null;
    }

    private const string DoorAnimFolder = "Assets/Map/Basement/Kit/Anim";
    private const float DoorPanelW = 1.42f, DoorOpenAngle = 90f;

    /// <summary>
    /// บานประตูใต้ดิน ใช้ระบบประตูของปอ (DoorController) แบบเดียวกับบ้าน: กด E เปิด/ปิด · ไม่ล็อก (isUnlocked) · ปิดอยู่ตอนเริ่ม
    /// root = บานพับ (หมุนให้ +X ไปตามช่อง, -Z หันเข้าห้อง) → ลูก "Panel" หมุน 0→90 = เปิดเข้าห้อง
    /// ไม่ใส่ในลิสต์ซ่อนกำแพง (เหมือนประตูชั้น 1) · ไม่ static (ขยับได้)
    /// </summary>
    private static void BuildDoorPanel(Transform parent, string room, Vector3 center, Vector3 inward, float width, bool heavy)
    {
        Quaternion rot = Quaternion.LookRotation(-inward, Vector3.up);
        Vector3 right = rot * Vector3.right;
        var go = new GameObject($"Door_{room}");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = center - right * (width * 0.5f);
        go.transform.localRotation = rot;

        var panel = new GameObject("Panel").transform;
        panel.SetParent(go.transform, false);
        GameObject model = Kit(panel, heavy ? "Kit_Door_Heavy" : "Kit_Door_Metal", Vector3.zero, Quaternion.identity,
            new Vector3(width / DoorPanelW, 1f, 1f), false);
        Material dm = DoorMat();
        foreach (Transform t in model.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = false;
        foreach (MeshRenderer r in model.GetComponentsInChildren<MeshRenderer>()) r.sharedMaterial = dm;
        var solid = panel.gameObject.AddComponent<BoxCollider>();
        solid.center = new Vector3(width * 0.5f, 1.42f, 0f);
        solid.size = new Vector3(width, 2.8f, 0.12f);

        var trig = go.AddComponent<BoxCollider>();                     // ระยะกด E: ยืนหน้าประตูฝั่งไหนก็ได้
        trig.isTrigger = true;
        trig.center = new Vector3(width * 0.5f, 1f, 0f);
        trig.size = new Vector3(width + 0.4f, 2f, 2.4f);
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        go.AddComponent<Animator>().runtimeAnimatorController = DoorController_();

        var dc = go.AddComponent<DoorController>();
        dc.isUnlocked = true;                                          // ไม่ล็อก (นา: รอฝ่ายเนื้อเรื่องกำหนดทีหลัง)
        dc.isOpen = false;
        dc.solidCollider = solid;
        dc.openSound = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/Door/Door_Open_Creak.wav");
        dc.closeSound = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/Door/Door_Slam_01.wav");
        dc.doorVolume = 0.6f;

        var marker = go.AddComponent<InteractPromptMarker>();
        var so = new SerializedObject(marker);
        so.FindProperty("labelKey").stringValue = "PROMPT_OPEN";
        so.FindProperty("onlyWhileEnabled").objectReferenceValue = dc;
        so.ApplyModifiedPropertiesWithoutUndo();

        // มอนเดินผ่านประตูที่ไม่ล็อกได้ (แบบบ้าน): ไม่นับบานตอนอบพื้นที่เดิน + ตัวกันเฉพาะตอนล็อก
        System.Type modT = System.Type.GetType("Unity.AI.Navigation.NavMeshModifier, Unity.AI.Navigation");
        if (modT != null)
        {
            var mso = new SerializedObject(go.AddComponent(modT));
            var ig = mso.FindProperty("m_IgnoreFromBuild");
            if (ig != null) { ig.boolValue = true; mso.ApplyModifiedPropertiesWithoutUndo(); }
        }
        var nav = new GameObject("NavBlock");
        nav.transform.SetParent(go.transform, false);
        var obs = nav.AddComponent<UnityEngine.AI.NavMeshObstacle>();
        obs.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
        obs.center = solid.center;
        obs.size = new Vector3(width, 2.8f, 0.3f);
        obs.carving = true;
        obs.carveOnlyStationary = true;
        nav.AddComponent<DoorNavBlocker>().door = dc;
    }

    private static Material DoorMat()
    {
        string path = $"{MatFolder}/Basement_Door.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        string texPath = $"{KitFolder}/Basement_Door_Atlas.png";
        if (AssetImporter.GetAtPath(texPath) is TextureImporter imp)
        {
            imp.filterMode = FilterMode.Point;
            imp.mipmapEnabled = false;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
        }
        m = GetMat("Basement_Door", Color.white);
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        m.mainTexture = tex;
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>Animator ประตูใต้ดิน (สร้างครั้งแรกครั้งเดียว): ปิด(เริ่ม) → เปิด 0→90 · เปิด → ปิด 90→0 · พารามิเตอร์ IsOpen เหมือนประตูบ้าน</summary>
    private static RuntimeAnimatorController DoorController_()
    {
        string path = $"{DoorAnimFolder}/BasementDoor.controller";
        var ac = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(path);
        if (ac != null) return ac;
        if (!AssetDatabase.IsValidFolder(DoorAnimFolder)) AssetDatabase.CreateFolder("Assets/Map/Basement/Kit", "Anim");
        AnimationClip Clip(string name, float from, float to)
        {
            var c = new AnimationClip { name = name };
            foreach (string ax in new[] { "x", "y", "z" })
            {
                float a0 = ax == "y" ? from : 0f, a1 = ax == "y" ? to : 0f;
                AnimationUtility.SetEditorCurve(c, EditorCurveBinding.FloatCurve("Panel", typeof(Transform), "localEulerAnglesRaw." + ax),
                    AnimationCurve.EaseInOut(0f, a0, 0.7f, a1));
            }
            AssetDatabase.CreateAsset(c, $"{DoorAnimFolder}/{name}.anim");
            return c;
        }
        AnimationClip open = Clip("BasementDoor_Open", 0f, DoorOpenAngle), close = Clip("BasementDoor_Close", DoorOpenAngle, 0f);
        ac = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(path);
        ac.AddParameter("IsOpen", AnimatorControllerParameterType.Bool);
        var sm = ac.layers[0].stateMachine;
        var idle = sm.AddState("Closed");
        var sOpen = sm.AddState("Open"); sOpen.motion = open;
        var sClose = sm.AddState("Close"); sClose.motion = close;
        sm.defaultState = idle;
        void Tr(UnityEditor.Animations.AnimatorState from, UnityEditor.Animations.AnimatorState to, bool isOpen)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = 0f;
            t.AddCondition(isOpen ? UnityEditor.Animations.AnimatorConditionMode.If : UnityEditor.Animations.AnimatorConditionMode.IfNot, 0f, "IsOpen");
        }
        Tr(idle, sOpen, true);
        Tr(sClose, sOpen, true);
        Tr(sOpen, sClose, false);
        AssetDatabase.SaveAssets();
        return ac;
    }

    /// <summary>วางชิ้นส่วนจาก Blender (FBX ใน Kit/) · วัสดุ atlas ชุดเดียว · collider = กล่องพอดีตัว (ถ้าขอ)</summary>
    private static GameObject Kit(Transform parent, string model, Vector3 localPos, Quaternion rot, Vector3 scale, bool collider)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{KitFolder}/{model}.fbx");
        if (src == null) { Debug.LogError($"[พื้นที่] ไม่เจอโมเดล {model}.fbx — รัน basement_kit.py ใน Blender ก่อน"); return new GameObject(model + " (หาย)"); }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = rot;
        go.transform.localScale = scale;
        Material m = KitMat();
        foreach (MeshRenderer r in go.GetComponentsInChildren<MeshRenderer>()) r.sharedMaterial = m;
        if (collider)
        {
            MeshFilter mf = go.GetComponentInChildren<MeshFilter>();
            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.center = mf.sharedMesh.bounds.center;
            bc.size = mf.sharedMesh.bounds.size;
        }
        foreach (Transform t in go.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
        return go;
    }

    private static Material KitMat()
    {
        string path = $"{MatFolder}/Basement_Kit.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        string texPath = $"{KitFolder}/Basement_Kit_Atlas.png";
        var imp = AssetImporter.GetAtPath(texPath) as TextureImporter;
        if (imp != null)
        {
            imp.filterMode = FilterMode.Point;
            imp.mipmapEnabled = false;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
        }
        m = GetMat("Basement_Kit", Color.white);
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        m.mainTexture = tex;
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.12f);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static readonly Vector3[] FaceNormals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

    /// <summary>
    /// กล่องที่มีลาย: UV คิดจากตำแหน่งจริงในพื้นที่ (เมตร / ขนาดลาย) → ลายต่อเนื่องข้ามกล่องที่ติดกัน · ด้านข้าง v=0 ที่พื้น
    /// faceToSub: ด้านไหน (ตามทิศ normal) ใช้วัสดุช่องไหน · ใส่ BoxCollider ให้ด้วย
    /// </summary>
    private static GameObject TexturedBox(Transform parent, string name, Vector3 center, Vector3 size, Material[] mats,
        System.Func<Vector3, int> faceToSub, float tile)
    {
        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>[mats.Length];
        for (int m = 0; m < mats.Length; m++) tris[m] = new List<int>();
        Vector3 h = size * 0.5f;

        foreach (Vector3 n in FaceNormals)
        {
            Vector3 up = Mathf.Abs(n.y) > 0.5f ? (n.y > 0 ? Vector3.forward : Vector3.back) : Vector3.up;
            Vector3 right = Vector3.Cross(up, -n);        // ขวามือของคนที่มองหน้านี้
            Vector3 c = Vector3.Scale(n, h);
            Vector3 r = Vector3.Scale(right, h);
            Vector3 u = Vector3.Scale(up, h);
            r = right * Mathf.Abs(Vector3.Dot(r, right)); u = up * Mathf.Abs(Vector3.Dot(u, up));
            int bi = verts.Count;
            Vector3[] q = { c - r - u, c - r + u, c + r + u, c + r - u };
            foreach (Vector3 v in q)
            {
                Vector3 p = center + v;                        // ตำแหน่งในพื้นที่ (ใต้ [GREYBOX])
                verts.Add(v);
                norms.Add(n);
                uvs.Add(new Vector2(Vector3.Dot(p, right), Vector3.Dot(p, up)) / tile);
            }
            int sub = Mathf.Clamp(faceToSub(n), 0, mats.Length - 1);
            tris[sub].AddRange(new[] { bi, bi + 1, bi + 2, bi, bi + 2, bi + 3 });
        }

        var mesh = new Mesh { name = name };
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = mats.Length;
        for (int m = 0; m < mats.Length; m++) mesh.SetTriangles(tris[m], m);
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();

        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = center;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        go.AddComponent<BoxCollider>().size = size;
        go.isStatic = true;
        if (mats.Length > 1) go.layer = 6;   // กำแพง = เลเยอร์ Wall เหมือนบ้าน (บังการกด/เช็คไฟกระพริบ/กล้องเฟด) · พื้น = Default
        return go;
    }

    private static bool IsWall(int a, int b, float px, float py, bool horizontal)
    {
        if (a == b) return false;
        foreach (var d in Doors)
        {
            if (d.horizontal != horizontal) continue;
            float half = d.width / S * 0.5f;
            float along = horizontal ? Mathf.Abs(px - d.x) : Mathf.Abs(py - d.y);
            float across = horizontal ? Mathf.Abs(py - d.y) : Mathf.Abs(px - d.x);
            if (along <= half && across <= GridPx * 1.5f && a != 0 && b != 0) return false;
        }
        return true;
    }

    private static void EnsureBasementLinks(Scene bs, Vector3 origin)
    {
        GameObject links = null;
        foreach (GameObject r in bs.GetRootGameObjects()) if (r.name == LinksRoot) links = r;
        if (links != null)
        {
            // มีแล้ว = ไม่สร้างใหม่ · แต่จุดเกิด/บันไดขึ้นต้องตามผัง (ผัง v2 ย้ายบันได) → ย้ายให้ตรงทุกครั้ง
            Transform sp = links.transform.Find("Spawn_" + SpawnInBasement);
            if (sp != null) sp.localPosition = PxToLocal(SpawnBasementPx.x, SpawnBasementPx.y, 0.05f);
            Transform up = links.transform.Find("Stairs_Up_ToHouse");
            if (up != null)
            {
                up.localPosition = PxToLocal(StairsPx.center.x, StairsPx.center.y + 6f, 1.5f);
                BoxCollider bc = up.GetComponent<BoxCollider>();
                if (bc != null) bc.size = new Vector3(StairsPx.width * S + 0.5f, 3f, StairsPx.height * S + 1.5f);
            }
            links.transform.position = origin;
            return;
        }

        links = new GameObject(LinksRoot);
        links.transform.position = origin;

        var spawn = new GameObject("Spawn_" + SpawnInBasement);
        spawn.transform.SetParent(links.transform, false);
        spawn.transform.localPosition = PxToLocal(SpawnBasementPx.x, SpawnBasementPx.y, 0.05f);
        SetString(spawn.AddComponent<AreaSpawnPoint>(), "sceneId", SpawnInBasement);

        var portal = new GameObject("Stairs_Up_ToHouse");
        portal.transform.SetParent(links.transform, false);
        portal.transform.localPosition = PxToLocal(StairsPx.center.x, StairsPx.center.y + 6f, 1.5f);
        AddPortal(portal, new Vector3(StairsPx.width * S + 0.5f, 3f, StairsPx.height * S + 1.5f), "", SpawnInHouse, "PROMPT_STAIRS_UP");
    }

    // ═════════════════ 3. ฝั่งบ้าน ═════════════════

    [MenuItem("Tools/พื้นที่/3. ใส่บันไดลงใต้ดิน (ชั่วคราว ตรงจุดเริ่มผู้เล่น)")]
    public static void SetupHouseLinks()
    {
        Scene main = SceneManager.GetActiveScene();
        if (main.isDirty)
        {
            Debug.LogError($"[พื้นที่] ซีน '{main.name}' ยังไม่ได้เซฟ — เซฟก่อน (Ctrl+S) แล้วกดใหม่");
            return;
        }
        foreach (GameObject r in main.GetRootGameObjects())
        {
            if (r.name != LinksRoot) continue;
            Debug.Log($"[พื้นที่] ซีน '{main.name}' มี {LinksRoot} อยู่แล้ว — ไม่แตะ");
            return;
        }

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null)
        {
            Debug.LogError("[พื้นที่] ไม่เจอผู้เล่น (Tag Player) ในซีนที่เปิดอยู่");
            return;
        }
        Vector3 p = player.transform.position;

        var links = new GameObject(LinksRoot);
        Undo.RegisterCreatedObjectUndo(links, "ใส่บันไดลงใต้ดิน");

        var spawn = new GameObject("Spawn_" + SpawnInHouse + " (ชั่วคราว)");
        spawn.transform.SetParent(links.transform, false);
        spawn.transform.position = p;
        SetString(spawn.AddComponent<AreaSpawnPoint>(), "sceneId", SpawnInHouse);

        var portal = new GameObject("Stairs_Down_ToBasement (ชั่วคราว)");
        portal.transform.SetParent(links.transform, false);
        portal.transform.position = p + Vector3.up * 1.5f;
        AddPortal(portal, new Vector3(4f, 3f, 4f), BasementArea, SpawnInBasement, "PROMPT_STAIRS_DOWN");

        EditorSceneManager.MarkSceneDirty(main);
        EditorSceneManager.SaveScene(main);
        Debug.Log($"[พื้นที่] ✔ ใส่บันไดลงใต้ดิน + จุดเกิดกลับบ้าน ตรงจุดเริ่มผู้เล่น ({p}) — ย้ายไปที่บันไดจริงทีหลัง (อยู่ใต้ {LinksRoot})");
    }

    // ═════════════════ ตัวช่วย ═════════════════

    private static void AddPortal(GameObject go, Vector3 size, string area, string spawnId, string promptKey)
    {
        BoxCollider box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = size;
        AreaPortal portal = go.AddComponent<AreaPortal>();
        var so = new SerializedObject(portal);
        so.FindProperty("targetArea").stringValue = area;
        so.FindProperty("spawnId").stringValue = spawnId;
        so.FindProperty("promptLabelKey").stringValue = promptKey;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetString(Object target, string prop, string value)
    {
        var so = new SerializedObject(target);
        so.FindProperty(prop).stringValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Transform Child(Transform parent, string name)
    {
        Transform t = parent.Find(name);
        if (t != null) return t;
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static GameObject Box(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat, bool collider)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        go.isStatic = true;
        return go;
    }

    private static Material GetMat(string name, Color color)
    {
        string path = $"{MatFolder}/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;

        if (!AssetDatabase.IsValidFolder("Assets/Map/Basement")) AssetDatabase.CreateFolder("Assets/Map", "Basement");
        if (!AssetDatabase.IsValidFolder(MatFolder)) AssetDatabase.CreateFolder("Assets/Map/Basement", "Greybox");

        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        m = new Material(sh) { name = name };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        else m.color = color;
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.1f);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static void AddToBuildSettings(string path)
    {
        var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        foreach (EditorBuildSettingsScene s in list) if (s.path == path) { s.enabled = true; EditorBuildSettings.scenes = list.ToArray(); return; }
        list.Add(new EditorBuildSettingsScene(path, true));
        EditorBuildSettings.scenes = list.ToArray();
    }
}
