using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.UI;
using Combat.Gun;

/// <summary>
/// ตัวแสดงคัตซีน / หน้าจอ Jumpscare ของ Boss_02 Whisper (Zone 1: Lethal Execution)
///
/// รองรับทั้ง 3 ระดับความพร้อมของอาร์ต:
///   1. ยังไม่มีอาร์ต Jumpscare เฉพาะ: สร้าง Overlay เต็มจอให้อัตโนมัติ (จอแฟลชมืด/แดง + ภาพ Whisper ซูมพุ่งเข้าหน้าพร้อมสั่นแรง + เสียงหลอน)
///   2. มีภาพ Jumpscare เฉพาะ: ใส่ในช่อง customJumpscareSprite (หรือปล่อยว่างจะดึง Sprite จากตัว Whisper เอง)
///   3. มีคัตซีน UI / Timeline เฉพาะ: ใส่ customOverlayRoot หรือ customCutsceneDirector ได้ทันที
/// </summary>
public class WhisperJumpscareUI : MonoBehaviour
{
    public static bool AnyActive { get; private set; }

    [Header("ตัวเลือกคัตซีนเฉพาะ (เว้นว่างได้ — มีระบบอัตโนมัติให้พร้อมเทส)")]
    [Tooltip("ถ้ามี Timeline Cutscene สำหรับท่าปิดฉาก ให้ลาก PlayableDirector มาใส่ตรงนี้")]
    public PlayableDirector customCutsceneDirector;
    [Tooltip("ถ้าทำหน้า UI Jumpscare เองไว้แล้ว ให้ลาก Root GameObject มาใส่ตรงนี้")]
    public GameObject customOverlayRoot;
    [Tooltip("รูปหน้าผีตอน Jumpscare (เว้นว่าง = ใช้รูป Sprite จากตัว Whisper เอง)")]
    public Sprite customJumpscareSprite;

    [Header("ตั้งค่าการสั่นและแฟลช (โหมดอัตโนมัติ)")]
    public Color darkBgColor = new Color(0.02f, 0.01f, 0.02f, 0.96f);
    public Color flashBgColor = new Color(0.45f, 0.02f, 0.04f, 0.95f);
    [Min(1f)] public float shakePixels = 34f;
    [Min(0.5f)] public float startScale = 0.85f;
    [Min(0.5f)] public float endScale = 2.65f;

    private Canvas runtimeCanvas;
    private Image bgImage;
    private Image scareImage;
    private RectTransform scareRect;
    private AudioSource audio2D;
    private Coroutine playRoutine;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => AnyActive = false;

    private void Awake()
    {
        if (customOverlayRoot != null) customOverlayRoot.SetActive(false);
    }

    private void OnDisable()
    {
        StopAndCleanup();
    }

    private void OnDestroy()
    {
        StopAndCleanup();
    }

    /// <summary>เล่น Jumpscare แล้วเรียก onComplete เมื่อจบ</summary>
    public void Play(Sprite fallbackSprite, AudioClip scareClip, float duration, float cameraShakeAmp, float volume, Action onComplete)
    {
        if (playRoutine != null) StopCoroutine(playRoutine);
        playRoutine = StartCoroutine(PlayRoutine(fallbackSprite, scareClip, Mathf.Max(0.25f, duration), cameraShakeAmp, volume, onComplete));
    }

    private IEnumerator PlayRoutine(Sprite fallbackSprite, AudioClip scareClip, float duration, float cameraShakeAmp, float volume, Action onComplete)
    {
        AnyActive = true;

        if (cameraShakeAmp > 0f && GunCameraShake.Instance != null)
            GunCameraShake.Instance.Shake(duration, cameraShakeAmp);

        Play2DSound(scareClip, volume);

        // ทางเลือก 1: ใช้ PlayableDirector (Timeline) ถ้าทีมงานทำคัตซีนไว้แล้ว
        if (customCutsceneDirector != null)
        {
            customCutsceneDirector.gameObject.SetActive(true);
            customCutsceneDirector.time = 0;
            customCutsceneDirector.Play();

            float targetDuration = customCutsceneDirector.duration > 0.05 ? (float)customCutsceneDirector.duration : duration;
            yield return new WaitForSecondsRealtime(targetDuration);

            customCutsceneDirector.Stop();
            Finish(onComplete);
            yield break;
        }

        // ทางเลือก 2: ใช้ Custom UI Overlay ที่ทีมออกแบบเอง
        if (customOverlayRoot != null)
        {
            customOverlayRoot.SetActive(true);
            yield return new WaitForSecondsRealtime(duration);
            customOverlayRoot.SetActive(false);
            Finish(onComplete);
            yield break;
        }

        // ทางเลือก 3: Procedural Jumpscare Overlay (พร้อมเทสทันทีแม้ยังไม่มีอาร์ตคัตซีน)
        EnsureRuntimeOverlay();

        Sprite spriteToShow = customJumpscareSprite != null ? customJumpscareSprite : fallbackSprite;
        if (scareImage != null)
        {
            scareImage.sprite = spriteToShow;
            scareImage.enabled = spriteToShow != null;
            scareImage.color = new Color(0.95f, 0.88f, 0.92f, 1f);
            scareImage.preserveAspect = true;
        }

        runtimeCanvas.gameObject.SetActive(true);

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);

