using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// [2026-12-09] ห้องเอกสาร (Archive Room Puzzle) — แบบ "ดึง 3 เล่มตามลำดับ" (ตั้ง Latch Order 1/2/3 ที่ PuzzleBook)
///   ตรวจรอยเลื่อนประตู (Required Clue) → อ่านกระดาษบนเครื่องพิมพ์ดีด (PuzzleNote) → ดึงสลัก 1 → 2 → 3
///   ผิดลำดับ/เล่มหลอก = สลักที่ปลดแล้วดีดกลับหมด เริ่มใหม่ · ยังไม่ตรวจรอยเลื่อน = เล่มสุดท้ายติดแน่น ดึงไม่ออก
///   บทพูดในใจ 4 จุด ขึ้นเป็นซับไตเติลล่างจอ (ข้อความแก้ได้ในหมวด "บทพูด")
///   ไม่มีเล่มไหนตั้ง Latch Order = ใช้แบบเก่า "เล่มถูกเล่มเดียว" เหมือนเดิมทุกอย่าง
///
/// [2026-11-22] ปริศนาห้องหนังสือ (ห้องสุดท้าย) — ดึงหนังสือถูกเล่ม → ประตูลับเปิด
///
/// เล่นยังไง: เดินเข้าจุด กด E → เข้ามุมกล้องปริศนา (ตัวผู้เล่นหายจากจอ)
///   A / D (หรือ ← →) = สลับมุมกล้อง 4 มุม (วนได้) · ชี้เมาส์ที่หนังสือ = เลื่อนออกมานิดนึง · คลิก = ดึง
///   ถูกเล่ม → หนังสือค้าง + ประตูลับเปิด + ออกจากปริศนาเอง · ผิดเล่ม → หนังสือเลื่อนกลับ
///   ESC = ออก
///
/// ตั้งค่า: แปะที่ GameObject ที่มี Collider (Is Trigger) ตรงจุดที่ให้กด E (เช่น หน้าโต๊ะ)
///   + SaveableEntity (ใส่ให้เอง) → เซฟจำว่าแก้แล้ว · โหลดกลับมาประตูลับยังเปิดอยู่
///   Views = กล้อง 4 ตัว (ปิดไว้ในฉาก) · Passage = ประตูลับ (SecretPassage) · Books เว้นว่าง = หาลูกของ Books Root / ทั้งฉาก
/// </summary>
[RequireComponent(typeof(SaveableEntity))]
public class BookshelfPuzzle : MonoBehaviour, ISaveable
{
    [Header("กล้อง (เรียงตามลำดับที่กด D)")]
    [Tooltip("กล้องมุมต่างๆ (GameObject ที่มี Camera) — ปิดไว้ในฉาก ระบบเปิด/ปิดให้เอง")]
    public GameObject[] views = new GameObject[4];
    [Tooltip("เข้ามาแล้วเริ่มที่มุมไหน (0 = มุมแรก)")]
    public int startView = 0;
    [Tooltip("ซ่อนตัวผู้เล่นระหว่างเล่นปริศนา")]
    public bool hidePlayer = true;
    [Tooltip("เปิดกำแพงที่ระบบซ่อนกำแพง (RoomWallFade / RoomWallSmoothHide) ปิดไว้ ระหว่างดูผ่านกล้องปริศนา แล้วคืนค่าตอนออก")]
    public bool showHiddenWalls = true;
    [Tooltip("ใส่เพิ่มเองได้: Renderer ที่ต้องเห็นเสมอในกล้องปริศนา (เว้นว่างได้)")]
    public Renderer[] extraWallsToShow;
    [Tooltip("ใส่เพิ่มเองได้: GameObject ที่ปิดไว้ แล้วให้เปิดเฉพาะตอนเล่นปริศนา (เช่นกำแพง/เพดานปลอมปิดช่องโหว่) — เว้นว่างได้")]
    public GameObject[] extraObjectsToShow;
    [Tooltip("พิมพ์รายชื่อกำแพงที่ระบบดูแลลง Console ตอนเข้าปริศนา (ไว้เช็กว่าเจอกำแพงไหนบ้าง)")]
    public bool logWalls = true;

    [Header("เดินเปลี่ยนมุม (2026-12-09) — แทนการตัดภาพแบบกล้องวงจรปิด")]
    [Tooltip("เปิด = กด A/D แล้วกล้องค่อยๆ เดินไปมุมถัดไปเหมือนคนเดิน · ปิด = ตัดภาพทันทีแบบเดิม")]
    public bool walkBetweenViews = true;
    [Tooltip("ความเร็วเดิน (เมตร/วินาที) — ระยะไกล = ใช้เวลานานขึ้น")]
    [Min(0.1f)] public float walkSpeed = 2.6f;
    [Tooltip("เวลาสั้นสุด/ยาวสุดต่อการเดิน 1 ครั้ง (วินาที)")]
    public Vector2 walkTimeRange = new Vector2(0.55f, 1.4f);
    [Tooltip("หันหัวนำหน้าตัว (0 = หันพร้อมเดิน · 1 = หันเสร็จก่อนแล้วค่อยเดิน)")]
    [Range(0f, 1f)] public float turnLead = 0.35f;
    [Tooltip("หัวกระเพื่อมขึ้นลงตามก้าว (เมตร)")]
    [Min(0f)] public float headBob = 0.035f;
    [Tooltip("ก้าวต่อเมตร")]
    [Min(0.1f)] public float stepsPerMeter = 1.6f;
    [Tooltip("ตัวเอียงซ้ายขวาตามก้าว (องศา)")]
    [Min(0f)] public float stepSway = 0.8f;
    [Tooltip("เสียงฝีเท้า (สุ่มเล่นทุกก้าว เว้นว่างได้)")]
    public AudioClip[] footstepSounds;
    [Range(0f, 1f)] public float footstepVolume = 0.5f;

    [Header("หนังสือ / ประตูลับ")]
    [Tooltip("เว้นว่าง = หา PuzzleBook ใต้ Books Root (ถ้าไม่ใส่ Root = ทั้งฉาก)")]
    public PuzzleBook[] books;
    public Transform booksRoot;
    [Tooltip("ประตูลับแบบสคริปต์ (เว้นว่างได้ ถ้าใช้คัตซีนเปิดประตูแทน)")]
    public SecretPassage passage;

    [Header("ต่อกับระบบเก่า (คัตซีนเปิดทาง)")]
    [Tooltip("คัตซีนที่เล่นหลังแก้ได้ เช่น MiniGame_Cutscene_Exit (กล้องไปที่ประตู Door_Tast_Cutscene + Cube (2))\n" +
             "ลำดับ: หนังสือค้าง → รอ Exit Delay → กลับกล้องหลัก (ผู้เล่นยังล็อก) → เล่นคัตซีนจนจบ → เดินได้")]
    public PlayableDirector solvedCutscene;
    [Tooltip("ธงเนื้อเรื่องตอนแก้ได้ (แบบเดียวกับ MiniGameManager เดิม) — เว้นว่างได้")]
    public StoryFlagId onCompleteFlag;
    [Tooltip("โหลดเซฟที่แก้แล้ว → ข้ามคัตซีนไปท่าจบทันที (ประตู/ของที่คัตซีนขยับ อยู่ท่าเปิด)")]
    public bool restoreCutsceneEndOnLoad = true;
    [Tooltip("แก้ได้แล้ว: รอกี่วินาทีก่อนออกจากมุมกล้อง / เข้าคัตซีน (ให้เห็นหนังสือค้างก่อน)")]
    public float exitDelayAfterSolve = 1.5f;
    [Tooltip("แก้ได้แล้ว: สลับไปมุมกล้องนี้ให้เห็นประตูลับเปิด (-1 = อยู่มุมเดิม)")]
    public int showPassageView = -1;

