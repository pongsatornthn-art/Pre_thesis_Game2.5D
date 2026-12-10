using UnityEngine;
using UnityEngine.UI;

public class PTSDMinigameUI : MonoBehaviour
{
    [Header("UI Components")]
    public GameObject minigamePanel;
    public RectTransform cursorRect;
    public RectTransform targetZoneRect;
    public RectTransform backgroundRect;

    [Header("Controller Reference")]
    public PTSDMinigameController minigameController;

    private float gaugeWidth;

    private void Start()
    {
        if (backgroundRect != null)
        {
            gaugeWidth = backgroundRect.rect.width;
        }

        if (minigamePanel != null)
        {
            // 🌟 ซ่อนหลอดวงกลมไว้ตั้งแต่แรก
            minigamePanel.SetActive(false);
        }

        if (minigameController != null)
        {
            // 🌟 เปลี่ยนให้ "หลอดวงกลม" โชว์ก็ต่อเมื่อ "กด Spacebar เริ่มเกมแล้ว" เท่านั้น
            minigameController.OnMinigameStart.AddListener(ShowUI);

            minigameController.OnMinigameSuccess.AddListener(HideUI);
            minigameController.OnMinigameFailed.AddListener(HideUI);
            minigameController.OnMinigameCanceled.AddListener(HideUI);
        }
    }

    private void Update()
    {
        if (minigameController != null && minigameController.isMinigameActive)
        {
            UpdateCursorPosition();
            UpdateTargetZone();
        }
    }

    private void ShowUI()
    {
        if (minigamePanel != null) minigamePanel.SetActive(true);
    }

    private void HideUI()
    {
        if (minigamePanel != null) minigamePanel.SetActive(false);
    }

    // [2026-12-10] แก้ "ปล่อยตรงเขียวแล้วนับว่าพลาด"
    //   1) กล่องเขียว (TargetZoneArea) ในซีนตั้ง Scale X = 2.86 → ที่เห็นกว้างกว่าช่องที่เกมนับจริงเกือบ 3 เท่า
    //      ปล่อยตรงขอบเขียวที่เห็น = จริงๆ อยู่นอกช่อง → พลาด · ตอนนี้หาร Scale ออก กล่องที่เห็น = ช่องที่นับจริงเป๊ะ
    //   2) หลอดพื้นหลังถูกเลื่อนไว้ไม่ตรงกลาง (X -6) → ขีดกับกล่องเขียวเลื่อนตามหลอดจริง
    private float GaugeOffsetX =>
        backgroundRect != null && cursorRect != null && backgroundRect.parent == cursorRect.parent ? backgroundRect.anchoredPosition.x : 0f;

    private void UpdateCursorPosition()
    {
        if (cursorRect == null || backgroundRect == null) return;

        float normalizedValue = minigameController.GetCurrentGaugeValue() / 100f;
        float targetX = (normalizedValue * gaugeWidth) - (gaugeWidth / 2f) + GaugeOffsetX;

        cursorRect.anchoredPosition = new Vector2(targetX, cursorRect.anchoredPosition.y);
    }

    private void UpdateTargetZone()
    {
        if (targetZoneRect == null || backgroundRect == null) return;

        float minZone = minigameController.targetZoneMin;
        float maxZone = minigameController.targetZoneMax;

        float zoneWidthPercent = (maxZone - minZone) / 100f;
        float sx = Mathf.Abs(targetZoneRect.localScale.x) > 0.0001f ? Mathf.Abs(targetZoneRect.localScale.x) : 1f;
        targetZoneRect.sizeDelta = new Vector2(gaugeWidth * zoneWidthPercent / sx, targetZoneRect.sizeDelta.y);

        float centerPercent = (minZone + ((maxZone - minZone) / 2f)) / 100f;
        float targetX = (centerPercent * gaugeWidth) - (gaugeWidth / 2f) + GaugeOffsetX;

        targetZoneRect.anchoredPosition = new Vector2(targetX, targetZoneRect.anchoredPosition.y);
    }
}
