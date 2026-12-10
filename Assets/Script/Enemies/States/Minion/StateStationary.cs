using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// มอนจุดแดง (ยืนเฝ้า) — เดินเล่นรอบ "จุดเกิด" ไม่เกิน wanderRadius ให้ดูมีชีวิต
/// [2026-11-28 นา] เดิมยึด "ตำแหน่งตอนเข้าสถานะ" → ไล่เสร็จกลับมาก็เดินเล่นตรงนั้น ค่อย ๆ ลอยออกจากจุด
///   + สุ่มจุดหลังกำแพงได้ แล้วเดินอ้อมประตูไปห้องอื่น (ดูเหมือนเดินทะลุห้อง)
/// ตอนนี้: ยึดจุดเกิดเสมอ · ไกลบ้าน = เดินกลับก่อน · รับเฉพาะจุดที่เดินไปถึงได้ด้วยทางสั้น ๆ (ไม่อ้อมผ่านประตู)
/// </summary>
public class StateStationary : IMonsterState
{
    private const float WanderRadius = 2.5f;     // เดินเล่นห่างจุดเกิดไม่เกินนี้
    private const float MaxPathFactor = 1.4f;    // ทางเดินยาวเกินเส้นตรง × นี้ = อ้อมกำแพง → ไม่เอา
    private const float MinWait = 2f, MaxWait = 4.5f;

    private Vector3 home;
    private float timer, wait;
    private float stuckTimer;
    private readonly NavMeshPath path = new NavMeshPath();

    public void EnterState(PTSDMonsterAI ai)
    {
        home = ai.GetHomePosition();
        wait = Random.Range(MinWait, MaxWait);
        timer = 0f;
        stuckTimer = 0f;
        ai.Agent.speed = ai.patrolSpeed;
        if (ai.Agent.isOnNavMesh)
        {
            ai.Agent.isStopped = false;
            // ไล่/ค้นหาแล้วไปไกล → เดินกลับจุดเฝ้าก่อน
            Vector3 d = ai.transform.position - home; d.y = 0f;
            if (d.magnitude > WanderRadius) ai.Agent.SetDestination(home);
        }
        ai.ShowDebugText("", Color.white); // ซ่อนข้อความตอนปกติ
    }

    public void UpdateState(PTSDMonsterAI ai)
    {
        if (!ai.Agent.isOnNavMesh) return;

        ai.UpdateDetection(); // 🌟 อัปเดตการสะสมเกจ

        if (ai.Awareness.IsActive) { ai.ChangeState(new StateChase()); return; }
        else if (ai.Awareness.IsSuspicious) { ai.ChangeState(new StateSuspicious()); return; }

        if (ai.Agent.hasPath && ai.Agent.velocity.sqrMagnitude < 0.1f)
        {
            stuckTimer += Time.deltaTime;
            if (stuckTimer > 1.5f) { ai.Agent.ResetPath(); stuckTimer = 0f; timer = wait; }   // ติด → หาจุดใหม่ทันที
        }
        else stuckTimer = 0f;

        float arrive = Mathf.Max(ai.Agent.stoppingDistance, 0.4f);
        if (ai.Agent.pathPending || (ai.Agent.hasPath && ai.Agent.remainingDistance > arrive)) return;

        timer += Time.deltaTime;
        if (timer < wait) return;

        if (TryPickWanderPoint(ai, out Vector3 dest))
        {
            ai.Agent.SetPath(path);
            timer = 0f;
            wait = Random.Range(MinWait, MaxWait);
        }
        // หาไม่ได้รอบนี้ → ลองใหม่เฟรมหน้า
    }

    private bool TryPickWanderPoint(PTSDMonsterAI ai, out Vector3 dest)
    {
        dest = home;
        Vector2 r = Random.insideUnitCircle * WanderRadius;
        Vector3 p = new Vector3(home.x + r.x, ai.transform.position.y, home.z + r.y);
        if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 0.8f, NavMesh.AllAreas)) return false;
        if (Mathf.Abs(hit.position.y - ai.transform.position.y) > 0.5f) return false;   // ไม่เอาบนโต๊ะ

        Vector3 fromHome = hit.position - home; fromHome.y = 0f;
        if (fromHome.magnitude > WanderRadius) return false;

        if (!ai.Agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete) return false;

        // ทางอ้อม (ต้องเดินผ่านประตูไปอีกห้อง) → ไม่เอา
        float straight = Vector3.Distance(ai.transform.position, hit.position);
        if (straight > 0.3f && PathLength(path) > straight * MaxPathFactor + 0.5f) return false;

        dest = hit.position;
        return true;
    }

    private static float PathLength(NavMeshPath p)
    {
        float len = 0f;
        Vector3[] c = p.corners;
        for (int i = 1; i < c.Length; i++) len += Vector3.Distance(c[i - 1], c[i]);
        return len;
    }

    public void ExitState(PTSDMonsterAI ai) { }
}
