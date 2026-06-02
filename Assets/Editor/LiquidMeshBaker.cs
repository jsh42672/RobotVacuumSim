using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// MCBlob → FreezeMesh → 순수 지오메트리 프리팹 저장.
/// 머티리얼 없음. 나중에 런타임/배치에서 머티리얼만 교체.
///
/// 저장 구조:
///   Assets/Prefabs/Liquid/Baked/Meshes/   ← .mesh 에셋
///   Assets/Prefabs/Liquid/Baked/          ← 지오메트리 전용 프리팹
/// </summary>
public static class LiquidMeshBaker
{
    const string BakedFolder   = "Assets/Prefabs/Liquid/Baked";
    const string MeshFolder    = "Assets/Prefabs/Liquid/Baked/Meshes";
    const string WaterMatPath  = "Assets/MetaballLiquid/Runtime/Materials/Liquid_Milk_Opaque.mat";

    // 두께 조절
    const float BakeThickness  = 0.025f;   // MCBlob domain Y
    const float BakeScaleY     = 0.045f;   // Transform Y 스케일
    const float FloorSinkRatio = 0.5f;     // 메시 높이의 몇 %를 바닥에 묻을지 (0.5 = 절반)

    // worldSize: (0.34, 0.30) = 원래 (3.4, 3.0)의 10%
    static readonly Vector2 WorldSize = new Vector2(0.34f, 0.30f);

    static readonly BakeVariant[] Variants =
    {
        new("Tiny_Drip",       0, 9201,  1, 0.060f, new Vector2(0.20f, 0.20f), 0.040f),
        new("Small_Round",     1, 5573,  4, 0.048f, new Vector2(0.28f, 0.25f), 0.058f),
        new("Thin_Trail",      2, 3381,  3, 0.042f, new Vector2(0.78f, 0.12f), 0.055f),
        new("Oval_Irregular",  6, 7742,  5, 0.055f, new Vector2(0.50f, 0.32f), 0.085f),
        new("Dense_Compact",   5, 4419,  6, 0.058f, new Vector2(0.38f, 0.35f), 0.080f),
        new("Surface_Film",    7, 8831,  5, 0.052f, new Vector2(0.45f, 0.38f), 0.078f),
        new("Wide_Streak",     2, 6617,  6, 0.058f, new Vector2(0.88f, 0.22f), 0.105f),
        new("Branched_Puddle", 3, 2295,  8, 0.055f, new Vector2(0.55f, 0.48f), 0.100f),
        new("Two_Clusters",    4, 1183,  6, 0.052f, new Vector2(0.70f, 0.55f), 0.110f),
        new("Drops_Far_Apart", 4, 8844,  4, 0.048f, new Vector2(0.88f, 0.65f), 0.120f),
        new("Six_Splats",      9, 5529, 12, 0.040f, new Vector2(0.75f, 0.70f), 0.130f),
        new("Impact_Scatter",  8, 3367,  9, 0.045f, new Vector2(0.65f, 0.60f), 0.115f),
    };

    // ── 메뉴 ──────────────────────────────────────────────────────

    [MenuItem("RobotVacuumSim/Liquid/Bake/Bake All 12 Shapes")]
    static void BakeAll()
    {
        var variant = FindOrCreateVariant(out bool isTemp);

        EnsureFolders();
        int count = 0;

        foreach (var v in Variants)
        {
            EditorUtility.DisplayProgressBar("Baking Liquid Meshes", v.name, (float)count / Variants.Length);

            Mesh mesh = BakeMeshFromVariant(variant, v);
            if (mesh == null) { Debug.LogWarning($"[Baker] 메시 생성 실패: {v.name}"); continue; }

            // .mesh 에셋 저장
            string meshPath = $"{MeshFolder}/LiquidMesh_{v.name}.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(meshPath) != null)
                AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(mesh, meshPath);

            // 지오메트리 전용 프리팹 저장 (머티리얼 없음)
            var savedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            SavePrefab(savedMesh, v.name, v.scaleXZ);
            count++;
        }

        EditorUtility.ClearProgressBar();

        if (isTemp) Object.DestroyImmediate(variant.gameObject);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[Baker] 완료 — {count}/{Variants.Length}개 프리팹 → {BakedFolder}");
    }

    [MenuItem("RobotVacuumSim/Liquid/Bake/Bake Current Shape")]
    static void BakeCurrent()
    {
        var variant = FindOrCreateVariant(out bool isTemp);

        EnsureFolders();

        Mesh src = ExtractMesh(variant.gameObject);
        if (src == null) { Debug.LogError("[Baker] MeshFilter에 메시 없음."); return; }

        Mesh copy = Object.Instantiate(src);
        string shapeName = $"Custom_{System.DateTime.Now:HHmmss}";
        copy.name = $"LiquidMesh_{shapeName}";

        string meshPath = $"{MeshFolder}/{copy.name}.asset";
        AssetDatabase.CreateAsset(copy, meshPath);
        var savedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        SavePrefab(savedMesh, shapeName, variant.transform.localScale.x);

        if (isTemp) Object.DestroyImmediate(variant.gameObject);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[Baker] 현재 형태 저장됨: {shapeName}");
    }

    // ── 핵심 로직 ─────────────────────────────────────────────────

