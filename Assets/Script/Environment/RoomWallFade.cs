using UnityEngine;
using UnityEngine.Rendering;
using System.Collections.Generic;

/// <summary>
/// ซ่อนกำแพงฝั่งกล้องเมื่อผู้เล่นเข้า Trigger
/// [2026-11-30] เดิมใช้ renderer.enabled = false → กำแพงหายไปทั้ง "ภาพ" และ "เงา"
///   ไฟโถงเลยส่องทะลุไปโดนของในห้องข้างๆ (เตียงห้องแม่บ้านสว่างวูบๆ ตอนเดินในโถง)
///   ตอนนี้ใช้ ShadowsOnly แทน = มองไม่เห็นกำแพง แต่กำแพงยังบังแสงเหมือนเดิม
/// </summary>
public class RoomWallFade : MonoBehaviour
{
    [Header("ใส่ชิ้นส่วนกำแพงทั้งหมดที่อยากให้ปิดตา (ซ่อนไปเลย)")]
    public List<MeshRenderer> wallsToHide;

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player")) return;
        foreach (MeshRenderer wall in wallsToHide)
            WallShadowKeeper.Hide(wall);   // ซ่อนภาพ แต่ยังทำเงา
    }

    private void OnTriggerExit(Collider other)
    {
        if (!other.CompareTag("Player")) return;
        foreach (MeshRenderer wall in wallsToHide)
            WallShadowKeeper.Show(wall);
    }
}

/// <summary>ซ่อน/โชว์กำแพงแบบ "ยังบังแสง" — ใช้ร่วมกันหลายสคริปต์ · นับจำนวนคนสั่งซ่อน กันโถงกับห้องแย่งกัน</summary>
public static class WallShadowKeeper
{
    private static readonly Dictionary<Renderer, ShadowCastingMode> original = new Dictionary<Renderer, ShadowCastingMode>();
    private static readonly Dictionary<Renderer, int> hideCount = new Dictionary<Renderer, int>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() { original.Clear(); hideCount.Clear(); }

    public static void Hide(Renderer r)
    {
        if (r == null) return;
        hideCount.TryGetValue(r, out int n);
        if (n == 0)
        {
            ShadowCastingMode m = r.shadowCastingMode;
            original[r] = m == ShadowCastingMode.ShadowsOnly ? ShadowCastingMode.On : m;
            // กำแพงที่เดิมไม่ทำเงาก็ซ่อนแบบเดิม (ปิด renderer)
            if (original[r] == ShadowCastingMode.Off) r.enabled = false;
            else { r.enabled = true; r.shadowCastingMode = ShadowCastingMode.ShadowsOnly; }
        }
        hideCount[r] = n + 1;
    }

    public static void Show(Renderer r)
    {
        if (r == null) return;
        hideCount.TryGetValue(r, out int n);
        n = Mathf.Max(0, n - 1);
        hideCount[r] = n;
        if (n > 0) return;   // ยังมี Trigger อื่นสั่งซ่อนอยู่
        if (original.TryGetValue(r, out ShadowCastingMode m)) r.shadowCastingMode = m;
        r.enabled = true;
    }

    /// <summary>ตอนนี้มี Trigger สั่งซ่อนกำแพงนี้อยู่ไหม (HiddenGeometryReveal ใช้ตอนคืนค่าหลังออกมุมปริศนา)</summary>
    public static bool IsHidden(Renderer r) => r != null && hideCount.TryGetValue(r, out int n) && n > 0;

    /// <summary>โหมดเงาเดิมของกำแพง (ก่อนถูกซ่อน)</summary>
    public static ShadowCastingMode OriginalMode(Renderer r, ShadowCastingMode fallback) =>
        r != null && original.TryGetValue(r, out ShadowCastingMode m) ? m : fallback;

    /// <summary>บังคับโชว์ (ล้างตัวนับ) — ใช้ตอนเฟดกลับมาทึบ</summary>
    public static void ForceShow(Renderer r)
    {
        if (r == null) return;
        hideCount[r] = 0;
        if (original.TryGetValue(r, out ShadowCastingMode m)) r.shadowCastingMode = m;
        r.enabled = true;
    }
}
