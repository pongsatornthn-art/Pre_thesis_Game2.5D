#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>
/// [2026-12-10] ปุ่มทดสอบอัตโนมัติ — มินิเกมหายใจ (PTSD ครั้งแรก)
/// เมนู: Tools → ทดสอบ → มินิเกมหายใจ PTSD
/// อยู่ในโฟลเดอร์ Editor = ใช้ในตัวแก้ไขเท่านั้น ไม่ติดไปในตัวเกมตอน Build · ไม่แก้ฉาก ไม่แก้ไฟล์อะไรเลย
/// ทำงานตอนกด Play เท่านั้น: เข้า PTSD → วาร์ปไปจุดหายใจ → บังคับพลาดครบ → เช็คป้ายกลับมา → บังคับผ่าน → เช็คออก PTSD + ท่อโผล่
/// ผลขึ้นใน Console: [ทดสอบ] ✔ ผ่าน / ✘ ไม่ผ่าน
/// </summary>
public class PTSDBreathingAutoTest : EditorWindow
{
    [MenuItem("Tools/ทดสอบ/มินิเกมหายใจ PTSD")]
    private static void Open() => GetWindow<PTSDBreathingAutoTest>("ทดสอบหายใจ PTSD");

    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    // ───── ขั้นตอนอัตโนมัติ (เดินทีละขั้นผ่าน EditorApplication.update) ─────
    private readonly Queue<Func<bool>> steps = new Queue<Func<bool>>();   // คืน true = ขั้นนี้เสร็จ ไปขั้นถัดไป
    private float waitUntil;
    private int pass, fail;
    private bool running;
    private string status = "";

    private void OnEnable() => EditorApplication.update += Tick;
    private void OnDisable() => EditorApplication.update -= Tick;

