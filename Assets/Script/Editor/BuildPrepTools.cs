using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// เครื่องมือเตรียมก่อน Build (Tools > Build Prep):
///   • ล้างข้อมูลเซฟทั้งหมด (Build + Editor + PlayerPrefs) ในคลิกเดียว ไม่ต้องเข้าไปลบใน LocalLow เอง
///   • เปิดโฟลเดอร์เซฟใน File Explorer
///   • แปลงไฟล์วิดีโอ .mov ให้เปิด Transcode แบบ VP8 เพื่อเล่นได้บนเครื่อง Windows ทุกเครื่อง (แก้หน้าเมนูจอดำ)
/// </summary>
public static class BuildPrepTools
{
    private static readonly string[] SavePatterns =
    {
        "save_*.json", "save_*.bak", "save_*.tmp", "save_*_thumb.png",
        "autosave.json", "autosave.bak", "autosave.tmp", "autosave_thumb.png"
    };

    [MenuItem("Tools/Build Prep/ล้างข้อมูลเซฟทั้งหมด (Clear Data)", false, 10)]
    public static void ClearSaveData()
    {
        string buildDir = Application.persistentDataPath;
        string editorDir = Path.Combine(buildDir, "EditorSaves");

        int buildCount = CountSaveFiles(buildDir);
        int editorCount = CountSaveFiles(editorDir);

        string summary =
            $"พบไฟล์เซฟในเครื่องนี้:\n" +
            $"• โฟลเดอร์ Build (LocalLow): {buildCount} ไฟล์\n" +
            $"• โฟลเดอร์ Unity Editor (EditorSaves): {editorCount} ไฟล์\n\n" +
            $"ต้องการล้างข้อมูลแบบไหน?";

        // 0 = ลบเซฟทั้งหมด + รีเซ็ต PlayerPrefs, 1 = ยกเลิก, 2 = ลบเฉพาะไฟล์เซฟ (เก็บค่าเสียง/ภาษาไว้)
        int choice = EditorUtility.DisplayDialogComplex(
            "Clear Save Data",
            summary,
            "ลบเซฟ + รีเซ็ตตั้งค่า (สะอาดหมด)",
            "ยกเลิก",
            "ลบเฉพาะไฟล์เซฟ"
        );

        if (choice == 1) return;

        int deletedBuild = SaveManager.DeleteAllSaveFiles(buildDir);
        int deletedEditor = SaveManager.DeleteAllSaveFiles(editorDir);

        string extra = "";
        if (choice == 0)
        {
            PlayerPrefs.DeleteAll();
            PlayerPrefs.Save();
            extra = "\n• รีเซ็ต PlayerPrefs (ค่าตั้งค่า + ประวัติ Tutorial) เรียบร้อย";
        }

        string result =
            $"ล้างข้อมูลเรียบร้อย:\n" +
            $"• ลบไฟล์เซฟ Build: {deletedBuild} ไฟล์\n" +
            $"• ลบไฟล์เซฟ Editor: {deletedEditor} ไฟล์{extra}";

        Debug.Log("[BuildPrepTools] " + result.Replace("\n", " | "));
        EditorUtility.DisplayDialog("Clear Save Data", result, "ตกลง");
    }

    [MenuItem("Tools/Build Prep/เปิดโฟลเดอร์เซฟ (LocalLow)", false, 11)]
    public static void OpenSaveFolder()
    {
        string dir = Application.persistentDataPath;
        Directory.CreateDirectory(dir);
        EditorUtility.RevealInFinder(dir);
    }

    [MenuItem("Tools/Build Prep/ตั้งค่าวิดีโอ .mov เป็น VP8 (แก้เมนูจอดำใน Build)", false, 30)]
    public static void TranscodeMovVideosToVp8()
    {
        string[] guids = AssetDatabase.FindAssets("t:VideoClip", new[] { "Assets" });
        var targets = new List<string>();
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!string.IsNullOrEmpty(path) && path.EndsWith(".mov", System.StringComparison.OrdinalIgnoreCase))
                targets.Add(path);
        }

        if (targets.Count == 0)
        {
            EditorUtility.DisplayDialog("Build Prep", "ไม่พบไฟล์วิดีโอ .mov ใน Assets", "ตกลง");
            return;
        }

        int updated = 0;
        foreach (string path in targets)
        {
            VideoClipImporter importer = AssetImporter.GetAtPath(path) as VideoClipImporter;
            if (importer == null) continue;

            VideoImporterTargetSettings settings = importer.defaultTargetSettings;
            settings.enableTranscoding = true;
            settings.codec = VideoCodec.VP8;
            importer.defaultTargetSettings = settings;
            importer.SetTargetSettings("Standalone", settings);
            importer.SaveAndReimport();
            updated++;
            Debug.Log($"[BuildPrepTools] ตั้งค่า Transcode VP8 สำเร็จ: {path}");
        }

        EditorUtility.DisplayDialog(
            "Build Prep",
            $"ตั้งค่า Transcode (VP8) และ reimport วิดีโอ .mov เรียบร้อย {updated} ไฟล์:\n• " + string.Join("\n• ", targets) +
            "\n\nตอนนี้ Build จะถอดรหัสวิดีโอด้วยตัวถอดรหัสในตัว Unity เล่นได้ทุกเครื่อง Windows",
            "ตกลง"
        );
    }

    private static int CountSaveFiles(string dir)
    {
        if (!Directory.Exists(dir)) return 0;
        int count = 0;
        foreach (string pattern in SavePatterns)
            count += Directory.GetFiles(dir, pattern, SearchOption.TopDirectoryOnly).Length;
        return count;
    }
}
