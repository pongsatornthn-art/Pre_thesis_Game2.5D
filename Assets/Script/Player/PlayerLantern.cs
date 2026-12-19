using System;
using UnityEngine;

/// <summary>
/// ระบบตะเกียง (Lantern) สำหรับผู้เล่น — ออกแบบให้ใช้สำรวจโซนห้องใต้ดินมืดๆ และพร้อมเชื่อมกับ Boss_02 Whisper
///
/// การควบคุม (ปรับได้ใน Inspector):
///   • กด [F] = เปิด/ปิดตะเกียง (โหมดปกติ: แสงอุ่นรอบตัว + ลำแสงส่องเบาๆ ตามทิศเมาส์)
///   • กด [Q] ค้าง (หรือ คลิกขวาค้าง ตอนไม่ได้ถือปืน) = ชูตะเกียงส่องแสงจ้า (กรวย 60° ตาม GDD)
///     - ระหว่างชูตะเกียงจะเดินช้าลงเล็กน้อย (Lantern Repel Slowdown — ตั้ง raiseMoveSpeedMultiplier = 1 ถ้าไม่อยากให้ช้าลง)
///     - ถ้าตะเกียงปิดอยู่แล้วกดชูค้าง จะเปิดลำแสงส่องจ้าให้ทันที และดับลงเมื่อปล่อย
///
/// API พร้อมเชื่อมกับ Boss_02 Whisper ในอนาคต:
///   • PlayerLantern.Instance.IsRepellingLightActive
///   • PlayerLantern.Instance.IsPointLit(worldPos, maxDistance, requireLineOfSight)
///   • PlayerLantern.Instance.IsPointInSightCone(worldPos, maxDistance)
///
/// วิธีติดตั้งด่วน: กดเมนู Tools > Lantern > ติดตั้งตะเกียงบน Player
/// </summary>
[DisallowMultipleComponent]
public class PlayerLantern : MonoBehaviour, ISaveable
{
    public static PlayerLantern Instance { get; private set; }

    public enum ControlMode
    {
        ToggleAndRaise,     // กด F เปิด/ปิด · กด Q/คลิกขวาค้าง เพื่อชูส่องแสงจ้า
        AlwaysOnAndRaise,   // เปิดแสงอุ่นตลอดในพื้นที่ที่อนุญาต · กดค้างเพื่อชูส่องแสงจ้า
        HoldOnly            // ไฟติดเฉพาะตอนกดปุ่มชูค้าง
    }

    // ───────────────────────── ตั้งค่าการควบคุม & เงื่อนไข ─────────────────────────

    [Header("การควบคุม (Controls)")]
    public ControlMode controlMode = ControlMode.ToggleAndRaise;
    [Tooltip("ปุ่มเปิด/ปิดตะเกียง (F ว่างอยู่ในโปรเจกต์)")]
    public KeyCode toggleKey = KeyCode.F;
    [Tooltip("ปุ่มกดค้างเพื่อชูตะเกียงส่องแสงจ้า (ไล่ Whisper)")]
    public KeyCode raiseKey = KeyCode.Q;
    [Tooltip("ให้กดคลิกขวาค้างชูตะเกียงได้ด้วยเมื่อไม่ได้ถือปืน (ตอนถือปืนคลิกขวาจะยังเป็นเล็งนิ่งของปืนตามเดิม)")]
    public bool allowRightClickRaise = true;
    [Tooltip("ตัวคูณความเร็วเดินตอนชูตะเกียงส่องแสงจ้า (Lantern Repel Slowdown · 1 = ไม่ช้าลง)")]
    [Range(0.2f, 1f)] public float raiseMoveSpeedMultiplier = 0.72f;