    [Header("ขยับหน้ามองรอบๆ (2026-12-09) — หน้าหันตามเมาส์นิดๆ + หายใจ")]
    [Tooltip("เปิด = กล้องหันตามตำแหน่งเมาส์บนจอเล็กน้อย เหมือนคนกวาดตามอง · ปิด = กล้องนิ่ง")]
    public bool lookAround = true;
    [Tooltip("หันได้สุดกี่องศา (X = ซ้าย-ขวา, Y = ขึ้น-ลง) ตอนเมาส์อยู่ขอบจอ")]
    public Vector2 lookAngle = new Vector2(6f, 3.5f);
    [Tooltip("ความไวในการหันตาม (มาก = หันตามเร็ว)")]
    [Min(0.1f)] public float lookSmooth = 3f;
    [Tooltip("หัวโยกเบาๆ เหมือนหายใจ (องศา · 0 = ปิด)")]
    [Min(0f)] public float breathAngle = 0.3f;
    [Min(0f)] public float breathSpeed = 0.8f;

    [Header("ห้องเอกสาร — สลัก 3 ชั้น (2026-12-09)")]
    [Tooltip("เสียง 'แกร๊ก' ตอนปลดสลักแต่ละตัว (ช่อง 0 = สลัก 1, ช่อง 1 = สลัก 2 …) · สลักสุดท้ายใช้ Solved Sound")]
    public AudioClip[] latchSounds;
    [Tooltip("เสียงสลักทั้งหมดดีดกลับ (ดึงผิดลำดับ)")]
    public AudioClip snapBackSound;
    [Tooltip("ยังไม่ได้คลิกตรวจ Required Clue = เล่มสุดท้ายติดแน่น ดึงไม่ออก (ขึ้นบทพูด 'ติดแน่น')")]
    public bool lastLatchNeedsClue = true;
    [Tooltip("ต้องคลิกตรวจ Required Clue (รอยเลื่อนประตู) ก่อน ถึงจะชี้/คลิกอ่านกระดาษได้ — ก่อนหน้านั้นกระดาษไม่เรือง คลิกไม่ได้")]
    public bool noteNeedsClue = true;
    [Tooltip("ต้องอ่านกระดาษบนเครื่องพิมพ์ดีดก่อน ถึงจะชี้/ดึงหนังสือกลไกได้ — ก่อนหน้านั้นหนังสือไม่เรือง คลิกไม่ได้")]
    public bool booksNeedNote = true;
    [Tooltip("กระดาษบนเครื่องพิมพ์ดีด (เว้นว่าง = หาในฉากเอง)")]
    public PuzzleNote note;

    [Header("บทพูดในใจ (ซับไตเติลล่างจอ) — Key ว่าง = ใช้ข้อความที่พิมพ์ไว้")]
    public PuzzleLine lineStuck = new PuzzleLine
    {
        thai = "หนังสือปกสีแดงเล่มนี้ติดแน่นผิดปกติ... เหมือนมันถูกยึดไว้กับกลไกอะไรบางอย่าง",
        english = "This red-bound book is unusually stuck... It feels like it's anchored to some kind of mechanism."
    };
    public PuzzleLine lineInspectDoor = new PuzzleLine
    {
        thai = "มีร่องรอยการเลื่อนของผนังตรงนี้... ด้านหลังมีสลักเหล็กขัดอยู่ 3 ตัว ถ้าไม่ปลดออกตามลำดับ ประตูไม่มีทางขยับแน่",
        english = "There are sliding tracks along the wall here... Three iron latches are holding it shut from behind. If I don't release them in the right order, this door won't budge."
    };
    public PuzzleLine lineWrongOrder = new PuzzleLine
    {
        thai = "เสียงสลักดีดกลับไปล็อกเหมือนเดิม... ฉันต้องอ่านบันทึกบนเครื่องพิมพ์ดีดให้ละเอียดกว่านี้",
        english = "The latches just snapped back into place... I need to read that memo on the typewriter more carefully."
    };
    public PuzzleLine lineSolved = new PuzzleLine
    {
        thai = "เสียงกลไกปลดล็อกแล้ว... ทางลับหลังผนังเปิดออกแล้วสินะ",
        english = "The mechanism finally unlocked... So the secret passage behind the wall is open now."
    };
    [Tooltip("ซับไตเติลค้างกี่วินาที (+ ตามความยาวข้อความ)")]
    [Min(0.5f)] public float lineSeconds = 3.5f;

    [Header("เงื่อนไขก่อนเปิด (นา 2026-11-24)")]
    [Tooltip("จุดที่ต้องคลิกสังเกตก่อน (รอยลากหน้าชั้น) — ยังไม่คลิก = ดึงเล่มถูกก็ไม่เปิด · เว้นว่าง = ไม่มีเงื่อนไข (แบบเดิม)")]
    public PuzzleClue requiredClue;

    [Header("ปุ่ม")]
    public KeyCode enterKey = KeyCode.E;

    [Header("ป้ายบอกปุ่ม (สร้างให้เอง)")]
    public bool showHints = true;
    public TMP_FontAsset hintFont;
    public string hintLeft = "<  A";
    public string hintRight = "D  >";
    public string hintExit = "ESC";
    [Tooltip("[2026-12-18] ป้ายปุ่มสแกน (Key ใน LocalizationData.csv · เว้นว่าง = ไม่โชว์ป้าย แต่กด Q ได้)")]
    public string hintScanKey = "PUZZLE_SCAN_HINT";
    [Tooltip("[2026-12-18] ขั้นดึงหนังสือ: ติ๊ก = กด Q แล้วหนังสือที่คลิกได้เรือง (ระวัง: ถ้าคลิกได้แค่เล่มกลไก = เฉลยคำตอบ) · ไม่ติ๊ก = เรืองกระดาษคำใบ้ซ้ำแทน")]
    public bool scanRevealsBooks = false;

    [Header("เสียง (เว้นว่างได้)")]
    public AudioClip switchViewSound;
    public AudioClip wrongSound;
    public AudioClip solvedSound;

    [Header("Events")]
    public UnityEvent onEnter;
    public UnityEvent onExit;
    public UnityEvent onWrongBook;
    public UnityEvent onSolved;

    public bool IsSolved { get; private set; }
    public bool IsActive { get; private set; }

    [System.Serializable]
    public class PuzzleLine
    {
        [Tooltip("Key ใน LocalizationData.csv (เว้นว่างได้)")] public string key;
        [TextArea(2, 4)] public string thai;
        [TextArea(2, 4)] public string english;
        public string Text => PuzzleNote.Pick(key, thai, english);
    }

