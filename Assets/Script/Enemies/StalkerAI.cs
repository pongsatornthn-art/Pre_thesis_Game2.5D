using UnityEngine;
using UnityEngine.AI;

public class StalkerAI : MonoBehaviour, IDamageable
{
    [Header("Stats")]
    public float searchSpeed = 2.5f;
    public float chaseSpeed = 5.0f;
    public float stunDuration = 2.5f;
    public bool isInvincible = true;
    public float killDistance = 2.0f;

    [Header("Super Armor (Boss)")]
    public bool hasSuperArmor = false;
    private Coroutine superArmorCoroutine;

    [Header("โหมดคลั่ง (2026-12-18 นา: ยิงสตันบ่อย = บอสโหดขึ้น)")]
    [Tooltip("ติ๊ก = เปิดโหมดคลั่ง · ไม่ติ๊ก = ยิงแล้วสตันได้ตลอดเหมือนเดิม")]
    public bool enableEnrage = true;
    [Tooltip("โดนสตันครบกี่ครั้งถึงจะคลั่ง (คลั่งค้างจนกว่าจะออกจากโลก PTSD)")]
    [Min(1)] public int stunsToEnrage = 3;
    [Tooltip("ความเร็ววิ่งไล่ตอนคลั่ง (ปกติใช้ช่อง Chase Speed · ผู้เล่นวิ่งเต็มที่ = 5)")]
    [Min(0.1f)] public float enragedChaseSpeed = 6.5f;
    [Tooltip("คลั่งแล้วตัว/หัวโตขึ้นกี่เท่า (1 = ไม่โต)")]
    [Min(1f)] public float enrageScale = 1.3f;
    [Tooltip("ค่อยๆ โตจนสุดภายในกี่วินาที")]
    [Min(0f)] public float enrageGrowSeconds = 1f;
    [Tooltip("ชิ้นที่จะให้โต (เว้นว่าง = หารูปสไปรท์ลูกของบอสเอง) · ถ้าวันหลังมีหัวแยกชิ้น ลากหัวมาใส่ช่องนี้")]
    public Transform enrageVisual;
    [Tooltip("เสียงตอนเริ่มคลั่ง (เว้นว่าง = ใช้ Chase Roar Clip / Scream Clip)")]
    public AudioClip enrageClip;
    [Range(0f, 1f)] public float enrageVolume = 1f;

    /// <summary>บอสกำลังคลั่งอยู่ไหม (คลั่ง = ยิงไม่สตัน + วิ่งเร็วขึ้น)</summary>
    public bool IsEnraged { get; private set; }
    private int stunCount;
    private float baseChaseSpeed;
    private Vector3 baseVisualScale = Vector3.one;
    private Coroutine enrageGrowRoutine;

    [Header("Audio")]
    public AudioClip screamClip;
    [Range(0f, 1f)] public float screamVolume = 1f;
    [Header("[Claude 2026-11-12] เสียงตอนไล่ (ต้าบอกขาด 2 อัน — ใส่ไฟล์แล้วทำงานเลย)")]
    [Tooltip("เสียงคำรามตอนเห็นผู้เล่นแล้วเริ่มไล่ (เล่นครั้งเดียวตอนเข้าช่วงคำราม)")]
    public AudioClip chaseRoarClip;
    [Tooltip("AudioSource บนตัวบอสที่ใส่คลิปเสียงวิ่ง (Loop) — เปิดเองตอนวิ่งไล่ ปิดเองตอนเลิกไล่ · เว้นว่างได้")]
    public AudioSource chaseRunLoop;

    [Header("Director AI (การเดินซุ่มรอบๆ ผู้เล่น)")]
    public float lurkMinRadius = 10f;
    public float lurkMaxRadius = 20f;
    public float minionShoutHearRadius = 50f;
    public float minShoutSuspicion = 20f;
    public float maxShoutSuspicion = 100f;

