using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// [2026-11-30 ปอ] โลก PTSD มืดจนแยกของไม่ออก (คอมเมนต์อาจารย์) → ตอนอยู่ใน PTSD:
///   • ไอเทมที่เก็บได้ (มี ItemHighlight อยู่แล้ว) เรืองขอบเมื่อผู้เล่นอยู่ในระยะ Item Radius (ปกติเรืองแค่ชิ้นที่ป้าย E ชี้)
///   • ประตูทุกบาน (DoorController) มีไฟดวงเล็กส่องหน้าบาน เมื่อผู้เล่นอยู่ในระยะ Door Radius
///   กลับโลกปกติ → คืนค่าเดิมทั้งหมด
///
/// ไม่ต้องแปะที่ไหน — สร้างตัวเองตอนเริ่มเกม · ใช้ ItemHighlight + shader ที่มีอยู่แล้ว
/// อยากปรับค่าใน Inspector: Create Empty ในซีน → Add Component นี้ (มีตัวในซีน = ใช้ตัวนั้นแทน)
/// </summary>
public class PTSDHighlight : MonoBehaviour
{
    [Header("ไอเทม")]
    [Tooltip("ไอเทมเรืองเมื่อผู้เล่นอยู่ใกล้กว่านี้ (เมตร)")]
    public float itemRadius = 6f;

    [Header("ประตู — แสงส่องที่ประตู (v2: เปลี่ยนจากขอบเรือง ที่ทำให้บานกลายเป็นสีฟ้าทึบ)")]
    public bool highlightDoors = true;
    [Tooltip("ประตูมีไฟส่องเมื่อผู้เล่นอยู่ใกล้กว่านี้ (เมตร)")]
    public float doorRadius = 7f;
    public Color doorLightColor = new Color(1f, 0.9f, 0.75f);
    [Min(0f)] public float doorLightIntensity = 1.6f;
    [Tooltip("ไฟส่องไกลแค่ไหน (เมตร) — เล็กๆ ให้สว่างแค่บานกับวงกบ")]
    [Min(0.1f)] public float doorLightRange = 2.2f;
    [Tooltip("ไฟลอยห่างหน้าบาน (เมตร) — ทั้งสองฝั่ง")]
    [Min(0f)] public float doorLightOffset = 0.7f;
    [Min(0.1f)] public float doorFadeSpeed = 3f;

    [Header("ไอเทม — ไม่ให้เรืองทะลุกำแพง (v3)")]
    [Tooltip("เรืองเฉพาะของที่ 'มองเห็น' จากตัวผู้เล่น — ยิงเส้นจากผู้เล่นไปหาไอเทม ถ้าชนกำแพง/ประตูปิด = ไม่เรือง")]
    public bool requireLineOfSight = true;
    [Tooltip("ความสูงจุดเริ่มยิงเส้นจากเท้าผู้เล่น (เมตร)")]
    public float eyeHeight = 1.0f;
    [Tooltip("สิ่งกีดขวางที่อยู่ใกล้ไอเทมเกินนี้ไม่นับ (เช่นโต๊ะที่วางของ) (เมตร)")]
    public float ignoreNearItem = 0.6f;
    [Tooltip("Layer ที่นับเป็นสิ่งกีดขวาง (ค่าเริ่ม = ทุก Layer)")]
    public LayerMask blockMask = ~0;

    [Header("Debug")]
    public bool debugLog = false;

    private struct Saved
    {
        public ItemHighlight h;
        public ItemHighlight.Mode mode;
        public float nearRadius;
    }

