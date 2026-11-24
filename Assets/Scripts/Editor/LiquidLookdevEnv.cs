using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// 룩뎁 씬 "환경 품질 최대화" 실험(q1~q5). MainScene·시뮬레이션 코드는 건드리지 않는다.
/// - q1: 베이크된 Room8 을 additive 로 불러 간접광·AO·반사 프로브 사용, 룩뎁 전용 렌더러(SSAO), 반짝임은 MainScene 경로
/// - 캡처: outputs/liquid_lookdev/{prefix}_{바닥}.png (실사 | Unity), 바닥 영역 평균 밝기를 실사에 맞추는 자동 노출
/// </summary>
public static class LiquidLookdevEnv
{
    public const string LookdevScene = "Assets/Scenes/LiquidLookdev.unity";
    public const string RoomScene = "Assets/Scenes/Rooms/Room8.unity";
    /// <summary>l1: 실시간 조명 모드용 룩뎁 전용 방(간접광만 베이크). null 이면 원래 Room8</summary>
    public static string RoomOverride;
    public static string CurrentRoom => string.IsNullOrEmpty(RoomOverride) ? RoomScene : RoomOverride;
    public const string LdDir = "Assets/Lookdev";
    public const string VolumeProfilePath = LdDir + "/LookdevVolume.asset";
    public const string RendererPath = "Assets/Settings/Lookdev_Renderer.asset";
    const string OutDir = "outputs/liquid_lookdev";

    public class Options
    {
        public string prefix;
        public int res = 512;          // 렌더 해상도 (512 로 박스 축소)
        public int reflRes = 1024;     // 바닥 Planar Reflection 해상도
        public bool save2k;            // 렌더 원본도 저장 ({prefix}_{바닥}_2k.png)
        public bool cameraFx;          // q4: 블러·센서 노이즈(실사에서 추정)·대비 맞춤
        public bool pbrMaterials;      // q2: 바닥 4종·벽·천장을 CC0 고해상도 PBR 재질로 (캡처 중에만 교체)
        // w4: 색온도·노출
        public string onlyKey;         // 이 바닥만 캡처
        public float kelvin;           // >0: 실시간 Key 스팟(색온도) 켜기 + 반짝임 전용 배열 색(_SpecLightTint)도 같은 색
        public float wbTemperature;    // 후처리 화이트밸런스 temperature (카메라 자동 WB 잔차)
        public float? fixedEv;         // 지정 시 자동 노출 대신 이 EV
        public float? fixedContrast;   // 지정 시 대비 맞춤 대신 이 값
        public bool saveUnityOnly;     // Unity 이미지만 따로 ({prefix}_{바닥}_unity.png)
    }

    public static float LastEv, LastContrast;

    public static Color KelvinColor(float k)
    {
        var c = Mathf.CorrelatedColorTemperatureToRGB(k);
        float m = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
        return new Color(c.r / m, c.g / m, c.b / m, 1f);
    }

    /// <summary>룩뎁 실시간 Key 스팟 (MainScene RealtimeSpot_Key 와 같은 성격: 천장 2.8m, 그림자 Soft, 세기 1)</summary>
    static Light EnsureKeyLight(Scene ld)
    {
        var go = FindInScene(ld, "RealtimeKey");
        if (go == null)
        {
            go = new GameObject("RealtimeKey");
            SceneManager.MoveGameObjectToScene(go, ld);
            go.transform.position = new Vector3(-0.8f, 2.8f, 0.9f);
            go.transform.rotation = Quaternion.LookRotation(new Vector3(0.3f, -2.8f, 0.9f));
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot; l.spotAngle = 80f; l.innerSpotAngle = 40f; l.range = 10f; l.intensity = 1f;
            l.shadows = LightShadows.Soft; l.lightmapBakeType = LightmapBakeType.Realtime;
        }
        return go.GetComponent<Light>();
    }

    // q2 재질 (Assets/Lookdev/Textures/{이름}, fetch_pbr.py). 타일 크기(m): Poly Haven 은 실측 치수, ambientCG 는 추정
    internal static readonly (string key, float tileM)[] PbrFloors = { ("wood", 1.7f), ("pvc", 0.4f), ("marble", 0.5f), ("laminate", 1.7f) };

    /// <summary>D1: 룩뎁 PBR 재질을 2K 사본(Textures2K)으로 다시 연결 (4K 원본은 커밋 제외)</summary>
    public static string RepointPbrMaterials()
    {
        foreach (var f in PbrFloors) PbrMaterial(f.key, Vector2.one * (8f / f.tileM), 1f);
        PbrMaterial("wall", new Vector2(8.6f / 3f, 1f), 1f);
        PbrMaterial("wall", new Vector2(8.6f / 3f, 8.6f / 3f), 1f);
        AssetDatabase.SaveAssets();
        return "ok";
    }

