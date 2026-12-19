using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// จุดเก็บตะเกียงบนพื้น/โต๊ะ — ผู้เล่นต้องเดินมากด [E] เก็บก่อน ถึงจะเปิดใช้ตะเกียง (PlayerLantern) ได้
///
/// วิธีติดตั้งด่วน: กดเมนู Tools > Lantern > วางจุดเก็บตะเกียง (Lantern Pickup) ในซีนนี้
/// แล้วลากไปวางตรงตำแหน่งที่ต้องการในฉาก (กด Ctrl+S เซฟซีน)
///
/// รองรับระบบเซฟเกม (ISaveable + SaveableEntity) และการย้ายโซน (AreaService):
/// เมื่อเก็บแล้วจะซ่อนเฉพาะโมเดล/แสง/ตัวตรวจจับ (ไม่ Destroy GameObject) เพื่อให้ระบบเซฟจำได้ว่าเก็บไปแล้ว
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(SaveableEntity))]
public class LanternPickup : MonoBehaviour, ISaveable
{
    [Header("การเก็บ (Interaction)")]
    [Tooltip("คีย์ข้อความใน LocalizationData.csv (PROMPT_PICKUP = เก็บ)")]
    public string promptLabelKey = "PROMPT_PICKUP";
    [Tooltip("ความสูงของป้าย [E] เก็บ เหนือจุดวางตะเกียง (เมตร)")]
    public float promptHeight = 1.25f;
    [Tooltip("เปิดไฟตะเกียงให้ติดทันทีหลังเก็บเสร็จ")]
    public bool turnOnWhenPickedUp = true;
    [Tooltip("ติ๊ก = เดินชนแล้วเก็บเองอัตโนมัติ · ไม่ติ๊ก = ต้องกดปุ่ม [E] เก็บ")]
    public bool autoPickupOnEnter = false;

    [Header("ผลเพิ่มเติมตอนเก็บ (เว้นว่างได้)")]
    [Tooltip("Story Flag ที่จะตั้งค่าให้เป็น true เมื่อเก็บตะเกียง (ถ้ามี)")]
    public StoryFlagId grantFlag;
    [Tooltip("Key Item ที่จะเพิ่มเข้าคลังเมื่อเก็บตะเกียง (ถ้ามี)")]
    public KeyItemData grantKeyItem;
    [Tooltip("Event เสริมตอนเก็บ เช่น เล่นบทพูด หรือขึ้น Tutorial")]
    public UnityEvent onPickedUp;

    [Header("หน้าตาและแสงล่อสายตา")]
    [Tooltip("กลุ่มโมเดล/สไปรท์ที่จะซ่อนเมื่อเก็บแล้ว (เว้นว่าง = ซ่อน Renderer และ Light ลูกทั้งหมดอัตโนมัติ)")]
    public GameObject visualRoot;
    [Tooltip("แสงอุ่นๆ บนตัวตะเกียงที่วางอยู่ เพื่อให้มองเห็นชัดในห้องมืด")]
    public Light glowLight;
    [Min(0f)] public float glowBaseIntensity = 2.6f;
    [Range(0f, 0.35f)] public float glowFlickerAmount = 0.14f;
    [Min(0.5f)] public float glowFlickerSpeed = 5.5f;
    [Tooltip("ลอยขึ้นลงเบาๆ ให้รู้ว่าเป็นของเก็บได้ (0 = นิ่งสนิท)")]
    [Range(0f, 0.25f)] public float bobAmplitude = 0.05f;
    [Min(0.2f)] public float bobSpeed = 2.2f;

    [Header("เสียง (เว้นว่างได้)")]
    public AudioClip pickupSound;
    [Range(0f, 1f)] public float soundVolume = 0.85f;

    public bool IsCollected => collected;

    private bool collected;
    private bool playerNear;
    private Collider triggerCol;
    private Vector3 visualStartLocalPos;
    private float flickerSeed;

    [Serializable]
    private struct SaveState
    {
        public bool collected;
    }

    private void Awake()
    {
        flickerSeed = UnityEngine.Random.Range(0f, 1000f);

        foreach (Collider c in GetComponents<Collider>())
        {
            if (c.isTrigger) { triggerCol = c; break; }
        }
        if (triggerCol == null)
        {
            SphereCollider sc = gameObject.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 1.65f;
            triggerCol = sc;
        }

        if (visualRoot != null)
            visualStartLocalPos = visualRoot.transform.localPosition;
        if (glowLight == null)
            glowLight = GetComponentInChildren<Light>(true);
    }

