using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// หน้า "เอกสาร" (N) ในสมุด — อ่านจาก IDocumentLog · เอกสารเก็บถาวร อ่านซ้ำได้ · ยังไม่อ่าน = จุดแดง
///
/// หน้าตา (เจ้าของออกแบบ 2026-10-07):
///   [2026-11-29] ทำใหม่เป็น "รายการ + รายละเอียด": หน้าซ้าย = รายชื่อเอกสาร (เลื่อนได้)
///   หน้ากลาง = ชื่อ + รูปกระดาษย่อ (คลิกรูป = อ่าน) · หน้าขวา = ข้อความตัวอย่าง ~3 บรรทัด + ปุ่ม "อ่าน"
///   คลิกแถวที่เลือกอยู่ซ้ำ / ปุ่มอ่าน / Enter → เปิด "หน้าอ่านเต็ม" ทับสมุด (ข้อความยาวไม่ยัดในช่องเล็ก — อ่านสบาย)
///   W S / ลูกศร = เลื่อนเลือกรายการ
///   ปิดหน้าอ่าน: ปุ่มปิด / คลิกขวา / Esc (Esc ปิดแค่หน้าอ่าน ไม่ปิดสมุด)
/// แถวสร้างจาก prefab (JournalEntryButton) — จำนวนเอกสารไม่แน่นอน (ข้อยกเว้น B1)
/// </summary>
public class DocumentPage : JournalPage
{
    [Header("ลิ้นชัก — แถวรายการตรงกลาง")]
    [Tooltip("Content ของ ScrollRect (ควรมี Vertical Layout Group + Content Size Fitter)")]
    [SerializeField] private Transform listContainer;
    [SerializeField] private ScrollRect listScroll;
    [SerializeField] private JournalListRow entryPrefab;

    [Header("หน้ากลาง/ขวา — รายละเอียดเอกสารที่เลือก")]
    [Tooltip("ก้อนรายละเอียดทั้งหมด (ซ่อนตอนยังไม่มีเอกสาร)")]
    [SerializeField] private GameObject[] detailParts = new GameObject[0];
    [SerializeField] private TMP_Text detailTitle;
    [Tooltip("รูปกระดาษย่อ (ซ่อนเมื่อเอกสารไม่มีรูป)")]
    [SerializeField] private Image detailThumb;
    [Tooltip("คลิกรูปย่อ = เปิดอ่าน (เว้นว่างได้)")]
    [SerializeField] private Button detailThumbButton;
    [SerializeField] private TMP_Text detailPreview;
    [SerializeField] private Button readButton;
    [Tooltip("จำนวนบรรทัดตัวอย่างข้อความ")]
    [SerializeField] private int previewLines = 3;

    [Header("หน้าอ่านเต็ม (ทับสมุด)")]
    [SerializeField] private UIPanelController readerPanel;
    [SerializeField] private TMP_Text readerTitle;
    [SerializeField] private TMP_Text readerBody;
    [SerializeField] private Image readerImage;
    [SerializeField] private Button readerCloseButton;
    [Tooltip("กลุ่มของมุมมอง 'กระดาษ' (รูปใหญ่) — ใช้ CanvasGroup เฟดสลับ")]
    [SerializeField] private CanvasGroup pageViewGroup;
    [Tooltip("กลุ่มของมุมมอง 'ข้อความ' (Title + Body) — ใช้ CanvasGroup เฟดสลับ")]
    [SerializeField] private CanvasGroup textViewGroup;
    [Tooltip("ปุ่ม [T] สลับกระดาษ/ข้อความ (ซ่อนเมื่อเอกสารไม่มีรูป)")]
    [SerializeField] private Button toggleViewButton;
    [SerializeField] private TMP_Text toggleViewLabel;
    [SerializeField] private string keyShowText = "DOC_SHOW_TEXT";
    [SerializeField] private string keyShowPage = "DOC_SHOW_PAGE";
    [Tooltip("ความทึบของรูปกระดาษตอนดูข้อความ")]
    [SerializeField, Range(0f, 1f)] private float pageDimAlpha = 0.2f;
    [SerializeField] private float viewFadeSpeed = 6f;
    [Tooltip("ScrollRect ของเนื้อหา (ไม่บังคับ) — เปิดเอกสารใหม่แล้วเลื่อนกลับขึ้นบนสุด")]
    [SerializeField] private ScrollRect readerScroll;

