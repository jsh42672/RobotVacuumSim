using System.IO;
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
        var stains = new Texture2D[6]; for (int i = 0; i < stains.Length; i++) stains[i] = SaveTex($"HN_Stain_{i}", 256, (x, y) => Stain(x, y, i), true);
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
        AssetDatabase.SaveAssetIfDirty(steel);

        string r = "";
        r += P(HardNegativeKind.Mirror, new[] { mirror, frame }, null);
        r += P(HardNegativeKind.PlasticBag, new[] { plastic }, null);
        r += P(HardNegativeKind.ClearSheet, new[] { plastic }, null);
        r += P(HardNegativeKind.GlassPlate, new[] { glassTop, glassEdge }, null);
        r += P(HardNegativeKind.SteelTray, new[] { steel, steelWall }, null);
        r += P(HardNegativeKind.Sticker, new[] { sticker, tapeM, clear }, null);
        r += P(HardNegativeKind.LightPatch, new Material[0], cookies);
        r += P(HardNegativeKind.DryStain, new[] { stain }, stains);
        foreach (var m in new[] { mirror, frame, plastic, glassTop, glassEdge, steel, sticker, tapeM, clear, stain }) AssetDatabase.SaveAssetIfDirty(m);
        return r;
    }

    static string P(HardNegativeKind k, Material[] mats, Texture2D[] tex)
    {
        var go = new GameObject("HN_" + k);
        var h = go.AddComponent<HardNegativeObject>(); h.kind = k; h.materials = mats; h.textures = tex;
        // 편집기에서 보이도록 기본 형상 저장(실행 중에는 Build 가 새로 만든다)
        h.Build(1, false);
        var mf = go.GetComponent<MeshFilter>(); string info = "(light)";
        if (mf != null)
        {
            string mp = $"{MeshDir}/HN_{k}.asset"; var copy = Object.Instantiate(mf.sharedMesh); copy.name = "HN_" + k;
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
            if (old != null) { EditorUtility.CopySerialized(copy, old); copy = old; AssetDatabase.SaveAssetIfDirty(old); } else AssetDatabase.CreateAsset(copy, mp);
            mf.sharedMesh = copy; info = $"({copy.vertexCount}v, r{h.Radius:F2}, h{h.Height * 100:F1}cm)";
            go.GetComponent<MeshRenderer>().sharedMaterials = mats.Length > mf.sharedMesh.subMeshCount ? new[] { mats[0] } : mats;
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

    static Texture2D SaveTex(string name, int n, System.Func<float, float, float> f, bool alphaOnly)
    {
        string p = $"{TexDir}/{name}.png"; var t = new Texture2D(n, n, TextureFormat.RGBA32, false); var px = new Color[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { float a = Mathf.Clamp01(f((x + .5f) / n, (y + .5f) / n)); px[y * n + x] = alphaOnly ? new Color(1, 1, 1, a) : new Color(a, a, a, 1); }
        t.SetPixels(px); File.WriteAllBytes(p, t.EncodeToPNG()); Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(p); var imp = (TextureImporter)AssetImporter.GetAtPath(p);
        imp.wrapMode = TextureWrapMode.Clamp; imp.alphaIsTransparency = alphaOnly; imp.sRGBTexture = alphaOnly; imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    }

    static float N(float x, float y, float f, float o) => Mathf.PerlinNoise(x * f + o, y * f + o * 1.3f);
    static float Stain(float u, float v, int i)
    {
        float x = u * 2 - 1, y = v * 2 - 1, o = i * 37.7f + 5f, ang = Mathf.Atan2(y, x), r = Mathf.Sqrt(x * x + y * y);
        float edge = 0.55f + 0.28f * (N(Mathf.Cos(ang), Mathf.Sin(ang), 1.3f, o) - .5f) * 2f + 0.06f * (N(Mathf.Cos(ang), Mathf.Sin(ang), 6f, o + 9) - .5f);
        float d = edge - r; if (d < 0) { float drop = N(x, y, 9f, o + 70); return r < .95f && drop > .83f ? (drop - .83f) * 4f : 0f; }
        float ring = Mathf.Exp(-d * d / (2 * 0.028f * 0.028f)), inside = 0.45f + 0.5f * N(x, y, 5f, o + 20) * N(x, y, 13f, o + 33);
        float soft = Mathf.Clamp01(d / 0.015f);
        return soft * (i % 3 == 1 ? inside * 1.5f + 0.25f * ring : inside * .7f + 0.75f * ring * (0.5f + N(x, y, 4f, o + 50)));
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