    private void Update()
    {
        if (collected)
        {
            HidePrompt();
            return;
        }

        UpdateVisualEffects();

        if (!playerNear || autoPickupOnEnter || !CanInteractNow())
        {
            HidePrompt();
            return;
        }

        IInteractPromptService prompt = ServiceLocator.GetOptional<IInteractPromptService>();
        if (prompt != null)
        {
            prompt.Show(this, transform, Vector3.up * promptHeight, PromptKey.Pickup, promptLabelKey);
        }

        if (InteractInput.PickupPressed)
        {
            if (prompt != null && prompt.IsOtherShown(this, PromptKey.Pickup))
                return;

            GameObject player = GameObject.FindGameObjectWithTag("Player");
            Collect(player);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (collected || !other.CompareTag("Player")) return;
        playerNear = true;

        if (autoPickupOnEnter && CanInteractNow())
        {
            Collect(other.gameObject);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (!other.CompareTag("Player")) return;
        playerNear = false;
        HidePrompt();
    }

    private void OnDisable()
    {
        playerNear = false;
        HidePrompt();
    }

    private bool CanInteractNow()
    {
        if (PauseManager.Instance != null && PauseManager.Instance.IsPaused) return false;
        if (GameplayInputGate.Blocked || JournalController.IsAnyOpen) return false;
        if (HidingSpot.IsPlayerHidden) return false;
        if (StoryCloseUpView.Active != null) return false;
        if (StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying) return false;
        if (AreaService.IsTraveling) return false;
        return true;
    }

    /// <summary>เก็บตะเกียง (เรียกจากผู้เล่นกด E / เดินชน / หรือ UnityEvent)</summary>
    public void Collect(GameObject player = null)
    {
        if (collected) return;
        collected = true;
        playerNear = false;
        HidePrompt();

        UnlockPlayerLantern(player, turnOnWhenPickedUp);

        if (grantFlag != null)
            ServiceLocator.GetOptional<IStoryFlags>()?.Set(grantFlag);

        if (grantKeyItem != null)
            ServiceLocator.GetOptional<IKeyItemHolder>()?.Add(grantKeyItem);

        PlayPickupSound();
        ApplyCollectedVisuals(true);
        onPickedUp?.Invoke();

        Debug.Log("<color=#ffd966>🏮 [LanternPickup] เก็บตะเกียงแล้ว! กด [F] เปิด/ปิด · กด [Q] ค้าง (หรือคลิกขวาตอนมือเปล่า) ชูส่องแสงจ้า</color>", this);
    }

    private static void UnlockPlayerLantern(GameObject player, bool turnOn)
    {
        PlayerLantern lantern = PlayerLantern.Instance;
        if (lantern == null && player != null)
            lantern = player.GetComponent<PlayerLantern>();

        if (lantern == null)
        {
            if (player == null) player = GameObject.FindGameObjectWithTag("Player");
            if (player != null)
            {
                lantern = player.AddComponent<PlayerLantern>();
                lantern.startUnlocked = false;
            }
        }

        if (lantern != null)
            lantern.UnlockLantern(turnOn);
        else
            Debug.LogWarning("[LanternPickup] ไม่พบ PlayerLantern หรือ Player ในซีน — กรุณาติดตั้ง PlayerLantern บนตัวผู้เล่น");
    }

    private void ApplyCollectedVisuals(bool isCollected)
    {
        if (triggerCol != null) triggerCol.enabled = !isCollected;

        if (visualRoot != null)
        {
            visualRoot.SetActive(!isCollected);
            return;
        }

        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            r.enabled = !isCollected;
        foreach (Light l in GetComponentsInChildren<Light>(true))
            l.enabled = !isCollected;
    }

    private void UpdateVisualEffects()
    {
        if (visualRoot != null && bobAmplitude > 0f)
        {
            float dy = Mathf.Sin(Time.time * bobSpeed + flickerSeed) * bobAmplitude;
            visualRoot.transform.localPosition = visualStartLocalPos + new Vector3(0f, dy, 0f);
        }

        if (glowLight != null && glowBaseIntensity > 0f)
        {
            float n = (Mathf.PerlinNoise(Time.time * glowFlickerSpeed + flickerSeed, 0.71f) - 0.5f) * 2f;
            glowLight.intensity = Mathf.Max(0.1f, glowBaseIntensity * (1f + n * glowFlickerAmount));
        }
    }

    private void PlayPickupSound()
    {
        if (pickupSound == null) return;
        IAudioService audio = ServiceLocator.GetOptional<IAudioService>();
        if (audio != null)
        {
            audio.PlaySFX(pickupSound, transform.position, soundVolume, false);
            return;
        }
        AudioSource.PlayClipAtPoint(pickupSound, transform.position, soundVolume);
    }

    private void HidePrompt()
    {
        ServiceLocator.GetOptional<IInteractPromptService>()?.Hide(this);
    }

    // ───────────────────────── Save / Load (ISaveable) ─────────────────────────

    public string CaptureState()
    {
        return JsonUtility.ToJson(new SaveState { collected = collected });
    }

    public void RestoreState(string stateJson)
    {
        if (string.IsNullOrEmpty(stateJson)) return;
        SaveState data = JsonUtility.FromJson<SaveState>(stateJson);
        collected = data.collected;
        ApplyCollectedVisuals(collected);

        if (collected)
        {
            HidePrompt();
            UnlockPlayerLantern(null, turnOn: false);
        }
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        float r = 1.65f;
        SphereCollider sc = GetComponent<SphereCollider>();
        if (sc != null) r = sc.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z);

        Gizmos.color = new Color(1f, 0.80f, 0.25f, 0.7f);
        Gizmos.DrawWireSphere(transform.position, r);
    }
#endif
}
