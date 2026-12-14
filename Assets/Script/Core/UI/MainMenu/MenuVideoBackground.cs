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
    [Tooltip("ภาพนิ่งสำรอง (เว้นว่างได้) — แสดงแทนหากเครื่องผู้เล่นถอดรหัสวิดีโอไม่ได้ จะได้ไม่จอดำ")]
    [SerializeField] private Texture fallbackTexture;
    [Tooltip("รอวิดีโอเริ่มสูงสุดกี่วินาทีก่อนสลับไปภาพสำรอง")]
    [Min(1f)] [SerializeField] private float prepareTimeoutSeconds = 5f;

    private RawImage image;
    private VideoPlayer player;
    private Texture videoTexture;
    private Coroutine fade;
    private Coroutine watchdog;
    private bool videoShown;
    private bool retriedMuted;

    private void Awake()
    {
        image = GetComponent<RawImage>();
        player = GetComponent<VideoPlayer>();
        videoTexture = image.texture;
        image.enabled = false;

        player.playOnAwake = false;
        player.prepareCompleted += OnPrepared;
        player.started += OnStarted;
        player.errorReceived += OnErrorReceived;

        ConfigureAudio(useAudio: audioOut != null);
    }

    private void OnDestroy()
    {
        if (player != null)
        {
            player.prepareCompleted -= OnPrepared;
            player.started -= OnStarted;
            player.errorReceived -= OnErrorReceived;
        }
    }

    private void Start()
    {
        if (audioOut != null && audioOut.outputAudioMixerGroup == null
            && ServiceLocator.GetOptional<IAudioService>() is AudioService service && service.bgmMixerGroup != null)
            audioOut.outputAudioMixerGroup = service.bgmMixerGroup;

        EnsureTargetTexture();
        StartPrepare();
    }

    private void Update()
    {
        // กันกรณี event started ยิงก่อนหรือหลุดเฟรม: ถ้าเล่นอยู่และมีเฟรมแล้วให้เปิดภาพทันที
        if (!videoShown && player != null && player.isPlaying && player.frame >= 0)
            ShowVideo();
    }

    private void ConfigureAudio(bool useAudio)
    {
        player.Stop();
        if (useAudio && audioOut != null)
        {
            player.audioOutputMode = VideoAudioOutputMode.AudioSource;
            player.controlledAudioTrackCount = 1;
            player.EnableAudioTrack(0, true);
            player.SetTargetAudioSource(0, audioOut);
            audioOut.volume = 0f;
        }
        else
        {
            player.audioOutputMode = VideoAudioOutputMode.None;
        }
    }

    private void EnsureTargetTexture()
    {
        if (player.targetTexture != null && !player.targetTexture.IsCreated())
            player.targetTexture.Create();
        if (videoTexture != null && image.texture == null)
            image.texture = videoTexture;
    }

    private void StartPrepare()
    {
        if (player.clip == null && string.IsNullOrEmpty(player.url))
        {
            ShowFallback("ไม่ได้ใส่ VideoClip/URL");
            return;
        }

        if (watchdog != null) StopCoroutine(watchdog);
        watchdog = StartCoroutine(PrepareWatchdogRoutine());
        player.Prepare();
    }

    private void OnPrepared(VideoPlayer vp)
    {
        if (vp != null && !vp.isPlaying) vp.Play();
    }

    private void OnStarted(VideoPlayer vp) => ShowVideo();

    private void OnErrorReceived(VideoPlayer vp, string message)
    {
        Debug.LogWarning($"[MenuVideoBackground] วิดีโอเมนูมีปัญหา: {message}", this);

        // เครื่องบางเครื่องล้มเพราะตัวถอดรหัสเสียงของ .mov (lpcm) → ลองเล่นใหม่แบบปิดเสียงก่อนยอมแพ้
        if (!retriedMuted && audioOut != null && vp.audioOutputMode != VideoAudioOutputMode.None)
        {
            retriedMuted = true;
            Debug.LogWarning("[MenuVideoBackground] ลองเปิดวิดีโอเมนูใหม่แบบปิดเสียง...", this);
            ConfigureAudio(useAudio: false);
            StartPrepare();
            return;
        }

        ShowFallback(message);
    }

    private IEnumerator PrepareWatchdogRoutine()
    {
        float deadline = Time.unscaledTime + prepareTimeoutSeconds;
        while (!videoShown && Time.unscaledTime < deadline) yield return null;
        if (!videoShown)
        {
            if (!retriedMuted && audioOut != null && player.audioOutputMode != VideoAudioOutputMode.None)
            {
                retriedMuted = true;
                Debug.LogWarning("[MenuVideoBackground] วิดีโอเมนูเตรียมช้าเกินกำหนด — ลองเปิดใหม่แบบปิดเสียง", this);
                ConfigureAudio(useAudio: false);
                watchdog = null;
                StartPrepare();
                yield break;
            }
            ShowFallback("เตรียมวิดีโอเกินเวลาที่กำหนด");
        }
        watchdog = null;
    }

    private void ShowVideo()
    {
        if (videoShown) return;
        videoShown = true;
        if (watchdog != null) { StopCoroutine(watchdog); watchdog = null; }
        if (videoTexture != null) image.texture = videoTexture;
        image.enabled = true;
        if (player.audioOutputMode == VideoAudioOutputMode.AudioSource)
            FadeTo(volume, fadeInSeconds);
    }

    private void ShowFallback(string reason)
    {
        if (videoShown) return;
        Debug.LogWarning($"[MenuVideoBackground] แสดงภาพสำรองแทนวิดีโอ ({reason})", this);
        if (fallbackTexture != null)
        {
            image.texture = fallbackTexture;
            image.enabled = true;
        }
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
