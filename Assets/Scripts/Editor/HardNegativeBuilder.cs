using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>헷갈리는 물체 8종의 텍스처·머티리얼·프리팹 생성 → Assets/Resources/HardNegatives. 다시 실행하면 같은 경로를 갱신</summary>
public static class HardNegativeBuilder
{
    const string MatDir = "Assets/Materials/HardNegatives", TexDir = MatDir + "/Textures", PrefabDir = "Assets/Resources/HardNegatives", MeshDir = MatDir + "/Meshes";

    [MenuItem("Tools/Hard Negatives/Build Prefabs")]
    public static string BuildAll()
    {
        foreach (var d in new[] { MatDir, TexDir, PrefabDir, MeshDir }) Directory.CreateDirectory(d);
        AssetDatabase.Refresh();
        var stains = new Texture2D[6]; for (int i = 0; i < stains.Length; i++) stains[i] = SaveTex($"HN_Stain_{i}", 256, (x, y) => Stain(x, y, i));
        var cookies = new Texture2D[6]; for (int i = 0; i < cookies.Length; i++) cookies[i] = SaveTex($"HN_Cookie_{i}", 256, (x, y) => Cookie(x, y, i), false);
        var tape = SaveTapeRgba();
        SetNormal(TexDir + "/Metal009_1K-JPG_NormalGL.jpg"); SetNormal(TexDir + "/Tape001_1K-JPG_NormalGL.jpg");
        var metal = SaveMetalSmoothness();

        var lit = Shader.Find("Universal Render Pipeline/Lit");
        Material mirror = M("MAT_HN_Mirror", Shader.Find("HardNegative/FloorMirror"));
        Material frame = M("MAT_HN_Frame", lit);
        Material plastic = M("MAT_HN_Plastic", lit); Transparent(plastic, true);
        Material glassTop = M("MAT_HN_GlassTop", lit); Transparent(glassTop, true);
        Material glassEdge = M("MAT_HN_GlassEdge", lit); Transparent(glassEdge, true);
        Material steel = M("MAT_HN_Steel", lit);
        steel.SetFloat("_Metallic", 1f); steel.SetTexture("_MetallicGlossMap", metal); steel.EnableKeyword("_METALLICSPECGLOSSMAP");
        steel.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/Metal009_1K-JPG_NormalGL.jpg")); steel.EnableKeyword("_NORMALMAP"); steel.SetFloat("_BumpScale", 1.0f);
        Material steelWall = M("MAT_HN_SteelWall", lit); steelWall.SetFloat("_Metallic", 0.2f); AssetDatabase.SaveAssetIfDirty(steelWall);
        Material sticker = M("MAT_HN_Sticker", lit);
        Material tapeM = M("MAT_HN_TapeStripe", lit); Transparent(tapeM, false);
        tapeM.SetTexture("_BaseMap", tape); tapeM.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/Tape001_1K-JPG_NormalGL.jpg")); tapeM.EnableKeyword("_NORMALMAP");
        Material clear = M("MAT_HN_TapeClear", lit); Transparent(clear, true);
        Material stain = M("MAT_HN_Stain", lit); Transparent(stain, false); stain.SetTexture("_BaseMap", stains[0]);
        // 광택 없음: 하이라이트를 끄고 거칠기 최대. 환경 반사는 끄지 않는다(끄면 URP 가 장면 밝기와 무관한 상수 환경색을 더해 어두운 장면에서 하얗게 뜸)
        stain.SetFloat("_SpecularHighlights", 0f); stain.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); stain.SetFloat("_EnvironmentReflections", 1f); stain.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); stain.SetFloat("_Smoothness", 0f);
        var bagTex = TrashBagTextures(); var bagMesh = TrashBagMesh();
        Material bagBlack = M("MAT_HN_BagBlack", lit), bagWhite = M("MAT_HN_BagWhite", lit), bagClear = M("MAT_HN_BagClear", lit);
        foreach (var m in new[] { bagBlack, bagWhite, bagClear })
        {
            m.SetTexture("_BaseMap", m == bagBlack ? bagTex[0] : bagTex[1]);
            m.SetTexture("_BumpMap", bagTex[2]); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", bagTex[3]); m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", 1f); m.EnableKeyword("_METALLICSPECGLOSSMAP");
        }
        // 반투명: 앞면만 + 깊이 쓰기(안쪽 면이 뒤섞여 보이지 않게), 하이라이트는 불투명도와 상관없이 유지(preserve specular)
        Transparent(bagClear, true); bagClear.SetFloat("_Cull", 2f); bagClear.SetFloat("_ZWrite", 1f);
        bagClear.SetShaderPassEnabled("ShadowCaster", true);
        // 접지 그림자: 가운데가 진하고 바깥으로 사라지는 검은 반투명(조명과 무관)
        var shTex = SaveTex("HN_ContactShadow", 64, (x, y) => { float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 1f, x)); return a; }, true);
        Material shadow = M("MAT_HN_ContactShadow", Shader.Find("Universal Render Pipeline/Unlit")); Transparent(shadow, false); shadow.SetFloat("_Cull", 2f); shadow.renderQueue = 2990; shadow.SetTexture("_BaseMap", shTex); shadow.SetColor("_BaseColor", new Color(0, 0, 0, 0.7f));
        AssetDatabase.SaveAssetIfDirty(steel);

        string r = "";
        r += P(HardNegativeKind.Mirror, new[] { mirror, frame }, null);
        r += P(HardNegativeKind.PlasticBag, new[] { bagBlack, bagWhite, bagClear, shadow }, null, bagMesh);
        r += P(HardNegativeKind.ClearSheet, new[] { plastic }, null);
        r += P(HardNegativeKind.GlassPlate, new[] { glassTop, glassEdge }, null);
        r += P(HardNegativeKind.SteelTray, new[] { steel, steelWall }, null);
        r += P(HardNegativeKind.Sticker, new[] { sticker, tapeM, clear }, null);
        r += P(HardNegativeKind.LightPatch, new Material[0], cookies);
        r += P(HardNegativeKind.DryStain, new[] { stain }, stains);
        foreach (var m in new[] { mirror, frame, plastic, glassTop, glassEdge, steel, sticker, tapeM, clear, stain, bagBlack, bagWhite, bagClear, shadow }) AssetDatabase.SaveAssetIfDirty(m);
        return r;
    }

    // ── Poly Haven trashbag (CC0): 4K 원본(git 제외) → 2K 사본, FBX → 바닥 y=0 미터 단위 메시 ──
    const string BagDir = "Assets/Lookdev/ThirdParty/PolyHaven/trashbag", BagTex2K = BagDir + "/textures2k";

    static Texture2D[] TrashBagTextures()
    {
        Directory.CreateDirectory(BagTex2K);
        string pd = BagTex2K + "/trashbag_diff_2k.jpg", pn = BagTex2K + "/trashbag_neutral_2k.jpg", pb = BagTex2K + "/trashbag_nor_gl_2k.png", pr = BagTex2K + "/trashbag_metalsmooth_2k.png";
        if (!File.Exists(pd) || !File.Exists(pn) || !File.Exists(pb) || !File.Exists(pr))
        {
            foreach (var n in new[] { "nor_gl", "rough" })
            {
                var imp = (TextureImporter)AssetImporter.GetAtPath(BagDir + "/textures/trashbag_" + n + "_4k.exr");
                imp.textureType = TextureImporterType.Default; imp.sRGBTexture = false; imp.maxTextureSize = 4096; imp.textureCompression = TextureImporterCompression.Uncompressed; imp.SaveAndReimport();
            }
            var diff = Raw(BagDir + "/textures/trashbag_diff_4k.jpg");
            var d = Down(diff, true); File.WriteAllBytes(pd, d.EncodeToJPG(92));
            // 흰색·반투명용 무채색 무늬: 검은 봉투 색 대신 밝기 변화만 남김(비치는 포장지 무늬 포함)
            var px = d.GetPixels(); for (int i = 0; i < px.Length; i++) { float l = Mathf.Clamp01(px[i].grayscale / 0.3f); float g = Mathf.Lerp(0.86f, 1f, l); px[i] = new Color(g, g, g, 1f); }
            d.SetPixels(px); File.WriteAllBytes(pn, d.EncodeToJPG(92));
            File.WriteAllBytes(pb, Down(AssetDatabase.LoadAssetAtPath<Texture2D>(BagDir + "/textures/trashbag_nor_gl_4k.exr"), false).EncodeToPNG());
            var ro = Down(AssetDatabase.LoadAssetAtPath<Texture2D>(BagDir + "/textures/trashbag_rough_4k.exr"), false); px = ro.GetPixels();
            for (int i = 0; i < px.Length; i++) px[i] = new Color(0, 0, 0, 1f - px[i].r);
            var rs = new Texture2D(ro.width, ro.height, TextureFormat.RGBA32, false, true); rs.SetPixels(px); File.WriteAllBytes(pr, rs.EncodeToPNG());
            AssetDatabase.Refresh();
            SetNormal(pb);
            var ir = (TextureImporter)AssetImporter.GetAtPath(pr); ir.sRGBTexture = false; ir.alphaIsTransparency = false; ir.SaveAndReimport();
        }
        return new[] { pd, pn, pb, pr }.Select(p => AssetDatabase.LoadAssetAtPath<Texture2D>(p)).ToArray();
    }

    static Texture2D Down(Texture src, bool srgb)
    {
        var rt = RenderTexture.GetTemporary(2048, 2048, 0, RenderTextureFormat.ARGB32, srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
        Graphics.Blit(src, rt); var t = new Texture2D(2048, 2048, TextureFormat.RGBA32, false, !srgb);
        var act = RenderTexture.active; RenderTexture.active = rt; t.ReadPixels(new Rect(0, 0, 2048, 2048), 0, 0); t.Apply(); RenderTexture.active = act; RenderTexture.ReleaseTemporary(rt); return t;
    }

    static Mesh TrashBagMesh()
    {
        var mf = AssetDatabase.LoadAssetAtPath<GameObject>(BagDir + "/trashbag_4k.fbx").GetComponentInChildren<MeshFilter>();
        var src = mf.sharedMesh; var l2w = mf.transform.localToWorldMatrix; var v = src.vertices; var n = src.normals;
        Vector3 lo = Vector3.one * 1e9f, hi = -lo;
        for (int i = 0; i < v.Length; i++) { v[i] = l2w.MultiplyPoint3x4(v[i]); n[i] = l2w.MultiplyVector(n[i]).normalized; lo = Vector3.Min(lo, v[i]); hi = Vector3.Max(hi, v[i]); }
        for (int i = 0; i < v.Length; i++) v[i] -= new Vector3((lo.x + hi.x) / 2, lo.y, (lo.z + hi.z) / 2);
        string p = MeshDir + "/HN_TrashBagSource.asset"; var m = AssetDatabase.LoadAssetAtPath<Mesh>(p); bool isNew = m == null; if (isNew) m = new Mesh(); else m.Clear();
        var tri = src.triangles; if (l2w.determinant < 0) for (int i = 0; i < tri.Length; i += 3) { int x = tri[i]; tri[i] = tri[i + 1]; tri[i + 1] = x; }
        m.name = "HN_TrashBagSource"; m.vertices = v; m.normals = n; m.uv = src.uv; m.triangles = tri; m.RecalculateTangents(); m.RecalculateBounds();
        if (isNew) AssetDatabase.CreateAsset(m, p); else { EditorUtility.SetDirty(m); AssetDatabase.SaveAssetIfDirty(m); }
        Debug.Log("[T5] trashbag " + m.bounds.size.ToString("F3") + " v" + m.vertexCount);
        return m;
    }

    static string P(HardNegativeKind k, Material[] mats, Texture2D[] tex, Mesh mesh = null)
    {
        var go = new GameObject("HN_" + k);
        var h = go.AddComponent<HardNegativeObject>(); h.kind = k; h.materials = mats; h.textures = tex; h.meshes = mesh != null ? new[] { mesh } : null;
        // 편집기에서 보이도록 기본 형상 저장(실행 중에는 Build 가 새로 만든다)
        h.Build(1, false);
        var mf = go.GetComponent<MeshFilter>(); string info = "(light)";
        if (mf != null)
        {
            string mp = $"{MeshDir}/HN_{k}.asset"; var copy = Object.Instantiate(mf.sharedMesh); copy.name = "HN_" + k;
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
            if (old != null) { EditorUtility.CopySerialized(copy, old); copy = old; AssetDatabase.SaveAssetIfDirty(old); } else AssetDatabase.CreateAsset(copy, mp);
            mf.sharedMesh = copy; info = $"({copy.vertexCount}v, r{h.Radius:F2}, h{h.Height * 100:F1}cm)";
            var sh = go.transform.Find(HardNegativeObject.ShadowName); if (sh != null) Object.DestroyImmediate(sh.gameObject);   // 실행 중 Build 가 다시 만든다
            go.GetComponent<MeshRenderer>().sharedMaterials = k == HardNegativeKind.PlasticBag ? new[] { mats[0], mats[0] }.Take(mf.sharedMesh.subMeshCount).ToArray() : mats.Length > mf.sharedMesh.subMeshCount ? new[] { mats[0] } : mats;
        }
        PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/HN_{k}.prefab");
        Object.DestroyImmediate(go);
        return k + info + " ";
    }

    static Material M(string name, Shader s)
    {
        string p = $"{MatDir}/{name}.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (m == null) { m = new Material(s); AssetDatabase.CreateAsset(m, p); }
        m.shader = s; EditorUtility.SetDirty(m); return m;
    }

    static void Transparent(Material m, bool preserveSpecular)
    {
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.SetFloat("_BlendModePreserveSpecular", preserveSpecular ? 1f : 0f);
        m.SetFloat("_SrcBlend", preserveSpecular ? 1f : 5f); m.SetFloat("_DstBlend", 10f); m.SetFloat("_SrcBlendAlpha", 1f); m.SetFloat("_DstBlendAlpha", 10f);
        m.SetFloat("_ZWrite", 0f); m.SetFloat("_Cull", 0f); m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = 3000;
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        if (preserveSpecular) m.EnableKeyword("_ALPHAPREMULTIPLY_ON"); else m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.SetShaderPassEnabled("DepthOnly", false); m.SetShaderPassEnabled("ShadowCaster", false);
    }

    static Texture2D SaveTex(string name, int n, System.Func<float, float, float> f, bool alphaOnly) =>
        SaveTex(name, n, (x, y) => { float a = Mathf.Clamp01(f(x, y)); return alphaOnly ? new Color(1, 1, 1, a) : new Color(a, a, a, 1); }, alphaOnly);

    static Texture2D SaveTex(string name, int n, System.Func<float, float, Color> f, bool alphaOnly = true)
    {
        string p = $"{TexDir}/{name}.png"; var t = new Texture2D(n, n, TextureFormat.RGBA32, false); var px = new Color[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) px[y * n + x] = f((x + .5f) / n, (y + .5f) / n);
        t.SetPixels(px); File.WriteAllBytes(p, t.EncodeToPNG()); Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(p); var imp = (TextureImporter)AssetImporter.GetAtPath(p);
        imp.wrapMode = TextureWrapMode.Clamp; imp.alphaIsTransparency = alphaOnly; imp.sRGBTexture = alphaOnly; imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    }

    static float N(float x, float y, float f, float o) => Mathf.PerlinNoise(x * f + o, y * f + o * 1.3f);
    // 커피 자국(불투명): RGB = 농도 배율(안쪽 1 에 가깝고 고리는 0.4 로 진함), 알파 = 윤곽(안쪽도 불투명)
    static Color Stain(float u, float v, int i)
    {
        float x = u * 2 - 1, y = v * 2 - 1, o = i * 37.7f + 5f, ang = Mathf.Atan2(y, x), r = Mathf.Sqrt(x * x + y * y);
        float wob = i % 3 == 1 ? 0.06f : 0.26f, c = Mathf.Cos(ang), sn = Mathf.Sin(ang);
        float edge = 0.72f + wob * (N(c, sn, 1.3f, o) - .5f) * 2f + 0.035f * (N(c, sn, 6f, o + 9) - .5f);
        float d = edge - r;
        if (d < 0) { float drop = N(x, y, 8f, o + 70), da = r < .95f ? Mathf.Clamp01((drop - .8f) * 14f) : 0f; return new Color(.6f, .6f, .6f, da); }
        float ring = Mathf.Exp(-d * d / (2 * 0.06f * 0.06f)), ring2 = 0.4f * Mathf.Exp(-(d - 0.2f) * (d - 0.2f) / (2 * 0.025f * 0.025f)) * N(c, sn, 3f, o + 90);
        float k = Mathf.Clamp01((ring + ring2) * (0.75f + 0.4f * N(c, sn, 2.2f, o + 50)));
        float g = Mathf.Lerp(0.82f + 0.36f * (N(x, y, 4f, o + 20) - 0.5f) + 0.2f * (N(x, y, 15f, o + 33) - 0.5f), 0.38f, k);
        return new Color(g, g, g, Mathf.Clamp01(d / 0.012f));
    }
    static float Cookie(float u, float v, int i)
    {
        float x = u * 2 - 1, y = v * 2 - 1, r = Mathf.Sqrt(x * x + y * y);
        float disc = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.7f, .95f, r));
        switch (i)
        {
            case 0: return disc;                                                                                   // 둥근 빛
            case 1: return Mathf.Abs(x) < .62f && Mathf.Abs(y) < .62f && Mathf.Abs(x) > .05f && Mathf.Abs(y) > .05f ? 1 : 0;   // 창문
            case 2: return Mathf.Abs(x) < .65f && Mathf.Abs(y) < .65f && Mathf.Repeat(y * 6f, 1f) > .4f ? 1 : 0;          // 블라인드
            case 3: return disc * Mathf.Clamp01(1.6f * N(x, y, 4f, 11f) - .25f);                                    // 나뭇잎 그늘
            case 4: { float e = Mathf.Sqrt(x * x * 2.6f + y * y); return Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.6f, .85f, e)); }  // 타원
            default: return Mathf.Clamp01(1f - Mathf.Abs(r - .55f) / .12f) + .35f * disc * N(x, y, 7f, 40f);          // 고리
        }
    }

    static Texture2D Raw(string p) { var t = new Texture2D(2, 2); t.LoadImage(File.ReadAllBytes(p)); return t; }
    static Texture2D SaveTapeRgba()
    {
        var c = Raw(TexDir + "/Tape001_1K-JPG_Color.jpg"); var o = Raw(TexDir + "/Tape001_1K-JPG_Opacity.jpg"); var px = c.GetPixels(); var op = o.GetPixels();
        var t = new Texture2D(c.width, c.height, TextureFormat.RGBA32, false); for (int i = 0; i < px.Length; i++) px[i].a = op[i].r; t.SetPixels(px);
        string p = TexDir + "/HN_Tape001_RGBA.png"; File.WriteAllBytes(p, t.EncodeToPNG()); AssetDatabase.ImportAsset(p); return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    }
    static Texture2D SaveMetalSmoothness()
    {
        var r = Raw(TexDir + "/Metal009_1K-JPG_Roughness.jpg"); var px = r.GetPixels(); for (int i = 0; i < px.Length; i++) px[i] = new Color(1, 1, 1, 1f - px[i].r);
        var t = new Texture2D(r.width, r.height, TextureFormat.RGBA32, false); t.SetPixels(px);
        string p = TexDir + "/HN_Metal009_MetallicSmoothness.png"; File.WriteAllBytes(p, t.EncodeToPNG()); AssetDatabase.ImportAsset(p);
        var imp = (TextureImporter)AssetImporter.GetAtPath(p); imp.sRGBTexture = false; imp.alphaIsTransparency = false; imp.SaveAndReimport(); return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    }
    static void SetNormal(string p)
    {
        AssetDatabase.ImportAsset(p); var imp = (TextureImporter)AssetImporter.GetAtPath(p); if (imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; imp.SaveAndReimport(); }
    }
}
