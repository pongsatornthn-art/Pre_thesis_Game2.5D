using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// ระบบหลบซ่อนตัวในมุมมอง First-Person (ตู้ล็อกเกอร์ / ใต้โต๊ะ)
///
/// วิธีทำงาน:
///   • กด [E] ได้เฉพาะตอนอยู่ในโหมด PTSD (onlyInPtsd = true) เพื่อไม่ให้ปุ่มชนกับการเก็บของบนโต๊ะในโหมดปกติ
///   • กดแล้ววาร์ปเข้าจุดแอบ + ตัดเข้ามุมมอง First-Person ทันที (ผ่าน FirstPersonModeController + PlayerVisibility แบบเดียวกับโต๊ะเซฟ)
///   • มองซ้าย/ขวาได้จำกัดมุม + กล้องสั่นเบาๆ แบบคนตัวสั่น (และสั่นแรงขึ้นเมื่อผีเดินเข้ามาใกล้)
///   • ระหว่างแอบ ผี (PTSDMonsterAI / StalkerAI) จะมองไม่เห็นและไม่ได้ยินผู้เล่น
///   • กด [E] หรือ [ESC] เพื่อออกจากที่ซ่อน (และออกอัตโนมัติถ้าหลุดจากโหมด PTSD)
///   • เตรียมระบบ "ผีสุ่มมาเปิดเจอถ้าแอบนานเกิน" ไว้พร้อมแล้ว (ปิดไว้เป็นค่าเริ่มต้น — ติ๊ก enableRandomDiscovery ใน Inspector เมื่อพร้อมใช้)
///
/// วิธีตั้งค่าด่วนใน Unity: เลือกโมเดลตู้หรือโต๊ะ → เมนู Tools > Stealth > สร้างจุดแอบ: ตู้ล็อกเกอร์ / ใต้โต๊ะ
/// </summary>
[DisallowMultipleComponent]
public class HidingSpot : MonoBehaviour
{
    public enum SpotType
    {
        Locker,
        UnderTable
    }

    // ───────────────────────── สถานะกลาง (ให้ AI และ GameplayInputGate เช็ค) ─────────────────────────

    /// <summary>ผู้เล่นกำลังหลบซ่อนอยู่ในจุดแอบใดจุดแอบหนึ่งหรือไม่</summary>
    public static bool IsPlayerHidden { get; private set; }

    /// <summary>จุดแอบที่ผู้เล่นกำลังแอบอยู่ในตอนนี้ (null = ไม่ได้แอบ)</summary>
    public static HidingSpot ActiveSpot { get; private set; }

