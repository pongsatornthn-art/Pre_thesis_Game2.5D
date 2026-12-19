using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// [2026-11-30 ปอ] ระบบกลาง "มอนทุกตัวหยุด" ระหว่างผู้เล่นควบคุมตัวละครไม่ได้
/// (อาจารย์: มอนตัวอื่นเดินมาตีได้ตอนติดคัทซีน / มินิเกม)
///
/// หยุดเมื่อมีอย่างใดอย่างหนึ่งต่อไปนี้:
///   มินิเกมดันประตู · มินเนียนจับ (ยกเว้นตัวที่จับอยู่) · บอสจับ/มือผี (ยกเว้นบอส — มันจัดการตัวเอง)
///   มินิเกมคุมหายใจ PTSD · ตู้เซฟ / มินิเกมอื่น (MinigameBase) · วิทยุ/โต๊ะ
///   มุมบุคคลที่หนึ่ง (ดูภาพ ไขปริศนา ห้องสมุด) · คัทซีน (คอมมิก/วิดีโอ/Timeline)
///   การ์ดสอนเล่นเด้งกลางเกม · หน้าเลือกช่องเซฟ
///
/// ไม่ต้องแปะที่ไหน — สร้างตัวเองตอนเริ่มเกม
/// ระบบอื่นอยากหยุดมอนเพิ่ม: EnemyFreeze.Push(); ... EnemyFreeze.Pop();
///
/// จบมินิเกมดันประตูแบบชนะ: มอนลืมผู้เล่น กลับไปเดินลาดตระเวน + ยืนนิ่งต่ออีก 1.5 วิ (แบบเดิม)
/// (แทนที่ EnemyFreezeDuringDoorStruggle เดิม)
/// </summary>
[DefaultExecutionOrder(-500)]   // ก่อนสมองมอน
public class EnemyFreeze : MonoBehaviour
{
    /// <summary>หลังชนะดันประตู มอนยืนนิ่งต่ออีกกี่วินาที</summary>
    public static float postDoorWinHoldSeconds = 1.5f;
    /// <summary>ติ๊ก = เขียนใน Console ตอนหยุด/ปล่อย และเพราะอะไร</summary>
    public static bool debugLog = false;

    /// <summary>มอนถูกหยุดอยู่ตอนนี้ไหม</summary>
    public static bool IsFrozen { get; private set; }

    private static int manualLocks;
    public static void Push() => manualLocks++;
    public static void Pop() => manualLocks = Mathf.Max(0, manualLocks - 1);

    private struct Frozen
    {
        public Behaviour ai;
        public NavMeshAgent agent;
        public bool stoppedByUs;
    }

