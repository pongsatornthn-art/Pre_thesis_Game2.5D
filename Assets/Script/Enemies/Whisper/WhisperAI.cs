using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using Combat.Gun;

/// <summary>
/// Boss_02 Whisper (วิสเพอร์) — ผีห้องใต้ดินที่แอบย่องจากมุมอับสายตาด้านหลังผู้เล่นและแพ้แสงตะเกียง
///
/// พฤติกรรมตาม GDD (Behavior Whisper):
///   • Super Armor 100% (IsUnstunnable = true): ปืนสั้น/อาวุธประชิดไม่สามารถฆ่าหรือทำสตันให้หยุดชะงักได้
///   • State 1 (Tracking / Stalking): ค่อยๆ ย่องอ้อมเข้ามุมอับสายตาด้านหลังผู้เล่น (MoveSpeed_Tracking = 2.5 m/s)
///     พร้อมปล่อยเสียงกระซิบและเสียงฝีเท้าเบาๆ แบบ 3D เมื่อเข้าใกล้รัศมี Sound_Warning_Radius (8.0 m)
///   • 3 ระยะเมื่อผู้เล่นรับมือด้วยตะเกียง (Lantern_Check_Angle = 60°):
///       - Zone 3 (ระยะไกล): ส่องตะเกียงทัน → ยกมือป้องหน้า (ShieldRecoil) แล้ววิ่งหนีกลับเข้าความมืด (0 DMG)
///       - Zone 2 (ระยะกลาง): ส่องตะเกียงทันแต่ช้าไปนิด → พุ่งกระโจนตวัดกรงเล็บ 1 ครั้ง (Normal Strike: ดาเมจ + จอสั่น + เสียงหัวใจเต้นแรง) แล้วชะงักแสงวิ่งหนี
///       - Zone 1 (ระยะประชิดสูงสุด): เข้าประชิดสำเร็จ (ไม่ว่าหันทันหรือไม่) → ล็อกตัวละคร + Jumpscare ปิดฉาก (999 DMG One-Hit Kill หรือ Heavy Strike ตามค่า CombatOutcome)
///   • State 2 (Full Chase): ปิดไว้เป็นค่าเริ่มต้นตามคอมเมนต์ทีมออกแบบ ("ยังไม่ใช่") — เปิดทดสอบได้จากช่อง Enable Full Chase State ใน Inspector
///
/// วิธีติดตั้งด่วนในซีน Basement: กดเมนู Tools > Whisper (ผีห้องใต้ดิน) > ติดตั้ง Boss_02 Whisper + อบ NavMesh ในซีนนี้
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(CapsuleCollider))]
public class WhisperAI : MonoBehaviour, IDamageable
{
    public enum WhisperState
    {
        Dormant,          // รอผู้เล่นลงมาห้องใต้ดิน / รอบ้านโหลดเสร็จ
        Tracking,         // State 1: ย่องอ้อมเข้ามุมอับสายตาด้านหลังผู้เล่น
        FullChase,        // State 2 (ปิดไว้ตามค่าเริ่มต้น — เปิดได้ใน Inspector)
        NormalStrike,     // Zone 2: พุ่งกระโจนฟาด 1 ครั้งแล้วหนีแสง
        ShieldRecoil,     // โดนแสงตะเกียง → ยกมือป้องหน้าชะงักสั้นๆ
        Fleeing,          // วิ่งหนีหายกลับเข้าความมืด
        Repositioning,    // พัก/ตั้งหลักในความมืดก่อนกลับมาย่องใหม่
        LethalExecution   // Zone 1: คัตซีน Jumpscare สังหารระยะประชิด
    }

    public enum WhisperCombatOutcome
    {
        ONE_HIT_KILL,     // ตาม GDD: 999 DMG ตายทันที กลับจุดเซฟล่าสุด
        HEAVY_STRIKE      // ตัวเลือกสำรองตามคอมเมนต์ "อาจจะเปลี่ยน": โดนดาเมจหนักแล้วผีถอย
    }

    // ───────────────────────── General Parameters (ตามตาราง GDD) ─────────────────────────

    [Header("General Parameters (ตามตาราง GDD)")]
    [Tooltip("MoveSpeed_Tracking — ความเร็วตอนย่องตามด้านหลังผู้เล่น (GDD: 2.5 m/s)")]
    [Min(0.5f)] public float moveSpeedTracking = 2.5f;
    [Tooltip("MoveSpeed_Chase — ความเร็วตอนวิ่งไล่ (ใช้เมื่อเปิด State 2 · GDD: 5.0 m/s)")]
    [Min(0.5f)] public float moveSpeedChase = 5.0f;
    [Tooltip("Tracking_Grace_Period — เวลาย่องประชิดด้านหลังก่อนเข้า State 2 (ใช้เมื่อเปิด State 2 · GDD: 4.0 s)")]
    [Min(0.5f)] public float trackingGracePeriod = 4.0f;
    [Tooltip("IsUnstunnable — Super Armor 100% ปืนสั้นยิงไม่สตันและไม่ตาย (GDD: TRUE)")]
    public bool isUnstunnable = true;
    [Tooltip("Sound_Warning_Radius — ระยะเริ่มได้ยินเสียงกระซิบ/ฝีเท้าเตือน (GDD: 8.0 m)")]
    [Min(1f)] public float soundWarningRadius = 8.0f;
    [Tooltip("Lantern_Check_Angle — มุมกรวยเช็คแสงตะเกียงสำรองเมื่อตรวจมุม (GDD: 60.0°)")]
    [Range(15f, 120f)] public float lanternCheckAngle = 60.0f;
    [Tooltip("Combat_Outcome — ผลลัพธ์ของ Zone 1 Lethal Execution (GDD: ONE_HIT_KILL)")]
    public WhisperCombatOutcome combatOutcome = WhisperCombatOutcome.ONE_HIT_KILL;

    // ───────────────────────── 3 ระยะ (Zone 1 / 2 / 3) ─────────────────────────

    [Header("ระยะ 3 โซนรอบผู้เล่น (เมตร)")]
    [Tooltip("Zone 1 (สีแดง): ระยะประชิดสูงสุด — เข้าถึงตรงนี้ = Lethal Execution ทันที แสงตะเกียงกันไม่ทัน")]
    [Min(0.6f)] public float zone1LethalRadius = 1.6f;
    [Tooltip("Zone 2 (สีส้ม): ระยะกลาง — โดนแสงตะเกียงในระยะนี้ = พุ่งฟาด 1 ครั้งแล้วค่อยหนีแสง")]
    [Min(1.5f)] public float zone2StrikeRadius = 4.2f;
    [Tooltip("Zone 3 (สีเหลือง): ระยะไกลสุดที่แสงตะเกียงสกัดให้ป้องหน้าและวิ่งหนีได้ (0 DMG)")]
    [Min(3f)] public float zone3RepelRadius = 12.0f;

    // ───────────────────────── พฤติกรรมการย่อง & หลบสายตา ─────────────────────────