    [Header("เงื่อนไขปลดล็อก & พื้นที่")]
    [Tooltip("ติ๊ก = ใช้ได้ทันทีตั้งแต่เริ่ม · ไม่ติ๊ก = ต้องเดินไปเก็บ LanternPickup (หรือมี Flag/KeyItem / เรียก UnlockLantern()) ก่อน")]
    public bool startUnlocked = false;
    [Tooltip("ถ้าไม่ติ๊ก Start Unlocked: ปลดล็อกเมื่อมี StoryFlag นี้ (เว้นว่างได้)")]
    public StoryFlagId requiredFlag;
    [Tooltip("ถ้าไม่ติ๊ก Start Unlocked: ปลดล็อกเมื่อมี KeyItem นี้ในคลัง (เว้นว่างได้)")]
    public KeyItemData requiredKeyItem;
    [Tooltip("ติ๊ก = ใช้ได้เฉพาะตอนอยู่ในโซนห้องใต้ดิน (Allowed Area Name) · ไม่ติ๊ก = ใช้ได้ทุกโซน")]
    public bool onlyInAllowedArea = false;
    [Tooltip("ชื่อซีน/โซนที่อนุญาต (ตรงกับ AreaPortal Target Area เช่น Basement)")]
    public string allowedAreaName = "Basement";
    [Tooltip("เปิดตะเกียงให้อัตโนมัติทันทีที่เดินเข้าห้องใต้ดิน")]
    public bool autoTurnOnInAllowedArea = true;

    [Header("สเปกกรวยแสงสกัด Whisper (ตาม GDD)")]
    [Tooltip("มุมกรวยแสงตะเกียง (องศา — ค่าตาม GDD: Lantern_Check_Angle = 60°)")]
    [Range(15f, 120f)] public float checkAngle = 60f;
    [Tooltip("ติ๊ก = ต้องกดชูตะเกียง (Raise) ถึงจะนับว่าส่องไล่ Whisper · ไม่ติ๊ก = แค่เปิดตะเกียงส่องโดนก็นับ")]
    public bool requireRaiseToRepel = true;
    [Tooltip("Layer ที่นับเป็นกำแพงบังแสงตะเกียง (Default + Wall)")]
    public LayerMask lightObstacleMask = (1 << 0) | (1 << 6);

    [Header("ตำแหน่ง & ทิศส่อง")]
    [Tooltip("ความสูงจุดถือตะเกียงจากเท้าผู้เล่น (เมตร)")]
    public float lanternHeight = 1.15f;
    [Tooltip("ระยะยื่นไปข้างหน้าตามทิศส่อง (เมตร)")]
    public float forwardOffset = 0.35f;
    [Tooltip("มุมก้มของลำแสง Spot Light ลงพื้นเล็กน้อย (องศา)")]
    [Range(0f, 35f)] public float beamDownTilt = 10f;
    [Tooltip("ความเร็วหันลำแสงตามเมาส์")]
    [Min(1f)] public float aimTurnSpeed = 18f;

    [Header("แสงอุ่นรอบตัว (Ambient Point Light)")]
    public Light ambientLight;
    public Color ambientColor = new Color(1f, 0.70f, 0.35f);
    [Min(0f)] public float normalAmbientIntensity = 2.4f;
    [Min(0.5f)] public float normalAmbientRange = 5.5f;
    [Min(0f)] public float raisedAmbientIntensity = 3.8f;
    [Min(0.5f)] public float raisedAmbientRange = 7.2f;

    [Header("ลำแสงพุ่งตามเมาส์ (Spot Beam Light)")]
    public Light beamLight;
    public Color beamColor = new Color(1f, 0.88f, 0.62f);
    [Min(0f)] public float normalBeamIntensity = 4.5f;
    [Min(1f)] public float normalBeamRange = 7.5f;
    [Min(0f)] public float raisedBeamIntensity = 18f;
    [Min(1f)] public float raisedBeamRange = 12f;
    [Tooltip("มุมวงแสงด้านในของ Spot Light (สัดส่วนของ Check Angle)")]
    [Range(0.2f, 0.9f)] public float innerSpotRatio = 0.55f;
    [Tooltip("เปิดเงาจากลำแสงตะเกียง (ปิด = ลื่นกว่าและไม่แย่ง Shadow Atlas ของไฟห้อง)")]
    public bool beamCastShadows = false;

