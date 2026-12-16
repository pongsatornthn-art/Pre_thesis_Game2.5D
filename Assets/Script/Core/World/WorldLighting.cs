using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// บรรยากาศแสง "ต่อโลก" — โลกปกติ: ไฟทุกดวงติดสว่างปกติ · โลก PTSD: ไฟที่ยังติดกลายเป็นสีแดง ที่เหลือดับ + กระพริบ
/// วางในซีน 1 ตัว (ที่ Map/Map_Test/Lights) · ตั้งค่าทั้งหมดใน Inspector ไม่ต้องแก้โค้ด
///
/// ฟัง WorldVisualsSwappedEvent (ตอนฉากสลับจริง กลางจอมืด) → ค่อยๆ เปลี่ยน:
///   แสงรอบตัว (ambient) · แสงหลัก (แดด/จันทร์) · ไฟทุกดวงใต้ Lamps Root (ความแรง + สี + ติด/ดับ ตาม WorldLamp)
/// โลก PTSD มีกระพริบ 4 แบบ: ดวงที่ตั้ง Flicker (ตลอด) · สุ่มดวงแดงกระพริบเป็นพักๆ · ทุกดวงกระพริบพร้อมกันตอนเพิ่งเข้า (ช็อก)
///   · ไฟใกล้ "ตัวรบกวน" (LampDisturber — แปะที่สตอล์กเกอร์) กระพริบรัว ยิ่งใกล้ยิ่งถี่
/// คุยกับโลกผ่าน IWorldModeService เท่านั้น (ไม่เรียก PTSDManager ตรง)
/// </summary>
public class WorldLighting : MonoBehaviour
{
    [Serializable]
    public class Mood
    {
        [Tooltip("แสงรอบตัว (สีล้วน) — ยิ่งสว่าง ยิ่งเห็นทั่วทั้งฉาก")]
        public Color ambient = new Color(0.2f, 0.21f, 0.28f);

        [Tooltip("สีแสงหลัก (Directional Light)")]
        public Color mainLightColor = new Color(0.55f, 0.65f, 0.9f);
        [Min(0f)] public float mainLightIntensity = 0.35f;

        [Tooltip("คูณความสว่างไฟในห้องทุกดวง (1 = ตามที่ตั้งใน Light)")]
        [Min(0f)] public float lampMultiplier = 1f;

        [Tooltip("สีที่ย้อมไฟทุกดวงที่ยังติด")]
        public Color lampTint = Color.white;
        [Tooltip("ย้อมสีแค่ไหน (0 = สีเดิมของไฟ · 1 = สี Lamp Tint เต็มๆ)")]
        [Range(0f, 1f)] public float lampTintAmount = 0f;
    }

    [Header("บรรยากาศแต่ละโลก")]
    public Mood real = new Mood
    {
        ambient = new Color(0.55f, 0.53f, 0.5f),
        mainLightColor = new Color(1f, 0.95f, 0.85f),
        mainLightIntensity = 0.6f,
        lampMultiplier = 1.4f
    };
    public Mood ptsd = new Mood
    {
        ambient = new Color(0.16f, 0.12f, 0.14f),
        mainLightColor = new Color(0.55f, 0.65f, 0.9f),
        mainLightIntensity = 0.25f,
        lampMultiplier = 1.2f,
        lampTint = new Color(1f, 0.1f, 0.06f),
        lampTintAmount = 1f
    };

    [Header("ของในซีน")]
    [Tooltip("แสงหลัก (Directional Light)")]
    [SerializeField] private Light mainLight;
    [Tooltip("ตัวแม่ของไฟในแมพ — ไฟทุกดวงข้างใต้ถูกคุม (แปะ WorldLamp ที่ดวงไหน = เลือกได้ว่าโลก PTSD เป็นยังไง)")]
    [SerializeField] private Transform lampsRoot;

    [Header("การเปลี่ยน")]
    [Tooltip("วินาทีที่ใช้ค่อยๆ เปลี่ยน (0 = เปลี่ยนทันที)")]
    [SerializeField, Min(0f)] private float fadeSeconds = 0.6f;

    public enum BossLightStyle { SteadyRedWhenBossNear, FlickerWhenBossNear }