    /// <summary>ยิงเมื่อผีสุ่มเปิดเจอผู้เล่นในจุดแอบ (ใช้ต่อยอดในอนาคต)</summary>
    public static event Action<HidingSpot> OnPlayerDiscovered;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsPlayerHidden = false;
        ActiveSpot = null;
        OnPlayerDiscovered = null;
        cachedHintCanvas = null;
        cachedHintText = null;
    }

    /// <summary>บังคับออกจากจุดแอบที่กำลังใช้อยู่ (ถ้ามี)</summary>
    public static void ForceExitActive()
    {
        if (ActiveSpot != null) ActiveSpot.ExitHide();
    }

    // ───────────────────────── ตั้งค่าจุดแอบ ─────────────────────────

    [Header("ประเภทจุดแอบ")]
    [Tooltip("Locker = ตู้ล็อกเกอร์ (มุมมองแคบกว่า) · UnderTable = ใต้โต๊ะ (มุมมองกว้างกว่า ระดับต่ำ)")]
    public SpotType spotType = SpotType.Locker;

    [Header("เงื่อนไข PTSD")]
    [Tooltip("ติ๊ก = กดแอบได้เฉพาะช่วงติดสถานะ PTSD เท่านั้น (ไม่ชนการเก็บของตามโต๊ะในโหมดปกติ)")]
    public bool onlyInPtsd = true;
    [Tooltip("อนุญาตให้แอบในโหมด PTSD แบบเนื้อเรื่อง (Narrative Type B) ด้วยหรือไม่")]
    public bool allowInNarrativePtsd = true;

    [Header("จุดวาร์ป & กล้อง First-Person")]
    [Tooltip("GameObject กล้อง First-Person ข้างในตู้/ใต้โต๊ะ (ต้องมี Camera · ปิดไว้ตอนเริ่มเกม · เว้นว่าง = สร้างให้อัตโนมัติ)")]
    public GameObject hideCamera;
    [Tooltip("จุดที่วาร์ปผู้เล่นไปซ่อน (เว้นว่าง = ใช้ตำแหน่งของวัตถุนี้)")]
    public Transform hidePoint;
    [Tooltip("จุดที่ผู้เล่นจะยืนตอนออกจากที่ซ่อน (เว้นว่าง = กลับจุดที่ยืนก่อนกดแอบ)")]
    public Transform exitPoint;

    [Header("ระยะกดแอบ & ป้าย [E]")]
    [Tooltip("ระยะกดแอบ (เมตร) — ใช้เมื่อวัตถุนี้ไม่มี Collider แบบ Is Trigger")]
    [Min(0.5f)] public float interactRadius = 1.8f;
    [Tooltip("ความสูงป้ายลอย [E] เหนือจุดอ้างอิง (เมตร)")]
    public float promptHeight = 1.6f;
    [Tooltip("จุดอ้างอิงป้ายลอย (เว้นว่าง = ตัวนี้เอง)")]
    public Transform promptAnchor;
    [Tooltip("คีย์ข้อความป้าย [E] ใน LocalizationData.csv (เว้นว่าง = ใช้ตาม SpotType: PROMPT_HIDE_LOCKER / PROMPT_HIDE_TABLE)")]
    public string customPromptKey;

    [Header("การหันมองในที่ซ่อน (First-Person)")]
    public bool allowLookAround = true;
    [Min(1f)] public float lookSensitivity = 120f;
    [Range(0f, 85f)] public float maxLookYaw = 28f;
    [Range(0f, 45f)] public float maxLookPitch = 15f;

    [Header("กล้องสั่นเบาๆ แบบคนตัวสั่น (Tremble)")]
    public bool enableTremble = true;
    [Tooltip("ระยะสั่นตำแหน่งกล้อง (เมตร) — ค่าเล็กๆ ประมาณ 0.005–0.012")]
    [Range(0f, 0.05f)] public float tremblePositionAmount = 0.007f;
    [Tooltip("มุมสั่นของกล้อง (องศา) — ค่าเล็กๆ ประมาณ 0.3–0.8")]
    [Range(0f, 3f)] public float trembleRotationAmount = 0.45f;
    [Tooltip("ความเร็วการสั่นพื้นฐาน")]
    [Min(0.1f)] public float trembleSpeed = 3.2f;
    [Tooltip("รัศมีตรวจผีรอบตัว (เมตร) — ยิ่งผีเข้าใกล้ กล้องยิ่งสั่นแรงขึ้น")]
    [Min(1f)] public float fearBoostRadius = 8f;
    [Tooltip("ตัวคูณความแรงสั่นสูงสุดตอนผีอยู่ใกล้มาก")]
    [Range(1f, 5f)] public float fearTrembleMultiplier = 2.5f;

    [Header("เสียง (เว้นว่างได้)")]
    public AudioClip enterSound;
    public AudioClip exitSound;
    [Range(0f, 1f)] public float soundVolume = 0.8f;
    [Tooltip("เสียงหายใจถี่/หอบวนลูประหว่างแอบ (เว้นว่าง = เงียบ)")]
    public AudioClip breathingLoopClip;
    [Range(0f, 1f)] public float breathingVolume = 0.45f;

    [Header("อนาคต: ผีสุ่มมาเปิดเจอถ้าแอบนานเกิน (ปิดไว้ก่อน)")]
    [Tooltip("ปิด = ผีมองไม่เห็นและไม่เปิดเจอ · เปิด = หลังแอบครบ Safe Hide Seconds ถ้ามีผีอยู่ใกล้จะมีโอกาสสุ่มเปิดเจอ")]
    public bool enableRandomDiscovery = false;
    [Tooltip("ช่วงปลอดภัยเริ่มต้นก่อนเริ่มสุ่ม (วินาที)")]
    [Min(0f)] public float safeHideSeconds = 12f;
    [Tooltip("ความถี่ในการสุ่มเช็ค (วินาที)")]
    [Min(0.5f)] public float discoveryCheckInterval = 3f;
    [Tooltip("ผีต้องอยู่ใกล้กว่านี้ (เมตร) ถึงจะสุ่มมาเปิดเจอได้")]
    [Min(1f)] public float discoveryRadius = 6f;
    [Tooltip("โอกาสถูกเปิดเจอต่อรอบการสุ่ม (0..1)")]
    [Range(0f, 1f)] public float discoveryChancePerCheck = 0.25f;

    [Header("Events")]
    public UnityEvent onEnterHide;
    public UnityEvent onExitHide;
    public UnityEvent onDiscovered;

    // ───────────────────────── สถานะภายใน ─────────────────────────

    private const float ExitDebounceSeconds = 0.25f;
    private const float EnemyScanInterval = 0.25f;

    private bool isHiding;
    private bool hasTriggerCollider;
    private bool playerInTrigger;
    private Transform cachedPlayer;

    private Vector3 baseCamLocalPos;
    private Quaternion baseCamLocalRot;
    private bool camPoseCaptured;

    private float lookYaw;
    private float lookPitch;
    private float trembleSeed;
    private float enteredAt;
    private float fearFactor;
    private float nextEnemyScanAt;
    private float nextDiscoveryCheckAt;

    private AudioSource breathingSource;

    // UI บอกปุ่มออกด้านล่างจอ (สร้างครั้งเดียว ใช้ร่วมกันทุกจุดแอบ)
    private static Canvas cachedHintCanvas;
    private static TMP_Text cachedHintText;

    private void Reset()
    {
        ApplyTypeDefaults();
    }

    [ContextMenu("ปรับค่ามาตรฐานตามชนิดจุดแอบ")]
    public void ApplyTypeDefaults()
    {
        if (spotType == SpotType.Locker)
        {
            maxLookYaw = 28f;
            maxLookPitch = 15f;
            promptHeight = 1.6f;
            tremblePositionAmount = 0.007f;
            trembleRotationAmount = 0.45f;
        }
        else
        {
            maxLookYaw = 50f;
            maxLookPitch = 12f;
            promptHeight = 1.1f;
            tremblePositionAmount = 0.006f;
            trembleRotationAmount = 0.35f;
        }
    }

    private void Awake()
    {
        foreach (Collider c in GetComponents<Collider>())
        {
            if (c.isTrigger) { hasTriggerCollider = true; break; }
        }

        if (hideCamera != null)
        {
            PrepareHideCamera(hideCamera);
            hideCamera.SetActive(false);
        }
    }

    private void OnEnable()
    {
        PTSDManager.OnPTSDStateChanged += HandlePtsdStateChanged;
    }

    private void OnDisable()
    {
        PTSDManager.OnPTSDStateChanged -= HandlePtsdStateChanged;
        HideInteractPrompt();
        playerInTrigger = false;
        if (isHiding) ExitHide();
    }

    private void OnDestroy()
    {
        PTSDManager.OnPTSDStateChanged -= HandlePtsdStateChanged;
        HideInteractPrompt();
        if (isHiding) ExitHide();
    }

    private void HandlePtsdStateChanged(bool inPtsd)
    {
        // ออกจากโหมด PTSD ระหว่างแอบ → ออกจากที่ซ่อนอัตโนมัติ (ไม่ค้างในมุม FPS ในโลกปกติ)
        if (!inPtsd && isHiding && onlyInPtsd)
            ExitHide();
    }

    private void Update()
    {
        if (isHiding)
        {
            UpdateWhileHiding();
            return;
        }

        // ถ้าไม่เข้าเงื่อนไข PTSD หรือผู้เล่นกำลังยุ่งอยู่กับอย่างอื่น → ซ่อนป้ายและไม่รับปุ่มใดๆ
        if (!CanOfferHide())
        {
            HideInteractPrompt();
            return;
        }

        IInteractPromptService prompt = ServiceLocator.GetOptional<IInteractPromptService>();
        if (prompt != null)
        {
            Transform anchor = promptAnchor != null ? promptAnchor : transform;
            prompt.Show(this, anchor, Vector3.up * promptHeight, PromptKey.Pickup, GetPromptKey());
        }

        if (InteractInput.PickupPressed && (prompt == null || !prompt.IsOtherShown(this, PromptKey.Pickup)))
        {
            EnterHide();
        }
    }

    private void LateUpdate()
    {
        if (!isHiding || hideCamera == null) return;
        UpdateCameraLookAndTremble();
    }

    // ───────────────────────── เข้า / ออก ที่ซ่อน ─────────────────────────

    public void EnterHide()
    {
        if (isHiding || IsPlayerHidden) return;

        FirstPersonModeController fp = FirstPersonModeController.Instance;
        if (fp == null)
        {
            Debug.LogError("[HidingSpot] ไม่พบ FirstPersonModeController ในซีน — ตัดเข้ามุมมอง FPS ไม่ได้", this);
            return;
        }
        if (fp.IsActive) return;

        EnsureHideCamera();
        CaptureBaseCameraPose();
        HideInteractPrompt();

        isHiding = true;
        IsPlayerHidden = true;
        ActiveSpot = this;
        lookYaw = 0f;
        lookPitch = 0f;
        fearFactor = 0f;
        trembleSeed = UnityEngine.Random.Range(0f, 1000f);
        enteredAt = Time.unscaledTime;
        nextEnemyScanAt = 0f;
        nextDiscoveryCheckAt = Time.unscaledTime + safeHideSeconds + discoveryCheckInterval;

        // ซ่อนตัวผู้เล่น (ปิดเฉพาะ Renderer เพื่อไม่ให้ Animator รีเซ็ต)
        PlayerVisibility.Hide(this);

        // วาร์ปเข้าจุดแอบ + ตัดเข้ากล้อง First-Person (แบบเดียวกับโต๊ะเซฟ)
        Transform warpTarget = hidePoint != null ? hidePoint : transform;
        bool returnToOriginal = exitPoint == null;
        fp.EnterMode(hideCamera, unlockCursor: false, lookController: null,
                     standPoint: warpTarget, returnToOriginalPosition: returnToOriginal);

        PlayOneShot(enterSound);
        StartBreathingLoop();
        ShowExitHint(true);

        onEnterHide?.Invoke();
    }

    public void ExitHide()
    {
        if (!isHiding) return;

        isHiding = false;
        if (ActiveSpot == this)
        {
            IsPlayerHidden = false;
            ActiveSpot = null;
        }

        RestoreCameraPose();
        StopBreathingLoop();
        ShowExitHint(false);

        PlayerVisibility.Show(this);

        FirstPersonModeController fp = FirstPersonModeController.Instance;
        if (fp != null) fp.ExitMode();

        if (exitPoint != null)
            WarpPlayerTo(exitPoint);

        PlayOneShot(exitSound);
        onExitHide?.Invoke();
    }

    /// <summary>สำหรับอนาคต: ผีเปิดเจอและดึงผู้เล่นออกจากที่ซ่อน</summary>
    public void ForceEjectByEnemy()
    {
        if (!isHiding) return;
        ExitHide();
        onDiscovered?.Invoke();
        OnPlayerDiscovered?.Invoke(this);
    }

    // ───────────────────────── ลูปตอนแอบอยู่ ─────────────────────────

    private void UpdateWhileHiding()
    {
        bool paused = PauseManager.Instance != null && PauseManager.Instance.IsPaused;
        ShowExitHint(!paused);
        if (paused) return;

        // คงเมาส์ล็อกไว้ตอนหันมองในที่ซ่อน (เผื่อเพิ่งปิดเมนู Pause)
        if (allowLookAround && !TutorialCardPresenter.AnyOpen)
        {
            if (Cursor.lockState != CursorLockMode.Locked) Cursor.lockState = CursorLockMode.Locked;
            if (Cursor.visible) Cursor.visible = false;
        }

        // สแกนระยะผีรอบตัวแบบประหยัดประสิทธิภาพ (ทุก 0.25 วิ) เพื่อปรับแรงสั่น + เช็คการสุ่มเปิดเจอ
        if (Time.unscaledTime >= nextEnemyScanAt)
        {
            nextEnemyScanAt = Time.unscaledTime + EnemyScanInterval;
            UpdateEnemyProximity();
        }

        if (enableRandomDiscovery && Time.unscaledTime >= nextDiscoveryCheckAt)
        {
            nextDiscoveryCheckAt = Time.unscaledTime + discoveryCheckInterval;
            TryRandomDiscovery();
        }

        // รอพ้น debounce สั้นๆ เพื่อไม่ให้การกด E เข้าที่ซ่อนไปทริกเกอร์ออกในเฟรมเดียวกัน
        if (Time.unscaledTime - enteredAt < ExitDebounceSeconds) return;

        if (Input.GetKeyDown(KeyCode.Escape) && !EscapeGuard.HandledThisFrame)
        {
            EscapeGuard.MarkHandled();
            ExitHide();
            return;
        }

        if (InteractInput.PickupPressed)
        {
            ExitHide();
        }
    }

    private void UpdateCameraLookAndTremble()
    {
        bool paused = PauseManager.Instance != null && PauseManager.Instance.IsPaused;
        if (!paused && allowLookAround && !TutorialCardPresenter.AnyOpen)
        {
            float speed = lookSensitivity * Time.unscaledDeltaTime;
            lookYaw = Mathf.Clamp(lookYaw + Input.GetAxis("Mouse X") * speed, -maxLookYaw, maxLookYaw);
            lookPitch = Mathf.Clamp(lookPitch - Input.GetAxis("Mouse Y") * speed, -maxLookPitch, maxLookPitch);
        }

        Vector3 posOffset = Vector3.zero;
        Vector3 rotOffset = Vector3.zero;

        if (enableTremble && !paused)
        {
            float mult = Mathf.Lerp(1f, fearTrembleMultiplier, fearFactor);
            float tSpeed = trembleSpeed * Mathf.Lerp(1f, 1.8f, fearFactor);
            float t = Time.unscaledTime * tSpeed + trembleSeed;

            // การสั่นแบบนุ่มนวล (Perlin) + จังหวะหายใจขึ้นลงเบาๆ
            float nx = (Mathf.PerlinNoise(t, 0.17f) - 0.5f) * 2f;
            float ny = (Mathf.PerlinNoise(0.53f, t) - 0.5f) * 2f;
            float nz = (Mathf.PerlinNoise(t * 0.7f, 2.31f) - 0.5f) * 2f;
            float breath = Mathf.Sin(Time.unscaledTime * Mathf.Lerp(2.0f, 3.6f, fearFactor)) * 0.35f;

            float pAmt = tremblePositionAmount * mult;
            float rAmt = trembleRotationAmount * mult;

            posOffset = new Vector3(nx * pAmt, (ny * 0.7f + breath) * pAmt, 0f);
            rotOffset = new Vector3(ny * rAmt, nx * rAmt * 0.7f, nz * rAmt * 0.6f);
        }

        Transform camT = hideCamera.transform;
        camT.localPosition = baseCamLocalPos + posOffset;
        camT.localRotation = baseCamLocalRot * Quaternion.Euler(lookPitch + rotOffset.x, lookYaw + rotOffset.y, rotOffset.z);
    }

    private void UpdateEnemyProximity()
    {
        float nearest = GetNearestEnemyDistance(out _);
        float targetFear = nearest < fearBoostRadius
            ? 1f - Mathf.Clamp01(nearest / Mathf.Max(fearBoostRadius, 0.1f))
            : 0f;
        fearFactor = Mathf.MoveTowards(fearFactor, targetFear, EnemyScanInterval * 2.5f);
    }

    private void TryRandomDiscovery()
    {
        if (Time.unscaledTime - enteredAt < safeHideSeconds) return;

        float nearest = GetNearestEnemyDistance(out MonoBehaviour nearestEnemy);
        if (nearestEnemy == null || nearest > discoveryRadius) return;

        if (UnityEngine.Random.value <= discoveryChancePerCheck)
        {
            Debug.Log($"[HidingSpot] ผี '{nearestEnemy.name}' สุ่มเปิดเจอผู้เล่นใน '{name}'!", this);
            ForceEjectByEnemy();

            // แจ้งผีตัวที่เปิดเจอให้รู้ตัวทันที
            if (nearestEnemy is PTSDMonsterAI minion)
            {
                minion.Awareness?.ForceMaxAwareness();
                if (minion.PlayerTransform != null) minion.LastKnownPlayerPos = minion.PlayerTransform.position;
            }
            else if (nearestEnemy is StalkerAI stalker)
            {
                stalker.Awareness?.ForceMaxAwareness();
                if (stalker.PlayerTransform != null) stalker.LastKnownPlayerPos = stalker.PlayerTransform.position;
            }
        }
    }

    private float GetNearestEnemyDistance(out MonoBehaviour nearestEnemy)
    {
        nearestEnemy = null;
        float best = float.MaxValue;
        Vector3 origin = hidePoint != null ? hidePoint.position : transform.position;

        foreach (PTSDMonsterAI m in FindObjectsByType<PTSDMonsterAI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (m == null || !m.isActiveAndEnabled) continue;
            float d = Vector3.Distance(origin, m.transform.position);
            if (d < best) { best = d; nearestEnemy = m; }
        }

        foreach (StalkerAI s in FindObjectsByType<StalkerAI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (s == null || !s.isActiveAndEnabled) continue;
            float d = Vector3.Distance(origin, s.transform.position);
            if (d < best) { best = d; nearestEnemy = s; }
        }

        return best;
    }

    // ───────────────────────── เงื่อนไข & Helper ─────────────────────────

    private bool CanOfferHide()
    {
        if (IsPlayerHidden) return false;
        if (!IsPtsdAllowed()) return false;
        if (PauseManager.Instance != null && PauseManager.Instance.IsPaused) return false;
        if (GameplayInputGate.Blocked || JournalController.IsAnyOpen) return false;
        if (StoryCloseUpView.Active != null) return false;
        if (StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying) return false;

        FirstPersonModeController fp = FirstPersonModeController.Instance;
        if (fp != null && fp.IsActive) return false;

        return IsPlayerInRange();
    }

    private bool IsPtsdAllowed()
    {
        if (!onlyInPtsd) return true;

        IWorldModeService world = ServiceLocator.GetOptional<IWorldModeService>();
        if (world != null)
        {
            if (world.Mode == WorldMode.PtsdSurvival) return true;
            if (world.Mode == WorldMode.PtsdNarrative) return allowInNarrativePtsd;
            return false;
        }

        PTSDManager pm = PTSDManager.Instance;
        if (pm == null || pm.currentMode == PTSDMode.None) return false;
        if (pm.currentMode == PTSDMode.Narrative_TypeB) return allowInNarrativePtsd;
        return true;
    }

    private bool IsPlayerInRange()
    {
        if (hasTriggerCollider) return playerInTrigger;

        Transform p = FindPlayer();
        if (p == null) return false;

        Vector3 a = transform.position;
        Vector3 b = p.position;
        a.y = 0f; b.y = 0f;
        return (a - b).sqrMagnitude <= interactRadius * interactRadius;
    }

    private Transform FindPlayer()
    {
        if (cachedPlayer == null)
        {
            GameObject p = GameObject.FindWithTag("Player");
            if (p != null) cachedPlayer = p.transform;
        }
        return cachedPlayer;
    }

    private string GetPromptKey()
    {
        if (!string.IsNullOrEmpty(customPromptKey)) return customPromptKey;
        return spotType == SpotType.Locker ? "PROMPT_HIDE_LOCKER" : "PROMPT_HIDE_TABLE";
    }

    private void HideInteractPrompt()
    {
        ServiceLocator.GetOptional<IInteractPromptService>()?.Hide(this);
    }

    private void EnsureHideCamera()
    {
        if (hideCamera != null)
        {
            PrepareHideCamera(hideCamera);
            return;
        }

        // เผื่อดีไซเนอร์ลืมลากกล้องใส่: สร้างกล้อง FP อัตโนมัติตามระดับสายตาของชนิดจุดแอบ
        GameObject camGo = new GameObject("AutoHideCamera");
        camGo.transform.SetParent(hidePoint != null ? hidePoint : transform, false);
        camGo.transform.localPosition = new Vector3(0f, spotType == SpotType.Locker ? 1.35f : 0.45f, 0f);
        camGo.transform.localRotation = Quaternion.identity;

        Camera cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 62f;
        cam.nearClipPlane = 0.05f;
        PrepareHideCamera(camGo);

        camGo.SetActive(false);
        hideCamera = camGo;
    }

    private static void PrepareHideCamera(GameObject camGo)
    {
        if (camGo == null) return;
        Camera cam = camGo.GetComponentInChildren<Camera>(true);
        if (cam != null && cam.nearClipPlane > 0.08f) cam.nearClipPlane = 0.05f;
        if (camGo.GetComponentInChildren<AudioListener>(true) == null)
            camGo.AddComponent<AudioListener>();
    }

    private void CaptureBaseCameraPose()
    {
        if (hideCamera == null || camPoseCaptured) return;
        baseCamLocalPos = hideCamera.transform.localPosition;
        baseCamLocalRot = hideCamera.transform.localRotation;
        camPoseCaptured = true;
    }

    private void RestoreCameraPose()
    {
        if (hideCamera == null || !camPoseCaptured) return;
        hideCamera.transform.localPosition = baseCamLocalPos;
        hideCamera.transform.localRotation = baseCamLocalRot;
    }

    private void WarpPlayerTo(Transform target)
    {
        Transform p = FindPlayer();
        if (p == null || target == null) return;

        p.SetPositionAndRotation(target.position, target.rotation);
        if (p.TryGetComponent(out Rigidbody rb))
        {
            rb.position = target.position;
            rb.rotation = target.rotation;
            if (!rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
        }
        Physics.SyncTransforms();
    }

    private void PlayOneShot(AudioClip clip)
    {
        if (clip == null) return;
        ServiceLocator.GetOptional<IAudioService>()?.PlaySFX(clip, transform.position, soundVolume, false);
    }

    private void StartBreathingLoop()
    {
        if (breathingLoopClip == null) return;
        if (breathingSource == null)
        {
            breathingSource = gameObject.AddComponent<AudioSource>();
            breathingSource.loop = true;
            breathingSource.playOnAwake = false;
            breathingSource.spatialBlend = 0f;
        }
        if (ServiceLocator.GetOptional<IAudioService>() is AudioService service && service.sfxMixerGroup != null)
            breathingSource.outputAudioMixerGroup = service.sfxMixerGroup;

        breathingSource.clip = breathingLoopClip;
        breathingSource.volume = breathingVolume;
        breathingSource.Play();
    }

    private void StopBreathingLoop()
    {
        if (breathingSource != null && breathingSource.isPlaying)
            breathingSource.Stop();
    }

    // ───────────────────────── ป้ายบอกปุ่มออกจากที่ซ่อน ─────────────────────────

    private static void ShowExitHint(bool visible)
    {
        if (!visible)
        {
            if (cachedHintCanvas != null) cachedHintCanvas.gameObject.SetActive(false);
            return;
        }

        if (cachedHintCanvas == null) CreateExitHintUI();
        if (cachedHintCanvas == null) return;

        ILocalizationService loc = ServiceLocator.GetOptional<ILocalizationService>();
        string label = "กด [E] ออกจากที่ซ่อน";
        if (loc != null)
        {
            string translated = loc.GetText("PROMPT_EXIT_HIDE");
            if (!string.IsNullOrEmpty(translated) && translated != "PROMPT_EXIT_HIDE")
                label = translated;
            TMP_FontAsset font = loc.GetFont(FontCategory.Default);
            if (font != null) cachedHintText.font = font;
        }

        cachedHintText.text = label;
        if (!cachedHintCanvas.gameObject.activeSelf) cachedHintCanvas.gameObject.SetActive(true);
    }

    private static void CreateExitHintUI()
    {
        GameObject root = new GameObject("[HidingExitHint]", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40;

        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        GameObject bg = new GameObject("Pill", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(root.transform, false);
        RectTransform bgRect = bg.GetComponent<RectTransform>();
        bgRect.anchorMin = new Vector2(0.5f, 0f);
        bgRect.anchorMax = new Vector2(0.5f, 0f);
        bgRect.pivot = new Vector2(0.5f, 0f);
        bgRect.anchoredPosition = new Vector2(0f, 52f);
        bgRect.sizeDelta = new Vector2(360f, 48f);

        Image img = bg.GetComponent<Image>();
        img.color = new Color(0f, 0f, 0f, 0.62f);
        img.raycastTarget = false;

        GameObject txtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        txtGo.transform.SetParent(bg.transform, false);
        RectTransform txtRect = txtGo.GetComponent<RectTransform>();
        txtRect.anchorMin = Vector2.zero;
        txtRect.anchorMax = Vector2.one;
        txtRect.offsetMin = new Vector2(12f, 4f);
        txtRect.offsetMax = new Vector2(-12f, -4f);

        TextMeshProUGUI tmp = txtGo.GetComponent<TextMeshProUGUI>();
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontSize = 24f;
        tmp.color = new Color(0.95f, 0.93f, 0.88f, 0.95f);
        tmp.raycastTarget = false;

        cachedHintCanvas = canvas;
        cachedHintText = tmp;
    }

    // ───────────────────────── Trigger & Gizmos ─────────────────────────

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            playerInTrigger = true;
            cachedPlayer = other.transform;
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            playerInTrigger = false;
        }
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        // รัศมีกดแอบ (กรณีไม่มี Trigger Collider)
        Gizmos.color = new Color(1f, 0.85f, 0.25f, 0.5f);
        Gizmos.DrawWireSphere(transform.position, interactRadius);

        // ทิศมองของกล้อง FP + ขอบเขตการหันซ้าย/ขวา
        Transform camT = hideCamera != null ? hideCamera.transform : (hidePoint != null ? hidePoint : transform);
        Vector3 origin = camT.position;
        Vector3 fwd = camT.forward;
        Gizmos.color = Color.cyan;
        Gizmos.DrawRay(origin, fwd * 2.2f);

        Vector3 left = Quaternion.AngleAxis(-maxLookYaw, camT.up) * fwd;
        Vector3 right = Quaternion.AngleAxis(maxLookYaw, camT.up) * fwd;
        Gizmos.color = new Color(0f, 0.9f, 1f, 0.45f);
        Gizmos.DrawRay(origin, left * 1.8f);
        Gizmos.DrawRay(origin, right * 1.8f);

        // จุดออก
        if (exitPoint != null)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(exitPoint.position + Vector3.up * 0.2f, 0.25f);
            Gizmos.DrawLine(origin, exitPoint.position + Vector3.up * 0.2f);
        }
    }
#endif
}
