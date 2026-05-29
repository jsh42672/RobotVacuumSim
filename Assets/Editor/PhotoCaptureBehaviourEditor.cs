using System.IO;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(PhotoCaptureBehaviour))]
public sealed class PhotoCaptureBehaviourEditor : Editor
{
    public override void OnInspectorGUI()
    {
        base.OnInspectorGUI();

        var capture = (PhotoCaptureBehaviour)target;

        EditorGUILayout.Space(6);

        // 상태 표시
        if (!string.IsNullOrEmpty(capture.LastSavedPath))
        {
            EditorGUILayout.HelpBox(
                $"마지막 저장: {Path.GetFileName(capture.LastSavedPath)}\n총 {capture.CaptureCount}장",
                MessageType.Info);
        }

        EditorGUILayout.Space(4);

        // 캡처 버튼 (Play Mode에서만 동작)
        bool isPlaying = Application.isPlaying;
        GUI.enabled = isPlaying;
        if (GUILayout.Button("📷  Capture Now  (Play Mode 전용)", GUILayout.Height(36)))
            capture.CaptureNow();
        GUI.enabled = true;

        if (!isPlaying)
            EditorGUILayout.HelpBox("Play Mode에서만 촬영 가능합니다.", MessageType.None);

        // 저장 폴더 열기
        EditorGUILayout.Space(4);
        if (GUILayout.Button("📂  Open Save Folder"))
        {
            string folder = Application.isPlaying
                ? capture.LastSavedPath != "" ? Path.GetDirectoryName(capture.LastSavedPath) : ""
                : "";
            if (string.IsNullOrEmpty(folder))
                folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", capture.saveFolder));
            if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);
            EditorUtility.RevealInFinder(folder);
        }
    }
}

/// <summary>
/// Play Mode 진입 후 자동 촬영 도구.
/// </summary>
[InitializeOnLoad]
public static class PhotoCaptureMenuTools
{
    const string SessionKey = "PhotoCapture_PendingCapture";

    static PhotoCaptureMenuTools()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode) return;
        if (!SessionState.GetBool(SessionKey, false)) return;

        SessionState.SetBool(SessionKey, false);

        // 여러 프레임 대기 후 캡처 (ONNX, 카메라 초기화 완료 후)
        int waitFrames = 0;
        EditorApplication.update += WaitAndCapture;

        void WaitAndCapture()
        {
            waitFrames++;
            if (waitFrames < 5) return;  // 5프레임 대기

            EditorApplication.update -= WaitAndCapture;
            var comp = Object.FindFirstObjectByType<PhotoCaptureBehaviour>();
            if (comp != null)
            {
                string path = comp.CaptureNow();
                Debug.Log($"[PhotoCapture] Play Mode 캡처 완료: {path}");
            }
            else
            {
                Debug.LogError("[PhotoCapture] PhotoCaptureBehaviour를 찾을 수 없습니다.");
            }
            EditorApplication.ExitPlaymode();
        }
    }

    [MenuItem("RobotVacuumSim/Capture/Capture 2048 Photo (Play Mode)")]
    static void CaptureViaPlayMode()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("[PhotoCapture] Play Mode로 먼저 진입하세요.");
            return;
        }
        var comp = Object.FindFirstObjectByType<PhotoCaptureBehaviour>();
        if (comp == null) { Debug.LogError("[PhotoCapture] PhotoCaptureBehaviour not found."); return; }
        string saved = comp.CaptureNow();
        if (saved != null)
        {
            // MCP 기본 저장 경로와 다를 경우 이동
            string target = Path.GetFullPath(Path.Combine(Application.dataPath, "..", comp.saveFolder,
                Path.GetFileName(saved)));
            if (!File.Exists(target))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(saved, target, true);
                Debug.Log($"[PhotoCapture] Copied to: {target}");
            }
            AssetDatabase.Refresh();
        }
    }

    [MenuItem("RobotVacuumSim/Capture/Capture 2048 Photo (Edit Mode - Debug)")]
    static void CaptureEditMode()
    {
        // Edit Mode 전용: 카메라를 직접 렌더링해 저장
        var captureComp = Object.FindFirstObjectByType<PhotoCaptureBehaviour>(FindObjectsInactive.Include);

        Camera cam = captureComp != null && captureComp.captureCamera != null
            ? captureComp.captureCamera
            : GameObject.Find("ONNX_Test_RobotCamera")?.GetComponent<Camera>();

        if (cam == null) { Debug.LogError("[PhotoCapture] ONNX_Test_RobotCamera를 찾을 수 없습니다."); return; }

        int width  = captureComp != null ? captureComp.captureWidth  : 2048;
        int height = captureComp != null ? captureComp.captureHeight : 2048;
        string folder = ResolveSaveFolder(captureComp);
        string prefix = captureComp != null ? captureComp.filePrefix : "liquid";

        if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);

        string date = System.DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string file = Path.Combine(folder, $"{prefix}_{date}.png");

        var rt = RenderTexture.GetTemporary(width, height, 24,
            RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        rt.antiAliasing = 1;

        RenderTexture prevTarget = cam.targetTexture;
        RenderTexture prevActive = RenderTexture.active;

        cam.targetTexture = rt;
        cam.Render();

        RenderTexture.active = rt;
        var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        tex.Apply();

        cam.targetTexture = prevTarget;
        RenderTexture.active = prevActive;
        RenderTexture.ReleaseTemporary(rt);

        File.WriteAllBytes(file, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        AssetDatabase.Refresh();
        Debug.Log($"[PhotoCapture] Edit Mode 저장 ({width}×{height}): {file}");
        EditorUtility.RevealInFinder(file);
    }

    [MenuItem("RobotVacuumSim/Capture/Open Save Folder")]
    static void OpenSaveFolder()
    {
        var captureComp = Object.FindFirstObjectByType<PhotoCaptureBehaviour>(FindObjectsInactive.Include);
        string folder = ResolveSaveFolder(captureComp);
        if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);
        EditorUtility.RevealInFinder(folder);
    }

    static string ResolveSaveFolder(PhotoCaptureBehaviour comp)
    {
        string raw = comp != null ? comp.saveFolder : "Assets/LiquidPhotos";
        if (Path.IsPathRooted(raw)) return raw;
        return Path.GetFullPath(Path.Combine(Application.dataPath, "..", raw));
    }
}
