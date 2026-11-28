using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// [Claude 2026-11-29] แถวรายการ "ลายมือบนกระดาษ" ของหน้าซ้ายในสมุด (แท็บ Tutorials / เควส / บันทึก)
/// ไม่มีกรอบสี่เหลี่ยม — มีแค่ข้อความ + เครื่องหมาย ">" หน้าแถวที่เลือก + จุดแดง (ยังไม่เปิดดู)
/// พรีแฟบ: Assets/Prefab/UI/Row_JournalList.prefab (หน้าสมุดสร้างแถวจากพรีแฟบนี้ — จำนวนแถวไม่แน่นอน)
/// </summary>
[RequireComponent(typeof(Button))]
public class JournalListRow : MonoBehaviour, IPointerEnterHandler
{
    public enum RowStyle { Normal, Done, Locked, Header }

    [SerializeField] private TMP_Text label;
    [SerializeField] private GameObject selectedMark;
    [SerializeField] private GameObject unreadDot;

    [Header("สีหมึก")]
    [SerializeField] private Color normalColor = new Color(0.12f, 0.08f, 0.05f, 1f);
    [SerializeField] private Color selectedColor = new Color(0.42f, 0.08f, 0.06f, 1f);
    [SerializeField] private Color fadedColor = new Color(0.30f, 0.22f, 0.16f, 0.55f);
    [SerializeField] private Color headerColor = new Color(0.30f, 0.20f, 0.12f, 0.9f);

    private Button button;
    private Action onClick;
    private Action onHover;
    private RowStyle style;
    private string rawText = "";
    private bool selected;

    private void Awake()
    {
        EnsureButton();
    }

    private void EnsureButton()
    {
        if (button != null) return;
        button = GetComponent<Button>();
        button.onClick.AddListener(HandleClick);
    }

    /// <param name="onHoverHandler">เมาส์ชี้แล้วทำอะไร (null = ไม่ทำ) — เฉพาะแถวที่กดได้</param>
    public void Setup(string text, RowStyle rowStyle, bool showUnreadDot, Action clickHandler, Action onHoverHandler = null)
    {
        EnsureButton();
        rawText = text ?? "";
        style = rowStyle;
        onClick = clickHandler;
        onHover = onHoverHandler;
        button.interactable = style == RowStyle.Normal || style == RowStyle.Done;

        if (label != null)
        {
            ILocalizationService loc = ServiceLocator.GetOptional<ILocalizationService>();
            TMP_FontAsset font = loc != null ? loc.GetFont(style == RowStyle.Header ? FontCategory.Header : FontCategory.Default) : null;
            if (font != null) label.font = font;
        }
        if (unreadDot != null) unreadDot.SetActive(showUnreadDot && style == RowStyle.Normal);
        SetSelected(false);
    }

    public void SetSelected(bool value)
    {
        selected = value && (style == RowStyle.Normal || style == RowStyle.Done);
        if (selectedMark != null) selectedMark.SetActive(selected);
        ApplyLabel();
    }

    public void SetUnread(bool value)
    {
        if (unreadDot != null) unreadDot.SetActive(value && style == RowStyle.Normal);
    }

    private void ApplyLabel()
    {
        if (label == null) return;
        switch (style)
        {
            case RowStyle.Done:
                label.text = "<s>" + rawText + "</s>";
                label.color = selected ? selectedColor : fadedColor;
                break;
            case RowStyle.Locked:
                label.text = rawText;
                label.color = fadedColor;
                break;
            case RowStyle.Header:
                label.text = rawText;
                label.color = headerColor;
                break;
            default:
                label.text = rawText;
                label.color = selected ? selectedColor : normalColor;
                break;
        }
    }

    private void HandleClick()
    {
        ServiceLocator.GetOptional<IAudioService>()?.PlayMenuSound(MenuSoundType.Click);
        onClick?.Invoke();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!button.interactable) return;
        if (onHover != null)
        {
            ServiceLocator.GetOptional<IAudioService>()?.PlayMenuSound(MenuSoundType.Hover);
            onHover.Invoke();
        }
    }

    /// <summary>เลื่อน ScrollRect ให้แถวนี้อยู่ในกรอบ (ใช้ตอนกดลูกศร/W S)</summary>
    public static void EnsureVisible(ScrollRect scroll, RectTransform row)
    {
        if (scroll == null || row == null || scroll.content == null || scroll.viewport == null) return;
        Canvas.ForceUpdateCanvases();
        RectTransform content = scroll.content;
        float contentH = content.rect.height;
        float viewH = scroll.viewport.rect.height;
        if (contentH <= viewH + 0.5f) return;

        // ตำแหน่งแถวนับจากขอบบนของ content (ค่าบวก = ลงล่าง)
        Vector3 local = content.InverseTransformPoint(row.TransformPoint(row.rect.center));
        float centerFromTop = (1f - content.pivot.y) * contentH - local.y;
        float scrollable = contentH - viewH;
        float viewTop = (1f - scroll.verticalNormalizedPosition) * scrollable;
        float rowH = row.rect.height;
        float top = centerFromTop - rowH * 0.5f;
        float bottom = centerFromTop + rowH * 0.5f;
        if (top < viewTop) viewTop = top;
        else if (bottom > viewTop + viewH) viewTop = bottom - viewH;
        scroll.verticalNormalizedPosition = 1f - Mathf.Clamp01(viewTop / scrollable);
    }
}
