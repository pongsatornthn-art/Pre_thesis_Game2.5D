using System.Collections.Generic;
using System.Reflection;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// หน้าเควสในสมุดบันทึก (หน้าที่ 4 ของสมุด · ปุ่มลัด 'J')
/// สืบทอดจาก JournalPage เพื่อให้ JournalController สลับแท็บได้อัตโนมัติตามหลัก OCP
///
/// [2026-11-29] ทำใหม่เป็น "รายการ + รายละเอียด" (สไตล์ไฟล์ใน Resident Evil):
///   หน้าซ้าย = เควสที่ทำอยู่ก่อน → หัวข้อ "เสร็จแล้ว" → เควสที่จบแล้ว (ขีดฆ่า/จาง)
///   หน้ากลาง = ชื่อเควส + คำอธิบาย (descriptionKey)
///   หน้าขวา  = เป้าหมาย [ ] / [x] ขีดฆ่าเมื่อทำแล้ว + ตัวนับ (1/2) · ข้อที่ซ่อนอยู่ไม่โชว์
/// เปิดหน้า = เลือกเควสที่ทำอยู่ล่าสุดให้เลย · ชี้/คลิก/W S/ลูกศร = เลือก · อัปเดตสดตาม event เควส
/// </summary>
public class QuestPage : JournalPage
{
    [Header("หน้าซ้าย — รายการเควส")]
    [Tooltip("Content ของ ScrollRect (ควรมี Vertical Layout Group + Content Size Fitter)")]
    [SerializeField] private Transform listContainer;
    [SerializeField] private ScrollRect listScroll;
    [SerializeField] private JournalListRow entryPrefab;
    [Tooltip("key หัวข้อกลุ่มเควสที่จบแล้ว")]
    [SerializeField] private string completedHeaderKey = "JQUEST_COMPLETED";

    [Header("หน้ากลาง/ขวา — รายละเอียด")]
    [Tooltip("ก้อนรายละเอียดทั้งหมด (ซ่อนตอนยังไม่มีอะไรให้เลือก)")]
    [SerializeField] private GameObject[] detailParts = new GameObject[0];
    [SerializeField] private TMP_Text detailTitle;
    [SerializeField] private TMP_Text detailDescription;
    [SerializeField] private TMP_Text objectivesText;

    [Header("กรณีไม่มีเควส")]
    [SerializeField] private GameObject emptyMessage;
    [SerializeField] private TMP_Text emptyMessageText;

    private readonly List<JournalListRow> rows = new List<JournalListRow>();
    private readonly List<QuestData> rowData = new List<QuestData>();   // null = แถวหัวข้อ
    private IQuestService questService;
    private ILocalizationService locService;
    private QuestData selected;
    private bool isOpen;

    private void Reset()
    {
        // ตั้งค่าเริ่มต้นของหน้านี้ใน Inspector อัตโนมัติ (PageId = "quest", ShortcutKey = J — M ย้ายไปเปิดแผนที่ 2026-11-11)
        FieldInfo idField = typeof(JournalPage).GetField("pageId", BindingFlags.NonPublic | BindingFlags.Instance);
        idField?.SetValue(this, "quest");

        FieldInfo keyField = typeof(JournalPage).GetField("shortcutKey", BindingFlags.NonPublic | BindingFlags.Instance);
        keyField?.SetValue(this, KeyCode.J);
    }

    private void OnEnable()
    {
        questService = ServiceLocator.GetOptional<IQuestService>();
        if (questService != null) questService.OnChanged += Refresh;

        locService = ServiceLocator.GetOptional<ILocalizationService>();
        if (locService != null) locService.OnLanguageChanged += Refresh;
    }

    private void OnDisable()
    {
        if (questService != null) questService.OnChanged -= Refresh;
        if (locService != null) locService.OnLanguageChanged -= Refresh;
    }

    public override void Show()
    {
        isOpen = true;
        selected = null;   // เปิดสมุดใหม่ = เลือกเควสที่ทำอยู่ล่าสุดเสมอ
        base.Show();
    }

    public override void Hide()
    {
        isOpen = false;
        base.Hide();
    }

    public override void HideImmediate()
    {
        isOpen = false;
        base.HideImmediate();
    }

