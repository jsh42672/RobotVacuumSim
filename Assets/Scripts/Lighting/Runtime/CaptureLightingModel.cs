using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// M1(11/24): 룩뎁(LiquidLookdevLight) 조명·카메라 모델을 MainScene 캡처로 옮긴 실행 중 구성요소.
/// - 방은 기존 베이크(Room4/8/12, 직접광 포함)를 그대로 쓰고, 조명 색온도·밝기는 베이크 라이트맵·Light Probe SH·천장 발광 기구에
///   (색 × 배율)을 곱해 만든다(재베이크 없음, 천장 실시간 그림자 없음). Key 스팟(실시간)도 같은 색·배율.
/// - 물 반짝임 전용 배열(_SpecLightPos/_SpecLightCol)도 같은 색·배율.
/// - 헤드라이트: 휴대폰 라이트형(카메라 오른쪽 3cm, 수평, 빔 160°, inner 0, 그림자 없음, 5000K).
///   '매우 강' = 룩뎁 0.0018 (룩뎁 기준 노출 +0.46 EV) → MainScene 노출로 환산.
/// - 반사: 카메라의 바닥 대칭점에서 큐브맵 렌더(바닥 숨김, 캡처 중 환경 반사 0 → 결과가 이전 큐브맵에 의존하지 않음),
///   옆면 세로 블러(광택 바닥의 세로 줄 반사) → 장면 전역 Custom 반사로 사용(방 반사 프로브는 끔).
/// </summary>
public static class CaptureLightingModel
{
    public struct Sample
    {
        public bool dark;
        public float kelvin;       // 천장(주변) 조명 색온도
        public float ambient;      // 천장(주변) 조명 배율 (밝은 장면 1, 어두운 장면 1/4~0)
        public bool headOn;
        public float headLevel;    // 헤드라이트 세기 배율 ('매우 강' = 1, '강' = 1/4)
        public float causticBand;  // 물 셰이더 _CausticBand
        public float awbStrength;  // 부분 자동 WB 0.5~0.9
        public override string ToString() =>
            (dark ? "dark" : "bright") + " " + kelvin.ToString("0") + "K amb=" + ambient.ToString("0.####") +
            " head=" + (headOn ? headLevel.ToString("0.###") : "off") + " awb=" + awbStrength.ToString("0.00");
    }

    // ── 데이터 생성용 조명 분포 (M1 정의, 실행은 데이터 생성 단계에서) ──
    public const float BrightProb = 0.6f;
    static readonly float[] DarkAmbients = { 1f / 4f, 1f / 16f, 1f / 64f, 1f / 256f, 0f };
    /// <summary>코스틱 띠: M1-0 에서 '선으로만 나옴' 문제를 20분 안에 못 고쳐 0 고정 (고치면 0.5~1.5 랜덤)</summary>
    public static bool CausticBandFixed = true;

    /// <param name="force">0 = 분포대로, 1 = 밝은 장면, 2 = 어두운 장면 (확인용)</param>
    public static Sample Draw(System.Random rng, int force = 0)
    {
        var s = new Sample { awbStrength = 0.5f + 0.4f * (float)rng.NextDouble() };
        double u = rng.NextDouble();
        bool bright = force == 1 || (force == 0 && u < BrightProb);
        if (bright)
        {
            s.dark = false;
            s.kelvin = Mathf.Lerp(1900f, 10000f, (float)rng.NextDouble());
            s.ambient = 1f;
            s.headOn = rng.NextDouble() < 0.5;
            s.headLevel = s.headOn ? Mathf.Pow(2f, Mathf.Lerp(-2f, 0f, (float)rng.NextDouble())) : 0f;
        }
        else
        {
            s.dark = true;
            s.kelvin = Mathf.Lerp(4000f, 6500f, (float)rng.NextDouble());
            s.ambient = DarkAmbients[rng.Next(DarkAmbients.Length)];
            s.headOn = true;
            s.headLevel = Mathf.Pow(2f, Mathf.Lerp(-2f, 0f, (float)rng.NextDouble()));   // '강'(1/4) ~ '매우 강'(1), 로그 균등
        }
        s.causticBand = CausticBandFixed ? 0f : Mathf.Lerp(0.5f, 1.5f, (float)rng.NextDouble());
        return s;
    }

