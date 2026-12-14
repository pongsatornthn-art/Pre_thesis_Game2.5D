using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// ระบบจำกัดระยะการมองเห็นช่วง PTSD สไตล์ Darkwood:
///   • โลกปกติ (ช่วงสืบสวน): ปิดสนิท — มุมมองเปิดโล่งเหมือนเดิม 100%
///   • โลก PTSD: เฟดความมืดคลุมรอบนอก เหลือวงมองเห็นใกล้ตัว + กรวยสายตาหันตามเมาส์ (กดดันขึ้น)
///   • ซ่อนอัตโนมัติเมื่อเข้ามุมกล้อง First-Person (ตู้แอบ/โต๊ะเซฟ/ปริศนาชั้นหนังสือ) หรือ Close-Up
///
/// ทำงานอัตโนมัติเมื่อเริ่มเกม (แบบเดียวกับ PTSDHighlight)
/// อยากปรับค่ามุม/ระยะ/ความมืดใน Inspector: กด Tools > Stealth > สร้างตัวปรับมุมมอง PTSD (Darkwood Vision)
/// </summary>
public class PTSDVisionLimiter : MonoBehaviour
{
    [Header("เปิด/ปิด & โหมด PTSD")]
    [Tooltip("เปิดใช้ระบบจำกัดมุมมองตอนเป็น PTSD")]
    public bool enabledInPtsd = true;
    [Tooltip("ติ๊ก = ใช้เฉพาะโหมด PTSD เอาชีวิตรอด (Type A) · ไม่ติ๊ก = ใช้ทั้ง Type A และ Type B")]
    public bool onlyInSurvivalPtsd = false;

    [Header("ระยะการมองเห็น (หน่วยเมตรในโลกจริง)")]
    [Tooltip("รัศมีวงกลมรอบตัวที่มองเห็นเสมอ (เมตร)")]
    [Min(0.5f)] public float nearRadiusMeters = 2.8f;
    [Tooltip("ขอบเบลอของวงรอบตัว (เมตร)")]
    [Min(0.2f)] public float nearSoftnessMeters = 1.6f;
    [Tooltip("ระยะกรวยสายตาด้านหน้าสไตล์ Darkwood (เมตร)")]
    [Min(1f)] public float coneRangeMeters = 10.5f;
    [Tooltip("ความกว้างกรวยสายตาทั้งหมด (องศา)")]
    [Range(20f, 160f)] public float coneAngleDegrees = 78f;
    [Tooltip("ขอบฟุ้งด้านข้างของกรวย (องศาต่อข้าง)")]
    [Range(2f, 40f)] public float coneEdgeSoftnessDegrees = 18f;

    [Header("สีความมืด & ความนุ่มนวล")]
    [Tooltip("สีและความทึบของเงามืดนอกกรวยสายตา (Alpha 0.82–0.90 กำลังดี ยังพอมองเห็นเค้าโครงกำแพง)")]
    public Color darknessColor = new Color(0.015f, 0.015f, 0.03f, 0.85f);
    [Tooltip("ความเร็วหันกรวยตามเมาส์")]
    [Min(1f)] public float aimTurnSpeed = 14f;
    [Tooltip("ความเร็วเฟดเข้า/ออกตอนสลับโลก (วินาที)")]
    [Min(0.05f)] public float fadeSeconds = 0.65f;
    [Tooltip("Sorting Order ของ Canvas (ต่ำกว่า HUD/สมุด/Pause)")]
    public int canvasSortingOrder = 5;

    [Header("อ้างอิง (เว้นว่าง = หาเอง)")]
    [SerializeField] private Shader maskShader;

    private static PTSDVisionLimiter instance;

    private Canvas overlayCanvas;
    private RawImage overlayImage;
    private Material runtimeMat;

    private Transform cachedPlayer;
    private AimResolver cachedAim;
    private Vector2 smoothedAimScreen = Vector2.up;
    private float intensity;

    private static readonly int ID_DarknessColor = Shader.PropertyToID("_DarknessColor");
    private static readonly int ID_PlayerUV = Shader.PropertyToID("_PlayerUV");
    private static readonly int ID_AimDir = Shader.PropertyToID("_AimDir");
    private static readonly int ID_Aspect = Shader.PropertyToID("_Aspect");
    private static readonly int ID_NearRadius = Shader.PropertyToID("_NearRadius");
    private static readonly int ID_NearSoftness = Shader.PropertyToID("_NearSoftness");
    private static readonly int ID_ConeRange = Shader.PropertyToID("_ConeRange");
    private static readonly int ID_ConeInnerCos = Shader.PropertyToID("_ConeInnerCos");
    private static readonly int ID_ConeOuterCos = Shader.PropertyToID("_ConeOuterCos");
    private static readonly int ID_Intensity = Shader.PropertyToID("_Intensity");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (instance != null) return;
        instance = FindFirstObjectByType<PTSDVisionLimiter>();
        if (instance != null) return;

