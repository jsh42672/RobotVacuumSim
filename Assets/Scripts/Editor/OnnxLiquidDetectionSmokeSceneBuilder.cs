using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class OnnxLiquidDetectionSmokeSceneBuilder
{
    const string ScenePath = "Assets/Scenes/OnnxLiquidDetectionSmokeScene.unity";
    const string ExistingSegFormerConfigPath = "Assets/ScriptableObjects/Inference/RobotViewSegFormerExistingConfig.asset";
    const string NewSegFormerConfigPath = "Assets/ScriptableObjects/Inference/RobotViewSegFormerUnitySceneConfig_RgbRelaxed.asset";
    const string DeepLabConfigPath = "Assets/ScriptableObjects/Inference/RobotViewDeepLabV3Roi40TransferConfig.asset";
    const string LiquidPrefabPath = "Assets/Prefabs/Liquid/test1 Variant.prefab";
    const string LaminateFloorPath = "Assets/Materials/Floor/MAT_Floor_Laminate03.mat";
    const string WoodFloorPath = "Assets/Materials/Floor/MAT_Floor_Plank04.mat";
    const string TileFloorPath = "Assets/Materials/Floor/MAT_Floor_InteriorTiles.mat";
    const string GraniteFloorPath = "Assets/Materials/Floor/Generated/FineGraniteThinTile/Materials/FineGraniteThinTile_Albedo.mat";
    const string WallMaterialPath = "Assets/Materials/Environment/Wall2_Mat.mat";

    [MenuItem("Tools/RobotVacuumSim/Build ONNX Liquid Detection Smoke Scene")]
    public static void BuildScene()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) {
            return;
        }

        EnsureFolder("Assets/Scenes");
        EnsureTag("Liquid");

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "OnnxLiquidDetectionSmokeScene";

        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "SmokeTest_Floor";
        floor.transform.position = Vector3.zero;
        floor.transform.localScale = new Vector3(1.2f, 1f, 1.2f);
        Renderer floorRenderer = floor.GetComponent<Renderer>();

        Material laminate = AssetDatabase.LoadAssetAtPath<Material>(LaminateFloorPath);
        Material wood = AssetDatabase.LoadAssetAtPath<Material>(WoodFloorPath);
        Material tile = AssetDatabase.LoadAssetAtPath<Material>(TileFloorPath);
        Material granite = AssetDatabase.LoadAssetAtPath<Material>(GraniteFloorPath);
        Material[] floors = FilterNull(laminate, wood, tile, granite);
        if (floorRenderer != null) {
            floorRenderer.sharedMaterial = wood != null ? wood : (floors.Length > 0 ? floors[0] : null);
        }

        Material wallMaterial = AssetDatabase.LoadAssetAtPath<Material>(WallMaterialPath);
        GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "SmokeTest_BackWall";
        wall.transform.position = new Vector3(0f, 0.65f, 1.25f);
        wall.transform.localScale = new Vector3(6f, 1.3f, 0.05f);
        Renderer wallRenderer = wall.GetComponent<Renderer>();
        if (wallRenderer != null && wallMaterial != null) {
            wallRenderer.sharedMaterial = wallMaterial;
        }

        CreateCeilingSpot(
            "SmokeTest_CeilingSpot_A",
            new Vector3(0.531f, 1.044f, -0.992f),
            new Vector3(83.8485f, 180f, 180f),
            0.6f);
        CreateCeilingSpot(
            "SmokeTest_CeilingSpot_B",
            new Vector3(-0.67f, 1.044f, -0.992f),
            new Vector3(83.8485f, 180f, 180f),
            0.8f);
        CreatePointLight("SmokeTest_CeilingPoint_A", new Vector3(-1f, 2.4f, 0.2f), 0.08f);
        CreatePointLight("SmokeTest_CeilingPoint_B", new Vector3(1f, 2.4f, 0.2f), 0.08f);
        CreatePointLight("SmokeTest_CeilingPoint_C", new Vector3(0f, 2.4f, 1.1f), 0.06f);

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.09f, 0.09f, 0.09f);
        RenderSettings.ambientIntensity = 0.12f;
        RenderSettings.reflectionIntensity = 1f;
        RenderSettings.skybox = null;

        GameObject cameraObject = new GameObject("SmokeTest_RobotCamera");
        cameraObject.transform.position = new Vector3(0f, 0.18f, -1.2f);
        cameraObject.transform.rotation = Quaternion.Euler(11f, 0f, 0f);

        Camera camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.08f, 0.08f, 0.08f);
        camera.fieldOfView = 68f;
        camera.nearClipPlane = 0.01f;
        camera.farClipPlane = 8f;

        RobotDownCameraController robotCamera = cameraObject.AddComponent<RobotDownCameraController>();
        robotCamera.displayTextureResolution = 512;
        robotCamera.autoCreateDisplayTexture = true;
        robotCamera.manualRenderOnlyInPlayMode = true;
        robotCamera.alignEveryFrame = false;
        robotCamera.driveTransformFromPoseFields = false;
        robotCamera.fieldOfView = 68f;
        robotCamera.nearClipPlane = 0.01f;
        robotCamera.farClipPlane = 8f;
        robotCamera.clearFlags = CameraClearFlags.SolidColor;
        robotCamera.backgroundColor = camera.backgroundColor;
        robotCamera.ApplySettings();

        RobotViewSegmentationSentisDetector detector = cameraObject.AddComponent<RobotViewSegmentationSentisDetector>();
        detector.robotDownCamera = robotCamera;
        detector.runOnStart = false;
        detector.runContinuously = false;
        detector.inferenceEnabled = true;
        detector.inferenceInterval = 0.5f;
        detector.activeSlotIndex = 0;
        detector.modelSlots = BuildModelSlots();
        if (detector.modelSlots.Length > 0) {
            detector.config = detector.modelSlots[0].config;
        }

        GameObject runnerObject = new GameObject("OnnxLiquidDetectionSmokeRunner");
        OnnxLiquidDetectionSmokeRunner runner = runnerObject.AddComponent<OnnxLiquidDetectionSmokeRunner>();
        runner.detector = detector;
        runner.robotCamera = robotCamera;
        runner.captureCamera = camera;
        runner.floorRenderer = floorRenderer;
        runner.floorMaterials = floors;
        runner.liquidPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LiquidPrefabPath);
        runner.captureResolution = 512;
        runner.saveCaptures = true;
        runner.runOnStart = false;

        GameObject helperCamera = new GameObject("SceneView_HelperCamera");
        Camera overview = helperCamera.AddComponent<Camera>();
        overview.clearFlags = CameraClearFlags.SolidColor;
        overview.backgroundColor = new Color(0.16f, 0.16f, 0.16f);
        overview.fieldOfView = 45f;
        helperCamera.transform.position = new Vector3(0f, 3.2f, -3.4f);
        helperCamera.transform.rotation = Quaternion.Euler(55f, 0f, 0f);

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.Refresh();
        Selection.activeObject = runner;
        EditorGUIUtility.PingObject(runner);

        Debug.Log($"[ONNX Smoke] Scene generated: {ScenePath}. Press Play, then run the runner context menu or enable Run On Start.");
    }

    static RobotViewSegmentationModelSlot[] BuildModelSlots()
    {
        return new[] {
            new RobotViewSegmentationModelSlot {
                label = "SegFormer Existing",
                config = AssetDatabase.LoadAssetAtPath<RobotViewSegmentationSentisConfig>(ExistingSegFormerConfigPath),
                defaultInferenceInterval = 0.5f
            },
            new RobotViewSegmentationModelSlot {
                label = "SegFormer New",
                config = AssetDatabase.LoadAssetAtPath<RobotViewSegmentationSentisConfig>(NewSegFormerConfigPath),
                defaultInferenceInterval = 0.5f
            },
            new RobotViewSegmentationModelSlot {
                label = "DeepLabV3+",
                config = AssetDatabase.LoadAssetAtPath<RobotViewSegmentationSentisConfig>(DeepLabConfigPath),
                defaultInferenceInterval = 0.5f
            }
        };
    }

    static Material[] FilterNull(params Material[] materials)
    {
        int count = 0;
        for (int i = 0; i < materials.Length; i++) {
            if (materials[i] != null) {
                count++;
            }
        }

        Material[] result = new Material[count];
        int index = 0;
        for (int i = 0; i < materials.Length; i++) {
            if (materials[i] != null) {
                result[index++] = materials[i];
            }
        }

        return result;
    }

    static void CreatePointLight(string name, Vector3 position, float intensity)
    {
        GameObject lightObject = new GameObject(name);
        lightObject.transform.position = position;
        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.intensity = intensity;
        light.range = 4f;
        light.colorTemperature = 5100f;
        light.useColorTemperature = true;
        light.shadows = LightShadows.None;
    }

    static void CreateCeilingSpot(string name, Vector3 position, Vector3 eulerAngles, float intensity)
    {
        GameObject lightObject = new GameObject(name);
        lightObject.transform.SetPositionAndRotation(position, Quaternion.Euler(eulerAngles));
        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Spot;
        light.intensity = intensity;
        light.range = 2.5f;
        light.spotAngle = 150f;
        light.innerSpotAngle = 110f;
        light.colorTemperature = 5100f;
        light.useColorTemperature = true;
        light.shadows = LightShadows.None;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) {
            return;
        }

        string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
        string name = Path.GetFileName(path);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) {
            EnsureFolder(parent);
        }

        AssetDatabase.CreateFolder(string.IsNullOrEmpty(parent) ? "Assets" : parent, name);
    }

    static void EnsureTag(string tag)
    {
        SerializedObject tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        SerializedProperty tags = tagManager.FindProperty("tags");
        for (int i = 0; i < tags.arraySize; i++) {
            if (tags.GetArrayElementAtIndex(i).stringValue == tag) {
                return;
            }
        }

        tags.InsertArrayElementAtIndex(tags.arraySize);
        tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = tag;
        tagManager.ApplyModifiedProperties();
    }
}