    [Header("จังหวะไฟไหว & ความนุ่มนวล")]
    [Min(1f)] public float lightFadeSpeed = 10f;
    [Range(0f, 0.25f)] public float flickerAmount = 0.08f;
    [Min(0.5f)] public float flickerSpeed = 6.5f;

    [Header("เสียง (เว้นว่างได้)")]
    public AudioClip toggleOnSound;
    public AudioClip toggleOffSound;
    public AudioClip raiseSound;
    [Range(0f, 1f)] public float soundVolume = 0.75f;

    // ───────────────────────── สถานะสาธารณะ & Events ─────────────────────────

    /// <summary>ตะเกียงถูกเปิดอยู่หรือไม่ (รวมถึงตอนกดชูค้าง)</summary>
    public bool IsOn => isEffectivelyOn;

    /// <summary>ผู้เล่นกำลังกดชูตะเกียงส่องแสงจ้าอยู่หรือไม่</summary>
    public bool IsRaised => isRaised;

    /// <summary>แสงสกัด Whisper กำลังทำงานอยู่หรือไม่</summary>
    public bool IsRepellingLightActive => isEffectivelyOn && (!requireRaiseToRepel || isRaised);

    /// <summary>จุดกำเนิดแสงตะเกียงในโลกจริง</summary>
    public Vector3 Origin => rigTransform != null ? rigTransform.position : transform.position + Vector3.up * lanternHeight;

    /// <summary>ทิศส่องตะเกียงแนวราบแกน XZ (Normalized)</summary>
    public Vector3 AimDirection => smoothedAimDir;

    /// <summary>ระยะหวังผลของลำแสงปัจจุบัน (เมตร)</summary>
    public float CurrentBeamRange => isRaised ? raisedBeamRange : normalBeamRange;

    public event Action<bool> OnLanternToggled;
    public event Action<bool> OnLanternRaisedChanged;

    // ───────────────────────── สถานะภายใน ─────────────────────────

    private bool unlocked;
    private bool toggledOn;
    private bool isRaised;
    private bool isEffectivelyOn;
    private bool wasInAllowedArea;

    private Transform rigTransform;
    private AimResolver aimResolver;
    private PlayerCombat playerCombat;
    private PlayerMovement playerMovement;

