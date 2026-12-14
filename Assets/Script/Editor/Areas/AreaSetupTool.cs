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

    // ───────── ผังร่าง (พิกเซลจากรูปผังที่ฝ่ายดีไซน์ส่ง · x ขวา y ลง) ─────────
    private const float S = 4f / 45f;          // ทางเดินกว้าง 45px = 4 ม.
    private const float GridPx = 0.25f / S;    // ตาราง 0.25 ม.
    private const float WallHeight = 3.6f;
    private const float WallThick = 0.3f;
    private const float FloorThick = 0.2f;

    private static readonly (string id, float x0, float y0, float x1, float y1)[] Rects =
    {
        ("Room_A", 50, 37, 212, 210),
        ("Room_B", 212, 74, 352, 210),
        ("Room_C", 50, 255, 213, 387),
        ("Room_D", 213, 255, 352, 387),
        ("Hallway", 212, 37, 387, 74),      // ทางเดินรอบตึกซ้าย (บน)
        ("Hallway", 352, 37, 387, 418),     // (ขวา)
        ("Hallway", 50, 387, 387, 418),     // (ล่าง)
        ("Hallway", 50, 210, 630, 255),     // ทางเดินหลัก
        ("Hallway", 195, 418, 230, 515),    // ทางเดินลงห้อง E
        ("Hallway", 630, 210, 745, 278),    // ทางเข้า
        ("Hallway", 712, 105, 745, 278),    // ทางลงบันได
        ("Generator", 87, 515, 333, 598),   // ห้อง E
        ("Observation", 425, 80, 597, 210),
        ("Interrogation", 458, 113, 563, 210),
        ("Jail", 387, 255, 440, 322),
        ("Jail", 387, 300, 598, 322),
        ("Jail", 598, 255, 630, 367),
        ("Cell_1", 440, 255, 479, 300), ("Cell_2", 479, 255, 518, 300), ("Cell_3", 518, 255, 558, 300), ("Cell_4", 558, 255, 598, 300),
        ("Cell_5", 440, 322, 479, 367), ("Cell_6", 479, 322, 518, 367), ("Cell_7", 518, 322, 558, 367), ("Cell_8", 558, 322, 598, 367),
    };

    // ประตู: จุดกลาง (px) · horizontal = อยู่บนกำแพงแนวนอน · กว้าง (ม.)
    private static readonly (float x, float y, bool horizontal, float width)[] Doors =
    {
        (130, 210, true, 1.6f), (282, 210, true, 1.6f),     // A, B ↔ ทางเดินหลัก
        (130, 255, true, 1.6f), (282, 255, true, 1.6f),     // C, D
        (212, 55, false, 1.6f),                              // A ↔ ทางเดินรอบ (เลข 5)
        (212, 515, true, 3.2f),                              // ทางเดิน ↔ ห้อง E
        (510, 210, true, 1.6f),                              // ห้องสอบสวน
        (441, 210, true, 3.0f), (580, 210, true, 3.0f),     // ห้องสังเกตการณ์ (ขาซ้าย/ขวา)
        (413, 255, true, 4.8f), (614, 255, true, 2.9f),     // คุก
        (459, 300, true, 1.4f), (498, 300, true, 1.4f), (538, 300, true, 1.4f), (578, 300, true, 1.4f),
        (459, 322, true, 1.4f), (498, 322, true, 1.4f), (538, 322, true, 1.4f), (578, 322, true, 1.4f),
    };

    private static readonly Vector2 SpawnBasementPx = new Vector2(728, 190);
    private static readonly Rect StairsPx = new Rect(712, 105, 33, 40);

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
            float h = WallHeight - 0.01f;
            GameObject vb = Box(voids, "Void", PxToLocal((px0 + px1) * 0.5f, (py0 + py1) * 0.5f, h * 0.5f),
                new Vector3((px1 - px0) * S, h, (py1 - py0) * S), voidMat, false);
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

            bool framed = gap <= 1.8f;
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

        // ── ห้อง A: ห้องช่าง/ของทั่วไป ──
        Prop(p, "Prop_Workbench", 92, NorthOf(37, 0.8f), 180f);
        Furn(p, "Furn_Shelf_Steel", 132, NorthOf(37, 0.45f), 180f);
        Furn(p, "Furn_Shelf_Steel", 150, NorthOf(37, 0.45f), 180f);
        float ax = WestOf(50, 0.8f);
        Prop(p, "Prop_Crate", ax, 100, 0f);
        Prop(p, "Prop_Crate", ax, 100 + M(Crate + 0.05f), 8f);
        Prop(p, "Prop_Crate_Small", ax, 100, -12f, true, Crate);
        Prop(p, "Prop_Barrel", WestOf(50, 0.6f), 150, 0f);
        Prop(p, "Prop_Barrel", WestOf(50, 0.6f) + M(0.8f), 156, 40f);
        Furn(p, "Furn_Table_Normal", 160, 125, 0f);
        Furn(p, "Furn_Chair", 160, 125 - M(0.9f), 180f);
        Prop(p, "Prop_Chair_Metal", 182, 140, 110f);
        Prop(p, "Prop_Bucket", 195, 196, 0f);

        // ── ห้อง B: โรงอาหาร ──
        Furn(p, "Furn_Counter_Kitchen", 236, NorthOf(74, 0.64f), 180f);
        Furn(p, "Furn_Counter_Kitchen", 236 + M(1.22f * PropScale), NorthOf(74, 0.64f), 180f);
        Furn(p, "Furn_Fridge_Old", 236 + M(1.22f * PropScale * 1.5f + 0.6f), NorthOf(74, 0.75f), 180f);
        Furn(p, "Furn_Table_Long", 295, 140, 0f);
        foreach (float dx in new[] { -0.9f, 0.9f })
        {
            Furn(p, "Furn_Chair_Dining", 295 + M(dx), 140 - M(1.05f), 180f);
            Furn(p, "Furn_Chair_Dining", 295 + M(dx), 140 + M(1.05f), 0f);
        }
        Furn(p, "Furn_Table_Normal", 245, 168, 0f);
        Furn(p, "Furn_Chair_Dining", 245, 168 - M(0.95f), 180f);
        Furn(p, "Furn_Chair_Dining", 245 + M(0.3f), 168 + M(1.0f), 20f);
        Prop(p, "Prop_Crate_Small", EastOf(352, 0.55f), 190, 15f);

        // ── ห้อง C: ห้องเก็บของ ──
        Furn(p, "Furn_Shelf_Steel", 70, NorthOf(255, 0.45f), 180f);
        Furn(p, "Furn_Shelf_Steel", 70 + M(1.55f), NorthOf(255, 0.45f), 180f);
        Furn(p, "Furn_Cabinet_Storage", 168, NorthOf(255, 0.54f), 180f);
        Furn(p, "Furn_Shelf_Steel", 168 + M(1.65f), NorthOf(255, 0.45f), 180f);
        float cx = WestOf(50, 0.8f);
        Prop(p, "Prop_Crate", cx, 320, 0f);
        Prop(p, "Prop_Crate", cx + M(Crate + 0.05f), 320, -6f);
        Prop(p, "Prop_Crate", cx, 320 + M(Crate + 0.05f), 4f);
        Prop(p, "Prop_Crate_Small", cx, 320, 20f, true, Crate);
        Prop(p, "Prop_Crate_Small", cx + M(2.4f), 340, 35f);
        Prop(p, "Prop_Barrel", 186, 362, 0f);
        Prop(p, "Prop_Barrel", 186 + M(0.8f), 362, 50f);
        Prop(p, "Prop_Barrel", 186 + M(0.4f), 362 + M(0.7f), 20f);

        // ── ห้อง D: ห้องเอกสาร ──
        Furn(p, "Furn_Cabinet_Drawers", 230, NorthOf(255, 0.5f), 180f);
        Furn(p, "Furn_Cabinet_Drawers", 230 + M(1.55f), NorthOf(255, 0.5f), 180f);
        Furn(p, "Furn_Desk_Office", 258, 305, 180f);
        Furn(p, "Furn_Chair_Work", 258, 305 - M(1.1f), 180f);
        Furn(p, "Furn_Shelf_Steel", EastOf(352, 0.45f), 300, 270f);
        Furn(p, "Furn_Shelf_Steel", EastOf(352, 0.45f), 300 + M(1.55f), 270f);
        Prop(p, "Prop_Crate_Small", 330, 370, -10f);

        // ── ห้องสังเกตการณ์ (ตัว U รอบห้องสอบสวน): บอร์ดหลักฐานกลางผนังเหนือ ──
        Prop(p, "Prop_EvidenceBoard", 510, Line(80) + M(HalfWall + 0.08f), 180f, false);
        Furn(p, "Furn_Cabinet_Drawers", 445, NorthOf(80, 0.5f), 180f);
        Furn(p, "Furn_Shelf_Steel", 578, NorthOf(80, 0.45f), 180f);
        Furn(p, "Furn_Chair_Work", 488, 100, 200f);
        Furn(p, "Furn_Cabinet_Drawers", WestOf(425, 0.5f), 160, 90f);

        // ── ห้องสอบสวน: โต๊ะเหล็กกลางแสง + เก้าอี้แดง 2 ตัว ──
        Prop(p, "Prop_Table_Metal", 510, 158, 0f);
        Prop(p, "Prop_Chair_Metal", 510, 158 - M(0.95f), 180f);
        Prop(p, "Prop_Chair_Metal", 512, 158 + M(1.0f), -15f);
        Prop(p, "Prop_Bucket", 470, 125, 0f);

        // ── ห้องขัง: ฟูกชิดผนังหลัง + ถัง (ห้อง 3 ว่าง · ห้อง 7 มีลัง) ──
        (float x0, float x1)[] cols = { (440, 479), (479, 518), (518, 558), (558, 598) };
        for (int i = 0; i < 4; i++)
        {
            var c = cols[i];
            float mx = Line(c.x0) + M(HalfWall + 0.95f * PropScale + 0.12f);
            float bx = Line(c.x1) - M(HalfWall + 0.35f);
            if (i != 2)
            {   // ห้อง 1–4: ผนังหลัง = เหนือ (y 255)
                Prop(p, "Prop_Mattress", mx, NorthOf(255, 0.8f), i == 1 ? 6f : 0f);
                Prop(p, "Prop_Bucket", bx, Line(255) + M(HalfWall + 0.35f), 0f);
            }
            // ห้อง 5–8: ผนังหลัง = ใต้ (y 367)
            if (i == 2) { Prop(p, "Prop_Crate_Small", bx - M(0.3f), Line(367) - M(HalfWall + 0.7f), 25f); continue; }
            Prop(p, "Prop_Mattress", mx, SouthOf(367, 0.8f), 0f);
            if (i != 0) Prop(p, "Prop_Bucket", bx, Line(367) - M(HalfWall + 0.35f), 0f);
        }

        // ── ห้อง E: เครื่องปั่นไฟ (ชิ้นเด่น) ──
        Prop(p, "Prop_Generator", 282, Line(515) + M(HalfWall + 1.2f), 180f);
        Prop(p, "Prop_ElectricPanel", 150, Line(515) + M(HalfWall + 0.27f), 180f, false);
        PipesNorth(p, 234, 330, 515);
        Prop(p, "Prop_Barrel", WestOf(87, 0.8f), 575, 0f);
        Prop(p, "Prop_Barrel", WestOf(87, 0.8f) + M(0.75f), 580, 70f);
        Prop(p, "Prop_Barrel", WestOf(87, 0.8f), 575 - M(0.75f), 30f);
        Prop(p, "Prop_Barrel", EastOf(333, 0.6f), 540, 10f);
        Prop(p, "Prop_Crate", EastOf(333, 0.8f), 540 + M(1.1f), 0f);
        Prop(p, "Prop_Bucket", 250, 582, 0f);

        // ── ทางเดิน: ท่อตามผนังเหนือ + ของวางประปราย ──
        PipesNorth(p, 140, 350, 210);
        PipesNorth(p, 390, 628, 210);
        Prop(p, "Prop_Barrel", WestOf(50, 0.6f), 232, 0f);
        Prop(p, "Prop_Crate", 655, NorthOf(210, 0.8f), 0f);
        Prop(p, "Prop_Crate", 655 + M(Crate + 0.05f), NorthOf(210, 0.8f), 7f);
        Prop(p, "Prop_Crate_Small", 655, NorthOf(210, 0.8f), -15f, true, Crate);
        Prop(p, "Prop_Bucket", 380, 400, 0f);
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
    private const float WallTile = 4f;    // ลายผนัง 256px = 4 ม.
    private const float FloorTile = 2f;   // ลายพื้น 128px = 2 ม.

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
        return TexturedBox(parent, label, center, size, mats, n => n == nA ? 0 : n == nB ? 1 : 2, WallTile);
    }

    private const float DoorH = 2.84f;
    private const string KitFolder = "Assets/Map/Basement/Kit";

    /// <summary>ห้องขัง ↔ ทางเดินคุก = หน้าห้องขัง (ซี่เหล็ก)</summary>
    private static bool IsCellFront(List<string> names, int a, int b)
    {
        string na = names[a - 1], nb = names[b - 1];
        return (na.StartsWith("Cell_") && nb == "Jail") || (nb.StartsWith("Cell_") && na == "Jail");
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
        if (links != null) return;   // มีแล้ว = ไม่แตะ (อาจย้ายเองไปแล้ว)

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
