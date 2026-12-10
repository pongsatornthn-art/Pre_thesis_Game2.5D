using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// มอนจุดฟ้า — เดินตามเส้นทาง (PatrolRoute)
/// [2026-11-28 นา] เส้นปลายเปิด (Ping Pong) = เดินไป-กลับตามเส้นเดิม · เดิมวนจากจุดสุดท้ายตัดตรงกลับจุดแรก = เดินลัดผ่านห้อง
///   + จุดถัดไปเดินไปไม่ถึง (เช่น กองของขวางทางยังไม่พัง) → กลับหลังหัน ไม่ยืนดันกำแพงค้าง
/// </summary>
public class StateWaypoint : IMonsterState
{
    private float timer;
    private float stuckTimer;
    private int currentWaypointIndex = 0;
    private int dir = 1;   // ทิศเดินตอนเป็นแบบไป-กลับ
    private readonly NavMeshPath path = new NavMeshPath();

    public void EnterState(PTSDMonsterAI ai)
    {
        timer = 0f;
        stuckTimer = 0f;
        ai.Agent.speed = ai.patrolSpeed;
        if (ai.Agent.isOnNavMesh) ai.Agent.isStopped = false;
        ai.ShowDebugText("", Color.white); // ซ่อนข้อความตอนปกติ

        if (ai.assignedRoute != null && ai.assignedRoute.waypoints.Length > 0)
        {
            float minDist = float.MaxValue;
            for (int i = 0; i < ai.assignedRoute.waypoints.Length; i++)
            {
                if (ai.assignedRoute.waypoints[i] == null) continue;
                float d = Vector3.Distance(ai.transform.position, ai.assignedRoute.waypoints[i].position);
                if (d < minDist) { minDist = d; currentWaypointIndex = i; }
            }
            if (ai.Agent.isOnNavMesh && !TryGoTo(ai, currentWaypointIndex)) ai.Agent.ResetPath();
        }
    }

    public void UpdateState(PTSDMonsterAI ai)
    {
        if (!ai.Agent.isOnNavMesh) return;

        ai.UpdateDetection(); // 🌟 อัปเดตการสะสมเกจ

        if (ai.Awareness.IsActive) { ai.ChangeState(new StateChase()); return; }
        else if (ai.Awareness.IsSuspicious) { ai.ChangeState(new StateSuspicious()); return; }

        PatrolRoute route = ai.assignedRoute;
        if (route == null || route.waypoints.Length == 0) return;

        if (ai.Agent.hasPath && ai.Agent.velocity.sqrMagnitude < 0.1f)
        {
            stuckTimer += Time.deltaTime;
            if (stuckTimer > 1.5f)
            {
                // เดินติด → กลับหลังหันไปจุดก่อนหน้า (ไม่ยืนดันค้าง)
                ai.Agent.ResetPath();
                stuckTimer = 0f;
                dir = -dir;
                timer = route.waitTimeAtPoint;
            }
        }
        else stuckTimer = 0f;

        float arrive = Mathf.Max(ai.Agent.stoppingDistance, 0.5f);
        if (ai.Agent.pathPending || (ai.Agent.hasPath && ai.Agent.remainingDistance > arrive)) return;

        timer += Time.deltaTime;
        if (timer < route.waitTimeAtPoint) return;

        // ลองจุดถัดไป · ไปไม่ถึง = ลองอีกทิศ · ไม่ได้ทั้งคู่ = ยืนรอรอบหน้า
        for (int attempt = 0; attempt < 2; attempt++)
        {
            int next = NextIndex(route, currentWaypointIndex);
            if (TryGoTo(ai, next))
            {
                currentWaypointIndex = next;
                timer = 0f;
                return;
            }
            if (!route.pingPong) break;
            dir = -dir;
        }
        timer = 0f;
    }

    private int NextIndex(PatrolRoute route, int i)
    {
        int n = route.waypoints.Length;
        if (n <= 1) return 0;
        if (!route.pingPong) return (i + 1) % n;

        int next = i + dir;
        if (next < 0 || next >= n) { dir = -dir; next = i + dir; }
        return Mathf.Clamp(next, 0, n - 1);
    }

    /// <summary>เดินไปจุดนี้ได้เฉพาะเมื่อมีทางไปถึงจริง (ไม่ใช่ทางขาดครึ่งทาง)</summary>
    private bool TryGoTo(PTSDMonsterAI ai, int index)
    {
        Transform wp = ai.assignedRoute.waypoints[index];
        if (wp == null) return false;
        if (!NavMesh.SamplePosition(wp.position, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)) return false;
        if (!ai.Agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete) return false;
        ai.Agent.SetPath(path);
        return true;
    }

    public void ExitState(PTSDMonsterAI ai) { }
}