    [Header("การย่องจากมุมอับสายตา & การหนีแสง")]
    [Tooltip("ระยะจุดเป้าหมายด้านหลังผู้เล่นตอนอ้อมหลัง")]
    [Min(1f)] public float flankBehindDistance = 3.2f;
    [Tooltip("ครึ่งมุมด้านหน้าผู้เล่นที่นับว่า 'อยู่ในสายตา' (ถ้า Whisper อยู่ตรงหน้าไกลๆ จะพยายามอ้อมข้างไปด้านหลัง)")]
    [Range(25f, 110f)] public float frontSightHalfAngle = 65f;
    [Tooltip("ต้องโดนลำแสงตะเกียงจ้าต่อเนื่องกี่วินาทีถึงจะชะงัก/หนี (กันแสงปัดผ่าน 1 เฟรม)")]
    [Min(0f)] public float repelLightExposureTime = 0.08f;
    [Tooltip("เวลาป้องหน้า/ชะงักแสงก่อนหันหลังวิ่งหนี")]
    [Min(0.05f)] public float shieldRecoilDuration = 0.38f;
    [Tooltip("ความเร็วตอนวิ่งหนีหายเข้าความมืด")]
    [Min(2f)] public float fleeSpeed = 6.2f;
    [Tooltip("ระยะวิ่งหนีต่ำสุด–สูงสุดจากผู้เล่น (เมตร)")]
    public Vector2 fleeDistanceRange = new Vector2(14f, 22f);
    [Tooltip("เวลาวิ่งหนีสูงสุดก่อนหยุดตั้งหลัก")]
    [Min(1f)] public float fleeMaxDuration = 3.5f;
    [Tooltip("เวลาพักตั้งหลักในความมืดก่อนเริ่มย่องเข้ามาใหม่ (วินาที สุ่มระหว่างช่วง)")]
    public Vector2 repositionCooldown = new Vector2(3.5f, 6.5f);

    [Header("State 2 (ปิดไว้ตามคอมเมนต์ทีมออกแบบ — เปิดทดลองได้)")]
    [Tooltip("ติ๊กเพื่อเปิด State 2: Full Chase (ใน GDD ไฮไลต์แดงไว้ว่า 'ยังไม่ใช่')")]
    public bool enableFullChaseState = false;

    // ───────────────────────── การโจมตี (Zone 2 & Zone 1) ─────────────────────────

    [Header("Zone 2: Normal Strike (จังหวะแลกหมัด)")]
    [Min(1)] public int normalStrikeDamage = 35;
    [Min(0.02f)] public float lungeTelegraphSeconds = 0.14f;
    [Min(3f)] public float lungeSpeed = 11f;
    [Min(0f)] public float normalStrikeShakeDuration = 0.35f;
    [Min(0f)] public float normalStrikeShakeAmplitude = 2.2f;
    [Min(0.5f)] public float heartbeatSurgeDuration = 4.0f;

    [Header("Zone 1: Lethal Execution (Jumpscare)")]
    [Min(1)] public int lethalDamage = 999;
    [Tooltip("ดาเมจเมื่อเปลี่ยน Combat Outcome เป็น HEAVY_STRIKE")]
    [Min(1)] public int heavyOutcomeDamage = 65;
    [Min(0.3f)] public float jumpscareDuration = 1.15f;
    [Min(0f)] public float jumpscareShakeAmplitude = 3.5f;
    public WhisperJumpscareUI jumpscareUI;

    // ───────────────────────── ขอบเขตการทำงาน & กำแพง ─────────────────────────

    [Header("พื้นที่ทำงาน & เส้นสายตา")]
    [Tooltip("ทำงานเฉพาะตอนผู้เล่นอยู่ในซีนเดียวกับผีตัวนี้ (กันไม่ให้เดินข้ามซีนตอน Basement โหลดซ้อนกับ Scene_test02)")]
    public bool onlyActiveInCurrentArea = true;
    [Tooltip("ระยะเปิดใช้งานสูงสุดจากผู้เล่น (เมตร)")]
    [Min(10f)] public float activationDistance = 55f;
    [Tooltip("Layer ที่นับเป็นกำแพงบังสายตา/แสง (Default + Wall)")]
    public LayerMask obstacleMask = (1 << 0) | (1 << 6);

    // ───────────────────────── อาร์ต & แอนิเมชัน ─────────────────────────

    [Header("Visual & Animation (เชื่อมได้ทั้ง SpriteRenderer และ Animator)")]
    public SpriteRenderer spriteRenderer;
    public Animator animator;
    [Tooltip("สีปกติของตัว Whisper (โทนมืดกลืนกับเงาห้องใต้ดิน — เปลี่ยนเป็นขาวเมื่อใส่อาร์ตจริง)")]
    public Color baseTint = new Color(0.72f, 0.75f, 0.85f, 0.94f);
    [Tooltip("สีตอนโดนแสงตะเกียงส่องจนชะงักป้องหน้า")]
    public Color lightBurnTint = new Color(1f, 0.95f, 0.78f, 1f);
    [Tooltip("สีวาบสั้นๆ ตอนกระสุนปืนยิงใส่แล้วติด Super Armor")]
    public Color superArmorFlashTint = new Color(0.55f, 0.65f, 0.95f, 1f);
    [Tooltip("ความโปร่งใสตอนวิ่งหนีหายเข้าความมืด")]
    [Range(0.05f, 1f)] public float fleeFadeAlpha = 0.28f;

    // ───────────────────────── เสียงเตือน & เอฟเฟกต์ ─────────────────────────

    [Header("Audio (เสียงกระซิบ 3D / ฝีเท้า / โจมตี / หัวใจเต้น)")]
    [Tooltip("เสียงกระซิบพึมพำวนลูปแบบ 3D — ดังขึ้นเรื่อยๆ เมื่อเข้าใกล้ในรัศมี Sound_Warning_Radius")]
    public AudioClip whisperLoopClip;
    [Range(0f, 1f)] public float whisperLoopMaxVolume = 0.85f;
    [Tooltip("เสียงกระซิบสั้นๆ แว่วเตือนครั้งแรกที่เข้าสู่รัศมี 8 เมตร")]
    public AudioClip whisperAlertClip;
    [Tooltip("เสียงฝีเท้าเบาๆ ระหว่างย่องเข้ามาในระยะเตือน")]
    public AudioClip footstepClip;
    [Min(0.4f)] public float footstepDistanceInterval = 1.45f;
    [Range(0f, 1f)] public float footstepVolume = 0.45f;
    [Tooltip("เสียงชะงัก/กรีดเบาๆ ตอนโดนแสงตะเกียงจ้า")]
    public AudioClip repelScreechClip;
    [Tooltip("เสียงกรงเล็บฟาดตอน Normal Strike (Zone 2)")]
    public AudioClip normalStrikeClip;
    [Tooltip("เสียงหัวใจเต้นแรงขึ้นหลังโดน Normal Strike (Zone 2)")]
    public AudioClip heartbeatClip;
    [Range(0f, 1f)] public float heartbeatVolume = 0.85f;
    [Tooltip("เสียงตกใจตอน Lethal Execution Jumpscare (Zone 1)")]
    public AudioClip jumpscareClip;
    [Range(0f, 1f)] public float jumpscareVolume = 1f;
    [Tooltip("เสียงทึบๆ เมื่อยิงปืนใส่แล้วติด Super Armor (เว้นว่างได้)")]
    public AudioClip superArmorBlockClip;

