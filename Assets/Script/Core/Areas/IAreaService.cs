using System.Collections;
using System.Collections.Generic;

/// <summary>
/// [2026-12-14] บริการ "พื้นที่" — ซ้อนซีนพื้นที่ (ใต้ดิน / ชั้น 2 ...) บนซีนหลักที่เปิดค้างไว้ตลอด
///   ซีนหลัก = ผู้เล่น กล้อง UI [CORE_SERVICES] เซฟ เควส PTSD (ไม่เคยปิด → ของติดตัวไม่หาย)
///   ซีนพื้นที่ = ผนัง เฟอร์นิเจอร์ ไฟ มอน ของพื้นที่นั้น · โหลดซ้อนเข้ามาเมื่อต้องใช้ ปิดเมื่อออก
/// ชื่อพื้นที่ = ชื่อซีน (ต้องอยู่ใน Build Settings) · "" = ไม่มีพื้นที่ซ้อน (อยู่ในซีนหลักอย่างเดียว)
/// </summary>
public interface IAreaService
{
    /// <summary>พื้นที่ที่ซ้อนอยู่ตอนนี้ ("" = อยู่ในซีนหลัก)</summary>
    string CurrentArea { get; }

    /// <summary>กำลังย้ายพื้นที่อยู่ (จอมืด / กำลังโหลด)</summary>
    bool IsBusy { get; }

    /// <summary>ย้ายไปได้ตอนนี้ไหม (ไม่ได้กำลังย้าย · ไม่อยู่ในโลก PTSD)</summary>
    bool CanTravel { get; }

    /// <summary>
    /// ย้ายผู้เล่นไปพื้นที่ area ที่จุดเกิด spawnId (AreaSpawnPoint) — จอมืด → โหลด → ย้าย → ปิดพื้นที่เก่า → จอสว่าง
    /// ทำงานบนตัวบริการเอง (ของที่สั่งอยู่ในพื้นที่ที่จะถูกปิดก็ไม่ทำให้ค้างกลางทาง) · รอจบด้วยการเช็ค IsBusy
    /// </summary>
    bool TravelTo(string area, string spawnId);

    // ───── ใช้โดย SaveManager เท่านั้น ─────

    /// <summary>เติมความจำของของในพื้นที่ที่ปิดอยู่ลงรายการเซฟ (ข้าม uuid ที่มีในรายการแล้ว)</summary>
    void AppendUnloadedStates(List<EntitySaveData> entities);

    /// <summary>โหลดเซฟเสร็จ → จำค่าของทุกชิ้นไว้ คืนให้ตอนพื้นที่นั้นโหลดเข้ามาทีหลัง</summary>
    void SeedStates(List<EntitySaveData> entities);

    /// <summary>ตอนโหลดเซฟ: เปิดพื้นที่ที่เซฟไว้ (ไม่มีจอมืด ไม่คืนค่า — SaveManager คืนค่าเองทีเดียวทั้งหมด)</summary>
    IEnumerator LoadAreaForRestore(string area);
}

/// <summary>พื้นที่โหลดเข้ามาแล้ว (ทุกชิ้น Awake/Start + คืนความจำครบแล้ว)</summary>
public readonly struct AreaLoadedEvent
{
    public readonly string Area;
    public AreaLoadedEvent(string area) { Area = area; }
}

/// <summary>พื้นที่กำลังจะถูกปิด (ยังอยู่ครบ — จำค่าเสร็จแล้ว)</summary>
public readonly struct AreaUnloadingEvent
{
    public readonly string Area;
    public AreaUnloadingEvent(string area) { Area = area; }
}

/// <summary>ย้ายพื้นที่เสร็จ ผู้เล่นอยู่ที่ใหม่ จอกำลังสว่างขึ้น</summary>
public readonly struct AreaChangedEvent
{
    public readonly string From;
    public readonly string To;
    public AreaChangedEvent(string from, string to) { From = from; To = to; }
}
