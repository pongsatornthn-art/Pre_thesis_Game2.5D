using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// [2026-12-14] ตัวจริงของ IAreaService — แปะที่ [CORE_SERVICES] (ซีนหลัก) ตัวเดียว
///
/// ย้ายพื้นที่: ล็อกผู้เล่น + หยุดมอน → จอมืด → โหลดพื้นที่ใหม่ซ้อน → คืนความจำของในพื้นที่นั้น
///   → ย้ายผู้เล่นไปจุดเกิด (กล้องตามทันที) → จำค่าของในพื้นที่เก่า แล้วปิดมัน → จอสว่าง → ปลดล็อก
/// โหลดใหม่ก่อนปิดเก่า: โหลดพลาด (ลืมใส่ซีนใน Build Settings / ไม่มีจุดเกิด) = ยังอยู่ที่เดิม ไม่ค้างกลางอากาศ
///
/// ความจำของในพื้นที่ (ลิ้นชักที่เปิด / ของที่เก็บไปแล้ว ฯลฯ) ใช้ SaveableEntity เดิม — ไม่ต้องทำอะไรเพิ่ม
/// ห้ามย้ายพื้นที่ในโลก PTSD (โลก PTSD สลับของในซีนหลักทั้งก้อน)
/// </summary>
public class AreaService : MonoBehaviour, IAreaService
{
    [Header("จอมืด (ต้องมี ScreenFader ในซีน — ไม่มี = ย้ายแบบตัดภาพเลย)")]
    [SerializeField, Min(0f)] private float fadeOutSeconds = 0.35f;
    [SerializeField, Min(0f)] private float fadeInSeconds = 0.45f;

    [Header("ข้อความ (LocalizationData.csv)")]
    [Tooltip("บทพูดตอนพยายามย้ายพื้นที่ขณะอยู่ในโลก PTSD")]
    [SerializeField] private string blockedInPtsdKey = "AREA_BLOCKED_PTSD";

    [SerializeField] private bool debugLog = true;

    private string currentArea = "";
    private bool busy;

    // ความจำของในพื้นที่ที่ปิดไปแล้ว (uuid → ข้อมูล) — คืนให้ตอนพื้นที่นั้นโหลดกลับมา · ลงไฟล์เซฟด้วย
    private readonly Dictionary<string, EntitySaveData> knownStates = new Dictionary<string, EntitySaveData>();

    /// <summary>กำลังย้ายพื้นที่ — GameplayInputGate ใช้กันเปิดสมุด/ยิง ระหว่างจอมืด</summary>
    public static bool IsTraveling { get; private set; }