    [Header("ออกล่า (2026-11-24 นา: บอสเดินทั่วแมพ + โหดขึ้น)")]
    [Tooltip("ไม่เจอผู้เล่นนานกี่วิ ถึงจะ 'ได้กลิ่น' เต็มที่ (เดินมาย่านที่ผู้เล่นอยู่บ่อยสุด) — เพิ่งไล่เสร็จ = เดินสุ่มทั่วบ้านก่อน")]
    [Min(1f)] public float heatBuildSeconds = 150f;
    [Tooltip("โอกาสเดินไปย่านผู้เล่น ตอนเพิ่งเริ่ม (0) → ตอนได้กลิ่นเต็ม (1) · [2026-11-24] ลดลง (นา: บอสโผล่มาใส่บ่อยเกิน)")]
    public Vector2 huntChance = new Vector2(0.1f, 0.4f);
    [Tooltip("ระยะห่างจากผู้เล่น (เมตร) ที่บอสจะเดินไปดม ตอนเลือกไปย่านผู้เล่น")]
    public Vector2 huntRadius = new Vector2(5f, 13f);
    [Tooltip("ไปถึงจุดแล้วยืนฟังกี่วิ (สุ่มระหว่างค่า)")]
    public Vector2 roamPauseSeconds = new Vector2(0.8f, 2.2f);
    [Tooltip("เห็นผู้เล่นแล้วกรีดร้องกี่วิก่อนวิ่ง (เดิม 3 + คำรามอีก 3 = ผู้เล่นหนีไปไกลแล้ว)")]
    [Min(0f)] public float screamSeconds = 0.8f;
    [Tooltip("หลุดสายตาแล้วยังวิ่งตามจุดที่เห็นล่าสุดอีกกี่วิ ก่อนเปลี่ยนเป็นค้นหา")]
    [Min(0f)] public float loseSightGraceSeconds = 5f;
    [Tooltip("ค้นหารอบๆ จุดที่คลาดกันกี่วิ ก่อนกลับไปเดินล่า")]
    [Min(0f)] public float searchSeconds = 12f;
    [Tooltip("ค้นหาในรัศมีกี่เมตรรอบจุดที่คลาดกัน")]
    [Min(1f)] public float searchRadius = 6f;
    [Tooltip("เกจขึ้นเร็วแค่ไหนตอนได้ยินเสียง (ต่อวินาที · เต็ม 100)")]
    [Min(1f)] public float hearingFillRate = 160f;

    /// <summary>เวลาล่าสุดที่บอสเจอตัวผู้เล่น (เริ่มไล่) — ใช้คำนวณ "ได้กลิ่น"</summary>
    [System.NonSerialized] public float lastContactTime;
    /// <summary>0 = เพิ่งเจอกัน (เดินสุ่มทั่วบ้าน) · 1 = ไม่เจอนานแล้ว (มุ่งมาย่านผู้เล่น)</summary>
    public float HuntHeat => Mathf.Clamp01((Time.time - lastContactTime) / heatBuildSeconds);

    [Header("Jumpscare Minigame")]
    public StalkerJumpscareUI jumpscareUI; // ลาก Canvas UI มินิเกมมาใส่ช่องนี้
    public int jumpscareDamage = 40; // ดาเมจที่โดนถ้าหลอดหมด
    public float baseHpDrainRate = 25f; // ความเร็วที่หลอดลดลง
    [Tooltip("ค่าความแรงในการคลิกแต่ละครั้ง (แนะนำ 10-15 สำหรับหลอด 100)")]
    public float drainReductionPerPress = 10f;
    public KeyCode requiredInputButton = KeyCode.E;
    public float postEscapeTeleportRadius = 15f;

    [Header("Sensors (Vision & Sound)")]
    public float sightRadius = 8f;
    public float sightAngle = 60f;
    public float soundSenseRadius = 18f;
    [Tooltip("[Claude 2026-11-12] วงในรอบตัว: ผู้เล่นเข้าใกล้กว่านี้ (เมตร) = รู้ตัวทันที ไม่สนทิศที่หัน (ยกเว้นมีกำแพงคั่น)")]
    public float instantNoticeRadius = 2f;
    public LayerMask obstacleMask;

