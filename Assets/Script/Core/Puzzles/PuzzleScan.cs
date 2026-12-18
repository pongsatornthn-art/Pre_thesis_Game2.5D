using UnityEngine;

/// <summary>
/// [2026-12-18 นา] ปุ่ม "สแกน" ในมุม FPS (ปริศนา / close-up) — กด Q แล้วคลื่นโซนาแผ่ออกจากกล้อง
/// ของที่ทำได้ตอนนี้เรืองขึ้น "ตอนคลื่นไปถึง" (ใกล้ = เรืองก่อน ไกล = เรืองทีหลัง) แล้วค้างไว้ชั่วครู่
///
/// ตัวกลางเวลา + ระยะ: จับว่าคลื่นไปถึงไหนแล้ว + คูลดาวน์ร่วมกันทุกมุม
/// ภาพคลื่น = SonarScanEffect ในซีน (ไม่มี = ไม่มีภาพคลื่น แต่ของยังเรืองตามจังหวะคลื่นเหมือนเดิม)
/// ใครจะเรืองอะไรตัดสินเองที่ฝั่งปริศนา (BookshelfPuzzle เลือกตามขั้น · CloseUpClickPickup เรืองตัวเอง)
/// </summary>
public static class PuzzleScan
{
    public const KeyCode Key = KeyCode.Q;

    /// <summary>กดแล้วต้องรอกี่วินาทีถึงกดซ้ำได้</summary>
    public static float CooldownSeconds = 3.5f;

    // ค่าตั้งต้นเมื่อไม่มี SonarScanEffect ในซีน
    private const float DefaultSpeed = 4f, DefaultRange = 10f, DefaultHold = 2.5f;

    private static float startTime = -1f;
    private static float nextAllowed = -1f;

    /// <summary>จุดเริ่มคลื่น (ตำแหน่งกล้องตอนกด)</summary>
    public static Vector3 Origin { get; private set; }

    private static float Speed => SonarScanEffect.Instance != null ? SonarScanEffect.Instance.speed : DefaultSpeed;
    private static float Range => SonarScanEffect.Instance != null ? SonarScanEffect.Instance.maxRange : DefaultRange;
    private static float Hold => SonarScanEffect.Instance != null ? SonarScanEffect.Instance.glowHoldSeconds : DefaultHold;

    private static float Elapsed => Time.unscaledTime - startTime;

    /// <summary>คลื่นไปไกลแค่ไหนแล้ว (เมตร)</summary>
    public static float WaveRadius => startTime < 0f ? 0f : Elapsed * Speed;

    /// <summary>ยังสแกนอยู่ (คลื่นยังวิ่ง หรือของยังเรืองค้าง)</summary>
    public static bool Active => startTime >= 0f && Elapsed < Range / Speed + Hold;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { startTime = -1f; nextAllowed = -1f; }

    /// <summary>เช็คปุ่ม Q เฟรมนี้ — กดแล้วพ้นคูลดาวน์ = ปล่อยคลื่นจากกล้องนี้ คืน true</summary>
    public static bool PressedThisFrame(Camera cam)
    {
        if (!Input.GetKeyDown(Key)) return false;
        if (PauseManager.Instance != null && PauseManager.Instance.IsPaused) return false;
        if (Time.unscaledTime < nextAllowed) return false;
        if (cam == null) cam = Camera.main;
        if (cam == null) return false;

        startTime = Time.unscaledTime;
        nextAllowed = startTime + CooldownSeconds;
        Origin = cam.transform.position;
        if (SonarScanEffect.Instance != null) SonarScanEffect.Instance.Play(cam);
        return true;
    }

    /// <summary>ของที่ตำแหน่งนี้ควรเรืองตอนนี้ไหม (คลื่นไปถึงแล้ว + ยังไม่หมดเวลาค้าง)</summary>
    public static bool GlowAt(Vector3 position)
    {
        if (startTime < 0f) return false;
        float dist = Vector3.Distance(Origin, position);
        if (dist > Range) return false;
        float hitTime = dist / Speed;
        float t = Elapsed;
        return t >= hitTime && t < hitTime + Hold;
    }

    /// <summary>หยุดทันที (ออกจากมุมกล้อง)</summary>
    public static void Stop()
    {
        startTime = -1f;
        if (SonarScanEffect.Instance != null) SonarScanEffect.Instance.Stop();
    }
}
