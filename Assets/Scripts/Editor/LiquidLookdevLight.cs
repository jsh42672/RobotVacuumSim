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
/// l1 "조명 대응 검증" (룩뎁 전용, MainScene·Room8 원본 무관).
/// - 방: Room8_LD (Room8 복사, 천장 조명 Mixed + IndirectOnly → 베이크엔 중성 간접광만)
/// - 직접광: 실시간 천장 조명(그림자 Soft), 색온도·세기 실행 중 변경
/// - 간접광: 베이크(중성)를 조명 색·세기 배율로 곱함 (라이트맵·Light Probe SH·반사 프로브 세기) → 조명 바꾸면 간접광도 따라감
/// - 후처리 화이트밸런스 끔. ACES·블룸·비네팅 유지. 노출 낮을수록 센서 노이즈 증가
/// </summary>
public static class LiquidLookdevLight
{
    public const string RoomLD = "Assets/Scenes/Lookdev/Room8_LD.unity";
    const string OutDir = "outputs/liquid_lookdev";
    const string CellDir = OutDir + "/l1";

    public class Setup
    {
        public string name;
        public bool ceilOn = true; public float ceilK = 4000f, ceilScale = 1f;
        public bool headOn; public float headK = 5000f, headInt = 1.0f;
        public bool phoneLight;          // l2: 휴대폰 라이트형 내장 조명 (카메라 오른쪽 3cm, 카메라와 같은 방향, 좁은 빔, 그림자 없음)
        public float headAngle = 45f;
        public float headInnerFrac = 0.1f;   // l3: 0 = 원뿔 가장자리까지 부드럽게 감쇠(바닥에 원형 경계 없음)
        public bool lampOn; public float lampK = 2700f, lampInt = 2.0f;
        public bool windowOn; public float winK = 6500f, winInt = 6.0f;
        public Color? giOverride;   // null: 천장 조명 색 × ceilScale (천장 꺼지면 0)
    }

    // ── 색온도 → 선형 RGB (최대 1), 휘도 ──
    public static Color CctLinear(float k)
    {
        var c = Mathf.CorrelatedColorTemperatureToRGB(k);   // Unity 조명 색온도 필터와 같은 함수(선형 곱)
        float m = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
        return new Color(c.r / m, c.g / m, c.b / m, 1f);
    }
    static float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

    // ── 원본 저장 ──
    static readonly Dictionary<string, float> baseInt = new Dictionary<string, float>();
    static LightmapData[] origLm;
    static Color[][] origLmPix;
    static SphericalHarmonicsL2[] origSH;

