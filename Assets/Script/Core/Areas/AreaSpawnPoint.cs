using UnityEngine;

/// <summary>
/// [2026-12-14] จุดเกิดตอนย้ายพื้นที่ — วางที่ปลายบันได/หน้าประตูของแต่ละพื้นที่
/// ตั้ง Scene Id (ชื่อเรียก) ให้ไม่ซ้ำทั้งเกม เช่น Basement_FromHouse · House_FromBasement
/// ผู้เล่นเกิดตรงจุดนี้ (วงกลมสีฟ้าในหน้าต่าง Scene) — วางบนพื้น ห้ามจมพื้น
/// </summary>
public class AreaSpawnPoint : SceneIdentified<AreaSpawnPoint>
{
    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.9f);
        Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.1f, 0.4f);
        Gizmos.DrawLine(transform.position, transform.position + Vector3.up * 2f);
    }
}
