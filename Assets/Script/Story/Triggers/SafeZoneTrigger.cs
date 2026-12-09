using UnityEngine;

public class SafeZoneTrigger : MonoBehaviour
{
    [Header("อ้างอิงถึงระบบมินิเกมหลอดวิ่ง")]
    public PTSDMinigameController minigameController;

    [Header("อ้างอิงถึงระบบหลอดชาร์จกดค้าง")]
    public PTSDMinigameCharger minigameCharger;

    [Header("การจัดการตัวผี (Stalker)")]
    [Tooltip("ลากออบเจกต์ Stalker มาใส่ที่นี่ เพื่อให้ผีหายตัวไปทันทีเมื่อเข้า SafeZone")]
    public GameObject stalkerObject; // 🌟 เพิ่มตัวแปรอ้างอิงผี

    // [2026-12-10] จำว่าผู้เล่นยังยืนอยู่ในโซน แล้วยืนยันค่าทุกเฟรม
    // เดิมตั้ง "อยู่ในโซน" แค่ตอนเดินเข้า → มินิเกมหายใจพลาดครบ ResetCharge() ล้างค่าเป็น false
    // ป้าย "กด Space ค้าง" เลยไม่กลับมา ต้องเดินออกแล้วเข้าใหม่ (อาจารย์/นาเจอ)
    // ตอนนี้: พลาด = ยังอยู่ใน PTSD แต่ป้ายกลับมาทันที กดค้างเล่นใหม่ได้เลย
    // (ไม่ใช้ OnTriggerStay เพราะผู้เล่นยืนนิ่ง Rigidbody หลับ → Stay ไม่ถูกเรียก)
    private bool playerInside;

    private void Update()
    {
        if (!playerInside) return;
        if (minigameController != null && !minigameController.isMinigameActive && !minigameController.canStartMinigame)
            minigameController.canStartMinigame = true;
        if (minigameCharger != null && !minigameCharger.isPlayerInSafeZone)
            minigameCharger.isPlayerInSafeZone = true;
    }

    private void OnDisable() => playerInside = false;

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            playerInside = true;
            if (minigameController != null)
            {
                minigameController.canStartMinigame = true;
                minigameController.OnPlayerEnteredSafeZone?.Invoke();
            }

            if (minigameCharger != null)
            {
                minigameCharger.isPlayerInSafeZone = true;
            }

            // 🌟 เพิ่มคำสั่งปิดผี Stalker ตรงนี้ครับ!
            if (stalkerObject != null)
            {
                stalkerObject.SetActive(false);
                Debug.Log("เข้าสู่ Safe Zone: ปิดการทำงานของผี Stalker เรียบร้อย!");
            }
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            playerInside = false;
            if (minigameController != null)
            {
                minigameController.canStartMinigame = false;
                minigameController.OnPlayerExitedSafeZone?.Invoke();
            }

            if (minigameCharger != null)
            {
                minigameCharger.isPlayerInSafeZone = false;
            }
        }
    }
}