    static IEnumerable<Light> RoomLights(Scene room) =>
        room.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Light>(true))
            .Where(l => l.name.StartsWith("CeilLight_") || l.name.StartsWith("BakedSpot_Fill"));

    static Light EnsureLight(Scene ld, string name, LightType type, Vector3 pos, Quaternion rot, float angle, float inner, float range)
    {
        var go = LiquidLookdevEnv.FindInScene(ld, name);
        if (go == null) { go = new GameObject(name); SceneManager.MoveGameObjectToScene(go, ld); }
        go.transform.SetPositionAndRotation(pos, rot);
        var l = go.GetComponent<Light>(); if (l == null) l = go.AddComponent<Light>();
        l.type = type; l.range = range; l.shadows = LightShadows.Soft; l.lightmapBakeType = LightmapBakeType.Realtime;
        if (type == LightType.Spot) { l.spotAngle = angle; l.innerSpotAngle = inner; }
        l.enabled = false;
        return l;
    }

    static void SetLight(Light l, bool on, float k, float intensity)
    {
        l.enabled = on;
        var c = CctLinear(k);
        l.color = c.gamma;                         // Light.color 는 감마 공간 값
        l.intensity = intensity / Mathf.Max(Lum(c), 1e-3f);   // 색온도가 달라도 같은 밝기(휘도)
    }

    static void CaptureGiOriginals()
    {
        if (origLm != null) return;
        origLm = LightmapSettings.lightmaps;
        origLmPix = new Color[origLm.Length][];
        for (int i = 0; i < origLm.Length; i++)
        {
            var src = origLm[i].lightmapColor;
            var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            Graphics.Blit(src, rt);
            var t = new Texture2D(src.width, src.height, TextureFormat.RGBAHalf, false, true);
            var act = RenderTexture.active; RenderTexture.active = rt;
            t.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0); t.Apply();
            RenderTexture.active = act; RenderTexture.ReleaseTemporary(rt);
            origLmPix[i] = t.GetPixels();
            Object.DestroyImmediate(t);
        }
        origSH = LightmapSettings.lightProbes != null ? LightmapSettings.lightProbes.bakedProbes : null;
    }

    static readonly List<Texture2D> scaledLm = new List<Texture2D>();

    /// <summary>베이크 간접광(중성)에 색·세기 g 를 곱함</summary>
    static void ApplyGi(Scene room, Color g)
    {
        CaptureGiOriginals();
        foreach (var t in scaledLm) Object.DestroyImmediate(t);
        scaledLm.Clear();
        var lms = new LightmapData[origLm.Length];
        for (int i = 0; i < origLm.Length; i++)
        {
            var src = origLm[i].lightmapColor;
            var px = (Color[])origLmPix[i].Clone();
            for (int p = 0; p < px.Length; p++) px[p] = new Color(px[p].r * g.r, px[p].g * g.g, px[p].b * g.b, px[p].a);
            var t = new Texture2D(src.width, src.height, TextureFormat.RGBAHalf, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            t.SetPixels(px); t.Apply(false, false);
            scaledLm.Add(t);
            lms[i] = new LightmapData { lightmapColor = t, lightmapDir = origLm[i].lightmapDir, shadowMask = origLm[i].shadowMask };
        }
        LightmapSettings.lightmaps = lms;
        if (origSH != null)
        {
            var sh = (SphericalHarmonicsL2[])origSH.Clone();
            for (int i = 0; i < sh.Length; i++)
                for (int c = 0; c < 9; c++) { sh[i][0, c] *= g.r; sh[i][1, c] *= g.g; sh[i][2, c] *= g.b; }
            LightmapSettings.lightProbes.bakedProbes = sh;
        }
    }

    // 반사 프로브: 베이크본은 중성이라 조명 색·세기를 안 따름. ReflectionProbe.RenderProbe() 는 편집 모드에서 즉시 렌더되지 않아
    // (이전 조명이 남음) → 프로브 위치에서 Camera.RenderToCubemap 으로 동기 렌더해 Custom 텍스처로 지정
    public static float DebugProbeIntensity = 1f;
    public static bool MirrorProbe;
    public static int StreakRadius;   // l4: >0 이면 큐브맵 옆면을 세로로 블러(px) → 바닥 반사가 세로 줄로 늘어짐
    static Camera MirrorCam;
    static RenderTexture probeRT;
    static Cubemap probeCube;
    static Camera probeCam;

    static void RenderProbes(Scene room)
    {
        int res = MirrorProbe ? 512 : 256;
        if (probeRT != null && probeRT.width != res) { probeRT.Release(); Object.DestroyImmediate(probeRT); probeRT = null; if (probeCube != null) { Object.DestroyImmediate(probeCube); probeCube = null; } }
        if (probeRT == null)
        {
            probeRT = new RenderTexture(res, res, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            { dimension = TextureDimension.Cube, useMipMap = true, autoGenerateMips = true, hideFlags = HideFlags.DontSave };
            probeRT.Create();
        }
        if (probeCam == null)
        {
            var go = new GameObject("LD_ProbeCam") { hideFlags = HideFlags.HideAndDontSave };
            probeCam = go.AddComponent<Camera>(); probeCam.enabled = false;
            var d = go.AddComponent<UniversalAdditionalCameraData>(); d.renderPostProcessing = false; d.renderShadows = true;
        }
        foreach (var p in room.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<ReflectionProbe>(true)))
        {
            // l3: 카메라의 바닥 대칭점(y → -y)에서 렌더 → 바닥 반사 방향(= 대칭점→바닥 점 방향)과 일치해 광택 바닥이 평면 거울처럼 비춤
            probeCam.transform.position = MirrorProbe && MirrorCam != null
                ? new Vector3(MirrorCam.transform.position.x, -MirrorCam.transform.position.y, MirrorCam.transform.position.z)
                : p.transform.position + p.center;
            probeCam.nearClipPlane = 0.05f; probeCam.farClipPlane = 30f;
            probeCam.clearFlags = CameraClearFlags.SolidColor; probeCam.backgroundColor = Color.black;
            probeCam.allowHDR = true;
            // 바닥은 자기 자신을 반사하지 않음 → 프로브 렌더 동안 바닥 숨김 (단일 프로브 시차로 조명 받은 바닥이 바닥 반사에 하얗게 뜨는 것 방지)
            var floors = room.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<Renderer>(true)).Where(r => r.name == "Plane").ToArray();
            foreach (var f in floors) f.forceRenderingOff = true;
            // l6 결정성: 캡처 중 물체가 이전 큐브맵을 환경 반사로 쓰면 렌더할 때마다 이전 결과가 섞여 수렴해 감(첫 렌더 차 0.62)
            // → 캡처 동안 환경 반사 0
            float prevRI = RenderSettings.reflectionIntensity;
            RenderSettings.reflectionIntensity = 0f;
            probeCam.RenderToCubemap(probeRT, 63);
            RenderSettings.reflectionIntensity = prevRI;
            foreach (var f in floors) f.forceRenderingOff = false;
            // 큐브 RenderTexture 는 Custom 프로브 텍스처로 안 먹음(기본 스카이박스 반사로 떨어짐) → Cubemap 으로 밉까지 GPU 복사
            if (probeCube == null) probeCube = new Cubemap(res, TextureFormat.RGBAHalf, true) { hideFlags = HideFlags.DontSave };
            if (StreakRadius > 0) StreakCube(res);
            else
                for (int face = 0; face < 6; face++)
                    for (int mip = 0; mip < probeCube.mipmapCount; mip++)
                        Graphics.CopyTexture(probeRT, face, mip, probeCube, face, mip);
            // 편집 모드 렌더에서 방 프로브가 반영되지 않고 기본 스카이박스 반사로 떨어짐(확인: 스카이박스 반사 0 → 바닥 116→23)
            // → 방 프로브는 끄고, 이 큐브맵을 장면 전역 반사(Custom)로 사용 (박스 투영은 없음)
            p.enabled = false;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = probeCube;
            RenderSettings.reflectionIntensity = DebugProbeIntensity;
        }
    }

    /// <summary>큐브맵 6면을 CPU 로 읽어 옆면(±X, ±Z)만 세로(행 방향) 블러 후 밉 생성. 광택 바닥 반사의 세로 줄 근사</summary>
    static void StreakCube(int res)
    {
        var tmp = RenderTexture.GetTemporary(res, res, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
        var t2 = new Texture2D(res, res, TextureFormat.RGBAHalf, false, true);
        for (int face = 0; face < 6; face++)
        {
            Graphics.CopyTexture(probeRT, face, 0, tmp, 0, 0);
            var act = RenderTexture.active; RenderTexture.active = tmp;
            t2.ReadPixels(new Rect(0, 0, res, res), 0, 0); t2.Apply(false);
            RenderTexture.active = act;
            var px = t2.GetPixels();
            if (face == 0 || face == 1 || face == 4 || face == 5)
            {
                int R = StreakRadius; var col = new Color[res];
                for (int x = 0; x < res; x++)
                {
                    for (int y = 0; y < res; y++) col[y] = px[y * res + x];
                    Color acc = Color.clear; int n = 0;
                    for (int y = -R; y <= R; y++) if (y >= 0 && y < res) { acc += col[y]; n++; }
                    for (int y = 0; y < res; y++)
                    {
                        px[y * res + x] = acc / Mathf.Max(n, 1);
                        int yo = y - R, yi = y + R + 1;
                        if (yo >= 0) { acc -= col[yo]; n--; }
                        if (yi < res) { acc += col[yi]; n++; }
                    }
                }
            }
            probeCube.SetPixels(px, (CubemapFace)face, 0);
        }
        probeCube.Apply(true, false);
        Object.DestroyImmediate(t2); RenderTexture.ReleaseTemporary(tmp);
    }

    static void RestoreGi(Scene room)
    {
        if (origLm != null) LightmapSettings.lightmaps = origLm;
        if (origSH != null && LightmapSettings.lightProbes != null) LightmapSettings.lightProbes.bakedProbes = origSH;
        foreach (var p in room.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<ReflectionProbe>(true))) { p.mode = ReflectionProbeMode.Baked; p.customBakedTexture = null; p.intensity = 1f; p.enabled = true; }
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox; RenderSettings.customReflectionTexture = null; RenderSettings.reflectionIntensity = 1f;
        foreach (var t in scaledLm) Object.DestroyImmediate(t);
        scaledLm.Clear();
        origLm = null; origLmPix = null; origSH = null;
    }

    static Light head, lamp, win;

    static void Apply(Setup s, Scene room, Scene ld, Camera cam)
    {
        foreach (var l in RoomLights(room))
        {
            if (!baseInt.ContainsKey(l.name)) baseInt[l.name] = l.intensity;
            SetLight(l, s.ceilOn, s.ceilK, baseInt[l.name] * s.ceilScale);
        }
        // 천장 발광 기구(원판)도 천장 조명과 같이 켜고/끄고, 색·세기 따라감 (꺼진 조명이 반사·프로브에 빛나면 안 됨)
        {
            var fc = CctLinear(s.ceilK);
            float fs = s.ceilOn ? s.ceilScale / Lum(fc) : 0f;
            var mpbF = new MaterialPropertyBlock();
            foreach (var r in room.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<Renderer>(true)).Where(r => r.name == "CeilingFixture"))
            {
                var baseE = r.sharedMaterial.GetColor("_EmissionColor");
                r.GetPropertyBlock(mpbF);
                mpbF.SetColor("_EmissionColor", new Color(baseE.r * fc.r * fs, baseE.g * fc.g * fs, baseE.b * fc.b * fs, 1f));
                r.SetPropertyBlock(mpbF);
            }
        }
        // 헤드라이트: 로봇 카메라 기준 (0,-0.015,-0.01), 아래로 8°, 100°/20°, range 4 (MainScene 헤드라이트 배치와 같은 상대 위치)
        if (s.phoneLight)
        {
            // 휴대폰 라이트: 수평으로 앞을 비춤(실사 marble_water_77 에서 빔 중심이 지평선 높이의 벽에 맺힘), 부드러운 감쇠(inner 10%)
            var yaw = Quaternion.Euler(0f, cam.transform.eulerAngles.y, 0f);
            head = EnsureLight(ld, "LD_HeadLight", LightType.Spot, cam.transform.position + cam.transform.right * 0.03f, yaw, s.headAngle, s.headAngle * s.headInnerFrac, 12f);
            head.shadows = LightShadows.None;
        }
        else
            head = EnsureLight(ld, "LD_HeadLight", LightType.Spot, cam.transform.position + new Vector3(0, -0.015f, -0.01f), Quaternion.Euler(8f, 0, 0), 100f, 20f, 4f);
        lamp = EnsureLight(ld, "LD_DeskLamp", LightType.Point, new Vector3(-1.7f, 0.75f, 1.6f), Quaternion.identity, 0, 0, 6f);
        win = EnsureLight(ld, "LD_WindowLight", LightType.Spot, new Vector3(3.9f, 1.6f, 1.4f), Quaternion.LookRotation(new Vector3(-1f, -0.35f, 0.05f)), 120f, 60f, 10f);
        SetLight(head, s.headOn, s.headK, s.headInt);
        SetLight(lamp, s.lampOn, s.lampK, s.lampInt);
        SetLight(win, s.windowOn, s.winK, s.winInt);
        var key = LiquidLookdevEnv.FindInScene(ld, "RealtimeKey");
        if (key != null) key.GetComponent<Light>().enabled = false;

        var cc = CctLinear(s.ceilK);
        Color g = s.giOverride ?? (s.ceilOn ? new Color(cc.r, cc.g, cc.b) * (s.ceilScale / Lum(cc)) : Color.black);
        ApplyGi(room, g);
        RenderProbes(room);
    }

    static void RestoreLights(Scene room)
    {
        foreach (var l in RoomLights(room))
        {
            l.enabled = true; l.color = new Color(0.97f, 0.97f, 0.96f);
            if (baseInt.TryGetValue(l.name, out var b)) l.intensity = b;
        }
        foreach (var l in new[] { head, lamp, win }) if (l != null) l.enabled = false;
        foreach (var r in room.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<Renderer>(true)).Where(r => r.name == "CeilingFixture")) r.SetPropertyBlock(null);
        RestoreGi(room);
    }

    // ── 노이즈: 장면이 어두울수록(빛 EV 낮을수록) 증가. 기준 = 실사 marble_water_77 (512 기준 어두운 평탄부 대역 노이즈 ≈1/255) ──
    const float NoiseAtRef = 2.5f / 255f;   // 블러 전 σ. 3×3 블러 후 대역 노이즈 약 1/255
    public static float NoiseSigma(float lightEv, float refEv) => Mathf.Min(NoiseAtRef * Mathf.Pow(2f, (refEv - lightEv) * 0.5f), 8f / 255f);

    static void Fx(Color[] srgb, int n, float sigma, int seed)
    {
        var rng = new System.Random(seed);
        // 센서 노이즈(휘도 + 약한 색), 밝을수록 샷 노이즈 성분 ↑ → 그 뒤 렌즈 블러(3×3 가우시안) → 얼룩진 노이즈(실사 JPEG 과 비슷)
        for (int i = 0; i < srgb.Length; i++)
        {
            var c = srgb[i];
            float sig = sigma * (0.7f + 0.5f * Mathf.Sqrt(Mathf.Clamp01(LiquidLookdevEnv.Luma(c))));
            float nl = Gauss(rng) * sig;
            srgb[i] = new Color(Mathf.Clamp01(c.r + nl + Gauss(rng) * sig * 0.4f), Mathf.Clamp01(c.g + nl + Gauss(rng) * sig * 0.4f), Mathf.Clamp01(c.b + nl + Gauss(rng) * sig * 0.4f), 1f);
        }
        float[] k = { 0.0625f, 0.125f, 0.0625f, 0.125f, 0.25f, 0.125f, 0.0625f, 0.125f, 0.0625f };
        var src = (Color[])srgb.Clone();
        for (int y = 1; y < n - 1; y++)
            for (int x = 1; x < n - 1; x++)
            {
                Color s = Color.clear; int t = 0;
                for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) s += src[(y + j) * n + x + i] * k[t++];
                srgb[y * n + x] = new Color(s.r, s.g, s.b, 1f);
            }
    }

    static float Gauss(System.Random r)
    {
        double u1 = 1.0 - r.NextDouble(), u2 = r.NextDouble();
        return (float)(System.Math.Sqrt(-2.0 * System.Math.Log(u1)) * System.Math.Cos(2.0 * System.Math.PI * u2));
    }

    static void SavePng(Color[] srgb, int n, string path)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBAFloat, false, true); t.SetPixels(srgb); t.Apply();
        var b = new Texture2D(n, n, TextureFormat.RGB24, false, true); b.SetPixels32(t.GetPixels32()); b.Apply();
        File.WriteAllBytes(path, b.EncodeToPNG());
        Object.DestroyImmediate(t); Object.DestroyImmediate(b);
    }

    // ── 세션 ──
    class Session
    {
        public Scene room, ld; public LiquidLookdevRig rig; public ColorAdjustments ca; public VolumeComponent[] fxOn; public WhiteBalance wb;
        public FloorPlanarReflection prevRefl; public Material prevFloor; public List<(Renderer, Material)> wallSwaps = new List<(Renderer, Material)>();
        public Texture2D prevMask;
    }

    static Session Begin()
    {
        var s = new Session();
        LiquidLookdevEnv.RoomOverride = RoomLD;
        s.room = LiquidLookdevEnv.EnsureRoom();
        s.ld = SceneManager.GetSceneByPath(LiquidLookdevEnv.LookdevScene);
        s.rig = Object.FindAnyObjectByType<LiquidLookdevRig>();
        s.rig.allRealtimeLightsForSpec = true;
        MirrorCam = s.rig.captureCamera;
        lastSetupKey = null;   // l6: 세션 시작 후 첫 렌더는 항상 예열
        Shader.SetGlobalVector("_SpecLightTint", Vector4.zero);
        // 반사 2048
        s.prevRefl = s.rig.planarReflection;
        var fpr = Object.FindObjectsByType<FloorPlanarReflection>().FirstOrDefault(f => f.resolution == 2048);
        if (fpr == null) { var go = new GameObject("PlanarRefl_2048"); SceneManager.MoveGameObjectToScene(go, s.ld); fpr = go.AddComponent<FloorPlanarReflection>(); fpr.resolution = 2048; }
        s.rig.planarReflection = fpr;
        // 재질: wood PBR 바닥, PBR 벽·천장
        s.prevFloor = s.rig.floorRenderer.sharedMaterial;
        s.rig.floorRenderer.sharedMaterial = LiquidLookdevEnv.PbrMaterial("wood", Vector2.one * (8f / 1.7f), 1f);
        var wallMat = LiquidLookdevEnv.PbrMaterial("wall", new Vector2(8.6f / 3f, 1f), 1f);
        var ceilMat = LiquidLookdevEnv.PbrMaterial("wall", new Vector2(8.6f / 3f, 8.6f / 3f), 1f);
        foreach (var r in s.room.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true)))
            if (r.name.StartsWith("Cube")) { s.wallSwaps.Add((r, r.sharedMaterial)); r.sharedMaterial = r.name == "Cube (7)" ? ceilMat : wallMat; }
        s.prevMask = s.rig.puddleMask;
        s.rig.puddleMask = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/LiquidMasksWater/water_mask_000.png");
        // 후처리: ACES·블룸·비네팅 켬, 화이트밸런스 끔
        var profile = LiquidLookdevEnv.EnsureVolume(s.ld);
        profile.TryGet(out s.ca);
        profile.TryGet(out Tonemapping tone); profile.TryGet(out Bloom bloom); profile.TryGet(out Vignette vig); profile.TryGet(out s.wb);
        s.fxOn = new VolumeComponent[] { tone, bloom, vig };
        foreach (var c in s.fxOn) if (c != null) c.active = true;
        if (s.wb != null) s.wb.active = false;
        s.ca.contrast.overrideState = true;
        return s;
    }

    static void End(Session s)
    {
        RestoreLights(s.room);
        s.rig.floorRenderer.sharedMaterial = s.prevFloor;
        foreach (var (r, m) in s.wallSwaps) r.sharedMaterial = m;
        s.rig.planarReflection = s.prevRefl;
        s.rig.puddleMask = s.prevMask; s.rig.ApplyMask();
        s.rig.allRealtimeLightsForSpec = false;
        foreach (var c in s.fxOn) if (c != null) c.active = false;
        s.ca.postExposure.value = 0f; s.ca.contrast.value = 0f; s.ca.contrast.overrideState = false;
        LiquidLookdevEnv.RoomOverride = null;
    }

    static string lastSetupKey;
    static Color[] RenderCell(Session s, Setup setup, float ev, float contrast)
    {
        Apply(setup, s.room, s.ld, s.rig.captureCamera);
        s.ca.postExposure.value = ev; s.ca.contrast.value = contrast;
        // l6 결정성: 조명 설정이 바뀐 뒤 첫 렌더는 이전 상태가 섞여 화면 전체가 달라짐(측정 0.62) → 한 번 버리고 다시 렌더
        string key = JsonUtility.ToJson(setup) + "|" + (setup.giOverride.HasValue ? setup.giOverride.Value.ToString() : "-") + "|" + s.rig.puddleMask?.name + "|" + s.rig.floorRenderer.sharedMaterial?.name + "|" + s.rig.puddleRenderer.transform.parent.position + s.rig.puddleRenderer.transform.parent.localScale;
        if (key != lastSetupKey) { s.rig.CaptureLinear(2048, 2048); Apply(setup, s.room, s.ld, s.rig.captureCamera); s.rig.CaptureLinear(2048, 2048); lastSetupKey = key; }
        var lin = s.rig.CaptureLinear(2048, 2048);
        return LiquidLookdevEnv.ToSrgb(LiquidLookdevEnv.Downsample(lin, 2048, 512));
    }

    /// <summary>자동 노출: 바닥 영역(아래 40%) 평균 휘도를 목표에 맞춤 (선형 노출이라 2~3회면 수렴)</summary>
    static float AutoEv(Session s, Setup setup, float targetMeanLin, float contrast, float start)
    {
        float ev = start;
        for (int it = 0; it < 4; it++)
        {
            var srgb = RenderCell(s, setup, ev, contrast);
            var st = LiquidLookdevEnv.Stats(LiquidLookdevEnv.Linearize(srgb), 512, 512);
            ev = Mathf.Clamp(ev + Mathf.Log(Mathf.Max(targetMeanLin, 1e-5f) / Mathf.Max(st.meanLin, 1e-5f), 2f), -14f, 10f);
        }
        return ev;
    }

    static Texture2D LoadPhoto(string name)
    {
        foreach (var dir in new[] { "Assets/Resources/TestImages/", "ExternalDatasets/train/images/", "Assets/train/images/" })
            if (File.Exists(dir + name + ".jpg")) { var t = new Texture2D(2, 2, TextureFormat.RGB24, false); t.LoadImage(File.ReadAllBytes(dir + name + ".jpg")); return t; }
        return null;
    }

    static void SaveGt(Session s, string path)
    {
        var cam = s.rig.captureCamera; var pr = s.rig.puddleRenderer;
        var camData = cam.GetComponent<UniversalAdditionalCameraData>();
        int prevMaskBits = cam.cullingMask, prevLayer = pr.gameObject.layer; bool prevPost = camData.renderPostProcessing;
        var prevAA = camData.antialiasing; var prevMat = pr.sharedMaterial;
        pr.gameObject.layer = 31; cam.cullingMask = 1 << 31; camData.renderPostProcessing = false; camData.antialiasing = AntialiasingMode.None;
        var gtMat = new Material(Shader.Find("Hidden/LiquidGroundTruthMask"));
        Shader.SetGlobalTexture("_GTMaskTex", s.rig.puddleMask); Shader.SetGlobalFloat("_GTUseMask", 1f);
        pr.sharedMaterial = gtMat;
        var rt = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { antiAliasing = 1 };
        rt.Create();
        var prevT = cam.targetTexture; var prevClear = cam.clearFlags; var prevBg = cam.backgroundColor;
        cam.targetTexture = rt; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
        cam.Render();
        cam.targetTexture = prevT; cam.clearFlags = prevClear; cam.backgroundColor = prevBg;
        var t = new Texture2D(512, 512, TextureFormat.RGB24, false, true);
        var act = RenderTexture.active; RenderTexture.active = rt; t.ReadPixels(new Rect(0, 0, 512, 512), 0, 0); t.Apply(); RenderTexture.active = act;
        File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(gtMat);
        pr.sharedMaterial = prevMat; Shader.SetGlobalFloat("_GTUseMask", 0f);
        pr.gameObject.layer = prevLayer; cam.cullingMask = prevMaskBits; camData.renderPostProcessing = prevPost; camData.antialiasing = prevAA;
    }

    public static string Debug(float k, float scale, float evOff)
    {
        var s = Begin(); var sb = new System.Text.StringBuilder();
        try
        {
            var setup = new Setup { ceilK = k, ceilScale = scale };
            Apply(setup, s.room, s.ld, s.rig.captureCamera);
            foreach (var l in Object.FindObjectsByType<Light>()) sb.AppendLine(l.name + " en=" + l.isActiveAndEnabled + " int=" + l.intensity.ToString("F3") + " col=" + l.color + " mode=" + l.lightmapBakeType);
            sb.AppendLine("lm0=" + LightmapSettings.lightmaps[0].lightmapColor.name + " fmt=" + LightmapSettings.lightmaps[0].lightmapColor.format);
            var img = RenderCell(s, setup, 0.43f + evOff, 0f);
            var st = LiquidLookdevEnv.Stats(LiquidLookdevEnv.Linearize(img), 512, 512);
            sb.AppendLine("floor meanSrgb=" + (st.meanSrgb * 255).ToString("F0"));
            SavePng(img, 512, CellDir + "/debug.png");
        }
        finally { End(s); }
        return sb.ToString();
    }

    /// <summary>l1 전체: 기준 노출 → headlight_only(노이즈 기준) → 5×6 격자 → mixed, dim_warm. 셀 PNG 는 outputs/liquid_lookdev/l1/</summary>
    // ───────────────────────── l2: 카메라 모델 ─────────────────────────
    // 자동 노출: 화면 전체 평균 휘도(선형)를 목표(기준 장면 값) 쪽으로, 올리는 건 최대 +3 EV
    // 부분 자동 WB: 장면 평균색을 중성 쪽으로 strength(0.5~0.9) 만큼 (그레이 월드, ColorAdjustments.colorFilter, 휘도 유지)
    // 게인 노이즈: 자동 노출로 올린 EV 만큼 증가 (σ 블러 전 0.9/255 × 2^(gain/2), +3 EV 에서 2.5/255 ≈ 실사 marble_water_77 수준)
    const float MaxGainEv = 3f;
    static float meterTarget = -1f;

    public struct CamInfo { public float aeEv, awb, sigma; public Color gains; }

    static float Meter(Color[] srgb)
    {
        double sum = 0; var lin = LiquidLookdevEnv.Linearize(srgb);
        foreach (var c in lin) sum += LiquidLookdevEnv.Luma(c);
        return (float)(sum / lin.Length);
    }

    static Color MeanColor(Color[] srgb)
    {
        double r = 0, g = 0, b = 0; var lin = LiquidLookdevEnv.Linearize(srgb);
        foreach (var c in lin) { r += c.r; g += c.g; b += c.b; }
        return new Color((float)(r / lin.Length), (float)(g / lin.Length), (float)(b / lin.Length));
    }

    static Color[] RenderCamera(Session s, Setup setup, float ev0, float awbStrength, int seed, out CamInfo info)
    {
        s.ca.colorFilter.overrideState = true;
        s.ca.colorFilter.value = Color.white;
        // 자동 노출 (톤매핑 비선형이라 2회 반복)
        float c = 0f; Color[] img = null;
        for (int it = 0; it < 2; it++)
        {
            img = RenderCell(s, setup, ev0 + c, 0f);
            float m = Meter(img);
            c = Mathf.Min(c + Mathf.Log(Mathf.Max(meterTarget, 1e-6f) / Mathf.Max(m, 1e-6f), 2f), MaxGainEv);
            c = Mathf.Max(c, -8f);
        }
        // 부분 자동 WB: 장면 평균색을 "같은 장면을 중성광(5500K)으로 비춘 평균색" 쪽으로 strength 만큼
        // (단순 그레이 월드는 주황 나무 바닥 같은 재질 색까지 지워 파랗게 과보정 → 조명 색만 보정)
        // 색 측정은 톤매핑(ACES 채도 압축) 끄고 선형으로 → 게인도 톤매핑 전에 곱해지므로 정확
        foreach (var fx in s.fxOn) if (fx != null) fx.active = false;
        var mean = MeanColor(RenderCell(s, setup, ev0 + c, 0f));
        var neutral = new Setup { ceilOn = setup.ceilOn, ceilK = 5500f, ceilScale = setup.ceilScale, headOn = setup.headOn, headK = 5500f, headInt = setup.headInt,
            phoneLight = setup.phoneLight, headAngle = setup.headAngle, lampOn = setup.lampOn, lampK = 5500f, lampInt = setup.lampInt,
            windowOn = setup.windowOn, winK = 5500f, winInt = setup.winInt };
        var refMean = MeanColor(RenderCell(s, neutral, ev0 + c, 0f));
        foreach (var fx in s.fxOn) if (fx != null) fx.active = true;
        float L = Mathf.Max(LiquidLookdevEnv.Luma(mean), 1e-6f), Lr = Mathf.Max(LiquidLookdevEnv.Luma(refMean), 1e-6f);
        Color want = new Color(refMean.r / Lr * L, refMean.g / Lr * L, refMean.b / Lr * L);
        var gains = new Color(Mathf.Pow(want.r / Mathf.Max(mean.r, 1e-6f), awbStrength), Mathf.Pow(want.g / Mathf.Max(mean.g, 1e-6f), awbStrength), Mathf.Pow(want.b / Mathf.Max(mean.b, 1e-6f), awbStrength));
        float gl = LiquidLookdevEnv.Luma(new Color(gains.r * mean.r, gains.g * mean.g, gains.b * mean.b)) / L;
        gains = new Color(gains.r / gl, gains.g / gl, gains.b / gl);
        float mx = Mathf.Max(gains.r, Mathf.Max(gains.g, gains.b));
        if (mx > 4f) gains = new Color(gains.r * 4f / mx, gains.g * 4f / mx, gains.b * 4f / mx);
        s.ca.colorFilter.value = gains.gamma;   // URP 는 colorFilter.value.linear 를 곱함 → 선형 게인을 감마로 넘김
        img = RenderCell(s, setup, ev0 + c, 0f);
        s.ca.colorFilter.value = Color.white;
        float sigma = 0.9f / 255f * Mathf.Pow(2f, Mathf.Max(c, 0f) * 0.5f);
        Fx(img, 512, sigma, seed);
        info = new CamInfo { aeEv = c, awb = awbStrength, sigma = sigma, gains = gains };
        return img;
    }

    static void SetFloor(Session s, string key, int mask)
    {
        var f = LiquidLookdevEnv.PbrFloors.First(p => p.key == key);
        s.rig.floorRenderer.sharedMaterial = LiquidLookdevEnv.PbrMaterial(key, Vector2.one * (8f / f.tileM), 1f);
        s.rig.puddleMask = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/LiquidMasksWater/water_mask_" + mask.ToString("000") + ".png");
    }

    static Color[] CenterSquare(Texture2D photo, int n)
    {
        int h = photo.height, x0 = (photo.width - h) / 2;
        var src = photo.GetPixels(x0, 0, h, h);
        var o = new Color[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) o[y * n + x] = src[(y * h / n) * h + (x * h / n)];
        return o;
    }

    /// <summary>아래 절반의 행·열 휘도 분포(평균으로 정규화, log)</summary>
    static float[] Profile(Color[] srgb, int n)
    {
        var lin = LiquidLookdevEnv.Linearize(srgb);
        var rows = new float[n / 2]; var cols = new float[n];
        for (int y = 0; y < n / 2; y++) for (int x = 0; x < n; x++) { float l = LiquidLookdevEnv.Luma(lin[y * n + x]); rows[y] += l; cols[x] += l; }
        var v = rows.Select(r => r / n).Concat(cols.Select(c => c / (n / 2))).ToArray();
        float m = v.Average();
        return v.Select(a => Mathf.Log(Mathf.Max(a / Mathf.Max(m, 1e-6f), 1e-3f))).ToArray();
    }

    static void SaveCompare(Texture2D photo, string unityPath, string outPath)
    {
        var u = new Texture2D(2, 2); u.LoadImage(File.ReadAllBytes(unityPath));
        var cmp = LiquidLookdevTools.SideBySide(photo, u, 8);
        File.WriteAllBytes(outPath, cmp.EncodeToPNG());
        Object.DestroyImmediate(u); Object.DestroyImmediate(cmp);
    }

    public static string TestL2(bool ceil, float angle, float inten, float ev)
    {
        var s = Begin();
        try
        {
            SetFloor(s, ceil ? "wood" : "marble", ceil ? 0 : 1);
            var img = RenderCell(s, new Setup { ceilOn = ceil, ceilK = 4000f, headOn = true, phoneLight = true, headAngle = angle, headInt = inten, headK = 5500f }, ev, 0f);
            SavePng(img, 512, OutDir + "/l2/test.png");
            var st = LiquidLookdevEnv.Stats(LiquidLookdevEnv.Linearize(img), 512, 512);
            return "floor meanSrgb=" + (st.meanSrgb * 255).ToString("F0") + " meter=" + Meter(img).ToString("F4");
        }
        finally { End(s); }
    }

    public static string RunL2()
    {
        string L2 = OutDir + "/l2";
        Directory.CreateDirectory(L2);
        var sb = new System.Text.StringBuilder();
        var s = Begin();
        try
        {
            var wood = LoadPhoto("wood_water_51");
            var woodSt = LiquidLookdevEnv.Stats(LiquidLookdevEnv.Linearize(wood.GetPixels()), wood.width, wood.height);
            // 카메라 기준 노출 ev0: 4000K 천장 ×1 에서 wood 실사 바닥 평균 (l1 과 같음). 자동 노출 목표 = 그 장면의 화면 평균
            SetFloor(s, "wood", 0);
            var baseSetup = new Setup { ceilK = 4000f };
            float ev0 = AutoEv(s, baseSetup, woodSt.meanLin, 0f, 0.43f);
            meterTarget = Meter(RenderCell(s, baseSetup, ev0, 0f));
            sb.AppendLine("ev0=" + ev0.ToString("F2") + " meterTarget=" + meterTarget.ToString("F4"));

            // 1) 내장 조명 맞춤: marble 바닥, 천장·간접광 0, 휴대폰 라이트. 빔 각도별로 세기를 바닥 평균에 맞춘 뒤 행·열 분포 비교 (실사는 가운데 정사각형)
            SetFloor(s, "marble", 1);
            var m77 = LoadPhoto("marble_water_77");
            var m77px = CenterSquare(m77, 512);
            var m77St = LiquidLookdevEnv.Stats(LiquidLookdevEnv.Linearize(m77px), 512, 512);
            var prof77 = Profile(m77px, 512);
            float bestErr = float.MaxValue, bestAngle = 45f, bestInt = 1f;
            foreach (var ang in new[] { 40f, 60f, 80f, 100f })
            {
                float inten = 1f; Color[] img = null; CamInfo ci = default;
                for (int it = 0; it < 3; it++)
                {
                    img = RenderCamera(s, new Setup { ceilOn = false, headOn = true, phoneLight = true, headAngle = ang, headInt = inten, headK = 5500f }, ev0, 0.7f, 1, out ci);
                    var st = LiquidLookdevEnv.Stats(LiquidLookdevEnv.Linearize(img), 512, 512);
                    inten *= Mathf.Clamp(m77St.meanLin / Mathf.Max(st.meanLin, 1e-6f), 0.05f, 20f);
                }
                var pr = Profile(img, 512);
                float err = 0; for (int i = 0; i < pr.Length; i++) err += (pr[i] - prof77[i]) * (pr[i] - prof77[i]);
                err = Mathf.Sqrt(err / pr.Length);
                sb.AppendLine("  angle=" + ang + " intensity=" + inten.ToString("F3") + " ae=" + ci.aeEv.ToString("F2") + " profileRMS(log)=" + err.ToString("F3"));
                if (err < bestErr) { bestErr = err; bestAngle = ang; bestInt = inten; }
            }
            sb.AppendLine("headlight: angle=" + bestAngle + " intensity=" + bestInt.ToString("F3"));

            // 2) headlight_only (marble, 실사 marble_water_77 옆)
            {
                var img = RenderCamera(s, new Setup { ceilOn = false, headOn = true, phoneLight = true, headAngle = bestAngle, headInt = bestInt, headK = 5500f }, ev0, 0.7f, 77, out var ci);
                SavePng(img, 512, L2 + "/special_headlight_only.png");
                SaveCompare(m77, L2 + "/special_headlight_only.png", OutDir + "/special_l2_headlight_only.png");
                sb.AppendLine(OutDir + "/special_l2_headlight_only.png  ae=" + ci.aeEv.ToString("F2") + " sigma=" + (ci.sigma * 255).ToString("F1"));
            }
            // 3) headlight_plus_ceiling (wood, 4000K 천장 + 내장 조명, 실사 wood_water_51 옆)
            SetFloor(s, "wood", 0);
            {
                var img = RenderCamera(s, new Setup { ceilK = 4000f, headOn = true, phoneLight = true, headAngle = bestAngle, headInt = bestInt, headK = 5500f }, ev0, 0.7f, 51, out var ci);
                SavePng(img, 512, L2 + "/special_headlight_plus_ceiling.png");
                SaveCompare(wood, L2 + "/special_headlight_plus_ceiling.png", OutDir + "/special_l2_headlight_plus_ceiling.png");
                sb.AppendLine(OutDir + "/special_l2_headlight_plus_ceiling.png  ae=" + ci.aeEv.ToString("F2") + " gains=" + ci.gains);
            }
            // 4) 격자: 색온도 × 장면 밝기(천장 ×2^o), 내장 조명 켬, 카메라 모델(AWB 강도 0.5~0.9 랜덤, 자동 노출 ≤ +3 EV, 게인 노이즈)
            var rng = new System.Random(2024);
            float[] temps = { 1900f, 2700f, 4000f, 6500f, 10000f };
            float[] offs = { 1f, 0f, -1f, -2f, -3f, -4f };
            foreach (var k in temps)
                foreach (var o in offs)
                {
                    float awb = 0.5f + 0.4f * (float)rng.NextDouble();
                    var img = RenderCamera(s, new Setup { ceilK = k, ceilScale = Mathf.Pow(2f, o), headOn = true, phoneLight = true, headAngle = bestAngle, headInt = bestInt, headK = 5500f }, ev0, awb, (int)k + (int)(o * 10), out var ci);
                    SavePng(img, 512, L2 + "/cell_" + k.ToString("0") + "K_ev" + o.ToString("+0;-0;0") + ".png");
                    sb.AppendLine("  " + k + "K " + o.ToString("+0;-0;0") + " ae=" + ci.aeEv.ToString("F2") + " awb=" + awb.ToString("F2") + " sigma=" + (ci.sigma * 255).ToString("F1"));
                }
        }
        finally
        {
            s.ca.colorFilter.value = Color.white; s.ca.colorFilter.overrideState = false;
            End(s);
        }
        return sb.ToString();
    }

    // ───────────────────────── l3: 어두운 환경 + 내장 조명 ─────────────────────────

    static GameObject EnsureGlossPanel(Scene ld, float smooth = 0.95f, bool grooves = false, float grooveTiling = 40f)
    {
        var go = LiquidLookdevEnv.FindInScene(ld, "LD_GlossPanel");
        if (go == null)
        {
            go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "LD_GlossPanel";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            SceneManager.MoveGameObjectToScene(go, ld);
        }
        // 정면 1.6m 오른쪽, 래커 칠한 검은 패널(폭 0.8 × 높이 0.6, 바닥에 세움). 동축 조명의 반사점은 "카메라에서 패널 면에 내린 수선의 발"
        // (카메라 높이 0.09m)에 생기므로 패널이 카메라를 정면으로 향하게 돌림 → 반사점이 패널 안, 소품에 가리지 않음
        var pos = new Vector3(0.45f, 0.3f, 1.6f);
        var camPos = Object.FindAnyObjectByType<LiquidLookdevRig>().captureCamera.transform.position;
        var toCam = camPos - pos; toCam.y = 0f;
        go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(-toCam.normalized, Vector3.up));
        go.transform.localScale = new Vector3(0.8f, 0.6f, 0.03f);
        string mPath = LiquidLookdevEnv.LdDir + "/Materials/LD_BlackLacquer.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(mPath);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, mPath); }
        mat.SetColor("_BaseColor", new Color(0.015f, 0.015f, 0.017f)); mat.SetFloat("_Smoothness", smooth); mat.SetFloat("_Metallic", 0f);
        if (grooves)
        {
            // l4: 가로 결(래커 표면 미세 굴곡) 노멀맵 → 동축 조명 반사점이 세로로 길쭉
            string np = LiquidLookdevEnv.LdDir + "/Textures/panel/panel_grooves_nor.png";
            var ti = AssetImporter.GetAtPath(np) as TextureImporter;
            if (ti != null && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(np)); mat.SetFloat("_BumpScale", 1f); mat.EnableKeyword("_NORMALMAP");
            mat.SetTextureScale("_BaseMap", new Vector2(1f, grooveTiling)); mat.SetFloat("_BumpScale", 1.0f);   // 결이 줄무늬로 보이지 않게 촘촘·약하게
        }
        else { mat.SetTexture("_BumpMap", null); mat.DisableKeyword("_NORMALMAP"); }
        var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.lightProbeUsage = LightProbeUsage.BlendProbes;
        go.SetActive(true);
        return go;
    }

    static Color[] RenderAe(Session s, Setup setup, float ev0, int seed, out float ae, bool noise = true)
    {
        // 실제 카메라처럼: 자동 노출(올리는 건 +3 EV 까지) + 게인 노이즈. 화이트밸런스 보정 없음(색온도 고정 5000K)
        float c = 0f; Color[] img = null;
        for (int it = 0; it < 2; it++)
        {
            img = RenderCell(s, setup, ev0 + c, 0f);
            c = Mathf.Clamp(c + Mathf.Log(Mathf.Max(meterTarget, 1e-6f) / Mathf.Max(Meter(img), 1e-6f), 2f), -8f, MaxGainEv);
        }
        img = RenderCell(s, setup, ev0 + c, 0f);
        if (noise) Fx(img, 512, 0.9f / 255f * Mathf.Pow(2f, Mathf.Max(c, 0f) * 0.5f), seed);
        ae = c;
        return img;
    }

    public static string RunL3()
    {
        string L3 = OutDir + "/l3";
        Directory.CreateDirectory(L3);
        var sb = new System.Text.StringBuilder();
        // 0) l2 격자의 헤드라이트: 모든 칸 켬, headInt 0.008 → Light.intensity = 0.008 / 휘도(5500K 색)
        sb.AppendLine("l2 headlight: on in all 30 cells, headInt=0.008, Light.intensity=" + (0.008f / Lum(CctLinear(5500f))).ToString("F4") + " (5500K, angle 100, inner 10%)");
        MirrorProbe = true;
        var s = Begin();
        var panel = EnsureGlossPanel(s.ld);
        try
        {
            var wood = LoadPhoto("wood_water_51");
            var woodSt = LiquidLookdevEnv.Stats(LiquidLookdevEnv.Linearize(wood.GetPixels()), wood.width, wood.height);
            SetFloor(s, "wood", 0);
            var baseSetup = new Setup { ceilK = 4000f };
            float ev0 = AutoEv(s, baseSetup, woodSt.meanLin, 0f, 0.33f);
            meterTarget = Meter(RenderCell(s, baseSetup, ev0, 0f));
            sb.AppendLine("fixed ev0=" + ev0.ToString("F2") + " (4000K 기준 장면, wood 실사 바닥 평균)");

            SetFloor(s, "marble", 1);
            var m77 = LoadPhoto("marble_water_77");
            var m77px = CenterSquare(m77, 512);
            var m77St = LiquidLookdevEnv.Stats(LiquidLookdevEnv.Linearize(m77px), 512, 512);
            var prof77 = Profile(m77px, 512);

            // 1) 휴대폰 라이트 '매우 강' H: 주변 0, 고정 노출 ev0 에서 바닥 평균 = 실사 (빔 100°로 먼저 맞춤)
            float H = 0.064f;
            Setup Head(float inten, float ang, float amb) => new Setup { ceilOn = amb > 0f, ceilK = 5000f, ceilScale = amb, headOn = inten > 0f, phoneLight = true, headAngle = ang, headInnerFrac = 0f, headInt = Mathf.Max(inten, 1e-6f), headK = 5000f };
            for (int it = 0; it < 4; it++)
            {
                var st = LiquidLookdevEnv.Stats(LiquidLookdevEnv.Linearize(RenderCell(s, Head(H, 100f, 0f), ev0, 0f)), 512, 512);
                H *= Mathf.Clamp(m77St.meanLin / Mathf.Max(st.meanLin, 1e-7f), 0.05f, 20f);
            }
            sb.AppendLine("phone-level H(매우 강)=" + H.ToString("F4") + " → 강 H/4, 중 H/16, 약 H/64");

            // 2) 빔 각도 100/130/160 (주변 0, 헤드라이트 강, inner 0 = 원형 경계 없음, 자동 노출)
            float bestAng = 100f, bestErr = float.MaxValue;
            foreach (var ang in new[] { 100f, 130f, 160f })
            {
                var img = RenderAe(s, Head(H / 4f, ang, 0f), ev0, (int)ang, out float ae);
                SavePng(img, 512, L3 + "/beam_" + ang.ToString("0") + ".png");
                var pr = Profile(img, 512); float err = 0; for (int i = 0; i < pr.Length; i++) err += (pr[i] - prof77[i]) * (pr[i] - prof77[i]);
                err = Mathf.Sqrt(err / pr.Length);
                sb.AppendLine(L3 + "/beam_" + ang.ToString("0") + ".png  ae=" + ae.ToString("F2") + " profileRMS=" + err.ToString("F3"));
                if (err < bestErr) { bestErr = err; bestAng = ang; }
            }
            sb.AppendLine("beam best=" + bestAng);

            // 3) 실사 비교 (주변 0, 헤드라이트 강, 자동 노출)
            {
                var img = RenderAe(s, Head(H / 4f, bestAng, 0f), ev0, 77, out float ae);
                SavePng(img, 512, L3 + "/unity_amb0_strong.png");
                SaveCompare(m77, L3 + "/unity_amb0_strong.png", L3 + "/compare_marble_water_77.png");
                sb.AppendLine(L3 + "/compare_marble_water_77.png  ae=" + ae.ToString("F2"));
            }

            // 4) 격자: 행 = 주변 1/4,1/16,1/64,1/256,0 / 열 = 헤드라이트 끔·약·중·강·매우 강. 고정 노출 + 자동 노출 두 벌
            float[] amb = { 1f / 4f, 1f / 16f, 1f / 64f, 1f / 256f, 0f };
            string[] ambN = { "1_4", "1_16", "1_64", "1_256", "0" };
            float[] head = { 0f, H / 64f, H / 16f, H / 4f, H };
            string[] headN = { "off", "weak", "mid", "strong", "vstrong" };
            for (int r = 0; r < amb.Length; r++)
                for (int c = 0; c < head.Length; c++)
                {
                    var setup = Head(head[c], bestAng, amb[r]);
                    var fixedImg = RenderCell(s, setup, ev0, 0f);
                    SavePng(fixedImg, 512, L3 + "/fixed_" + ambN[r] + "_" + headN[c] + ".png");
                    var aeImg = RenderAe(s, setup, ev0, r * 10 + c, out float ae);
                    SavePng(aeImg, 512, L3 + "/auto_" + ambN[r] + "_" + headN[c] + ".png");
                    sb.AppendLine("  amb " + ambN[r] + " head " + headN[c] + " ae=" + ae.ToString("F2"));
                }
        }
        finally
        {
            panel.SetActive(false);
            MirrorProbe = false;
            End(s);
        }
        return sb.ToString();
    }

    // ───────────────────────── l4 ─────────────────────────

    static bool[] GtMask(Session s)
    {
        string tmp = OutDir + "/l4/_gt_tmp.png";
        SaveGt(s, tmp);
        lastSetupKey = null;   // GT 렌더가 상태를 바꾸므로 다음 렌더 예열
        var t = new Texture2D(2, 2); t.LoadImage(File.ReadAllBytes(tmp));
        var px = t.GetPixels32(); Object.DestroyImmediate(t);
        return px.Select(c => c.r > 127).ToArray();   // 행 0 = 아래
    }

    static bool GroundAt(Camera cam, float u, float v, out Vector3 p)
    {
        var ray = cam.ViewportPointToRay(new Vector3(u, v, 0f));
        p = Vector3.zero;
        if (ray.direction.y >= -1e-5f) return false;
        float t = (0.005f - ray.origin.y) / ray.direction.y;
        p = ray.origin + ray.direction * t;
        return true;
    }

    /// <summary>웅덩이를 GT 기준으로 화면 가로 widthFrac, 중심 세로 cyFromTop(위에서 비율), 가로 중앙에 오도록 위치·크기 반복 조정</summary>
    static string FitPuddle(Session s, float widthFrac, float cyFromTop)
    {
        var cam = s.rig.captureCamera;
        var root = s.rig.puddleRenderer.transform.parent;
        var sb = new System.Text.StringBuilder();
        for (int it = 0; it < 7; it++)
        {
            var m = GtMask(s);
            int xmin = 512, xmax = -1; double sx = 0, sy = 0; int n = 0;
            for (int i = 0; i < m.Length; i++) if (m[i]) { int x = i % 512, y = i / 512; xmin = Mathf.Min(xmin, x); xmax = Mathf.Max(xmax, x); sx += x; sy += y; n++; }
            if (n == 0) { sb.Append("GT 없음 "); break; }
            float w = (xmax - xmin + 1) / 512f, cx = (float)(sx / n) / 512f, cy = (float)(sy / n) / 512f;
            sb.Append("it" + it + " w=" + w.ToString("F3") + " cx=" + cx.ToString("F3") + " cyTop=" + (1f - cy).ToString("F3") + "; ");
            if (Mathf.Abs(w - widthFrac) < 0.005f && Mathf.Abs(cx - 0.5f) < 0.005f && Mathf.Abs((1f - cy) - cyFromTop) < 0.005f) break;
            if (GroundAt(cam, cx, cy, out var pc) && GroundAt(cam, 0.5f, 1f - cyFromTop, out var pt))
            {
                var d = pt - pc; d.y = 0f;
                root.position += d;
            }
            float k = widthFrac / Mathf.Max(w, 1e-3f);
            root.localScale = new Vector3(root.localScale.x * k, root.localScale.y, root.localScale.z * k);
        }
        return sb.ToString();
    }

    public static string RunL4(bool grid)
    {
        string L4 = OutDir + "/l4";
        Directory.CreateDirectory(L4);
        var sb = new System.Text.StringBuilder();
        MirrorProbe = true; StreakRadius = 0;
        var s = Begin();
        var root = s.rig.puddleRenderer.transform.parent;
        var prevPos = root.position; var prevScale = root.localScale;
        var panel = EnsureGlossPanel(s.ld, 0.82f, true);
        var profile = LiquidLookdevEnv.EnsureVolume(s.ld);
        profile.TryGet(out Bloom bloom);
        float prevTh = bloom.threshold.value, prevBi = bloom.intensity.value;
        try
        {
            var wood = LoadPhoto("wood_water_51");
            var woodSt = LiquidLookdevEnv.Stats(LiquidLookdevEnv.Linearize(wood.GetPixels()), wood.width, wood.height);
            SetFloor(s, "wood", 0);
            var baseSetup = new Setup { ceilK = 4000f };
            float ev0 = AutoEv(s, baseSetup, woodSt.meanLin, 0f, 0.46f);
            meterTarget = Meter(RenderCell(s, baseSetup, ev0, 0f));

            SetFloor(s, "marble", 1);
            var m77 = LoadPhoto("marble_water_77");
            // 1) 구도: 실사 marble_water_77 웅덩이 = 가로 약 37~40%, 중심 세로 위에서 83% (1280×720 사진에서 눈으로 잰 상자 x 415~893, y 523~661)
            sb.AppendLine("fit: " + FitPuddle(s, 0.40f, 0.83f));
            var camT = s.rig.captureCamera.transform;
            var camG = new Vector3(camT.position.x, 0f, camT.position.z);
            var pg = new Vector3(root.position.x, 0f, root.position.z);
            sb.AppendLine("puddle center distance=" + Vector3.Distance(camG, pg).ToString("F3") + "m (수평), quad scale=" + root.localScale.x.ToString("F3") + "x" + root.localScale.z.ToString("F3") + "m");

            // 2) 물리 초승달 폭: 카메라 쪽 경계(GT 아래쪽 끝, 가운데 열)에서 웅덩이 안쪽으로 2.7mm → 화면 px
            {
                var m = GtMask(s);
                int bestY = 512;
                for (int x = 236; x < 276; x++) for (int y = 0; y < 512; y++) if (m[y * 512 + x]) { bestY = Mathf.Min(bestY, y); break; }
                var cam = s.rig.captureCamera;
                GroundAt(cam, 0.5f, (bestY + 0.5f) / 512f, out var pe);
                var dir = (pe - new Vector3(cam.transform.position.x, pe.y, cam.transform.position.z)).normalized;
                var p2 = pe + dir * 0.0027f;
                float px = (cam.WorldToViewportPoint(pe).y - cam.WorldToViewportPoint(p2).y) * 512f;
                sb.AppendLine("physical crescent (2.7mm) = " + Mathf.Abs(px).ToString("F2") + " px; 실사 약 21px(720p 에서 약 30px) → _RimLightWidth 상한 2 사용 = " + (Mathf.Abs(px) * 2f).ToString("F2") + " px");
            }

            Setup Head(float inten, float amb) => new Setup { ceilOn = amb > 0f, ceilK = 5000f, ceilScale = amb, headOn = inten > 0f, phoneLight = true, headAngle = 160f, headInnerFrac = 0f, headInt = Mathf.Max(inten, 1e-6f), headK = 5000f };
            const float H = 0.0476f;   // l3 의 '매우 강'

            // 3) 패널 반사점 원인: 블룸(threshold 1) on / off / threshold 3 에서 반사점 주변 밝은 면적 비교 (주변 0, 강, 고정 노출 +3)
            float BrightArea(Color[] img) { int c = 0; foreach (var p in img) if (LiquidLookdevEnv.Luma(p) > 0.6f) c++; return c; }
            StreakRadius = 0;
            bloom.active = true; bloom.threshold.value = 1f; bloom.intensity.value = 0.25f;
            float a1 = BrightArea(RenderCell(s, Head(H / 4f, 0f), ev0 + 3f, 0f));
            bloom.active = false;
            float a0 = BrightArea(RenderCell(s, Head(H / 4f, 0f), ev0 + 3f, 0f));
            bloom.active = true; bloom.threshold.value = 3f; bloom.intensity.value = 0.15f;
            float a3 = BrightArea(RenderCell(s, Head(H / 4f, 0f), ev0 + 3f, 0f));
            sb.AppendLine("bright px (>0.6 sRGB): bloom th1=" + a1 + " off=" + a0 + " th3=" + a3 + " → 번진 덩어리는 블룸. threshold 3, intensity 0.15 로 변경");
            StreakRadius = 20;   // 바닥 반사 세로 줄

            // 4) 테스트 + 비교
            {
                var img = RenderAe(s, Head(H / 4f, 0f), ev0, 77, out float ae);
                SavePng(img, 512, L4 + "/unity_amb0_strong.png");
                SaveCompare(m77, L4 + "/unity_amb0_strong.png", L4 + "/compare_marble_water_77.png");
                sb.AppendLine(L4 + "/compare_marble_water_77.png  ae=" + ae.ToString("F2"));
            }
            if (grid)
            {
                float[] amb = { 1f / 64f, 1f / 256f, 0f }; string[] ambN = { "1_64", "1_256", "0" };
                float[] head = { H / 16f, H / 4f, H }; string[] headN = { "mid", "strong", "vstrong" };
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++)
                    {
                        var setup = Head(head[c], amb[r]);
                        SavePng(RenderCell(s, setup, ev0, 0f), 512, L4 + "/fixed_" + ambN[r] + "_" + headN[c] + ".png");
                        var aeImg = RenderAe(s, setup, ev0, r * 10 + c, out float ae);
                        SavePng(aeImg, 512, L4 + "/auto_" + ambN[r] + "_" + headN[c] + ".png");
                    }
            }
        }
        finally
        {
            bloom.threshold.value = prevTh; bloom.intensity.value = prevBi;
            root.position = prevPos; root.localScale = prevScale;
            panel.SetActive(false);
            MirrorProbe = false; StreakRadius = 0;
            End(s);
        }
        return sb.ToString();
    }

    // ───────────────────────── l5 ─────────────────────────
    const string CompareMask = "Assets/Lookdev/Textures/compare_mask_ellipse.png";

    static void SetPuddleMask(Session s, Texture2D mask, float bDistMax)
    {
        s.rig.puddleMask = mask; s.rig.ApplyMask();
        var r = s.rig.puddleRenderer; var mpb = new MaterialPropertyBlock();
        r.GetPropertyBlock(mpb); mpb.SetFloat("_BDistMax", bDistMax); r.SetPropertyBlock(mpb);
    }

    /// <summary>GT 화면 높이(512 기준 px) → 렌더 해상도(2048) 기준으로 _PuddleScreenH 설정</summary>
    static float SetPuddleScreenH(Session s)
    {
        var m = GtMask(s);
        int ymin = 512, ymax = -1;
        for (int i = 0; i < m.Length; i++) if (m[i]) { int y = i / 512; ymin = Mathf.Min(ymin, y); ymax = Mathf.Max(ymax, y); }
        float h512 = ymax >= ymin ? ymax - ymin + 1 : 0;
        var r = s.rig.puddleRenderer; var mpb = new MaterialPropertyBlock();
        r.GetPropertyBlock(mpb); mpb.SetFloat("_PuddleScreenH", h512 * 2048f / 512f); r.SetPropertyBlock(mpb);
        return h512;
    }

    public static string DebugCaustic()
    {
        var cmpMask = AssetDatabase.LoadAssetAtPath<Texture2D>(CompareMask);
        MirrorProbe = true; StreakRadius = 20;
        var s = Begin();
        var root = s.rig.puddleRenderer.transform.parent; var prevPos = root.position; var prevScale = root.localScale;
        var mat = s.rig.puddleRenderer.sharedMaterial;
        try
        {
            SetFloor(s, "marble", 1); SetPuddleMask(s, cmpMask, 128f);
            FitPuddle(s, 0.40f, 0.83f); SetPuddleScreenH(s);
            var setup = new Setup { ceilOn = false, headOn = true, phoneLight = true, headAngle = 160f, headInnerFrac = 0f, headInt = 0.0018f, headK = 5000f };
            mat.SetFloat("_DebugCaustic", 1f);
            foreach (var fx in s.fxOn) if (fx != null) fx.active = false;
            var img = RenderCell(s, setup, 0f, 0f);
            SavePng(img, 512, OutDir + "/l6/debug_caustic.png");
            var mpb = new MaterialPropertyBlock(); s.rig.puddleRenderer.GetPropertyBlock(mpb);
            return "H=" + mpb.GetFloat("_PuddleScreenH") + " bd=" + mpb.GetFloat("_BDistMax") + " cw=" + mat.GetFloat("_CausticWidth");
        }
        finally { mat.SetFloat("_DebugCaustic", 0f); root.position = prevPos; root.localScale = prevScale; MirrorProbe = false; StreakRadius = 0; End(s); }
    }

    public static string DeterminismTest()
    {
        var cmpMask = AssetDatabase.LoadAssetAtPath<Texture2D>(CompareMask);
        MirrorProbe = true; StreakRadius = 20;
        var s = Begin(); var sb = new System.Text.StringBuilder();
        var root = s.rig.puddleRenderer.transform.parent; var prevPos = root.position; var prevScale = root.localScale;
        var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(LiquidLookdevEnv.RendererPath);
        var ssao = rd.rendererFeatures.FirstOrDefault(f => f is ScreenSpaceAmbientOcclusion);
        try
        {
            SetFloor(s, "marble", 1); SetPuddleMask(s, cmpMask, 64f);
            FitPuddle(s, 0.40f, 0.83f); SetPuddleScreenH(s);
            var setup = new Setup { ceilOn = false, headOn = true, phoneLight = true, headAngle = 160f, headInnerFrac = 0f, headInt = 0.0476f / 4f, headK = 5000f };
            float Diff(Color[] a, Color[] b) { float m = 0; for (int i = 0; i < a.Length; i++) m = Mathf.Max(m, Mathf.Abs(LiquidLookdevEnv.Luma(a[i]) - LiquidLookdevEnv.Luma(b[i]))); return m; }
            var a1 = RenderCell(s, setup, 3.46f, 0f); var a2 = RenderCell(s, setup, 3.46f, 0f); var a3 = RenderCell(s, setup, 3.46f, 0f);
            sb.Append("same x3: d12=" + Diff(a1, a2).ToString("F4") + " d23=" + Diff(a2, a3).ToString("F4"));
            if (ssao != null) { ssao.SetActive(false); var b1 = RenderCell(s, setup, 3.46f, 0f); var b2 = RenderCell(s, setup, 3.46f, 0f); sb.Append(" | SSAO off: d=" + Diff(b1, b2).ToString("F4")); ssao.SetActive(true); }
            StreakRadius = 0; MirrorProbe = false;
            var c1 = RenderCell(s, setup, 3.46f, 0f); var c2 = RenderCell(s, setup, 3.46f, 0f);
            sb.Append(" | probe default: d=" + Diff(c1, c2).ToString("F4"));
        }
        finally { root.position = prevPos; root.localScale = prevScale; MirrorProbe = false; StreakRadius = 0; End(s); }
        return sb.ToString();
    }

    public static string DebugL5Band()
    {
        var cmpMask = AssetDatabase.LoadAssetAtPath<Texture2D>(CompareMask);
        MirrorProbe = true; StreakRadius = 20;
        var s = Begin(); var sb = new System.Text.StringBuilder();
        var root = s.rig.puddleRenderer.transform.parent; var prevPos = root.position; var prevScale = root.localScale;
        var mat = s.rig.puddleRenderer.sharedMaterial; float prevCB = mat.GetFloat("_CausticBand");
        try
        {
            SetFloor(s, "marble", 1); SetPuddleMask(s, cmpMask, 64f);
            FitPuddle(s, 0.40f, 0.83f); float h = SetPuddleScreenH(s);
            var setup = new Setup { ceilOn = false, headOn = true, phoneLight = true, headAngle = 160f, headInnerFrac = 0f, headInt = 0.0476f / 4f, headK = 5000f };
            mat.SetFloat("_CausticBand", 0f); var a0 = RenderCell(s, setup, 0.46f + 3f, 0f);
            mat.SetFloat("_CausticBand", 1.5f); var a1 = RenderCell(s, setup, 0.46f + 3f, 0f);
            var d = new Color[a0.Length]; float mx = 0; int nz = 0;
            for (int i = 0; i < d.Length; i++) { float v = LiquidLookdevEnv.Luma(a1[i]) - LiquidLookdevEnv.Luma(a0[i]); mx = Mathf.Max(mx, v); if (v > 0.01f) nz++; d[i] = new Color(Mathf.Clamp01(v * 5f), Mathf.Clamp01(-v * 5f), 0, 1); }
            SavePng(d, 512, OutDir + "/l5/debug_band_diff.png");
            var mpb = new MaterialPropertyBlock(); s.rig.puddleRenderer.GetPropertyBlock(mpb);
            sb.Append("h=" + h + " mpbH=" + mpb.GetFloat("_PuddleScreenH") + " bd=" + mpb.GetFloat("_BDistMax") + " diffMax=" + mx.ToString("F3") + " px>0.01=" + nz);
        }
        finally { mat.SetFloat("_CausticBand", prevCB); root.position = prevPos; root.localScale = prevScale; MirrorProbe = false; StreakRadius = 0; End(s); }
        return sb.ToString();
    }

    public static string RunL5()
    {
        string L5 = OutDir + "/l5";
        Directory.CreateDirectory(L5); Directory.CreateDirectory(OutDir + "/l4");
        var sb = new System.Text.StringBuilder();
        var ti = AssetImporter.GetAtPath(CompareMask) as TextureImporter;
        if (ti != null && (ti.sRGBTexture || ti.textureCompression != TextureImporterCompression.Uncompressed))
        { ti.sRGBTexture = false; ti.textureCompression = TextureImporterCompression.Uncompressed; ti.SaveAndReimport(); }
        var cmpMask = AssetDatabase.LoadAssetAtPath<Texture2D>(CompareMask);

        MirrorProbe = true; StreakRadius = 20;
        var s = Begin();
        var root = s.rig.puddleRenderer.transform.parent;
        var prevPos = root.position; var prevScale = root.localScale;
        // 패널: 거칠기 낮춤(반사점 폭 약 1/3, 중심 더 밝게), 결은 촘촘히(120회 반복, 화면에서 안 보임) → 세로 길쭉 유지
        var panel = EnsureGlossPanel(s.ld, 0.90f, true, 120f);
        var profile = LiquidLookdevEnv.EnsureVolume(s.ld);
        profile.TryGet(out Bloom bloom);
        float prevTh = bloom.threshold.value, prevBi = bloom.intensity.value;
        bloom.threshold.value = 3f; bloom.intensity.value = 0.15f;
        try
        {
            var wood = LoadPhoto("wood_water_51");
            var woodSt = LiquidLookdevEnv.Stats(LiquidLookdevEnv.Linearize(wood.GetPixels()), wood.width, wood.height);
            SetFloor(s, "wood", 0);
            var baseSetup = new Setup { ceilK = 4000f };
            float ev0 = AutoEv(s, baseSetup, woodSt.meanLin, 0f, 0.46f);
            meterTarget = Meter(RenderCell(s, baseSetup, ev0, 0f));

            // 비교 전용: 매끈한 타원 마스크, marble 바닥, 실사 구도(가로 40%, 중심 83%)
            SetFloor(s, "marble", 1);
            SetPuddleMask(s, cmpMask, 64f);
            sb.AppendLine("fit: " + FitPuddle(s, 0.40f, 0.83f));
            float h = SetPuddleScreenH(s);
            sb.AppendLine("puddle screen height=" + h + "px(512) → 코스틱 띠 폭 " + (h * 0.1f).ToString("F1") + "px");

            Setup Head(float inten, float amb, float k = 5000f) => new Setup { ceilOn = amb > 0f, ceilK = k, ceilScale = amb, headOn = inten > 0f, phoneLight = true, headAngle = 160f, headInnerFrac = 0f, headInt = Mathf.Max(inten, 1e-6f), headK = 5000f };
            const float H = 0.0476f;
            var m77 = LoadPhoto("marble_water_77");
            {
                var img = RenderAe(s, Head(H / 4f, 0f), ev0, 77, out float ae);
                SavePng(img, 512, L5 + "/unity_amb0_strong.png");
                SaveCompare(m77, L5 + "/unity_amb0_strong.png", L5 + "/compare_marble_water_77.png");
                sb.AppendLine(L5 + "/compare_marble_water_77.png  ae=" + ae.ToString("F2"));
            }
            float[] amb = { 1f / 64f, 1f / 256f, 0f }; string[] ambN = { "1_64", "1_256", "0" };
            float[] head = { H / 16f, H / 4f, H }; string[] headN = { "mid", "strong", "vstrong" };
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                {
                    var setup = Head(head[c], amb[r]);
                    SavePng(RenderCell(s, setup, ev0, 0f), 512, L5 + "/fixed_" + ambN[r] + "_" + headN[c] + ".png");
                    SavePng(RenderAe(s, setup, ev0, r * 10 + c, out float ae), 512, L5 + "/auto_" + ambN[r] + "_" + headN[c] + ".png");
                }

            // 회귀(Forward+ 수정): 불규칙 마스크(1), 주변 1·1/4 × 2700K·6500K, 헤드라이트 강, 자동 노출
            SetPuddleMask(s, AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/LiquidMasksWater/water_mask_001.png"), 16f);
            SetPuddleScreenH(s);
            foreach (var a in new[] { 1f, 0.25f })
                foreach (var k in new[] { 2700f, 6500f })
                {
                    var img = RenderAe(s, Head(H / 4f, a, k), ev0, (int)k, out float ae);
                    SavePng(img, 512, L5 + "/regress_amb" + (a == 1f ? "1" : "1_4") + "_" + k.ToString("0") + "K.png");
                    sb.AppendLine("  regress amb=" + a + " " + k + "K ae=" + ae.ToString("F2"));
                }
        }
        finally
        {
            bloom.threshold.value = prevTh; bloom.intensity.value = prevBi;
            root.position = prevPos; root.localScale = prevScale;
            var mpb = new MaterialPropertyBlock(); var pr = s.rig.puddleRenderer;
            pr.GetPropertyBlock(mpb); mpb.SetFloat("_BDistMax", 16f); mpb.SetFloat("_PuddleScreenH", 0f); pr.SetPropertyBlock(mpb);
            panel.SetActive(false);
            MirrorProbe = false; StreakRadius = 0;
            End(s);
        }
        return sb.ToString();
    }

    // ───────────────────────── l6 ─────────────────────────
    /// <summary>GT 바로 바깥 고리(rIn~rOut px, 512 기준) 마스크</summary>
    static bool[] RingMask(bool[] gt, int rIn, int rOut)
    {
        bool[] Dil(bool[] m, int r)
        {
            var h = new bool[m.Length]; var o = new bool[m.Length];
            for (int y = 0; y < 512; y++) for (int x = 0; x < 512; x++) { bool v = false; for (int k = -r; k <= r && !v; k++) { int xx = x + k; if (xx >= 0 && xx < 512 && m[y * 512 + xx]) v = true; } h[y * 512 + x] = v; }
            for (int y = 0; y < 512; y++) for (int x = 0; x < 512; x++) { bool v = false; for (int k = -r; k <= r && !v; k++) { int yy = y + k; if (yy >= 0 && yy < 512 && h[yy * 512 + x]) v = true; } o[y * 512 + x] = v; }
            return o;
        }
        var a = Dil(gt, rOut); var b = Dil(gt, rIn);
        var ring = new bool[gt.Length];
        for (int i = 0; i < ring.Length; i++) ring[i] = a[i] && !b[i];
        return ring;
    }

    static float MeanLin(Color[] srgb, bool[] sel)
    {
        var lin = LiquidLookdevEnv.Linearize(srgb); double s = 0; int n = 0;
        for (int i = 0; i < lin.Length; i++) if (sel[i]) { s += LiquidLookdevEnv.Luma(lin[i]); n++; }
        return n > 0 ? (float)(s / n) : 0f;
    }

    public static string RunL6()
    {
        string L6 = OutDir + "/l6";
        Directory.CreateDirectory(L6); Directory.CreateDirectory(OutDir + "/l4");
        var sb = new System.Text.StringBuilder();
        var ti = AssetImporter.GetAtPath(CompareMask) as TextureImporter;
        if (ti != null) { ti.sRGBTexture = false; ti.textureCompression = TextureImporterCompression.Uncompressed; ti.SaveAndReimport(); }
        var cmpMask = AssetDatabase.LoadAssetAtPath<Texture2D>(CompareMask);
        var irrMask = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/LiquidMasksWater/water_mask_001.png");

        MirrorProbe = true; StreakRadius = 20;
        var s = Begin();
        var root = s.rig.puddleRenderer.transform.parent;
        var prevPos = root.position; var prevScale = root.localScale;   // 원래 구도 = 카메라 앞 0.6m
        var panel = EnsureGlossPanel(s.ld, 0.90f, true, 120f);
        var profile = LiquidLookdevEnv.EnsureVolume(s.ld);
        profile.TryGet(out Bloom bloom);
        float prevTh = bloom.threshold.value, prevBi = bloom.intensity.value;
        bloom.threshold.value = 3f; bloom.intensity.value = 0.15f;
        try
        {
            var wood = LoadPhoto("wood_water_51");
            var woodSt = LiquidLookdevEnv.Stats(LiquidLookdevEnv.Linearize(wood.GetPixels()), wood.width, wood.height);
            SetFloor(s, "wood", 0);
            var baseSetup = new Setup { ceilK = 4000f };
            float ev0 = AutoEv(s, baseSetup, woodSt.meanLin, 0f, 0.46f);
            meterTarget = Meter(RenderCell(s, baseSetup, ev0, 0f));

            SetFloor(s, "marble", 1);
            SetPuddleMask(s, cmpMask, 128f);
            sb.AppendLine("fit: " + FitPuddle(s, 0.40f, 0.83f));
            float h = SetPuddleScreenH(s);
            var gt = GtMask(s); var ring = RingMask(gt, 3, 12);
            Setup Head(float inten, float amb, float k = 5000f) => new Setup { ceilOn = amb > 0f, ceilK = k, ceilScale = amb, headOn = inten > 0f, phoneLight = true, headAngle = 160f, headInnerFrac = 0f, headInt = Mathf.Max(inten, 1e-6f), headK = 5000f };

            // 1) '매우 강' H 재보정: '매우 강'(H)일 때 웅덩이 바로 바깥 바닥 고리 평균(선형) = 실사 같은 영역 0.02374 (자동 노출 포함)
            const float photoRing = 0.02374f;
            float H = 0.0476f;
            H = 0.0079f / 4f;
            for (int it = 0; it < 5; it++)
            {
                var img = RenderAe(s, Head(H, 0f), ev0, 1, out float ae, false);
                float u = MeanLin(img, ring);
                sb.AppendLine("  calib it" + it + " H=" + H.ToString("F4") + " ae=" + ae.ToString("F2") + " ringLin=" + u.ToString("F5"));
                H *= Mathf.Pow(Mathf.Clamp(photoRing / Mathf.Max(u, 1e-6f), 0.05f, 20f), 0.7f);   // 톤매핑 비선형이라 0.7 승으로 완화(진동 방지)
            }
            sb.AppendLine("H(매우 강)=" + H.ToString("F4") + ", 강=" + (H / 4f).ToString("F4") + ", 중=" + (H / 16f).ToString("F4") + "  (실사 고리 0.02374, 웅덩이 안 0.0368)");

            // 3) Fresnel 확인: 카메라 9cm, 웅덩이 중심까지 수평 거리 → 입사각, Schlick(F0 0.02)
            {
                var camP = s.rig.captureCamera.transform.position;
                float dist = Vector2.Distance(new Vector2(camP.x, camP.z), new Vector2(root.position.x, root.position.z));
                float elev = Mathf.Atan2(camP.y - 0.005f, dist);
                float cosI = Mathf.Sin(elev);
                float F = 0.02f + 0.98f * Mathf.Pow(1f - cosI, 5f);
                sb.AppendLine("Fresnel: 거리 " + dist.ToString("F3") + "m, 앙각 " + (elev * Mathf.Rad2Deg).ToString("F1") + "°, F=" + F.ToString("F3") + " (0.6m 에서는 " + (0.02f + 0.98f * Mathf.Pow(1f - Mathf.Sin(Mathf.Atan2(0.085f, 0.6f)), 5f)).ToString("F3") + ")");
            }

            var m77 = LoadPhoto("marble_water_77");
            {
                var img = RenderAe(s, Head(H, 0f), ev0, 77, out float ae);   // 실사 = 휴대폰 라이트 = '매우 강'
                SavePng(img, 512, L6 + "/unity_amb0_vstrong.png");
                SaveCompare(m77, L6 + "/unity_amb0_vstrong.png", L6 + "/compare_marble_water_77.png");
                sb.AppendLine(L6 + "/compare_marble_water_77.png  ae=" + ae.ToString("F2") + " ringLin=" + MeanLin(img, ring).ToString("F5") + " insideLin=" + MeanLin(img, gt).ToString("F5"));
            }
            float[] amb = { 1f / 64f, 1f / 256f, 0f }; string[] ambN = { "1_64", "1_256", "0" };
            float[] head = { H / 16f, H / 4f, H }; string[] headN = { "mid", "strong", "vstrong" };
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                    SavePng(RenderAe(s, Head(head[c], amb[r]), ev0, r * 10 + c, out float ae), 512, L6 + "/auto_" + ambN[r] + "_" + headN[c] + ".png");

            // 회귀: 불규칙 마스크, 거리 0.18m(가로 40% 구도) / 0.6m(원래 구도) × 주변 1·1/4 × 2700·6500K, 헤드라이트 강, 자동 노출
            SetPuddleMask(s, irrMask, 16f);
            foreach (var dset in new[] { "018", "060" })
            {
                if (dset == "018") FitPuddle(s, 0.40f, 0.83f); else { root.position = prevPos; root.localScale = prevScale; }
                SetPuddleScreenH(s);
                foreach (var a in new[] { 1f, 0.25f })
                    foreach (var k in new[] { 2700f, 6500f })
                    {
                        var img = RenderAe(s, Head(H / 4f, a, k), ev0, (int)k, out float ae);
                        SavePng(img, 512, L6 + "/regress_" + dset + "_amb" + (a == 1f ? "1" : "1_4") + "_" + k.ToString("0") + "K.png");
                    }
            }
        }
        finally
        {
            bloom.threshold.value = prevTh; bloom.intensity.value = prevBi;
            root.position = prevPos; root.localScale = prevScale;
            var mpb = new MaterialPropertyBlock(); var pr = s.rig.puddleRenderer;
            pr.GetPropertyBlock(mpb); mpb.SetFloat("_BDistMax", 16f); mpb.SetFloat("_PuddleScreenH", 0f); pr.SetPropertyBlock(mpb);
            panel.SetActive(false);
            MirrorProbe = false; StreakRadius = 0;
            End(s);
        }
        return sb.ToString();
    }

    public static string RunL1()
    {
        Directory.CreateDirectory(CellDir);
        var sb = new System.Text.StringBuilder();
        var s = Begin();
        try
        {
            SaveGt(s, CellDir + "/gt.png");

            // 기준: 4000K, 천장 ×1, wood 실사 바닥 평균에 맞춘 노출, 대비 0 (실시간 조명으로 바뀌어 이전 대비값은 버림)
            var wood = LoadPhoto("wood_water_51");
            var woodSt = LiquidLookdevEnv.Stats(LiquidLookdevEnv.Linearize(wood.GetPixels()), wood.width, wood.height);
            const float contrast = 0f;
            var baseSetup = new Setup { name = "base", ceilK = 4000f };
            float ev0 = AutoEv(s, baseSetup, woodSt.meanLin, contrast, 0f);
            sb.AppendLine("baseEv(4000K)=" + ev0.ToString("F2"));

            // headlight_only: 천장 끔(간접광도 0), 헤드라이트만. 실사 marble_water_77 바닥 평균에 자동 노출 → 이 장면이 노이즈 기준(빛 EV)
            var m77 = LoadPhoto("marble_water_77");
            var m77St = LiquidLookdevEnv.Stats(LiquidLookdevEnv.Linearize(m77.GetPixels()), m77.width, m77.height);
            var hl = new Setup { name = "headlight_only", ceilOn = false, headOn = true, headK = 5000f, headInt = 1.0f };
            float evH = AutoEv(s, hl, m77St.meanLin, contrast, ev0 + 4f);
            // 노이즈 기준: 격자에서 가장 어두운 칸(-4 EV) = 실사 marble_water_77 수준. (헤드라이트 장면은 바닥이 가까워 오히려 기준보다 밝게 나와 기준으로 부적합)
            float refLightEv = -4f;
            float hlLightEv = -(evH - ev0);
            {
                var img = RenderCell(s, hl, evH, contrast);
                Fx(img, 512, NoiseSigma(refLightEv, refLightEv), 77);   // 실사 marble_water_77 과 같은 수준
                SavePng(img, 512, CellDir + "/special_headlight_only.png");
                var u = new Texture2D(2, 2); u.LoadImage(File.ReadAllBytes(CellDir + "/special_headlight_only.png"));
                var cmp = LiquidLookdevTools.SideBySide(m77, u, 8);
                File.WriteAllBytes(OutDir + "/special_l1_headlight_only.png", cmp.EncodeToPNG());
                sb.AppendLine(OutDir + "/special_l1_headlight_only.png  ev=" + evH.ToString("F2") + " lightEv(base 대비)=" + hlLightEv.ToString("F2") + " σ=" + (NoiseSigma(refLightEv, refLightEv) * 255).ToString("F1"));
            }

            // 격자: 색온도 × 노출 오프셋 (장면 빛 동일, 카메라 노출만 변경 → 어두운 칸일수록 노이즈 ↑)
            float[] temps = { 1900f, 2700f, 4000f, 6500f, 10000f };
            float[] offs = { 1f, 0f, -1f, -2f, -3f, -4f };
            foreach (var k in temps)
                foreach (var o in offs)
                {
                    var img = RenderCell(s, new Setup { name = "grid", ceilK = k }, ev0 + o, contrast);
                    Fx(img, 512, NoiseSigma(o, refLightEv), (int)k + (int)(o * 10));
                    SavePng(img, 512, CellDir + "/cell_" + k.ToString("0") + "K_ev" + o.ToString("+0;-0;0") + ".png");
                }
            sb.AppendLine("grid cells: " + temps.Length * offs.Length);

            // mixed: 천장 끔, 왼쪽 2700K 스탠드 + 오른쪽 6500K 창문빛. 간접광 = 두 빛 색의 세기 가중 평균 × 0.3 (반사광 근사)
            {
                var lc = CctLinear(2700f); var wc = CctLinear(6500f);
                var gi = (new Color(lc.r, lc.g, lc.b) / Lum(lc) * 2f + new Color(wc.r, wc.g, wc.b) / Lum(wc) * 6f) / 8f * 0.3f;
                var mx = new Setup { name = "mixed", ceilOn = false, lampOn = true, windowOn = true, giOverride = gi };
                float evM = AutoEv(s, mx, woodSt.meanLin, contrast, ev0 + 2f);
                var img = RenderCell(s, mx, evM, contrast);
                Fx(img, 512, NoiseSigma(-(evM - ev0), refLightEv), 5);
                SavePng(img, 512, CellDir + "/special_mixed.png");
                File.Copy(CellDir + "/special_mixed.png", OutDir + "/special_l1_mixed.png", true);
                sb.AppendLine(OutDir + "/special_l1_mixed.png  ev=" + evM.ToString("F2"));
            }
            // dim_warm: 1900K, 천장 ×1/16 (-4 EV 빛). 카메라는 +1 EV 만 올림 → 기준보다 3 EV 어둡고 노이즈 큼
            {
                var dw = new Setup { name = "dim_warm", ceilK = 1900f, ceilScale = 1f / 16f };
                float evD = ev0 + 1f;
                var img = RenderCell(s, dw, evD, contrast);
                Fx(img, 512, NoiseSigma(-3f, refLightEv), 19);
                SavePng(img, 512, CellDir + "/special_dim_warm.png");
                File.Copy(CellDir + "/special_dim_warm.png", OutDir + "/special_l1_dim_warm.png", true);
                sb.AppendLine(OutDir + "/special_l1_dim_warm.png  ev=" + evD.ToString("F2"));
            }
        }
        finally { End(s); }
        return sb.ToString();
    }
}