    private static EnemyFreeze instance;
    private readonly List<Frozen> frozen = new List<Frozen>();
    private readonly HashSet<Behaviour> frozenSet = new HashSet<Behaviour>();
    private CutsceneBase[] cutscenes = new CutsceneBase[0];
    private float nextCutsceneScan;
    private float nextEnemyScan;
    private bool calmOnRelease;
    private float holdUntil;
    private string lastReason = "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        manualLocks = 0;
        IsFrozen = false;
        instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (instance != null) return;
        GameObject go = new GameObject("[EnemyFreeze]") { hideFlags = HideFlags.HideInHierarchy };
        DontDestroyOnLoad(go);
        instance = go.AddComponent<EnemyFreeze>();
    }

    private void OnEnable()
    {
        DoorBarricadeStruggle.OnAnyEnded -= HandleDoorEnded;
        DoorBarricadeStruggle.OnAnyEnded += HandleDoorEnded;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDisable()
    {
        DoorBarricadeStruggle.OnAnyEnded -= HandleDoorEnded;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= HandleSceneLoaded;
        Release(false);
    }

    private void HandleSceneLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m)
    {
        frozen.Clear();
        frozenSet.Clear();
        IsFrozen = false;
        manualLocks = 0;
        holdUntil = 0f;
        calmOnRelease = false;
        nextCutsceneScan = 0f;
    }

    private void HandleDoorEnded(DoorBarricadeStruggle s, DoorBarricadeStruggle.Result r)
    {
        if (r == DoorBarricadeStruggle.Result.Fail) return;   // แพ้ = ตายอยู่แล้ว
        calmOnRelease = true;
        holdUntil = Time.time + postDoorWinHoldSeconds;
    }

    private void Update()
    {
        string reason = Reason();
        bool want = reason != null || Time.time < holdUntil || manualLocks > 0;

        if (want)
        {
            if (!IsFrozen || Time.time >= nextEnemyScan)   // มอนเกิดใหม่ระหว่างหยุด ก็หยุดด้วย
            {
                if (!IsFrozen && debugLog) Debug.Log($"[EnemyFreeze] หยุดมอนทั้งหมด ({reason ?? (manualLocks > 0 ? "Push" : "หลังชนะดันประตู")})");
                IsFrozen = true;
                FreezeAll();
                nextEnemyScan = Time.time + 0.5f;
            }
            lastReason = reason ?? lastReason;
        }
        else if (IsFrozen)
        {
            if (debugLog) Debug.Log($"[EnemyFreeze] ปล่อยมอน (จบ: {lastReason}){(calmOnRelease ? " + ลืมผู้เล่น" : "")}");
            Release(calmOnRelease);
            calmOnRelease = false;
            IsFrozen = false;
        }
    }

    /// <summary>ตอนนี้ควรหยุดมอนเพราะอะไร (null = ไม่ต้องหยุด)</summary>
    private string Reason()
    {
        if (DoorBarricadeStruggle.AnyActive) return "ดันประตู";
        if (MinionGrabStruggle.AnyActive) return "มินเนียนจับ";
        if (StalkerJumpscareUI.AnyActive) return "บอสจับ";
        if (WhisperJumpscareUI.AnyActive) return "วิสเพอร์จู่โจม";
        if (PTSDMinigameController.AnyActive) return "คุมหายใจ PTSD";
        if (SafeMinigame.AnyActive) return "ตู้เซฟ";
        if (MinigameBase.AnyRunning) return "มินิเกม";
        if (RadioMiniGameManager.IsActive) return "วิทยุ/โต๊ะ";
        if (SaveSlotPickerUI.IsOpen) return "หน้าเลือกเซฟ";
        if (TutorialCardPresenter.AnyOpen) return "การ์ดสอนเล่น";
        FirstPersonModeController fp = FirstPersonModeController.Instance;
        if (fp != null && fp.IsActive) return "มุมบุคคลที่หนึ่ง";
        if (AnyCutscenePlaying()) return "คัทซีน";
        return null;
    }

    private bool AnyCutscenePlaying()
    {
        if (Time.time >= nextCutsceneScan)
        {
            cutscenes = FindObjectsByType<CutsceneBase>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            nextCutsceneScan = Time.time + 1f;
        }
        foreach (CutsceneBase c in cutscenes)
        {
            if (c == null || !c.isActiveAndEnabled) continue;
            try { if (c.IsPlaying) return true; } catch { /* Timeline ยังไม่พร้อม */ }
        }
        return false;
    }

    // ───────── หยุด / ปล่อย ─────────
    private void FreezeAll()
    {
        PTSDMonsterAI grabber = MinionGrabStruggle.Instance != null ? MinionGrabStruggle.Instance.GrabbingMinion : null;
        foreach (PTSDMonsterAI m in FindObjectsByType<PTSDMonsterAI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (m == grabber) continue;   // ตัวที่จับเราอยู่ ปล่อยให้ระบบจับคุมเอง
            Freeze(m, m.Agent);
        }

        if (!StalkerJumpscareUI.AnyActive)   // บอสกำลังจับ = บอสหยุดตัวเองอยู่แล้ว อย่ายุ่ง
            foreach (StalkerAI b in FindObjectsByType<StalkerAI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                Freeze(b, b.Agent);

        foreach (WhisperAI w in FindObjectsByType<WhisperAI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (w.IsBusyInExecution) continue;   // กำลังเล่น Jumpscare ปิดฉาก ปล่อยให้คุมเอง
            Freeze(w, w.Agent);
        }
    }

    private void Freeze(Behaviour ai, NavMeshAgent agent)
    {
        if (ai == null || !ai.isActiveAndEnabled || frozenSet.Contains(ai)) return;   // ปิดอยู่แล้ว (ระบบอื่นหยุดไว้) → ไม่ยุ่ง

        bool stoppedByUs = false;
        if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh && !agent.isStopped)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            stoppedByUs = true;
        }
        ai.enabled = false;   // หยุดสมองมอน: ไม่เดิน ไม่ไล่ ไม่ตี
        frozen.Add(new Frozen { ai = ai, agent = agent, stoppedByUs = stoppedByUs });
        frozenSet.Add(ai);
    }

    private void Release(bool calm)
    {
        foreach (Frozen f in frozen)
        {
            if (f.ai == null) continue;
            f.ai.enabled = true;
            if (f.stoppedByUs && f.agent != null && f.agent.isActiveAndEnabled && f.agent.isOnNavMesh)
            {
                f.agent.isStopped = false;
                if (calm) f.agent.ResetPath();
            }
            if (!calm || !f.ai.gameObject.activeInHierarchy) continue;

            if (f.ai is PTSDMonsterAI m)
            {
                if (m.Awareness != null) m.Awareness.ForceZeroAwareness();
                m.ReturnToDefaultPatrol();
            }
            else if (f.ai is StalkerAI b)
            {
                if (b.Awareness != null) b.Awareness.ForceZeroAwareness();
                b.lastContactTime = Time.time;
                b.ChangeState(new StalkerStateLurk());
            }
            else if (f.ai is WhisperAI w)
            {
                w.ResetToReposition();
            }
        }
        frozen.Clear();
        frozenSet.Clear();
    }
}