    /// <summary>
    /// ซีนนี้คือพื้นที่ที่ผู้เล่นอยู่ตอนนี้ไหม (ใช้ตัดสินว่าใครคุมแสงรอบตัว ฯลฯ)
    /// อยู่ซีนหลัก = ซีน Active · อยู่พื้นที่อื่น = ซีนชื่อเดียวกับพื้นที่ · ไม่มีระบบพื้นที่ = ทุกซีนนับหมด
    /// </summary>
    public static bool IsCurrentAreaScene(Scene scene)
    {
        IAreaService areas = ServiceLocator.GetOptional<IAreaService>();
        if (areas == null) return true;
        return string.IsNullOrEmpty(areas.CurrentArea) ? scene == SceneManager.GetActiveScene() : scene.name == areas.CurrentArea;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => IsTraveling = false;

    public string CurrentArea => currentArea;
    public bool IsBusy => busy;

    public bool CanTravel
    {
        get
        {
            if (busy) return false;
            IWorldModeService world = ServiceLocator.GetOptional<IWorldModeService>();
            return world == null || !world.IsInPtsd;
        }
    }

    private void Awake()
    {
        ServiceLocator.Register<IAreaService>(this);
    }

    private void OnDestroy()
    {
        if (ServiceLocator.GetOptional<IAreaService>() == (IAreaService)this) ServiceLocator.Unregister<IAreaService>();
        IsTraveling = false;
    }

    // ═════════════════ ย้ายพื้นที่ ═════════════════

    public bool TravelTo(string area, string spawnId)
    {
        area ??= "";
        if (busy)
        {
            Debug.LogWarning($"[AreaService] กำลังย้ายพื้นที่อยู่ — ไม่รับคำสั่งไป '{area}' ซ้อน", this);
            return false;
        }

        IWorldModeService world = ServiceLocator.GetOptional<IWorldModeService>();
        if (world != null && world.IsInPtsd)
        {
            ShowLine(blockedInPtsdKey);
            return false;
        }

        if (!string.IsNullOrEmpty(area) && !Application.CanStreamedLevelBeLoaded(area))
        {
            Debug.LogError($"[AreaService] ไปพื้นที่ '{area}' ไม่ได้ — ไม่มีซีนชื่อนี้ใน Build Settings (File → Build Profiles → Scene List)", this);
            return false;
        }

        StartCoroutine(TravelRoutine(area, spawnId));
        return true;
    }

    private IEnumerator TravelRoutine(string area, string spawnId)
    {
        busy = true;
        IsTraveling = true;
        EnemyFreeze.Push();

        PlayerMovement movement = FindPlayerMovement();
        bool wasStunned = movement != null && movement.isStunned;
        if (movement != null) movement.isStunned = true;

        IScreenFader fader = ServiceLocator.GetOptional<IScreenFader>();
        if (fader == null) Debug.LogWarning("[AreaService] ไม่มี ScreenFader ในซีน — ย้ายพื้นที่แบบตัดภาพ (วางม่านดำตามวิธีในไฟล์ ScreenFader.cs)", this);
        else yield return fader.FadeOut(fadeOutSeconds);

        string from = currentArea;
        float started = Time.realtimeSinceStartup;
        bool ok = true;

        // 1. โหลดพื้นที่ใหม่ (ถ้าต่างจากเดิม)
        if (area != currentArea && !string.IsNullOrEmpty(area))
        {
            bool loaded = false;
            yield return LoadArea(area, restoreStates: true, done => loaded = done);
            ok = loaded;
        }

        // 2. ย้ายผู้เล่นไปจุดเกิด
        if (ok)
        {
            AreaSpawnPoint spawn = AreaSpawnPoint.Find(spawnId);
            if (spawn == null)
            {
                Debug.LogError($"[AreaService] ไม่เจอจุดเกิด '{spawnId}' (AreaSpawnPoint) — อยู่ที่เดิม", this);
                if (area != currentArea && !string.IsNullOrEmpty(area)) yield return UnloadArea(area, captureStates: false);
                ok = false;
            }
            else
            {
                PlacePlayer(spawn.transform);
                ApplyCameraBounds(area);
                ApplySunlight(area);
            }
        }

        // 3. ปิดพื้นที่เก่า
        if (ok && area != currentArea)
        {
            if (!string.IsNullOrEmpty(currentArea)) yield return UnloadArea(currentArea, captureStates: true);
            currentArea = area;
        }

        yield return null;   // ให้ฟิสิกส์/กล้องเห็นตำแหน่งใหม่ 1 เฟรมก่อนเปิดจอ

        if (ok)
        {
            if (debugLog) Debug.Log($"[AreaService] ย้าย '{Label(from)}' → '{Label(currentArea)}' ({(Time.realtimeSinceStartup - started) * 1000f:0} ms)", this);
            GameEventBus.Publish(new AreaChangedEvent(from, currentArea));
        }

        if (fader != null) yield return fader.FadeIn(fadeInSeconds);

        // ปลดเฉพาะล็อกที่เราใส่เอง — ถ้าเดิมถูกล็อกอยู่แล้ว (ฉากเปิด/คัทซีน) ปล่อยให้เจ้าของล็อกปลดเอง
        // (เคยคืนค่า "ล็อก" ทับ หลังฉากเปิดเกมปลดไปแล้วระหว่างจอมืด → ผู้เล่นเดินไม่ได้ค้าง)
        if (movement != null && !wasStunned) movement.isStunned = false;
        EnemyFreeze.Pop();
        IsTraveling = false;
        busy = false;
    }

    // ═════════════════ โหลด / ปิด ═════════════════

    private IEnumerator LoadArea(string area, bool restoreStates, System.Action<bool> done)
    {
        Scene existing = SceneManager.GetSceneByName(area);
        if (existing.isLoaded) { done(true); yield break; }

        AsyncOperation op = SceneManager.LoadSceneAsync(area, LoadSceneMode.Additive);
        if (op == null)
        {
            Debug.LogError($"[AreaService] โหลดซีน '{area}' ไม่ได้", this);
            done(false);
            yield break;
        }
        while (!op.isDone) yield return null;

        yield return null;   // ให้ของในพื้นที่ Awake/Start ครบก่อน (เหมือน SaveManager)

        Scene scene = SceneManager.GetSceneByName(area);
        if (restoreStates) RestoreStates(scene);

        GameEventBus.Publish(new AreaLoadedEvent(area));
        done(true);
    }

    private IEnumerator UnloadArea(string area, bool captureStates)
    {
        Scene scene = SceneManager.GetSceneByName(area);
        if (!scene.isLoaded) yield break;

        if (captureStates) CaptureStates(scene);
        GameEventBus.Publish(new AreaUnloadingEvent(area));

        AsyncOperation op = SceneManager.UnloadSceneAsync(scene);
        if (op != null) while (!op.isDone) yield return null;
    }

    // ═════════════════ ความจำของในพื้นที่ ═════════════════

    private static List<SaveableEntity> EntitiesIn(Scene scene)
    {
        var list = new List<SaveableEntity>();
        foreach (GameObject root in scene.GetRootGameObjects())
            list.AddRange(root.GetComponentsInChildren<SaveableEntity>(true));
        return list;
    }

    private void CaptureStates(Scene scene)
    {
        foreach (SaveableEntity entity in EntitiesIn(scene))
        {
            EntitySaveData data = SaveManager.CaptureEntity(entity);
            if (data != null) knownStates[data.uuid] = data;
        }
    }

    private void RestoreStates(Scene scene)
    {
        if (knownStates.Count == 0) return;
        List<SaveableEntity> entities = EntitiesIn(scene);
        if (entities.Count == 0) return;
        SaveManager.RestoreEntityStates(entities, knownStates.Values, scene);
    }

    public void AppendUnloadedStates(List<EntitySaveData> entities)
    {
        if (entities == null || knownStates.Count == 0) return;

        var present = new HashSet<string>();
        foreach (EntitySaveData e in entities) if (e != null) present.Add(e.uuid);

        foreach (KeyValuePair<string, EntitySaveData> kv in knownStates)
            if (!present.Contains(kv.Key)) entities.Add(kv.Value);
    }

    public void SeedStates(List<EntitySaveData> entities)
    {
        knownStates.Clear();
        if (entities == null) return;
        foreach (EntitySaveData e in entities)
            if (e != null && !string.IsNullOrEmpty(e.uuid)) knownStates[e.uuid] = e;
    }

    public IEnumerator LoadAreaForRestore(string area)
    {
        area ??= "";
        if (string.IsNullOrEmpty(area) || area == currentArea) yield break;

        if (!Application.CanStreamedLevelBeLoaded(area))
        {
            Debug.LogError($"[AreaService] เซฟนี้อยู่ในพื้นที่ '{area}' แต่ซีนนี้ไม่อยู่ใน Build Settings — โหลดเฉพาะซีนหลัก", this);
            yield break;
        }

        bool loaded = false;
        yield return LoadArea(area, restoreStates: false, done => loaded = done);
        if (loaded)
        {
            currentArea = area;
            ApplyCameraBounds(area);
            ApplySunlight(area);
            GameEventBus.Publish(new AreaChangedEvent("", area));   // ให้ระบบอื่น (แสง ฯลฯ) รู้ว่าเกิดในพื้นที่นี้
        }
    }

    // ═════════════════ กล้อง ═════════════════

    // ขอบเขตกล้องเดิมของซีนหลัก (กล่อง CameraBounds ของบ้าน) — จำไว้คืนตอนกลับ
    private readonly Dictionary<CinemachineConfiner3D, Collider> originalVolumes = new Dictionary<CinemachineConfiner3D, Collider>();

    /// <summary>
    /// ตัวจำกัดกล้อง (Confiner) ของกล้องผู้เล่นใช้กล่องของพื้นที่ปลายทาง (AreaCameraBounds) · กลับซีนหลัก = คืนกล่องเดิม
    /// (เคยลืม: ลงใต้ดินแล้วกล้องติดขอบบ้าน จอค้างที่ห้องสนุ้ก ทั้งที่ผู้เล่นเดินอยู่ใต้ดิน)
    /// </summary>
    private void ApplyCameraBounds(string area)
    {
        Collider volume = null;
        bool toMain = string.IsNullOrEmpty(area);
        if (!toMain)
        {
            AreaCameraBounds bounds = AreaCameraBounds.FindInScene(SceneManager.GetSceneByName(area));
            if (bounds != null) volume = bounds.Volume;
            else Debug.LogWarning($"[AreaService] พื้นที่ '{area}' ไม่มี AreaCameraBounds — กล้องจะไม่ถูกจำกัดขอบเขต", this);
        }

        foreach (CinemachineConfiner3D confiner in FindObjectsByType<CinemachineConfiner3D>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!toMain && confiner.gameObject.scene.name == area) continue;   // กล้องของพื้นที่เอง ไม่ยุ่ง
            if (!originalVolumes.ContainsKey(confiner)) originalVolumes[confiner] = confiner.BoundingVolume;
            confiner.BoundingVolume = toMain ? originalVolumes[confiner] : volume;
            confiner.enabled = confiner.BoundingVolume != null || toMain;
        }
    }

