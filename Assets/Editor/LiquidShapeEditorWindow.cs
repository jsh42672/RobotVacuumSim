using System.IO;
using UnityEditor;
using UnityEngine;

public sealed class LiquidShapeEditorWindow : EditorWindow
{
    // ── 대표 프리셋 12종 ─────────────────────────────────────
    // VariantDef(name, presetIndex, seed, sourceCount, radius, footprint, scaleXZ)
    // scaleXZ: Transform XZ 스케일 → 실제 월드 크기 결정
    //   작은 방울: 0.4-0.6  /  중간: 0.7-1.0  /  큰/분리형: 1.0-1.4
    static readonly VariantDef[] Variants = new[]
    {
        // ─ 작은 형태 ─
        new VariantDef("Tiny_Drip",          0, 9201, 1, 0.060f, new Vector2(0.20f,0.20f), 0.40f), // SingleBlob - 작은 물방울 하나
        new VariantDef("Small_Round",        1, 5573, 4, 0.048f, new Vector2(0.28f,0.25f), 0.58f), // CompactPuddle - 작고 동그란 웅덩이
        new VariantDef("Thin_Trail",         2, 3381, 3, 0.042f, new Vector2(0.78f,0.12f), 0.55f), // LongStreak - 얇고 짧은 줄기

        // ─ 중간 형태 ─
        new VariantDef("Oval_Irregular",     6, 7742, 5, 0.055f, new Vector2(0.50f,0.32f), 0.85f), // RandomOvalPuddle - 불규칙 타원
        new VariantDef("Dense_Compact",      5, 4419, 6, 0.058f, new Vector2(0.38f,0.35f), 0.80f), // DensePuddle - 밀집된 중간 크기
        new VariantDef("Surface_Film",       7, 8831, 5, 0.052f, new Vector2(0.45f,0.38f), 0.78f), // SurfaceTensionPuddle - 표면장력형 얇은 막

        // ─ 큰/특징적 형태 ─
        new VariantDef("Wide_Streak",        2, 6617, 6, 0.058f, new Vector2(0.88f,0.22f), 1.05f), // LongStreak - 길고 넓은 줄기
        new VariantDef("Branched_Puddle",    3, 2295, 8, 0.055f, new Vector2(0.55f,0.48f), 1.00f), // BranchingPuddle - 가지형

        // ─ 분리/산개형 ─
        new VariantDef("Two_Clusters",       4, 1183, 6, 0.052f, new Vector2(0.70f,0.55f), 1.10f), // SplitDrops - 두 덩어리 (적당히 분리)
        new VariantDef("Drops_Far_Apart",    4, 8844, 4, 0.048f, new Vector2(0.88f,0.65f), 1.20f), // SplitDrops 넓은 footprint - 멀리 떨어진 방울들
        new VariantDef("Six_Splats",         9, 5529, 12, 0.040f, new Vector2(0.75f,0.70f), 1.30f), // SixSmallImpactSplats - 6개 소형 산개
        new VariantDef("Impact_Scatter",     8, 3367, 9, 0.045f, new Vector2(0.65f,0.60f), 1.15f), // RandomImpactSplat - 충격 튐
    };

    // ── EditorWindow 상태 ───────────────────────────────────
    GameObject _target;
    MetaballLiquidVariant _variant;
    int _shapePreset;
    int _seed = 1207;
    int _sourceCount = 6;
    float _sourceRadius = 0.06f;
    float _radiusJitter = 0.16f;
    Vector2 _footprint = new(0.55f, 0.45f);
    Vector2 _worldSize = new(3.4f, 3.0f);
    float _thickness = 0.075f;

    string _prefabFolder = "Assets/Prefabs/LiquidPhotoShapes_v2";
    Vector2 _scroll;

    static readonly string[] PresetNames =
    {
        "SingleBlob", "CompactPuddle", "LongStreak", "BranchingPuddle",
        "SplitDrops", "DensePuddle", "RandomOvalPuddle", "SurfaceTensionPuddle",
        "RandomImpactSplat", "SixSmallImpactSplats"
    };