    internal static Material PbrMaterial(string name, Vector2 tiling, float smoothMul)
    {
        string dir = LdDir + "/Textures2K/" + name;   // M1: 2K 사본 사용 (4K 원본은 .gitignore, 삭제 안 함)
        string matPath = LdDir + "/Materials/LD_" + name + (tiling.y > 2.5f && name == "wall" ? "_ceiling" : "") + ".mat";
        if (!AssetDatabase.IsValidFolder(LdDir + "/Materials")) AssetDatabase.CreateFolder(LdDir, "Materials");
        Texture2D T(string suffix, bool linear, bool normal)
        {
            string path = dir + "/" + name + "_" + suffix + ".png";
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return null;
            bool dirty = false;
            if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (ti.sRGBTexture == linear) { ti.sRGBTexture = !linear; dirty = true; }
            if (ti.maxTextureSize < 4096) { ti.maxTextureSize = 4096; dirty = true; }
            if (ti.anisoLevel < 8) { ti.anisoLevel = 8; dirty = true; }
            if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
            if (dirty) ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, matPath); }
        var albedo = T("albedo", false, false); var nrm = T("normal", true, true); var ms = T("metallicSmooth", true, false); var ao = T("ao", true, false);
        mat.SetTexture("_BaseMap", albedo); mat.SetColor("_BaseColor", Color.white);
        mat.SetTextureScale("_BaseMap", tiling);
        mat.SetTexture("_BumpMap", nrm); mat.SetFloat("_BumpScale", 1f); mat.EnableKeyword("_NORMALMAP");
        mat.SetTexture("_MetallicGlossMap", ms); mat.SetFloat("_Smoothness", smoothMul); mat.SetFloat("_SmoothnessTextureChannel", 0f);
        mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        if (ao != null) { mat.SetTexture("_OcclusionMap", ao); mat.SetFloat("_OcclusionStrength", 1f); mat.EnableKeyword("_OCCLUSIONMAP"); }
        mat.SetFloat("_EnvironmentReflections", 1f); mat.SetFloat("_SpecularHighlights", 1f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // ───────────────────────── 씬 준비 ─────────────────────────

    public static Scene EnsureRoom()
    {
        var ld = SceneManager.GetSceneByPath(LookdevScene);
        if (!ld.isLoaded) ld = EditorSceneManager.OpenScene(LookdevScene, OpenSceneMode.Single);
        // 다른 방 씬이 열려 있으면 닫음 (Room8 ↔ Room8_LD 전환)
        foreach (var other in new[] { RoomScene, "Assets/Scenes/Lookdev/Room8_LD.unity" })
        {
            if (other == CurrentRoom) continue;
            var os = SceneManager.GetSceneByPath(other);
            if (os.isLoaded) EditorSceneManager.CloseScene(os, true);
        }
        var room = SceneManager.GetSceneByPath(CurrentRoom);
        if (!room.isLoaded) room = EditorSceneManager.OpenScene(CurrentRoom, OpenSceneMode.Additive);
        // Room8 을 활성 씬으로: 그 씬의 라이팅 설정(환경광)·Light Probe 를 사용 (MainScene 실행 중과 같은 방식)
        SceneManager.SetActiveScene(room);
        LightProbes.Tetrahedralize();
        var rig = Object.FindAnyObjectByType<LiquidLookdevRig>();
        if (rig != null)
        {
            var floor = room.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true)).FirstOrDefault(r => r.name == "Plane");
            if (floor != null) rig.floorRenderer = floor;   // 씬 간 참조는 저장 안 됨 → 매번 연결
        }
        return room;
    }

    internal static GameObject FindInScene(Scene s, string name) =>
        s.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).Select(t => t.gameObject).FirstOrDefault(g => g.name == name);

    public static string SetupQ1()
    {
        var room = EnsureRoom();
        var ld = SceneManager.GetSceneByPath(LookdevScene);
        var sb = new System.Text.StringBuilder();

        // 룩뎁 자체 바닥·벽·실시간 천장 조명 끄기 (Room8 베이크 바닥·벽·천장 사용)
        foreach (var n in new[] { "Floor", "Wall_Front", "Wall_Left", "CeilLight_A", "CeilLight_B" })
        {
            var go = FindInScene(ld, n);
            if (go != null) { go.SetActive(false); sb.Append(n + " off, "); }
        }

        // 룩뎁 전용 렌더러: PC_Renderer 복사 + SSAO 켜기 → PC_RPAsset 렌더러 목록에 추가 (기본 렌더러 0 은 그대로)
        int rendererIndex = EnsureLookdevRenderer(sb);
        var rig = Object.FindAnyObjectByType<LiquidLookdevRig>();
        var camData = rig.captureCamera.GetComponent<UniversalAdditionalCameraData>();
        camData.SetRenderer(rendererIndex);
        camData.renderShadows = true;
        camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        camData.antialiasingQuality = AntialiasingQuality.High;

        // 노출 Volume (룩뎁 씬 전역)
        EnsureVolume(ld);

        EditorSceneManager.MarkSceneDirty(ld);
        EditorSceneManager.SaveScene(ld);
        sb.Append(" renderer=" + rendererIndex + " lightmaps=" + LightmapSettings.lightmaps.Length + " probes=" + (LightmapSettings.lightProbes != null ? LightmapSettings.lightProbes.count : 0));
        return sb.ToString();
    }

    static int EnsureLookdevRenderer(System.Text.StringBuilder sb)
    {
        var urp = (UniversalRenderPipelineAsset)GraphicsSettings.defaultRenderPipeline;
        var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
        if (data == null)
        {
            AssetDatabase.CopyAsset("Assets/Settings/PC_Renderer.asset", RendererPath);
            AssetDatabase.ImportAsset(RendererPath);
            data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
        }
        foreach (var f in data.rendererFeatures)
        {
            if (f is ScreenSpaceAmbientOcclusion ssao)
            {
                ssao.SetActive(true);
                var so = new SerializedObject(ssao);
                var st = so.FindProperty("m_Settings");
                void Set(string n, System.Action<SerializedProperty> a) { var p = st.FindPropertyRelative(n); if (p != null) a(p); else sb.Append("[no " + n + "] "); }
                Set("Intensity", p => p.floatValue = 1.2f);
                Set("Radius", p => p.floatValue = 0.3f);
                Set("DirectLightingStrength", p => p.floatValue = 0.3f);
                Set("Downsample", p => p.boolValue = false);
                Set("AfterOpaque", p => p.boolValue = false);
                Set("Samples", p => p.enumValueIndex = 0);   // High
                Set("BlurQuality", p => p.enumValueIndex = 0); // High
                Set("Source", p => p.enumValueIndex = 1);     // DepthNormals
                Set("NormalSamples", p => p.enumValueIndex = 2); // High
                Set("AOMethod", p => p.enumValueIndex = 1);       // l6: InterleavedGradient — BlueNoise 는 프레임마다 달라 같은 설정에서도 결과가 바뀜
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(ssao);
                sb.Append("SSAO on, ");
            }
        }
        EditorUtility.SetDirty(data);

        var uso = new SerializedObject(urp);
        var list = uso.FindProperty("m_RendererDataList");
        for (int i = 0; i < list.arraySize; i++)
            if (list.GetArrayElementAtIndex(i).objectReferenceValue == data) return i;
        list.arraySize++;
        list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = data;
        uso.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(urp);
        AssetDatabase.SaveAssets();
        return list.arraySize - 1;
    }

    public static VolumeProfile EnsureVolume(Scene ld)
    {
        if (!AssetDatabase.IsValidFolder(LdDir)) AssetDatabase.CreateFolder("Assets", "Lookdev");
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VolumeProfilePath);
        }
        if (!profile.TryGet<ColorAdjustments>(out var ca)) { ca = profile.Add<ColorAdjustments>(true); AssetDatabase.AddObjectToAsset(ca, profile); }
        ca.postExposure.overrideState = true;
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();

        var go = FindInScene(ld, "LookdevVolume");
        if (go == null)
        {
            go = new GameObject("LookdevVolume");
            SceneManager.MoveGameObjectToScene(go, ld);
        }
        var v = go.GetComponent<Volume>() ?? go.AddComponent<Volume>();
        v.isGlobal = true; v.priority = 100f; v.sharedProfile = profile;
        return profile;
    }

    // ───────────────────────── w1 경계 검증 ─────────────────────────

    /// <summary>
    /// 물 셰이더가 실제로 그리는 알파(디버그: 알파만 출력)와 GT 셰이더(Hidden/LiquidGroundTruthMask) 마스크를
    /// 같은 카메라·MSAA 없이 렌더해 비교. 반환: 픽셀 수·IoU·불일치 픽셀이 경계에서 몇 px 떨어졌는지
    /// </summary>
    public static string VerifyEdge(int res = 512)
    {
        EnsureRoom();
        var rig = Object.FindAnyObjectByType<LiquidLookdevRig>();
        var cam = rig.captureCamera;
        var pr = rig.puddleRenderer;
        var camData = cam.GetComponent<UniversalAdditionalCameraData>();
        int prevMask = cam.cullingMask, prevLayer = pr.gameObject.layer;
        bool prevPost = camData.renderPostProcessing;
        var prevAA = camData.antialiasing;
        var prevMat = pr.sharedMaterial;
        var sb = new System.Text.StringBuilder();
        var masks = new[] { 0, 1, 2 };
        try
        {
            pr.gameObject.layer = 31; cam.cullingMask = 1 << 31;
            camData.renderPostProcessing = false; camData.antialiasing = AntialiasingMode.None;
            foreach (int mi in masks)
            {
                var maskTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/LiquidMasksWater/water_mask_" + mi.ToString("000") + ".png");
                rig.puddleMask = maskTex; rig.ApplyMask();
                var mpb = new MaterialPropertyBlock();
                pr.GetPropertyBlock(mpb); mpb.SetFloat("_DebugAlpha", 1f); pr.SetPropertyBlock(mpb);
                var a = RenderGray(cam, res);
                pr.GetPropertyBlock(mpb); mpb.SetFloat("_DebugAlpha", 0f); pr.SetPropertyBlock(mpb);

                var gtMat = new Material(Shader.Find("Hidden/LiquidGroundTruthMask"));
                Shader.SetGlobalTexture("_GTMaskTex", maskTex); Shader.SetGlobalFloat("_GTUseMask", 1f);
                pr.sharedMaterial = gtMat;
                var g = RenderGray(cam, res);
                pr.sharedMaterial = prevMat;
                Shader.SetGlobalFloat("_GTUseMask", 0f);
                Object.DestroyImmediate(gtMat);

                int na = 0, ng = 0, inter = 0, uni = 0; var hist = new int[4];
                for (int i = 0; i < a.Length; i++)
                {
                    bool A = a[i] > 0.455f, G = g[i] > 0.5f;   // 보이는 경계 = 안쪽 알파(_Opacity 0.92)의 50% (half 정밀도 여유)
                    if (A) na++; if (G) ng++; if (A && G) inter++; if (A || G) uni++;
                    if (A != G)
                    {
                        // 불일치 픽셀에서 가장 가까운 반대 판정 픽셀까지 거리 (체비쇼프, 최대 3)
                        int x = i % res, y = i / res, d = 1;
                        for (; d <= 3; d++)
                        {
                            bool found = false;
                            for (int yy = y - d; yy <= y + d && !found; yy++)
                                for (int xx = x - d; xx <= x + d && !found; xx++)
                                    if (xx >= 0 && yy >= 0 && xx < res && yy < res && ((g[yy * res + xx] > 0.5f) == A)) found = true;
                            if (found) break;
                        }
                        hist[Mathf.Min(d, 4) - 1]++;
                    }
                }
                sb.Append("mask" + mi + ": visible=" + na + " gt=" + ng + " IoU=" + (uni > 0 ? inter / (float)uni : 0f).ToString("F4") +
                          " mismatch@1px=" + hist[0] + " @2px=" + hist[1] + " @3px=" + hist[2] + " >3px=" + hist[3] + "; ");
            }
        }
        finally
        {
            pr.gameObject.layer = prevLayer; cam.cullingMask = prevMask;
            camData.renderPostProcessing = prevPost; camData.antialiasing = prevAA;
            pr.sharedMaterial = prevMat;
            rig.puddleMask = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/LiquidMasksWater/water_mask_000.png"); rig.ApplyMask();
        }
        return sb.ToString();
    }

    static float[] RenderGray(Camera cam, int res)
    {
        var rt = new RenderTexture(res, res, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { antiAliasing = 1 };
        rt.Create();
        var prev = cam.targetTexture; var prevClear = cam.clearFlags; var prevBg = cam.backgroundColor;
        cam.targetTexture = rt; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
        cam.Render();
        cam.targetTexture = prev; cam.clearFlags = prevClear; cam.backgroundColor = prevBg;
        var tex = new Texture2D(res, res, TextureFormat.RGBAHalf, false, true);
        var act = RenderTexture.active; RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0, 0, res, res), 0, 0); tex.Apply();
        RenderTexture.active = act; rt.Release(); Object.DestroyImmediate(rt);
        var px = tex.GetPixels(); Object.DestroyImmediate(tex);
        var o = new float[px.Length];
        for (int i = 0; i < px.Length; i++) o[i] = px[i].r;
        return o;
    }

    // ───────────────────────── q5 소품 ─────────────────────────
    const string ModelDir = LdDir + "/Models";

    static Material PropMaterial(string id, string matName, float smooth, float metal)
    {
        string matPath = ModelDir + "/" + id + "/LD_" + matName + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, matPath); }
        string tdir = ModelDir + "/" + id + "/textures/";
        Texture2D Find(string key, bool normal)
        {
            foreach (var ext in new[] { ".jpg", ".png", ".exr" })
            {
                string path = tdir + matName + "_" + key + "_2k" + ext;
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;
                if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
                return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            return null;
        }
        var diff = Find("diff", false); var nrm = Find("nor_gl", true);
        mat.SetTexture("_BaseMap", diff); mat.SetColor("_BaseColor", Color.white);
        if (nrm != null) { mat.SetTexture("_BumpMap", nrm); mat.EnableKeyword("_NORMALMAP"); }
        mat.SetFloat("_Smoothness", smooth); mat.SetFloat("_Metallic", metal);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static GameObject PlaceModel(Transform parent, string id, Vector3 pos, Vector3 euler, string[] keepChildren, (string mat, float smooth, float metal)[] mats)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(ModelDir + "/" + id + "/" + id + ".fbx");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
        go.transform.SetParent(parent, false);
        go.transform.localRotation = Quaternion.Euler(euler) * src.transform.localRotation;
        var matMap = mats.ToDictionary(m => m.mat, m => PropMaterial(id, m.mat, m.smooth, m.metal));
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (keepChildren != null && !keepChildren.Contains(r.name)) { r.gameObject.SetActive(false); continue; }
            r.sharedMaterials = r.sharedMaterials.Select(m => m != null && matMap.TryGetValue(m.name, out var nm) ? nm : m).ToArray();
            r.shadowCastingMode = ShadowCastingMode.On;
            r.lightProbeUsage = LightProbeUsage.BlendProbes;
        }
        // 보이는 자식들 경계 중심을 pos 에, 바닥(y=0)에 붙임
        var rs = go.GetComponentsInChildren<Renderer>(false);
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        go.transform.position += new Vector3(pos.x - b.center.x, -b.min.y, pos.z - b.center.z);
        return go;
    }

    /// <summary>바닥에 놓인 전선: 반지름 radius 튜브를 제어점 곡선(Catmull-Rom)으로</summary>
    static GameObject MakeCable(Transform parent, string name, Vector3[] ctrl, float radius, Color color, float smooth)
    {
        var pts = new List<Vector3>();
        for (int i = 0; i < ctrl.Length - 1; i++)
        {
            Vector3 p0 = ctrl[Mathf.Max(i - 1, 0)], p1 = ctrl[i], p2 = ctrl[i + 1], p3 = ctrl[Mathf.Min(i + 2, ctrl.Length - 1)];
            for (int k = 0; k < 24; k++)
            {
                float t = k / 24f, t2 = t * t, t3 = t2 * t;
                pts.Add(0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
            }
        }
        pts.Add(ctrl[ctrl.Length - 1]);
        const int seg = 10;
        var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
        float len = 0f;
        for (int i = 0; i < pts.Count; i++)
        {
            var fwd = (pts[Mathf.Min(i + 1, pts.Count - 1)] - pts[Mathf.Max(i - 1, 0)]).normalized;
            var side = Vector3.Cross(Vector3.up, fwd).normalized; var up = Vector3.Cross(fwd, side);
            if (i > 0) len += Vector3.Distance(pts[i], pts[i - 1]);
            for (int j = 0; j <= seg; j++)
            {
                float a = j / (float)seg * Mathf.PI * 2f;
                var n = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                verts.Add(pts[i] + new Vector3(0, radius, 0) + n * radius); norms.Add(n); uvs.Add(new Vector2(j / (float)seg, len * 20f));
            }
        }
        for (int i = 0; i < pts.Count - 1; i++)
            for (int j = 0; j < seg; j++)
            {
                int a = i * (seg + 1) + j, b = a + seg + 1;
                tris.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
            }
        var mesh = new Mesh { name = name };
        mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0); mesh.RecalculateBounds();
        string meshPath = ModelDir + "/" + name + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (existing != null) { existing.Clear(); EditorUtility.CopySerialized(mesh, existing); mesh = existing; }
        else AssetDatabase.CreateAsset(mesh, meshPath);
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        string matPath = ModelDir + "/LD_" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, matPath); }
        mat.SetColor("_BaseColor", color); mat.SetFloat("_Smoothness", smooth); mat.SetFloat("_Metallic", 0f);
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.lightProbeUsage = LightProbeUsage.BlendProbes;
        return go;
    }

    public static string SetupQ5()
    {
        EnsureRoom();
        var ld = SceneManager.GetSceneByPath(LookdevScene);
        var old = FindInScene(ld, "Props");
        if (old != null) Object.DestroyImmediate(old);
        var root = new GameObject("Props");
        SceneManager.MoveGameObjectToScene(root, ld);
        var t = root.transform;
        // 웅덩이(카메라 앞 0.6m) 뒤쪽 1.2~2.7m, 시야 ±1m 안 → 웅덩이 반사에 비침
        PlaceModel(t, "book_encyclopedia_set_01", new Vector3(-0.45f, 0, 1.7f), new Vector3(0, 40, 0), null,
            new[] { ("book_encyclopedia_set_01_cover", 0.45f, 0f), ("book_encyclopedia_set_01_paper", 0.15f, 0f) });
        PlaceModel(t, "binder_notebook", new Vector3(0.05f, 0, 1.35f), new Vector3(90, 0, 35), new[] { "binder_notebook_closed" },
            new[] { ("binder_notebook", 0.4f, 0f) });
        PlaceModel(t, "vintage_suitcase", new Vector3(0.75f, 0, 2.35f), new Vector3(0, -25, 0), new[] { "vintage_suitcase_02_bottom", "vintage_suitcase_02_clasp", "vintage_suitcase_02_handle", "vintage_suitcase_02_top" },
            new[] { ("vintage_suitcase_02", 0.35f, 0f) });
        PlaceModel(t, "metal_trash_can", new Vector3(1.05f, 0, 3.0f), new Vector3(0, 40, 0), new[] { "metal_trash_can", "metal_trash_can_handle_left", "metal_trash_can_handle_right", "metal_trash_can_lid" },
            new[] { ("metal_trash_can", 0.55f, 1f) });
        PlaceModel(t, "cardboard_box_01", new Vector3(-0.95f, 0, 2.2f), new Vector3(0, 25, 0), null,
            new[] { ("cardboard_box_01", 0.12f, 0f) });
        PlaceModel(t, "plastic_crate_01", new Vector3(0.3f, 0, 2.7f), new Vector3(0, 8, 0), null,
            new[] { ("plastic_crate_01", 0.45f, 0f) });
        MakeCable(t, "Cable_Black", new[] { new Vector3(-1.4f, 0, 1.15f), new Vector3(-0.8f, 0, 1.3f), new Vector3(-0.2f, 0, 1.15f), new Vector3(0.35f, 0, 1.4f), new Vector3(0.6f, 0, 1.95f), new Vector3(1.3f, 0, 2.05f) },
            0.0035f, new Color(0.02f, 0.02f, 0.02f), 0.55f);
        MakeCable(t, "Cable_White", new[] { new Vector3(-0.7f, 0, 2.6f), new Vector3(-0.4f, 0, 2.1f), new Vector3(-0.55f, 0, 1.8f), new Vector3(-0.1f, 0, 1.75f) },
            0.0025f, new Color(0.8f, 0.8f, 0.78f), 0.4f);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(ld);
        EditorSceneManager.SaveScene(ld);
        return "props=" + root.transform.childCount;
    }

    // ───────────────────────── w3 반사 대비 ─────────────────────────

    /// <summary>앞 벽 아래쪽 흰 띠(반사에 비치는 높이) + 웅덩이 뒤 검은 가방. Props 아래에 추가</summary>
    public static string SetupW3()
    {
        EnsureRoom();
        var ld = SceneManager.GetSceneByPath(LookdevScene);
        var props = FindInScene(ld, "Props");
        foreach (var n in new[] { "WhiteWallStrip", "BlackBag" }) { var o = FindInScene(ld, n); if (o != null) Object.DestroyImmediate(o); }

        // 흰 띠: 앞 벽 안쪽 면(z=4.0) 바로 앞, 높이 0~0.6m (웅덩이 반사는 낮은 물체만 비침: 3m 앞에서 약 0.45m 높이까지)
        string wPath = LdDir + "/Materials/LD_WhiteStrip.mat";
        var wMat = AssetDatabase.LoadAssetAtPath<Material>(wPath);
        if (wMat == null) { wMat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(wMat, wPath); }
        wMat.SetColor("_BaseColor", new Color(0.92f, 0.92f, 0.9f)); wMat.SetFloat("_Smoothness", 0.35f); wMat.SetFloat("_Metallic", 0f);
        var strip = GameObject.CreatePrimitive(PrimitiveType.Quad);
        strip.name = "WhiteWallStrip";
        Object.DestroyImmediate(strip.GetComponent<Collider>());
        strip.transform.SetParent(props.transform, false);
        strip.transform.position = new Vector3(0f, 0.3f, 3.995f);
        strip.transform.rotation = Quaternion.identity;   // Unity Quad 앞면은 -z (카메라 쪽)
        strip.transform.localScale = new Vector3(7.9f, 0.6f, 1f);   // 앞 벽 전체 폭
        var sr = strip.GetComponent<MeshRenderer>(); sr.sharedMaterial = wMat; sr.lightProbeUsage = LightProbeUsage.BlendProbes;

        // 검은 가방: vintage_suitcase_01 을 검정 가죽 느낌으로 (알베도 × 0.08)
        var bag = PlaceModel(props.transform, "vintage_suitcase", new Vector3(-0.3f, 0, 2.25f), new Vector3(0, 15, 0),
            new[] { "vintage_suitcase_01_bottom", "vintage_suitcase_01_clasp", "vintage_suitcase_01_handle", "vintage_suitcase_01_top" },
            new[] { ("vintage_suitcase_01", 0.4f, 0f) });
        bag.name = "BlackBag";
        string bPath = ModelDir + "/vintage_suitcase/LD_vintage_suitcase_01_black.mat";
        var src = AssetDatabase.LoadAssetAtPath<Material>(ModelDir + "/vintage_suitcase/LD_vintage_suitcase_01.mat");
        var bMat = AssetDatabase.LoadAssetAtPath<Material>(bPath);
        if (bMat == null) { bMat = new Material(src); AssetDatabase.CreateAsset(bMat, bPath); }
        bMat.CopyPropertiesFromMaterial(src); bMat.SetColor("_BaseColor", new Color(0.08f, 0.08f, 0.085f)); bMat.SetFloat("_Smoothness", 0.45f);
        foreach (var r in bag.GetComponentsInChildren<Renderer>(false)) r.sharedMaterials = r.sharedMaterials.Select(_ => bMat).ToArray();
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(ld);
        EditorSceneManager.SaveScene(ld);
        return "white strip + black bag";
    }

    /// <summary>반짝임 임계값용: 천장 기구 방출 세기, 바닥 Planar Reflection RT(HDR, 노출 전) 휘도 분포</summary>
    public static string MeasureReflection()
    {
        EnsureRoom();
        var rig = Object.FindAnyObjectByType<LiquidLookdevRig>();
        var fpr = Object.FindObjectsByType<FloorPlanarReflection>().FirstOrDefault(f => f.resolution == 2048) ?? rig.planarReflection;
        var fixture = AssetDatabase.FindAssets("CeilingFixture_Emissive t:Material").Select(g => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g))).FirstOrDefault();
        float fixtureLum = fixture != null && fixture.HasProperty("_EmissionColor") ? Luma(fixture.GetColor("_EmissionColor")) : -1f;
        fpr.Begin(rig.captureCamera);
        var rt = fpr.Texture;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBAHalf, false, true);
        var act = RenderTexture.active; RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
        RenderTexture.active = act; fpr.End();
        var px = tex.GetPixels(); Object.DestroyImmediate(tex);
        var lum = px.Select(Luma).OrderBy(v => v).ToArray();
        float P(float q) => lum[Mathf.Clamp((int)(q * (lum.Length - 1)), 0, lum.Length - 1)];
        return "fixtureEmission=" + fixtureLum.ToString("F1") + " reflRT lum p50=" + P(0.5f).ToString("F3") + " p99=" + P(0.99f).ToString("F3") +
               " p99.9=" + P(0.999f).ToString("F3") + " max=" + lum[lum.Length - 1].ToString("F3") + " res=" + rt.width;
    }

    // ───────────────────────── 캡처 ─────────────────────────

    public static string Capture(Options o)
    {
        EnsureRoom();
        var ld = SceneManager.GetSceneByPath(LookdevScene);
        var profile = EnsureVolume(ld);
        profile.TryGet<ColorAdjustments>(out var ca);
        // q4 카메라 효과 (Volume): ACES 톤매핑, 약한 블룸, 비네팅 — cameraFx 일 때만 켬
        T Comp<T>() where T : VolumeComponent
        {
            if (!profile.TryGet<T>(out var c)) { c = profile.Add<T>(true); AssetDatabase.AddObjectToAsset(c, profile); }
            return c;
        }
        var tone = Comp<Tonemapping>(); tone.mode.Override(TonemappingMode.ACES);
        var bloom = Comp<Bloom>(); bloom.intensity.Override(0.25f); bloom.threshold.Override(1.0f); bloom.scatter.Override(0.6f);
        var vig = Comp<Vignette>(); vig.intensity.Override(0.22f); vig.smoothness.Override(0.5f);
        tone.active = bloom.active = vig.active = o.cameraFx;
        var wb = Comp<WhiteBalance>(); wb.temperature.Override(o.wbTemperature); wb.active = o.kelvin > 0f;
        var keyLight = EnsureKeyLight(ld);
        keyLight.enabled = o.kelvin > 0f;
        if (o.kelvin > 0f)
        {
            var kc = KelvinColor(o.kelvin);
            keyLight.color = kc;
            Shader.SetGlobalVector("_SpecLightTint", new Vector4(kc.r, kc.g, kc.b, 1f));
        }
        else Shader.SetGlobalVector("_SpecLightTint", Vector4.zero);
        ca.contrast.overrideState = o.cameraFx; ca.contrast.value = 0f;
        var rig = Object.FindAnyObjectByType<LiquidLookdevRig>();
        var floorR = rig.floorRenderer;
        var origMat = floorR.sharedMaterial;
        var prevMask = rig.puddleMask;
        var prevFloorMats = rig.floorMaterials;
        // 반사 해상도별 FloorPlanarReflection (같은 컴포넌트의 해상도를 바꾸면 편집 모드에서 Destroy 가 불려 오류) → 해상도마다 따로
        var prevRefl = rig.planarReflection;
        if (rig.planarReflection == null || rig.planarReflection.resolution != o.reflRes)
        {
            var fpr = Object.FindObjectsByType<FloorPlanarReflection>().FirstOrDefault(f => f.resolution == o.reflRes);
            if (fpr == null)
            {
                var go = new GameObject("PlanarRefl_" + o.reflRes);
                SceneManager.MoveGameObjectToScene(go, ld);
                fpr = go.AddComponent<FloorPlanarReflection>();
                fpr.resolution = o.reflRes;
            }
            rig.planarReflection = fpr;
        }
        var wallSwaps = new List<(Renderer r, Material m)>();
        if (o.pbrMaterials)
        {
            rig.floorMaterials = PbrFloors.Select(f => PbrMaterial(f.key, Vector2.one * (8f / f.tileM), 1f)).ToArray();
            var wallMat = PbrMaterial("wall", new Vector2(8.6f / 3f, 1f), 1f);
            var ceilMat = PbrMaterial("wall", new Vector2(8.6f / 3f, 8.6f / 3f), 1f);
            var room = SceneManager.GetSceneByPath(CurrentRoom);
            foreach (var r in room.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true)))
                if (r.name.StartsWith("Cube")) { wallSwaps.Add((r, r.sharedMaterial)); r.sharedMaterial = r.name == "Cube (7)" ? ceilMat : wallMat; }
            AssetDatabase.SaveAssets();
        }
        Directory.CreateDirectory(OutDir);
        var sb = new System.Text.StringBuilder();
        var P = LiquidLookdevTools.Photos;
        try
        {
            for (int i = 0; i < P.GetLength(0); i++)
            {
                string key = P[i, 0];
                if (!string.IsNullOrEmpty(o.onlyKey) && key != o.onlyKey) continue;
                int fi = System.Array.IndexOf(rig.floorKeys, key);
                rig.ApplyFloor(fi);
                rig.puddleMask = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/LiquidMasksWater/water_mask_" + int.Parse(P[i, 2]).ToString("000") + ".png");

                var photo = new Texture2D(2, 2, TextureFormat.RGB24, false);
                photo.LoadImage(File.ReadAllBytes(P[i, 1]));
                var photoLin = Linearize(photo.GetPixels());
                var ps = Stats(photoLin, photo.width, photo.height);
                var psAll = Stats(photoLin, photo.width, photo.height, 1f);   // 대비는 전체 이미지 std 로 맞춤

                // 자동 노출: 바닥 영역(아래 40%) 평균 휘도를 실사에 맞춤 (실제 카메라 자동 노출 역할)
                float ev = 0f; Color[] lin = null; Stat us = default;
                if (o.cameraFx) ca.contrast.overrideState = true;
                float contrast = 0f;
                if (o.fixedContrast.HasValue) contrast = o.fixedContrast.Value;
                int iters = o.fixedEv.HasValue ? 0 : (o.cameraFx ? 6 : 4);
                if (o.fixedEv.HasValue) ev = o.fixedEv.Value;
                for (int it = 0; it < iters; it++)
                {
                    ca.postExposure.value = ev;
                    if (o.cameraFx) ca.contrast.value = contrast;
                    lin = rig.CaptureLinear(o.res, o.reflRes);
                    var small = Downsample(lin, o.res, 512);
                    us = Stats(small, 512, 512);
                    ev += Mathf.Log(Mathf.Max(ps.meanLin, 1e-4f) / Mathf.Max(us.meanLin, 1e-4f), 2f);
                    ev = Mathf.Clamp(ev, -12f, 6f);
                    if (o.cameraFx && !o.fixedContrast.HasValue) contrast = Mathf.Clamp(contrast + 300f * (psAll.stdSrgb - Stats(small, 512, 512, 1f).stdSrgb), -30f, 30f);
                }
                ca.postExposure.value = ev; if (o.cameraFx) ca.contrast.value = contrast;
                lin = rig.CaptureLinear(o.res, o.reflRes);
                LastEv = ev; LastContrast = contrast;

                var outLin = Downsample(lin, o.res, 512);
                var srgb = ToSrgb(outLin);
                string fx = "";
                if (o.cameraFx) fx = ApplyCameraFx(srgb, 512, photo, i);
                var us2 = StatsSrgb(srgb, 512, 512);

                var unityTex = new Texture2D(512, 512, TextureFormat.RGBAFloat, false, true);
                unityTex.SetPixels(srgb); unityTex.Apply();
                var u8 = new Texture2D(512, 512, TextureFormat.RGB24, false, true);
                u8.SetPixels32(unityTex.GetPixels32()); u8.Apply();
                var cmp = LiquidLookdevTools.SideBySide(photo, u8, 8);
                string path = OutDir + "/" + o.prefix + "_" + key + ".png";
                File.WriteAllBytes(path, cmp.EncodeToPNG());
                if (o.saveUnityOnly) File.WriteAllBytes(OutDir + "/" + o.prefix + "_" + key + "_unity.png", u8.EncodeToPNG());
                sb.AppendLine(path + "  ev=" + ev.ToString("F2") + (o.cameraFx ? " contrast=" + contrast.ToString("F0") + " allStd photo=" + (psAll.stdSrgb * 255).ToString("F0") + " unity=" + (StatsSrgb(srgb, 512, 512, 1f).stdSrgb * 255).ToString("F0") : "") +
                    "  floor mean/std photo=" + (ps.meanSrgb * 255).ToString("F0") + "/" + (ps.stdSrgb * 255).ToString("F0") +
                    " unity=" + (us2.meanSrgb * 255).ToString("F0") + "/" + (us2.stdSrgb * 255).ToString("F0") + fx);
                if (o.save2k && o.res != 512)
                {
                    var big = new Texture2D(o.res, o.res, TextureFormat.RGBAFloat, false, true);
                    big.SetPixels(ToSrgb(lin)); big.Apply();
                    var b8 = new Texture2D(o.res, o.res, TextureFormat.RGB24, false, true);
                    b8.SetPixels32(big.GetPixels32()); b8.Apply();
                    string p2 = OutDir + "/" + o.prefix + "_" + key + "_2k.png";
                    File.WriteAllBytes(p2, b8.EncodeToPNG());
                    sb.AppendLine(p2);
                    Object.DestroyImmediate(big); Object.DestroyImmediate(b8);
                }
                Object.DestroyImmediate(unityTex); Object.DestroyImmediate(u8); Object.DestroyImmediate(cmp); Object.DestroyImmediate(photo);
            }
        }
        finally
        {
            floorR.sharedMaterial = origMat;     // Room8 씬 바닥 재질 원래대로 (Room8 은 저장하지 않음)
            foreach (var (r, m) in wallSwaps) r.sharedMaterial = m;
            rig.floorMaterials = prevFloorMats;
            rig.planarReflection = prevRefl;
            rig.puddleMask = prevMask; rig.ApplyMask();
            ca.postExposure.value = 0f; ca.contrast.value = 0f; ca.contrast.overrideState = false;
            tone.active = bloom.active = vig.active = false;
            wb.active = false; keyLight.enabled = false;
            Shader.SetGlobalVector("_SpecLightTint", Vector4.zero);
            EditorUtility.SetDirty(profile);
        }
        return sb.ToString().TrimEnd();
    }

    // ───────────────────────── 이미지 도구 ─────────────────────────

    public struct Stat { public float meanLin, meanSrgb, stdSrgb; }

    internal static Color[] Linearize(Color[] srgb)
    {
        var o = new Color[srgb.Length];
        for (int i = 0; i < srgb.Length; i++)
            o[i] = new Color(Mathf.GammaToLinearSpace(srgb[i].r), Mathf.GammaToLinearSpace(srgb[i].g), Mathf.GammaToLinearSpace(srgb[i].b), 1f);
        return o;
    }

    internal static float Luma(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

    /// <summary>바닥 영역 = 아래 40% (행 0 = 아래)</summary>
    internal static Stat Stats(Color[] lin, int w, int h, float frac = 0.4f)
    {
        int rows = Mathf.RoundToInt(h * frac);
        double sl = 0, ss = 0, ss2 = 0; int n = 0;
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < w; x++)
            {
                float l = Mathf.Clamp01(Luma(lin[y * w + x]));
                float s = Mathf.LinearToGammaSpace(l);
                sl += l; ss += s; ss2 += s * s; n++;
            }
        float ms = (float)(ss / n);
        return new Stat { meanLin = (float)(sl / n), meanSrgb = ms, stdSrgb = Mathf.Sqrt(Mathf.Max(0f, (float)(ss2 / n) - ms * ms)) };
    }

    static Stat StatsSrgb(Color[] srgb, int w, int h, float frac = 0.4f) => Stats(Linearize(srgb), w, h, frac);

    internal static Color[] Downsample(Color[] src, int res, int dst)
    {
        if (res == dst) return (Color[])src.Clone();
        int f = res / dst;
        var o = new Color[dst * dst];
        float inv = 1f / (f * f);
        for (int y = 0; y < dst; y++)
            for (int x = 0; x < dst; x++)
            {
                float r = 0, g = 0, b = 0;
                for (int j = 0; j < f; j++)
                {
                    int row = (y * f + j) * res + x * f;
                    for (int i = 0; i < f; i++) { var c = src[row + i]; r += c.r; g += c.g; b += c.b; }
                }
                o[y * dst + x] = new Color(r * inv, g * inv, b * inv, 1f);
            }
        return o;
    }

    internal static Color[] ToSrgb(Color[] lin)
    {
        var o = new Color[lin.Length];
        for (int i = 0; i < lin.Length; i++)
        {
            var c = lin[i];
            o[i] = new Color(Mathf.LinearToGammaSpace(Mathf.Clamp01(c.r)), Mathf.LinearToGammaSpace(Mathf.Clamp01(c.g)), Mathf.LinearToGammaSpace(Mathf.Clamp01(c.b)), 1f);
        }
        return o;
    }

    /// <summary>q4 센서 효과(CPU, sRGB 512): 약한 블러(σ 0.6px) + 실사에서 추정한 만큼의 센서 노이즈. 반환: 추정치 문자열</summary>
    static string ApplyCameraFx(Color[] srgb, int n, Texture2D photo, int seed)
    {
        // 블러: 3×3 가우시안(σ≈0.6)
        float[] k = { 0.0625f, 0.125f, 0.0625f, 0.125f, 0.25f, 0.125f, 0.0625f, 0.125f, 0.0625f };
        var src = (Color[])srgb.Clone();
        for (int y = 1; y < n - 1; y++)
            for (int x = 1; x < n - 1; x++)
            {
                Color s = Color.clear; int t = 0;
                for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) s += src[(y + j) * n + x + i] * k[t++];
                srgb[y * n + x] = new Color(s.r, s.g, s.b, 1f);
            }

        // 노이즈: 바닥 영역 고주파 잔차(이미지 - 3×3 박스) 표준편차를 실사(512 로 축소 후)와 비교, 부족분만 가우시안 노이즈로
        var ph = new Texture2D(photo.width, photo.height, TextureFormat.RGB24, false);
        ph.SetPixels32(photo.GetPixels32()); ph.Apply();
        var phPix = ResizeBilinear(ph.GetPixels(), ph.width, ph.height, Mathf.RoundToInt(ph.width * 512f / ph.height), 512);
        Object.DestroyImmediate(ph);
        int pw = Mathf.RoundToInt(photo.width * 512f / photo.height);
        float sp = Residual(phPix, pw, 512), su = Residual(srgb, n, n);
        float add = Mathf.Min(Mathf.Sqrt(Mathf.Max(0f, sp * sp - su * su)), 8f / 255f);
        var rng = new System.Random(1234 + seed);
        for (int i = 0; i < srgb.Length; i++)
        {
            // 휘도 노이즈 + 약한 색 노이즈 (밝기에 따라 샷 노이즈 성분 증가)
            var c = srgb[i];
            float lum = Luma(c);
            float sig = add * (0.6f + 0.6f * Mathf.Sqrt(Mathf.Clamp01(lum)));
            float nl = Gauss(rng) * sig;
            c.r = Mathf.Clamp01(c.r + nl + Gauss(rng) * sig * 0.35f);
            c.g = Mathf.Clamp01(c.g + nl + Gauss(rng) * sig * 0.35f);
            c.b = Mathf.Clamp01(c.b + nl + Gauss(rng) * sig * 0.35f);
            srgb[i] = c;
        }
        return "  noise photo=" + (sp * 255).ToString("F1") + " unity=" + (su * 255).ToString("F1") + " add=" + (add * 255).ToString("F1");
    }

    static float Gauss(System.Random r)
    {
        double u1 = 1.0 - r.NextDouble(), u2 = r.NextDouble();
        return (float)(System.Math.Sqrt(-2.0 * System.Math.Log(u1)) * System.Math.Cos(2.0 * System.Math.PI * u2));
    }

    static float Residual(Color[] p, int w, int h)
    {
        int rows = Mathf.RoundToInt(h * 0.4f);
        double s2 = 0; int n = 0;
        for (int y = 1; y < rows; y++)
            for (int x = 1; x < w - 1; x++)
            {
                float c = Luma(p[y * w + x]), m = 0;
                for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) m += Luma(p[(y + j) * w + x + i]);
                float d = c - m / 9f; s2 += d * d; n++;
            }
        return Mathf.Sqrt((float)(s2 / n));
    }

    static Color[] ResizeBilinear(Color[] p, int w, int h, int nw, int nh)
    {
        var o = new Color[nw * nh];
        for (int y = 0; y < nh; y++)
        {
            float fy = (y + 0.5f) * h / nh - 0.5f; int y0 = Mathf.Clamp((int)fy, 0, h - 1), y1 = Mathf.Min(y0 + 1, h - 1); float ty = Mathf.Clamp01(fy - y0);
            for (int x = 0; x < nw; x++)
            {
                float fx = (x + 0.5f) * w / nw - 0.5f; int x0 = Mathf.Clamp((int)fx, 0, w - 1), x1 = Mathf.Min(x0 + 1, w - 1); float tx = Mathf.Clamp01(fx - x0);
                o[y * nw + x] = Color.Lerp(Color.Lerp(p[y0 * w + x0], p[y0 * w + x1], tx), Color.Lerp(p[y1 * w + x0], p[y1 * w + x1], tx), ty);
            }
        }
        return o;
    }
}
