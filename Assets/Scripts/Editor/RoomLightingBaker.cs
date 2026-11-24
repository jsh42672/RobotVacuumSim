using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// 방 크기별(4/8/12) 베이크 씬 생성 + 베이크.
/// 씬 구성: 방 구조(바닥·벽·천장, 원본과 같은 이름, RoomVisualMirror) + 천장 포인트 조명·Fill 스팟(Baked)
///         + Box Projection 반사 프로브(Baked) + Light Probe 그룹.
/// 실행 시 RoomSizeManager 가 해당 씬을 additive 로 불러온다.
/// 메뉴: Tools/Room Lighting/Bake All Presets. 상태: RoomLightingBaker.Status
/// </summary>
public static class RoomLightingBaker
{
    public const string MainScenePath = "Assets/Scenes/MainScene.unity";
    public const string RoomSceneDir  = "Assets/Scenes/Rooms";
    public const string PresetDir     = "Assets/Lighting/Presets";
    static readonly int[] Sizes = { 4, 8, 12 };

    // 품질: 사용자 승인값(40 texel/m, direct 512, indirect 2048, bounce 4). 프리셋당 15분 넘으면 Low 로 재베이크
    public const double TimeoutMinutes = 15.0;

    // 원본 방 구조 이름 (MainScene __Environment/Office 아래)
    const string FloorName = "Plane";
    const string WallLeft = "Cube", WallRight = "Cube (1)", WallBack = "Cube (3)", WallFront = "Cube (6)", CeilingName = "Cube (7)";

    // RoomSizeManager 와 같은 로컬 좌표 상수
    const float LocalCX = 0.13f, LocalCZ = 12.30f, LocalFloorY = -3.25f, LocalWallY = -1.75f, LocalCeilingY = -0.1f;
    const float WallThickness = 0.3f, WallHeight = 3.0f, WorldWallH = 3.0f;
    // 실행 중 LightingManager 밝기 적용 후 실제 세기 (12×12 기준 0.68 → 0.61)
    const float RuntimeBrightness = 0.61f / 0.68f;
    const float FillIntensity = 0.89f;
    // 실시간 버전은 가림 없는 환경광(Flat 0.6)이 벽·바닥 전체를 밝힘. 닫힌 방 베이크는 이 환경광이 거의 막혀
    // 로봇 카메라 기준 벽 3.6배·바닥 1.8배 어두움(11/24 A/B) → 천장 조명·간접광 배율로 보정
    const float BakedLightBoost = 2.0f;
    const float IndirectScale = 1.8f;

    public static string Status { get; private set; } = "idle";
    public static bool Running { get; private set; }
    public static string Log => log.ToString();
    static readonly System.Text.StringBuilder log = new System.Text.StringBuilder();

    // 원본에서 읽어둔 값
    class Source
    {
        public Vector3 officePos; public Quaternion officeRot;
        public Material floorMat, wallMat, ceilingMat;
        public Mesh floorMeshLM;
        public Quaternion fillRot; public float fillAngle, fillInner; public Color fillColor;
        public AmbientMode ambientMode; public Color ambSky, ambEq, ambGround, ambLight; public float ambIntensity;
        public Material skybox; public float reflIntensity; public DefaultReflectionMode reflMode;
    }
    static Source src;
    static Queue<int> queue;
    static int currentSize;
    static bool lowQuality;
    static DateTime bakeStart;
    static readonly Dictionary<int, string> results = new Dictionary<int, string>();

    [MenuItem("Tools/Room Lighting/Bake All Presets")]
    public static void BakeAll() => Start(Sizes);

