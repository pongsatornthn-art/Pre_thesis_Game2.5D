using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// [Claude 2026-11-28] วิดีโอพื้นหลังเมนูหลัก (Menu.mov) — ซ่อนภาพไว้จนกว่าวิดีโอเริ่มเล่นจริง
/// กันจอขาวแว้บตอนเปิดเมนู (Render Texture ยังว่างก่อนเฟรมแรกมา) · ใต้ภาพมี Background สีเข้มรองไว้
/// แปะที่ตัวเดียวกับ RawImage + VideoPlayer
/// [2026-11-28 รอบ 2] เสียงของวิดีโอ = เสียงบรรยากาศเมนู → ส่งผ่าน AudioSource (กลุ่มเสียงเพลง BGM ตามแถบปรับเสียงในตั้งค่า)
///   ค่อย ๆ ดังตอนเปิด · FadeOut() ให้เมนูเรียกตอนกดเริ่มเกม
/// </summary>
[RequireComponent(typeof(RawImage), typeof(VideoPlayer))]
public class MenuVideoBackground : MonoBehaviour
{
    [Tooltip("AudioSource ที่ใช้เล่นเสียงของวิดีโอ (ว่าง = วิดีโอเงียบ)\nช่อง Output ว่างไว้ได้ — ระบบใส่กลุ่มเสียงเพลง (BGM) ให้เอง")]
    [SerializeField] private AudioSource audioOut;
    [Range(0f, 1f)] [SerializeField] private float volume = 0.8f;
    [Tooltip("ค่อย ๆ ดังขึ้นตอนเปิดเมนูกี่วินาที")]
    [SerializeField] private float fadeInSeconds = 2f;

    private RawImage image;
    private VideoPlayer player;
    private Coroutine fade;

    private void Awake()
    {
        image = GetComponent<RawImage>();
        player = GetComponent<VideoPlayer>();
        image.enabled = false;
        player.started += OnStarted;

        if (audioOut != null)
        {
            // VideoPlayer (Play On Awake) อาจเริ่มเตรียมเล่นก่อนเรา → ตั้งเสียงแล้วไม่ติด · หยุดก่อน ตั้งเสียง แล้ว Start() ค่อยเล่นใหม่
            player.Stop();
            player.audioOutputMode = VideoAudioOutputMode.AudioSource;
            player.controlledAudioTrackCount = 1;
            player.EnableAudioTrack(0, true);
            player.SetTargetAudioSource(0, audioOut);
            audioOut.volume = 0f;
        }
        else player.audioOutputMode = VideoAudioOutputMode.None;
    }

    private void OnDestroy()
    {
        if (player != null) player.started -= OnStarted;
    }

    private void Start()
    {
        if (audioOut != null && audioOut.outputAudioMixerGroup == null
            && ServiceLocator.GetOptional<IAudioService>() is AudioService service && service.bgmMixerGroup != null)
            audioOut.outputAudioMixerGroup = service.bgmMixerGroup;

        if (!player.isPlaying) player.Play();
    }

    private void OnStarted(VideoPlayer vp)
    {
        image.enabled = true;
        FadeTo(volume, fadeInSeconds);
    }

    /// <summary>เสียงวิดีโอค่อย ๆ เงียบ (ตอนเข้าเกม)</summary>
    public void FadeOut(float seconds) => FadeTo(0f, seconds);

    private void FadeTo(float target, float seconds)
    {
        if (audioOut == null) return;
        if (fade != null) StopCoroutine(fade);
        fade = StartCoroutine(FadeRoutine(target, seconds));
    }

    private IEnumerator FadeRoutine(float target, float seconds)
    {
        float start = audioOut.volume;
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            audioOut.volume = Mathf.Lerp(start, target, t / seconds);
            yield return null;
        }
        audioOut.volume = target;
        fade = null;
    }
}
