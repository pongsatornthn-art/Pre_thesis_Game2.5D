using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// [Claude 2026-11-28] เปิดเมนูหลักแบบค่อย ๆ โผล่ + เฟดดำตอนออกจากเมนู
///   จอดำ → จางออก → ชื่อเกมเฟดขึ้น → ปุ่มไล่โผล่ทีละอัน (เลื่อนจากซ้าย) · กดปุ่ม/คลิกอะไรก็ได้ = ข้ามไปจบเลย
///   ปุ่มลูกศร/W S ครั้งแรก = เลือกปุ่มแรก (เล่นด้วยคีย์บอร์ดได้)
///   FadeOutThen() = จอค่อย ๆ ดำ + เสียงเมนูเบาลง แล้วค่อยทำงานต่อ (เริ่มเกม/เล่นต่อ)
/// แปะที่ MainMenu_Canvas · ทุกชิ้นวางในซีนเอง (ไม่สร้าง object ตอนเล่น)
/// </summary>
public class MainMenuIntro : MonoBehaviour
{
    [Header("ชิ้นในซีน")]
    [Tooltip("ภาพดำเต็มจอ (มี CanvasGroup) วางเป็นลูกตัวท้ายสุดของ Canvas ให้ทับทุกอย่าง")]
    [SerializeField] private CanvasGroup blackCover;
    [Tooltip("ก้อนชื่อเกม (มี CanvasGroup)")]
    [SerializeField] private CanvasGroup title;
    [Tooltip("ปุ่มเมนูเรียงบนลงล่าง (แต่ละปุ่มมี CanvasGroup)")]
    [SerializeField] private CanvasGroup[] buttons;
    [SerializeField] private MenuVideoBackground video;

    [Header("จังหวะ (วินาที)")]
    [SerializeField] private float blackFade = 1.4f;
    [SerializeField] private float titleDelay = 0.5f;
    [SerializeField] private float titleFade = 1.2f;
    [SerializeField] private float buttonsDelay = 1.3f;
    [SerializeField] private float buttonStagger = 0.1f;
    [SerializeField] private float buttonFade = 0.4f;
    [SerializeField] private float buttonSlide = 40f;
    [SerializeField] private float exitFade = 0.9f;

    private Vector2[] buttonHome;
    private bool introDone, leaving;

    private void Start()
    {
        buttonHome = new Vector2[buttons.Length];
        for (int i = 0; i < buttons.Length; i++)
            if (buttons[i] != null) buttonHome[i] = ((RectTransform)buttons[i].transform).anchoredPosition;
        StartCoroutine(Intro());
    }

    private IEnumerator Intro()
    {
        SetAlpha(blackCover, 1f);
        if (blackCover != null) blackCover.blocksRaycasts = false;
        SetAlpha(title, 0f);
        for (int i = 0; i < buttons.Length; i++) ApplyButton(i, 0f);

        float t = 0f;
        float end = Mathf.Max(blackFade, buttonsDelay + buttonStagger * buttons.Length + buttonFade, titleDelay + titleFade);
        yield return null;   // ข้ามเฟรมแรก (คลิกค้างจากซีนก่อนหน้าไม่นับว่าข้าม)
        while (t < end && !introDone)
        {
            if (Input.anyKeyDown) break;
            t += Time.unscaledDeltaTime;
            SetAlpha(blackCover, 1f - Smooth(t / blackFade));
            SetAlpha(title, Smooth((t - titleDelay) / titleFade));
            for (int i = 0; i < buttons.Length; i++)
                ApplyButton(i, Smooth((t - buttonsDelay - buttonStagger * i) / buttonFade));
            yield return null;
        }
        FinishIntro();
    }

    private void FinishIntro()
    {
        introDone = true;
        SetAlpha(blackCover, 0f);
        SetAlpha(title, 1f);
        for (int i = 0; i < buttons.Length; i++) ApplyButton(i, 1f);
    }

    private void Update()
    {
        if (!introDone || leaving || EventSystem.current == null) return;
        if (EventSystem.current.currentSelectedGameObject != null) return;
        bool nav = Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.UpArrow)
                   || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.S);
        if (!nav) return;
        foreach (CanvasGroup b in buttons)
        {
            if (b == null || !b.gameObject.activeInHierarchy) continue;
            Selectable s = b.GetComponent<Selectable>();
            if (s != null && s.interactable) { s.Select(); return; }
        }
    }

    /// <summary>จอค่อย ๆ ดำ + เสียงเบาลง แล้วค่อยเรียก then (กันกดซ้ำระหว่างเฟด)</summary>
    public void FadeOutThen(Action then)
    {
        if (leaving) return;
        leaving = true;
        StartCoroutine(FadeOutRoutine(then));
    }

    private IEnumerator FadeOutRoutine(Action then)
    {
        if (!introDone) FinishIntro();
        if (blackCover != null) blackCover.blocksRaycasts = true;   // กันคลิกปุ่มอื่นระหว่างเฟด
        if (video != null) video.FadeOut(exitFade);
        for (float t = 0f; t < exitFade; t += Time.unscaledDeltaTime)
        {
            SetAlpha(blackCover, Smooth(t / exitFade));
            yield return null;
        }
        SetAlpha(blackCover, 1f);
        then?.Invoke();
    }

    /// <summary>ยกเลิกการเฟด (เช่น โหลดเซฟไม่สำเร็จ) → จอกลับมา</summary>
    public void CancelFade()
    {
        leaving = false;
        StopAllCoroutines();
        if (blackCover != null) blackCover.blocksRaycasts = false;
        SetAlpha(blackCover, 0f);
    }

    private void ApplyButton(int i, float k)
    {
        CanvasGroup b = buttons[i];
        if (b == null) return;
        b.alpha = k;
        b.interactable = k >= 1f;
        b.blocksRaycasts = k >= 1f;
        ((RectTransform)b.transform).anchoredPosition = buttonHome[i] + new Vector2(-buttonSlide * (1f - k), 0f);
    }

    private static void SetAlpha(CanvasGroup g, float a)
    {
        if (g != null) g.alpha = a;
    }

    private static float Smooth(float x) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(x));
}