    [Header("Jumpscare Minigame")]
    public float minigameDuration = 5f;

    public NavMeshAgent Agent { get; private set; }
    public Transform PlayerTransform { get; private set; }
    public AwarenessSystem Awareness { get; private set; }
    private IStalkerState currentState;

    public IStalkerState CurrentState => currentState;

    /// <summary>[2026-11-21] จุดสุดท้ายที่บอสเห็น/ได้ยินผู้เล่น — ตอนไล่จะวิ่งไปจุดนี้ (เดิมวิ่งตามตำแหน่งจริงทะลุกำแพง)</summary>
    public Vector3 LastKnownPlayerPos { get; set; }

    /// <summary>[2026-11-21] ไม่มีกำแพงคั่นระหว่างบอสกับผู้เล่น (ใช้ก่อนจับ / ก่อนวาร์ปแก้ติด)</summary>
    public bool ClearLineTo(Vector3 worldPos)
    {
        return !WallBetween(transform.position + Vector3.up * 1f, worldPos + Vector3.up * 1f);
    }

    [Header("Debug UI")]
    public TMPro.TMP_Text debugStateText;

    private bool isInMinigame = false;

    // [2026-11-24] ชนบานประตูที่ไม่ล็อก = ทะลุ (เดิมเดินชนบานค้าง)
    private void OnCollisionEnter(Collision hit) => DoorNavBlocker.PassThroughIfUnlocked(hit, GetComponent<Collider>());

    private void Awake()
    {
        Agent = GetComponent<NavMeshAgent>();
        Awareness = GetComponent<AwarenessSystem>();
        if (Awareness == null) Awareness = gameObject.AddComponent<AwarenessSystem>();
        Awareness.fillRateBase = hearingFillRate;   // [2026-11-24] เดิม 80 = ได้ยินแล้วเกจขึ้นช้า ผู้เล่นหนีไปไกลแล้ว

        // [2026-12-18] โหมดคลั่ง — จำค่าเดิมไว้คืนตอนออกจาก PTSD / โหลดเซฟ
        baseChaseSpeed = chaseSpeed;
        if (enrageVisual == null)
        {
            // หาตัวรูปบอสจริง (มี MonsterSpriteAnimator) ก่อน — กันไปโดนเงา BlobShadow · ไม่ขยายตัวหลัก (ชนกับ NavMesh/คอลไลเดอร์)
            MonsterSpriteAnimator anim = GetComponentInChildren<MonsterSpriteAnimator>(true);
            Transform t = anim != null ? anim.transform : GetComponentInChildren<SpriteRenderer>(true)?.transform;
            if (t != null && t != transform) enrageVisual = t;
        }
        if (enrageVisual != null) baseVisualScale = enrageVisual.localScale;
        else if (enableEnrage) Debug.LogWarning("[StalkerAI] โหมดคลั่ง: หารูปบอสที่จะให้โตไม่เจอ — ลากชิ้นที่จะให้โตใส่ช่อง Enrage Visual (ยังเร็วขึ้น/ไม่สตันตามปกติ)", this);

        GameEventBus.Subscribe<WorldModeChangedEvent>(OnWorldModeChanged);
        GameEventBus.Subscribe<GameLoadedEvent>(OnGameLoaded);
    }

    private void OnWorldModeChanged(WorldModeChangedEvent e) { if (e.ExitedPtsd) ResetEnrage(); }
    private void OnGameLoaded(GameLoadedEvent e) => ResetEnrage();