    // ───────────────────────── Debug ─────────────────────────

    [Header("Debug (สำหรับเพลย์เทส)")]
    [Tooltip("แสดงกล่องสถานะมุมซ้ายบนระหว่างเทส (กด F9 สลับเปิด/ปิดระหว่างเล่นได้)")]
    public bool showDebugHUD = false;
    public KeyCode toggleDebugKey = KeyCode.F9;
    public bool debugLog = true;

    // ───────────────────────── Properties สาธารณะ ─────────────────────────

    public NavMeshAgent Agent { get; private set; }
    public Transform PlayerTransform { get; private set; }
    public WhisperState CurrentState { get; private set; } = WhisperState.Dormant;
    public bool IsAttackingAnim => CurrentState == WhisperState.NormalStrike || CurrentState == WhisperState.LethalExecution;
    public bool IsBusyInExecution => CurrentState == WhisperState.LethalExecution;

    // ───────────────────────── สถานะภายใน ─────────────────────────

    private PlayerMovement playerMovement;
    private AudioSource whisperLoopSource;
    private AudioSource heartbeatSource;

    private Vector3 visualBaseLocalScale = Vector3.one;
    private Vector3 lastStepPos;
    private float stepAccumDist;
    private float repathTimer;
    private float lightExposureTimer;
    private float closeBehindTimer;
    private float stateTimer;
    private float superArmorFlashTimer;
    private float navMeshWarnCooldown;
    private float heartbeatRemaining;
    private bool wasInsideWarningRadius;
    private bool preferLeftFlank;
    private Vector3 lastTargetPos;
    private Coroutine actionCoroutine;

    // ───────────────────────── Lifecycle ─────────────────────────

    private void Awake()
    {
        Agent = GetComponent<NavMeshAgent>();
        if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (jumpscareUI == null) jumpscareUI = GetComponent<WhisperJumpscareUI>();
        if (jumpscareUI == null) jumpscareUI = gameObject.AddComponent<WhisperJumpscareUI>();

        if (spriteRenderer != null)
        {
            visualBaseLocalScale = spriteRenderer.transform.localScale;
            spriteRenderer.color = baseTint;
        }

        Agent.speed = moveSpeedTracking;
        Agent.angularSpeed = 360f;
        Agent.acceleration = 16f;
        Agent.autoBraking = false;
        Agent.stoppingDistance = 0f;

        preferLeftFlank = UnityEngine.Random.value > 0.5f;
        SetupAudioSources();
        lastStepPos = transform.position;
    }

    private void OnEnable()
    {
        TryFindPlayer();
        lastStepPos = transform.position;
    }

    private void OnDisable()
    {
        if (whisperLoopSource != null) whisperLoopSource.volume = 0f;
        if (heartbeatSource != null) heartbeatSource.volume = 0f;
    }

    private void OnCollisionEnter(Collision hit) => DoorNavBlocker.PassThroughIfUnlocked(hit, GetComponent<Collider>());
    private void OnCollisionStay(Collision hit) => DoorNavBlocker.PassThroughIfUnlocked(hit, GetComponent<Collider>());

    private void Update()
    {
        if (toggleDebugKey != KeyCode.None && Input.GetKeyDown(toggleDebugKey))
            showDebugHUD = !showDebugHUD;

        UpdateHeartbeatAudio();
        UpdateVisualFeedback();

        // ช่วงกำลังเล่นคัตซีน/พุ่งตี/ป้องหน้า ให้ Coroutine คุมต่อจนจบ
        if (CurrentState == WhisperState.LethalExecution
            || CurrentState == WhisperState.NormalStrike
            || CurrentState == WhisperState.ShieldRecoil)
        {
            UpdateAnimatorParams();
            return;
        }

        if (!EnsureReadyForGameplay())
        {
            StopWhisperAudio();
            if (CurrentState != WhisperState.Dormant)
            {
                CurrentState = WhisperState.Dormant;
                SafeStopAgent(true);
            }
            UpdateAnimatorParams();
            return;
        }

        // ถ้าผู้เล่นกำลังแอบในตู้/ใต้โต๊ะ → ให้ Whisper ถอยไปตั้งหลัก ไม่เห็นผู้เล่น
        if (HidingSpot.IsPlayerHidden)
        {
            lightExposureTimer = 0f;
            closeBehindTimer = 0f;
            if (CurrentState == WhisperState.Tracking || CurrentState == WhisperState.FullChase)
            {
                StartFleeing("ผู้เล่นแอบในจุดซ่อนตัว");
            }
        }

        float distToPlayer = FlatDistance(transform.position, PlayerTransform.position);
        UpdateWarningAudio(distToPlayer);

        switch (CurrentState)
        {
            case WhisperState.Dormant:
                EnterTracking();
                break;

            case WhisperState.Tracking:
            case WhisperState.FullChase:
                TickTrackingOrChase(distToPlayer);
                break;

            case WhisperState.Fleeing:
                TickFleeing(distToPlayer);
                break;

            case WhisperState.Repositioning:
                TickRepositioning(distToPlayer);
                break;
        }

        UpdateAnimatorParams();
    }

    // ───────────────────────── IDamageable (Super Armor 100%) ─────────────────────────

    public void TakeDamage(int damageAmount, float knockback, bool isHeavyAttack = false)
    {
        TakeDamage(damageAmount, isHeavyAttack);
    }

    public void TakeDamage(int attackDamage, bool isHeavyAttack = false)
    {
        if (isUnstunnable)
        {
            superArmorFlashTimer = 0.18f;
            PlayOneShot3D(superArmorBlockClip, 0.65f);
            if (debugLog)
                Debug.Log($"<color=#9b7bff>👻 [Whisper] Super Armor 100%! กระสุน/การโจมตี ({attackDamage} DMG) ไม่มีผลและไม่ทำให้ชะงัก</color>", this);
            return;
        }

        // กรณีดีไซเนอร์จงใจปลด IsUnstunnable เพื่อทดลอง ให้ชะงักเหมือนโดนแสง
        if (CurrentState == WhisperState.Tracking || CurrentState == WhisperState.FullChase)
        {
            StartShieldRecoilAndFlee("โดนโจมตี (ปิด Super Armor)");
        }
    }

    public void Die()
    {
        if (isUnstunnable) return;
        gameObject.SetActive(false);
    }