    [Header("ไฟตอนบอสใกล้ (2026-11-30 ตามคอมเมนต์อาจารย์)")]
    [Tooltip("SteadyRedWhenBossNear = โลก PTSD ไฟขาวนวลปกติ · บอสเข้ามาในระยะ → ไฟช็อตแวบหนึ่ง แล้วแดงค้าง · บอสไป → ค่อยๆ กลับเป็นขาว\n" +
             "FlickerWhenBossNear = แบบเดิม (ไฟแดงทั้งโลก PTSD + กระพริบตอนบอสใกล้)")]
    [SerializeField] private BossLightStyle bossLightStyle = BossLightStyle.SteadyRedWhenBossNear;
    [Tooltip("สีไฟปกติในโลก PTSD (ขาวนวล)")]
    [SerializeField] private Color ptsdCalmLampColor = new Color(1f, 0.93f, 0.82f);
    [Tooltip("ย้อมสีขาวนวลแค่ไหน (0 = สีเดิมของหลอด · 1 = ขาวนวลเต็มๆ)")]
    [SerializeField, Range(0f, 1f)] private float ptsdCalmTintAmount = 0.8f;
    [Tooltip("สีไฟตอนบอสใกล้")]
    [SerializeField] private Color bossRedColor = new Color(1f, 0.08f, 0.05f);
    [Tooltip("ความสว่างตอนแดง เทียบกับปกติ")]
    [SerializeField, Min(0f)] private float bossRedIntensityMul = 1.1f;
    [Tooltip("ไฟช็อต (ติดดับรัวๆ) ตอนเพิ่งเปลี่ยนเป็นแดง กี่วินาที (0 = ไม่ช็อต)")]
    [SerializeField, Min(0f)] private float shortCircuitSeconds = 0.35f;
    [Tooltip("บอสออกไปแล้ว แดงค้างต่ออีกกี่วินาทีก่อนค่อยๆ กลับเป็นขาว")]
    [SerializeField, Min(0f)] private float redHoldSeconds = 2f;
    [Tooltip("วินาทีที่ใช้ค่อยๆ กลับเป็นขาว")]
    [SerializeField, Min(0.05f)] private float redFadeOutSeconds = 1.2f;

    [Header("กระพริบ (โลก PTSD เท่านั้น) — [Claude 2026-11-12] กระพริบ = สัญญาณบอส")]
    [Tooltip("เพลย์เทส: กระพริบหลายแบบพร้อมกัน ผู้เล่นดูไม่ออกว่าอันไหนคือบอสมา → ปิดไว้ ให้กระพริบเฉพาะตอนบอสใกล้")]
    [SerializeField] private bool randomFlickerEnabled = false;
    [Tooltip("ดวงที่ตั้ง PTSD State = Flicker ให้กระพริบตลอดไหม (ปิด = ทำตัวเหมือนดวงแดงปกติ)")]
    [SerializeField] private bool steadyFlickerLampsEnabled = false;
    [Tooltip("บอสใกล้: ไฟติดนานกี่วินาที (ไกล → ใกล้)")]
    [SerializeField] private Vector2 bossOnSeconds = new Vector2(0.9f, 0.35f);
    [Tooltip("บอสใกล้: ไฟดับนานกี่วินาที (ไกล → ใกล้) — ดับนานๆ ให้เห็นชัด")]
    [SerializeField] private Vector2 bossOffSeconds = new Vector2(0.3f, 0.7f);
    [Tooltip("[2026-11-21] ไฟที่มีกำแพงขวางระหว่างบอสกับไฟ = ไม่กระพริบ (กันโซนบน+โซนล่างกระพริบพร้อมกันทั้งที่บอสอยู่ฝั่งเดียว)\n" +
             "ใส่เลเยอร์กำแพง (Wall) · Nothing = ปิดการเช็ค วัดแค่ระยะแบบเดิม")]
    [SerializeField] private LayerMask flickerBlockedBy = 1 << 6;   // 6 = เลเยอร์ Wall
    [Tooltip("ความสูงที่ใช้ลากเส้นเช็คกำแพง (ระดับอกบอส — ต่ำกว่าเพดาน ไม่งั้นเส้นลอยข้ามหัวกำแพง)")]
    [SerializeField] private float flickerCheckHeight = 1.5f;

