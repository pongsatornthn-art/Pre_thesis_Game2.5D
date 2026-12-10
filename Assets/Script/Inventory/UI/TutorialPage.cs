using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// [Claude 2026-11-28] หน้า "Tutorials" ในสมุด · [2026-11-29] ทำใหม่เป็น "รายการ + รายละเอียด" (สไตล์ไฟล์ใน Resident Evil)
///   หน้าซ้าย  = หัวข้อ + ตัวนับ (เห็นแล้ว/ทั้งหมด) + รายการคำสอนทุกเรื่องตามลำดับ Catalog
///               ยังไม่เคยเห็น = "? ? ?" (กดไม่ได้) · เห็นแล้วแต่ยังไม่เปิดดูในสมุด = จุดแดง
///   หน้ากลาง  = ชื่อ + ภาพนิ่ง (ภาพของหน้าแรกในคำสอน ถ้ามี)
///   หน้าขวา   = ข้อความเป็นข้อ ๆ + ปุ่ม "ดูคลิป" (เปิดการ์ดเดิมผ่าน ITutorialService.Replay)
/// ชี้เมาส์/W S/ลูกศร = เลือก · คลิกแถว/Enter = ดูคลิป · Esc ระหว่างการ์ดเปิด = ปิดแค่การ์ด
/// ลากใส่ช่อง Pages ของ JournalController ได้เลย (ไม่ต้องแก้ JournalController)
/// </summary>
public class TutorialPage : JournalPage
{
    [Header("หน้าซ้าย — รายการ")]
    [Tooltip("Content ของ ScrollRect (ควรมี Vertical Layout Group + Content Size Fitter)")]
    [SerializeField] private Transform listContainer;
    [SerializeField] private ScrollRect listScroll;
    [SerializeField] private JournalListRow entryPrefab;
    [Tooltip("ตัวนับ เห็นแล้ว/ทั้งหมด")]
    [SerializeField] private TMP_Text counterText;

    [Header("หน้ากลาง/ขวา — รายละเอียด")]
    [Tooltip("ก้อนรายละเอียดทั้งหมด (ซ่อนตอนยังไม่มีอะไรให้เลือก)")]
    [SerializeField] private GameObject[] detailParts = new GameObject[0];
    [SerializeField] private TMP_Text detailTitle;
    [SerializeField] private Image detailImage;
    [SerializeField] private TMP_Text detailBody;
    [SerializeField] private Button watchButton;

    [Header("ข้อความตอนยังไม่เคยเห็นคำสอนเลย")]
    [SerializeField] private GameObject emptyMessage;

    [SerializeField] private string lockedLabel = "? ? ?";

    private readonly List<JournalListRow> rows = new List<JournalListRow>();
    private readonly List<TutorialData> rowData = new List<TutorialData>();   // null = แถวที่ยังไม่เห็น
    private readonly HashSet<string> opened = new HashSet<string>();
    private ITutorialService service;
    private ILocalizationService locService;
    private TutorialData selected;
    private bool isOpen;

    private void Awake()
    {
        if (watchButton != null) watchButton.onClick.AddListener(WatchSelected);
    }

    private void OnEnable()
    {
        service = ServiceLocator.GetOptional<ITutorialService>();
        if (service != null) service.OnChanged += Refresh;

        locService = ServiceLocator.GetOptional<ILocalizationService>();
        if (locService != null) locService.OnLanguageChanged += Refresh;
    }

    private void OnDisable()
    {
        if (service != null) service.OnChanged -= Refresh;
        if (locService != null) locService.OnLanguageChanged -= Refresh;
    }

    public override void Show()
    {
        isOpen = true;
        base.Show();
    }

    public override void Hide()
    {
        isOpen = false;
        base.Hide();
        service?.CloseCurrent();
    }

    public override void HideImmediate()
    {
        isOpen = false;
        base.HideImmediate();
        service?.CloseCurrent();
    }

    /// <summary>Esc: การ์ดเปิดอยู่ → ปิดแค่การ์ด</summary>
    public override bool HandleBack()
    {
        if (service == null || !service.IsShowing) return false;
        service.CloseCurrent();
        return true;
    }