    /// <summary>รีเซ็ตกลับไปตั้งหลักในความมืด (EnemyFreeze หรือระบบเซฟ/อีเวนต์เรียกได้)</summary>
    public void ResetToReposition()
    {
        if (actionCoroutine != null)
        {
            StopCoroutine(actionCoroutine);
            actionCoroutine = null;
        }
        lightExposureTimer = 0f;
        closeBehindTimer = 0f;
        CurrentState = WhisperState.Repositioning;
        stateTimer = UnityEngine.Random.Range(repositionCooldown.x, repositionCooldown.y);
        SafeStopAgent(true);
    }

    // ───────────────────────── State 1: Tracking / Stalking & 3-Zone Evaluation ─────────────────────────

    private void EnterTracking()
    {
        CurrentState = WhisperState.Tracking;
        lightExposureTimer = 0f;
        closeBehindTimer = 0f;
        repathTimer = 0f;
        preferLeftFlank = UnityEngine.Random.value > 0.5f;
        SafeSetSpeed(moveSpeedTracking);
        SafeStopAgent(false);
    }

    private void TickTrackingOrChase(float distToPlayer)
    {
        bool hasClearLine = !WallBetween(transform.position + Vector3.up * 1f, PlayerTransform.position + Vector3.up * 1f);

        // 1) เช็ค Zone 1 (ระยะประชิดสูงสุด) ก่อนเสมอ — เข้าถึงตรงนี้แสงตะเกียงกันไม่ทันแล้ว!
        if (distToPlayer <= zone1LethalRadius && hasClearLine)
        {
            StartLethalExecution();
            return;
        }

        // 2) เช็คว่าโดนแสงตะเกียงส่องสกัดหรือไม่ (Zone 2 & Zone 3)
        bool hitByRepelLight = IsLitByPlayerLantern(distToPlayer);
        if (hitByRepelLight)
        {
            lightExposureTimer += Time.deltaTime;
            if (lightExposureTimer >= repelLightExposureTime)
            {
                lightExposureTimer = 0f;
                if (distToPlayer <= zone2StrikeRadius && hasClearLine)
                {
                    // กรณีที่ 2 (Zone 2): พุ่งกระโจนฟาด 1 ครั้งแล้วค่อยชะงักแสงวิ่งหนี
                    StartNormalStrike();
                    return;
                }
                else if (distToPlayer <= zone3RepelRadius)
                {
                    // กรณีที่ 3 (Zone 3): ไหวตัวทัน ป้องหน้าและวิ่งหนี 0 DMG
                    StartShieldRecoilAndFlee($"โดนแสงตะเกียงใน Zone 3 ({distToPlayer:F1}m)");
                    return;
                }
            }
        }
        else
        {
            lightExposureTimer = Mathf.Max(0f, lightExposureTimer - Time.deltaTime * 2f);
        }

        // 3) ตัวเลือก State 2: Full Chase (ปิดไว้เป็นค่าเริ่มต้นตามคอมเมนต์ "ยังไม่ใช่")
        if (enableFullChaseState && CurrentState == WhisperState.Tracking)
        {
            if (distToPlayer <= soundWarningRadius && !hitByRepelLight)
            {
                closeBehindTimer += Time.deltaTime;
                if (closeBehindTimer >= trackingGracePeriod)
                {
                    CurrentState = WhisperState.FullChase;
                    SafeSetSpeed(moveSpeedChase);
                    PlayOneShot3D(whisperAlertClip, 0.9f);
                    if (debugLog) Debug.Log("<color=red>👻 [Whisper] เข้า State 2: Full Chase!</color>", this);
                }
            }
            else
            {
                closeBehindTimer = Mathf.Max(0f, closeBehindTimer - Time.deltaTime);
            }
        }

        // 4) คำนวณเส้นทาง: ย่องอ้อมเข้ามุมอับสายตาด้านหลังผู้เล่น (หรือวิ่งตรงถ้าอยู่ State 2)
        SafeSetSpeed(CurrentState == WhisperState.FullChase ? moveSpeedChase : moveSpeedTracking);
        repathTimer -= Time.deltaTime;
        if (repathTimer <= 0f)
        {
            repathTimer = 0.22f;
            Vector3 dest = CurrentState == WhisperState.FullChase
                ? PlayerTransform.position
                : ComputeBlindSpotDestination(distToPlayer);
            MoveToNavPoint(dest);
        }
    }

    /// <summary>
    /// หาจุดปลายทางที่บังคับให้ Whisper พยายามอ้อมเข้าด้านหลัง/มุมอับสายตาผู้เล่นเสมอ
    /// </summary>
    private Vector3 ComputeBlindSpotDestination(float distToPlayer)
    {
        Vector3 playerPos = PlayerTransform.position;
        Vector3 playerFwd = GetPlayerLookDirection();
        Vector3 toWhisper = transform.position - playerPos;
        toWhisper.y = 0f;
        Vector3 toWhisperDir = toWhisper.sqrMagnitude > 0.001f ? toWhisper.normalized : -playerFwd;

        // มุมระหว่างทิศที่ผู้เล่นมองอยู่กับตำแหน่ง Whisper: 0° = อยู่หน้าผู้เล่นตรงๆ, 180° = อยู่ข้างหลังเป๊ะ
        float angleFromFront = Vector3.Angle(playerFwd, toWhisperDir);
        bool isBehindOrBlindSpot = angleFromFront >= frontSightHalfAngle;

        // ถ้าอยู่ด้านหลัง/มุมอับแล้ว หรือเข้าใกล้ระยะประชิดแล้ว → ย่องตรงเข้าหลังตัวผู้เล่น
        if (isBehindOrBlindSpot || distToPlayer <= zone2StrikeRadius * 0.85f)
        {
            // ถ้ายังอยู่ไกลกว่า Zone 2 นิดหน่อย เล็งไปด้านหลังผู้เล่นก่อนค่อยบีบเข้ามา
            if (distToPlayer > zone2StrikeRadius)
            {
                Vector3 behindPoint = playerPos - playerFwd * Mathf.Min(flankBehindDistance, distToPlayer * 0.55f);
                if (SampleReachable(behindPoint, 3.5f, out Vector3 sampledBehind))
                    return sampledBehind;
            }
            return playerPos;
        }

        // อยู่ด้านหน้าผู้เล่น → คำนวณจุดอ้อมด้านข้าง (ซ้ายหรือขวาที่ว่างและใกล้กว่า) เพื่ออ้อมไปหลังผู้เล่น
        Vector3 right = Vector3.Cross(Vector3.up, playerFwd).normalized;
        float flankRadius = Mathf.Clamp(distToPlayer * 0.7f, zone2StrikeRadius + 0.8f, 7.5f);

        Vector3 sideA = playerPos + (preferLeftFlank ? -right : right) * flankRadius - playerFwd * 1.5f;
        Vector3 sideB = playerPos + (preferLeftFlank ? right : -right) * flankRadius - playerFwd * 1.5f;

        if (SampleReachable(sideA, 3.5f, out Vector3 validA)) return validA;
        if (SampleReachable(sideB, 3.5f, out Vector3 validB))
        {
            preferLeftFlank = !preferLeftFlank;
            return validB;
        }

        // ทางตัน/โถงแคบอ้อมไม่ได้ → ย่องเข้ามาตามทางเดินตรงๆ ไม่ค้างอยู่กับที่
        return playerPos;
    }