    [Tooltip("สุ่มดวงแดงมากระพริบทุกกี่วินาที (ต่ำสุด–สูงสุด)")]
    [SerializeField] private Vector2 randomFlickerEvery = new Vector2(2f, 6f);
    [Tooltip("ดวงที่โดนสุ่มกระพริบนานกี่วินาที (ต่ำสุด–สูงสุด)")]
    [SerializeField] private Vector2 randomFlickerLength = new Vector2(0.2f, 1f);
    [Tooltip("เพิ่งเข้าโลก PTSD → ไฟทุกดวงกระพริบพร้อมกันกี่วินาที (0 = ไม่ทำ)")]
    [SerializeField, Min(0f)] private float shockSeconds = 1.2f;
    [Tooltip("ตอนกระพริบ 'ดับ' เหลือความสว่างเท่าไหร่ (0 = ดับสนิท)")]
    [SerializeField, Range(0f, 1f)] private float flickerDimLevel = 0.05f;

    [Header("เงา (กันเงาเบลอ/ลอย)")]
    [Tooltip("ให้แค่ไฟที่ใกล้ตัวนี้ที่สุดสร้างเงา (ปกติ = ผู้เล่น) — ไฟสร้างเงาพร้อมกันเยอะ แผนที่เงาต้องแบ่งกัน เงาจะเบลอ+ลอยห่างเท้า · เว้นว่าง = ทุกดวงสร้างเงาตามที่ตั้ง")]
    [SerializeField] private Transform shadowFocus;
    [Tooltip("จำนวนไฟใกล้สุดที่สร้างเงาได้พร้อมกัน")]
    [SerializeField, Min(1)] private int maxShadowLamps = 3;
    [Tooltip("[2026-12-14] หาผู้เล่น (Tag Player) มาเป็น Shadow Focus เองตอนเริ่ม — ใช้ในซีนพื้นที่ (ใต้ดิน) ที่ลากผู้เล่นใส่ช่องไม่ได้เพราะอยู่คนละซีน")]
    [SerializeField] private bool findPlayerAsShadowFocus = false;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly Color GlowOffColor = new Color(0.08f, 0.08f, 0.08f, 1f);

    private class Lamp
    {
        public Light light;
        public WorldLamp tag;
        public float baseIntensity;
        public Color baseColor;
        public Color glowBaseColor;
        public LightShadows baseShadows;

        public float level, fromLevel;          // ความสว่างตามโลก (ยังไม่รวมกระพริบ)
        public Color color, fromColor;
        public float glowLit, fromGlowLit;       // 0 = โคมดับ · 1 = โคมติด

        public bool flickOn = true;
        public float sightCheckedAt = -99f;   // [2026-11-21] เช็คกำแพงขวางบอสล่าสุดเมื่อไหร่
        public bool sightClear;
        public float flickTimer;
        public float burstUntil;

        public float redAmt;          // [2026-11-30] 0 = ขาวนวล · 1 = แดงเต็ม (บอสใกล้)
        public float redHoldUntil;
        public float shortUntil;      // ช็อตอยู่ถึงเมื่อไหร่

        public WorldLamp.PtsdState State => tag != null ? tag.inPtsd : WorldLamp.PtsdState.Red;
    }

