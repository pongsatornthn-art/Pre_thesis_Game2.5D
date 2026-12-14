using System.Collections;
using System.Linq;
using UnityEngine;

/// <summary>
/// [2026-12-10] ท่าปวดหัว (กุมหัว) ตอนเข้า PTSD
/// ทำงานเอง ไม่ต้องวางในฉาก: เกมเริ่ม → สร้างตัวเองอัตโนมัติ → โหลดภาพจาก Resources/PTSD_Headache (PTSD_Headache_F1–F4)
///   เข้า PTSD → ผู้เล่นหยุดเดิน + ศัตรูหยุด → เล่นภาพกุมหัววนจนครบ Duration วินาที → กลับมาเดินตามปกติ
///   PTSD ครั้งแรกสุด (ยังไม่มีธง Flag_FirstPtsdCleared) → ไม่เล่น · ครั้งถัดๆ ไปเล่นทุกครั้ง
///   ระหว่างคัทซีน: เล่นภาพแต่ไม่ล็อกการเดิน · บอสไล่ครั้งแรกเริ่มไล่ = ตัดท่าปวดหัวทันที (ไม่ให้โดนจับฟรี)
/// อยากปรับค่า: สร้าง GameObject เปล่าในฉาก ใส่สคริปต์นี้ แล้วแก้ในหน้าต่าง Inspector (ตัวในฉากจะถูกใช้แทนตัวอัตโนมัติ)
/// </summary>
[DefaultExecutionOrder(1100)]   // หลังระบบภาพผู้เล่น — วางภาพทับทีหลังสุด
public class PTSDHeadacheAnim : MonoBehaviour
{
    [Header("ภาพ (เว้นว่าง = โหลดจาก Resources/PTSD_Headache)")]
    public Sprite[] frames;
    [Tooltip("ภาพต่อวินาที")]
    [Min(1f)] public float fps = 6f;
    [Tooltip("กุมหัวนานกี่วินาที (วนภาพไปเรื่อยๆ จนครบเวลา)")]
    [Min(0.2f)] public float duration = 3f;

    [Header("ไม่เล่นใน PTSD ครั้งแรก")]
    [Tooltip("ยังไม่มีธงนี้ (= ยังไม่ผ่าน PTSD ครั้งแรก) → ไม่เล่นท่าปวดหัว · เว้นว่าง = เล่นทุกครั้ง")]
    public string skipUntilFlag = "Flag_FirstPtsdCleared";

    [Header("ระหว่างปวดหัว")]
    [Tooltip("ผู้เล่นเดินไม่ได้ระหว่างกุมหัว")]
    public bool lockMovement = true;
    [Tooltip("ศัตรูหยุดนิ่งระหว่างกุมหัว (ไม่ให้โดนตีฟรี)")]
    public bool freezeEnemies = true;
    [Tooltip("เสียงตอนปวดหัว (เว้นว่างได้)")]
    public AudioClip sound;
    [Range(0f, 1f)] public float volume = 0.8f;

    private static PTSDHeadacheAnim instance;
    private Coroutine routine;
    private SpriteRenderer sr;
    private Animator animator;
    private PlayerMovement movement;
    private bool animatorWasOn, locked, frozen;
    private AudioSource audioSource;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (FindFirstObjectByType<PTSDHeadacheAnim>() != null) return;
        GameObject go = new GameObject("[PTSDHeadacheAnim]");
        DontDestroyOnLoad(go);
        go.AddComponent<PTSDHeadacheAnim>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            // ตัวที่วางในฉาก (ตั้งค่าเอง) ชนะตัวอัตโนมัติ
            if (instance.name == "[PTSDHeadacheAnim]") Destroy(instance.gameObject);
            else { Destroy(this); return; }
        }
        instance = this;
        if (frames == null || frames.Length == 0)
            frames = Resources.LoadAll<Sprite>("PTSD_Headache").OrderBy(s => s.name).ToArray();
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
    }

    private void OnEnable() => PTSDManager.OnPTSDStateChanged += HandlePtsd;
    private void OnDisable()
    {
        PTSDManager.OnPTSDStateChanged -= HandlePtsd;
        Stop();
    }

    private void HandlePtsd(bool inPtsd)
    {
        if (!inPtsd) { Stop(); return; }
        if (frames == null || frames.Length == 0) return;
        // [2026-12-10] PTSD ครั้งแรก (ยังไม่ได้ธงผ่าน PTSD ครั้งแรก) → ไม่เล่น
        if (!string.IsNullOrEmpty(skipUntilFlag))
        {
            IStoryFlags flags = ServiceLocator.GetOptional<IStoryFlags>();
            if (flags != null && !flags.HasKey(skipUntilFlag)) return;
        }
        Stop();
        routine = StartCoroutine(Play());
    }

    private IEnumerator Play()
    {
        if (!FindPlayer()) yield break;

        bool cutscene = AnyCutscenePlaying();
        animatorWasOn = animator != null && animator.enabled;
        if (animator != null) animator.enabled = false;   // ไม่ให้ Animator เขียนภาพทับ
        if (lockMovement && !cutscene && movement != null) { movement.PushActionLock(); locked = true; }
        if (freezeEnemies && !cutscene) { EnemyFreeze.Push(); frozen = true; }
        if (sound != null) audioSource.PlayOneShot(sound, volume);

        FirstChaseStalker chase = FindFirstObjectByType<FirstChaseStalker>();
        float step = 1f / fps;
        int total = Mathf.Max(frames.Length, Mathf.RoundToInt(duration * fps));
        for (int i = 0; i < total; i++)
        {
            if (chase != null && chase.IsChasing) break;   // บอสครั้งแรกเริ่มไล่ → หยุดปวดหัว ให้วิ่งได้ทันที
            if (sr != null) { sr.flipX = false; sr.sprite = frames[i % frames.Length]; }
            float t = 0f;
            while (t < step)
            {
                t += Time.deltaTime;
                if (sr != null && sr.sprite != frames[i % frames.Length]) sr.sprite = frames[i % frames.Length];
                yield return null;
            }
        }
        routine = null;
        Restore();
    }

    private void Stop()
    {
        if (routine != null) { StopCoroutine(routine); routine = null; }
        Restore();
    }

    private void Restore()
    {
        if (animator != null && animatorWasOn) animator.enabled = true;
        animatorWasOn = false;
        if (locked && movement != null) movement.PopActionLock();
        locked = false;
        if (frozen) EnemyFreeze.Pop();
        frozen = false;
    }

    /// <summary>หา SpriteRenderer ตัวละครผู้เล่น (ตัวที่มี Animator — ชื่อ GFX)</summary>
    private bool FindPlayer()
    {
        movement = FindFirstObjectByType<PlayerMovement>();
        if (movement == null) return false;
        animator = movement.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.GetComponent<SpriteRenderer>() != null);
        sr = animator != null ? animator.GetComponent<SpriteRenderer>() : movement.GetComponentInChildren<SpriteRenderer>();
        return sr != null;
    }

    private static bool AnyCutscenePlaying()
    {
        foreach (CutsceneBase c in FindObjectsByType<CutsceneBase>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (c != null && c.IsPlaying) return true;
        return false;
    }
}