    // ───────────────────────── Zone 2: Normal Strike → Shield Recoil → Flee ─────────────────────────

    private void StartNormalStrike()
    {
        if (actionCoroutine != null) StopCoroutine(actionCoroutine);
        actionCoroutine = StartCoroutine(NormalStrikeRoutine());
    }

    private IEnumerator NormalStrikeRoutine()
    {
        CurrentState = WhisperState.NormalStrike;
        if (debugLog) Debug.Log("<color=orange>👻 [Whisper] Zone 2 Normal Strike! พุ่งกระโจนฟาด 1 ครั้งแล้วหนีแสง</color>", this);

        SafeStopAgent(true);
        TrySetAnimatorTrigger("NormalStrike");
        PlayOneShot3D(whisperAlertClip, 0.9f);

        // ช่วงตั้งท่าพุ่งสั้นมากให้ผู้เล่นเห็นจังหวะกระโจน
        if (lungeTelegraphSeconds > 0f)
            yield return new WaitForSeconds(lungeTelegraphSeconds);

        // พุ่งเข้าหาผู้เล่นอย่างรวดเร็ว
        float lungeTimer = 0f;
        const float maxLungeSeconds = 0.45f;
        while (lungeTimer < maxLungeSeconds && !EnemyFreeze.IsFrozen && PlayerTransform != null && !HidingSpot.IsPlayerHidden)
        {
            lungeTimer += Time.deltaTime;
            Vector3 toPlayer = PlayerTransform.position - transform.position;
            toPlayer.y = 0f;
            float dist = toPlayer.magnitude;
            if (dist <= 1.35f) break;

            Vector3 step = toPlayer.normalized * (lungeSpeed * Time.deltaTime);
            if (Agent != null && Agent.isOnNavMesh)
                Agent.Move(step);
            else
                transform.position += step;

            yield return null;
        }

        if (EnemyFreeze.IsFrozen)
        {
            actionCoroutine = null;
            yield break;
        }

        // ฟาดกรงเล็บ 1 ครั้ง + จอสั่น + เสียงหัวใจเต้นแรงขึ้น
        if (!EnemyFreeze.IsFrozen && PlayerTransform != null && !HidingSpot.IsPlayerHidden && playerMovement != null && playerMovement.CurrentHealth > 0)
        {
            PlayOneShot3D(normalStrikeClip, 1f);
            playerMovement.TakeRawDamage(normalStrikeDamage);

            if (GunCameraShake.Instance != null && normalStrikeShakeAmplitude > 0f)
                GunCameraShake.Instance.Shake(normalStrikeShakeDuration, normalStrikeShakeAmplitude);

            TriggerHeartbeatSurge(heartbeatSurgeDuration);
        }

        // หลังฟาดแล้วโดนผลกระทบแสงตะเกียงทันที → ชะงักป้องหน้าและวิ่งหนีเข้าความมืด
        actionCoroutine = null;
        if (playerMovement != null && playerMovement.CurrentHealth > 0)
        {
            StartShieldRecoilAndFlee("ฟาด Zone 2 สำเร็จ → ชะงักแสงและวิ่งหนี");
        }
        else
        {
            CurrentState = WhisperState.Dormant;
        }
    }

    // ───────────────────────── Zone 3 (และหลัง Zone 2): Shield Recoil → Flee ─────────────────────────

    private void StartShieldRecoilAndFlee(string reason)
    {
        if (actionCoroutine != null) StopCoroutine(actionCoroutine);
        actionCoroutine = StartCoroutine(ShieldRecoilRoutine(reason));
    }

    private IEnumerator ShieldRecoilRoutine(string reason)
    {
        CurrentState = WhisperState.ShieldRecoil;
        if (debugLog) Debug.Log($"<color=#ffd966>👻 [Whisper] แพ้แสงตะเกียง! ({reason}) — ป้องหน้าและเตรียมวิ่งหนี</color>", this);

        SafeStopAgent(true);
        TrySetAnimatorTrigger("ShieldFace");
        PlayOneShot3D(repelScreechClip, 0.9f);

        // ถอยหลังกระตุกเบาๆ ระหว่างเอามือป้องหน้า
        float elapsed = 0f;
        Vector3 awayDir = PlayerTransform != null ? (transform.position - PlayerTransform.position) : -transform.forward;
        awayDir.y = 0f;
        awayDir = awayDir.sqrMagnitude > 0.001f ? awayDir.normalized : -transform.forward;

        while (elapsed < shieldRecoilDuration)
        {
            elapsed += Time.deltaTime;
            float backSpeed = Mathf.Lerp(2.2f, 0f, elapsed / Mathf.Max(0.01f, shieldRecoilDuration));
            if (Agent != null && Agent.isOnNavMesh)
                Agent.Move(awayDir * (backSpeed * Time.deltaTime));
            yield return null;
        }

        actionCoroutine = null;
        StartFleeing(reason);
    }

    private void StartFleeing(string reason)
    {
        CurrentState = WhisperState.Fleeing;
        stateTimer = fleeMaxDuration;
        lightExposureTimer = 0f;
        closeBehindTimer = 0f;
        TrySetAnimatorTrigger("Flee");

        SafeSetSpeed(fleeSpeed);
        SafeStopAgent(false);

        Vector3 fleeDest = FindFleeDestination();
        MoveToNavPoint(fleeDest);
    }

    private void TickFleeing(float distToPlayer)
    {
        stateTimer -= Time.deltaTime;

        bool arrived = Agent != null && Agent.isOnNavMesh && !Agent.pathPending && Agent.remainingDistance <= 1.2f;
        bool safeAndHidden = distToPlayer >= fleeDistanceRange.x && !IsLitByPlayerLantern(distToPlayer);

        if (arrived || safeAndHidden || stateTimer <= 0f)
        {
            CurrentState = WhisperState.Repositioning;
            stateTimer = UnityEngine.Random.Range(repositionCooldown.x, repositionCooldown.y);
            SafeStopAgent(true);
            if (debugLog) Debug.Log($"<color=cyan>👻 [Whisper] หนีเข้าความมืดสำเร็จ (ระยะ {distToPlayer:F1}m) — ตั้งหลัก {stateTimer:F1} วินาที</color>", this);
        }
    }

