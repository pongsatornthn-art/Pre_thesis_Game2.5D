using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// [2026-12-09] กระดาษอ่านได้ในมุมกล้องปริศนา (BookshelfPuzzle) — เช่น บันทึกบนเครื่องพิมพ์ดีดในห้องเอกสาร
/// ชี้เมาส์ = เรืองแสง · คลิกซ้าย = เปิดหน้าอ่าน (อ่านซ้ำได้ทุกครั้ง) · คลิก / ESC = ปิด
///
/// วิธีใช้: แปะที่โมเดลกระดาษ (ต้องมี Collider) · ใส่ ItemHighlight แบบ Manual ไว้ให้เรืองตอนชี้ (เว้นว่างได้)
///   ข้อความ: ใส่ Key ของ LocalizationData.csv ก็ได้ · เว้นว่าง = ใช้ข้อความไทย/อังกฤษที่พิมพ์ไว้ในช่องข้างล่าง
///   Collect Document: ใส่เอกสาร (DocumentData) = อ่านครั้งแรกแล้วเก็บเข้าสมุดด้วย (เปิดอ่านซ้ำในหน้าเอกสารได้)
/// </summary>
public class PuzzleNote : MonoBehaviour
{
    [Header("หัวเรื่อง")]
    public string titleKey;
    public string titleThai = "บันทึกการย้ายหมวดหมู่เอกสารลับ";
    public string titleEnglish = "CLASSIFIED ARCHIVE RELOCATION MEMO";

    [Header("เนื้อหา")]
    public string bodyKey;
    [TextArea(6, 20)] public string bodyThai =
        "เพื่อความปลอดภัยของเอกสารสำคัญชั้นใต้ดิน ระบบสลักกลอน 3 ชั้นถูกตั้งค่าใหม่แล้ว หากต้องการเปิดทางลง ให้ดึงแฟ้มบันทึกตามลำดับการสืบสวนดังนี้\n\n" +
        "1. จุดเริ่มต้นของเรื่องราว: แฟ้มคดีปฐมบทที่ถูกเก็บไว้ \"ต่ำที่สุด\" ตรงมุมขวาสุดของตู้เก็บเอกสารหลัก (แผงตู้ 4 ใบ)\n\n" +
        "2. บัญชีรายชื่อพยานในตู้ใบที่ 4 จากซ้าย วางอยู่บนชั้นที่ 2 นับจากด้านบน\n\n" +
        "3. สรุปคดีอาญา แฟ้มปกสีแดงสดเพียงเล่มเดียวที่อยู่ \"สูงสุด\" เหนือตู้เอกสารฝั่งตะวันออก (แผงตู้ 3 ใบ)\n\n" +
        "*คำเตือน: หากดึงสลักผิดลำดับ กลไกทั้งหมดจะดีดกลับเข้าที่เดิมทันที";
    [TextArea(6, 20)] public string bodyEnglish =
        "To ensure the security of the confidential documents in the basement, the 3-tier locking mechanism has been reconfigured. To unseal the passageway below, pull the record files in the following order of investigation:\n\n" +
        "1. The Beginning of the Story: The inaugural case file stored at the \"lowest\" point, in the far-right corner of the main archive shelves (the 4-cabinet section).\n\n" +
        "2. The Witness Roster: Located in the 4th cabinet from the left, placed on the 2nd shelf from the top.\n\n" +
        "3. Criminal Case Summary: The sole bright red folder positioned at the \"highest\" point atop the eastern archive shelves (the 3-cabinet section).\n\n" +
        "*Warning: If the latches are triggered out of sequence, the entire mechanism will immediately snap back into its locked position.";

    [Header("อื่นๆ")]
    [Tooltip("เรืองตอนชี้เมาส์ (ItemHighlight โหมด Manual) — เว้นว่าง = หาในลูกเอง")]
    [SerializeField] private ItemHighlight highlight;
    [Tooltip("เสียงหยิบกระดาษ (เว้นว่างได้)")]
    public AudioClip readSound;
    [Tooltip("อ่านครั้งแรกแล้วเก็บเอกสารนี้เข้าสมุด (เว้นว่างได้)")]
    public DocumentData collectDocument;
    public UnityEvent onRead;

    public bool HasRead { get; private set; }
    private bool hovered;

    private void Awake()
    {
        if (highlight == null) highlight = GetComponentInChildren<ItemHighlight>(true);
        if (GetComponentInChildren<Collider>(true) == null)
            Debug.LogWarning($"[PuzzleNote] '{name}' ไม่มี Collider — คลิกไม่ได้", this);
    }

    public void SetHovered(bool on)
    {
        if (hovered == on) return;
        hovered = on;
        if (highlight != null) highlight.SetHighlighted(hovered || scanGlow);
    }

    // [2026-12-18] กด Q สแกน = เรืองชั่วครู่
    private bool scanGlow;
    public void SetScanGlow(bool on)
    {
        if (scanGlow == on) return;
        scanGlow = on;
        if (highlight != null) highlight.SetHighlighted(hovered || scanGlow);
    }

    public string Title => Pick(titleKey, titleThai, titleEnglish);
    public string Body => Pick(bodyKey, bodyThai, bodyEnglish);

    /// <summary>เรียกตอนเปิดอ่าน — คืน true ถ้าเพิ่งอ่านครั้งแรก</summary>
    public bool MarkRead(AudioSource audio)
    {
        if (audio != null && readSound != null) audio.PlayOneShot(readSound);
        if (HasRead) return false;
        HasRead = true;
        if (collectDocument != null) ServiceLocator.GetOptional<IDocumentLog>()?.Collect(collectDocument);
        onRead?.Invoke();
        return true;
    }

    public void SetReadInstant() => HasRead = true;

    /// <summary>ใช้ Key ถ้ามีคำแปล · ไม่มี = ข้อความที่พิมพ์ไว้ตามภาษาปัจจุบัน</summary>
    public static string Pick(string key, string thaiText, string englishText)
    {
        ILocalizationService loc = ServiceLocator.GetOptional<ILocalizationService>();
        if (loc != null && !string.IsNullOrEmpty(key))
        {
            string t = loc.GetText(key);
            if (!string.IsNullOrEmpty(t) && t != key.Trim()) return t;
        }
        bool useEnglish = loc != null && loc.CurrentLanguage == "English" && !string.IsNullOrEmpty(englishText);
        return useEnglish ? englishText : thaiText;
    }
}