    /// <summary>บอสคลั่ง: วิ่งเร็วขึ้น · ยิงไม่สตัน · ตัวค่อยๆ โต · คำราม 1 ที</summary>
    private void Enrage()
    {
        if (IsEnraged) return;
        IsEnraged = true;
        chaseSpeed = enragedChaseSpeed;
        if (Agent != null && currentState is StalkerStateChase) Agent.speed = chaseSpeed;

        AudioClip clip = enrageClip != null ? enrageClip : (chaseRoarClip != null ? chaseRoarClip : screamClip);
        IAudioService audio = ServiceLocator.GetOptional<IAudioService>();
        if (audio != null && clip != null) audio.PlaySFX(clip, transform.position, enrageVolume, false);

        if (enrageVisual != null && isActiveAndEnabled)
        {
            if (enrageGrowRoutine != null) StopCoroutine(enrageGrowRoutine);
            enrageGrowRoutine = StartCoroutine(EnrageGrowRoutine());
        }
        Debug.Log("<color=red>🦇 Stalker คลั่งแล้ว! วิ่งเร็วขึ้น + ยิงไม่สตันอีก</color>");
    }

    private System.Collections.IEnumerator EnrageGrowRoutine()
    {
        Vector3 from = enrageVisual.localScale;
        Vector3 to = baseVisualScale * enrageScale;
        float t = 0f;
        while (t < enrageGrowSeconds)
        {
            t += Time.deltaTime;
            enrageVisual.localScale = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / enrageGrowSeconds));
            yield return null;
        }
        enrageVisual.localScale = to;
        enrageGrowRoutine = null;
    }

    /// <summary>กลับเป็นบอสปกติ (ออกจากโลก PTSD / โหลดเซฟ)</summary>
    public void ResetEnrage()
    {
        stunCount = 0;
        IsEnraged = false;
        chaseSpeed = baseChaseSpeed;
        if (enrageGrowRoutine != null) { StopCoroutine(enrageGrowRoutine); enrageGrowRoutine = null; }
        if (enrageVisual != null) enrageVisual.localScale = baseVisualScale;
    }

    private void Start()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null) PlayerTransform = player.transform;


        if (jumpscareUI == null)
            jumpscareUI = FindFirstObjectByType<StalkerJumpscareUI>();

        ChangeState(new StalkerStateLurk());

        // [คืนโดย Claude 2026-11-11 เจ้าของสั่ง] รับสัญญาณตอนมินเนียนตะโกนเรียก (Director AI) — ปอเคยคอมเมนต์ปิดไว้
        PTSDMonsterAI.OnMinionShout += HandleMinionShout;
    }

    private void OnDestroy()
    {
        PTSDMonsterAI.OnMinionShout -= HandleMinionShout;
        GameEventBus.Unsubscribe<WorldModeChangedEvent>(OnWorldModeChanged);
        GameEventBus.Unsubscribe<GameLoadedEvent>(OnGameLoaded);
    }

    private void HandleMinionShout(Vector3 minionPos)
    {
        if (isInMinigame) return;

        // เช็คระยะห่างว่ามินเนี่ยนที่ร้อง อยู่ในรัศมีการได้ยินหรือไม่
        float distance = Vector3.Distance(transform.position, minionPos);
        if (distance > minionShoutHearRadius) return;

        float distanceFactor = 1f - (distance / minionShoutHearRadius);
        float suspicionLevel = Mathf.Lerp(minShoutSuspicion, maxShoutSuspicion, distanceFactor);
        Debug.Log($"🦇 Stalker ได้ยินเสียง! (ระยะ {distance:F1}m) ความสงสัย: {suspicionLevel:F0}% กำลังเดินไปสำรวจ...");

        Awareness.AddAwareness(suspicionLevel);
        ChangeState(new StalkerStateAlert(minionPos, suspicionLevel));
    }

    private void Update()
    {
        if (isInMinigame) return; // ถ้ากำลังยื้อยุดอยู่ บอสจะหยุดทำงานชั่วคราว

        currentState?.UpdateState(this);
    }

    // ----- ระบบเข้าหน้ายื้อยุด -----
    /// <summary>
    /// [แก้โดย Claude 2026-11-11] จุดเดียวที่ "จับผู้เล่น" — StalkerStateChase เรียกเมื่อถึงระยะ killDistance
    /// เดิมมี 2 ทาง (เช็คระยะทุกเฟรมของปอ + Chase → StalkerStateKill กด E เดิม) → มินิเกมซ้อนกัน / จับตอนบอสยังไม่ได้ไล่
    /// ตอนนี้: มีหน้ามือผี (jumpscareUI) = ใช้ของปอ · ไม่มี = ใช้มินิเกมกด E เดิม (StalkerStateKill)
    /// </summary>
    public void CatchPlayer()
    {
        if (isInMinigame || HidingSpot.IsPlayerHidden) return;
        if (jumpscareUI != null) StartJumpscare();
        else ChangeState(new StalkerStateKill());
    }

    private void StartJumpscare()
    {
        isInMinigame = true;
        Agent.isStopped = true; // หยุดเดิน

        Debug.Log("🦇 Stalker จับตัวผู้เล่นได้! เข้าสู่หน้า Jumpscare ยื้อยุด!");
        jumpscareUI.StartMinigame(this);

        // คุณพงศธรสามารถเรียกอนิเมเตอร์ "มือผี" ตรงนี้ได้เลยครับ
        // anim.SetTrigger("Jumpscare");
    }

    // รับผลลัพธ์หลังจากมินิเกมจบ
    public void OnJumpscareEnd(bool isWin)
    {
        isInMinigame = false;

        if (isWin)
        {
            Debug.Log("🎉 ผู้เล่นคลิกรัวชนะ! รอดตาย เลือดไม่ลด");
        }
        else
        {
            Debug.Log("💀 ผู้เล่นคลิกไม่ทัน หลอดหมด! โดนดาเมจเต็มๆ");
            // ดึง PlayerMovement ของผู้เล่นมาเพื่อหักเลือด
            PlayerMovement playerHealth = PlayerTransform.GetComponent<PlayerMovement>();
            if (playerHealth != null)
            {
                // ใช้ TakeRawDamage ตามสคริปต์ของ PlayerMovement
                playerHealth.TakeRawDamage(jumpscareDamage);
            }
        }

        Awareness.ForceZeroAwareness();   // [คืนโดย Claude] หลุดแล้วบอสลืมเรา ค่อยย่องตามใหม่ (แบบเดิม)
        TeleportAway();
        ChangeState(new StalkerStateLurk());
    }

    /// <summary>
    /// [แก้โดย Claude 2026-11-11] วาร์ปหนีไปรอบตัวผู้เล่น — คืนการเช็คแบบเดิม: จุดต้อง "เดินถึงได้จริง" (PathComplete)
    /// ไม่งั้นสุ่มได้จุดนอกบ้าน/อีกฝั่งกำแพงที่ไม่มีทางเชื่อม แล้วบอสค้างอยู่ตรงนั้น
    /// </summary>
    private void TeleportAway()
    {
        if (PlayerTransform == null) return;

        bool warped = false;
        for (int i = 0; i < 15 && !warped; i++)
        {
            Vector2 randomDir = Random.insideUnitCircle.normalized * postEscapeTeleportRadius;
            Vector3 randomPos = PlayerTransform.position + new Vector3(randomDir.x, 0, randomDir.y);

            if (NavMesh.SamplePosition(randomPos, out NavMeshHit hit, 5f, NavMesh.AllAreas))
            {
                NavMeshPath path = new NavMeshPath();
                Agent.CalculatePath(hit.position, path);
                if (path.status == NavMeshPathStatus.PathComplete)
                {
                    Agent.Warp(hit.position);
                    warped = true;
                }
            }
        }

        // หาจุดดีๆ ไม่ได้ → ถอยไปหลังผู้เล่นใกล้ๆ แทนการโยนออกนอกโลก
        if (!warped)
        {
            Vector3 backupPos = PlayerTransform.position - (PlayerTransform.forward * 5f);
            if (NavMesh.SamplePosition(backupPos, out NavMeshHit backupHit, 10f, NavMesh.AllAreas))
                Agent.Warp(backupHit.position);
        }

        Agent.isStopped = false;
    }

    public void ChangeState(IStalkerState newState)
    {
        if (isInMinigame) return; // ห้ามเปลี่ยนสถานะตอนโดนจับ
        currentState?.ExitState(this);
        currentState = newState;
        currentState?.EnterState(this);
    }

    // [Claude 2026-11-12] เช็คกำแพงคั่น — นับทั้ง Obstacle Mask + เลเยอร์ Default (กำแพงในแมพ 22 ชิ้นอยู่ Default → เดิมมองทะลุ)
    // ข้ามตัวเอง/ตัวผู้เล่น/Trigger
    public bool WallBetween(Vector3 from, Vector3 to)
    {
        int mask = obstacleMask.value | (1 << 0);
        Vector3 dir = to - from; float dist = dir.magnitude;
        if (dist < 0.01f) return false;
        foreach (RaycastHit h in Physics.RaycastAll(from, dir / dist, dist, mask, QueryTriggerInteraction.Ignore))
        {
            Transform r = h.collider.transform.root;
            if (r == transform.root || (PlayerTransform != null && r == PlayerTransform.root)) continue;
            if (h.collider.GetComponentInParent<UnityEngine.AI.NavMeshAgent>() != null) continue;   // มอนตัวอื่นไม่นับเป็นกำแพง
            return true;
        }
        return false;
    }

    public void UpdateDetection()
    {
        if (PlayerTransform == null) return;
        if (HidingSpot.IsPlayerHidden)
        {
            Awareness.DecayAwareness();
            return;
        }

        float distToPlayer = Vector3.Distance(transform.position, PlayerTransform.position);

        // [Claude 2026-11-12 เพลย์เทส] วงในรอบตัว — เข้าใกล้กว่านี้ = รู้ตัวทันที แม้อยู่ข้างหลัง (เดิมเดินผ่านหลังติดตัวแล้วบอสไม่รู้ ดูโง่)
        // ยกเว้นมีกำแพงคั่น (อยู่คนละห้องแต่ใกล้ผนัง)
        if (distToPlayer <= instantNoticeRadius)
        {
            Vector3 o = transform.position + Vector3.up * 1f;
            Vector3 t = PlayerTransform.position + Vector3.up * 1f;
            if (!WallBetween(o, t))
            {
                LastKnownPlayerPos = PlayerTransform.position;
                Awareness.ForceMaxAwareness();
                return;
            }
        }

        if (distToPlayer <= sightRadius)
        {
            Vector3 dirToPlayer = (PlayerTransform.position - transform.position);
            dirToPlayer.y = 0;
            Vector3 forward = transform.forward;
            forward.y = 0;

            if (Vector3.Angle(forward, dirToPlayer) <= sightAngle / 2f)
            {
                Vector3 origin = transform.position + Vector3.up * 1f;
                Vector3 target = PlayerTransform.position + Vector3.up * 1f;
                if (!WallBetween(origin, target))   // [Claude 2026-11-12] นับกำแพงเลเยอร์ Default ด้วย
                {
                    LastKnownPlayerPos = PlayerTransform.position;
                    Awareness.ForceMaxAwareness();
                    return;
                }
            }
        }

        PlayerMovement pm = PlayerTransform.GetComponent<PlayerMovement>();
        // [Claude 2026-11-12] วิ่ง = ได้ยินเต็มรัศมี · เดิน = 40% ของรัศมี · ย่อง = ไม่ได้ยิน
        if (pm != null && !pm.isSneaking && pm.GetComponent<Rigidbody>().linearVelocity.sqrMagnitude > 1f)
        {
            float hearRadius = pm.IsRunning ? soundSenseRadius : soundSenseRadius * 0.4f;
            // [Claude 2026-11-12] กำแพงคั่น = ได้ยินแค่ครึ่งระยะ (เสียงลอดได้บ้าง แต่ไม่ใช่รู้ทะลุทั้งบ้าน)
            if (distToPlayer <= hearRadius && WallBetween(transform.position + Vector3.up, PlayerTransform.position + Vector3.up)) hearRadius *= 0.5f;
            if (distToPlayer <= hearRadius)
            {
                LastKnownPlayerPos = PlayerTransform.position;   // ได้ยินเสียงเท้า = รู้ทิศ (ต้องอยู่ในระยะได้ยินจริง)
                Awareness.FillAwareness();
                return;
            }
        }

        Awareness.DecayAwareness();
    }

    public void TakeDamage(int damageAmount, float knockback, bool isHeavyAttack = false)
    {
        TakeDamage(damageAmount, isHeavyAttack);
    }

    public void Die() { }

    public void TakeDamage(int attackDamage, bool isHeavyAttack = false)
    {
        if (isInvincible)
        {
            if (IsEnraged)
            {
                Debug.Log("<color=red>🦇 Stalker คลั่งอยู่ — ยิงไม่สตันแล้ว</color>");   // [2026-12-18] โหมดคลั่ง
            }
            else if (hasSuperArmor)
            {
                Debug.Log("<color=magenta>🦇 Stalker มี Super Armor อยู่!</color>");
            }
            else
            {
                Debug.Log("<color=purple>🦇 Stalker อมตะ! โดน Stun</color>");
                // [คืนโดย Claude 2026-11-11] ยิง/ตีบอสแล้วบอสชะงัก (StalkerStateStun มีอยู่แล้ว) — ช่วงยื้อยุด ChangeState ถูกกันไว้อยู่แล้ว
                ChangeState(new StalkerStateStun(stunDuration));

                if (superArmorCoroutine != null) StopCoroutine(superArmorCoroutine);
                superArmorCoroutine = StartCoroutine(SuperArmorRoutine(5f));

                // [2026-12-18] นับครั้งที่สตัน — ครบแล้วคลั่ง (ครั้งสุดท้ายยังชะงักอยู่ แล้วค่อยๆ โตระหว่างนั้น)
                if (enableEnrage && ++stunCount >= stunsToEnrage) Enrage();
            }
        }
    }

    private System.Collections.IEnumerator SuperArmorRoutine(float duration)
    {
        hasSuperArmor = true;
        ShowDebugText("SUPER ARMOR", Color.magenta);
        yield return new WaitForSeconds(duration);
        hasSuperArmor = false;
        ShowDebugText("", Color.white);
    }

    public void ShowDebugText(string key, Color color)
    {
        if (debugStateText != null)
        {
            // [คืนโดย Claude] key เป็นรหัสข้อความ → แปลผ่านระบบภาษา (ไม่มีในตาราง = โชว์รหัสตรงๆ เหมือนเดิม)
            if (string.IsNullOrEmpty(key)) debugStateText.text = "";
            else
            {
                ILocalizationService loc = ServiceLocator.GetOptional<ILocalizationService>();
                debugStateText.text = loc != null ? loc.GetText(key) : key;
            }
            debugStateText.color = color;
        }
    }

    private void OnDrawGizmos()
    {
        Vector3 forward = transform.forward * sightRadius;
        Quaternion leftRayRotation = Quaternion.AngleAxis(-sightAngle / 2f, Vector3.up);
        Quaternion rightRayRotation = Quaternion.AngleAxis(sightAngle / 2f, Vector3.up);
        Vector3 leftRayDirection = leftRayRotation * forward;
        Vector3 rightRayDirection = rightRayRotation * forward;
        Gizmos.color = Color.red;
        Gizmos.DrawRay(transform.position, leftRayDirection);
        Gizmos.DrawRay(transform.position, rightRayDirection);

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, soundSenseRadius);

        Gizmos.color = new Color(0.8f, 0f, 1f, 0.3f);
        Gizmos.DrawWireSphere(transform.position, minionShoutHearRadius);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, killDistance); // วาดรัศมีการโดนจับ
    }
}