    [MenuItem("RobotVacuumSim/Liquid/Open Shape Editor")]
    static void Open() => GetWindow<LiquidShapeEditorWindow>("Liquid Shape Editor");

    [MenuItem("RobotVacuumSim/Liquid/Generate All 12 Prefabs")]
    static void GenerateAllPrefabsMenu()
    {
        const string folder = "Assets/Prefabs/LiquidPhotoShapes_v2";
        var variant = FindFirstObjectByType<MetaballLiquidVariant>(FindObjectsInactive.Include);
        if (variant == null) { Debug.LogError("[LiquidShape] No MetaballLiquidVariant in scene."); return; }

        EnsureFolder(folder);
        float originalY = variant.transform.localScale.y;
        foreach (var v in Variants)
        {
            Undo.RecordObject(variant.gameObject, "Apply Liquid Shape");
            variant.ConfigureShapeOnly(
                (MetaballLiquidVariant.ShapePreset)v.presetIndex,
                v.seed, v.sourceCount, v.footprint,
                v.sourceRadius, new Vector2(3.4f, 3.0f), 0.075f);
            Undo.RecordObject(variant.transform, "Apply Liquid Scale");
            variant.transform.localScale = new Vector3(v.scaleXZ, originalY, v.scaleXZ);
            string path = $"{folder}/LiquidShape_{v.name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(variant.gameObject, path);
            Debug.Log($"[LiquidShape] Saved: {path}");
        }
        AssetDatabase.Refresh();
        Debug.Log("[LiquidShape] Done — 12 prefabs in " + folder);
    }

    [MenuItem("RobotVacuumSim/Liquid/Randomize Current Shape")]
    static void RandomizeMenu()
    {
        var variant = FindFirstObjectByType<MetaballLiquidVariant>(FindObjectsInactive.Include);
        if (variant == null) { Debug.LogError("[LiquidShape] No MetaballLiquidVariant in scene."); return; }
        Undo.RecordObject(variant.gameObject, "Randomize Liquid Shape");
        variant.RandomizeSeedAndGenerate();
        Debug.Log("[LiquidShape] Randomized shape.");
    }

    // 대표 형태를 빠르게 적용하는 메뉴
    [MenuItem("RobotVacuumSim/Liquid/Apply Variant/Tiny Drip")]
    static void ApplyTinyDrip() => ApplyByName("Tiny_Drip");
    [MenuItem("RobotVacuumSim/Liquid/Apply Variant/Small Round")]
    static void ApplySmallRound() => ApplyByName("Small_Round");
    [MenuItem("RobotVacuumSim/Liquid/Apply Variant/Thin Trail")]
    static void ApplyThinTrail() => ApplyByName("Thin_Trail");
    [MenuItem("RobotVacuumSim/Liquid/Apply Variant/Wide Streak")]
    static void ApplyWideStreak() => ApplyByName("Wide_Streak");
    [MenuItem("RobotVacuumSim/Liquid/Apply Variant/Oval Irregular")]
    static void ApplyOvalIrregular() => ApplyByName("Oval_Irregular");
    [MenuItem("RobotVacuumSim/Liquid/Apply Variant/Two Clusters")]
    static void ApplyTwoClusters() => ApplyByName("Two_Clusters");
    [MenuItem("RobotVacuumSim/Liquid/Apply Variant/Drops Far Apart")]
    static void ApplyDropsFarApart() => ApplyByName("Drops_Far_Apart");
    [MenuItem("RobotVacuumSim/Liquid/Apply Variant/Six Splats")]
    static void ApplySixSplats() => ApplyByName("Six_Splats");
    [MenuItem("RobotVacuumSim/Liquid/Apply Variant/Branched Puddle")]
    static void ApplyBranchedPuddle() => ApplyByName("Branched_Puddle");
    [MenuItem("RobotVacuumSim/Liquid/Apply Variant/Impact Scatter")]
    static void ApplyImpactScatter() => ApplyByName("Impact_Scatter");

