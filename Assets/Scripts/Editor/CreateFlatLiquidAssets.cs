using UnityEngine;
using UnityEditor;

/// <summary>
/// 플랫 액체 룩뎁 프리팹 생성 메뉴.
/// Tools > Liquid > Create Flat Liquid Lookdev
/// </summary>
public static class CreateFlatLiquidAssets
{
    const string ShaderName  = "Custom/FlatLiquidSurface";
    const string MaskPath0   = "Assets/Textures/LiquidMasks/mask_000.png";
    const string MaskPath1   = "Assets/Textures/LiquidMasks/mask_001.png";
    const string MatPath     = "Assets/Materials/Liquid/FlatLiquidSurface_Water.mat";
    const string PrefabPath  = "Assets/Prefabs/Liquid/FlatLiquid_Water_Lookdev.prefab";

    [MenuItem("Tools/Liquid/Create Flat Liquid Lookdev")]
    static void CreateLookdev()
    {
        // ── 셰이더 확인 ──────────────────────────────────────────────────
        Shader shader = Shader.Find(ShaderName);
        if (shader == null)
        {
            EditorUtility.DisplayDialog("오류",
                $"셰이더를 찾을 수 없습니다: {ShaderName}\n" +
                "AssetDatabase.Refresh 후 다시 시도하세요.", "확인");
            return;
        }

        // ── 마스크 로드 ──────────────────────────────────────────────────
        var mask0 = AssetDatabase.LoadAssetAtPath<Texture2D>(MaskPath0);
        if (mask0 == null)
        {
            Debug.LogError($"[FlatLiquid] 마스크 로드 실패: {MaskPath0}");
            return;
        }

        // ── 머티리얼 디렉터리 ────────────────────────────────────────────
        string matDir = System.IO.Path.GetDirectoryName(MatPath);
        if (!AssetDatabase.IsValidFolder(matDir))
        {
            System.IO.Directory.CreateDirectory(matDir);
            AssetDatabase.Refresh();
        }

        // ── 머티리얼 ─────────────────────────────────────────────────────
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (mat == null)
        {
            mat = new Material(shader) { name = "FlatLiquidSurface_Water" };
            AssetDatabase.CreateAsset(mat, MatPath);
        }
        else
        {
            mat.shader = shader;
        }

        mat.SetTexture("_MaskTex", mask0);
        mat.SetColor("_LiquidColor",      new Color(0.85f, 0.90f, 1.00f, 1.0f));
        mat.SetFloat("_DarkenAmount",     0.65f);
        mat.SetFloat("_Opacity",          0.92f);
        mat.SetFloat("_NormalStrength",   0.08f);
        mat.SetFloat("_Smoothness",       0.93f);
        mat.SetFloat("_SpecularStrength", 1.2f);
        mat.SetFloat("_EdgeFade",         0.12f);
        mat.SetFloat("_EdgeHighlight",    0.20f);
        mat.SetFloat("_EdgeWidth",        0.012f);
        mat.SetFloat("_UseMaskTex",       1f);
        mat.SetFloat("_DebugOpaqueOnly",  0f);
        EditorUtility.SetDirty(mat);

        // ── Quad GameObject ──────────────────────────────────────────────
        string prefabDir = System.IO.Path.GetDirectoryName(PrefabPath);
        if (!AssetDatabase.IsValidFolder(prefabDir))
        {
            System.IO.Directory.CreateDirectory(prefabDir);
            AssetDatabase.Refresh();
        }

        // 씬에 임시 Quad 생성
        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "FlatLiquid_Water_Lookdev";

        // tag
        try { quad.tag = "Liquid"; } catch { }

        // 수평 배치 (Quad XY → XZ, 앞면(노멀)이 위를 향하도록 -90°)
        quad.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
        quad.transform.localScale = new Vector3(0.3f, 1f, 0.3f);

        // 머티리얼 적용
        var mr = quad.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;

        // FlatLiquidController 추가
        var ctrl = quad.AddComponent<FlatLiquidController>();
        ctrl.liquidType = FlatLiquidController.LiquidType.Water;

        var mask1 = AssetDatabase.LoadAssetAtPath<Texture2D>(MaskPath1);
        ctrl.maskTextures = mask1 != null
            ? new Texture2D[] { mask0, mask1 }
            : new Texture2D[] { mask0 };

        // 프리팹 저장
        bool success;
        PrefabUtility.SaveAsPrefabAssetAndConnect(quad, PrefabPath, InteractionMode.AutomatedAction, out success);
        if (!success)
            Debug.LogError($"[FlatLiquid] 프리팹 저장 실패: {PrefabPath}");

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Selection.activeGameObject = quad;
        Debug.Log($"[FlatLiquid] 룩뎁 프리팹 생성 완료: {PrefabPath}  shader={shader.name}");
        EditorUtility.DisplayDialog("완료",
            $"프리팹 생성: {PrefabPath}\n씬에 Quad가 선택되어 있습니다.", "확인");
    }

    [MenuItem("Tools/Liquid/Refresh Flat Liquid Assets")]
    static void RefreshAssets()
    {
        AssetDatabase.Refresh();
        Debug.Log("[FlatLiquid] AssetDatabase.Refresh 완료");
    }
}
