/// <summary>
/// ตัวกั้นปุ่มลัดเกม — จุดเดียวที่บอกว่า "ตอนนี้ห้ามกดปุ่มเล่นเกม" (สมุด I/J/K/M/N · ฮอตบาร์ 1-4 · F เก็บของ · ปุ่มลัด PTSD)
/// ใช้ตอน: นั่งโต๊ะมุมมองบุคคลที่หนึ่ง (RadioMiniGameManager) / หน้าเลือกช่องเซฟ-โหลดเปิดอยู่
/// บัคเดิม: นั่งโต๊ะแล้วกด I → สมุดเปิดเบื้องหลัง (มองไม่เห็นเพราะโต๊ะซ่อน UI) → เกมหยุด กล้องหมุนไม่ได้
/// เพิ่มเงื่อนไขใหม่ที่นี่ที่เดียว ระบบที่เช็คอยู่แล้วได้ผลทันที
/// [Claude 2026-11-11]
/// </summary>
public static class GameplayInputGate
{
    public static bool Blocked => RadioMiniGameManager.IsActive || SaveSlotPickerUI.IsOpen
                                  || MinigameBase.AnyRunning || SafeMinigame.AnyActive || PTSDMinigameController.AnyActive
                                    || HidingSpot.IsPlayerHidden        // แอบอยู่ในตู้/ใต้โต๊ะ = ห้ามเปิดสมุด/ฮอตบาร์/ยิง/ตี
                                    || DoorBarricadeStruggle.AnyActive // [ข้อ 1] ยันประตูอยู่ = ห้ามเปิดสมุด/ฮอตบาร์
                                    || MinionGrabStruggle.AnyActive    // [2026-11-21] โดนมินเนียนตะครุบ = คลิกซ้ายใช้สะบัด ไม่ใช่ยิง/ตี
                                    || WhisperJumpscareUI.AnyActive    // Boss_02 Whisper กำลังเล่นคัตซีน Jumpscare ปิดฉาก
                                    || AreaService.IsTraveling         // [2026-12-14] กำลังย้ายพื้นที่ (จอมืด) = ห้ามเปิดสมุด/ยิง
                                    || (TutorialCardPresenter.AnyOpen && !JournalController.IsAnyOpen);   // [2026-11-28] การ์ดคำสอนเด้งกลางเกม = ห้ามเปิดสมุด/ฮอตบาร์ (เปิดดูซ้ำจากในสมุดไม่นับ ไม่งั้นสมุดปิดไม่ได้)
}