    /// <summary>밝은 기준 장면 (자동 노출 목표 측정용): 4000K, 주변 1, 헤드라이트 끔</summary>
    public static Sample Reference => new Sample { kelvin = 4000f, ambient = 1f, headOn = false, awbStrength = 0f };

    // ── 헤드라이트 ──
    public const float LookdevVeryStrong = 0.0018f;   // 룩뎁 '매우 강' (marble_water_77 웅덩이 바깥 고리 밝기에 맞춤)
    public const float LookdevEv = 0.46f;             // 룩뎁 기준 노출
    public static float HeadVeryStrong => LookdevVeryStrong * Mathf.Pow(2f, LookdevEv - (CaptureExposure.BaseEv + CaptureExposure.AcesEvOffset));
    public const float HeadKelvin = 5000f, HeadOffsetRight = 0.03f;
    // 헤드라이트 빔(데이터 생성·실시간 공통). HeadGain = 세기 배수, HeadAngle = 바깥 각도, HeadInner = 안쪽 각도 비(부드러운 가장자리),
    // HeadPitchDown = 아래로 기울임(도), HeadRange = 감쇠 거리(m)
    // R4 재조정(사용자 선택 B): 세기 ×320, 빔 60°, 아래로 4°, 감쇠 12m. 매우 어두움에서 0.5~1.5m 앞 바닥 띠가 밝음의 약 0.5배,
    // 0.5m 이내 포화 0%, 벽 위쪽은 어둡게(노출 상한 +2·스팟 측광 그대로). 이전 R0c(×10·170°·위 10°)는 앞이 안 보였음
    public static float HeadGain = 320f, HeadAngle = 60f, HeadInner = 0f, HeadPitchDown = 4f, HeadRange = 12f;

    public static Color CctLinear(float k)
    {
        var c = Mathf.CorrelatedColorTemperatureToRGB(k);
        float m = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
        return new Color(c.r / m, c.g / m, c.b / m, 1f);
    }
    static float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

    // ── 원본 저장 ──
    static LightmapData[] origLm;
    static Color[][] origLmPix;
    static SphericalHarmonicsL2[] origSH;
    static readonly List<Texture2D> scaledLm = new List<Texture2D>();
    // 배율(색 포함)별 축소 라이트맵 캐시: 최근 2개(실시간 주행의 '기준 조명 ↔ 설정 조명' 왕복이 다시 계산되지 않게)
    static readonly List<(Color g, LightmapData[] lms, List<Texture2D> tex, SphericalHarmonicsL2[] sh)> giCache = new List<(Color, LightmapData[], List<Texture2D>, SphericalHarmonicsL2[])>();
    /// <summary>라이트맵을 CPU 로 다시 계산한 횟수(성능 확인용)</summary>
    public static int GiRecomputeCount { get; private set; }
    static readonly Dictionary<Light, (float intensity, Color color, bool enabled)> lightOrig = new Dictionary<Light, (float, Color, bool)>();
    static string roomKey;
    // 원본 머티리얼(sharedMaterial)에 쓴 값의 원래 값 — Restore 에서 되돌림
    static readonly Dictionary<Material, (float value, bool dirty)> causticOrig = new Dictionary<Material, (float, bool)>();