    // แดด/จันทร์ (Directional Light) ของซีนหลัก ส่องทั่วทั้งโลก รวมใต้ดินด้วย → ปิดตอนอยู่พื้นที่อื่น คืนตอนกลับ
    // (ปิดเฉพาะดวงที่เปิดอยู่ จำไว้คืนดวงเดิม ไม่ไปเปิดดวงที่คนอื่นปิดไว้)
    private readonly List<Light> sunsOffByUs = new List<Light>();

    private void ApplySunlight(string area)
    {
        if (string.IsNullOrEmpty(area))
        {
            foreach (Light l in sunsOffByUs) if (l != null) l.enabled = true;
            sunsOffByUs.Clear();
            return;
        }
        Scene main = SceneManager.GetActiveScene();
        foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (l.type != LightType.Directional || !l.enabled || l.gameObject.scene != main) continue;
            l.enabled = false;
            sunsOffByUs.Add(l);
        }
    }

    private void OnEnable() => GameEventBus.Subscribe<GameLoadedEvent>(OnGameLoaded);
    private void OnDisable() => GameEventBus.Unsubscribe<GameLoadedEvent>(OnGameLoaded);

    // โหลดเซฟในพื้นที่ซ้อน → ผู้เล่นถูกวางที่ใหม่ แต่จุดเล็งกล้องยังอยู่ที่บ้าน → ดึงมาทันที
    private void OnGameLoaded(GameLoadedEvent e)
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null) SnapCameras(player.transform);
    }

    // ═════════════════ ตัวช่วย ═════════════════

    private static PlayerMovement FindPlayerMovement()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        return player != null ? player.GetComponent<PlayerMovement>() : null;
    }

    /// <summary>หาพื้นใต้จุดเกิด แล้ววางให้ "เท้า" (ก้น collider) อยู่บนพื้นพอดี
    /// สำคัญ: ผู้เล่นล็อกแกน Y (Freeze Position Y ของ Rigidbody) — ถ้าวางจุดกลางตัวที่ระดับพื้น ตัวจะจมพื้นแล้วดันขึ้นไม่ได้ เดินไม่ได้
    /// ไม่เจอพื้น → ใช้ความสูงจุดเกิดเป็นระดับเท้าแทน</summary>
    private static Vector3 FeetOnGround(GameObject player, Vector3 spawn)
    {
        Collider body = player.GetComponent<Collider>();
        float feetBelowPivot = body != null ? player.transform.position.y - body.bounds.min.y : 0f;

        float groundY = spawn.y;
        float best = float.MaxValue;
        foreach (RaycastHit h in Physics.RaycastAll(spawn + Vector3.up * 1.5f, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(player.transform)) continue;
            if (h.distance < best) { best = h.distance; groundY = h.point.y; }
        }
        return new Vector3(spawn.x, groundY + feetBelowPivot + 0.02f, spawn.z);
    }

    /// <summary>ย้ายผู้เล่น (Rigidbody ด้วย ไม่งั้นเด้งกลับ) แล้วบอกกล้องให้ตัดไปเลย ไม่ไหลตามจากที่เดิม
    /// ย้ายแค่ตำแหน่ง ไม่หมุนตัว (ตัวละครสไปรท์ — ทิศหน้าคุมโดยสคริปต์ของปอเอง)</summary>
    private static void PlacePlayer(Transform at)
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null) return;

        Vector3 pos = FeetOnGround(player, at.position);
        player.transform.position = pos;
        if (player.TryGetComponent(out Rigidbody rb))
        {
            rb.position = pos;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
        SnapCameras(player.transform);
        Physics.SyncTransforms();
    }

    /// <summary>
    /// จุดที่กล้องตาม (เช่น CameraTarget ของปอ ที่ค่อยๆ ไหลตามผู้เล่น) ย้ายไปที่ผู้เล่นทันที + กล้องตัดภาพ ไม่ไหลจากที่เดิม
    /// (ไม่แก้สคริปต์กล้องของปอ — แค่ย้ายตำแหน่งจุดเล็งตอนวาร์ป)
    /// </summary>
    private static void SnapCameras(Transform player)
    {
        foreach (CinemachineCamera cam in FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None))
        {
            Transform t = cam.Follow;
            if (t != null && t != player && !t.IsChildOf(player)) t.position = player.position;
            cam.PreviousStateIsValid = false;
        }
    }

    private void ShowLine(string key)
    {
        if (string.IsNullOrEmpty(key)) return;
        IDialogueService dialogue = ServiceLocator.GetOptional<IDialogueService>();
        if (dialogue != null && !dialogue.IsPlaying) StartCoroutine(dialogue.PlaySimple(key, 2.5f));
    }

    private static string Label(string area) => string.IsNullOrEmpty(area) ? "ซีนหลัก" : area;
}