    private readonly List<Lamp> lamps = new List<Lamp>();
    private MaterialPropertyBlock block;
    private WorldMode current = WorldMode.Real;
    private Coroutine running;
    private float nextRandomFlickerAt;
    private float shockUntil;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        if (lampsRoot == null) lampsRoot = transform;
        foreach (Light l in lampsRoot.GetComponentsInChildren<Light>(true))
        {
            if (l == mainLight) continue;
            var lamp = new Lamp { light = l, tag = l.GetComponent<WorldLamp>(), baseIntensity = l.intensity, baseColor = l.color, baseShadows = l.shadows };
            Renderer glow = lamp.tag != null ? lamp.tag.glowVisual : null;
            lamp.glowBaseColor = glow != null && glow.sharedMaterial != null && glow.sharedMaterial.HasProperty(BaseColorId)
                ? glow.sharedMaterial.GetColor(BaseColorId) : Color.white;
            lamps.Add(lamp);
            LampOverrides.RegisterManaged(l);   // [ข้อ 11] ให้ไฟโซน (ZoneLighting) ย้อมสีผ่านตัวนี้ ไม่ตีกัน
        }
    }

    private void OnDestroy()
    {
        foreach (Lamp lamp in lamps) LampOverrides.UnregisterManaged(lamp.light);
    }

    private void OnEnable()
    {
        GameEventBus.Subscribe<WorldVisualsSwappedEvent>(OnSwapped);
        GameEventBus.Subscribe<AreaChangedEvent>(OnAreaChanged);
    }

    private void OnDisable()
    {
        GameEventBus.Unsubscribe<WorldVisualsSwappedEvent>(OnSwapped);
        GameEventBus.Unsubscribe<AreaChangedEvent>(OnAreaChanged);
    }

    private void Start()
    {
        if (findPlayerAsShadowFocus && shadowFocus == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");   // อยู่คนละซีนกับผู้เล่น ลากใส่ช่องไม่ได้
            if (p != null) shadowFocus = p.transform;
        }
        IWorldModeService world = ServiceLocator.GetOptional<IWorldModeService>();
        Apply(world != null ? world.VisibleWorld : WorldMode.Real, instant: true);
    }

    // ───── [2026-12-14] หลายพื้นที่ (ใต้ดิน ฯลฯ โหลดซ้อนซีนหลัก) ─────
    // แสงรอบตัว (ambient) เป็นค่าเดียวทั้งเกม → ให้เฉพาะ WorldLighting ของ "พื้นที่ที่ผู้เล่นอยู่" เป็นคนตั้ง
    // ไฟในห้อง (ใต้ Lamps Root) ของทุกพื้นที่ยังทำงานตามโลก PTSD เหมือนเดิม
    // (แดด/จันทร์ของซีนหลักตอนอยู่พื้นที่อื่น = AreaService ปิดให้)
    private bool OwnsAmbient => AreaService.IsCurrentAreaScene(gameObject.scene);

    private void OnAreaChanged(AreaChangedEvent e)
    {
        if (!OwnsAmbient) return;
        BeginFade();
        Set(current, 1f);   // ตั้งแสงรอบตัวของพื้นที่นี้ทันที (เกิดกลางจอมืด)
    }

    private void OnSwapped(WorldVisualsSwappedEvent e) => Apply(e.Visible, instant: false);

    /// <summary>เปลี่ยนบรรยากาศเป็นของโลกนี้</summary>
    public void Apply(WorldMode mode, bool instant)
    {
        bool enteringPtsd = mode != WorldMode.Real && current == WorldMode.Real;
        current = mode;
        if (enteringPtsd && !instant && shockSeconds > 0f) shockUntil = Time.time + fadeSeconds + shockSeconds;
        nextRandomFlickerAt = Time.time + fadeSeconds + shockSeconds + RandomIn(randomFlickerEvery);

        if (running != null) StopCoroutine(running);
        BeginFade();
        if (instant || fadeSeconds <= 0f || !isActiveAndEnabled) Set(mode, 1f);
        else running = StartCoroutine(Fade(mode));
    }

    private IEnumerator Fade(WorldMode mode)
    {
        for (float t = 0f; t < fadeSeconds; t += Time.unscaledDeltaTime)
        {
            Set(mode, t / fadeSeconds);
            yield return null;
        }
        Set(mode, 1f);
        running = null;
    }

    // จำค่าตอนเริ่มเปลี่ยน
    private Color fromAmbient, fromMainColor;
    private float fromMainIntensity;

    private void BeginFade()
    {
        fromAmbient = RenderSettings.ambientLight;
        if (mainLight != null) { fromMainIntensity = mainLight.intensity; fromMainColor = mainLight.color; }
        foreach (Lamp lamp in lamps) { lamp.fromLevel = lamp.level; lamp.fromColor = lamp.color; lamp.fromGlowLit = lamp.glowLit; }
    }

    private void Set(WorldMode mode, float k)
    {
        Mood m = mode == WorldMode.Real ? real : ptsd;

        if (OwnsAmbient)
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Color.Lerp(fromAmbient, m.ambient, k);
        }

        if (mainLight != null)
        {
            mainLight.intensity = Mathf.Lerp(fromMainIntensity, m.mainLightIntensity, k);
            mainLight.color = Color.Lerp(fromMainColor, m.mainLightColor, k);
        }

        bool calmPtsd = mode != WorldMode.Real && bossLightStyle == BossLightStyle.SteadyRedWhenBossNear;
        foreach (Lamp lamp in lamps)
        {
            bool on = mode == WorldMode.Real || lamp.State != WorldLamp.PtsdState.Off;
            Color targetColor = calmPtsd
                ? Color.Lerp(lamp.baseColor, ptsdCalmLampColor, ptsdCalmTintAmount)   // [2026-11-30] PTSD ปกติ = ขาวนวล (แดงเฉพาะตอนบอสใกล้)
                : Color.Lerp(lamp.baseColor, m.lampTint, m.lampTintAmount);
            lamp.level = Mathf.Lerp(lamp.fromLevel, on ? lamp.baseIntensity * m.lampMultiplier : 0f, k);
            lamp.color = Color.Lerp(lamp.fromColor, targetColor, k);
            lamp.glowLit = Mathf.Lerp(lamp.fromGlowLit, on ? 1f : 0f, k);
        }
        Render();
    }

    private void Update()
    {
        if (lamps.Count == 0) return;
        if (current != WorldMode.Real && randomFlickerEnabled) PickRandomFlicker();
        TickFlicker(Time.deltaTime);
        Render();
        UpdateShadowBudget();
    }

    private float nextShadowPick;
    private readonly List<Lamp> shadowCandidates = new List<Lamp>();

    // เปิดเงาเฉพาะไฟที่ใกล้ Shadow Focus ที่สุด (เช็คทุก 0.25 วิ)
    private void UpdateShadowBudget()
    {
        if (shadowFocus == null || Time.time < nextShadowPick) return;
        nextShadowPick = Time.time + 0.25f;
        Vector3 p = shadowFocus.position;
        shadowCandidates.Clear();
        foreach (Lamp lamp in lamps)
            if (lamp.light != null && lamp.baseShadows != LightShadows.None) shadowCandidates.Add(lamp);
        shadowCandidates.Sort((a, b) => (a.light.transform.position - p).sqrMagnitude.CompareTo((b.light.transform.position - p).sqrMagnitude));
        for (int i = 0; i < shadowCandidates.Count; i++)
            shadowCandidates[i].light.shadows = i < maxShadowLamps ? shadowCandidates[i].baseShadows : LightShadows.None;
    }

    private void PickRandomFlicker()
    {
        if (Time.time < nextRandomFlickerAt) return;
        nextRandomFlickerAt = Time.time + RandomIn(randomFlickerEvery);

        // สุ่มเฉพาะดวงแดงที่ติดอยู่ และไม่ได้กำลังกระพริบ
        int count = 0;
        Lamp pick = null;
        foreach (Lamp lamp in lamps)
        {
            if (lamp.State != WorldLamp.PtsdState.Red || lamp.level <= 0.001f || Time.time < lamp.burstUntil) continue;
            count++;
            if (UnityEngine.Random.Range(0, count) == 0) pick = lamp;
        }
        if (pick != null) pick.burstUntil = Time.time + RandomIn(randomFlickerLength);
    }

    private void TickFlicker(float dt)
    {
        if (bossLightStyle == BossLightStyle.SteadyRedWhenBossNear) { TickSteadyRed(dt); return; }

        bool inPtsd = current != WorldMode.Real;
        bool shock = inPtsd && Time.time < shockUntil;
        foreach (Lamp lamp in lamps)
        {
            bool steady = steadyFlickerLampsEnabled && lamp.State == WorldLamp.PtsdState.Flicker;
            bool burst = shock || Time.time < lamp.burstUntil;
            float near = inPtsd ? DisturbanceAt(lamp) : 0f;   // 0 = ไม่มีตัวรบกวนใกล้ · 1 = อยู่ใต้ไฟพอดี
            if (!inPtsd || (!steady && !burst && near <= 0f)) { lamp.flickOn = true; lamp.flickTimer = 0f; continue; }

            lamp.flickTimer -= dt;
            if (lamp.flickTimer > 0f) continue;
            lamp.flickOn = !lamp.flickOn;
            // ตัวรบกวน (บอส) ใกล้ = รัว ยิ่งใกล้ยิ่งดับนาน · กระพริบรัว (สุ่ม/ช็อก) = สั้นๆ ถี่ๆ · ดวง Flicker ตลอด = ติดนานกว่า ดูเป็นหลอดเสีย
            // บอสใกล้ = จังหวะช้า ดับนาน (เดิมรัวเร็ว ผู้เล่นไม่ทันสังเกต) · ยิ่งใกล้ยิ่งดับนาน ติดสั้น
            if (near > 0f)
            {
                float on = Mathf.Lerp(bossOnSeconds.x, bossOnSeconds.y, near);
                float off = Mathf.Lerp(bossOffSeconds.x, bossOffSeconds.y, near);
                lamp.flickTimer = (lamp.flickOn ? on : off) * UnityEngine.Random.Range(0.85f, 1.15f);
            }
            else if (burst) lamp.flickTimer = lamp.flickOn ? UnityEngine.Random.Range(0.03f, 0.12f) : UnityEngine.Random.Range(0.03f, 0.1f);
            else lamp.flickTimer = lamp.flickOn ? UnityEngine.Random.Range(0.1f, 1.2f) : UnityEngine.Random.Range(0.04f, 0.25f);
        }
    }

    /// <summary>[2026-11-30] บอสใกล้ → ไฟช็อตแวบหนึ่งแล้วแดงค้าง · บอสไป → ค้างแดงอีกนิดแล้วค่อยๆ กลับเป็นขาว · ไม่กระพริบถี่</summary>
    private void TickSteadyRed(float dt)
    {
        bool inPtsd = current != WorldMode.Real;
        foreach (Lamp lamp in lamps)
        {
            float near = inPtsd ? DisturbanceAt(lamp) : 0f;
            if (near > 0f)
            {
                if (lamp.redAmt < 0.05f && Time.time >= lamp.redHoldUntil && shortCircuitSeconds > 0f)
                    lamp.shortUntil = Time.time + shortCircuitSeconds;   // เพิ่งเปลี่ยนเป็นแดง → ช็อต
                lamp.redHoldUntil = Time.time + redHoldSeconds;
            }

            bool wantRed = inPtsd && Time.time < lamp.redHoldUntil;
            float speed = wantRed ? 1f / Mathf.Max(0.05f, shortCircuitSeconds) : 1f / redFadeOutSeconds;
            lamp.redAmt = Mathf.MoveTowards(lamp.redAmt, wantRed ? 1f : 0f, dt * speed);
            if (!inPtsd) { lamp.redAmt = 0f; lamp.redHoldUntil = 0f; }

            // ช็อต = ติดดับรัวๆ สั้นๆ ครั้งเดียว · นอกนั้นติดนิ่ง
            if (Time.time < lamp.shortUntil)
            {
                lamp.flickTimer -= dt;
                if (lamp.flickTimer <= 0f)
                {
                    lamp.flickOn = !lamp.flickOn;
                    lamp.flickTimer = lamp.flickOn ? UnityEngine.Random.Range(0.03f, 0.08f) : UnityEngine.Random.Range(0.02f, 0.06f);
                }
            }
            else { lamp.flickOn = true; lamp.flickTimer = 0f; }
        }
    }

    // ตัวรบกวนไฟ (LampDisturber) ที่ใกล้ไฟดวงนี้สุด → 0..1 (วัดแนวราบ ไม่สนความสูง)
    // [2026-11-21] + ต้องไม่มีกำแพงขวาง (เช็คทุก 0.2 วิ ต่อดวง เก็บผลไว้ ไม่ยิงเส้นทุกเฟรม)
    private float DisturbanceAt(Lamp lamp)
    {
        if (lamp.light == null || LampDisturber.Active.Count == 0) return 0f;
        Vector3 p = lamp.light.transform.position;
        float best = 0f;
        foreach (LampDisturber d in LampDisturber.Active)
        {
            float r = d.Radius;
            if (r <= 0f) continue;
            Vector3 q = d.transform.position;
            float dist = Mathf.Sqrt((p.x - q.x) * (p.x - q.x) + (p.z - q.z) * (p.z - q.z));
            if (dist >= r) continue;
            if (!SeesLamp(lamp, q, dist)) continue;
            best = Mathf.Max(best, 1f - dist / r);
        }
        return best;
    }

    // บอส "มองเห็น" ไฟดวงนี้ไหม = ลากเส้นแนวราบที่ความสูงอก ไม่ชนกำแพง
    // หยุดเส้นก่อนถึงไฟ 0.6 ม. — ไฟติดผนังฝังอยู่ในกำแพงตัวเอง ถ้าลากถึงตัวไฟจะชนกำแพงของมันเองทุกครั้ง
    private bool SeesLamp(Lamp lamp, Vector3 boss, float flatDist)
    {
        if (flickerBlockedBy.value == 0) return true;
        if (Time.time < lamp.sightCheckedAt + 0.2f) return lamp.sightClear;
        lamp.sightCheckedAt = Time.time;

        Vector3 p = lamp.light.transform.position;
        Vector3 from = new Vector3(boss.x, boss.y + flickerCheckHeight, boss.z);
        Vector3 to = new Vector3(p.x, from.y, p.z);
        float len = flatDist - 0.6f;
        lamp.sightClear = len <= 0f ||
            !Physics.Raycast(from, (to - from).normalized, len, flickerBlockedBy, QueryTriggerInteraction.Ignore);
        return lamp.sightClear;
    }

    private void Render()
    {
        foreach (Lamp lamp in lamps)
        {
            if (lamp.light == null) continue;
            float flick = lamp.flickOn ? 1f : flickerDimLevel;

            // [ข้อ 11] ไฟโซน (ZoneLighting) ฝากสี/ความแรงไว้ → ผสมทับบรรยากาศโลก (กระพริบยังทำงานตามเดิม)
            Color color = lamp.color;
            float level = lamp.level;
            float glowLit = lamp.glowLit;
            if (lamp.redAmt > 0f && level > 0.001f)   // [2026-11-30] บอสใกล้ = แดงค้าง
            {
                color = Color.Lerp(color, bossRedColor, lamp.redAmt);
                level *= Mathf.Lerp(1f, bossRedIntensityMul, lamp.redAmt);
            }
            if (LampOverrides.TryGet(lamp.light, out LampOverrides.Entry o))
            {
                color = Color.Lerp(lamp.color, o.color, o.amount);
                level = Mathf.Lerp(lamp.level, lamp.baseIntensity * o.intensityMul, o.amount);
                glowLit = Mathf.Lerp(lamp.glowLit, 1f, o.amount);
            }

            float value = level * flick;
            lamp.light.intensity = value;
            lamp.light.color = color;
            lamp.light.enabled = value > 0.001f;

            Renderer glow = lamp.tag != null ? lamp.tag.glowVisual : null;
            if (glow == null) continue;
            // สีโคม = สีไฟ (ย้อมแดงตามไฟ) · ดับ/กระพริบดับ = เทาเข้ม
            Color lit = lamp.glowBaseColor * new Color(color.r / Mathf.Max(lamp.baseColor.r, 0.01f),
                                                       color.g / Mathf.Max(lamp.baseColor.g, 0.01f),
                                                       color.b / Mathf.Max(lamp.baseColor.b, 0.01f), 1f);
            Color c = Color.Lerp(GlowOffColor, lit, glowLit * flick);
            glow.GetPropertyBlock(block);
            block.SetColor(BaseColorId, c);
            glow.SetPropertyBlock(block);
        }
    }

    private static float RandomIn(Vector2 range) => UnityEngine.Random.Range(Mathf.Min(range.x, range.y), Mathf.Max(range.x, range.y));

#if UNITY_EDITOR
    [ContextMenu("ดูตัวอย่าง: โลกปกติ")]
    private void PreviewReal() => PreviewInEditor(WorldMode.Real);

    [ContextMenu("ดูตัวอย่าง: โลก PTSD")]
    private void PreviewPtsd() => PreviewInEditor(WorldMode.PtsdNarrative);

    // ใน Editor: ปรับแค่แสงรอบตัว + แสงหลัก ให้ดูบรรยากาศ (ไม่แตะความแรง/สีไฟแต่ละดวง จะได้ไม่เพี้ยนค่าตั้งต้น)
    private void PreviewInEditor(WorldMode mode)
    {
        Mood m = mode == WorldMode.Real ? real : ptsd;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = m.ambient;
        if (mainLight != null) { mainLight.intensity = m.mainLightIntensity; mainLight.color = m.mainLightColor; }
        UnityEditor.SceneView.RepaintAll();
    }
#endif
}