    // สลักตามลำดับ
    private int latchProgress;
    private readonly List<PuzzleBook> latchedBooks = new List<PuzzleBook>();
    private PuzzleNote hoveredNote;
    private bool noteOpen;
    private float noteOpenedAt;
    private GameObject noteRoot;
    private TextMeshProUGUI noteTitle, noteBody;
    private GameObject subRoot;
    private TextMeshProUGUI subText;
    private CanvasGroup subGroup;
    private Coroutine subRoutine;

    private int LatchCount
    {
        get
        {
            int n = 0;
            if (books != null) foreach (PuzzleBook b in books) if (b != null && b.latchOrder > n) n = b.latchOrder;
            return n;
        }
    }
    private bool SequenceMode => LatchCount > 0;
    private bool NoteLocked => noteNeedsClue && requiredClue != null && !requiredClue.Inspected;
    private PuzzleNote Note
    {
        get
        {
            if (note == null && !noteSearched) { noteSearched = true; note = FindFirstObjectByType<PuzzleNote>(FindObjectsInactive.Include); }
            return note;
        }
    }
    private bool noteSearched;
    /// <summary>[2026-12-09] ยังไม่ได้อ่านกระดาษ = หนังสือทุกเล่มเหมือนไม่มีอยู่ (ไม่เรือง ดึงไม่ได้)</summary>
    private bool BooksLocked => SequenceMode && booksNeedNote && Note != null && !Note.HasRead;

    private Vector2 look;   // องศาที่หันอยู่ตอนนี้ (x = ซ้ายขวา, y = ขึ้นลง)

    private int viewIndex;
    private bool playerNear;
    private PuzzleBook hovered;
    private AudioSource audioSource;
    private bool solving;
    private GameObject hintRoot;
    private TextMeshProUGUI counterText;