    static void ApplyByName(string name)
    {
        foreach (var v in Variants)
        {
            if (v.name != name) continue;
            var variant = FindFirstObjectByType<MetaballLiquidVariant>(FindObjectsInactive.Include);
            if (variant == null) { Debug.LogError("[LiquidShape] No MetaballLiquidVariant."); return; }
            float origY = variant.transform.localScale.y;
            Undo.RecordObject(variant.gameObject, $"Apply {name}");
            Undo.RecordObject(variant.transform, $"Scale {name}");
            variant.ConfigureShapeOnly(
                (MetaballLiquidVariant.ShapePreset)v.presetIndex,
                v.seed, v.sourceCount, v.footprint,
                v.sourceRadius, new Vector2(3.4f, 3.0f), 0.075f);
            variant.transform.localScale = new Vector3(v.scaleXZ, origY, v.scaleXZ);
            Debug.Log($"[LiquidShape] Applied: {name} (scale {v.scaleXZ})");
            return;
        }
        Debug.LogWarning($"[LiquidShape] Variant '{name}' not found.");
    }

    void OnGUI()
    {
        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        // ── 타겟 ─────────────────────────────────────────
        EditorGUILayout.LabelField("Target Liquid Object", EditorStyles.boldLabel);
        var newTarget = (GameObject)EditorGUILayout.ObjectField(_target, typeof(GameObject), true);
        if (newTarget != _target)
        {
            _target = newTarget;
            _variant = _target != null ? _target.GetComponent<MetaballLiquidVariant>() : null;
            if (_variant != null) PullFromComponent();
        }

        if (_variant == null)
        {
            EditorGUILayout.HelpBox("MetaballLiquidVariant 컴포넌트가 있는 오브젝트를 선택하세요.", MessageType.Info);
            TryAutoFind();
            EditorGUILayout.EndScrollView();
            return;
        }

        EditorGUILayout.Space(6);

        // ── 파라미터 ─────────────────────────────────────
        EditorGUILayout.LabelField("Shape Parameters", EditorStyles.boldLabel);
        _shapePreset  = EditorGUILayout.Popup("Shape Preset", _shapePreset, PresetNames);
        _seed         = EditorGUILayout.IntField("Seed", _seed);
        _sourceCount  = EditorGUILayout.IntSlider("Source Count", _sourceCount, 1, 16);
        _sourceRadius = EditorGUILayout.Slider("Source Radius", _sourceRadius, 0.02f, 0.12f);
        _radiusJitter = EditorGUILayout.Slider("Radius Jitter", _radiusJitter, 0f, 0.45f);
        _footprint    = EditorGUILayout.Vector2Field("Local Footprint (XZ)", _footprint);
        _worldSize    = EditorGUILayout.Vector2Field("Settled World Size", _worldSize);
        _thickness    = EditorGUILayout.Slider("Settled Thickness", _thickness, 0.03f, 0.45f);

        EditorGUILayout.Space(4);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("▶ Apply", GUILayout.Height(30))) ApplyToComponent();
        if (GUILayout.Button("🎲 Randomize Seed", GUILayout.Height(30))) RandomizeSeed();
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(8);

