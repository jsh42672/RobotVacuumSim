using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 물 룩뎁 전용 씬(LiquidLookdev) 만들기와 "실사 | Unity" 비교 캡처.
/// 캡처: outputs/liquid_lookdev/v{NN}_{바닥}.png (NN 은 기존 최대 + 1)
/// </summary>
public static class LiquidLookdevTools
{
    const string ScenePath = "Assets/Scenes/LiquidLookdev.unity";
    const string OutDir = "outputs/liquid_lookdev";
    static readonly Color Neutral5300K = new Color(1f, 0.925f, 0.870f);

    // 실사 사진 ↔ 바닥 (rig.floorKeys 와 같은 키) ↔ 물 마스크 번호 (바닥마다 다른 모양)
    public static readonly string[,] Photos =
    {
        { "wood",   "Assets/Resources/TestImages/wood_water_51.jpg",   "0" },
        { "marble", "Assets/Resources/TestImages/marble_water_50.jpg", "1" },
        { "pvc",    "Assets/Resources/TestImages/pvc_water_47.jpg",    "2" },
    };

    [MenuItem("Tools/Liquid Lookdev/Build Scene")]
    public static void BuildScene()
    {
        if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("Liquid Lookdev", ScenePath + " 를 다시 만들까요?", "다시 만들기", "취소")) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        BuildSceneNoPrompt();
    }

    public static string BuildSceneNoPrompt()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 환경광: 실행 중 MainScene 값(Flat)
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Neutral5300K * 0.233f;   // 중성 흰색, 밝기는 v00 과 비슷하게
        RenderSettings.skybox = null;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;

        // 바닥 (MainScene 과 같은 Plane ×1.2 = 12m, 같은 텍스처 밀도)
        var floorMats = new[]
        {
            AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Floor/MAT_Floor_Plank04.mat"),
            AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Floor/MAT_Floor_InteriorTiles.mat"),
            AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Floor/Generated/FineGraniteThinTile/Materials/FineGraniteThinTile_Albedo.mat"),
            AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Floor/MAT_Floor_Laminate03.mat"),
        };
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Floor";
        floor.transform.localScale = new Vector3(1.2f, 1f, 1.2f);
        floor.GetComponent<Renderer>().sharedMaterial = floorMats[0];

        // 벽 2면: 정면(카메라 앞 4m), 왼쪽(x = -1.8m)
        var wallMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Environment/Wall_Mat.mat");
        MakeWall("Wall_Front", new Vector3(0f, 1.5f, 4.0f), new Vector3(8f, 3f, 0.1f), wallMat);
        MakeWall("Wall_Left", new Vector3(-1.8f, 1.5f, 1.5f), new Vector3(0.1f, 3f, 8f), wallMat);

        // 가구 3개: 웅덩이(0.6m) 뒤쪽 1.8~3.2m
        PlacePrefab("Assets/Prefabs/Furniture/Bookshelf_Tall.prefab", new Vector3(-0.9f, 0f, 3.6f), 180f);
        PlacePrefab("Assets/Prefabs/SchoolChair_01_4k (1).prefab", new Vector3(0.45f, 0f, 2.0f), 160f);
        PlacePrefab("Assets/Prefabs/Furniture/WoodenTable.prefab", new Vector3(-0.2f, 0f, 2.9f), 0f);

        // 천장 조명 2개: 실시간, 그림자 없음, 중성 흰색 약 5300K
        MakeCeilingLight("CeilLight_A", new Vector3(-0.4f, 2.9f, 1.2f));
        MakeCeilingLight("CeilLight_B", new Vector3(0.6f, 2.9f, 3.0f));

        // 카메라: 높이 0.09m, 피치 4°, FOV 68, 512×512 (로봇 카메라와 같은 값)
        var camGo = new GameObject("LookdevCamera");
        camGo.transform.SetPositionAndRotation(new Vector3(0f, 0.09f, 0f), Quaternion.Euler(4f, 0f, 0f));
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 68f; cam.nearClipPlane = 0.01f; cam.farClipPlane = 20f; cam.allowHDR = true; cam.allowMSAA = true;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
        var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
        camData.renderPostProcessing = true;
        camData.requiresColorOption = CameraOverrideOption.On;   // Flat 액체 굴절이 Opaque Texture 사용
        camData.requiresDepthOption = CameraOverrideOption.On;
        camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        camData.antialiasingQuality = AntialiasingQuality.High;
        var refl = camGo.AddComponent<FloorPlanarReflection>();
        refl.resolution = 1024;   // Offline 품질 프리셋과 같음

        // 웅덩이: 현재 물 프리팹, 카메라 앞 0.6m
        var puddle = PlacePrefab("Assets/Prefabs/Liquid/FlatLiquid_Water.prefab", new Vector3(0f, 0.005f, 0.6f), 20f);
        puddle.name = "Puddle_Water";
        puddle.tag = "Liquid";
        puddle.transform.localScale = new Vector3(1.2f, 1f, 1.0f);   // 마스크 본체가 쿼드의 약 1/3 → 웅덩이 약 0.4m

        // 리그
        var rigGo = new GameObject("LookdevRig");
        var rig = rigGo.AddComponent<LiquidLookdevRig>();
        rig.captureCamera = cam;
        rig.planarReflection = refl;
        rig.floorRenderer = floor.GetComponent<Renderer>();
        rig.floorMaterials = floorMats;
        rig.floorKeys = new[] { "wood", "pvc", "marble", "laminate" };
        rig.puddleRenderer = puddle.GetComponentInChildren<Renderer>();
        rig.puddleMask = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/LiquidMasksWater/water_mask_000.png");
        rig.ApplyFloor(0);
        rig.ApplyMask();

        EditorSceneManager.SaveScene(scene, ScenePath);
        return ScenePath;
    }

    static void MakeWall(string name, Vector3 pos, Vector3 size, Material mat)
    {
        var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
        w.name = name;
        w.transform.position = pos;
        w.transform.localScale = size;
        w.GetComponent<Renderer>().sharedMaterial = mat;
    }

    static void MakeCeilingLight(string name, Vector3 pos)
    {
        var go = new GameObject(name);
        go.transform.position = pos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.lightmapBakeType = LightmapBakeType.Realtime;
        l.shadows = LightShadows.None;
        l.color = Neutral5300K;
        l.intensity = 2.0f;
        l.range = 8f;
    }

    static GameObject PlacePrefab(string path, Vector3 pos, float yaw)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null) { Debug.LogError("[LiquidLookdev] prefab 없음: " + path); return new GameObject("MISSING_" + Path.GetFileNameWithoutExtension(path)); }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * prefab.transform.rotation;
        return go;
    }

    [MenuItem("Tools/Liquid Lookdev/Capture Compare")]
    public static void CaptureMenu()
    {
        var msg = CaptureCompare();
        Debug.Log("[LiquidLookdev] " + msg);
    }

    /// <summary>열린 LiquidLookdev 씬에서 실사 사진 3종 바닥으로 캡처 → 비교 이미지 저장. 저장 경로 목록 반환.</summary>
    public static string CaptureCompare(int forceVersion = -1) => CaptureCompare(forceVersion, false);

    /// <param name="alsoMainPath">true 면 MainScene 반짝임 경로로도 캡처해 v{NN}_{바닥}_mainpath.png 저장</param>
    public static string CaptureCompare(int forceVersion, bool alsoMainPath)
    {
        var rig = Object.FindAnyObjectByType<LiquidLookdevRig>();
        if (rig == null) return "ERROR: LiquidLookdevRig 없음 (LiquidLookdev 씬을 여세요)";
        Directory.CreateDirectory(OutDir);
        int ver = forceVersion >= 0 ? forceVersion : NextVersion();
        int prevFloor = rig.floorIndex;
        var prevMask = rig.puddleMask;
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < Photos.GetLength(0); i++)
        {
            string key = Photos[i, 0];
            int fi = System.Array.IndexOf(rig.floorKeys, key);
            if (fi < 0) { sb.AppendLine("skip " + key); continue; }
            rig.ApplyFloor(fi);
            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/LiquidMasksWater/water_mask_" + int.Parse(Photos[i, 2]).ToString("000") + ".png");
            if (mask != null) rig.puddleMask = mask;
            var photo = new Texture2D(2, 2, TextureFormat.RGB24, false);
            photo.LoadImage(File.ReadAllBytes(Photos[i, 1]));
            foreach (bool mp in alsoMainPath ? new[] { false, true } : new[] { false })
            {
                var unity = rig.CaptureSrgb(mp);
                var outTex = SideBySide(photo, unity, 8);
                string path = OutDir + "/v" + ver.ToString("00") + "_" + key + (mp ? "_mainpath" : "") + ".png";
                File.WriteAllBytes(path, outTex.EncodeToPNG());
                Object.DestroyImmediate(unity); Object.DestroyImmediate(outTex);
                sb.AppendLine(path);
            }
            Object.DestroyImmediate(photo);
        }
        rig.ApplyFloor(prevFloor);
        rig.puddleMask = prevMask; rig.ApplyMask();
        return sb.ToString().TrimEnd();
    }

    static int NextVersion()
    {
        int max = -1;
        foreach (var f in Directory.GetFiles(OutDir, "v*_*.png"))
        {
            var m = Regex.Match(Path.GetFileName(f), @"^v(\d+)_");
            if (m.Success) max = Mathf.Max(max, int.Parse(m.Groups[1].Value));
        }
        return max + 1;
    }

    /// <summary>실사(높이를 Unity 에 맞춰 축소) | 간격 | Unity. 두 텍스처 모두 sRGB 바이트.</summary>
    public static Texture2D SideBySide(Texture2D photo, Texture2D unity, int gap)
    {
        int H = unity.height;
        int pw = Mathf.RoundToInt(photo.width * (float)H / photo.height);
        int W = pw + gap + unity.width;
        var outPix = new Color32[W * H];
        for (int i = 0; i < outPix.Length; i++) outPix[i] = new Color32(255, 255, 255, 255);
        var src = photo.GetPixels32();
        int sw = photo.width, sh = photo.height;
        for (int y = 0; y < H; y++)
        {
            float fy = (y + 0.5f) * sh / H - 0.5f;
            for (int x = 0; x < pw; x++)
            {
                float fx = (x + 0.5f) * sw / pw - 0.5f;
                outPix[y * W + x] = Bilinear(src, sw, sh, fx, fy);
            }
        }
        var up = unity.GetPixels32();
        for (int y = 0; y < H; y++)
            for (int x = 0; x < unity.width; x++)
                outPix[y * W + pw + gap + x] = up[y * unity.width + x];
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.SetPixels32(outPix);
        tex.Apply(false, false);
        return tex;
    }

    static Color32 Bilinear(Color32[] p, int w, int h, float fx, float fy)
    {
        int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, w - 1), y0 = Mathf.Clamp(Mathf.FloorToInt(fy), 0, h - 1);
        int x1 = Mathf.Min(x0 + 1, w - 1), y1 = Mathf.Min(y0 + 1, h - 1);
        float tx = Mathf.Clamp01(fx - x0), ty = Mathf.Clamp01(fy - y0);
        Color32 a = Color32.Lerp(p[y0 * w + x0], p[y0 * w + x1], tx);
        Color32 b = Color32.Lerp(p[y1 * w + x0], p[y1 * w + x1], tx);
        return Color32.Lerp(a, b, ty);
    }
}
