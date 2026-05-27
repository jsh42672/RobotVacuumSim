using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class DashboardUICapture
{
    const string MenuPath = "Tools/Robot Vacuum/Capture Dashboard UI";
    const int CaptureWidth = 1440;
    const int CaptureHeight = 1024;
    const string RequestFileRelativePath = ".codex/dashboard-ui-capture.request";

    [InitializeOnLoadMethod]
    static void RegisterDelayedCaptureCheck()
    {
        EditorApplication.delayCall -= TryConsumeCaptureRequest;
        EditorApplication.delayCall += TryConsumeCaptureRequest;
    }

    [MenuItem(MenuPath)]
    public static void Capture()
    {
        Canvas canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>(FindObjectsInactive.Include);
        SimulationDashboardUI dashboard = UnityEngine.Object.FindFirstObjectByType<SimulationDashboardUI>(FindObjectsInactive.Include);

        if (canvas == null || canvas.name != "SimulationDashboardCanvas")
        {
            GameObject canvasObject = GameObject.Find("SimulationDashboardCanvas");
            if (canvasObject != null) canvas = canvasObject.GetComponent<Canvas>();
        }

        if (canvas == null)
        {
            Debug.LogError("[DashboardUICapture] SimulationDashboardCanvas not found.");
            return;
        }

        PrepareSetupPage(dashboard, canvas.gameObject);

        string directory = Path.Combine(Application.dataPath, "Screenshots");
        Directory.CreateDirectory(directory);
        string absolutePath = Path.Combine(directory, $"dashboard-ui-{DateTime.Now:yyyyMMdd-HHmmss}.png");

        Camera tempCamera = null;
        RenderTexture renderTexture = null;

        var originalRenderMode = canvas.renderMode;
        var originalWorldCamera = canvas.worldCamera;
        float originalPlaneDistance = canvas.planeDistance;

        try
        {
            var cameraObject = new GameObject("DashboardUICaptureCamera");
            cameraObject.hideFlags = HideFlags.HideAndDontSave;
            tempCamera = cameraObject.AddComponent<Camera>();
            tempCamera.clearFlags = CameraClearFlags.SolidColor;
            tempCamera.backgroundColor = Color.white;
            tempCamera.orthographic = true;
            tempCamera.orthographicSize = CaptureHeight * 0.5f;
            tempCamera.nearClipPlane = 0.1f;
            tempCamera.farClipPlane = 5000f;
            tempCamera.cullingMask = ~0;
            tempCamera.allowHDR = false;
            tempCamera.allowMSAA = false;
            tempCamera.transform.position = new Vector3(0f, 0f, -500f);
            tempCamera.transform.rotation = Quaternion.identity;

            renderTexture = new RenderTexture(CaptureWidth, CaptureHeight, 24, RenderTextureFormat.ARGB32);
            renderTexture.Create();
            tempCamera.targetTexture = renderTexture;

            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = tempCamera;
            canvas.planeDistance = 100f;

            Canvas.ForceUpdateCanvases();
            tempCamera.Render();

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = renderTexture;

            var texture = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0f, 0f, CaptureWidth, CaptureHeight), 0, 0);
            texture.Apply();

            byte[] pngBytes = texture.EncodeToPNG();
            File.WriteAllBytes(absolutePath, pngBytes);

            RenderTexture.active = previous;
            UnityEngine.Object.DestroyImmediate(texture);

            Debug.Log($"[DashboardUICapture] Saved dashboard capture to: {absolutePath}");
        }
        finally
        {
            canvas.renderMode = originalRenderMode;
            canvas.worldCamera = originalWorldCamera;
            canvas.planeDistance = originalPlaneDistance;

            if (renderTexture != null)
            {
                renderTexture.Release();
                UnityEngine.Object.DestroyImmediate(renderTexture);
            }

            if (tempCamera != null)
                UnityEngine.Object.DestroyImmediate(tempCamera.gameObject);

            AssetDatabase.Refresh();
        }
    }

    static void TryConsumeCaptureRequest()
    {
        string projectRoot = Directory.GetParent(Application.dataPath)?.FullName;
        if (string.IsNullOrEmpty(projectRoot))
            return;

        string requestPath = Path.Combine(projectRoot, RequestFileRelativePath);
        if (!File.Exists(requestPath))
            return;

        try
        {
            File.Delete(requestPath);
            Capture();
        }
        catch (Exception ex)
        {
            Debug.LogError($"[DashboardUICapture] Failed to consume capture request: {ex}");
        }
    }

    static void PrepareSetupPage(SimulationDashboardUI dashboard, GameObject canvasRoot)
    {
        if (canvasRoot != null)
            canvasRoot.SetActive(true);

        if (dashboard == null)
            return;

        var serializedObject = new SerializedObject(dashboard);
        SetActive(serializedObject, "setupRoot", true);
        SetActive(serializedObject, "simulationRoot", false);
        SetActive(serializedObject, "resultRoot", false);
        SetActive(serializedObject, "sectionTagText", true);
        SetActive(serializedObject, "sectionTitleText", true);

        var screenFrameRef = serializedObject.FindProperty("screenFrame");
        if (screenFrameRef != null && screenFrameRef.objectReferenceValue is RectTransform screenFrame)
        {
            screenFrame.offsetMin = new Vector2(0f, 56f);
            screenFrame.offsetMax = new Vector2(0f, -64f);
        }

        InvokePrivateMethod(dashboard, "RefreshAll");
    }

    static void SetActive(SerializedObject serializedObject, string propertyName, bool active)
    {
        var property = serializedObject.FindProperty(propertyName);
        if (property == null)
            return;

        if (property.objectReferenceValue is GameObject go)
            go.SetActive(active);
        else if (property.objectReferenceValue is Component component)
            component.gameObject.SetActive(active);
    }

    static void InvokePrivateMethod(object target, string methodName)
    {
        if (target == null)
            return;

        MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        method?.Invoke(target, null);
    }
}