            // สลับแฟลชแดง/ดำเร็วๆ ช่วงพุ่งเข้าหน้า
            if (bgImage != null)
            {
                bool strobe = ((int)(elapsed * 28f)) % 2 == 0 && t < 0.75f;
                bgImage.color = strobe ? flashBgColor : darkBgColor;
            }

            // ซูมพุ่งเข้ากล้อง + สั่นแรง
            if (scareRect != null)
            {
                float easeOut = 1f - Mathf.Pow(1f - t, 3f);
                float scale = Mathf.Lerp(startScale, endScale, easeOut);
                scareRect.localScale = new Vector3(scale, scale, 1f);

                float amp = shakePixels * Mathf.Lerp(1.35f, 0.65f, t);
                scareRect.anchoredPosition = UnityEngine.Random.insideUnitCircle * amp;
                scareRect.localRotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(-7f, 7f));
            }

            if (scareImage != null)
            {
                // กระพริบโทนแดงเลือดชั่วขณะ
                float redTint = (Mathf.Sin(elapsed * 55f) * 0.5f + 0.5f);
                scareImage.color = Color.Lerp(new Color(0.18f, 0.05f, 0.08f, 1f), new Color(1f, 0.85f, 0.85f, 1f), redTint);
            }

            yield return null;
        }

        runtimeCanvas.gameObject.SetActive(false);
        Finish(onComplete);
    }

    private void Finish(Action onComplete)
    {
        AnyActive = false;
        playRoutine = null;
        onComplete?.Invoke();
    }

    private void StopAndCleanup()
    {
        if (playRoutine != null)
        {
            StopCoroutine(playRoutine);
            playRoutine = null;
        }
        if (runtimeCanvas != null) runtimeCanvas.gameObject.SetActive(false);
        if (customOverlayRoot != null) customOverlayRoot.SetActive(false);
        AnyActive = false;
    }

    private void Play2DSound(AudioClip clip, float volume)
    {
        if (clip == null) return;
        if (audio2D == null)
        {
            audio2D = gameObject.AddComponent<AudioSource>();
            audio2D.playOnAwake = false;
            audio2D.spatialBlend = 0f;
            audio2D.ignoreListenerPause = true;
        }
        audio2D.PlayOneShot(clip, Mathf.Clamp01(volume));
    }

    private void EnsureRuntimeOverlay()
    {
        if (runtimeCanvas != null) return;

        GameObject canvasObj = new GameObject("WhisperJumpscare_OverlayCanvas");
        canvasObj.transform.SetParent(transform, false);

        runtimeCanvas = canvasObj.AddComponent<Canvas>();
        runtimeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        runtimeCanvas.sortingOrder = 950;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // พื้นหลังมืด/แฟลชแดง
        GameObject bgObj = new GameObject("Backdrop");
        bgObj.transform.SetParent(canvasObj.transform, false);
        RectTransform bgRect = bgObj.AddComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;
        bgImage = bgObj.AddComponent<Image>();
        bgImage.color = darkBgColor;
        bgImage.raycastTarget = false;

        // รูปหน้า Whisper ซูมพุ่งเข้ากล้อง
        GameObject faceObj = new GameObject("WhisperScareImage");
        faceObj.transform.SetParent(canvasObj.transform, false);
        scareRect = faceObj.AddComponent<RectTransform>();
        scareRect.anchorMin = new Vector2(0.5f, 0.5f);
        scareRect.anchorMax = new Vector2(0.5f, 0.5f);
        scareRect.sizeDelta = new Vector2(720f, 720f);
        scareRect.anchoredPosition = Vector2.zero;
        scareImage = faceObj.AddComponent<Image>();
        scareImage.raycastTarget = false;

        canvasObj.SetActive(false);
    }
}
