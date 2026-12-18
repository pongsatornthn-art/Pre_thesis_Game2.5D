using UnityEngine;

/// <summary>
/// [2026-12-18 นา] ภาพคลื่นโซนาตอนกด Q สแกน — คลื่นแผ่ออกจากกล้องไปตามผนัง/ของในฉาก ของเควสเรืองตอนคลื่นไปถึง
///
/// วางในซีน 1 ตัว: Quad ที่ใส่วัสดุ shader "Custom/SonarScan" (ปิด MeshCollider) + สคริปต์นี้
///   ตอนสแกน: ย้าย Quad ไปแปะหน้ากล้องที่ใช้อยู่ · เปิดภาพ · จบแล้วปิดภาพและย้ายกลับที่เดิม
///   ค่าความเร็ว/ระยะ/เวลาเรือง ปรับที่นี่ (PuzzleScan อ่านไปใช้จับเวลาว่าของชิ้นไหนเรืองเมื่อไหร่)
/// </summary>
[RequireComponent(typeof(MeshRenderer))]
public class SonarScanEffect : MonoBehaviour
{
    public static SonarScanEffect Instance { get; private set; }

    [Header("คลื่น")]
    [Tooltip("คลื่นวิ่งเร็วแค่ไหน (เมตร/วินาที)")]
    [Min(0.5f)] public float speed = 4f;
    [Tooltip("คลื่นไปไกลสุดกี่เมตร (ของที่ไกลกว่านี้ไม่เรือง)")]
    [Min(1f)] public float maxRange = 10f;
    [Tooltip("คลื่นไปถึงแล้ว ของเรืองค้างกี่วินาที")]
    [Min(0.2f)] public float glowHoldSeconds = 2.5f;

    [Header("หน้าตา")]
    [ColorUsage(false, true)] public Color waveColor = new Color(0.6f, 0.85f, 1f, 1f);
    [Tooltip("ความหนาขอบคลื่น (เมตร)")]
    [Min(0.02f)] public float frontWidth = 0.25f;
    [Tooltip("แสงจางๆ ที่ลากตามหลังคลื่น (เมตร)")]
    [Min(0f)] public float trailLength = 1.2f;
    [Range(0f, 1f)] public float trailStrength = 0.2f;

    [Header("เสียง (เว้นว่างได้)")]
    public AudioClip scanSound;
    [Range(0f, 1f)] public float scanVolume = 0.8f;

    private MeshRenderer meshRenderer;
    private Material mat;
    private Transform homeParent;
    private Camera playingCam;

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int RadiusId = Shader.PropertyToID("_Radius");
    private static readonly int BandId = Shader.PropertyToID("_Band");
    private static readonly int TrailId = Shader.PropertyToID("_Trail");
    private static readonly int TrailStrengthId = Shader.PropertyToID("_TrailStrength");
    private static readonly int MaxRangeId = Shader.PropertyToID("_MaxRange");
    private static readonly int FadeId = Shader.PropertyToID("_Fade");
    private static readonly int OriginId = Shader.PropertyToID("_Origin");

    private void Awake()
    {
        meshRenderer = GetComponent<MeshRenderer>();
        mat = meshRenderer.material;   // ก๊อปวัสดุตอนเล่น ไม่แก้ไฟล์วัสดุจริง
        meshRenderer.enabled = false;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        homeParent = transform.parent;
    }

    private void OnEnable() => Instance = this;
    private void OnDisable() { if (Instance == this) Instance = null; Stop(); }

    /// <summary>เริ่มคลื่นจากกล้องนี้ (PuzzleScan เรียก)</summary>
    public void Play(Camera cam)
    {
        if (cam == null) return;
        playingCam = cam;
        transform.SetParent(cam.transform, false);
        transform.localRotation = Quaternion.identity;
        FitToCamera(cam);
        gameObject.layer = FirstVisibleLayer(cam);
        meshRenderer.enabled = true;

        if (scanSound != null)
            ServiceLocator.GetOptional<IAudioService>()?.PlaySFX(scanSound, cam.transform.position, scanVolume, false);
    }

    public void Stop()
    {
        if (meshRenderer != null) meshRenderer.enabled = false;
        if (playingCam != null && this != null && gameObject.activeInHierarchy) transform.SetParent(homeParent, false);
        playingCam = null;
    }

    private void LateUpdate()
    {
        if (playingCam == null) return;
        if (!PuzzleScan.Active || !playingCam.isActiveAndEnabled) { Stop(); return; }

        FitToCamera(playingCam);
        float radius = PuzzleScan.WaveRadius;
        // คลื่นไปสุดระยะแล้ว = ค่อยๆ จาง (ของยังเรืองค้างตามเวลา)
        float fade = Mathf.Clamp01((maxRange - radius) / (maxRange * 0.25f) + 0.0001f);

        mat.SetColor(ColorId, waveColor);
        mat.SetFloat(RadiusId, radius);
        mat.SetFloat(BandId, frontWidth);
        mat.SetFloat(TrailId, trailLength);
        mat.SetFloat(TrailStrengthId, trailStrength);
        mat.SetFloat(MaxRangeId, maxRange);
        mat.SetFloat(FadeId, fade);
        mat.SetVector(OriginId, PuzzleScan.Origin);
    }

    // แปะ Quad ชิดหน้ากล้อง ขยายให้คลุมเต็มจอ
    private void FitToCamera(Camera cam)
    {
        float dist = cam.nearClipPlane + 0.02f;
        float h = cam.orthographic ? cam.orthographicSize * 2f : 2f * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float w = h * cam.aspect;
        transform.localPosition = new Vector3(0f, 0f, dist);
        transform.localScale = new Vector3(w * 1.1f, h * 1.1f, 1f);
    }

    private static int FirstVisibleLayer(Camera cam)
    {
        if ((cam.cullingMask & 1) != 0) return 0;
        for (int i = 0; i < 32; i++) if ((cam.cullingMask & (1 << i)) != 0) return i;
        return 0;
    }
}
