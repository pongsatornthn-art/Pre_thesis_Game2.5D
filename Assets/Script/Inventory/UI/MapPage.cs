using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// หน้าแผนที่ในสมุด (งานข้อ 4) — กด M เปิด · ESC / M ปิด (สมุดจัดการให้)
/// มีแผนที่แล้ว (ธง Flag_MansionMapTaken หรือมีไอเทมแผนที่ในกระเป๋า) = โชว์รูปผังบ้าน
/// ยังไม่มี = โชว์ข้อความ "ยังไม่มีแผนที่"
/// รูปตอนนี้ = ผังพิมพ์เขียวที่วาดจากผนังในซีน (Art/UI/Map/MansionMap.png) — มีรูปจริงแล้วลากใส่ช่อง Map Image แทนได้เลย
/// [Claude 2026-11-11]
/// </summary>
public class MapPage : JournalPage
{
    [Header("Map")]
    [Tooltip("รูปแผนที่")]
    [SerializeField] private Image mapImage;
    [Tooltip("ข้อความตอนยังไม่มีแผนที่ (ใส่ LocalizedText key MAP_NONE)")]
    [SerializeField] private GameObject noMapMessage;

    [Header("มีแผนที่เมื่อ (อย่างใดอย่างหนึ่ง)")]
    [SerializeField] private StoryFlagId hasMapFlag;
    [SerializeField] private ItemData mapItem;

    private void Reset()
    {
        // ค่าเริ่มต้นใน Inspector: PageId = "map", ShortcutKey = M (เหมือนวิธีของ QuestPage)
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        typeof(JournalPage).GetField("pageId", bf)?.SetValue(this, "map");
        typeof(JournalPage).GetField("shortcutKey", bf)?.SetValue(this, KeyCode.M);
    }

    [Header("กรอบห้องตามเควส (2026-12-18)")]
    [Tooltip("กรอบห้องบนแผนที่ (เว้นว่าง = หา MapRoomMarker ใต้หน้านี้เอง)")]
    [SerializeField] private MapRoomMarker[] roomMarkers;

    public override void Refresh()
    {
        bool has = HasMap();
        if (mapImage != null) mapImage.gameObject.SetActive(has);
        if (noMapMessage != null) noMapMessage.SetActive(!has);
        RefreshRoomMarkers(has);
    }

    /// <summary>ห้องที่มีเป้าหมายเควสยังไม่เสร็จ (เควสกำลังทำ + ข้อนั้นโชว์ในสมุดแล้ว) = ขึ้นกรอบ</summary>
    private void RefreshRoomMarkers(bool hasMap)
    {
        if (roomMarkers == null || roomMarkers.Length == 0) roomMarkers = GetComponentsInChildren<MapRoomMarker>(true);
        if (roomMarkers.Length == 0) return;

        foreach (MapRoomMarker m in roomMarkers) if (m != null) m.SetShown(false);
        if (!hasMap) return;

        IQuestService quests = ServiceLocator.GetOptional<IQuestService>();
        IReadOnlyList<QuestData> journal = quests?.Journal;
        if (journal == null) return;

        foreach (QuestData q in journal)
        {
            if (q == null || q.objectives == null || quests.GetState(q) != QuestState.Active) continue;
            foreach (QuestObjective obj in q.objectives)
            {
                if (obj == null || string.IsNullOrEmpty(obj.mapRoomId)) continue;
                if (quests.IsObjectiveDone(q, obj) || !quests.IsObjectiveVisible(q, obj)) continue;

                // หลายห้องคั่นด้วย , ได้ เช่น "Kitchen, Library"
                foreach (string room in obj.mapRoomId.Split(','))
                {
                    if (string.IsNullOrWhiteSpace(room)) continue;
                    bool found = false;
                    foreach (MapRoomMarker m in roomMarkers)
                        if (m != null && m.Matches(room)) { m.SetShown(true); found = true; }
                    if (!found)
                        Debug.LogWarning($"[MapPage] เควส '{q.name}' ชี้ห้อง '{room.Trim()}' แต่บนแผนที่ไม่มีกรอบห้องชื่อนี้ (MapRoomMarker ช่อง Room Id)", this);
                }
            }
        }
    }

    private bool HasMap()
    {
        IStoryFlags flags = ServiceLocator.GetOptional<IStoryFlags>();
        if (hasMapFlag != null && flags != null && flags.Has(hasMapFlag)) return true;
        if (mapItem != null && Inventory.Instance != null && Inventory.Instance.GetItemCount(mapItem) > 0) return true;
        return false;
    }
}
