using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class GameViewScreenshotCapture
{
    const string MenuPath = "Tools/Robot Vacuum/Capture Game View Screenshot";

    [MenuItem(MenuPath)]
    public static void Capture()
    {
        string directory = Path.Combine(Application.dataPath, "Screenshots");
        Directory.CreateDirectory(directory);

        string fileName = $"gameview-{DateTime.Now:yyyyMMdd-HHmmss}.png";
        string absolutePath = Path.Combine(directory, fileName);

        ScreenCapture.CaptureScreenshot(absolutePath);
        Debug.Log($"[GameViewScreenshotCapture] Saved screenshot to: {absolutePath}");

        EditorApplication.delayCall += AssetDatabase.Refresh;
    }
}