    [Header("ฟอนต์เอกสาร (เว้นว่าง = ใช้ฟอนต์จากระบบภาษาเหมือนเดิม)")]
    [Tooltip("ฟอนต์ชื่อเอกสาร (หน้ากลาง + หน้าอ่าน)")]
    [SerializeField] private TMP_FontAsset docTitleFont;
    [Tooltip("ฟอนต์เนื้อหาเอกสาร (ตัวอย่างข้อความ + หน้าอ่าน) — แนะนำฟอนต์ตัวบาง อ่านยาวไม่ล้าตา")]
    [SerializeField] private TMP_FontAsset docBodyFont;
    [Tooltip("ขนาดตัวอักษรเนื้อหาในหน้าอ่าน (0 = ใช้ค่าในซีน)")]
    [SerializeField] private float readerBodySize = 0f;
    [Tooltip("ระยะห่างบรรทัดเนื้อหาในหน้าอ่าน (TMP Line Spacing)")]
    [SerializeField] private float readerLineSpacing = 8f;

    [Header("กันข้อความล้นกรอบ")]
    [Tooltip("ขนาดเล็กสุดที่ยอมย่อชื่อเอกสาร ก่อนตัดเป็น …")]
    [SerializeField] private float titleMinSize = 14f;

    [Header("ข้อความตอนยังไม่มีเอกสาร")]
    [SerializeField] private GameObject emptyMessage;

    private readonly List<JournalListRow> spawned = new List<JournalListRow>();
    private readonly List<DocumentData> spawnedDocs = new List<DocumentData>();
    private IDocumentLog log;
    private ILocalizationService locService;
    private DocumentData reading;
    private DocumentData selectedDoc;
    private bool isOpen;
    private bool showingText;

    private bool IsReading => readerPanel != null && readerPanel.IsVisible;

    private void Awake()
    {
        if (readerCloseButton != null) readerCloseButton.onClick.AddListener(CloseReader);
        if (toggleViewButton != null) toggleViewButton.onClick.AddListener(ToggleView);
        if (readButton != null) readButton.onClick.AddListener(ReadSelected);
        if (detailThumbButton != null) detailThumbButton.onClick.AddListener(ReadSelected);
        if (readerPanel != null) readerPanel.HideImmediate();
        FixTextLayout();
    }

    /// <summary>
    /// [2026-12-01] กันข้อความล้นกรอบ — ตั้งค่าจากโค้ด ไม่ต้องไล่แก้ในซีน
    ///   • ชื่อเอกสาร: ขึ้นบรรทัดใหม่ได้ ≤2 บรรทัด · ย่อได้ถึง titleMinSize · ยาวกว่านั้นตัดเป็น …
    ///   • ตัวอย่างข้อความ: เดิมห้ามขึ้นบรรทัดใหม่ → เนื้อหาทั้งก้อนกลายเป็นบรรทัดเดียวยาวเหยียด แล้วถูกย่อ/ตัดทิ้ง
    ///     ตอนนี้ตัดคำขึ้นบรรทัดใหม่ตามกรอบ เกินกรอบ = …
    /// </summary>
    private void FixTextLayout()
    {
        FitTitle(detailTitle, 2);
        FitTitle(readerTitle, 2);
        if (detailPreview != null)
        {
            detailPreview.textWrappingMode = TextWrappingModes.Normal;
            detailPreview.enableAutoSizing = false;
            if (detailPreview.fontSize < 14f) detailPreview.fontSize = 14f;
            detailPreview.overflowMode = TextOverflowModes.Ellipsis;
        }
        if (readerBody != null)
        {
            readerBody.textWrappingMode = TextWrappingModes.Normal;
            readerBody.overflowMode = TextOverflowModes.Overflow;   // อยู่ใน ScrollRect — ยาวได้ เลื่อนอ่าน
            if (readerBodySize > 0f) { readerBody.enableAutoSizing = false; readerBody.fontSize = readerBodySize; }
            readerBody.lineSpacing = readerLineSpacing;
        }
    }

