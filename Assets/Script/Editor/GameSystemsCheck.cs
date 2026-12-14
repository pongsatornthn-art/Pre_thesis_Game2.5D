#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// [2026-12-10] ตรวจทุกระบบ — เมนู Tools → ทดสอบ → ตรวจทุกระบบ
/// อยู่ในโฟลเดอร์ Editor = ไม่ติดไปในตัวเกมตอน Build · ไม่แก้ฉาก ไม่แก้ไฟล์ ไม่เขียนเซฟ — อ่านอย่างเดียว
///   ปุ่ม A "ตรวจข้อมูลและฉาก" (ไม่ต้อง Play): สคริปต์หาย, ปุ่ม/อีเวนต์ที่ผูกไว้แต่ปลายทางหาย, รหัสเซฟซ้ำ,
///       คำแปลหาย/ซ้ำ, ปุ่มทดสอบที่ลืมปิด, ฉากใน Build, หูฟังซ้อน, ปริศนาห้องเอกสาร, มินิเกมหายใจ
///   ปุ่ม B "ทดสอบตอนเล่น" (ต้อง Play): เปลี่ยนภาษา, เปิด/ปิดสมุด, มินิเกมหายใจ + ศัตรูหยุด, ปริศนาห้องเอกสาร
/// ผลขึ้นในหน้าต่างนี้ และใน Console: ✔ ผ่าน / ⚠ ควรดู / ✘ ไม่ผ่าน
/// </summary>
public class GameSystemsCheck : EditorWindow
{
    [MenuItem("Tools/ทดสอบ/ตรวจทุกระบบ")]
    private static void Open() => GetWindow<GameSystemsCheck>("ตรวจทุกระบบ");

    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private enum R { Pass, Warn, Fail }
    private readonly List<(R r, string group, string msg)> results = new List<(R, string, string)>();
    private Vector2 scroll;
    private bool showPass = false;

    // ───────────────── หน้าต่าง ─────────────────
    private void OnEnable() => EditorApplication.update += Tick;
    private void OnDisable() => EditorApplication.update -= Tick;

    private void OnGUI()
    {
        GUI.enabled = !running;
        if (GUILayout.Button("A. ตรวจข้อมูลและฉาก (ไม่ต้อง Play)", GUILayout.Height(32))) RunStatic();
        GUI.enabled = Application.isPlaying && !running;
        if (GUILayout.Button(Application.isPlaying ? "B. ทดสอบตอนเล่น (ประมาณ 30 วินาที)" : "B. ทดสอบตอนเล่น — กด Play ก่อน", GUILayout.Height(32))) RunPlay();
        GUI.enabled = true;
        if (running && GUILayout.Button("หยุด")) { steps.Clear(); running = false; Summary(); }

        int p = results.Count(x => x.r == R.Pass), w = results.Count(x => x.r == R.Warn), f = results.Count(x => x.r == R.Fail);
        if (results.Count > 0)
        {
            EditorGUILayout.HelpBox($"✔ ผ่าน {p}   ⚠ ควรดู {w}   ✘ ไม่ผ่าน {f}", f > 0 ? MessageType.Error : w > 0 ? MessageType.Warning : MessageType.Info);
            showPass = EditorGUILayout.ToggleLeft("แสดงข้อที่ผ่านด้วย", showPass);
        }
        scroll = EditorGUILayout.BeginScrollView(scroll);
        string lastGroup = null;
        foreach (var x in results)
        {
            if (x.r == R.Pass && !showPass) continue;
            if (x.group != lastGroup) { EditorGUILayout.LabelField(x.group, EditorStyles.boldLabel); lastGroup = x.group; }
            string icon = x.r == R.Pass ? "✔" : x.r == R.Warn ? "⚠" : "✘";
            EditorGUILayout.LabelField($"{icon} {x.msg}", EditorStyles.wordWrappedLabel);
        }
        EditorGUILayout.EndScrollView();
    }

    private string group = "";
    private void Add(R r, string msg)
    {
        results.Add((r, group, msg));
        string line = $"[ตรวจระบบ] {(r == R.Pass ? "✔" : r == R.Warn ? "⚠" : "✘")} {group}: {msg}";
        if (r == R.Fail) Debug.LogError(line); else if (r == R.Warn) Debug.LogWarning(line); else Debug.Log(line);
    }
    private void Pass(string m) => Add(R.Pass, m);
    private void Warn(string m) => Add(R.Warn, m);
    private void Fail(string m) => Add(R.Fail, m);
    private void Summary()
    {
        int p = results.Count(x => x.r == R.Pass), w = results.Count(x => x.r == R.Warn), f = results.Count(x => x.r == R.Fail);
        Debug.Log($"[ตรวจระบบ] สรุป: ✔ {p}  ⚠ {w}  ✘ {f}");
        Repaint();
    }