    // เดินเปลี่ยนมุม
    private Vector3[] homePos;
    private Quaternion[] homeRot;
    private Coroutine walkRoutine;
    private int walkingView = -1;
    /// <summary>กำลังเดินไปมุมถัดไป — ระหว่างนี้ชี้/คลิกหนังสือไม่ได้</summary>
    public bool IsWalking => walkRoutine != null;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) { audioSource = gameObject.AddComponent<AudioSource>(); audioSource.playOnAwake = false; audioSource.spatialBlend = 0f; }
        if (books == null || books.Length == 0)
            books = booksRoot != null ? booksRoot.GetComponentsInChildren<PuzzleBook>(true)
                                      : FindObjectsByType<PuzzleBook>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (GameObject v in views) if (v != null) v.SetActive(false);
        homePos = new Vector3[views.Length];
        homeRot = new Quaternion[views.Length];
        for (int i = 0; i < views.Length; i++)
            if (views[i] != null) { homePos[i] = views[i].transform.position; homeRot[i] = views[i].transform.rotation; }
        if (showHints) BuildHints();
    }

    // ───────── เข้า/ออก ─────────
    private void OnTriggerEnter(Collider other) { if (other.CompareTag("Player")) playerNear = true; }
    private void OnTriggerExit(Collider other) { if (other.CompareTag("Player")) playerNear = false; }

    // ระหว่างอยู่ในกล้องปริศนา: กันระบบซ่อนกำแพงมาปิดซ้ำ (เช่น Trigger ห้องยิง OnTriggerEnter อีกรอบตอนล็อกตัวผู้เล่น)
    private void LateUpdate()
    {
        if (IsActive && wallsShown) KeepWallsVisible();
        if (IsActive) UpdateLookAround();
    }

    /// <summary>หันหน้าตามเมาส์นิดๆ — หมุนรอบทิศเดิมของกล้องมุมนั้น (ไม่สะสม ไม่ไหลไปเรื่อยๆ)</summary>
    private void UpdateLookAround()
    {
        if (!lookAround || IsWalking || homeRot == null || viewIndex < 0 || viewIndex >= views.Length || views[viewIndex] == null) return;

        Vector2 target = Vector2.zero;
        if (!noteOpen && !solving && Screen.width > 0 && Screen.height > 0)
        {
            float mx = Mathf.Clamp(Input.mousePosition.x / Screen.width * 2f - 1f, -1f, 1f);
            float my = Mathf.Clamp(Input.mousePosition.y / Screen.height * 2f - 1f, -1f, 1f);
            // กลางจอแทบไม่ขยับ ยิ่งใกล้ขอบยิ่งหันมาก — เล็งหนังสือกลางจอได้นิ่งๆ
            target = new Vector2(Mathf.Sign(mx) * Mathf.Pow(Mathf.Abs(mx), 1.6f) * lookAngle.x,
                                 Mathf.Sign(my) * Mathf.Pow(Mathf.Abs(my), 1.6f) * lookAngle.y);
        }
        look = Vector2.Lerp(look, target, 1f - Mathf.Exp(-lookSmooth * Time.unscaledDeltaTime));

        float tm = Time.unscaledTime * breathSpeed * Mathf.PI * 2f;
        float bPitch = Mathf.Sin(tm) * breathAngle;
        float bYaw = Mathf.Sin(tm * 0.5f + 1.3f) * breathAngle * 0.5f;

        views[viewIndex].transform.rotation = homeRot[viewIndex] * Quaternion.Euler(-look.y + bPitch, look.x + bYaw, 0f);
    }

    private void Update()
    {
        if (PauseManager.Instance != null && PauseManager.Instance.IsPaused) return;

        if (!IsActive)
        {
            if (!IsSolved && playerNear && Input.GetKeyDown(enterKey) && !InteractPromptMarker.OtherPromptShown(gameObject)
                && !GameplayInputGate.Blocked) Enter();
            return;
        }

        if (solving) return; // แก้เสร็จแล้ว กำลังเล่นลำดับจบ — ไม่รับปุ่ม

        if (noteOpen)
        {
            if (Input.GetKeyDown(KeyCode.Escape)) { EscapeGuard.MarkHandled(); CloseNote(); }
            else if (Time.unscaledTime - noteOpenedAt > 0.25f &&
                     (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Space)))
                CloseNote();
            return;
        }

        if (Input.GetKeyDown(KeyCode.Escape)) { EscapeGuard.MarkHandled(); Exit(); return; }
        if (Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow)) SwitchView(-1);
        else if (Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow)) SwitchView(1);

        Camera viewCam = views[viewIndex] != null ? views[viewIndex].GetComponentInChildren<Camera>() : null;
        if (PuzzleScan.PressedThisFrame(viewCam)) StartScan();
        UpdateScan();

        if (IsWalking) { SetHover(null); SetClueHover(null); SetNoteHover(null); return; }
        UpdateHoverAndClick();
    }

    // ───────── [2026-12-18 นา] กด Q สแกน — คลื่นโซนาแผ่ออกไป ของที่ทำได้ในขั้นนี้เรืองตอนคลื่นไปถึง (ไม่เฉลยเล่มถูก) ─────────
    private bool scanning;
    private PuzzleClue scanClue;
    private PuzzleNote scanNote;
    private readonly List<PuzzleBook> scanBooks = new List<PuzzleBook>();

    private void StartScan()
    {
        StopScan();
        scanning = true;
        if (requiredClue != null && !requiredClue.Inspected) { scanClue = requiredClue; return; }      // ขั้น 1: รอยเลื่อนหน้าตู้
        if (SequenceMode && Note != null && !Note.HasRead && !NoteLocked) { scanNote = Note; return; } // ขั้น 2: กระดาษบนเครื่องพิมพ์ดีด
        // ขั้น 3: ปกติเรืองกระดาษซ้ำ (บอกให้อ่านคำใบ้อีกที) — หนังสือที่คลิกได้มีแค่เล่มกลไก เรืองหนังสือ = เฉลย
        if (!scanRevealsBooks && Note != null && !NoteLocked) { scanNote = Note; return; }
        if (BooksLocked || books == null) return;
        foreach (PuzzleBook b in books)
            if (b != null && !b.IsPulled && !b.IsBusy) scanBooks.Add(b);
    }

    // ทุกเฟรม: ชิ้นไหนคลื่นไปถึงแล้ว = เรือง · ค้างครบเวลา = ดับ
    private void UpdateScan()
    {
        if (!scanning) return;
        if (!PuzzleScan.Active) { StopScan(); return; }
        if (scanClue != null) scanClue.SetScanGlow(PuzzleScan.GlowAt(scanClue.transform.position));
        if (scanNote != null) scanNote.SetScanGlow(PuzzleScan.GlowAt(scanNote.transform.position));
        foreach (PuzzleBook b in scanBooks) if (b != null) b.SetScanGlow(PuzzleScan.GlowAt(b.transform.position));
    }

    private void StopScan()
    {
        if (!scanning) return;
        scanning = false;
        if (scanClue != null) scanClue.SetScanGlow(false);
        if (scanNote != null) scanNote.SetScanGlow(false);
        foreach (PuzzleBook b in scanBooks) if (b != null) b.SetScanGlow(false);
        scanClue = null;
        scanNote = null;
        scanBooks.Clear();
    }

    public void Enter()
    {
        if (IsActive || IsSolved) return;
        FirstPersonModeController fp = FirstPersonModeController.Instance;
        if (fp == null || fp.IsActive || ValidViewCount() == 0)
        {
            if (ValidViewCount() == 0) Debug.LogWarning("[BookshelfPuzzle] ยังไม่ได้ใส่กล้องในช่อง Views", this);
            return;
        }

        IsActive = true;
        solving = false;
        viewIndex = NextValid(Mathf.Clamp(startView, 0, views.Length - 1), 0);
        fp.EnterMode(views[viewIndex], unlockCursor: true, lookController: null, standPoint: null, returnToOriginalPosition: true);
        if (hidePlayer) PlayerVisibility.Hide(this);
        if (showHiddenWalls) ShowWalls();
        SetHintsVisible(true);
        onEnter?.Invoke();
    }

    public void Exit()
    {
        if (!IsActive) return;
        StopWalk();
        ResetViewPose(viewIndex);
        look = Vector2.zero;
        IsActive = false;
        solving = false;
        StopScan();
        PuzzleScan.Stop();
        SetHover(null);
        SetClueHover(null);   // [นา 2026-11-24]
        SetNoteHover(null);
        CloseNote();
        SetHintsVisible(false);
        FirstPersonModeController fp = FirstPersonModeController.Instance;
        if (fp != null) fp.ExitMode();
        PlayerVisibility.Show(this);
        RestoreWalls();
        onExit?.Invoke();
    }

    private void OnDisable()
    {
        if (IsActive) Exit();
    }

    // ───────── สลับมุม ─────────
    private void SwitchView(int dir)
    {
        if (ValidViewCount() <= 1) return;
        int next = NextValid(viewIndex, dir);
        if (next == viewIndex) return;
        if (walkBetweenViews) WalkToView(next);
        else ShowView(next);
        if (switchViewSound != null) audioSource.PlayOneShot(switchViewSound);
    }

    /// <summary>
    /// เดินจากมุมปัจจุบันไปมุมใหม่: เปิดกล้องมุมใหม่ แต่ยกไปวางตรงตำแหน่ง/ทิศของกล้องเดิมก่อน
    /// แล้วค่อยๆ เลื่อน + หันไปที่เดิมของมันเอง (มีหัวกระเพื่อมตามก้าว + เสียงฝีเท้า)
    /// กดซ้ำระหว่างเดิน = เลี้ยวไปมุมถัดไปต่อจากจุดที่ยืนอยู่ตอนนั้นเลย
    /// </summary>
    private void WalkToView(int next)
    {
        Transform from = views[viewIndex].transform;
        Vector3 p0 = from.position;
        Quaternion r0 = from.rotation;
        Camera c0 = from.GetComponentInChildren<Camera>();
        float fov0 = c0 != null ? c0.fieldOfView : 60f;

        if (walkRoutine != null) StopCoroutine(walkRoutine);
        walkRoutine = null;
        ResetViewPose(viewIndex);
        look = Vector2.zero;   // ถึงมุมใหม่แล้วค่อยๆ หันตามเมาส์ต่อจากตรงกลาง

        ShowView(next);
        walkingView = next;
        walkRoutine = StartCoroutine(WalkRoutine(next, p0, r0, fov0));
    }

    private IEnumerator WalkRoutine(int index, Vector3 p0, Quaternion r0, float fov0)
    {
        Transform t = views[index].transform;
        Camera cam = t.GetComponentInChildren<Camera>();
        float fov1 = cam != null ? cam.fieldOfView : 60f;
        Vector3 p1 = homePos[index];
        Quaternion r1 = homeRot[index];

        Vector3 flat = p1 - p0; flat.y = 0f;
        float dist = flat.magnitude;
        float angle = Quaternion.Angle(r0, r1);
        // เวลา: ตามระยะเดิน แต่ถ้าแค่หันตัวอยู่กับที่ก็ยังใช้เวลานิดนึง
        float dur = Mathf.Clamp(Mathf.Max(dist / walkSpeed, angle / 220f), walkTimeRange.x, walkTimeRange.y);
        float steps = Mathf.Max(1f, Mathf.Round(dist * stepsPerMeter));
        int lastStep = 0;

        float e = 0f;
        while (e < dur)
        {
            e += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(e / dur);
            float move = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - turnLead * 0.3f) / (1f - turnLead * 0.3f)));   // ตัวออกเดินช้ากว่าหัวนิดนึง
            float turn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / Mathf.Lerp(1f, 0.55f, turnLead)));          // หัวหันนำ

            // ก้าว: กระเพื่อมขึ้นลง 2 ครั้งต่อรอบ sin · ค่อยๆ หายตอนเริ่ม/จบ
            float walkAmt = Mathf.Sin(move * Mathf.PI);
            float phase = move * steps * Mathf.PI;
            float bob = Mathf.Abs(Mathf.Sin(phase)) * headBob * walkAmt * (dist > 0.2f ? 1f : 0f);
            float sway = Mathf.Sin(phase) * stepSway * walkAmt * (dist > 0.2f ? 1f : 0f);

            t.position = Vector3.Lerp(p0, p1, move) + Vector3.up * (bob - headBob * 0.5f * walkAmt);
            t.rotation = Quaternion.Slerp(r0, r1, turn) * Quaternion.Euler(0f, 0f, sway);
            if (cam != null) cam.fieldOfView = Mathf.Lerp(fov0, fov1, turn);

            int step = Mathf.FloorToInt(move * steps);   // หัวต่ำสุด = เท้าแตะพื้น = 1 ก้าว
            if (step > lastStep && step <= steps)
            {
                lastStep = step;
                if (footstepSounds != null && footstepSounds.Length > 0 && dist > 0.2f)
                {
                    AudioClip clip = footstepSounds[Random.Range(0, footstepSounds.Length)];
                    if (clip != null) audioSource.PlayOneShot(clip, footstepVolume);
                }
            }
            yield return null;
        }

        t.position = p1;
        t.rotation = r1;
        if (cam != null) cam.fieldOfView = fov1;
        walkRoutine = null;
        walkingView = -1;
    }

    /// <summary>คืนกล้องมุมนั้นกลับที่เดิมของมัน (กันค้างกลางทางตอนโดนตัดการเดิน/ออกจากปริศนา)</summary>
    private void ResetViewPose(int index)
    {
        if (homePos == null || index < 0 || index >= views.Length || views[index] == null) return;
        views[index].transform.SetPositionAndRotation(homePos[index], homeRot[index]);
    }

    private void StopWalk()
    {
        if (walkRoutine != null) StopCoroutine(walkRoutine);
        walkRoutine = null;
        if (walkingView >= 0) ResetViewPose(walkingView);
        walkingView = -1;
    }

    private void ShowView(int index)
    {
        viewIndex = index;
        SetHover(null);
        FirstPersonModeController fp = FirstPersonModeController.Instance;
        if (fp != null) fp.ShowFirstPersonCamera(views[viewIndex], unlockCursor: true);
        UpdateCounter();
    }

    /// <summary>หามุมกล้องถัดไปที่ใส่ไว้ (ข้ามช่องว่าง · วนรอบ) — dir 0 = ตัวมันเองถ้าใช้ได้</summary>
    private int NextValid(int from, int dir)
    {
        int n = views.Length;
        if (n == 0) return 0;
        int step = dir == 0 ? 1 : dir;
        int i = dir == 0 ? from : ((from + step) % n + n) % n;
        for (int k = 0; k < n; k++)
        {
            if (views[i] != null) return i;
            i = ((i + step) % n + n) % n;
        }
        return from;
    }

    private int ValidViewCount()
    {
        int c = 0;
        if (views != null) foreach (GameObject v in views) if (v != null) c++;
        return c;
    }

    // ───────── หนังสือ ─────────
    private void UpdateHoverAndClick()
    {
        Camera cam = views[viewIndex] != null ? views[viewIndex].GetComponentInChildren<Camera>() : null;
        PuzzleBook hit = null;
        PuzzleClue clueHit = null;   // [นา 2026-11-24]
        PuzzleNote noteHit = null;   // [2026-12-09]
        if (cam != null)
        {
            // ยิงทะลุทุกอย่าง แล้วเอาของที่ใกล้กล้องสุด — หนังสือเสียบอยู่ในชั้น กล่องชนของตู้หนังสือจะบังถ้าใช้ Raycast ธรรมดา
            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            RaycastHit[] hits = Physics.RaycastAll(ray, 50f, ~0, QueryTriggerInteraction.Collide);
            float best = float.MaxValue;
            foreach (RaycastHit h in hits)
            {
                if (h.distance >= best) continue;
                PuzzleBook b = h.collider.GetComponentInParent<PuzzleBook>();
                if (b != null && BooksLocked) continue;
                PuzzleClue c = b == null ? h.collider.GetComponentInParent<PuzzleClue>() : null;
                PuzzleNote n = b == null && c == null ? h.collider.GetComponentInParent<PuzzleNote>() : null;
                if (n != null && NoteLocked) continue;   // [2026-12-09] ยังไม่ตรวจรอยเลื่อน = กระดาษเหมือนไม่มีอยู่ (ไม่เรือง คลิกไม่ได้)
                if (b == null && c == null && n == null) continue;
                best = h.distance; hit = b; clueHit = c; noteHit = n;
            }
        }
        SetHover(hit);
        SetClueHover(clueHit);
        SetNoteHover(noteHit);

        if (!Input.GetMouseButtonDown(0)) return;

        if (noteHit != null) { OpenNote(noteHit); return; }

        if (clueHit != null)
        {
            bool first = clueHit.Inspect(audioSource);
            if (first && SequenceMode && clueHit == requiredClue) Say(lineInspectDoor);
            return;
        }

        if (hit == null || hit.IsBusy || hit.IsPulled) return;

        if (SequenceMode) { ClickLatchBook(hit); return; }

        bool locked = requiredClue != null && !requiredClue.Inspected;   // [นา 2026-11-24] ยังไม่สังเกตรอยลาก = เล่มถูกก็ไม่เปิด
        bool correct = hit.Pull(audioSource, locked);
        if (correct) Solve(hit);
        else
        {
            if (wrongSound != null) audioSource.PlayOneShot(wrongSound);
            onWrongBook?.Invoke();
        }
    }

    // ───────── สลัก 3 ชั้น (ห้องเอกสาร) ─────────
    private void ClickLatchBook(PuzzleBook book)
    {
        int last = LatchCount;

        // เล่มสุดท้าย (ปกแดง) ก่อนตรวจรอยเลื่อนประตู = ติดแน่น — ไม่นับว่าผิด ไม่รีเซ็ต
        if (book.latchOrder == last && lastLatchNeedsClue && requiredClue != null && !requiredClue.Inspected)
        {
            book.PullAs(audioSource, false);
            Say(lineStuck);
            return;
        }

        if (book.latchOrder > 0 && book.latchOrder == latchProgress + 1)
        {
            book.PullAs(audioSource, true);
            latchedBooks.Add(book);
            latchProgress++;
            if (latchProgress >= last) Solve(book);
            else
            {
                AudioClip clip = latchSounds != null && latchProgress - 1 < latchSounds.Length ? latchSounds[latchProgress - 1] : null;
                if (clip != null) StartCoroutine(PlayLater(clip, book.pullSeconds));
            }
            return;
        }

        // ผิดลำดับ / เล่มหลอก → สลักที่ปลดไว้ดีดกลับหมด
        book.PullAs(audioSource, false);
        float back = book.pullSeconds + book.wrongHoldSeconds;
        foreach (PuzzleBook b in latchedBooks) if (b != null) b.SnapBack(audioSource, back);
        latchedBooks.Clear();
        latchProgress = 0;
        if (snapBackSound != null) StartCoroutine(PlayLater(snapBackSound, back));
        if (wrongSound != null) audioSource.PlayOneShot(wrongSound);
        Say(lineWrongOrder);
        onWrongBook?.Invoke();
    }

    private IEnumerator PlayLater(AudioClip clip, float delay)
    {
        yield return new WaitForSecondsRealtime(delay);
        if (clip != null) audioSource.PlayOneShot(clip);
    }

    private void SetNoteHover(PuzzleNote n)
    {
        if (hoveredNote == n) return;
        if (hoveredNote != null) hoveredNote.SetHovered(false);
        hoveredNote = n;
        if (hoveredNote != null) hoveredNote.SetHovered(true);
    }

    // ───────── หน้าอ่านกระดาษ ─────────
    private void OpenNote(PuzzleNote n)
    {
        if (n == null) return;
        if (noteRoot == null) BuildNoteUI();
        SetHover(null); SetClueHover(null); SetNoteHover(null);
        ILocalizationService loc = ServiceLocator.GetOptional<ILocalizationService>();
        TMP_FontAsset title = loc?.GetFont(FontCategory.Header);
        TMP_FontAsset body = loc?.GetFont(FontCategory.Default);
        if (title != null) noteTitle.font = title; else if (hintFont != null) noteTitle.font = hintFont;
        if (body != null) noteBody.font = body; else if (hintFont != null) noteBody.font = hintFont;
        noteTitle.text = n.Title;
        noteBody.text = n.Body;
        n.MarkRead(audioSource);
        noteRoot.SetActive(true);
        noteOpen = true;
        noteOpenedAt = Time.unscaledTime;
    }

    private void CloseNote()
    {
        noteOpen = false;
        if (noteRoot != null) noteRoot.SetActive(false);
    }

    private void BuildNoteUI()
    {
        noteRoot = new GameObject("BookshelfPuzzle_Note", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        noteRoot.transform.SetParent(transform, false);
        Canvas c = noteRoot.GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = 60;
        CanvasScaler cs = noteRoot.GetComponent<CanvasScaler>();
        cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        cs.referenceResolution = new Vector2(1920, 1080);
        cs.matchWidthOrHeight = 0.5f;

        Image dim = MakeImage(noteRoot.transform, "Dim", new Color(0f, 0f, 0f, 0.7f));
        Stretch((RectTransform)dim.transform, Vector2.zero, Vector2.one);

        Image paper = MakeImage(noteRoot.transform, "Paper", new Color(0.93f, 0.9f, 0.82f, 1f));
        RectTransform pr = (RectTransform)paper.transform;
        pr.anchorMin = pr.anchorMax = new Vector2(0.5f, 0.5f);
        pr.sizeDelta = new Vector2(1000f, 860f);

        noteTitle = MakeText(pr, "Title", 40, TextAlignmentOptions.Top, new Color(0.15f, 0.12f, 0.1f));
        RectTransform tr = noteTitle.rectTransform;
        tr.anchorMin = new Vector2(0f, 1f); tr.anchorMax = new Vector2(1f, 1f); tr.pivot = new Vector2(0.5f, 1f);
        tr.offsetMin = new Vector2(70f, -140f); tr.offsetMax = new Vector2(-70f, -50f);
        noteTitle.enableAutoSizing = true; noteTitle.fontSizeMin = 24; noteTitle.fontSizeMax = 40;

        noteBody = MakeText(pr, "Body", 27, TextAlignmentOptions.TopLeft, new Color(0.15f, 0.12f, 0.1f));
        RectTransform br = noteBody.rectTransform;
        br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one;
        br.offsetMin = new Vector2(70f, 90f); br.offsetMax = new Vector2(-70f, -160f);
        noteBody.enableAutoSizing = true; noteBody.fontSizeMin = 18; noteBody.fontSizeMax = 27;
        noteBody.lineSpacing = 10f;

        TextMeshProUGUI close = MakeText(pr, "Close", 22, TextAlignmentOptions.Bottom, new Color(0.3f, 0.26f, 0.22f, 0.8f));
        RectTransform cr = close.rectTransform;
        cr.anchorMin = new Vector2(0f, 0f); cr.anchorMax = new Vector2(1f, 0f); cr.pivot = new Vector2(0.5f, 0f);
        cr.offsetMin = new Vector2(40f, 30f); cr.offsetMax = new Vector2(-40f, 70f);
        close.text = PuzzleNote.Pick(null, "คลิก หรือ ESC เพื่อปิด", "Click or ESC to close");
        if (hintFont != null) close.font = hintFont;

        noteRoot.SetActive(false);
    }

    private static Image MakeImage(Transform parent, string n, Color col)
    {
        GameObject go = new GameObject(n, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Image img = go.GetComponent<Image>();
        img.color = col;
        img.raycastTarget = false;
        return img;
    }

    private static void Stretch(RectTransform rt, Vector2 min, Vector2 max)
    {
        rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    private TextMeshProUGUI MakeText(Transform parent, string n, float size, TextAlignmentOptions align, Color col)
    {
        GameObject go = new GameObject(n, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI t = go.GetComponent<TextMeshProUGUI>();
        t.fontSize = size;
        t.alignment = align;
        t.color = col;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.Normal;
        t.overflowMode = TextOverflowModes.Ellipsis;
        if (hintFont != null) t.font = hintFont;
        return t;
    }

    // ───────── ซับไตเติลบทพูดในใจ ─────────
    private void Say(PuzzleLine line)
    {
        if (line == null) return;
        string text = line.Text;
        if (string.IsNullOrEmpty(text)) return;
        if (subRoot == null) BuildSubtitle();
        ILocalizationService loc = ServiceLocator.GetOptional<ILocalizationService>();
        TMP_FontAsset f = loc?.GetFont(FontCategory.Dialog);
        if (f != null) subText.font = f;
        subText.text = text;
        if (subRoutine != null) StopCoroutine(subRoutine);
        subRoutine = StartCoroutine(SubtitleRoutine(lineSeconds + text.Length * 0.03f));
    }

    private IEnumerator SubtitleRoutine(float hold)
    {
        subRoot.SetActive(true);
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.2f) { subGroup.alpha = t; yield return null; }
        subGroup.alpha = 1f;
        yield return new WaitForSecondsRealtime(hold);
        for (float t = 1f; t > 0f; t -= Time.unscaledDeltaTime / 0.4f) { subGroup.alpha = t; yield return null; }
        subGroup.alpha = 0f;
        subRoot.SetActive(false);
        subRoutine = null;
    }

    private void BuildSubtitle()
    {
        subRoot = new GameObject("BookshelfPuzzle_Subtitle", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        subRoot.transform.SetParent(transform, false);
        Canvas c = subRoot.GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = 55;
        CanvasScaler cs = subRoot.GetComponent<CanvasScaler>();
        cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        cs.referenceResolution = new Vector2(1920, 1080);
        cs.matchWidthOrHeight = 0.5f;
        subGroup = subRoot.GetComponent<CanvasGroup>();
        subGroup.blocksRaycasts = false;

        Image bg = MakeImage(subRoot.transform, "Back", new Color(0f, 0f, 0f, 0.55f));
        RectTransform br = (RectTransform)bg.transform;
        br.anchorMin = br.anchorMax = new Vector2(0.5f, 0f);
        br.pivot = new Vector2(0.5f, 0f);
        br.anchoredPosition = new Vector2(0f, 90f);
        br.sizeDelta = new Vector2(1500f, 130f);

        subText = MakeText(br, "Text", 32, TextAlignmentOptions.Center, Color.white);
        Stretch(subText.rectTransform, Vector2.zero, Vector2.one);
        subText.rectTransform.offsetMin = new Vector2(40f, 12f);
        subText.rectTransform.offsetMax = new Vector2(-40f, -12f);
        subText.enableAutoSizing = true; subText.fontSizeMin = 20; subText.fontSizeMax = 32;
        subRoot.SetActive(false);
    }

    private PuzzleClue hoveredClue;
    private void SetClueHover(PuzzleClue c)
    {
        if (hoveredClue == c) return;
        if (hoveredClue != null) hoveredClue.SetHovered(false);
        hoveredClue = c;
        if (hoveredClue != null) hoveredClue.SetHovered(true);
    }

    private void SetHover(PuzzleBook b)
    {
        if (hovered == b) return;
        if (hovered != null) hovered.SetHovered(false);
        hovered = b;
        if (hovered != null) hovered.SetHovered(true);
    }

    private void Solve(PuzzleBook book)
    {
        IsSolved = true;
        SetHover(null);
        SetNoteHover(null);
        CloseNote();
        if (solvedSound != null) audioSource.PlayOneShot(solvedSound);
        if (SequenceMode) Say(lineSolved);
        if (passage != null) passage.Open();
        else if (solvedCutscene == null) Debug.LogWarning("[BookshelfPuzzle] ยังไม่ได้ใส่ประตูลับ (Passage) หรือคัตซีน (Solved Cutscene)", this);

        if (onCompleteFlag != null)
        {
            IStoryFlags flags = ServiceLocator.GetOptional<IStoryFlags>();
            if (flags != null) flags.Set(onCompleteFlag);
            else Debug.LogWarning("[BookshelfPuzzle] ไม่พบระบบ IStoryFlags ในฉาก", this);
        }
        onSolved?.Invoke();

        if (showPassageView >= 0 && showPassageView < views.Length && views[showPassageView] != null) { StopWalk(); ShowView(showPassageView); }
        SetHintsVisible(false);
        solving = true;
        StartCoroutine(SolvedSequence());
    }

    /// <summary>รอให้เห็นหนังสือค้าง → (มีคัตซีน) กลับกล้องหลักแล้วเล่นคัตซีน โดยผู้เล่นยังล็อก → ออก</summary>
    private IEnumerator SolvedSequence()
    {
        yield return new WaitForSecondsRealtime(Mathf.Max(0f, exitDelayAfterSolve));

        if (solvedCutscene != null)
        {
            FirstPersonModeController fp = FirstPersonModeController.Instance;
            if (fp != null)
            {
                fp.SetLookLocked(true);
                fp.SetCursorUnlocked(false);
                fp.ShowMainCamera();          // กลับกล้องหลักให้คัตซีนคุม (ผู้เล่นยังเดินไม่ได้)
            }
            PlayerVisibility.Show(this);      // ในคัตซีนต้องเห็นตัวละคร
            RestoreWalls();                   // กลับกล้องหลัก = ซ่อนกำแพงเหมือนเดิม
            solvedCutscene.Play();
            yield return new WaitForSeconds((float)solvedCutscene.duration);
        }

        Exit();
    }

    // ───────── เซฟ ─────────
    [System.Serializable] private struct SaveData { public bool solved; public bool clueFound; public bool noteRead; }

    public string CaptureState() => JsonUtility.ToJson(new SaveData { solved = IsSolved, clueFound = requiredClue != null && requiredClue.Inspected, noteRead = Note != null && Note.HasRead });

    public void RestoreState(string stateJson)
    {
        SaveData d = JsonUtility.FromJson<SaveData>(stateJson);
        if (d.clueFound && requiredClue != null) requiredClue.SetInspectedInstant();   // [นา 2026-11-24]
        if (d.noteRead && Note != null) Note.SetReadInstant();                         // [2026-12-09] อ่านกระดาษแล้ว — โหลดเซฟมาไม่ต้องอ่านซ้ำ
        if (!d.solved) return;
        IsSolved = true;
        if (passage != null) passage.OpenInstant();
        if (solvedCutscene != null && restoreCutsceneEndOnLoad)
        {
            // ข้ามไปเฟรมสุดท้ายของคัตซีน → ประตู/ของที่คัตซีนขยับ อยู่ท่าเปิดค้าง (ไม่เล่นกล้อง)
            solvedCutscene.time = solvedCutscene.duration;
            solvedCutscene.Evaluate();
        }
        if (books != null) foreach (PuzzleBook b in books) if (b != null && (b.isCorrect || b.latchOrder > 0)) b.SetPulledInstant();
    }

    // ───────── ป้ายปุ่ม ─────────
    private void BuildHints()
    {
        hintRoot = new GameObject("BookshelfPuzzle_Hints", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        hintRoot.transform.SetParent(transform, false);
        Canvas c = hintRoot.GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = 50;
        CanvasScaler cs = hintRoot.GetComponent<CanvasScaler>();
        cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        cs.referenceResolution = new Vector2(1920, 1080);

        Label(hintLeft, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(60f, 0f), TextAlignmentOptions.Left, 44);
        Label(hintRight, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-60f, 0f), TextAlignmentOptions.Right, 44);
        Label(hintExit, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(40f, 30f), TextAlignmentOptions.BottomLeft, 26);
        if (!string.IsNullOrEmpty(hintScanKey))   // [2026-12-18] ป้ายปุ่มสแกน มุมขวาล่าง
            Label(PuzzleNote.Pick(hintScanKey, "Q  สแกน", "Q  Scan"), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-40f, 30f), TextAlignmentOptions.BottomRight, 26);
        counterText = Label("", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 30f), TextAlignmentOptions.Bottom, 26);
        hintRoot.SetActive(false);
    }

    private TextMeshProUGUI Label(string text, Vector2 anchor, Vector2 pivot, Vector2 pos, TextAlignmentOptions align, float size)
    {
        GameObject go = new GameObject("Hint", typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(hintRoot.transform, false);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(400f, 80f);
        TextMeshProUGUI t = go.GetComponent<TextMeshProUGUI>();
        if (hintFont != null) t.font = hintFont;
        t.text = text;
        t.fontSize = size;
        t.alignment = align;
        t.color = new Color(1f, 1f, 1f, 0.75f);
        t.raycastTarget = false;
        return t;
    }

    private void SetHintsVisible(bool on)
    {
        if (hintRoot == null) return;
        hintRoot.SetActive(on);
        if (on) UpdateCounter();
    }

    private void UpdateCounter()
    {
        if (counterText == null) return;
        int pos = 0, total = 0;
        for (int i = 0; i < views.Length; i++)
        {
            if (views[i] == null) continue;
            total++;
            if (i == viewIndex) pos = total;
        }
        counterText.text = $"{pos} / {total}";
    }

    // ───────── กำแพงที่ถูกซ่อน ─────────
    // ระบบกล้องหลักซ่อนกำแพงไว้ให้มองเห็นตัวละคร:
    //   RoomWallFade / RoomWallSmoothHide = ปิด renderer ตอนผู้เล่นอยู่ในห้อง
    //   CameraObstacleFader (บน Main Camera) = ทำกำแพงโปร่ง — พอกล้องหลักถูกปิดตอนเข้าโหมดปริศนา กำแพงจะค้างโปร่งไว้
    // กล้องปริศนาอยู่ในห้อง ต้องเห็นกำแพงครบ → ทำให้ทึบชั่วคราว แล้วคืนค่าเดิมทุกอย่างตอนออก
    private readonly Dictionary<Renderer, bool> wallStates = new Dictionary<Renderer, bool>();
    private readonly Dictionary<Material, Material> matSnapshots = new Dictionary<Material, Material>();
    private readonly List<GameObject> shownObjects = new List<GameObject>();

    private bool wallsShown;

    // [นา 2026-11-24] ย้ายตัวเปิดกำแพงไปเป็นระบบกลาง HiddenGeometryReveal (มุม FPS ทุกจุดใช้ร่วม)
    // เดิมปริศนาเปิดเอง + FirstPersonModeController ก็เปิด → 2 ระบบจำสถานะทับกัน ออกแล้วกำแพงค้างโชว์ · ตอนนี้ใช้ตัวเดียว
    private void ShowWalls()
    {
        RestoreWalls();
        wallsShown = true;
        HiddenGeometryReveal.Reveal(this, extraWallsToShow);
        if (extraObjectsToShow != null)
            foreach (GameObject g in extraObjectsToShow)
                if (g != null && !g.activeSelf) { g.SetActive(true); shownObjects.Add(g); }
    }

    private void ShowWallsOld_Unused()
    {
        var list = new List<Renderer>();
        foreach (RoomWallFade w in FindObjectsByType<RoomWallFade>(FindObjectsSortMode.None))
            if (w.wallsToHide != null) foreach (MeshRenderer r in w.wallsToHide) list.Add(r);
        foreach (RoomWallSmoothHide w in FindObjectsByType<RoomWallSmoothHide>(FindObjectsSortMode.None))
            if (w.wallsToFade != null) foreach (MeshRenderer r in w.wallsToFade) list.Add(r);
        foreach (CameraObstacleFader f in FindObjectsByType<CameraObstacleFader>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            CollectFaderWalls(f, list);
        if (extraWallsToShow != null) list.AddRange(extraWallsToShow);

        foreach (Renderer r in list)
        {
            if (r == null || wallStates.ContainsKey(r)) continue;
            wallStates[r] = r.enabled;
            r.enabled = true;
            foreach (Material m in r.sharedMaterials) MakeOpaque(m);
        }

        if (extraObjectsToShow != null)
            foreach (GameObject g in extraObjectsToShow)
                if (g != null && !g.activeSelf) { g.SetActive(true); shownObjects.Add(g); }

        if (logWalls)
        {
            var sb = new System.Text.StringBuilder("[BookshelfPuzzle] กำแพงที่ดูแลระหว่างปริศนา: ");
            foreach (var kv in wallStates) if (kv.Key != null) sb.Append(kv.Key.name).Append(kv.Value ? "(เปิดอยู่) " : "(ถูกซ่อน→เปิดให้) ");
            sb.Append(" | วัสดุที่โปร่งอยู่→ทำทึบ: ").Append(matSnapshots.Count);
            Debug.Log(sb.ToString(), this);
        }
    }

    // เรียกทุกเฟรม: ถ้ามีสคริปต์ไหนปิด/ทำโปร่งกำแพงซ้ำ → จำไว้ว่า "ตอนออกต้องซ่อน" แล้วเปิดกลับทันที
    private void KeepWallsVisible() => HiddenGeometryReveal.KeepVisible();   // [นา 2026-11-24]

    private void KeepWallsVisibleOld_Unused()
    {
        tmpKeys.Clear();
        tmpKeys.AddRange(wallStates.Keys);
        foreach (Renderer r in tmpKeys)
        {
            if (r == null) continue;
            if (!r.enabled)
            {
                wallStates[r] = false;
                r.enabled = true;
                if (logWalls) Debug.Log($"[BookshelfPuzzle] มีสคริปต์ซ่อน {r.name} ซ้ำ — เปิดกลับให้แล้ว", r);
            }
            foreach (Material m in r.sharedMaterials) MakeOpaque(m);
        }
    }
    private readonly List<Renderer> tmpKeys = new List<Renderer>();

    private void RestoreWalls()
    {
        HiddenGeometryReveal.Restore(this);   // [นา 2026-11-24]
        foreach (GameObject g in shownObjects) if (g != null) g.SetActive(false);
        shownObjects.Clear();
        wallsShown = false;
    }

    private void RestoreWallsOld_Unused()
    {
        foreach (var kv in matSnapshots)
        {
            if (kv.Key == null || kv.Value == null) continue;
            kv.Key.CopyPropertiesFromMaterial(kv.Value);
            kv.Key.shaderKeywords = kv.Value.shaderKeywords;
            kv.Key.renderQueue = kv.Value.renderQueue;
            Destroy(kv.Value);
        }
        foreach (var kv in wallStates) if (kv.Key != null) kv.Key.enabled = kv.Value;
        foreach (GameObject g in shownObjects) if (g != null) g.SetActive(false);
        matSnapshots.Clear();
        wallStates.Clear();
        shownObjects.Clear();
        wallsShown = false;
    }

    private void MakeOpaque(Material m)
    {
        if (m == null) return;
        bool faded = (m.HasProperty("_BaseColor") && m.GetColor("_BaseColor").a < 0.99f)
                  || (m.HasProperty("_Color") && m.color.a < 0.99f)
                  || (m.HasProperty("_Surface") && m.GetFloat("_Surface") > 0.5f && m.renderQueue >= 3000);
        if (!faded) return;
        if (!matSnapshots.ContainsKey(m)) matSnapshots[m] = new Material(m); // เก็บสภาพเดิม (รวมโหมดโปร่ง) ไว้คืนตอนออก

        if (m.HasProperty("_BaseColor")) { Color c = m.GetColor("_BaseColor"); c.a = 1f; m.SetColor("_BaseColor", c); }
        if (m.HasProperty("_Color")) { Color c = m.color; c.a = 1f; m.color = c; }
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 0f);
        if (m.HasProperty("_SrcBlend")) m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
        if (m.HasProperty("_DstBlend")) m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
        if (m.HasProperty("_ZWrite")) m.SetInt("_ZWrite", 1);
        m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.DisableKeyword("_ALPHABLEND_ON");
        m.renderQueue = 2000;
    }

    // CameraObstacleFader เก็บกำแพงที่กำลังโปร่งไว้ในตัวแปร private — อ่านผ่าน reflection (ไม่ต้องแก้สคริปต์เดิม)
    private static void CollectFaderWalls(CameraObstacleFader fader, List<Renderer> list)
    {
        var field = typeof(CameraObstacleFader).GetField("activeWalls",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (!(field?.GetValue(fader) is System.Collections.IDictionary dict)) return;
        foreach (object fw in dict.Values)
        {
            var rf = fw?.GetType().GetField("renderer");
            if (rf?.GetValue(fw) is Renderer r) list.Add(r);
        }
    }

}