        // ── 대표 프리셋 ───────────────────────────────────
        EditorGUILayout.LabelField("Representative Variants (12)", EditorStyles.boldLabel);
        int col = 0;
        EditorGUILayout.BeginHorizontal();
        foreach (var v in Variants)
        {
            if (col > 0 && col % 3 == 0)
            {
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.BeginHorizontal();
            }
            if (GUILayout.Button(v.name, GUILayout.Height(34)))
                ApplyVariant(v);
            col++;
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(8);

        // ── 프리팹 ────────────────────────────────────────
        EditorGUILayout.LabelField("Prefab Export", EditorStyles.boldLabel);
        _prefabFolder = EditorGUILayout.TextField("Save Folder", _prefabFolder);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("💾 Save Current as Prefab", GUILayout.Height(28)))
            SaveCurrentAsPrefab();
        if (GUILayout.Button("📦 Generate All 12 Prefabs", GUILayout.Height(28)))
            GenerateAllPrefabs();
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.EndScrollView();
    }

    // ── 헬퍼 ────────────────────────────────────────────────

    void TryAutoFind()
    {
        if (GUILayout.Button("Auto-Find Liquid in Scene"))
        {
            var found = FindFirstObjectByType<MetaballLiquidVariant>(FindObjectsInactive.Include);
            if (found != null)
            {
                _target = found.gameObject;
                _variant = found;
                PullFromComponent();
            }
        }
    }

    void PullFromComponent()
    {
        var so = new SerializedObject(_variant);
        _shapePreset  = so.FindProperty("shapePreset").enumValueIndex;
        _seed         = so.FindProperty("seed").intValue;
        _sourceCount  = so.FindProperty("sourceCount").intValue;
        _sourceRadius = so.FindProperty("sourceRadius").floatValue;
        _radiusJitter = so.FindProperty("radiusJitter").floatValue;
        _footprint    = so.FindProperty("localFootprint").vector2Value;
        _worldSize    = so.FindProperty("settledWorldSize").vector2Value;
        _thickness    = so.FindProperty("settledThickness").floatValue;
    }

    void ApplyToComponent()
    {
        if (_variant == null) return;
        Undo.RecordObject(_variant.gameObject, "Apply Liquid Shape");
        _variant.ConfigureShapeOnly(
            (MetaballLiquidVariant.ShapePreset)_shapePreset,
            _seed, _sourceCount, _footprint,
            _sourceRadius, _worldSize, _thickness);
        Debug.Log($"[LiquidShape] Applied: {PresetNames[_shapePreset]} seed={_seed} count={_sourceCount}");
    }

    void RandomizeSeed()
    {
        _seed = Random.Range(1, int.MaxValue);
        ApplyToComponent();
    }

    void ApplyVariant(VariantDef v)
    {
        if (_variant == null) return;
        _shapePreset  = v.presetIndex;
        _seed         = v.seed;
        _sourceCount  = v.sourceCount;
        _sourceRadius = v.sourceRadius;
        _footprint    = v.footprint;
        ApplyToComponent();
        // Y scale은 MetaballLiquidFloorContact가 관리(두께 고정)하므로 XZ만 변경
        float currentY = _target.transform.localScale.y;
        Undo.RecordObject(_target.transform, "Apply Liquid Scale");
        _target.transform.localScale = new Vector3(v.scaleXZ, currentY, v.scaleXZ);
    }

    void SaveCurrentAsPrefab()
    {
        if (_target == null) return;
        EnsureFolder(_prefabFolder);
        string name = $"LiquidShape_{PresetNames[_shapePreset]}_s{_seed}";
        string path = $"{_prefabFolder}/{name}.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(_target, path);
        if (prefab != null)
            Debug.Log($"[LiquidShape] Saved prefab: {path}");
    }

    void GenerateAllPrefabs()
    {
        if (_variant == null) { Debug.LogError("[LiquidShape] No target."); return; }
        EnsureFolder(_prefabFolder);
        foreach (var v in Variants)
        {
            ApplyVariant(v);
            string path = $"{_prefabFolder}/LiquidShape_{v.name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(_target, path);
            Debug.Log($"[LiquidShape] Saved: {path}");
        }
        AssetDatabase.Refresh();
        Debug.Log("[LiquidShape] All 12 prefabs generated.");
    }

    static void EnsureFolder(string folder)
    {
        if (!AssetDatabase.IsValidFolder(folder))
        {
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            string child  = Path.GetFileName(folder);
            AssetDatabase.CreateFolder(parent, child);
        }
    }

    // ── 데이터 클래스 ────────────────────────────────────────
    readonly struct VariantDef
    {
        public readonly string  name;
        public readonly int     presetIndex;
        public readonly int     seed;
        public readonly int     sourceCount;
        public readonly float   sourceRadius;
        public readonly Vector2 footprint;
        public readonly float   scaleXZ; // Transform X=Z scale → 실제 월드 크기

        public VariantDef(string name, int presetIndex, int seed,
            int sourceCount, float sourceRadius, Vector2 footprint, float scaleXZ = 1.0f)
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