    static Mesh BakeMeshFromVariant(MetaballLiquidVariant variant, BakeVariant v)
    {
        Undo.RecordObject(variant.gameObject, "Bake Liquid Shape");
        Undo.RecordObject(variant.transform,  "Bake Liquid Transform");

        // 형태 적용 (두께는 BakeThickness로 납작하게)
        variant.ConfigureShapeOnly(
            (MetaballLiquidVariant.ShapePreset)v.presetIndex,
            v.seed, v.sourceCount, v.footprint,
            v.sourceRadius, WorldSize, BakeThickness);

        // Transform: XZ 형태 크기, Y는 납작하게 (메시 생성에 영향)
        variant.transform.localScale = new Vector3(v.scaleXZ, BakeScaleY, v.scaleXZ);

        // MCBlob 강제 재빌드
        var blob = variant.GetComponent<MCBlob>();
        blob?.RefreshBlobSources();

        // 메시 추출 및 복사
        Mesh src = ExtractMesh(variant.gameObject);
        if (src == null) return null;

        Mesh copy = Object.Instantiate(src);
        copy.name = $"LiquidMesh_{v.name}";

        // Transform 스케일을 버텍스에 직접 굽기 → 프리팹은 scale(1,1,1)로 저장
        BakeTransformIntoMesh(copy, variant.transform.localScale);

        return copy;
    }

    /// <summary>
    /// Transform 스케일을 버텍스 좌표에 직접 적용하고 바닥(y=0)에 밀착.
    /// 프리팹의 Transform은 (1,1,1)로 유지.
    /// </summary>
    static void BakeTransformIntoMesh(Mesh mesh, Vector3 scale)
    {
        Vector3[] verts = mesh.vertices;

        // 스케일 적용
        for (int i = 0; i < verts.Length; i++)
            verts[i] = Vector3.Scale(verts[i], scale);

        // 최저점을 y=0으로 밀착
        float minY = float.MaxValue;
        foreach (var v in verts) if (v.y < minY) minY = v.y;
        for (int i = 0; i < verts.Length; i++) verts[i].y -= minY;

        mesh.vertices = verts;
        // 노멀 재계산 안 함 — 원래 메타볼 곡면 노멀 보존해야 Fresnel 엣지 효과 작동
        mesh.RecalculateBounds();
    }

    static void SavePrefab(Mesh mesh, string shapeName, float scaleXZ)
    {
        // 메시 높이의 절반만큼 바닥에 묻히기
        float meshHeight = mesh.bounds.size.y;
        float sinkY      = -meshHeight * FloorSinkRatio;

        var go = new GameObject($"Liquid_{shapeName}");
        go.tag = "Liquid";
        go.transform.position = new Vector3(0f, sinkY, 0f);

        // Water 머티리얼 자동 적용
        var waterMat = AssetDatabase.LoadAssetAtPath<Material>(WaterMatPath);

        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;

        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial       = waterMat; // Liquid_Milk_Opaque (물 기본값)
        mr.shadowCastingMode    = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows       = false;
        mr.lightProbeUsage      = UnityEngine.Rendering.LightProbeUsage.Off;
        mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

        // 충돌용 MeshCollider
        var mc = go.AddComponent<MeshCollider>();
        mc.sharedMesh = mesh;
        mc.isTrigger  = true;

        // 조명 자동 반응 컴포넌트
        go.AddComponent<LiquidLightingSync>();

        string path = $"{BakedFolder}/Liquid_{shapeName}.prefab";
        PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        Debug.Log($"[Baker] 저장: {path}");
    }

    static Mesh ExtractMesh(GameObject go)
    {
        var mf = go.GetComponent<MeshFilter>();
        if (mf == null) return null;
        return mf.sharedMesh ?? mf.mesh;
    }

    // 씬에서 찾거나 없으면 임시 생성. 반환값이 새로 만든 것이면 out isTemp=true.
    static MetaballLiquidVariant FindOrCreateVariant(out bool isTemp)
    {
        var v = Object.FindAnyObjectByType<MetaballLiquidVariant>();
        if (v != null) { isTemp = false; return v; }

        Debug.Log("[Baker] MetaballLiquidVariant 없음 → 임시 생성");
        var go = new GameObject("__BakerTemp_LiquidVariant__");
        // RequireComponent로 MCBlob, MeshRenderer 자동 추가됨
        v = go.AddComponent<MetaballLiquidVariant>();
        isTemp = true;
        return v;
    }

    static void EnsureFolders()
    {
        EnsureFolder("Assets/Prefabs");
        EnsureFolder("Assets/Prefabs/Liquid");
        EnsureFolder(BakedFolder);
        EnsureFolder(MeshFolder);
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path)?.Replace('\\', '/') ?? "Assets";
        string child  = Path.GetFileName(path);
        AssetDatabase.CreateFolder(parent, child);
    }

    readonly struct BakeVariant
    {
        public readonly string  name;
        public readonly int     presetIndex;
        public readonly int     seed;
        public readonly int     sourceCount;
        public readonly float   sourceRadius;
        public readonly Vector2 footprint;
        public readonly float   scaleXZ;

        public BakeVariant(string name, int presetIndex, int seed,
            int sourceCount, float sourceRadius, Vector2 footprint, float scaleXZ)
        {
            this.name         = name;
            this.presetIndex  = presetIndex;
            this.seed         = seed;
            this.sourceCount  = sourceCount;
            this.sourceRadius = sourceRadius;
            this.footprint    = footprint;
            this.scaleXZ      = scaleXZ;
        }
    }
}