    private void TickRepositioning(float distToPlayer)
    {
        // ถ้าผู้เล่นยังแอบอยู่ หรือเดินส่องไฟมาใกล้ขณะตั้งหลัก ให้หนีต่อ
        if (HidingSpot.IsPlayerHidden) return;
        if (IsLitByPlayerLantern(distToPlayer) && distToPlayer <= zone3RepelRadius)
        {
            StartFleeing("ผู้เล่นตามมาส่องไฟขณะตั้งหลัก");
            return;
        }

        stateTimer -= Time.deltaTime;
        if (stateTimer <= 0f)
        {
            EnterTracking();
            if (debugLog) Debug.Log("<color=#c7a2ff>👻 [Whisper] เริ่มย่องติดตามผู้เล่นรอบใหม่...</color>", this);
        }
    }

    private Vector3 FindFleeDestination()
    {
        if (PlayerTransform == null) return transform.position;

        Vector3 playerPos = PlayerTransform.position;
        Vector3 awayDir = transform.position - playerPos;
        awayDir.y = 0f;
        if (awayDir.sqrMagnitude < 0.01f) awayDir = -GetPlayerLookDirection();
        awayDir.Normalize();

        Vector3 bestPos = transform.position;
        float bestScore = -1f;

        // สุ่มหาจุดมืดไกลจากผู้เล่นและหลุดแนวสายตา
        for (int i = 0; i < 14; i++)
        {
            float yaw = i < 6 ? UnityEngine.Random.Range(-65f, 65f) : UnityEngine.Random.Range(-180f, 180f);
            float dist = UnityEngine.Random.Range(fleeDistanceRange.x, fleeDistanceRange.y);
            Vector3 candidate = playerPos + (Quaternion.AngleAxis(yaw, Vector3.up) * awayDir) * dist;

            if (!SampleReachable(candidate, 4.5f, out Vector3 hitPos)) continue;

            float d = FlatDistance(hitPos, playerPos);
            bool behindWall = WallBetween(hitPos + Vector3.up * 1f, playerPos + Vector3.up * 1f);
            float score = d + (behindWall ? 8f : 0f);
            if (score > bestScore)
            {
                bestScore = score;
                bestPos = hitPos;
            }
        }

        return bestPos;
    }

    // ───────────────────────── Zone 1: Lethal Execution (Jumpscare) ─────────────────────────

    private void StartLethalExecution()
    {
        if (actionCoroutine != null) StopCoroutine(actionCoroutine);
        actionCoroutine = StartCoroutine(LethalExecutionRoutine());
    }

    private IEnumerator LethalExecutionRoutine()
    {
        CurrentState = WhisperState.LethalExecution;
        SafeStopAgent(true);
        StopWhisperAudio();
        TrySetAnimatorTrigger("LethalExecution");

        if (debugLog)
            Debug.Log($"<color=red>💀 [Whisper] Zone 1 Lethal Execution! ({combatOutcome})</color>", this);

        bool lockedPlayer = false;
        if (playerMovement != null)
        {
            playerMovement.PushActionLock();
            lockedPlayer = true;
        }
        EnemyFreeze.Push();

        bool done = false;
        Sprite fallbackSprite = spriteRenderer != null ? spriteRenderer.sprite : null;

        if (jumpscareUI != null)
        {
            jumpscareUI.Play(
                fallbackSprite,
                jumpscareClip,
                jumpscareDuration,
                jumpscareShakeAmplitude,
                jumpscareVolume,
                () => done = true
            );
            while (!done) yield return null;
        }
        else
        {
            PlayOneShot3D(jumpscareClip, jumpscareVolume);
            yield return new WaitForSecondsRealtime(jumpscareDuration);
        }

        EnemyFreeze.Pop();
        if (lockedPlayer && playerMovement != null)
            playerMovement.PopActionLock();

        actionCoroutine = null;

        if (playerMovement != null && playerMovement.CurrentHealth > 0)
        {
            if (combatOutcome == WhisperCombatOutcome.ONE_HIT_KILL)
            {
                // 999 DMG → PlayerMovement.Die() → PlayerDeathWatcher → DeathHandler (โหลดเซฟล่าสุด)
                playerMovement.TakeRawDamage(lethalDamage);
                CurrentState = WhisperState.Dormant;
            }
            else
            {
                // ตัวเลือกสำรองถ้าทีมปรับเป็นไม่ตายทันที
                playerMovement.TakeRawDamage(heavyOutcomeDamage);
                TriggerHeartbeatSurge(heartbeatSurgeDuration);
                if (playerMovement.CurrentHealth > 0)
                    StartFleeing("จบ Heavy Strike");
                else
                    CurrentState = WhisperState.Dormant;
            }
        }
        else
        {
            CurrentState = WhisperState.Dormant;
        }
    }

    // ───────────────────────── การตรวจจับแสงตะเกียง & สภาพแวดล้อม ─────────────────────────

    private bool IsLitByPlayerLantern(float distToPlayer)
    {
        if (distToPlayer > zone3RepelRadius) return false;

        PlayerLantern lantern = PlayerLantern.Instance;
        if (lantern == null) return false;

        // ใช้ระบบเช็คกรวยแสง + Raycast กำแพงจาก PlayerLantern โดยตรง
        if (!lantern.IsRepellingLightActive) return false;
        float checkRange = Mathf.Min(zone3RepelRadius, lantern.CurrentBeamRange);
        if (distToPlayer > checkRange) return false;

        float angle = lanternCheckAngle > 0f ? lanternCheckAngle : lantern.checkAngle;
        return lantern.IsPointInSightCone(transform.position, checkRange, angle, requireLineOfSight: true);
    }

    private Vector3 GetPlayerLookDirection()
    {
        if (PlayerLantern.Instance != null)
        {
            Vector3 dir = PlayerLantern.Instance.AimDirection;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f) return dir.normalized;
        }

        if (playerMovement != null && playerMovement.aimAnchor != null)
        {
            Vector3 f = playerMovement.aimAnchor.forward;
            f.y = 0f;
            if (f.sqrMagnitude > 0.001f) return f.normalized;
        }

        if (PlayerTransform != null)
        {
            Vector3 f = PlayerTransform.forward;
            f.y = 0f;
            if (f.sqrMagnitude > 0.001f) return f.normalized;
        }

