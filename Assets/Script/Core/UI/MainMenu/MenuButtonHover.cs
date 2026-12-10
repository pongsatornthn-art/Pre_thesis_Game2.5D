using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// [Claude 2026-11-28] ปุ่มเมนูหลักตอนชี้เมาส์/เลือกด้วยคีย์บอร์ด
///   ตัวหนังสือเลื่อนขวานิด + ขีดหมึกแดงค่อย ๆ ลากออกหน้าปุ่ม · ปล่อย = กลับที่เดิม
///   (สีตัวหนังสือแดงตอนชี้ = Color Tint ของ Button เดิม · เสียง = UIButtonFX เดิม)
/// แปะที่ปุ่มเดียวกับ Button · Marker = Image แบบ Filled (Horizontal) ลูกของปุ่ม
/// </summary>
public class MenuButtonHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    [SerializeField] private RectTransform label;
    [Tooltip("ขีดหมึกหน้าปุ่ม (Image Type = Filled, Fill Method = Horizontal)")]
    [SerializeField] private Image marker;
    [SerializeField] private float shift = 18f;
    [SerializeField] private float speed = 12f;

    private Vector2 labelHome;
    private bool pointer, selected;
    private float k;
    private Selectable selectable;

    private void Awake()
    {
        selectable = GetComponent<Selectable>();
        if (label != null) labelHome = label.anchoredPosition;
        if (marker != null) marker.fillAmount = 0f;
    }

    private void OnDisable()
    {
        pointer = selected = false;
        k = 0f;
        Apply();
    }

    public void OnPointerEnter(PointerEventData e) => pointer = true;
    public void OnPointerExit(PointerEventData e) => pointer = false;
    public void OnSelect(BaseEventData e) => selected = true;
    public void OnDeselect(BaseEventData e) => selected = false;

    private void Update()
    {
        bool on = (pointer || selected) && (selectable == null || selectable.interactable);
        float target = on ? 1f : 0f;
        if (Mathf.Approximately(k, target)) return;
        k = Mathf.MoveTowards(k, target, speed * Time.unscaledDeltaTime);
        Apply();
    }

    private void Apply()
    {
        float e = Mathf.SmoothStep(0f, 1f, k);
        if (label != null) label.anchoredPosition = labelHome + new Vector2(shift * e, 0f);
        if (marker != null) marker.fillAmount = e;
    }
}
