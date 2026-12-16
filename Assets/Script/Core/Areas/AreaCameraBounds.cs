using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// [2026-12-14] ขอบเขตกล้องของพื้นที่ — กล่องที่กล้องผู้เล่นห้ามออกนอก (เหมือน CameraBounds ของบ้าน)
/// วางในซีนพื้นที่ 1 ตัว · ย้ายเข้าพื้นที่นี้ → AreaService เปลี่ยนตัวจำกัดกล้อง (CinemachineConfiner3D) มาใช้กล่องนี้
/// กลับซีนหลัก → คืนกล่องเดิมของบ้าน
/// ไม่มีตัวนี้ในพื้นที่ = กล้องติดขอบบ้าน (เคยเจอ 2026-12-14: ลงใต้ดินแล้วจอค้างที่ห้องสนุ้ก)
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class AreaCameraBounds : MonoBehaviour
{
    private static readonly List<AreaCameraBounds> all = new List<AreaCameraBounds>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetList() => all.Clear();

    public Collider Volume => GetComponent<BoxCollider>();

    private void Reset()
    {
        GetComponent<BoxCollider>().isTrigger = true;
        gameObject.layer = 2;   // Ignore Raycast — เหมือน CameraBounds ของบ้าน
    }

    private void OnEnable() { if (!all.Contains(this)) all.Add(this); }
    private void OnDisable() => all.Remove(this);

    /// <summary>กล่องของซีนนี้ (ไม่มี = null)</summary>
    public static AreaCameraBounds FindInScene(UnityEngine.SceneManagement.Scene scene)
    {
        foreach (AreaCameraBounds b in all) if (b != null && b.gameObject.scene == scene) return b;
        return null;
    }

    private void OnDrawGizmosSelected()
    {
        BoxCollider box = GetComponent<BoxCollider>();
        if (box == null) return;
        Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.8f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(box.center, box.size);
    }
}