        return Vector3.forward;
    }

    private bool EnsureReadyForGameplay()
    {
        if (PauseManager.Instance != null && PauseManager.Instance.IsPaused) return false;
        if (AreaService.IsTraveling) return false;
        if (onlyActiveInCurrentArea && !AreaService.IsCurrentAreaScene(gameObject.scene)) return false;

        if (PlayerTransform == null || playerMovement == null)
        {
            if (!TryFindPlayer()) return false;
        }

        if (playerMovement != null && playerMovement.CurrentHealth <= 0) return false;

        float dist = FlatDistance(transform.position, PlayerTransform.position);
        if (dist > activationDistance) return false;

        // ตรวจสอบว่าอยู่บน NavMesh (ถ้าหลุดเล็กน้อยลองดึงเข้า NavMesh ใกล้สุด)
        if (Agent != null && !Agent.isOnNavMesh)
        {
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 5f, NavMesh.AllAreas))
            {
                Agent.Warp(hit.position);
            }
            else
            {
                if (Time.time >= navMeshWarnCooldown)
                {
                    navMeshWarnCooldown = Time.time + 5f;
                    Debug.LogWarning("[WhisperAI] ซีนนี้ยังไม่มี NavMesh ใต้ตัว Whisper! กรุณากดเมนู Tools > Whisper (ผีห้องใต้ดิน) > 1. อบ NavMesh ห้องใต้ดิน", this);
                }
                return false;
            }
        }

        return true;
    }

    private bool TryFindPlayer()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null) return false;
        PlayerTransform = player.transform;
        playerMovement = player.GetComponent<PlayerMovement>();
        return true;
    }

    private bool WallBetween(Vector3 from, Vector3 to)
    {
        int mask = obstacleMask.value != 0 ? obstacleMask.value : ((1 << 0) | (1 << 6));
        Vector3 dir = to - from;
        float dist = dir.magnitude;
        if (dist < 0.05f) return false;

        foreach (RaycastHit hit in Physics.RaycastAll(from, dir / dist, dist, mask, QueryTriggerInteraction.Ignore))
        {
            Transform hitT = hit.collider.transform;
            if (hitT == transform || hitT.IsChildOf(transform)) continue;
            if (PlayerTransform != null && (hitT == PlayerTransform || hitT.IsChildOf(PlayerTransform))) continue;
            if (hit.collider.GetComponentInParent<NavMeshAgent>() != null) continue;
            return true;
        }
        return false;
    }

    private bool SampleReachable(Vector3 worldPos, float sampleRadius, out Vector3 result)
    {
        result = worldPos;
        if (Agent == null || !Agent.isOnNavMesh) return false;
        if (!NavMesh.SamplePosition(worldPos, out NavMeshHit hit, sampleRadius, NavMesh.AllAreas)) return false;

        NavMeshPath path = new NavMeshPath();
        if (Agent.CalculatePath(hit.position, path) && path.status == NavMeshPathStatus.PathComplete)
        {
            result = hit.position;
            return true;
        }
        return false;
    }

    private void MoveToNavPoint(Vector3 destination)
    {
        if (Agent == null || !Agent.isOnNavMesh) return;
        if (NavMesh.SamplePosition(destination, out NavMeshHit hit, 3.5f, NavMesh.AllAreas))
        {
            lastTargetPos = hit.position;
            Agent.SetDestination(hit.position);
        }
    }

    private void SafeSetSpeed(float speed)
    {
        if (Agent != null) Agent.speed = speed;
    }

    private void SafeStopAgent(bool stop)
    {
        if (Agent == null || !Agent.isActiveAndEnabled || !Agent.isOnNavMesh) return;
        Agent.isStopped = stop;
        if (stop)
        {
            Agent.velocity = Vector3.zero;
            Agent.ResetPath();
        }
    }

    // ───────────────────────── เสียงเตือน 3D & เสียงหัวใจเต้น ─────────────────────────

    private void SetupAudioSources()
    {
        GameObject loopObj = new GameObject("Audio_WhisperWarning3D");
        loopObj.transform.SetParent(transform, false);
        loopObj.transform.localPosition = Vector3.up * 1.4f;
        whisperLoopSource = loopObj.AddComponent<AudioSource>();
        whisperLoopSource.clip = whisperLoopClip;
        whisperLoopSource.loop = true;
        whisperLoopSource.playOnAwake = false;
        whisperLoopSource.spatialBlend = 1f; // 3D เต็มรูปแบบเพื่อให้ฟังทิศด้านหลังได้ชัด
        whisperLoopSource.rolloffMode = AudioRolloffMode.Linear;
        whisperLoopSource.minDistance = 1.2f;
        whisperLoopSource.maxDistance = Mathf.Max(soundWarningRadius + 2f, 10f);
        whisperLoopSource.volume = 0f;

        GameObject hbObj = new GameObject("Audio_HeartbeatSurge2D");
        hbObj.transform.SetParent(transform, false);
        heartbeatSource = hbObj.AddComponent<AudioSource>();
        heartbeatSource.clip = heartbeatClip;
        heartbeatSource.loop = true;
        heartbeatSource.playOnAwake = false;
        heartbeatSource.spatialBlend = 0f;
        heartbeatSource.volume = 0f;
    }

    private void UpdateWarningAudio(float distToPlayer)
    {
        bool stalkingNow = CurrentState == WhisperState.Tracking || CurrentState == WhisperState.FullChase;
        bool inWarningRadius = stalkingNow && distToPlayer <= soundWarningRadius;

        if (inWarningRadius && !wasInsideWarningRadius)
        {
            // แว่วเสียงกระซิบเตือนครั้งแรกที่ย่องเข้ามาระยะ 8m
            PlayOneShot3D(whisperAlertClip, 0.72f);
        }
        wasInsideWarningRadius = inWarningRadius;

        // 1) เสียงกระซิบลูป 3D ที่ค่อยๆ ดังขึ้นตามระยะใกล้
        if (whisperLoopSource != null && whisperLoopClip != null)
        {
            if (whisperLoopSource.clip != whisperLoopClip) whisperLoopSource.clip = whisperLoopClip;
            whisperLoopSource.maxDistance = Mathf.Max(soundWarningRadius + 2f, 10f);

            float targetVol = 0f;
            if (inWarningRadius)
            {
                float closeness = 1f - Mathf.Clamp01(distToPlayer / Mathf.Max(0.1f, soundWarningRadius));
                targetVol = Mathf.Lerp(0.18f, whisperLoopMaxVolume, closeness);
                if (!whisperLoopSource.isPlaying) whisperLoopSource.Play();
            }

            whisperLoopSource.volume = Mathf.MoveTowards(whisperLoopSource.volume, targetVol, Time.deltaTime * 2.2f);
            if (whisperLoopSource.volume <= 0.005f && whisperLoopSource.isPlaying)
                whisperLoopSource.Stop();
        }

        // 2) เสียงฝีเท้าเบาๆ ระหว่างย่องในระยะเตือน
        Vector3 delta = transform.position - lastStepPos;
        delta.y = 0f;
        lastStepPos = transform.position;

        if (inWarningRadius && footstepClip != null)
        {
            stepAccumDist += delta.magnitude;
            if (stepAccumDist >= footstepDistanceInterval)
            {
                stepAccumDist = 0f;
                float closeness = 1f - Mathf.Clamp01(distToPlayer / Mathf.Max(0.1f, soundWarningRadius));
                PlayOneShot3D(footstepClip, footstepVolume * Mathf.Lerp(0.35f, 1f, closeness));
            }
        }
        else
        {
            stepAccumDist = 0f;
        }
    }

    private void StopWhisperAudio()
    {
        wasInsideWarningRadius = false;
        if (whisperLoopSource != null)
        {
            whisperLoopSource.volume = 0f;
            if (whisperLoopSource.isPlaying) whisperLoopSource.Stop();
        }
    }

    private void TriggerHeartbeatSurge(float duration)
    {
        if (heartbeatClip == null || heartbeatSource == null) return;
        heartbeatRemaining = Mathf.Max(heartbeatRemaining, duration);
        if (heartbeatSource.clip != heartbeatClip) heartbeatSource.clip = heartbeatClip;
        if (!heartbeatSource.isPlaying) heartbeatSource.Play();
    }

    private void UpdateHeartbeatAudio()
    {
        if (heartbeatSource == null) return;
        if (heartbeatRemaining > 0f)
        {
            heartbeatRemaining -= Time.unscaledDeltaTime;
            float fade = Mathf.Clamp01(heartbeatRemaining / Mathf.Max(0.5f, heartbeatSurgeDuration * 0.45f));
            heartbeatSource.volume = heartbeatVolume * fade;
            heartbeatSource.pitch = Mathf.Lerp(1.05f, 1.32f, fade);
        }
        else if (heartbeatSource.isPlaying)
        {
            heartbeatSource.volume = 0f;
            heartbeatSource.Stop();
        }
    }

    private void PlayOneShot3D(AudioClip clip, float volume)
    {
        if (clip == null) return;
        IAudioService audio = ServiceLocator.GetOptional<IAudioService>();
        if (audio != null)
        {
            audio.PlaySFX(clip, transform.position + Vector3.up * 1.2f, volume, true);
            return;
        }
        AudioSource.PlayClipAtPoint(clip, transform.position + Vector3.up * 1.2f, volume);
    }

    // ───────────────────────── Visual & Animator Feedback ─────────────────────────

    private void UpdateVisualFeedback()
    {
        if (spriteRenderer == null) return;

        Color targetColor = baseTint;
        Vector3 targetScale = visualBaseLocalScale;

        if (CurrentState == WhisperState.ShieldRecoil)
        {
            targetColor = lightBurnTint;
            // สั่นและหดตัวป้องหน้าเล็กน้อยให้เห็นชัดแม้ยังใช้สไปรท์ชั่วคราว
            float shake = Mathf.Sin(Time.time * 48f) * 0.06f;
            targetScale = new Vector3(
                visualBaseLocalScale.x * (0.92f + shake),
                visualBaseLocalScale.y * 0.90f,
                visualBaseLocalScale.z
            );
        }
        else if (CurrentState == WhisperState.NormalStrike)
        {
            targetColor = new Color(1f, 0.35f, 0.35f, 1f);
            targetScale = new Vector3(
                visualBaseLocalScale.x * 1.16f,
                visualBaseLocalScale.y * 1.12f,
                visualBaseLocalScale.z
            );
        }
        else if (CurrentState == WhisperState.Fleeing || CurrentState == WhisperState.Repositioning)
        {
            targetColor = new Color(baseTint.r * 0.65f, baseTint.g * 0.65f, baseTint.b * 0.72f, fleeFadeAlpha);
        }

        if (superArmorFlashTimer > 0f)
        {
            superArmorFlashTimer -= Time.deltaTime;
            targetColor = Color.Lerp(targetColor, superArmorFlashTint, Mathf.Clamp01(superArmorFlashTimer / 0.18f));
        }

        float k = 1f - Mathf.Exp(-14f * Time.deltaTime);
        spriteRenderer.color = Color.Lerp(spriteRenderer.color, targetColor, k);
        spriteRenderer.transform.localScale = Vector3.Lerp(spriteRenderer.transform.localScale, targetScale, k);
    }

    private void UpdateAnimatorParams()
    {
        if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return;
        float speed = Agent != null && Agent.isOnNavMesh ? Agent.velocity.magnitude : 0f;
        TrySetAnimatorFloat("Speed", speed);
    }

    private void TrySetAnimatorTrigger(string paramName)
    {
        if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return;
        foreach (AnimatorControllerParameter p in animator.parameters)
        {
            if (p.type == AnimatorControllerParameterType.Trigger && p.name == paramName)
            {
                animator.SetTrigger(paramName);
                return;
            }
        }
    }

    private void TrySetAnimatorFloat(string paramName, float value)
    {
        foreach (AnimatorControllerParameter p in animator.parameters)
        {
            if (p.type == AnimatorControllerParameterType.Float && p.name == paramName)
            {
                animator.SetFloat(paramName, value);
                return;
            }
        }
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    // ───────────────────────── Debug HUD & Scene Gizmos ─────────────────────────

    private void OnGUI()
    {
        if (!showDebugHUD) return;

        float dist = PlayerTransform != null ? FlatDistance(transform.position, PlayerTransform.position) : -1f;
        string zoneLabel = dist < 0f ? "-"
                         : dist <= zone1LethalRadius ? "ZONE 1 (Lethal)"
                         : dist <= zone2StrikeRadius ? "ZONE 2 (Normal Strike)"
                         : dist <= zone3RepelRadius ? "ZONE 3 (Repel Safe)"
                         : "Outside";
        bool lit = dist >= 0f && IsLitByPlayerLantern(dist);

        GUI.Box(new Rect(14f, 14f, 320f, 118f), "Boss_02 Whisper Debug (F9 ซ่อน)");
        GUI.Label(new Rect(24f, 38f, 300f, 22f), $"State: {CurrentState}  |  NavMesh: {(Agent != null && Agent.isOnNavMesh)}");
        GUI.Label(new Rect(24f, 58f, 300f, 22f), $"Distance: {dist:F2}m  |  {zoneLabel}");
        GUI.Label(new Rect(24f, 78f, 300f, 22f), $"Warning (<= {soundWarningRadius:F1}m): {wasInsideWarningRadius}  |  Lit: {lit}");
        GUI.Label(new Rect(24f, 98f, 300f, 22f), $"SuperArmor: {isUnstunnable}  |  Outcome: {combatOutcome}");
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Vector3 center = transform.position + Vector3.up * 0.1f;
        DrawCircleGizmo(center, zone1LethalRadius, new Color(1f, 0.15f, 0.15f, 0.9f));
        DrawCircleGizmo(center, zone2StrikeRadius, new Color(1f, 0.55f, 0.1f, 0.8f));
        DrawCircleGizmo(center, soundWarningRadius, new Color(0.2f, 0.85f, 1f, 0.65f));
        DrawCircleGizmo(center, zone3RepelRadius, new Color(1f, 0.92f, 0.25f, 0.45f));

        if (Application.isPlaying && lastTargetPos != Vector3.zero)
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawLine(center, lastTargetPos + Vector3.up * 0.1f);
            Gizmos.DrawSphere(lastTargetPos + Vector3.up * 0.1f, 0.2f);
        }
    }

    private static void DrawCircleGizmo(Vector3 center, float radius, Color color)
    {
        Gizmos.color = color;
        const int segs = 32;
        Vector3 prev = center + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= segs; i++)
        {
            float rad = (i / (float)segs) * Mathf.PI * 2f;
            Vector3 next = center + new Vector3(Mathf.Cos(rad) * radius, 0f, Mathf.Sin(rad) * radius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
#endif
}
