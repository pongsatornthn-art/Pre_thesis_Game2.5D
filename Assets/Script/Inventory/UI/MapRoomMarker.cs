using UnityEngine;

/// <summary>
/// [2026-12-18 นา] กรอบห้องบนหน้าแผนที่ — โผล่+กระพริบเมื่อมีเป้าหมายเควสที่ยังไม่เสร็จในห้องนี้
///
/// วิธีใช้: วาง UI (Image กรอบ/ไอคอนเควส) ทับห้องบนรูปแผนที่ ใต้ MapImage
///   แปะสคริปต์นี้ · ใส่ Room Id (เช่น Kitchen) ให้ตรงกับช่อง Map Room Id ในเป้าหมายเควส
///   MapPage เปิด/ปิดให้เอง (ตอนเริ่มซ่อนไว้)
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public class MapRoomMarker : MonoBehaviour
{
    [Tooltip("ชื่อห้อง — ต้องตรงกับช่อง Map Room Id ในเป้าหมายเควส (ตัวพิมพ์เล็ก/ใหญ่ไม่สน)")]
    public string roomId;

    [Header("กระพริบ")]
    [Tooltip("ความเร็วกระพริบ (รอบ/วินาที · 0 = ไม่กระพริบ)")]
    [Min(0f)] public float pulseSpeed = 1.2f;
    [Tooltip("จางสุดเหลือเท่าไหร่ (0–1)")]
    [Range(0f, 1f)] public float pulseMinAlpha = 0.35f;

    private CanvasGroup group;

    public bool Matches(string id) => !string.IsNullOrEmpty(roomId) && string.Equals(roomId.Trim(), id?.Trim(), System.StringComparison.OrdinalIgnoreCase);

    public void SetShown(bool on)
    {
        if (gameObject.activeSelf != on) gameObject.SetActive(on);
    }

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
    }

    private void Update()
    {
        if (pulseSpeed <= 0f) { group.alpha = 1f; return; }
        // ใช้เวลาจริง — สมุดเปิดอยู่เกมอาจหยุดเวลา
        float t = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * pulseSpeed * Mathf.PI * 2f);
        group.alpha = Mathf.Lerp(pulseMinAlpha, 1f, t);
    }
}
