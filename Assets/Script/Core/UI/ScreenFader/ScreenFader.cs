using System.Collections;
using UnityEngine;

/// <summary>ม่านดำเต็มจอ — ระบบไหนอยากให้จอมืด/สว่าง (ย้ายพื้นที่ ฯลฯ) เรียกผ่านตัวนี้</summary>
public interface IScreenFader
{
    bool IsDark { get; }
    IEnumerator FadeOut(float seconds);
    IEnumerator FadeIn(float seconds);
}

/// <summary>
/// [2026-12-14] ม่านดำเต็มจอ (ห้ามโค้ดเสก — ต้องวางในซีนเอง)
///
/// วิธีวาง (ครั้งเดียว ในซีนหลัก):
///   Canvas ที่อยู่บนสุด (Sort Order สูงกว่า UI อื่น) → สร้าง UI → Image เต็มจอ (Anchor ยืดสุด) สีดำ
///   → Add Component: Canvas Group + ScreenFader · ตั้ง Alpha = 0 ไว้
/// ใช้ unscaled time (เมนูหยุดเกมไม่ทำให้ค้าง) · มืดอยู่ = กันคลิกทะลุ
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public class ScreenFader : MonoBehaviour, IScreenFader
{
    private CanvasGroup group;

    public bool IsDark => group != null && group.alpha > 0.99f;

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        SetAlpha(0f);
        ServiceLocator.Register<IScreenFader>(this);
    }

    private void OnDestroy()
    {
        if (ServiceLocator.GetOptional<IScreenFader>() == (IScreenFader)this) ServiceLocator.Unregister<IScreenFader>();
    }

    public IEnumerator FadeOut(float seconds) => FadeTo(1f, seconds);
    public IEnumerator FadeIn(float seconds) => FadeTo(0f, seconds);

    private IEnumerator FadeTo(float target, float seconds)
    {
        float start = group.alpha;
        if (seconds > 0f)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                SetAlpha(Mathf.Lerp(start, target, t / seconds));
                yield return null;
            }
        }
        SetAlpha(target);
    }

    private void SetAlpha(float a)
    {
        group.alpha = a;
        group.blocksRaycasts = a > 0.01f;
        group.interactable = false;
    }
}