    public static void Start(int[] sizes)
    {
        if (Running) { Debug.LogWarning("[RoomBake] 이미 실행 중"); return; }
        if (EditorApplication.isPlaying) { Debug.LogError("[RoomBake] Play 중에는 불가"); return; }
        log.Clear(); results.Clear();
        EditorSceneManager.SaveOpenScenes();
        EnsureFolder("Assets", "Lighting"); EnsureFolder("Assets/Lighting", "Presets"); EnsureFolder("Assets/Scenes", "Rooms");
        fixtureMat = null;
        var main = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
        src = ReadSource(main);
        if (src == null) { Status = "error: 원본 읽기 실패"; return; }
        queue = new Queue<int>(sizes);
        Running = true;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        NextSize();
    }

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
    }

    static void Append(string s) { log.AppendLine(DateTime.Now.ToString("HH:mm:ss") + " " + s); Debug.Log("[RoomBake] " + s); }

    static Source ReadSource(Scene main)
    {
        var office = main.GetRootGameObjects().Select(r => r.transform.Find("Office")).FirstOrDefault(t => t != null);
        if (office == null) { Append("Office 없음"); return null; }
        var s = new Source { officePos = office.position, officeRot = office.rotation };
        s.floorMat   = office.Find(FloorName).GetComponent<Renderer>().sharedMaterial;
        s.wallMat    = office.Find(WallLeft).GetComponent<Renderer>().sharedMaterial;
        s.ceilingMat = office.Find(CeilingName).GetComponent<Renderer>().sharedMaterial;

        // 바닥 Plane 메시: 라이트맵 UV(uv2) 없음 → 복사 후 생성
        string meshPath = PresetDir + "/FloorPlane_LM.asset";
        s.floorMeshLM = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (s.floorMeshLM == null)
        {
            var plane = office.Find(FloorName).GetComponent<MeshFilter>().sharedMesh;
            var m = UnityEngine.Object.Instantiate(plane);
            m.name = "FloorPlane_LM";
            Unwrapping.GenerateSecondaryUVSet(m);
            AssetDatabase.CreateAsset(m, meshPath);
            s.floorMeshLM = m;
        }

        var lights = main.GetRootGameObjects().FirstOrDefault(r => r.name == "Lights");
        var fill = lights != null ? lights.GetComponentsInChildren<Light>(true).FirstOrDefault(l => l.name == "RealtimeSpot_Fill") : null;
        if (fill != null) { s.fillRot = fill.transform.rotation; s.fillAngle = fill.spotAngle; s.fillInner = fill.innerSpotAngle; s.fillColor = fill.color; }
        else { s.fillRot = Quaternion.Euler(90, 0, 0); s.fillAngle = 90; s.fillInner = 60; s.fillColor = Color.white; }

        // 환경광: 에디트 모드 값이 아니라 실행 중 LightingManager 가 적용하는 기본값으로 베이크
        // (Play 중 측정 11/24: Flat, ambientLight=(0.698,0.672,0.633), intensity 0.895, reflection 0.895)
        s.ambientMode = AmbientMode.Flat;
        s.ambLight = new Color(0.698f, 0.672f, 0.633f, 1f); s.ambSky = s.ambLight;
        s.ambEq = new Color(0.114f, 0.125f, 0.133f); s.ambGround = new Color(0.047f, 0.043f, 0.035f);
        s.ambIntensity = 0.895f;
        s.skybox = RenderSettings.skybox; s.reflIntensity = 0.895f; s.reflMode = RenderSettings.defaultReflectionMode;
        Append($"원본: floor={s.floorMat?.name} wall={s.wallMat?.name} ceil={s.ceilingMat?.name} ambient={s.ambientMode}/{s.ambIntensity:F2} skybox={s.skybox?.name}");
        return s;
    }

    static void NextSize()
    {
        if (queue.Count == 0) { Finish(); return; }
        currentSize = queue.Dequeue();
        lowQuality = false;
        BuildAndBake(currentSize);
    }

    static LightingSettings GetSettings(bool low)
    {
        string path = PresetDir + (low ? "/RoomLighting_Low.lighting" : "/RoomLighting_HQ.lighting");
        var ls = AssetDatabase.LoadAssetAtPath<LightingSettings>(path);
        if (ls == null) { ls = new LightingSettings { name = low ? "RoomLighting_Low" : "RoomLighting_HQ" }; AssetDatabase.CreateAsset(ls, path); }
        ls.bakedGI = true;
        ls.realtimeGI = false;
        ls.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
        ls.mixedBakeMode = MixedLightingMode.IndirectOnly;
        ls.lightmapResolution = low ? 20f : 40f;
        ls.lightmapPadding = 4;
        ls.lightmapMaxSize = 2048;
        ls.directSampleCount = low ? 128 : 512;
        ls.indirectSampleCount = low ? 512 : 2048;
        ls.environmentSampleCount = low ? 256 : 512;
        ls.maxBounces = 4;
        ls.indirectScale = IndirectScale;
        ls.filteringMode = LightingSettings.FilterMode.Auto;
        ls.lightmapCompression = LightmapCompression.HighQuality;
        ls.directionalityMode = LightmapsMode.CombinedDirectional;
        ls.ao = false;
        EditorUtility.SetDirty(ls);
        AssetDatabase.SaveAssets();
        return ls;
    }

    static void BuildAndBake(int S)
    {
        Status = $"build Room{S}" + (lowQuality ? " (low)" : "");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        string scenePath = $"{RoomSceneDir}/Room{S}.unity";

        // 환경광: MainScene 과 동일
        RenderSettings.ambientMode = src.ambientMode; RenderSettings.ambientSkyColor = src.ambSky; RenderSettings.ambientEquatorColor = src.ambEq;
        RenderSettings.ambientGroundColor = src.ambGround; RenderSettings.ambientLight = src.ambLight; RenderSettings.ambientIntensity = src.ambIntensity;
        RenderSettings.skybox = src.skybox; RenderSettings.reflectionIntensity = src.reflIntensity; RenderSettings.defaultReflectionMode = src.reflMode;

        var root = new GameObject($"Room{S}_Baked");
        var office = new GameObject("Office").transform;
        office.SetParent(root.transform, false);
        office.SetPositionAndRotation(src.officePos, src.officeRot);

        float h = S / 2f, th = WallThickness / 2f;
        // 바닥
        var floor = new GameObject(FloorName);
        floor.transform.SetParent(office, false);
        floor.AddComponent<MeshFilter>().sharedMesh = src.floorMeshLM;
        var fr = floor.AddComponent<MeshRenderer>();
        fr.sharedMaterial = src.floorMat;
        floor.transform.localPosition = new Vector3(LocalCX, LocalFloorY, LocalCZ);
        floor.transform.localScale = new Vector3(S / 10f, 1f, S / 10f);
        Setup(floor, FloorName);

        MakeCube(office, WallLeft,  src.wallMat, new Vector3(LocalCX - h - th, LocalWallY, LocalCZ), new Vector3(WallThickness, WallHeight, S), Quaternion.identity);
        MakeCube(office, WallRight, src.wallMat, new Vector3(LocalCX + h + th, LocalWallY, LocalCZ), new Vector3(WallThickness, WallHeight, S), Quaternion.identity);
        MakeCube(office, WallBack,  src.wallMat, new Vector3(LocalCX, LocalWallY, LocalCZ + h + th), new Vector3(WallThickness, WallHeight, S + WallThickness * 2f), Quaternion.Euler(0f, 90f, 0f));
        MakeCube(office, WallFront, src.wallMat, new Vector3(LocalCX, LocalWallY, LocalCZ - h - th), new Vector3(WallThickness, WallHeight, S + WallThickness * 2f), Quaternion.Euler(0f, 90f, 0f));
        MakeCube(office, CeilingName, src.ceilingMat, new Vector3(LocalCX, LocalCeilingY, LocalCZ), new Vector3(WallThickness, S + WallThickness * 2f, S + WallThickness * 2f), Quaternion.Euler(0f, 90f, 90f));

        // 조명 (RoomSizeManager.UpdateLights 와 같은 배치, Baked)
        var lights = new GameObject("BakedLights").transform;
        lights.SetParent(root.transform, false);
        float lightY = WorldWallH - 0.1f;
        int N = S <= 4 ? 2 : 3;
        float step = S / (N + 1f);
        float range = Mathf.Max(3.2f, step * 2.15f);
        float ceilI = (S <= 4 ? 0.85f : S < 10 ? 0.78f : 0.68f) * RuntimeBrightness;
        for (int r = 0; r < N; r++)
        for (int c = 0; c < N; c++)
        {
            var go = new GameObject($"CeilLight_{r}_{c}");
            go.transform.SetParent(lights, false);
            go.transform.position = new Vector3(-S / 2f + step * (c + 1), lightY, -S / 2f + step * (r + 1));
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.range = range; l.intensity = ceilI * BakedLightBoost; l.color = new Color(0.97f, 0.97f, 0.96f);
            l.shadows = LightShadows.Soft; l.shapeRadius = 0.08f; l.lightmapBakeType = LightmapBakeType.Baked;
            MakeFixture(lights, go.transform.position);
        }
        {
            var go = new GameObject("BakedSpot_Fill");
            go.transform.SetParent(lights, false);
            go.transform.SetPositionAndRotation(new Vector3(S * 0.20f, lightY - 0.1f, S * 0.15f), src.fillRot);
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot; l.range = range; l.intensity = FillIntensity * BakedLightBoost; l.color = src.fillColor;
            l.spotAngle = src.fillAngle; l.innerSpotAngle = src.fillInner;
            l.shadows = LightShadows.Soft; l.shapeRadius = 0.08f; l.lightmapBakeType = LightmapBakeType.Baked;
        }

        // 반사 프로브: 방 크기 Box Projection
        var probeGo = new GameObject("RoomReflectionProbe");
        probeGo.transform.SetParent(root.transform, false);
        probeGo.transform.position = new Vector3(0f, 0.6f, 0f);
        var rp = probeGo.AddComponent<ReflectionProbe>();
        rp.mode = ReflectionProbeMode.Baked;
        rp.boxProjection = true;
        rp.size = new Vector3(S, WorldWallH, S);
        rp.center = new Vector3(0f, WorldWallH / 2f - 0.6f, 0f);
        rp.resolution = 512;
        rp.hdr = true;
        rp.importance = 1;
        rp.blendDistance = 0.5f;

        // Light Probe 그리드 (간격 ~0.75m, 높이 0.05/0.3/1.2/2.5)
        var lpg = new GameObject("RoomLightProbes").AddComponent<LightProbeGroup>();
        lpg.transform.SetParent(root.transform, false);
        var pts = new List<Vector3>();
        float inner = h - 0.2f;
        int n = Mathf.Max(2, Mathf.CeilToInt(inner * 2f / 0.75f) + 1);
        float[] heights = { 0.05f, 0.3f, 1.2f, 2.5f };
        for (int ix = 0; ix < n; ix++)
        for (int iz = 0; iz < n; iz++)
        foreach (float y in heights)
            pts.Add(new Vector3(-inner + 2f * inner * ix / (n - 1), y, -inner + 2f * inner * iz / (n - 1)));
        lpg.probePositions = pts.ToArray();

        Lightmapping.lightingSettings = GetSettings(lowQuality);
        EditorSceneManager.SaveScene(scene, scenePath);
        AddToBuildSettings(scenePath);

        Append($"Room{S}: 조명 {N * N}+1, 프로브 {pts.Count}, 반사 {S}x{WorldWallH}x{S}, 품질 {(lowQuality ? "Low" : "HQ")} → 베이크 시작");
        Status = $"baking Room{S}" + (lowQuality ? " (low)" : "");
        bakeStart = DateTime.Now;
        if (!Lightmapping.BakeAsync())
        {
            Append($"Room{S}: BakeAsync 시작 실패");
            results[S] = "bake start failed";
            NextSize();
        }
    }

    // 발광 천장 조명 기구(원판). GI 기여 없음(라이트맵 영향 X), 반사 프로브·Planar Reflection 에 밝은 점으로 보임
    public const float FixtureEmission = 60f;
    static Material fixtureMat;
    static void MakeFixture(Transform parent, Vector3 lightPos)
    {
        if (fixtureMat == null)
        {
            string path = PresetDir + "/CeilingFixture_Emissive.mat";
            fixtureMat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (fixtureMat == null) { fixtureMat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(fixtureMat, path); }
            fixtureMat.SetColor("_BaseColor", Color.white);
            fixtureMat.EnableKeyword("_EMISSION");
            fixtureMat.SetColor("_EmissionColor", new Color(1f, 0.98f, 0.94f) * FixtureEmission);
            fixtureMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(fixtureMat);
        }
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        go.name = "CeilingFixture";
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(lightPos.x, WorldWallH - 0.012f, lightPos.z);
        go.transform.localScale = new Vector3(0.32f, 0.01f, 0.32f);
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = fixtureMat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ReflectionProbeStatic);
    }

    static void MakeCube(Transform parent, string name, Material mat, Vector3 lp, Vector3 ls, Quaternion lr)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = lp; go.transform.localScale = ls; go.transform.localRotation = lr;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        Setup(go, name);
    }

    static void Setup(GameObject go, string sourceName)
    {
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        var r = go.GetComponent<MeshRenderer>();
        r.receiveGI = ReceiveGI.Lightmaps;
        r.shadowCastingMode = ShadowCastingMode.On;
        go.AddComponent<RoomVisualMirror>().sourceName = sourceName;
    }

    static void AddToBuildSettings(string path)
    {
        var list = EditorBuildSettings.scenes.ToList();
        if (list.Any(s => s.path == path)) return;
        list.Add(new EditorBuildSettingsScene(path, true));
        EditorBuildSettings.scenes = list.ToArray();
    }

    static void Tick()
    {
        if (!Running || Status.StartsWith("build")) return;
        if (Lightmapping.isRunning)
        {
            double min = (DateTime.Now - bakeStart).TotalMinutes;
            Status = $"baking Room{currentSize}{(lowQuality ? " (low)" : "")} {Lightmapping.buildProgress * 100f:F0}% {min:F1}min";
            if (!lowQuality && min > TimeoutMinutes)
            {
                Append($"Room{currentSize}: {TimeoutMinutes}분 초과 → 취소 후 Low 품질로 재베이크");
                Lightmapping.Cancel();
                lowQuality = true;
                EditorApplication.delayCall += () => BuildAndBake(currentSize);
                Status = "build (restart low)";
            }
            return;
        }
        if (Status.StartsWith("baking"))
        {
            double min = (DateTime.Now - bakeStart).TotalMinutes;
            var scene = SceneManager.GetActiveScene();
            EditorSceneManager.SaveScene(scene);
            string info = $"{min:F1}분, lightmaps={LightmapSettings.lightmaps.Length}, probes={(LightmapSettings.lightProbes != null ? LightmapSettings.lightProbes.count : 0)}, 품질={(lowQuality ? "Low" : "HQ")}";
            results[currentSize] = info;
            Append($"Room{currentSize}: 베이크 완료 {info}");
            NextSize();
        }
    }

    static void Finish()
    {
        EditorApplication.update -= Tick;
        EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
        Running = false;
        Status = "done: " + string.Join(" | ", results.Select(kv => $"Room{kv.Key} {kv.Value}"));
        Append(Status);
        File.WriteAllText(Path.Combine(PresetDir, "bake_log.txt"), log.ToString());
        AssetDatabase.Refresh();
    }
}