    private void Update()
    {
        if (!isOpen) return;
        if (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow)) MoveSelection(-1);
        else if (Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow)) MoveSelection(1);
    }

    public override void Refresh()
    {
        if (questService == null) questService = ServiceLocator.GetOptional<IQuestService>();
        if (locService == null) locService = ServiceLocator.GetOptional<ILocalizationService>();

        ClearRows();

        IReadOnlyList<QuestData> journal = questService?.Journal;
        bool hasAny = journal != null && journal.Count > 0;

        if (emptyMessage != null) emptyMessage.SetActive(!hasAny);
        if (!hasAny)
        {
            if (emptyMessageText != null && locService != null)
            {
                emptyMessageText.text = locService.GetText("QUEST_EMPTY");
                emptyMessageText.font = locService.GetFont(FontCategory.Default);
            }
            selected = null;
            ApplySelection();
            return;
        }

        List<QuestData> active = new List<QuestData>();
        List<QuestData> done = new List<QuestData>();
        for (int i = 0; i < journal.Count; i++)
        {
            QuestData q = journal[i];
            if (q == null) continue;
            (questService.GetState(q) == QuestState.Completed ? done : active).Add(q);
        }

        if (entryPrefab != null && listContainer != null)
        {
            foreach (QuestData q in active) AddQuestRow(q, JournalListRow.RowStyle.Normal);
            if (done.Count > 0)
            {
                JournalListRow header = Instantiate(entryPrefab, listContainer);
                header.Setup(GetText(completedHeaderKey), JournalListRow.RowStyle.Header, false, null);
                rows.Add(header);
                rowData.Add(null);
                foreach (QuestData q in done) AddQuestRow(q, JournalListRow.RowStyle.Done);
            }
        }

        // ที่เลือกไว้หายไป/ยังไม่เลือก → เควสที่ทำอยู่ล่าสุด (ไม่มี = เควสที่จบล่าสุด)
        if (selected == null || !rowData.Contains(selected))
        {
            if (active.Count > 0) selected = active[active.Count - 1];
            else if (done.Count > 0) selected = done[done.Count - 1];
            else selected = null;
        }
        ApplySelection();
    }

    private void AddQuestRow(QuestData quest, JournalListRow.RowStyle style)
    {
        QuestData q = quest;   // กัน closure จับตัวแปรวน
        JournalListRow row = Instantiate(entryPrefab, listContainer);
        row.Setup(GetText(q.titleKey), style, false, () => Select(q));
        rows.Add(row);
        rowData.Add(q);
    }

    private void Select(QuestData quest)
    {
        if (quest == null) return;
        selected = quest;
        ApplySelection();
    }

    private void MoveSelection(int dir)
    {
        int cur = selected != null ? rowData.IndexOf(selected) : -1;
        for (int i = cur + dir; i >= 0 && i < rowData.Count; i += dir)
        {
            if (rowData[i] == null) continue;   // ข้ามแถวหัวข้อ
            ServiceLocator.GetOptional<IAudioService>()?.PlayMenuSound(MenuSoundType.Hover);
            Select(rowData[i]);
            JournalListRow.EnsureVisible(listScroll, rows[i].transform as RectTransform);
            return;
        }
    }

    private void ApplySelection()
    {
        for (int i = 0; i < rows.Count; i++)
            if (rows[i] != null) rows[i].SetSelected(rowData[i] != null && rowData[i] == selected);

        bool has = selected != null && questService != null;
        foreach (GameObject go in detailParts) if (go != null) go.SetActive(has);
        if (!has) return;

        if (detailTitle != null)
        {
            detailTitle.text = GetText(selected.titleKey);
            if (locService != null) detailTitle.font = locService.GetFont(FontCategory.Header);
        }
        if (detailDescription != null)
        {
            detailDescription.text = GetText(selected.descriptionKey);
            if (locService != null) detailDescription.font = locService.GetFont(FontCategory.Default);
        }
        if (objectivesText != null)
        {
            objectivesText.text = BuildObjectives(selected);
            if (locService != null) objectivesText.font = locService.GetFont(FontCategory.Default);
        }
    }

    private string BuildObjectives(QuestData quest)
    {
        StringBuilder sb = new StringBuilder();
        if (quest.objectives == null) return string.Empty;

        for (int j = 0; j < quest.objectives.Count; j++)
        {
            QuestObjective obj = quest.objectives[j];
            if (obj == null || !questService.IsObjectiveVisible(quest, obj)) continue;

            string text = GetText(obj.descriptionKey);
            if (string.IsNullOrEmpty(text)) continue;   // เป้าหมายที่ยังไม่ได้ใส่ข้อความ — ไม่โชว์แถวว่าง
            if (questService.TryGetObjectiveProgress(quest, obj, out int current, out int target) && target > 1)
                text += $" ({current}/{target})";

            if (sb.Length > 0) sb.Append("\n");
            if (questService.IsObjectiveDone(quest, obj))
                sb.Append("<color=#4D3A2A99>[x] <s>").Append(text).Append("</s></color>");
            else
                sb.Append("[ ] ").Append(text);
        }
        return sb.ToString();
    }

    private string GetText(string key)
    {
        if (string.IsNullOrEmpty(key)) return string.Empty;
        return locService != null ? locService.GetText(key) : key;
    }

    private void ClearRows()
    {
        for (int i = 0; i < rows.Count; i++)
            if (rows[i] != null) Destroy(rows[i].gameObject);
        rows.Clear();
        rowData.Clear();
    }
}
