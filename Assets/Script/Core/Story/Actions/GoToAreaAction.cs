using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// [2026-12-14] คำสั่งในฉาก: ย้ายผู้เล่นไปพื้นที่อื่น (จอมืด → โหลด → ย้าย → จอสว่าง) แล้วค่อยทำคำสั่งถัดไป
/// ใช้กับ StoryTriggerZone (เดินชนแล้วไป) หรือคัทซีนที่พาผู้เล่นไปที่ใหม่
/// ย้ายไม่ได้ (อยู่ใน PTSD / ไม่มีซีน / ไม่มีจุดเกิด) = ฉากเล่นต่อตามปกติ ไม่ค้าง
/// </summary>
[Serializable, PickerName("พื้นที่/ย้ายไปพื้นที่")]
public class GoToAreaAction : IStoryAction
{
    [Tooltip("ชื่อซีนพื้นที่ปลายทาง (ต้องอยู่ใน Build Settings) · เว้นว่าง = กลับซีนหลัก")]
    public string area;
    [Tooltip("Scene Id ของ AreaSpawnPoint ที่ปลายทาง")]
    public string spawnId;

    public IEnumerator Execute(StoryContext ctx)
    {
        IAreaService areas = ServiceLocator.GetOptional<IAreaService>();
        if (areas == null)
        {
            Debug.LogWarning("[GoToAreaAction] ไม่มี AreaService ในซีน — ข้ามคำสั่งนี้");
            yield break;
        }

        if (!areas.TravelTo(area, spawnId)) yield break;
        while (areas.IsBusy) yield return null;
    }
}