    private Vector3 smoothedAimDir = Vector3.forward;
    private float currentAmbientIntensity;
    private float currentAmbientRange;
    private float currentBeamIntensity;
    private float currentBeamRange;
    private float flickerSeed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Instance = null;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[PlayerLantern] พบ PlayerLantern มากกว่า 1 ตัวในซีน — ปิดตัวซ้ำไว้", this);
            enabled = false;
            return;
        }
        Instance = this;
        unlocked = startUnlocked;
        flickerSeed = UnityEngine.Random.Range(0f, 1000f);

        aimResolver = GetComponentInChildren<AimResolver>();
        playerCombat = GetComponent<PlayerCombat>();
        playerMovement = GetComponent<PlayerMovement>();

        EnsureLights();
        ApplyLightsImmediate(0f, normalAmbientRange, 0f, normalBeamRange);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        HandleAreaAutoToggle();

        bool canUse = CanUseNow();
        if (!canUse)
        {
            SetRaised(false);
            UpdateEffectiveState(allowed: false);
            UpdateAimDirection();
            UpdateLightVisuals();
            return;
        }

        // เปิด/ปิดตะเกียง (โหมด ToggleAndRaise)
        if (controlMode == ControlMode.ToggleAndRaise && toggleKey != KeyCode.None && Input.GetKeyDown(toggleKey))
        {
            SetToggled(!toggledOn);
        }

        // ชูตะเกียงส่องแสงจ้า (กดค้าง)
        bool holdingGun = playerCombat != null && playerCombat.HasRangedWeaponEquipped;
        bool wantRaise = (raiseKey != KeyCode.None && Input.GetKey(raiseKey))
                         || (allowRightClickRaise && !holdingGun && Input.GetMouseButton(1));

        SetRaised(wantRaise);
        UpdateEffectiveState(allowed: true);
        UpdateAimDirection();
        UpdateLightVisuals();
    }

    // ───────────────────────── API สาธารณะ (สำหรับ Story / Pickup / Boss_02 Whisper) ─────────────────────────

    [Serializable]
    private struct SaveState
    {
        public bool unlocked;
        public bool toggledOn;
    }

    /// <summary>ปลดล็อกตะเกียงให้ผู้เล่นใช้งานได้ (เรียกจาก UnityEvent หรือสคริปต์เก็บของได้)</summary>
    public void UnlockLantern(bool turnOnImmediately = true)
    {
        unlocked = true;
        if (turnOnImmediately && controlMode != ControlMode.HoldOnly)
            SetToggled(true);
    }

    public string CaptureState()
    {
        return JsonUtility.ToJson(new SaveState
        {
            unlocked = unlocked || startUnlocked,
            toggledOn = toggledOn
        });
    }

    public void RestoreState(string stateJson)
    {
        if (string.IsNullOrEmpty(stateJson)) return;
        SaveState data = JsonUtility.FromJson<SaveState>(stateJson);
        unlocked = data.unlocked;
        toggledOn = unlocked && data.toggledOn;
        if (!unlocked)
        {
            isRaised = false;
            isEffectivelyOn = false;
            ApplyLightsImmediate(0f, normalAmbientRange, 0f, normalBeamRange);
        }
    }

    /// <summary>เช็คว่าผู้เล่นมีสิทธิ์ใช้ตะเกียงแล้วหรือยัง</summary>
    public bool IsUnlocked()
    {
        if (unlocked || startUnlocked) return true;

        if (requiredFlag != null)
        {
            IStoryFlags flags = ServiceLocator.GetOptional<IStoryFlags>();
            if (flags != null && flags.Has(requiredFlag)) { unlocked = true; return true; }
        }

        if (requiredKeyItem != null)
        {
            IKeyItemHolder keys = ServiceLocator.GetOptional<IKeyItemHolder>();
            if (keys != null)
            {
                for (int i = 0; i < keys.All.Count; i++)
                {
                    if (keys.All[i] == requiredKeyItem) { unlocked = true; return true; }
                }
            }
        }

        return false;
    }

    /// <summary>
    /// เช็คว่าจุด worldPos โดนแสงสกัดของตะเกียงหรือไม่ (ใช้กับ Boss_02 Whisper ทั้ง Zone 1/2/3)
    /// </summary>
    public bool IsPointLit(Vector3 worldPos, float maxDistance = -1f, bool requireLineOfSight = true)
    {
        if (!IsRepellingLightActive) return false;
        float range = maxDistance > 0f ? maxDistance : CurrentBeamRange;
        return IsPointInSightCone(worldPos, range, checkAngle, requireLineOfSight);
    }

    /// <summary>
    /// เช็คว่าจุด worldPos อยู่ในกรวยหันมอง/ส่องตะเกียงของผู้เล่นหรือไม่ (ไม่สนว่ากดชูอยู่ไหม — ใช้หา "มุมอับสายตา" ให้ Whisper)
    /// </summary>
    public bool IsPointInSightCone(Vector3 worldPos, float maxDistance, float customAngleDeg = -1f, bool requireLineOfSight = true)
    {
        Vector3 origin = Origin;
        Vector3 flat = worldPos - origin;
        flat.y = 0f;
        float distSq = flat.sqrMagnitude;
        if (distSq > maxDistance * maxDistance) return false;
        if (distSq < 0.0001f) return true;

        float halfAngle = (customAngleDeg > 0f ? customAngleDeg : checkAngle) * 0.5f;
        float angle = Vector3.Angle(smoothedAimDir, flat);
        if (angle > halfAngle) return false;

        if (!requireLineOfSight) return true;
        return !IsBlockedByWall(origin, worldPos + Vector3.up * 0.9f);
    }

    // ───────────────────────── ตรรกะภายใน ─────────────────────────

    private void HandleAreaAutoToggle()
    {
        bool inArea = IsInAllowedArea();
        if (inArea && !wasInAllowedArea && autoTurnOnInAllowedArea && IsUnlocked() && controlMode != ControlMode.HoldOnly)
        {
            if (!toggledOn) SetToggled(true);
        }
        wasInAllowedArea = inArea;
    }

    private bool CanUseNow()
    {
        if (!IsUnlocked()) return false;
        if (onlyInAllowedArea && !IsInAllowedArea()) return false;
        if (PauseManager.Instance != null && PauseManager.Instance.IsPaused) return false;
        if (GameplayInputGate.Blocked || JournalController.IsAnyOpen) return false;
        if (HidingSpot.IsPlayerHidden) return false;
        if (StoryCloseUpView.Active != null) return false;
        if (StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying) return false;
        if (playerMovement != null && (playerMovement.isStunned || playerMovement.IsActionLocked)) return false;

        FirstPersonModeController fp = FirstPersonModeController.Instance;
        if (fp != null && fp.IsActive) return false;

        return true;
    }

    private bool IsInAllowedArea()
    {
        if (string.IsNullOrEmpty(allowedAreaName)) return true;
        IAreaService area = ServiceLocator.GetOptional<IAreaService>();
        if (area != null)
            return string.Equals(area.CurrentArea, allowedAreaName, StringComparison.OrdinalIgnoreCase);

        // เผื่อเปิดซีน Basement.unity ทดสอบเดี่ยวๆ โดยไม่มี AreaService
        return string.Equals(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, allowedAreaName, StringComparison.OrdinalIgnoreCase);
    }

    private void SetToggled(bool on)
    {
        if (toggledOn == on) return;
        toggledOn = on;
        PlaySfx(on ? toggleOnSound : toggleOffSound);
        OnLanternToggled?.Invoke(toggledOn);
    }

    private void SetRaised(bool raised)
    {
        if (isRaised == raised) return;
        isRaised = raised;
        if (isRaised) PlaySfx(raiseSound);
        OnLanternRaisedChanged?.Invoke(isRaised);
    }

    private void UpdateEffectiveState(bool allowed)
    {
        if (!allowed)
        {
            // ซ่อนชั่วคราวตอนยังไม่ปลดล็อก / แอบในตู้ / มุม FPS / นอกโซนที่อนุญาต (แต่ถ้าแค่หยุดเกมหรือเปิดสมุดให้คงแสงค้างไว้ดูสวย)
            bool hideVisually = !IsUnlocked()
                                || HidingSpot.IsPlayerHidden
                                || (FirstPersonModeController.Instance != null && FirstPersonModeController.Instance.IsShowingFirstPersonCamera)
                                || (onlyInAllowedArea && !IsInAllowedArea());
            if (hideVisually) isEffectivelyOn = false;
            return;
        }

        switch (controlMode)
        {
            case ControlMode.AlwaysOnAndRaise:
                isEffectivelyOn = true;
                break;
            case ControlMode.HoldOnly:
                isEffectivelyOn = isRaised;
                break;
            case ControlMode.ToggleAndRaise:
            default:
                isEffectivelyOn = toggledOn || isRaised;
                break;
        }
    }

    private void UpdateAimDirection()
    {
        Vector3 targetDir = ComputeDesiredAimDirection();
        if (targetDir.sqrMagnitude > 0.0001f)
        {
            float t = 1f - Mathf.Exp(-aimTurnSpeed * Time.deltaTime);
            Vector3 next = Vector3.Slerp(smoothedAimDir, targetDir.normalized, t);
            next.y = 0f;
            if (next.sqrMagnitude > 0.0001f) smoothedAimDir = next.normalized;
        }

        if (rigTransform != null)
        {
            rigTransform.position = transform.position + Vector3.up * lanternHeight + smoothedAimDir * forwardOffset;
            rigTransform.rotation = Quaternion.LookRotation(smoothedAimDir, Vector3.up);
        }

        if (beamLight != null)
        {
            beamLight.transform.localRotation = Quaternion.Euler(beamDownTilt, 0f, 0f);
        }
    }

    private Vector3 ComputeDesiredAimDirection()
    {
        float y = transform.position.y + lanternHeight;

        if (aimResolver == null) aimResolver = GetComponentInChildren<AimResolver>();
        if (aimResolver != null)
        {
            Vector3 aimPoint = aimResolver.GetAimPoint(y);
            Vector3 diff = aimPoint - transform.position;
            diff.y = 0f;
            if (diff.sqrMagnitude > 0.02f) return diff.normalized;
        }

        Camera cam = Camera.main;
        if (cam != null)
        {
            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            Plane plane = new Plane(Vector3.up, new Vector3(0f, y, 0f));
            if (plane.Raycast(ray, out float enter))
            {
                Vector3 diff = ray.GetPoint(enter) - transform.position;
                diff.y = 0f;
                if (diff.sqrMagnitude > 0.02f) return diff.normalized;
            }
        }

        if (playerMovement != null && playerMovement.aimAnchor != null)
        {
            Vector3 f = playerMovement.aimAnchor.forward;
            f.y = 0f;
            if (f.sqrMagnitude > 0.001f) return f.normalized;
        }

        return smoothedAimDir;
    }

    private void UpdateLightVisuals()
    {
        float targetAmbInt = !isEffectivelyOn ? 0f : (isRaised ? raisedAmbientIntensity : normalAmbientIntensity);
        float targetAmbRng = isRaised ? raisedAmbientRange : normalAmbientRange;
        float targetBeamInt = !isEffectivelyOn ? 0f : (isRaised ? raisedBeamIntensity : normalBeamIntensity);
        float targetBeamRng = isRaised ? raisedBeamRange : normalBeamRange;

        float k = 1f - Mathf.Exp(-lightFadeSpeed * Time.deltaTime);
        currentAmbientIntensity = Mathf.Lerp(currentAmbientIntensity, targetAmbInt, k);
        currentAmbientRange = Mathf.Lerp(currentAmbientRange, targetAmbRng, k);
        currentBeamIntensity = Mathf.Lerp(currentBeamIntensity, targetBeamInt, k);
        currentBeamRange = Mathf.Lerp(currentBeamRange, targetBeamRng, k);

        // เปลวไฟตะเกียงน้ำมันไหวเบาๆ (ตอนชูส่องจ้าจะนิ่งขึ้นเล็กน้อย)
        float flickMult = 1f;
        if (flickerAmount > 0f && isEffectivelyOn)
        {
            float n = (Mathf.PerlinNoise(Time.time * flickerSpeed + flickerSeed, 0.37f) - 0.5f) * 2f;
            float amp = isRaised ? flickerAmount * 0.5f : flickerAmount;
            flickMult = 1f + n * amp;
        }

        ApplyLightsImmediate(
            currentAmbientIntensity * flickMult,
            currentAmbientRange,
            currentBeamIntensity * flickMult,
            currentBeamRange
        );
    }

    private void ApplyLightsImmediate(float ambInt, float ambRng, float bmInt, float bmRng)
    {
        if (ambientLight != null)
        {
            ambientLight.color = ambientColor;
            ambientLight.intensity = ambInt;
            ambientLight.range = ambRng;
            ambientLight.enabled = ambInt > 0.01f;
        }

        if (beamLight != null)
        {
            beamLight.color = beamColor;
            beamLight.intensity = bmInt;
            beamLight.range = bmRng;
            beamLight.spotAngle = checkAngle;
            beamLight.innerSpotAngle = checkAngle * innerSpotRatio;
            beamLight.shadows = beamCastShadows ? LightShadows.Soft : LightShadows.None;
            beamLight.enabled = bmInt > 0.01f;
        }
    }

    /// <summary>สร้างชุดไฟตะเกียงอัตโนมัติถ้ายังไม่ได้ผูกใน Inspector</summary>
    public void EnsureLights()
    {
        if (rigTransform == null)
        {
            Transform existing = transform.Find("LanternRig");
            if (existing != null) rigTransform = existing;
            else
            {
                GameObject rig = new GameObject("LanternRig");
                rig.transform.SetParent(transform, false);
                rig.transform.localPosition = new Vector3(0f, lanternHeight, forwardOffset);
                rigTransform = rig.transform;
            }
        }

        if (ambientLight == null)
        {
            Transform existing = rigTransform.Find("Lantern_AmbientLight");
            if (existing != null) ambientLight = existing.GetComponent<Light>();
            if (ambientLight == null)
            {
                GameObject go = new GameObject("Lantern_AmbientLight");
                go.transform.SetParent(rigTransform, false);
                ambientLight = go.AddComponent<Light>();
                ambientLight.type = LightType.Point;
                ambientLight.shadows = LightShadows.None;
                ambientLight.renderMode = LightRenderMode.ForcePixel;
            }
        }

        if (beamLight == null)
        {
            Transform existing = rigTransform.Find("Lantern_BeamLight");
            if (existing != null) beamLight = existing.GetComponent<Light>();
            if (beamLight == null)
            {
                GameObject go = new GameObject("Lantern_BeamLight");
                go.transform.SetParent(rigTransform, false);
                go.transform.localRotation = Quaternion.Euler(beamDownTilt, 0f, 0f);
                beamLight = go.AddComponent<Light>();
                beamLight.type = LightType.Spot;
                beamLight.spotAngle = checkAngle;
                beamLight.innerSpotAngle = checkAngle * innerSpotRatio;
                beamLight.shadows = beamCastShadows ? LightShadows.Soft : LightShadows.None;
                beamLight.renderMode = LightRenderMode.ForcePixel;
            }
        }
    }

    private bool IsBlockedByWall(Vector3 from, Vector3 to)
    {
        Vector3 dir = to - from;
        float dist = dir.magnitude;
        if (dist < 0.05f) return false;

        foreach (RaycastHit hit in Physics.RaycastAll(from, dir / dist, dist, lightObstacleMask, QueryTriggerInteraction.Ignore))
        {
            Transform root = hit.collider.transform.root;
            if (root == transform.root) continue;
            if (hit.collider.GetComponentInParent<UnityEngine.AI.NavMeshAgent>() != null) continue;
            return true;
        }
        return false;
    }

    private void PlaySfx(AudioClip clip)
    {
        if (clip == null) return;
        ServiceLocator.GetOptional<IAudioService>()?.PlaySFX(clip, Origin, soundVolume, false);
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Vector3 origin = Application.isPlaying ? Origin : transform.position + Vector3.up * lanternHeight;
        Vector3 fwd = Application.isPlaying ? smoothedAimDir : transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
        fwd.Normalize();

        float range = isRaised ? raisedBeamRange : normalBeamRange;
        float half = checkAngle * 0.5f;
        Vector3 left = Quaternion.AngleAxis(-half, Vector3.up) * fwd;
        Vector3 right = Quaternion.AngleAxis(half, Vector3.up) * fwd;

        Gizmos.color = isRaised ? new Color(1f, 0.92f, 0.35f, 0.9f) : new Color(0.3f, 0.9f, 1f, 0.55f);
        Gizmos.DrawRay(origin, left * range);
        Gizmos.DrawRay(origin, right * range);
        Gizmos.DrawRay(origin, fwd * range);

        // วาดเส้นโค้งปลายกรวยแสงให้เห็นระยะชัด
        const int segs = 12;
        Vector3 prev = origin + left * range;
        for (int i = 1; i <= segs; i++)
        {
            float a = Mathf.Lerp(-half, half, (float)i / segs);
            Vector3 next = origin + (Quaternion.AngleAxis(a, Vector3.up) * fwd) * range;
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
#endif
}