    static Scene RoomScene()
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            var sc = SceneManager.GetSceneAt(i);
            if (sc.isLoaded && sc.name.StartsWith("Room")) return sc;
        }
        return default;
    }

    static IEnumerable<T> InScene<T>(Scene sc) where T : Component =>
        sc.IsValid() ? sc.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)) : Enumerable.Empty<T>();

    static void CaptureOriginals(Scene room)
    {
        if (origLm != null && roomKey == room.path) return;
        RestoreGi();
        roomKey = room.path;
        origLm = LightmapSettings.lightmaps;
        origLmPix = new Color[origLm.Length][];
        for (int i = 0; i < origLm.Length; i++)
        {
            var src = origLm[i].lightmapColor;
            if (src == null) continue;
            var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            Graphics.Blit(src, rt);
            var t = new Texture2D(src.width, src.height, TextureFormat.RGBAHalf, false, true);
            var act = RenderTexture.active; RenderTexture.active = rt;
            t.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0); t.Apply();
            RenderTexture.active = act; RenderTexture.ReleaseTemporary(rt);
            origLmPix[i] = t.GetPixels();
            Object.Destroy(t);
        }
        origSH = LightmapSettings.lightProbes != null ? LightmapSettings.lightProbes.bakedProbes : null;
    }

    static void ApplyGi(Color g)
    {
        // 방 씬이 합쳐지며 라이트 프로브 수가 바뀌면(실시간 방 교체) 저장한 원본과 길이가 달라 배율 프로브 대입이 실패한다
        // → 사물(프로브로 조명받는 동적 물체)만 밝게 남음. 바뀐 프로브 세트는 아직 배율 전이므로 원본으로 다시 저장하고 캐시를 비운다
        var probes = LightmapSettings.lightProbes;
        if (probes != null && (origSH == null || probes.count != origSH.Length))
        {
            origSH = probes.bakedProbes;
            ProbeRecaptureCount++;
            foreach (var c in giCache) foreach (var t in c.tex) if (t != null) Object.Destroy(t);
            giCache.Clear();
        }
        foreach (var c in giCache)
            if (c.g == g)
            {
                LightmapSettings.lightmaps = c.lms;
                if (c.sh != null && LightmapSettings.lightProbes != null && LightmapSettings.lightProbes.count == c.sh.Length) LightmapSettings.lightProbes.bakedProbes = c.sh;
                return;
            }
        GiRecomputeCount++;
        // 오래된 캐시 하나를 버림(최근 2개 유지)
        if (giCache.Count >= 2) { foreach (var t in giCache[0].tex) if (t != null) Object.Destroy(t); giCache.RemoveAt(0); }
        scaledLm.Clear();
        var lms = new LightmapData[origLm.Length];
        for (int i = 0; i < origLm.Length; i++)
        {
            var src = origLm[i].lightmapColor;
            if (src == null || origLmPix[i] == null) { lms[i] = origLm[i]; continue; }
            var px = (Color[])origLmPix[i].Clone();
            for (int p = 0; p < px.Length; p++) px[p] = new Color(px[p].r * g.r, px[p].g * g.g, px[p].b * g.b, px[p].a);
            var t = new Texture2D(src.width, src.height, TextureFormat.RGBAHalf, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            t.SetPixels(px); t.Apply(false, false);
            scaledLm.Add(t);
            lms[i] = new LightmapData { lightmapColor = t, lightmapDir = origLm[i].lightmapDir, shadowMask = origLm[i].shadowMask };
        }
        LightmapSettings.lightmaps = lms;
        if (origSH != null && LightmapSettings.lightProbes != null)
        {
            var sh = (SphericalHarmonicsL2[])origSH.Clone();
            for (int i = 0; i < sh.Length; i++)
                for (int c = 0; c < 9; c++) { sh[i][0, c] *= g.r; sh[i][1, c] *= g.g; sh[i][2, c] *= g.b; }
            LightmapSettings.lightProbes.bakedProbes = sh;
        }
        giCache.Add((g, lms, new List<Texture2D>(scaledLm), LightmapSettings.lightProbes != null ? LightmapSettings.lightProbes.bakedProbes : null));
    }

    /// <summary>라이트 프로브 원본을 다시 저장한 횟수(확인용)</summary>
    public static int ProbeRecaptureCount { get; private set; }

    static void RestoreGi()
    {
        if (origLm != null) LightmapSettings.lightmaps = origLm;
        if (origSH != null && LightmapSettings.lightProbes != null && LightmapSettings.lightProbes.count == origSH.Length)
            LightmapSettings.lightProbes.bakedProbes = origSH;
        foreach (var c in giCache) foreach (var t in c.tex) if (t != null) Object.Destroy(t);
        giCache.Clear();
        scaledLm.Clear();
        origLm = null; origLmPix = null; origSH = null; roomKey = null;
    }

    static bool IsDirty(Object o)
    {
#if UNITY_EDITOR
        return UnityEditor.EditorUtility.IsDirty(o);
#else
        return false;
#endif
    }

    static void Remember(Light l)
    {
        if (l != null && !lightOrig.ContainsKey(l)) lightOrig[l] = (l.intensity, l.color, l.enabled);
    }

    /// <summary>천장 조명 바로 위(수평 0.1m 이내) 발광 기구의 아랫면 높이. 물에 비친 조명 원판이 평면 반사의 기구와 겹치게 함. 없으면 조명 높이</summary>
    public static float FixtureY(Scene room, Vector3 lightPos)
    {
        foreach (var r in InScene<Renderer>(room))
            if (r.name == "CeilingFixture" && Mathf.Abs(r.bounds.center.x - lightPos.x) < 0.1f && Mathf.Abs(r.bounds.center.z - lightPos.z) < 0.1f) return r.bounds.min.y;
        return lightPos.y;
    }

    /// <summary>조명 표본 적용 (Apply 후 RenderReflection, 예열 렌더 2회 권장)</summary>
    public static void Apply(Sample s, Light headLight, Camera cam, Material waterMaterial = null)
    {
        var room = RoomScene();
        if (room.IsValid()) CaptureOriginals(room);

        var cc = CctLinear(s.kelvin);
        float lumC = Mathf.Max(Lum(cc), 1e-3f);
        // 베이크(직접+간접) × 색 × 배율 (색온도가 바뀌어도 휘도는 같게)
        var g = new Color(cc.r / lumC * s.ambient, cc.g / lumC * s.ambient, cc.b / lumC * s.ambient);
        if (origLm != null) ApplyGi(g);

        // 천장 발광 기구
        var mpb = new MaterialPropertyBlock();
        foreach (var r in InScene<Renderer>(room).Where(r => r.name == "CeilingFixture"))
        {
            var baseE = r.sharedMaterial != null && r.sharedMaterial.HasProperty("_EmissionColor") ? r.sharedMaterial.GetColor("_EmissionColor") : Color.black;
            r.GetPropertyBlock(mpb);
            mpb.SetColor("_EmissionColor", new Color(baseE.r * g.r, baseE.g * g.g, baseE.b * g.b, 1f));
            r.SetPropertyBlock(mpb);
        }

        // 실시간 Key 스팟(방 조명의 일부) 같은 색·배율
        foreach (var l in Object.FindObjectsByType<Light>())
        {
#if UNITY_EDITOR
            var bakeType = l.lightmapBakeType;
#else
            var bakeType = l.bakingOutput.lightmapBakeType;   // 플레이어에는 lightmapBakeType 이 없음
#endif
            if (l == headLight || bakeType == LightmapBakeType.Baked) continue;
            if (!l.name.Contains("Key")) continue;
            Remember(l);
            var o = lightOrig[l];
            l.color = cc.gamma;
            l.intensity = o.intensity * s.ambient / lumC;
            l.enabled = o.enabled && s.ambient > 0f;
        }

        // 물 반짝임 전용 배열: 천장 조명 위치 × 배율, 색
        var pos = new Vector4[16]; var col = new Vector4[16]; int n = 0;
        foreach (var l in InScene<Light>(room))
            if (n < 16 && l.name.StartsWith("CeilLight_"))
            {
                col[n] = new Vector4(cc.r, cc.g, cc.b, 1f);
                pos[n++] = new Vector4(l.transform.position.x, FixtureY(room, l.transform.position), l.transform.position.z, l.intensity * s.ambient);
            }
        Shader.SetGlobalVectorArray("_SpecLightPos", pos);
        Shader.SetGlobalVectorArray("_SpecLightCol", col);
        Shader.SetGlobalFloat("_SpecLightCount", n);

        // 헤드라이트 (휴대폰 라이트형)
        if (headLight != null && cam != null)
        {
            if (!headLight.gameObject.activeSelf) headLight.gameObject.SetActive(true);
            headLight.type = LightType.Spot;
            headLight.transform.SetPositionAndRotation(cam.transform.position + cam.transform.right * HeadOffsetRight,
                Quaternion.Euler(HeadPitchDown, cam.transform.eulerAngles.y, 0f));
            headLight.spotAngle = HeadAngle; headLight.innerSpotAngle = HeadAngle * HeadInner; headLight.range = HeadRange;
            headLight.shadows = LightShadows.None;
            headLight.useColorTemperature = false;
            var hc = CctLinear(HeadKelvin);
            headLight.color = hc.gamma;
            headLight.intensity = s.headOn ? HeadGain * HeadVeryStrong * s.headLevel / Mathf.Max(Lum(hc), 1e-3f) : 0f;
            headLight.enabled = s.headOn;
        }

        if (waterMaterial != null && waterMaterial.HasProperty("_CausticBand") && waterMaterial.GetFloat("_CausticBand") != s.causticBand)
        {
            if (!causticOrig.ContainsKey(waterMaterial)) causticOrig[waterMaterial] = (waterMaterial.GetFloat("_CausticBand"), IsDirty(waterMaterial));
            waterMaterial.SetFloat("_CausticBand", s.causticBand);
        }
    }

    /// <summary>부분 자동 WB 게인: 장면 조명색을 5500K 쪽으로 strength 만큼 (휘도 유지). 밝기 가중 = 천장 배율 vs 헤드라이트</summary>
    public static Color WhiteBalanceGains(Sample s)
    {
        if (s.awbStrength <= 0f) return Color.white;
        var cc = CctLinear(s.kelvin); var hc = CctLinear(HeadKelvin);
        float wc = s.ambient, wh = s.headOn ? 0.3f * s.headLevel : 0f;
        if (wc + wh <= 0f) return Color.white;
        var illum = (new Color(cc.r, cc.g, cc.b) / Lum(cc) * wc + new Color(hc.r, hc.g, hc.b) / Lum(hc) * wh) / (wc + wh);
        var rc = CctLinear(5500f); var refN = new Color(rc.r, rc.g, rc.b) / Lum(rc);
        var g = new Color(Mathf.Pow(refN.r / illum.r, s.awbStrength), Mathf.Pow(refN.g / illum.g, s.awbStrength), Mathf.Pow(refN.b / illum.b, s.awbStrength));
        float l = Lum(new Color(g.r * illum.r, g.g * illum.g, g.b * illum.b)) / Lum(illum);
        return new Color(g.r / l, g.g / l, g.b / l, 1f);
    }

    // ── 반사 큐브맵 ──
    static RenderTexture probeRT; static Cubemap probeCube; static Camera probeCam;
    public static int CubeRes = 512, StreakRadius = 20;
    public const string ProbeCamName = "CaptureProbeCam";

    /// <summary>반사 큐브맵·프로브 카메라 제거(Play 종료 시). DontSave 라 그냥 두면 편집 모드에 남는다</summary>
    public static void ReleaseResources()
    {
        if (RenderSettings.customReflectionTexture != null && RenderSettings.customReflectionTexture == probeCube)
        {
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.customReflectionTexture = null;
        }
        if (probeCam != null) Object.DestroyImmediate(probeCam.gameObject);
        if (probeRT != null) { probeRT.Release(); Object.DestroyImmediate(probeRT); }
        if (probeCube != null) Object.DestroyImmediate(probeCube);
        probeCam = null; probeRT = null; probeCube = null;
    }

    public static void RenderReflection(Camera cam)
    {
        var room = RoomScene();
        if (probeRT == null)
        {
            probeRT = new RenderTexture(CubeRes, CubeRes, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            { dimension = TextureDimension.Cube, useMipMap = false, hideFlags = HideFlags.DontSave };
            probeRT.Create();
            probeCube = new Cubemap(CubeRes, TextureFormat.RGBAHalf, true) { hideFlags = HideFlags.DontSave };
        }
        if (probeCam == null)
        {
            var go = new GameObject(ProbeCamName) { hideFlags = HideFlags.HideAndDontSave };
            probeCam = go.AddComponent<Camera>(); probeCam.enabled = false;
            var d = go.AddComponent<UniversalAdditionalCameraData>(); d.renderPostProcessing = false; d.renderShadows = true;
        }
        probeCam.transform.position = new Vector3(cam.transform.position.x, -cam.transform.position.y, cam.transform.position.z);
        probeCam.nearClipPlane = 0.02f; probeCam.farClipPlane = 30f;
        probeCam.clearFlags = CameraClearFlags.SolidColor; probeCam.backgroundColor = Color.black; probeCam.allowHDR = true;

        // 바닥(자기 자신을 반사하지 않음)·액체 숨김, 캡처 중 환경 반사 0 (이전 큐브맵에 의존하지 않게)
        var hidden = new List<Renderer>();
        foreach (var r in Object.FindObjectsByType<Renderer>())
            if (!r.forceRenderingOff && (r.name == "Plane" || r.CompareTag("Liquid") || (r.transform.parent != null && r.transform.parent.CompareTag("Liquid"))))
            { r.forceRenderingOff = true; hidden.Add(r); }
        foreach (var hn in HardNegativeObject.Active)   // 바닥에 붙은 얇은 물체도 바닥처럼 숨김
            if (hn.HideInReflection)
                foreach (var r in hn.GetComponentsInChildren<Renderer>(false))
                    if (!r.forceRenderingOff) { r.forceRenderingOff = true; hidden.Add(r); }
        float prevRI = RenderSettings.reflectionIntensity;
        RenderSettings.reflectionIntensity = 0f;
        probeCam.RenderToCubemap(probeRT, 63);
        RenderSettings.reflectionIntensity = prevRI;
        foreach (var r in hidden) r.forceRenderingOff = false;

        StreakCube();
        foreach (var p in InScene<ReflectionProbe>(room)) p.enabled = false;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        RenderSettings.customReflectionTexture = probeCube;
    }

    static void StreakCube()
    {
        int res = CubeRes;
        var tmp = RenderTexture.GetTemporary(res, res, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
        var t2 = new Texture2D(res, res, TextureFormat.RGBAHalf, false, true);
        var col = new Color[res];
        for (int face = 0; face < 6; face++)
        {
            Graphics.CopyTexture(probeRT, face, 0, tmp, 0, 0);
            var act = RenderTexture.active; RenderTexture.active = tmp;
            t2.ReadPixels(new Rect(0, 0, res, res), 0, 0); t2.Apply(false);
            RenderTexture.active = act;
            var px = t2.GetPixels();
            if (StreakRadius > 0 && (face == 0 || face == 1 || face == 4 || face == 5))
            {
                int R = StreakRadius;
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
        Object.Destroy(t2); RenderTexture.ReleaseTemporary(tmp);
    }

    public static void Restore()
    {
        RestoreGi();
        foreach (var kv in causticOrig)
        {
            if (kv.Key == null) continue;
            kv.Key.SetFloat("_CausticBand", kv.Value.value);
#if UNITY_EDITOR
            if (!kv.Value.dirty) UnityEditor.EditorUtility.ClearDirty(kv.Key);   // 값이 원래대로이므로 저장 대상에서도 뺀다
#endif
        }
        causticOrig.Clear();
        foreach (var kv in lightOrig) if (kv.Key != null) { kv.Key.intensity = kv.Value.intensity; kv.Key.color = kv.Value.color; kv.Key.enabled = kv.Value.enabled; }
        lightOrig.Clear();
        var room = RoomScene();
        foreach (var r in InScene<Renderer>(room).Where(r => r.name == "CeilingFixture")) r.SetPropertyBlock(null);
        foreach (var p in InScene<ReflectionProbe>(room)) p.enabled = true;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        RenderSettings.customReflectionTexture = null;
    }

    /// <summary>센서 노이즈(휘도 + 약한 색, 밝을수록 샷 노이즈↑) → 3×3 렌즈 블러. sRGB 8bit RGB24 텍스처에 적용. 같은 seed = 같은 노이즈</summary>
    public static void ApplySensorNoise(Texture2D rgb24, float sigma, int seed)
    {
        int w = rgb24.width, h = rgb24.height;
        var px = rgb24.GetPixels();
        var rng = new System.Random(seed);
        float G() { double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble(); return (float)(System.Math.Sqrt(-2.0 * System.Math.Log(u1)) * System.Math.Cos(2.0 * System.Math.PI * u2)); }
        for (int i = 0; i < px.Length; i++)
        {
            var c = px[i];
            float sig = sigma * (0.7f + 0.5f * Mathf.Sqrt(Mathf.Clamp01(Lum(c))));
            float nl = G() * sig;
            px[i] = new Color(Mathf.Clamp01(c.r + nl + G() * sig * 0.4f), Mathf.Clamp01(c.g + nl + G() * sig * 0.4f), Mathf.Clamp01(c.b + nl + G() * sig * 0.4f), 1f);
        }
        float[] k = { 0.0625f, 0.125f, 0.0625f, 0.125f, 0.25f, 0.125f, 0.0625f, 0.125f, 0.0625f };
        var src = (Color[])px.Clone();
        for (int y = 1; y < h - 1; y++)
            for (int x = 1; x < w - 1; x++)
            {
                Color s = Color.clear; int t = 0;
                for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) s += src[(y + j) * w + x + i] * k[t++];
                px[y * w + x] = new Color(s.r, s.g, s.b, 1f);
            }
        rgb24.SetPixels(px); rgb24.Apply(false, false);
    }
}