        GameObject go = new GameObject("[PTSDVisionLimiter]") { hideFlags = HideFlags.HideInHierarchy };
        DontDestroyOnLoad(go);
        instance = go.AddComponent<PTSDVisionLimiter>();
    }

    private void Awake()
    {
        if (instance != null && instance != this) { Destroy(this); return; }
        instance = this;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (runtimeMat != null) Destroy(runtimeMat);
        if (overlayCanvas != null) Destroy(overlayCanvas.gameObject);
        if (instance == this) instance = null;
    }

    private void OnSceneLoaded(Scene s, LoadSceneMode m)
    {
        cachedPlayer = null;
        cachedAim = null;
        intensity = 0f;
        if (overlayCanvas != null) overlayCanvas.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        bool wantActive = ShouldLimitVision();
        float target = wantActive ? 1f : 0f;
        float rate = fadeSeconds > 0.01f ? (1f / fadeSeconds) : 100f;
        intensity = Mathf.MoveTowards(intensity, target, rate * Time.unscaledDeltaTime);

        if (intensity <= 0.001f)
        {
            if (overlayCanvas != null && overlayCanvas.gameObject.activeSelf)
                overlayCanvas.gameObject.SetActive(false);
            return;
        }

        if (!EnsureOverlay()) return;

        Camera cam = Camera.main;
        Transform player = FindPlayer();
        if (cam == null || player == null)
        {
            overlayCanvas.gameObject.SetActive(false);
            return;
        }

        if (!overlayCanvas.gameObject.activeSelf) overlayCanvas.gameObject.SetActive(true);
        UpdateShaderParams(cam, player);
    }

    private bool ShouldLimitVision()
    {
        if (!enabledInPtsd) return false;

        // อยู่ในโหมด First-Person (ตู้แอบ/โต๊ะเซฟ/วิทยุ/ปริศนาชั้นหนังสือ) หรือ Close-Up → ไม่บังมุมกล้อง
        if (HidingSpot.IsPlayerHidden) return false;
        FirstPersonModeController fp = FirstPersonModeController.Instance;
        if (fp != null && fp.IsShowingFirstPersonCamera) return false;
        if (StoryCloseUpView.Active != null) return false;
        if (MinigameBase.AnyRunning || SafeMinigame.AnyActive) return false;

        // เช็คสถานะโลก PTSD (ใช้ VisibleWorld เมื่อมี เพื่อสลับพร้อมจอมืดพอดี)
        IWorldModeService world = ServiceLocator.GetOptional<IWorldModeService>();
        if (world != null)
        {
            WorldMode w = world.VisibleWorld != WorldMode.Real ? world.VisibleWorld : world.Mode;
            if (w == WorldMode.Real) return false;
            if (onlyInSurvivalPtsd && w != WorldMode.PtsdSurvival) return false;
            return true;
        }

        PTSDManager pm = PTSDManager.Instance;
        if (pm == null || pm.currentMode == PTSDMode.None) return false;
        if (onlyInSurvivalPtsd && pm.currentMode != PTSDMode.Survival_TypeA) return false;
        return true;
    }

    private void UpdateShaderParams(Camera cam, Transform player)
    {
        Vector3 chestPos = player.position + Vector3.up * 0.9f;
        Vector3 playerVP = cam.WorldToViewportPoint(chestPos);
        if (playerVP.z < 0.01f)
        {
            runtimeMat.SetFloat(ID_Intensity, 0f);
            return;
        }

        float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f;

        // คำนวณสเกล 1 เมตร → หน่วย UV บนจอ ณ ระยะของตัวผู้เล่น (ปรับอัตโนมัติทุกความละเอียด/ระยะกล้อง)
        Vector3 rightOffsetVP = cam.WorldToViewportPoint(chestPos + cam.transform.right * 1f);
        Vector2 meterDelta = new Vector2((rightOffsetVP.x - playerVP.x) * aspect, rightOffsetVP.y - playerVP.y);
        float uvPerMeter = Mathf.Max(meterDelta.magnitude, 0.01f);

        // หาทิศทางสายตาบนจอจากเมาส์ (ผ่าน AimResolver เดิมของเกม หรือพิกัดเมาส์บนจอโดยตรง)
        Vector2 desiredDir = ComputeAimScreenDir(cam, player, chestPos, playerVP, aspect);
        if (desiredDir.sqrMagnitude > 0.0001f)
        {
            float t = 1f - Mathf.Exp(-aimTurnSpeed * Time.unscaledDeltaTime);
            smoothedAimScreen = Vector2.Lerp(smoothedAimScreen, desiredDir.normalized, t).normalized;
        }

        float halfRad = (coneAngleDegrees * 0.5f) * Mathf.Deg2Rad;
        float outerRad = Mathf.Min(179f, coneAngleDegrees * 0.5f + coneEdgeSoftnessDegrees) * Mathf.Deg2Rad;
        float innerCos = Mathf.Cos(halfRad);
        float outerCos = Mathf.Cos(outerRad);
        if (outerCos >= innerCos) outerCos = innerCos - 0.01f;

        runtimeMat.SetColor(ID_DarknessColor, darknessColor);
        runtimeMat.SetVector(ID_PlayerUV, new Vector4(playerVP.x, playerVP.y, 0f, 0f));
        runtimeMat.SetVector(ID_AimDir, new Vector4(smoothedAimScreen.x, smoothedAimScreen.y, 0f, 0f));
        runtimeMat.SetFloat(ID_Aspect, aspect);
        runtimeMat.SetFloat(ID_NearRadius, nearRadiusMeters * uvPerMeter);
        runtimeMat.SetFloat(ID_NearSoftness, nearSoftnessMeters * uvPerMeter);
        runtimeMat.SetFloat(ID_ConeRange, coneRangeMeters * uvPerMeter);
        runtimeMat.SetFloat(ID_ConeInnerCos, innerCos);
        runtimeMat.SetFloat(ID_ConeOuterCos, outerCos);
        runtimeMat.SetFloat(ID_Intensity, intensity);
    }

    private Vector2 ComputeAimScreenDir(Camera cam, Transform player, Vector3 chestPos, Vector3 playerVP, float aspect)
    {
        if (cachedAim == null) cachedAim = player.GetComponentInChildren<AimResolver>();
        if (cachedAim != null)
        {
            Vector3 aimWorld = cachedAim.GetAimPoint(chestPos.y);
            Vector3 diff = aimWorld - chestPos;
            diff.y = 0f;
            if (diff.sqrMagnitude > 0.04f)
            {
                Vector3 aheadVP = cam.WorldToViewportPoint(chestPos + diff.normalized);
                Vector2 dir = new Vector2((aheadVP.x - playerVP.x) * aspect, aheadVP.y - playerVP.y);
                if (dir.sqrMagnitude > 0.00001f) return dir.normalized;
            }
        }

        // สำรอง: ใช้ตำแหน่งเมาส์บนจอเทียบกับตำแหน่งผู้เล่นโดยตรง
        if (Screen.width > 0 && Screen.height > 0)
        {
            Vector2 mouseVP = new Vector2(Input.mousePosition.x / Screen.width, Input.mousePosition.y / Screen.height);
            Vector2 dir = new Vector2((mouseVP.x - playerVP.x) * aspect, mouseVP.y - playerVP.y);
            if (dir.sqrMagnitude > 0.0004f) return dir.normalized;
        }

        return smoothedAimScreen;
    }

    private bool EnsureOverlay()
    {
        if (overlayCanvas != null && runtimeMat != null) return true;

        if (maskShader == null) maskShader = Resources.Load<Shader>("Shaders/PTSDVisionMask");
        if (maskShader == null) maskShader = Shader.Find("Custom/PTSDVisionMask");
        if (maskShader == null)
        {
            Debug.LogError("[PTSDVisionLimiter] หา shader 'Resources/Shaders/PTSDVisionMask.shader' ไม่เจอ", this);
            enabled = false;
            return false;
        }

        runtimeMat = new Material(maskShader) { name = "PTSDVisionMask_Runtime", hideFlags = HideFlags.DontSave };

        GameObject root = new GameObject("[PTSDVisionOverlay]", typeof(RectTransform), typeof(Canvas));
        DontDestroyOnLoad(root);
        overlayCanvas = root.GetComponent<Canvas>();
        overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        overlayCanvas.sortingOrder = canvasSortingOrder;

        GameObject imgGo = new GameObject("Mask", typeof(RectTransform), typeof(RawImage));
        imgGo.transform.SetParent(root.transform, false);
        RectTransform rt = imgGo.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        overlayImage = imgGo.GetComponent<RawImage>();
        overlayImage.texture = Texture2D.whiteTexture;
        overlayImage.color = Color.white;
        overlayImage.material = runtimeMat;
        overlayImage.raycastTarget = false;

        root.SetActive(false);
        return true;
    }

    private Transform FindPlayer()
    {
        if (cachedPlayer == null)
        {
            PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
            if (pm != null) cachedPlayer = pm.transform;
        }
        return cachedPlayer;
    }
}