    // ───────────────── ทุกอย่างในฉากที่เปิดอยู่ ─────────────────
    private static IEnumerable<GameObject> AllObjects()
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene s = SceneManager.GetSceneAt(i);
            if (!s.isLoaded) continue;
            foreach (GameObject root in s.GetRootGameObjects())
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    yield return t.gameObject;
        }
    }
    private static string PathOf(GameObject g)
    {
        string p = g.name; Transform t = g.transform.parent;
        while (t != null) { p = t.name + "/" + p; t = t.parent; }
        return p;
    }
    private static T[] FindAll<T>() where T : UnityEngine.Object => UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);

    // ═════════════════ A. ตรวจข้อมูลและฉาก ═════════════════
    private void RunStatic()
    {
        results.Clear();
        try { CheckMissingScripts(); } catch (Exception e) { Fail("ตรวจไม่สำเร็จ: " + e.Message); }
        try { CheckBrokenEvents(); } catch (Exception e) { Fail("ตรวจไม่สำเร็จ: " + e.Message); }
        try { CheckSaveIds(); } catch (Exception e) { Fail("ตรวจไม่สำเร็จ: " + e.Message); }
        try { CheckLocalization(); } catch (Exception e) { Fail("ตรวจไม่สำเร็จ: " + e.Message); }
        try { CheckDebugLeftovers(); } catch (Exception e) { Fail("ตรวจไม่สำเร็จ: " + e.Message); }
        try { CheckBuildSettings(); } catch (Exception e) { Fail("ตรวจไม่สำเร็จ: " + e.Message); }
        try { CheckAudioListeners(); } catch (Exception e) { Fail("ตรวจไม่สำเร็จ: " + e.Message); }
        try { CheckArchivePuzzle(); } catch (Exception e) { Fail("ตรวจไม่สำเร็จ: " + e.Message); }
        try { CheckBreathingSetup(); } catch (Exception e) { Fail("ตรวจไม่สำเร็จ: " + e.Message); }
        Summary();
    }

    private void CheckMissingScripts()
    {
        group = "สคริปต์หาย (Missing Script)";
        var bad = AllObjects().Where(g => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(g) > 0).Select(PathOf).ToList();
        if (bad.Count == 0) Pass("ไม่มีของในฉากที่สคริปต์หาย");
        else foreach (string p in bad.Take(30)) Fail(p);
    }

    /// <summary>ปุ่ม/อีเวนต์ (UnityEvent) ที่ตั้งชื่อฟังก์ชันไว้ แต่ช่องเป้าหมายว่าง = กดแล้วไม่เกิดอะไร</summary>
    private void CheckBrokenEvents()
    {
        group = "ปุ่ม/อีเวนต์ที่ผูกไว้แต่เป้าหมายหาย";
        int found = 0;
        foreach (MonoBehaviour mb in FindAll<MonoBehaviour>())
        {
            if (mb == null) continue;
            SerializedObject so = new SerializedObject(mb);
            SerializedProperty it = so.GetIterator();
            while (it.Next(true))
            {
                if (it.name != "m_Target" || !it.propertyPath.Contains("m_PersistentCalls.m_Calls")) continue;
                if (it.propertyType != SerializedPropertyType.ObjectReference || it.objectReferenceValue != null) continue;
                SerializedProperty method = so.FindProperty(it.propertyPath.Replace("m_Target", "m_MethodName"));
                if (method == null || string.IsNullOrEmpty(method.stringValue)) continue;
                string evName = it.propertyPath.Split('.')[0];
                if (found < 30) Fail($"{PathOf(mb.gameObject)} → {mb.GetType().Name}.{evName} เรียก {method.stringValue}() แต่ช่องเป้าหมายว่าง");
                found++;
            }
        }
        if (found == 0) Pass("ไม่มีอีเวนต์ที่เป้าหมายหาย");
        else if (found > 30) Fail($"…และอีก {found - 30} จุด");
    }

    private void CheckSaveIds()
    {
        group = "รหัสเซฟ";
        var map = new Dictionary<string, List<string>>();
        int empty = 0, n = 0;
        foreach (SaveableEntity e in FindAll<SaveableEntity>())
        {
            n++;
            string id = e.UUID;
            if (string.IsNullOrEmpty(id)) { empty++; continue; }
            if (!map.TryGetValue(id, out var l)) map[id] = l = new List<string>();
            l.Add(PathOf(e.gameObject));
        }
        var dup = map.Where(kv => kv.Value.Count > 1).ToList();
        if (dup.Count == 0) Pass($"SaveableEntity {n} ชิ้น ไม่มีรหัสซ้ำ");
        foreach (var kv in dup.Take(15)) Fail("รหัสซ้ำ (เซฟ/โหลดจะสลับกัน): " + string.Join(" , ", kv.Value));
        if (empty > 0) Warn($"SaveableEntity ที่ยังไม่มีรหัส {empty} ชิ้น (ปกติจะได้รหัสเองตอนเปิดฉาก — ลองบันทึกฉากแล้วตรวจใหม่)");

        var pick = new Dictionary<string, List<string>>();
        foreach (PickupWatcher w in FindAll<PickupWatcher>())
        {
            SerializedProperty p = new SerializedObject(w).FindProperty("pickupId");
            if (p == null || string.IsNullOrEmpty(p.stringValue)) continue;
            if (!pick.TryGetValue(p.stringValue, out var l)) pick[p.stringValue] = l = new List<string>();
            l.Add(PathOf(w.gameObject));
        }
        var dup2 = pick.Where(kv => kv.Value.Count > 1).ToList();
        if (dup2.Count == 0) Pass("ของที่เก็บได้ (PickupWatcher) ไม่มีรหัสซ้ำ");
        else Fail($"ของที่เก็บได้รหัสซ้ำ {dup2.Count} กลุ่ม → กด Tools ▸ Fix Duplicate Pickup IDs");
    }

    private void CheckLocalization()
    {
        group = "คำแปล (LocalizationData.csv)";
        string csv = Path.Combine(Application.dataPath, "Resources/LocalizationData.csv");
        if (!File.Exists(csv)) { Fail("ไม่เจอไฟล์ Assets/Resources/LocalizationData.csv"); return; }
        var keys = new HashSet<string>();
        int dupCount = 0, emptyTh = 0, emptyEn = 0;
        var emptyList = new List<string>();
        foreach (string raw in File.ReadAllLines(csv).Skip(1))
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string[] c = SplitCsv(raw, ';');
            string k = c[0].Trim();
            if (k.Length == 0 || k.StartsWith("//") || k.StartsWith("#")) continue;
            if (!keys.Add(k)) { dupCount++; if (dupCount <= 10) Warn("Key ซ้ำ (ตัวหลังทับตัวแรก): " + k); }
            bool th = c.Length > 1 && c[1].Trim().Length > 0, en = c.Length > 2 && c[2].Trim().Length > 0;
            if (!th) { emptyTh++; if (emptyList.Count < 15) emptyList.Add(k + " (ไทยว่าง)"); }
            if (!en) { emptyEn++; if (emptyList.Count < 15) emptyList.Add(k + " (อังกฤษว่าง)"); }
        }
        Pass($"มีคำแปล {keys.Count} คำ");
        foreach (string s in emptyList) Warn("คำแปลว่าง: " + s);
        if (emptyTh + emptyEn > emptyList.Count) Warn($"…คำแปลว่างรวม ไทย {emptyTh} / อังกฤษ {emptyEn}");

        // Key ที่ฉาก/ไฟล์ข้อมูลอ้างถึง แต่ไม่มีใน CSV → ในเกมจะขึ้นเป็นชื่อ Key แทนข้อความ
        var rx = new Regex(@"^\s*-?\s*(\w*[Kk]ey\w*): ([A-Z][A-Z0-9_]{2,})\s*$", RegexOptions.Multiline);
        var missing = new SortedDictionary<string, string>();
        string[] exts = { "*.asset", "*.prefab", "*.unity" };
        foreach (string ext in exts)
            foreach (string file in Directory.GetFiles(Application.dataPath, ext, SearchOption.AllDirectories))
            {
                if (file.Replace('\\', '/').Contains("/BackUp/")) continue;
                string text;
                try { text = File.ReadAllText(file); } catch { continue; }
                if (!text.Contains("Key: ")) continue;
                foreach (Match m in rx.Matches(text))
                {
                    string field = m.Groups[1].Value, key = m.Groups[2].Value;
                    if (field.StartsWith("m_") || keys.Contains(key) || missing.ContainsKey(key)) continue;
                    missing[key] = "Assets" + file.Substring(Application.dataPath.Length).Replace('\\', '/');
                }
            }
        if (missing.Count == 0) Pass("ทุก Key ที่ฉาก/ไฟล์ข้อมูลใช้ มีใน CSV");
        foreach (var kv in missing.Take(30)) Warn($"ไม่มีใน CSV (ในเกมจะขึ้นเป็นชื่อ Key): {kv.Key}  — ใช้ใน {kv.Value}");
        if (missing.Count > 30) Warn($"…และอีก {missing.Count - 30} คำ");
    }

    private static string[] SplitCsv(string line, char sep)
    {
        var parts = new List<string>(); var cur = new System.Text.StringBuilder(); bool q = false;
        for (int i = 0; i < line.Length; i++)
        {
            char ch = line[i];
            if (ch == '"') { if (q && i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; } else q = !q; }
            else if (ch == sep && !q) { parts.Add(cur.ToString()); cur.Clear(); }
            else cur.Append(ch);
        }
        parts.Add(cur.ToString());
        return parts.ToArray();
    }

    private void CheckDebugLeftovers()
    {
        group = "ปุ่มทดสอบ/โหมดดีบักที่ลืมปิด";
        int before = results.Count;
        foreach (PTSDDoorRattle r in FindAll<PTSDDoorRattle>())
            if (r.debugKeyEnabled) Fail($"{PathOf(r.gameObject)}: Debug Key Enabled ยังติ๊กอยู่ (ผู้เล่นกด {r.debugKey} ได้)");
        foreach (DoorBarricadeStruggle d in FindAll<DoorBarricadeStruggle>())
        {
            SerializedProperty k = new SerializedObject(d).FindProperty("toggleControlKey");
            if (k != null && k.intValue != 0) Fail($"{PathOf(d.gameObject)}: Toggle Control Key = {(KeyCode)k.intValue} (ควรเป็น None)");
        }
        // ปุ่มลัดในโค้ด PTSDManager (O, [, P)
        string pm = Path.Combine(Application.dataPath, "Script/Managers/PTSDManager.cs");
        if (File.Exists(pm))
            foreach (string l in File.ReadAllLines(pm))
            {
                string t = l.Trim();
                if (t.StartsWith("//")) continue;
                if (t.Contains("GetKeyDown(KeyCode.O)") || t.Contains("GetKeyDown(KeyCode.P)") || t.Contains("GetKeyDown(KeyCode.LeftBracket)"))
                    Fail("PTSDManager.cs ยังเปิดปุ่มลัดทดสอบอยู่: " + t);
            }
        // ช่องติ๊กชื่อ debug/verbose/test ที่เปิดค้าง (แค่เตือน)
        int warned = 0;
        foreach (MonoBehaviour mb in FindAll<MonoBehaviour>())
        {
            if (mb == null || !mb.isActiveAndEnabled && !mb.gameObject.activeInHierarchy) continue;
            SerializedProperty it = new SerializedObject(mb).GetIterator();
            bool enter = true;
            while (it.NextVisible(enter))
            {
                enter = false;
                if (it.propertyType != SerializedPropertyType.Boolean || !it.boolValue) continue;
                string n = it.name.ToLowerInvariant();
                if (n == "debugkeyenabled") continue;
                if ((n.Contains("debug") || n.Contains("verbose") || n.Contains("alwaystrigger") || n.StartsWith("test")) && warned < 20)
                { Warn($"{PathOf(mb.gameObject)} → {mb.GetType().Name}.{it.displayName} เปิดอยู่"); warned++; }
            }
        }
        if (results.Count == before) Pass("ไม่มีปุ่มทดสอบหรือโหมดดีบักค้าง");
    }

    private void CheckBuildSettings()
    {
        group = "ฉากใน Build";
        var scenes = EditorBuildSettings.scenes;
        var on = scenes.Where(s => s.enabled).ToList();
        if (on.Count == 0) { Fail("ไม่มีฉากที่เปิดใช้ใน Build Settings"); return; }
        foreach (var s in on)
            if (!File.Exists(Path.Combine(Directory.GetParent(Application.dataPath).FullName, s.path))) Fail("ฉากใน Build หาไฟล์ไม่เจอ: " + s.path);
            else if (s.path.Contains("/BackUp/")) Warn("ฉากสำรองถูกเปิดใช้ใน Build: " + s.path);
        Pass($"ฉากที่จะใส่ในตัวเกม: {string.Join(" , ", on.Select(s => Path.GetFileNameWithoutExtension(s.path)))} (ฉากแรก = {Path.GetFileNameWithoutExtension(on[0].path)})");
    }

    private void CheckAudioListeners()
    {
        group = "หูฟัง (AudioListener)";
        var on = FindAll<AudioListener>().Where(a => a.enabled && a.gameObject.activeInHierarchy).ToList();
        if (on.Count == 1) Pass("มีหูฟังที่เปิดอยู่ 1 ตัว: " + PathOf(on[0].gameObject));
        else if (on.Count == 0) Warn("ไม่มีหูฟังเปิดอยู่ตอนนี้ (ถ้าเปิดตอนเล่นก็ไม่เป็นไร)");
        else Warn("หูฟังเปิดพร้อมกัน " + on.Count + " ตัว: " + string.Join(" , ", on.Select(a => PathOf(a.gameObject))));
    }

    private void CheckArchivePuzzle()
    {
        group = "ปริศนาห้องเอกสาร";
        var puzzles = FindAll<BookshelfPuzzle>();
        if (puzzles.Length == 0) { Warn("ไม่เจอ BookshelfPuzzle ในฉาก"); return; }
        foreach (BookshelfPuzzle p in puzzles)
        {
            PuzzleBook[] books = p.books != null && p.books.Length > 0 ? p.books
                : p.booksRoot != null ? p.booksRoot.GetComponentsInChildren<PuzzleBook>(true) : FindAll<PuzzleBook>();
            var latch = books.Where(b => b != null && b.latchOrder > 0).ToList();
            int decoys = books.Count(b => b != null && b.latchOrder == 0 && !b.isCorrect);
            if (latch.Count == 0)
            {
                if (books.Any(b => b != null && b.isCorrect)) Pass("แบบเก่า: มีเล่มถูก " + books.Count(b => b != null && b.isCorrect) + " เล่ม");
                else Fail("ไม่มีเล่มถูกเลย (ไม่ติ๊ก Is Correct และไม่ตั้ง Latch Order) → ปริศนาผ่านไม่ได้");
                continue;
            }
            int max = latch.Max(b => b.latchOrder);
            bool ok = true;
            for (int i = 1; i <= max; i++)
            {
                int c = latch.Count(b => b.latchOrder == i);
                if (c == 0) { Fail($"ไม่มีหนังสือ Latch Order = {i} → ปริศนาผ่านไม่ได้"); ok = false; }
                else if (c > 1) { Warn($"Latch Order = {i} มี {c} เล่ม (ดึงเล่มไหนก็ได้)"); }
            }
            if (ok) Pass($"สลักครบ 1–{max}: " + string.Join(" → ", latch.OrderBy(b => b.latchOrder).Select(b => b.name)));
            if (decoys == 0) Warn("ไม่มีเล่มหลอก → คลิกได้แค่เล่มที่ถูก ปริศนาจะง่ายเกิน");
            else Pass($"เล่มหลอก {decoys} เล่ม");
            if (p.requiredClue == null) Warn("ช่อง Required Clue (รอยเลื่อนประตู) ว่าง");
            else Pass("รอยเลื่อนประตู: " + p.requiredClue.name);
            PuzzleNote note = p.note != null ? p.note : UnityEngine.Object.FindFirstObjectByType<PuzzleNote>(FindObjectsInactive.Include);
            if (note == null) Warn("ไม่เจอกระดาษเครื่องพิมพ์ดีด (PuzzleNote)");
            else
            {
                Pass("กระดาษ: " + note.name);
                if (note.GetComponentInChildren<Collider>(true) == null) Fail(note.name + " ไม่มี Collider → คลิกไม่ได้");
            }
            foreach (PuzzleBook b in latch)
                if (b.GetComponentInChildren<Collider>(true) == null) Fail(b.name + " ไม่มี Collider → คลิกไม่ได้");
            if (p.latchSounds == null || p.latchSounds.Length < max - 1 || p.latchSounds.Any(c => c == null)) Warn("เสียงสลัก (Latch Sounds) ใส่ไม่ครบ");
            if (p.exitDelayAfterSolve < 3f) Warn($"Exit Delay After Solve = {p.exitDelayAfterSolve} — บทพูดตอนสำเร็จอาจอ่านไม่ทัน (แนะนำ 4)");
        }
    }

    private void CheckBreathingSetup()
    {
        group = "มินิเกมหายใจ PTSD";
        PTSDMinigameController c = UnityEngine.Object.FindFirstObjectByType<PTSDMinigameController>(FindObjectsInactive.Include);
        if (c == null) { Fail("ไม่เจอ PTSDMinigameController"); return; }
        if (c.initialZoneWidth < 12f) Warn($"Initial Zone Width = {c.initialZoneWidth} → ช่องเขียวแคบมาก ผู้เล่นพลาดง่าย (แนะนำ 20)");
        else Pass($"Initial Zone Width = {c.initialZoneWidth}");
        PTSDMinigameUI ui = UnityEngine.Object.FindFirstObjectByType<PTSDMinigameUI>(FindObjectsInactive.Include);
        if (ui != null && ui.targetZoneRect != null)
        {
            bool fixedCode = typeof(PTSDMinigameUI).GetProperty("GaugeOffsetX", Any) != null;
            float sx = ui.targetZoneRect.localScale.x;
            if (Mathf.Abs(sx - 1f) > 0.01f && !fixedCode) Fail($"กล่องเขียว Scale X = {sx} และยังไม่ได้ลงไฟล์ GreenZoneFix → ที่เห็นกว้างกว่าที่นับจริง {sx:0.##} เท่า");
            else Pass("กล่องเขียวที่เห็นตรงกับช่องที่นับจริง");
        }
        bool retry = typeof(SafeZoneTrigger).GetField("playerInside", Any) != null;
        if (retry) Pass("พลาดแล้วป้าย Hold SPACE กลับมาเอง (ลงไฟล์ SafeZoneRetry_v2 แล้ว)");
        else Fail("ยังไม่ได้ลงไฟล์ SafeZoneRetry_v2 → พลาดแล้วติดอยู่ใน PTSD");
        var zones = FindAll<SafeZoneTrigger>().Where(z => z.gameObject.activeInHierarchy).ToList();
        if (zones.Count == 0) Warn("ไม่มีจุดหายใจ (SafeZoneTrigger) ที่เปิดอยู่ตอนเริ่มเกม");
        else Pass("จุดหายใจที่เปิดอยู่: " + string.Join(" , ", zones.Select(z => z.name)));
    }

    // ═════════════════ B. ทดสอบตอนเล่น ═════════════════
    private readonly Queue<Func<bool>> steps = new Queue<Func<bool>>();
    private float waitUntil;
    private bool running;

    private void Tick()
    {
        if (!running) return;
        if (!Application.isPlaying) { running = false; steps.Clear(); Summary(); return; }
        if (Time.realtimeSinceStartup < waitUntil) return;
        if (steps.Count == 0) { running = false; Summary(); return; }
        Func<bool> step = steps.Peek();
        bool done;
        try { done = step(); }
        catch (Exception e) { Fail("ข้อผิดพลาดระหว่างทดสอบ: " + (e.InnerException ?? e).Message); done = true; }
        if (done && steps.Count > 0 && steps.Peek() == step) steps.Dequeue();
        Repaint();
    }
    private void Wait(float s) => steps.Enqueue(() => { waitUntil = Time.realtimeSinceStartup + s; return true; });
    private void Do(Action a) => steps.Enqueue(() => { a(); return true; });
    private void Group(string g) => steps.Enqueue(() => { group = g; return true; });
    private void Expect(string what, Func<bool> cond, float timeout = 3f, bool warnOnly = false)
    {
        float deadline = -1f;
        steps.Enqueue(() =>
        {
            if (deadline < 0f) deadline = Time.realtimeSinceStartup + timeout;
            if (cond()) { Pass(what); return true; }
            if (Time.realtimeSinceStartup > deadline) { if (warnOnly) Warn(what); else Fail(what); return true; }
            return false;
        });
    }

    private void RunPlay()
    {
        results.Clear(); steps.Clear(); running = true;

        // ── ภาษา ──
        Group("เปลี่ยนภาษา");
        string lang0 = null, th = null;
        Do(() =>
        {
            ILocalizationService loc = ServiceLocator.GetOptional<ILocalizationService>();
            if (loc == null) { Fail("ไม่เจอระบบภาษา"); return; }
            lang0 = loc.CurrentLanguage;
            loc.SetLanguage("Thai"); th = loc.GetText("MINION_SUSPICIOUS");
            loc.SetLanguage("English"); string en = loc.GetText("MINION_SUSPICIOUS");
            if (!string.IsNullOrEmpty(en) && en != th && en != "MINION_SUSPICIOUS") Pass($"สลับไทย ⇄ อังกฤษได้ (\"{th}\" ⇄ \"{en}\")");
            else Fail("สลับภาษาแล้วข้อความไม่เปลี่ยน");
            loc.SetLanguage(string.IsNullOrEmpty(lang0) ? "Thai" : lang0);
        });

        // ── สมุด ──
        Group("สมุด (เปิด/ปิด + เวลาเกม)");
        JournalController jc = null;
        Do(() => { jc = UnityEngine.Object.FindFirstObjectByType<JournalController>(FindObjectsInactive.Include); if (jc == null) Fail("ไม่เจอ JournalController"); else jc.Open(); });
        Expect("เปิดสมุดได้ และเกมหยุด", () => jc == null || (jc.IsOpen && Time.timeScale == 0f), 2f);
        Do(() => jc?.Close());
        Expect("ปิดสมุดได้ และเกมเดินต่อ (Time Scale = 1)", () => jc == null || (!jc.IsOpen && Time.timeScale > 0.99f), 2f);

        // ── มินิเกมหายใจ + ศัตรูหยุด ──
        Group("มินิเกมหายใจ PTSD");
        Do(() => { if (PTSDManager.Instance == null) Fail("ไม่เจอ PTSDManager"); else if (PTSDManager.Instance.currentMode == PTSDMode.None) PTSDManager.Instance.TriggerPTSDSurvival(); });
        Expect("เข้า PTSD ได้", () => PTSDManager.Instance != null && PTSDManager.Instance.currentMode != PTSDMode.None);
        Wait(1.5f);
        Do(CloseCards);
        Do(SimulateEscaped);
        Do(TeleportToSafeZone);
        Expect("ยืนในจุดหายใจแล้ว ป้าย Hold SPACE ขึ้น", () => Charger != null && Charger.isPlayerInSafeZone && PanelActive, 3f);
        Do(StartBreathing);
        Expect("มินิเกมเริ่ม", () => Ctrl != null && Ctrl.isMinigameActive);
        Wait(0.3f);
        Do(CheckEnemiesFrozen);
        Do(CheckZoneVisualPlay);
        int misses = 3;
        Do(() => misses = Ctrl != null ? Ctrl.maxFailures : 3);
        steps.Enqueue(() => { for (int i = 0; i < misses; i++) ForceHit(false); return true; });
        Expect("พลาดครบแล้วมินิเกมจบ", () => Ctrl != null && !Ctrl.isMinigameActive);
        Wait(1f);
        Expect("พลาดแล้วยังอยู่ใน PTSD", () => PTSDManager.Instance != null && PTSDManager.Instance.currentMode != PTSDMode.None, 0.5f);
        Expect("พลาดแล้วป้าย Hold SPACE กลับมาเอง", () => Charger != null && Charger.isPlayerInSafeZone && PanelActive, 2f);
        Do(StartBreathing);
        Expect("เล่นมินิเกมรอบสองได้", () => Ctrl != null && Ctrl.isMinigameActive);
        steps.Enqueue(() => { int n = Ctrl != null ? Ctrl.requiredSuccesses : 3; for (int i = 0; i < n; i++) ForceHit(true); return true; });
        Do(CloseCards);
        Expect("เล่นผ่านแล้วออกจาก PTSD", () => { CloseCards(); return PTSDManager.Instance != null && PTSDManager.Instance.currentMode == PTSDMode.None; }, 4f);
        Expect("ศัตรูกลับมาเดินได้หลังจบมินิเกม", AnyEnemyEnabledOrNone, 3f, true);
        Expect("ท่อในห้องน้ำโผล่ (Bath_Pipe_Pickup)", () => { CloseCards(); return FindActive("Bath_Pipe_Pickup"); }, 10f, true);

        // ── ปริศนาห้องเอกสาร ──
        Group("ปริศนาห้องเอกสาร");
        BookshelfPuzzle bp = null;
        List<PuzzleBook> latch = null;
        PuzzleBook decoy = null;
        Do(() =>
        {
            bp = UnityEngine.Object.FindFirstObjectByType<BookshelfPuzzle>(FindObjectsInactive.Include);
            if (bp == null) { Warn("ไม่เจอ BookshelfPuzzle — ข้าม"); steps.Clear(); return; }
            if (bp.IsSolved) { Warn("ปริศนาถูกแก้ไปแล้วในรอบเล่นนี้ — ข้าม (กด Play ใหม่แล้วทดสอบอีกครั้ง)"); steps.Clear(); return; }
            PuzzleBook[] books = (PuzzleBook[])typeof(BookshelfPuzzle).GetField("books", Any).GetValue(bp);
            latch = books.Where(b => b != null && b.latchOrder > 0).OrderBy(b => b.latchOrder).ToList();
            decoy = books.FirstOrDefault(b => b != null && b.latchOrder == 0 && !b.isCorrect);
            if (latch.Count == 0) { Warn("ยังไม่ได้ตั้ง Latch Order — ข้าม"); steps.Clear(); return; }
            bp.Enter();
        });
        Expect("เข้ามุมกล้องปริศนาได้", () => bp != null && bp.IsActive, 3f);
        Do(() =>
        {
            if (bp.requiredClue != null) bp.requiredClue.SetInspectedInstant();
            PuzzleNote n = bp.note != null ? bp.note : UnityEngine.Object.FindFirstObjectByType<PuzzleNote>(FindObjectsInactive.Include);
            if (n != null) n.SetReadInstant();
        });
        if (true)
        {
            Do(() =>
            {
                if (latch.Count < 2) return;
                ClickBook(bp, latch[0]);   // สลัก 1 ถูก
            });
            Wait(0.8f);
            Do(() =>
            {
                if (latch.Count < 2) return;
                PuzzleBook wrong = decoy != null ? decoy : latch[latch.Count - 1];
                ClickBook(bp, wrong);      // ผิด → ต้องดีดกลับ
            });
            Wait(2.5f);
            Expect("ดึงผิดแล้วสลักดีดกลับหมด", () => latch.Count < 2 || (!latch[0].IsPulled && (int)typeof(BookshelfPuzzle).GetField("latchProgress", Any).GetValue(bp) == 0), 3f);
        }
        steps.Enqueue(() =>
        {
            // ดึงตามลำดับทีละเล่ม รอให้เล่มก่อนหน้าขยับเสร็จ
            foreach (PuzzleBook b in latch) if (b.IsBusy) return false;
            int prog = (int)typeof(BookshelfPuzzle).GetField("latchProgress", Any).GetValue(bp);
            if (bp.IsSolved || prog >= latch.Count) return true;
            ClickBook(bp, latch[prog]);
            waitUntil = Time.realtimeSinceStartup + 0.6f;
            return false;
        });
        Expect("ดึงครบตามลำดับแล้วประตูลับเปิด (IsSolved)", () => bp != null && bp.IsSolved, 6f);
    }

    // ───── ตัวช่วยตอนเล่น ─────
    private static PTSDMinigameController Ctrl => UnityEngine.Object.FindFirstObjectByType<PTSDMinigameController>(FindObjectsInactive.Include);
    private static PTSDMinigameCharger Charger => UnityEngine.Object.FindFirstObjectByType<PTSDMinigameCharger>(FindObjectsInactive.Include);
    private static bool PanelActive => Charger != null && Charger.chargeUIPanel != null && Charger.chargeUIPanel.activeInHierarchy;

    private static void CloseCards()
    {
        if (!TutorialCardPresenter.AnyOpen) return;
        foreach (TutorialCardPresenter t in FindAll<TutorialCardPresenter>()) if (t.IsOpen) t.Close();
    }

    private static void SimulateEscaped()
    {
        FirstChaseStalker fc = UnityEngine.Object.FindFirstObjectByType<FirstChaseStalker>(FindObjectsInactive.Include);
        if (fc == null) return;
        if (fc.IsChasing) fc.GetType().GetMethod("StopAndHide", Any)?.Invoke(fc, null);
        fc.GetType().GetField("escapedAwaitingExit", Any)?.SetValue(fc, true);
    }

    private void TeleportToSafeZone()
    {
        SafeZoneTrigger zone = FindAll<SafeZoneTrigger>().FirstOrDefault(z => z.isActiveAndEnabled);
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (zone == null || player == null) { Fail("ไม่เจอจุดหายใจที่เปิดอยู่ หรือไม่เจอผู้เล่น"); return; }
        Collider col = zone.GetComponent<Collider>();
        Vector3 p = col != null ? col.bounds.center : zone.transform.position;
        p.y = player.transform.position.y;
        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        Rigidbody rb = player.GetComponent<Rigidbody>();
        if (rb != null) { rb.position = p; rb.linearVelocity = Vector3.zero; }
        player.transform.position = p;
        if (cc != null) cc.enabled = true;
        Physics.SyncTransforms();
    }

    private static void StartBreathing()
    {
        PTSDMinigameCharger ch = Charger;
        if (ch == null) return;
        MethodInfo m = ch.GetType().GetMethod("TriggerMinigame", Any);
        if (m != null) m.Invoke(ch, null); else Ctrl?.StartMinigame();
    }

    private static void ForceHit(bool hit)
    {
        PTSDMinigameController c = Ctrl;
        if (c == null || !c.isMinigameActive) return;
        float v = hit ? (c.targetZoneMin + c.targetZoneMax) * 0.5f
                      : (c.targetZoneMin > 15f ? c.targetZoneMin - 10f : Mathf.Min(100f, c.targetZoneMax + 10f));
        c.GetType().GetField("currentGaugeValue", Any)?.SetValue(c, v);
        c.GetType().GetMethod("CheckHit", Any)?.Invoke(c, null);
    }

    private void CheckZoneVisualPlay()
    {
        PTSDMinigameUI ui = UnityEngine.Object.FindFirstObjectByType<PTSDMinigameUI>(FindObjectsInactive.Include);
        PTSDMinigameController c = Ctrl;
        if (ui == null || c == null || ui.targetZoneRect == null || ui.backgroundRect == null) return;
        float seen = ui.targetZoneRect.rect.width * Mathf.Abs(ui.targetZoneRect.lossyScale.x);
        float real = ui.backgroundRect.rect.width * Mathf.Abs(ui.backgroundRect.lossyScale.x) * (c.targetZoneMax - c.targetZoneMin) / 100f;
        if (real <= 0.0001f) return;
        float r = seen / real;
        if (Mathf.Abs(r - 1f) <= 0.1f) Pass($"กล่องเขียวที่เห็นตรงกับช่องที่นับจริง ({r:0.00} เท่า)");
        else Fail($"กล่องเขียวที่เห็นกว้างเป็น {r:0.00} เท่าของช่องที่นับจริง");
    }

    private void CheckEnemiesFrozen()
    {
        var moving = new List<string>();
        foreach (StalkerAI s in FindAll<StalkerAI>()) if (s.gameObject.activeInHierarchy && s.enabled) moving.Add(s.name);
        foreach (PTSDMonsterAI m in FindAll<PTSDMonsterAI>()) if (m.gameObject.activeInHierarchy && m.enabled) moving.Add(m.name);
        if (moving.Count == 0) Pass("ระหว่างมินิเกม ศัตรูหยุดนิ่งทุกตัว");
        else Fail("ระหว่างมินิเกม ศัตรูยังเดินอยู่: " + string.Join(" , ", moving));
    }

    private static bool AnyEnemyEnabledOrNone()
    {
        var all = FindAll<PTSDMonsterAI>().Where(m => m.gameObject.activeInHierarchy).ToList();
        return all.Count == 0 || all.Any(m => m.enabled);
    }

    private static void ClickBook(BookshelfPuzzle bp, PuzzleBook b)
    {
        if (bp == null || b == null || b.IsBusy || b.IsPulled) return;
        typeof(BookshelfPuzzle).GetMethod("ClickLatchBook", Any)?.Invoke(bp, new object[] { b });
    }

    private static bool FindActive(string objName)
    {
        foreach (Transform t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (t.name == objName && t.gameObject.activeInHierarchy) return true;
        return false;
    }
}
#endif