    private static PTSDHighlight instance;
    private readonly List<Saved> savedItems = new List<Saved>();
    private readonly Dictionary<DoorController, Light[]> doorLights = new Dictionary<DoorController, Light[]>();
    private float doorFade;   // 0..1 รวมทุกบาน (เข้า/ออก PTSD)
    private bool applied;
    private float nextRescan;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (instance != null) return;
        // ในซีนมีตัวตั้งค่าอยู่แล้ว (แปะเองเพื่อปรับใน Inspector) → ใช้ตัวนั้น
        instance = FindFirstObjectByType<PTSDHighlight>();
        if (instance != null) return;
        GameObject go = new GameObject("[PTSDHighlight]") { hideFlags = HideFlags.HideInHierarchy };
        DontDestroyOnLoad(go);
        instance = go.AddComponent<PTSDHighlight>();
    }

    private void Awake()
    {
        if (instance != null && instance != this) { Destroy(this); return; }
        instance = this;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        if (instance == this) instance = null;
    }

    private void OnSceneLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m)
    {
        savedItems.Clear();
        doorLights.Clear();
        applied = false;
    }

    private void Update()
    {
        IWorldModeService world = ServiceLocator.GetOptional<IWorldModeService>();
        bool inPtsd = world != null && world.IsInPtsd;

        if (inPtsd && !applied) { Apply(); applied = true; nextRescan = Time.time + 2f; }
        else if (!inPtsd && applied) { Restore(); applied = false; }
        else if (inPtsd && Time.time >= nextRescan)
        {
            Apply();   // ไอเทม/ประตูที่เพิ่งโผล่ระหว่างอยู่ใน PTSD
            nextRescan = Time.time + 2f;
        }
        UpdateDoorLights(inPtsd);
        if (inPtsd) UpdateItems();
    }

    private readonly RaycastHit[] hits = new RaycastHit[16];

    private void UpdateItems()
    {
        if (player == null)
        {
            PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
            if (pm != null) player = pm.transform;
        }
        bool blocked = IsGameplayBlocked();
        foreach (Saved s in savedItems)
        {
            if (s.h == null) continue;
            bool on = false;
            if (!blocked && player != null)
            {
                Vector3 d = s.h.transform.position - player.position; d.y = 0f;
                on = d.sqrMagnitude <= itemRadius * itemRadius && (!requireLineOfSight || CanSee(s.h));
            }
            s.h.SetHighlighted(on);
        }
    }

    private bool CanSee(ItemHighlight h)
    {
        Vector3 from = player.position + Vector3.up * eyeHeight;
        Vector3 to = h.target != null ? h.target.bounds.center : h.transform.position;
        Vector3 dir = to - from;
        float dist = dir.magnitude;
        if (dist < 0.05f) return true;
        int n = Physics.RaycastNonAlloc(from, dir / dist, hits, dist, blockMask, QueryTriggerInteraction.Ignore);
        ItemPickup pk = h.GetComponentInParent<ItemPickup>();
        Transform item = pk != null ? pk.transform : h.transform;
        for (int i = 0; i < n; i++)
        {
            Transform t = hits[i].transform;
            if (t == null) continue;
            if (t.IsChildOf(player) || player.IsChildOf(t)) continue;       // ตัวผู้เล่นเอง
            if (t.IsChildOf(item) || t.IsChildOf(h.transform)) continue;     // ตัวไอเทมเอง
            if (dist - hits[i].distance <= ignoreNearItem) continue;          // โต๊ะ/ชั้นที่ของวางอยู่
            return false;                                                     // ชนกำแพง/ประตูปิด
        }
        return true;
    }

    private static bool IsGameplayBlocked()
    {
        if (PauseManager.Instance != null && PauseManager.Instance.IsPaused) return true;
        if (GameplayInputGate.Blocked || JournalController.IsAnyOpen) return true;
        if (StoryCloseUpView.Active != null) return true;
        if (StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying) return true;
        return false;
    }

    private Transform player;

    private void UpdateDoorLights(bool inPtsd)
    {
        if (doorLights.Count == 0) return;
        doorFade = Mathf.MoveTowards(doorFade, inPtsd && highlightDoors ? 1f : 0f, Time.unscaledDeltaTime * doorFadeSpeed);
        if (player == null)
        {
            PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
            if (pm != null) player = pm.transform;
        }
        foreach (KeyValuePair<DoorController, Light[]> kv in doorLights)
        {
            float near = 0f;
            if (doorFade > 0f && kv.Key != null && player != null)
            {
                Vector3 dp = kv.Key.transform.position - player.position; dp.y = 0f;
                near = 1f - Mathf.Clamp01((dp.magnitude - doorRadius * 0.6f) / (doorRadius * 0.4f));   // ค่อยๆ สว่างช่วงขอบระยะ
            }
            float k = doorFade * near;
            foreach (Light l in kv.Value)
            {
                if (l == null) continue;
                l.intensity = doorLightIntensity * k;
                l.enabled = k > 0.01f;
            }
        }
    }

    private Light[] MakeDoorLights(DoorController d)
    {
        // กลางบาน + แนวหน้าประตู จากกรอบโมเดลตอนปิด (ด้านที่บางสุด = แนวหน้าประตู)
        Bounds b = default; bool any = false;
        foreach (Renderer r in d.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer || r is SpriteRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        Vector3 c = any ? b.center : d.transform.position + Vector3.up;
        Vector3 n = any && b.size.x < b.size.z ? Vector3.right : Vector3.forward;

        Light[] ls = new Light[2];
        for (int i = 0; i < 2; i++)
        {
            GameObject go = new GameObject("PTSD_DoorLight");
            go.transform.SetParent(transform, false);   // ไม่เป็นลูกของประตู (บานหมุนแล้วไฟจะหมุนตาม)
            go.transform.position = c + n * (i == 0 ? doorLightOffset : -doorLightOffset) + Vector3.up * 0.3f;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = doorLightColor;
            l.range = doorLightRange;
            l.intensity = 0f;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForcePixel;
            l.enabled = false;
            ls[i] = l;
        }
        return ls;
    }

    private void Apply()
    {
        int items = 0, doors = 0;

        // ไอเทม: ใช้ ItemHighlight เดิม เปลี่ยนเป็น "เรืองเมื่อใกล้"
        foreach (ItemHighlight h in FindObjectsByType<ItemHighlight>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (h == null || IsSaved(h)) continue;
            if (h.GetComponentInParent<ItemPickup>() == null) continue;      // เฉพาะของที่เก็บได้
            if (h.mode != ItemHighlight.Mode.PickupTarget) continue;          // โหมดอื่นมีคนตั้งใจไว้ ไม่ยุ่ง
            savedItems.Add(new Saved { h = h, mode = h.mode, nearRadius = h.nearRadius });
            h.nearRadius = itemRadius;
            h.SetHighlighted(false);   // โหมด Manual — สคริปต์นี้ตัดสินเองว่าเรืองไหม (ระยะ + มองเห็น)
            items++;
        }

        // ประตู: ไฟดวงเล็กส่องหน้าบานทั้งสองฝั่ง (สร้างครั้งเดียว) — เปิดเฉพาะ PTSD + ผู้เล่นอยู่ใกล้
        if (highlightDoors)
        {
            foreach (DoorController d in FindObjectsByType<DoorController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (d == null || doorLights.ContainsKey(d)) continue;
                doorLights[d] = MakeDoorLights(d);
                doors++;
            }
        }

        if (debugLog && (items > 0 || doors > 0)) Debug.Log($"[PTSDHighlight] เข้า PTSD: ไอเทมเรือง {items} ชิ้น · ประตู {doors} บาน");
    }

    private void Restore()
    {
        foreach (Saved s in savedItems)
        {
            if (s.h == null) continue;
            s.h.mode = s.mode;
            s.h.nearRadius = s.nearRadius;
        }
        savedItems.Clear();


        if (debugLog) Debug.Log("[PTSDHighlight] ออกจาก PTSD: คืนไฮไลต์เดิม");
    }

    private bool IsSaved(ItemHighlight h)
    {
        foreach (Saved s in savedItems) if (s.h == h) return true;
        return false;
    }
}
