using UnityEngine;

/// <summary>
/// [2026-12-14] บันได/ประตูเปลี่ยนพื้นที่ — เดินไปใกล้แล้วกดปุ่มโต้ตอบ → ย้ายไปพื้นที่ปลายทาง
///
/// วิธีวาง: ใส่ที่บันได (ต้องมี Collider ติ๊ก Is Trigger เป็นระยะกด)
///   Target Area = ชื่อซีนปลายทาง (เช่น Basement) · เว้นว่าง = กลับซีนหลัก (ปิดพื้นที่ที่ซ้อนอยู่)
///   Spawn Id    = Scene Id ของ AreaSpawnPoint ปลายทาง
///   Prompt Label Key (ช่องด้านบน) = PROMPT_STAIRS_DOWN "ลงบันได" / PROMPT_STAIRS_UP "ขึ้นบันได"
/// อยากให้เดินชนแล้วไปเลย (ไม่ต้องกด) → ใช้ StoryTriggerZone + คำสั่ง "พื้นที่/ย้ายไปพื้นที่" แทน
/// </summary>
public class AreaPortal : StoryInteractableBase
{
    [Header("ปลายทาง")]
    [Tooltip("ชื่อซีนพื้นที่ปลายทาง (ต้องอยู่ใน Build Settings) · เว้นว่าง = กลับซีนหลัก")]
    [SerializeField] private string targetArea;
    [Tooltip("Scene Id ของ AreaSpawnPoint ที่ปลายทาง")]
    [SerializeField] private string spawnId;

    protected override bool IsInteractable()
    {
        IAreaService areas = ServiceLocator.GetOptional<IAreaService>();
        return areas != null && !areas.IsBusy;
    }

    protected override void OnInteract(StoryContext ctx)
    {
        IAreaService areas = ServiceLocator.GetOptional<IAreaService>();
        if (areas == null)
        {
            Debug.LogWarning($"[AreaPortal] '{name}' ไม่มี AreaService ในซีน — ใส่ AreaService ที่ [CORE_SERVICES]", this);
            return;
        }
        areas.TravelTo(targetArea, spawnId);
    }

    protected override void Awake()
    {
        base.Awake();
        if (string.IsNullOrEmpty(spawnId))
            Debug.LogWarning($"[AreaPortal] '{name}' ยังไม่ได้ใส่ Spawn Id — กดแล้วจะไม่ย้าย", this);
    }
}