    private void FitTitle(TMP_Text t, int maxLines)
    {
        if (t == null) return;
        float max = Mathf.Max(t.fontSizeMax, t.fontSize);
        t.textWrappingMode = TextWrappingModes.Normal;
        t.enableAutoSizing = true;
        t.fontSizeMax = max;
        t.fontSizeMin = Mathf.Min(titleMinSize, max);
        t.maxVisibleLines = maxLines;
        t.overflowMode = TextOverflowModes.Ellipsis;
    }

    private TMP_FontAsset TitleFont => docTitleFont != null ? docTitleFont : locService?.GetFont(FontCategory.Header);
    private TMP_FontAsset BodyFont => docBodyFont != null ? docBodyFont : locService?.GetFont(FontCategory.Default);

    private void OnEnable()
    {
        log = ServiceLocator.GetOptional<IDocumentLog>();
        if (log != null) log.OnChanged += Refresh;

        locService = ServiceLocator.GetOptional<ILocalizationService>();
        if (locService != null) locService.OnLanguageChanged += OnLanguageChanged;
    }

    private void OnDisable()
    {
        if (log != null) log.OnChanged -= Refresh;
        if (locService != null) locService.OnLanguageChanged -= OnLanguageChanged;
    }

    private void Update()
    {
        if (!IsReading)
        {
            if (!isOpen) return;
            if (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow)) MoveSelection(-1);
            else if (Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow)) MoveSelection(1);
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) ReadSelected();
            return;
        }
        if (Input.GetMouseButtonDown(1)) CloseReader();
        if (Input.GetKeyDown(KeyCode.T) && HasPage(reading)) ToggleView();
        UpdateViewFade();
    }

    private static bool HasPage(DocumentData doc) => doc != null && doc.pageImage != null;

    private void ToggleView()
    {
        if (!HasPage(reading)) return;
        SetView(!showingText);
        ServiceLocator.GetOptional<IAudioService>()?.PlayMenuSound(MenuSoundType.Click);
    }

    private void SetView(bool text)
    {
        showingText = text;
        if (readerScroll != null) readerScroll.verticalNormalizedPosition = 1f;
        RefreshToggleLabel();
    }

    private void RefreshToggleLabel()
    {
        if (toggleViewLabel == null) return;
        if (locService == null) locService = ServiceLocator.GetOptional<ILocalizationService>();
        string key = showingText ? keyShowPage : keyShowText;
        if (locService != null)
        {
            toggleViewLabel.text = locService.GetText(key);
            toggleViewLabel.font = locService.GetFont(FontCategory.Default);
        }
    }

    /// <summary>เฟดสลับมุมมองด้วยเวลาจริง (เกมหยุดอยู่ตอนสมุดเปิด)</summary>
    private void UpdateViewFade()
    {
        float step = viewFadeSpeed * Time.unscaledDeltaTime;
        if (pageViewGroup != null)
            pageViewGroup.alpha = Mathf.MoveTowards(pageViewGroup.alpha, showingText ? pageDimAlpha : 1f, step);
        if (textViewGroup != null)
        {
            textViewGroup.alpha = Mathf.MoveTowards(textViewGroup.alpha, showingText ? 1f : 0f, step);
            textViewGroup.blocksRaycasts = showingText;   // ดูกระดาษอยู่ = ข้อความไม่บังเมาส์
            textViewGroup.interactable = showingText;
        }
    }

    private void ApplyViewImmediate()
    {
        if (pageViewGroup != null) pageViewGroup.alpha = showingText ? pageDimAlpha : 1f;
        if (textViewGroup != null)
        {
            textViewGroup.alpha = showingText ? 1f : 0f;
            textViewGroup.blocksRaycasts = showingText;
            textViewGroup.interactable = showingText;
        }
        if (pageViewGroup != null) pageViewGroup.gameObject.SetActive(HasPage(reading));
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
        if (readerPanel != null) readerPanel.HideImmediate();   // สลับแท็บ/ปิดสมุด = ปิดหน้าอ่านด้วย
        reading = null;
    }

    public override void HideImmediate()
    {
        isOpen = false;
        base.HideImmediate();
        if (readerPanel != null) readerPanel.HideImmediate();
        reading = null;
    }

    /// <summary>Esc: หน้าอ่านเปิดอยู่ → ปิดแค่หน้าอ่าน (ไม่ปิดสมุด)</summary>
    public override bool HandleBack()
    {
        if (!IsReading) return false;
        EscapeGuard.MarkHandled();
        CloseReader();
        return true;
    }

    public override void Refresh()
    {
        if (log == null) log = ServiceLocator.GetOptional<IDocumentLog>();
        if (locService == null) locService = ServiceLocator.GetOptional<ILocalizationService>();

        ClearList();

        IReadOnlyList<DocumentData> docs = log?.All;
        bool hasAny = docs != null && docs.Count > 0;
        if (emptyMessage != null) emptyMessage.SetActive(!hasAny);

        if (hasAny && entryPrefab != null && listContainer != null)
        {
            foreach (DocumentData d in docs)
            {
                if (d == null) continue;
                DocumentData doc = d;   // กัน closure จับตัวแปรวน
                bool unread = log != null && !log.HasRead(doc.documentId);
                JournalListRow row = Instantiate(entryPrefab, listContainer);
                row.Setup(doc.Title, JournalListRow.RowStyle.Normal, unread, () => OnRowClicked(doc));
                spawned.Add(row);
                spawnedDocs.Add(doc);
            }
        }

        // ที่เลือกไว้หายไป/ยังไม่เลือก → รายการแรก
        if (selectedDoc == null || !spawnedDocs.Contains(selectedDoc))
            selectedDoc = spawnedDocs.Count > 0 ? spawnedDocs[0] : null;
        ApplySelection();
    }

    /// <summary>คลิกแถว: ยังไม่ได้เลือก = เลือก · เลือกอยู่แล้ว = เปิดอ่าน</summary>
    private void OnRowClicked(DocumentData doc)
    {
        if (doc == selectedDoc) { OpenReader(doc); return; }
        selectedDoc = doc;
        ApplySelection();
    }

    private void MoveSelection(int dir)
    {
        int cur = selectedDoc != null ? spawnedDocs.IndexOf(selectedDoc) : -1;
        int next = cur + dir;
        if (next < 0 || next >= spawnedDocs.Count) return;
        ServiceLocator.GetOptional<IAudioService>()?.PlayMenuSound(MenuSoundType.Hover);
        selectedDoc = spawnedDocs[next];
        ApplySelection();
        JournalListRow.EnsureVisible(listScroll, spawned[next].transform as RectTransform);
    }

    private void ReadSelected()
    {
        if (IsReading || selectedDoc == null) return;
        OpenReader(selectedDoc);
    }

    private void ApplySelection()
    {
        for (int i = 0; i < spawned.Count; i++)
            if (spawned[i] != null) spawned[i].SetSelected(spawnedDocs[i] == selectedDoc);

        bool has = selectedDoc != null;
        foreach (GameObject go in detailParts) if (go != null) go.SetActive(has);
        if (!has) return;

        if (detailTitle != null)
        {
            detailTitle.text = selectedDoc.Title;
            if (TitleFont != null) detailTitle.font = TitleFont;
        }
        if (detailThumb != null)
        {
            detailThumb.sprite = selectedDoc.pageImage;
            detailThumb.preserveAspect = true;
            detailThumb.gameObject.SetActive(selectedDoc.pageImage != null);
        }
        if (detailPreview != null)
        {
            detailPreview.text = BuildPreview(selectedDoc.Body);
            if (BodyFont != null) detailPreview.font = BodyFont;
        }
    }

    /// <summary>บรรทัดแรก ๆ ของเนื้อหา (ตัดที่ previewLines บรรทัด · ยาวกว่านั้นต่อท้าย ...)</summary>
    private string BuildPreview(string body)
    {
        if (string.IsNullOrEmpty(body)) return string.Empty;
        // [2026-12-01] เนื้อหาใน CSV ขึ้นบรรทัดด้วย <br> ไม่ใช่ \n → เดิมทั้งก้อนนับเป็น "บรรทัดเดียว"
        body = System.Text.RegularExpressions.Regex.Replace(body, @"<br\s*/?>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        body = System.Text.RegularExpressions.Regex.Replace(body, @"<[^>]+>", "");   // ตัด tag อื่นทิ้ง (ตัวหนา/สี ฯลฯ) — ตัวอย่างไม่ต้องมี
        string[] lines = body.Split('\n');
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        int used = 0;
        bool more = false;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0) continue;
            if (used >= Mathf.Max(1, previewLines)) { more = true; break; }
            if (used > 0) sb.Append('\n');
            sb.Append(line);
            used++;
        }
        if (more) sb.Append(" ...");
        return sb.ToString();
    }

    private void OpenReader(DocumentData doc)
    {
        if (doc == null) return;
        reading = doc;
        showingText = !HasPage(doc);   // ไม่มีรูป = เปิดหน้าข้อความเลย · มีรูป = เปิดกระดาษเสมอ
        FillReader(doc);
        ApplyViewImmediate();
        if (toggleViewButton != null) toggleViewButton.gameObject.SetActive(HasPage(doc));
        if (readerPanel != null) readerPanel.Show();
        if (readerScroll != null) readerScroll.verticalNormalizedPosition = 1f;

        selectedDoc = doc;
        ApplySelection();

        // เปิดอ่านแล้ว = เอาจุดแดงออก (MarkRead ยิง OnChanged → Refresh วาดแถวใหม่เอง)
        if (log != null && !log.HasRead(doc.documentId)) log.MarkRead(doc.documentId);
    }

    private void FillReader(DocumentData doc)
    {
        if (locService == null) locService = ServiceLocator.GetOptional<ILocalizationService>();

        if (readerTitle != null)
        {
            readerTitle.text = doc.Title;
            if (TitleFont != null) readerTitle.font = TitleFont;
        }
        if (readerBody != null)
        {
            readerBody.text = doc.Body;
            if (BodyFont != null) readerBody.font = BodyFont;
        }
        if (readerImage != null)
        {
            readerImage.sprite = doc.pageImage;
            readerImage.preserveAspect = true;
            readerImage.gameObject.SetActive(doc.pageImage != null);
        }
        RefreshToggleLabel();
    }

    private void CloseReader()
    {
        if (readerPanel != null) readerPanel.Hide();
        ServiceLocator.GetOptional<IAudioService>()?.PlayMenuSound(MenuSoundType.Back);
    }

    private void OnLanguageChanged()
    {
        Refresh();
        if (IsReading && reading != null) FillReader(reading);
    }

    private void ClearList()
    {
        foreach (JournalListRow e in spawned) if (e != null) Destroy(e.gameObject);
        spawned.Clear();
        spawnedDocs.Clear();
    }
}