    private void Update()
    {
        if (!isOpen || service == null || service.IsShowing) return;

        if (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow)) MoveSelection(-1);
        else if (Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow)) MoveSelection(1);
        else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) WatchSelected();
    }

    public override void Refresh()
    {
        if (service == null)
        {
            service = ServiceLocator.GetOptional<ITutorialService>();
            if (service != null && isActiveAndEnabled) service.OnChanged += Refresh;
        }
        if (locService == null) locService = ServiceLocator.GetOptional<ILocalizationService>();

        LoadOpened();
        ClearRows();

        IReadOnlyList<TutorialData> catalog = service?.CatalogForJournal;
        int total = catalog != null ? catalog.Count : 0;
        int seenCount = 0;

        if (catalog != null && entryPrefab != null && listContainer != null)
        {
            foreach (TutorialData t in catalog)
            {
                TutorialData tut = t;   // กัน closure จับตัวแปรวน
                bool seen = service.HasSeen(tut);
                if (seen) seenCount++;
                JournalListRow row = Instantiate(entryPrefab, listContainer);
                if (seen)
                    row.Setup(tut.Title, JournalListRow.RowStyle.Normal, !opened.Contains(tut.tutorialId),
                        () => OnRowClicked(tut), () => Select(tut, true));
                else
                    row.Setup(lockedLabel, JournalListRow.RowStyle.Locked, false, null);
                rows.Add(row);
                rowData.Add(seen ? tut : null);
            }
        }

        if (counterText != null)
        {
            counterText.text = seenCount + " / " + total;
            if (locService != null) counterText.font = locService.GetFont(FontCategory.Default);
        }

        // ที่เลือกไว้หายไป/ยังไม่เห็น → เลือกอันแรกที่เห็นแล้ว (ไม่นับว่าเปิดดูเอง = จุดแดงยังอยู่)
        if (selected == null || !rowData.Contains(selected))
            selected = rowData.Find(d => d != null);

        if (emptyMessage != null) emptyMessage.SetActive(selected == null);
        ApplySelection();
    }

    private void OnRowClicked(TutorialData tut)
    {
        Select(tut, true);
        WatchSelected();
    }

    /// <param name="byUser">เลือกด้วยมือผู้เล่น (ชี้/คลิก/ลูกศร) = นับว่าเปิดดูแล้ว → จุดแดงหาย</param>
    private void Select(TutorialData tut, bool byUser)
    {
        if (tut == null) return;
        selected = tut;
        if (byUser) MarkOpened(tut);
        ApplySelection();
    }

    private void MoveSelection(int dir)
    {
        int cur = selected != null ? rowData.IndexOf(selected) : -1;
        for (int i = cur + dir; i >= 0 && i < rowData.Count; i += dir)
        {
            if (rowData[i] == null) continue;
            ServiceLocator.GetOptional<IAudioService>()?.PlayMenuSound(MenuSoundType.Hover);
            Select(rowData[i], true);
            JournalListRow.EnsureVisible(listScroll, rows[i].transform as RectTransform);
            return;
        }
    }

    private void WatchSelected()
    {
        if (selected == null || service == null || service.IsShowing) return;
        MarkOpened(selected);
        service.Replay(selected);
    }

    private void ApplySelection()
    {
        for (int i = 0; i < rows.Count; i++)
            if (rows[i] != null) rows[i].SetSelected(rowData[i] != null && rowData[i] == selected);

        bool has = selected != null;
        foreach (GameObject go in detailParts) if (go != null) go.SetActive(has);
        if (!has) return;

        if (locService == null) locService = ServiceLocator.GetOptional<ILocalizationService>();
        TutorialPageData first = selected.pages != null && selected.pages.Count > 0 ? selected.pages[0] : null;

        if (detailTitle != null)
        {
            detailTitle.text = selected.Title;
            if (locService != null) detailTitle.font = locService.GetFont(FontCategory.Header);
        }
        if (detailImage != null)
        {
            Sprite img = first != null ? first.image : null;
            detailImage.sprite = img;
            detailImage.preserveAspect = true;
            detailImage.gameObject.SetActive(img != null);
        }
        if (detailBody != null)
        {
            StringBuilder sb = new StringBuilder();
            if (first != null && first.bodyKeys != null)
            {
                foreach (string key in first.bodyKeys)
                {
                    if (string.IsNullOrEmpty(key)) continue;
                    string line = locService != null ? locService.GetText(key) : key;
                    if (sb.Length > 0) sb.Append('\n');
                    sb.Append("• ").Append(line);
                }
            }
            detailBody.text = sb.ToString();
            if (locService != null) detailBody.font = locService.GetFont(FontCategory.Default);
        }
    }

    private void LoadOpened()
    {
        opened.Clear();
        string raw = PlayerPrefs.GetString(TutorialProgress.JournalOpenedPrefKey, "");
        foreach (string id in raw.Split('|')) if (!string.IsNullOrEmpty(id)) opened.Add(id);
    }

    private void MarkOpened(TutorialData tut)
    {
        if (tut == null || string.IsNullOrEmpty(tut.tutorialId) || !opened.Add(tut.tutorialId)) return;
        PlayerPrefs.SetString(TutorialProgress.JournalOpenedPrefKey, string.Join("|", opened));
        PlayerPrefs.Save();
        for (int i = 0; i < rows.Count; i++)
            if (rows[i] != null && rowData[i] == tut) rows[i].SetUnread(false);
    }

    private void ClearRows()
    {
        foreach (JournalListRow r in rows) if (r != null) Destroy(r.gameObject);
        rows.Clear();
        rowData.Clear();
    }
}