    private void OnGUI()
    {
        EditorGUILayout.HelpBox("กด Play ก่อน แล้วค่อยกดปุ่ม · ผลอยู่ใน Console\nทดสอบอัตโนมัติใช้เวลาประมาณ 15 วินาที", MessageType.Info);
        GUI.enabled = Application.isPlaying && !running;
        if (GUILayout.Button("▶ ทดสอบอัตโนมัติทั้งหมด", GUILayout.Height(36))) RunAll();
        GUILayout.Space(8);
        EditorGUILayout.LabelField("กดทีละขั้นเอง", EditorStyles.boldLabel);
        if (GUILayout.Button("1. เข้า PTSD")) EnterPtsd();
        if (GUILayout.Button("2. วาร์ปไปจุดหายใจ")) TeleportToSafeZone();
        if (GUILayout.Button("3. เริ่มมินิเกม (ข้ามกด Space ค้าง)")) StartBreathing();
        if (GUILayout.Button("4. บังคับพลาด 1 ครั้ง")) ForceHit(false);
        if (GUILayout.Button("5. บังคับโดน 1 ครั้ง")) ForceHit(true);
        if (GUILayout.Button("เช็คขนาดกล่องเขียว")) CheckZoneVisual();
        GUI.enabled = true;
        if (running && GUILayout.Button("หยุดทดสอบ")) { steps.Clear(); running = false; }
        if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, fail > 0 ? MessageType.Warning : MessageType.None);
    }

    private void Tick()
    {
        if (!running) return;
        if (!Application.isPlaying) { running = false; steps.Clear(); return; }
        CloseTutorialCards();   // การ์ดสอนหยุดเวลาเกม → ปิดให้เอง ไม่งั้นการเปลี่ยนโลกค้าง
        if (Time.realtimeSinceStartup < waitUntil) return;
        if (steps.Count == 0)
        {
            running = false;
            string msg = fail == 0 ? $"✔ ผ่านทั้งหมด {pass} ข้อ" : $"✘ ไม่ผ่าน {fail} ข้อ · ผ่าน {pass} ข้อ";
            Log(msg, fail == 0);
            status = msg;
            Repaint();
            return;
        }
        try { if (steps.Peek()()) steps.Dequeue(); }
        catch (Exception e) { Fail("เกิดข้อผิดพลาดระหว่างทดสอบ: " + e.Message); steps.Clear(); }
    }

    private void Wait(float sec) => steps.Enqueue(() => { waitUntil = Time.realtimeSinceStartup + sec; return true; });
    private void Do(Action a) => steps.Enqueue(() => { a(); return true; });
    /// <summary>รอจนเงื่อนไขเป็นจริง (สูงสุด timeout วินาที) แล้วบันทึกผ่าน/ไม่ผ่าน</summary>
    private void Expect(string what, Func<bool> cond, float timeout = 3f)
    {
        float deadline = -1f;
        steps.Enqueue(() =>
        {
            if (deadline < 0f) deadline = Time.realtimeSinceStartup + timeout;
            if (cond()) { Pass(what); return true; }
            if (Time.realtimeSinceStartup > deadline) { Fail(what); return true; }
            return false;
        });
    }

    private void RunAll()
    {
        steps.Clear(); pass = fail = 0; running = true; status = "กำลังทดสอบ…";
        Log("เริ่มทดสอบมินิเกมหายใจ PTSD", true);

        Do(EnterPtsd);
        Expect("เข้า PTSD ได้", () => Mgr != null && Mgr.currentMode != PTSDMode.None);
        Wait(1.5f);
        Do(SimulateFirstChaseEscaped);
        Do(TeleportToSafeZone);
        Expect("ยืนในจุดหายใจแล้ว ป้าย Hold SPACE ขึ้น", () => Charger != null && Charger.isPlayerInSafeZone && PanelActive);

        Do(StartBreathing);
        Expect("มินิเกมเริ่ม", () => Ctrl != null && Ctrl.isMinigameActive);
        Wait(0.2f);
        Do(CheckZoneVisual);

        int misses = Ctrl != null ? Ctrl.maxFailures : 3;
        for (int i = 0; i < misses; i++) { Do(() => ForceHit(false)); Wait(0.25f); }
        Expect("พลาดครบแล้วมินิเกมจบ", () => Ctrl != null && !Ctrl.isMinigameActive);
        Wait(1f);
        Expect("พลาดแล้วยังอยู่ใน PTSD (ไม่ออกเอง)", () => Mgr != null && Mgr.currentMode != PTSDMode.None, 0.5f);
        Expect("พลาดแล้วป้าย Hold SPACE กลับมาเอง (ไม่ต้องเดินออก-เข้าใหม่)", () => Charger != null && Charger.isPlayerInSafeZone && PanelActive, 2f);

        Do(StartBreathing);
        Expect("เล่นมินิเกมรอบสองได้", () => Ctrl != null && Ctrl.isMinigameActive);
        int hits = Ctrl != null ? Ctrl.requiredSuccesses : 3;
        for (int i = 0; i < hits; i++) { Do(() => ForceHit(true)); Wait(0.25f); }
        Expect("เล่นผ่านแล้วออกจาก PTSD", () => Mgr != null && Mgr.currentMode == PTSDMode.None, 3f);
        Expect("ท่อในห้องน้ำโผล่ (Bath_Pipe_Pickup)", () => FindActive("Bath_Pipe_Pickup"), 10f);
    }

    // ───── ขั้นย่อย ─────
    private static PTSDManager Mgr => PTSDManager.Instance;
    private static PTSDMinigameController Ctrl => UnityEngine.Object.FindFirstObjectByType<PTSDMinigameController>(FindObjectsInactive.Include);
    private static PTSDMinigameCharger Charger => UnityEngine.Object.FindFirstObjectByType<PTSDMinigameCharger>(FindObjectsInactive.Include);
    private static bool PanelActive => Charger != null && Charger.chargeUIPanel != null && Charger.chargeUIPanel.activeInHierarchy;

    private void EnterPtsd()
    {
        if (Mgr == null) { Fail("ไม่เจอ PTSDManager ในฉาก"); return; }
        if (Mgr.currentMode == PTSDMode.None) Mgr.TriggerPTSDSurvival();
    }

    /// <summary>ทำเหมือนผู้เล่นหนีผีเข้าครัวสำเร็จ — ไม่งั้นออก PTSD แล้วฉากต่อ/ธงเปิดท่อจะไม่ทำงาน</summary>
    private void SimulateFirstChaseEscaped()
    {
        FirstChaseStalker fc = UnityEngine.Object.FindFirstObjectByType<FirstChaseStalker>(FindObjectsInactive.Include);
        if (fc == null) { Log("ไม่เจอ FirstChaseStalker — ข้ามการจำลองหนีผี (ข้อเช็คท่ออาจไม่ผ่าน)", false); return; }
        if (fc.IsChasing) fc.GetType().GetMethod("StopAndHide", Any)?.Invoke(fc, null);
        fc.GetType().GetField("escapedAwaitingExit", Any)?.SetValue(fc, true);
    }

    private void TeleportToSafeZone()
    {
        SafeZoneTrigger zone = null;
        foreach (SafeZoneTrigger z in UnityEngine.Object.FindObjectsByType<SafeZoneTrigger>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (z.isActiveAndEnabled) { zone = z; break; }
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

    private void StartBreathing()
    {
        PTSDMinigameCharger ch = Charger;
        if (ch == null) { Fail("ไม่เจอ PTSDMinigameCharger"); return; }
        // เหมือนกด Space ค้างจนหลอดเต็ม
        MethodInfo m = ch.GetType().GetMethod("TriggerMinigame", Any);
        if (m != null) m.Invoke(ch, null);
        else Ctrl?.StartMinigame();
    }

    private void ForceHit(bool hit)
    {
        PTSDMinigameController c = Ctrl;
        if (c == null || !c.isMinigameActive) return;
        float v = hit ? (c.targetZoneMin + c.targetZoneMax) * 0.5f
                      : (c.targetZoneMin > 15f ? c.targetZoneMin - 10f : Mathf.Min(100f, c.targetZoneMax + 10f));
        c.GetType().GetField("currentGaugeValue", Any)?.SetValue(c, v);
        c.GetType().GetMethod("CheckHit", Any)?.Invoke(c, null);
    }

    /// <summary>กล่องเขียวที่ตาเห็น กว้างเท่าช่องที่เกมนับจริงไหม (คลาดได้ 10%)</summary>
    private void CheckZoneVisual()
    {
        PTSDMinigameUI ui = UnityEngine.Object.FindFirstObjectByType<PTSDMinigameUI>(FindObjectsInactive.Include);
        PTSDMinigameController c = Ctrl;
        if (ui == null || c == null || ui.targetZoneRect == null || ui.backgroundRect == null) { Fail("ไม่เจอ UI มินิเกม"); return; }
        float seen = ui.targetZoneRect.rect.width * Mathf.Abs(ui.targetZoneRect.lossyScale.x);
        float real = ui.backgroundRect.rect.width * Mathf.Abs(ui.backgroundRect.lossyScale.x) * (c.targetZoneMax - c.targetZoneMin) / 100f;
        if (real <= 0.0001f) { Fail("ช่องจริงกว้าง 0"); return; }
        float ratio = seen / real;
        string what = $"กล่องเขียวที่เห็น ตรงกับช่องที่นับจริง (เห็น {ratio:0.00} เท่าของจริง)";
        if (Mathf.Abs(ratio - 1f) <= 0.1f) Pass(what); else Fail(what);
        Log($"ช่องที่นับจริงกว้าง {c.targetZoneMax - c.targetZoneMin:0.#}% ของหลอด (Initial Zone Width = {c.initialZoneWidth})", true);
    }

    private static void CloseTutorialCards()
    {
        if (!TutorialCardPresenter.AnyOpen) return;
        foreach (TutorialCardPresenter t in UnityEngine.Object.FindObjectsByType<TutorialCardPresenter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.IsOpen) t.Close();
    }

    private static bool FindActive(string objName)
    {
        foreach (Transform t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (t.name == objName && t.gameObject.activeInHierarchy) return true;
        return false;
    }

    private void Pass(string what) { pass++; Log("✔ ผ่าน: " + what, true); }
    private void Fail(string what) { fail++; Log("✘ ไม่ผ่าน: " + what, false); }
    private static void Log(string msg, bool ok)
    {
        if (ok) Debug.Log("<color=#7CFC00>[ทดสอบ]</color> " + msg);
        else Debug.LogWarning("[ทดสอบ] " + msg);
    }
}
#endif
