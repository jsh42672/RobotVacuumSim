using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(Solver))]
public class SolverEditor : Editor
{
    private bool showAdvancedSimulation;
    private bool showFloorDetection;
    private bool showRendering;
    private bool showDebug;

    SerializedProperty numParticles;
    SerializedProperty radius;
    SerializedProperty gasConstant;
    SerializedProperty restDensity;
    SerializedProperty mass;
    SerializedProperty density;
    SerializedProperty viscosity;
    SerializedProperty gravity;
    SerializedProperty deltaTime;
    SerializedProperty minBounds;
    SerializedProperty maxBounds;
    SerializedProperty floorY;

    SerializedProperty useTransformAsPuddleCenter;
    SerializedProperty autoDetectFloor;
    SerializedProperty floorMask;
    SerializedProperty floorRayStartHeight;
    SerializedProperty floorRayDistance;
    SerializedProperty floorSurfaceOffset;

    SerializedProperty usePuddlePreset;
    SerializedProperty puddleCenter;
    SerializedProperty puddleRadius;
    SerializedProperty puddleDepth;
    SerializedProperty puddleSpawnJitter;
    SerializedProperty puddleEdgeIrregularity;
    SerializedProperty puddleEllipticity;
    SerializedProperty floorFriction;
    SerializedProperty floorDrag;
    SerializedProperty floorDragHeight;
    SerializedProperty cohesionStrength;
    SerializedProperty maxParticleSpeed;
    SerializedProperty settleAfterSeconds;
    SerializedProperty settleBlendSeconds;
    SerializedProperty settledPressureScale;
    SerializedProperty settledVelocityDrag;
    SerializedProperty radialOutwardDrag;
    SerializedProperty settledFloorDrag;
    SerializedProperty sleepSpeed;
    SerializedProperty floorSleepHeight;
    SerializedProperty settledUpwardSpeedLimit;
    SerializedProperty spreadLimitRadius;
    SerializedProperty spreadLimitStrength;
    SerializedProperty settledSurfaceHeight;
    SerializedProperty surfaceFlattenStrength;
    SerializedProperty clickSpawnSize;
    SerializedProperty clickSpawnHeight;
    SerializedProperty clickDropSpeed;
    SerializedProperty autoFreezeSimulation;
    SerializedProperty freezeAfterSeconds;
    SerializedProperty useFrozenProxyRenderer;
    SerializedProperty frozenProxyRadiusScale;
    SerializedProperty frozenProxyHeightOffset;
    SerializedProperty frozenProxyOpacity;

    SerializedProperty solverShader;
    SerializedProperty renderShader;
    SerializedProperty renderMat;
    SerializedProperty useUniqueRuntimeMaterial;
    SerializedProperty particleMesh;
    SerializedProperty particleRenderSize;
    SerializedProperty sphereMesh;
    SerializedProperty primaryColor;
    SerializedProperty secondaryColor;
    SerializedProperty moveParticles;

    void OnEnable()
    {
        numParticles = serializedObject.FindProperty("numParticles");
        radius = serializedObject.FindProperty("radius");
        gasConstant = serializedObject.FindProperty("gasConstant");
        restDensity = serializedObject.FindProperty("restDensity");
        mass = serializedObject.FindProperty("mass");
        density = serializedObject.FindProperty("density");
        viscosity = serializedObject.FindProperty("viscosity");
        gravity = serializedObject.FindProperty("gravity");
        deltaTime = serializedObject.FindProperty("deltaTime");
        minBounds = serializedObject.FindProperty("minBounds");
        maxBounds = serializedObject.FindProperty("maxBounds");
        floorY = serializedObject.FindProperty("floorY");

        useTransformAsPuddleCenter = serializedObject.FindProperty("useTransformAsPuddleCenter");
        autoDetectFloor = serializedObject.FindProperty("autoDetectFloor");
        floorMask = serializedObject.FindProperty("floorMask");
        floorRayStartHeight = serializedObject.FindProperty("floorRayStartHeight");
        floorRayDistance = serializedObject.FindProperty("floorRayDistance");
        floorSurfaceOffset = serializedObject.FindProperty("floorSurfaceOffset");

        usePuddlePreset = serializedObject.FindProperty("usePuddlePreset");
        puddleCenter = serializedObject.FindProperty("puddleCenter");
        puddleRadius = serializedObject.FindProperty("puddleRadius");
        puddleDepth = serializedObject.FindProperty("puddleDepth");
        puddleSpawnJitter = serializedObject.FindProperty("puddleSpawnJitter");
        puddleEdgeIrregularity = serializedObject.FindProperty("puddleEdgeIrregularity");
        puddleEllipticity = serializedObject.FindProperty("puddleEllipticity");
        floorFriction = serializedObject.FindProperty("floorFriction");
        floorDrag = serializedObject.FindProperty("floorDrag");
        floorDragHeight = serializedObject.FindProperty("floorDragHeight");
        cohesionStrength = serializedObject.FindProperty("cohesionStrength");
        maxParticleSpeed = serializedObject.FindProperty("maxParticleSpeed");
        settleAfterSeconds = serializedObject.FindProperty("settleAfterSeconds");
        settleBlendSeconds = serializedObject.FindProperty("settleBlendSeconds");
        settledPressureScale = serializedObject.FindProperty("settledPressureScale");
        settledVelocityDrag = serializedObject.FindProperty("settledVelocityDrag");
        radialOutwardDrag = serializedObject.FindProperty("radialOutwardDrag");
        settledFloorDrag = serializedObject.FindProperty("settledFloorDrag");
        sleepSpeed = serializedObject.FindProperty("sleepSpeed");
        floorSleepHeight = serializedObject.FindProperty("floorSleepHeight");
        settledUpwardSpeedLimit = serializedObject.FindProperty("settledUpwardSpeedLimit");
        spreadLimitRadius = serializedObject.FindProperty("spreadLimitRadius");
        spreadLimitStrength = serializedObject.FindProperty("spreadLimitStrength");
        settledSurfaceHeight = serializedObject.FindProperty("settledSurfaceHeight");
        surfaceFlattenStrength = serializedObject.FindProperty("surfaceFlattenStrength");
        clickSpawnSize = serializedObject.FindProperty("clickSpawnSize");
        clickSpawnHeight = serializedObject.FindProperty("clickSpawnHeight");
        clickDropSpeed = serializedObject.FindProperty("clickDropSpeed");
        autoFreezeSimulation = serializedObject.FindProperty("autoFreezeSimulation");
        freezeAfterSeconds = serializedObject.FindProperty("freezeAfterSeconds");
        useFrozenProxyRenderer = serializedObject.FindProperty("useFrozenProxyRenderer");
        frozenProxyRadiusScale = serializedObject.FindProperty("frozenProxyRadiusScale");
        frozenProxyHeightOffset = serializedObject.FindProperty("frozenProxyHeightOffset");
        frozenProxyOpacity = serializedObject.FindProperty("frozenProxyOpacity");

        solverShader = serializedObject.FindProperty("solverShader");
        renderShader = serializedObject.FindProperty("renderShader");
        renderMat = serializedObject.FindProperty("renderMat");
        useUniqueRuntimeMaterial = serializedObject.FindProperty("useUniqueRuntimeMaterial");
        particleMesh = serializedObject.FindProperty("particleMesh");
        particleRenderSize = serializedObject.FindProperty("particleRenderSize");
        sphereMesh = serializedObject.FindProperty("sphereMesh");
        primaryColor = serializedObject.FindProperty("primaryColor");
        secondaryColor = serializedObject.FindProperty("secondaryColor");
        moveParticles = serializedObject.FindProperty("moveParticles");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        DrawQuickControls();
        EditorGUILayout.Space(8);
        DrawRuntimePlacement();
        EditorGUILayout.Space(8);
        DrawRendering();
        EditorGUILayout.Space(8);
        DrawAdvancedSimulation();
        DrawDebugSettings();

        serializedObject.ApplyModifiedProperties();
    }

    void DrawQuickControls()
    {
        EditorGUILayout.LabelField("Quick Liquid Controls", EditorStyles.boldLabel);

        EditorGUI.BeginChangeCheck();
        float liquidSize = EditorGUILayout.Slider(new GUIContent("Liquid Size", "Controls puddle radius and related spawn/spread size."), puddleRadius.floatValue, 0.08f, 4f);
        if (EditorGUI.EndChangeCheck()) {
            puddleRadius.floatValue = liquidSize;
            float size01 = Mathf.InverseLerp(0.08f, 4f, liquidSize);
            spreadLimitRadius.floatValue = liquidSize * 1.08f;
            clickSpawnSize.floatValue = Mathf.Clamp(liquidSize * 0.42f, 0.08f, 1.8f);
            puddleSpawnJitter.floatValue = Mathf.Lerp(0.004f, 0.04f, size01);

            float suggestedVisualSize = Mathf.Lerp(0.01f, 0.045f, size01);
            if (particleRenderSize.floatValue > suggestedVisualSize) {
                particleRenderSize.floatValue = suggestedVisualSize;
            }

            Vector3 bounds = new Vector3(
                Mathf.Max(0.3f, liquidSize * 1.35f),
                Mathf.Max(0.25f, liquidSize * 0.8f),
                Mathf.Max(0.3f, liquidSize * 1.35f)
            );
            minBounds.vector3Value = -bounds;
            maxBounds.vector3Value = bounds;
        }

        EditorGUI.BeginChangeCheck();
        float thickness = EditorGUILayout.Slider(new GUIContent("Thickness", "Visual/settled height of the puddle."), puddleDepth.floatValue, 0.01f, 0.2f);
        if (EditorGUI.EndChangeCheck()) {
            float thickness01 = Mathf.InverseLerp(0.01f, 0.2f, thickness);
            puddleDepth.floatValue = thickness;
            settledSurfaceHeight.floatValue = Mathf.Max(0.008f, thickness * 0.32f);
            floorSleepHeight.floatValue = Mathf.Max(0.025f, thickness * 0.82f);
            settledUpwardSpeedLimit.floatValue = Mathf.Lerp(0.004f, 0.02f, thickness01);
            surfaceFlattenStrength.floatValue = Mathf.Lerp(24f, 10f, thickness01);

            float suggestedVisualSize = Mathf.Lerp(0.008f, 0.06f, thickness01);
            if (particleRenderSize.floatValue > suggestedVisualSize) {
                particleRenderSize.floatValue = suggestedVisualSize;
            }
        }

        EditorGUI.BeginChangeCheck();
        float particleVisualSize = EditorGUILayout.Slider(new GUIContent("Particle Visual Size", "Small spills usually live in the lower half of this range."), particleRenderSize.floatValue, 0.004f, 0.08f);
        if (EditorGUI.EndChangeCheck()) {
            particleRenderSize.floatValue = particleVisualSize;
        }

        EditorGUILayout.PropertyField(numParticles, new GUIContent("Particle Count"));

        EditorGUI.BeginChangeCheck();
        float viscosityFeel = EditorGUILayout.Slider(new GUIContent("Viscosity Feel", "Low = watery, high = honey/gel."), Mathf.InverseLerp(0.05f, 10f, viscosity.floatValue), 0f, 1f);
        if (EditorGUI.EndChangeCheck()) {
            viscosity.floatValue = Mathf.Lerp(0.05f, 10f, viscosityFeel);
            cohesionStrength.floatValue = Mathf.Lerp(2f, 24f, viscosityFeel);
            floorDrag.floatValue = Mathf.Lerp(2f, 18f, viscosityFeel);
            settledVelocityDrag.floatValue = Mathf.Lerp(12f, 45f, viscosityFeel);
        }

        EditorGUI.BeginChangeCheck();
        float spreadControl = EditorGUILayout.Slider(new GUIContent("Spread Control", "Higher values stop the puddle from spreading sooner."), Mathf.InverseLerp(0f, 35f, radialOutwardDrag.floatValue), 0f, 1f);
        if (EditorGUI.EndChangeCheck()) {
            radialOutwardDrag.floatValue = Mathf.Lerp(0f, 35f, spreadControl);
            settledFloorDrag.floatValue = Mathf.Lerp(0f, 16f, spreadControl);
            settledPressureScale.floatValue = Mathf.Lerp(0.18f, 0f, spreadControl);
        }

        EditorGUI.BeginChangeCheck();
        float outlineIrregularity = EditorGUILayout.Slider(new GUIContent("Outline Irregularity", "Perlin/jagged edge shaping. Higher values add rougher and more dramatic spill boundaries."), puddleEdgeIrregularity.floatValue, 0f, 1f);
        if (EditorGUI.EndChangeCheck()) {
            puddleEdgeIrregularity.floatValue = outlineIrregularity;
            puddleEllipticity.floatValue = Mathf.Lerp(0.03f, 0.34f, outlineIrregularity);
            puddleSpawnJitter.floatValue = Mathf.Lerp(0.006f, 0.028f, outlineIrregularity);
        }

        EditorGUI.BeginChangeCheck();
        float flatSurface = EditorGUILayout.Slider(new GUIContent("Flat Surface", "Higher values keep the puddle height more even and suppress the center mound."), Mathf.InverseLerp(6f, 28f, surfaceFlattenStrength.floatValue), 0f, 1f);
        if (EditorGUI.EndChangeCheck()) {
            surfaceFlattenStrength.floatValue = Mathf.Lerp(6f, 28f, flatSurface);
            settledSurfaceHeight.floatValue = Mathf.Lerp(0.09f, 0.025f, flatSurface);
            floorSleepHeight.floatValue = Mathf.Lerp(0.22f, 0.09f, flatSurface);
            settledUpwardSpeedLimit.floatValue = Mathf.Lerp(0.03f, 0.006f, flatSurface);
            settledPressureScale.floatValue = Mathf.Lerp(0.11f, 0.025f, flatSurface);
            settledVelocityDrag.floatValue = Mathf.Max(settledVelocityDrag.floatValue, Mathf.Lerp(14f, 24f, flatSurface));
        }

        EditorGUILayout.PropertyField(settleAfterSeconds, new GUIContent("Settle After"));
        EditorGUILayout.PropertyField(renderMat, new GUIContent("Liquid Material"));

        EditorGUILayout.HelpBox("Liquid Size does not need to change particle count. Use Particle Count mainly for quality/performance, and use Liquid Size/Thickness for scale.", MessageType.Info);
    }

    void DrawRuntimePlacement()
    {
        EditorGUILayout.LabelField("Placement", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(useTransformAsPuddleCenter);
        if (!useTransformAsPuddleCenter.boolValue) {
            EditorGUILayout.PropertyField(puddleCenter);
        }
        EditorGUILayout.PropertyField(autoDetectFloor);
        if (!autoDetectFloor.boolValue) {
            EditorGUILayout.PropertyField(floorY);
        }
    }

    void DrawRendering()
    {
        showRendering = EditorGUILayout.Foldout(showRendering, "Rendering / Assets", true);
        if (!showRendering) {
            return;
        }

        EditorGUILayout.PropertyField(useUniqueRuntimeMaterial);
        EditorGUILayout.PropertyField(primaryColor);
        EditorGUILayout.PropertyField(secondaryColor);
        EditorGUILayout.PropertyField(solverShader);
        EditorGUILayout.PropertyField(renderShader);
        EditorGUILayout.PropertyField(particleMesh);
        EditorGUILayout.PropertyField(sphereMesh);
    }

    void DrawAdvancedSimulation()
    {
        showAdvancedSimulation = EditorGUILayout.Foldout(showAdvancedSimulation, "Advanced Simulation", true);
        if (!showAdvancedSimulation) {
            return;
        }

        EditorGUILayout.PropertyField(usePuddlePreset);
        EditorGUILayout.PropertyField(radius);
        EditorGUILayout.PropertyField(gasConstant);
        EditorGUILayout.PropertyField(restDensity);
        EditorGUILayout.PropertyField(mass);
        EditorGUILayout.PropertyField(density);
        EditorGUILayout.PropertyField(gravity);
        EditorGUILayout.PropertyField(deltaTime);
        EditorGUILayout.PropertyField(minBounds);
        EditorGUILayout.PropertyField(maxBounds);
        EditorGUILayout.PropertyField(puddleSpawnJitter);
        EditorGUILayout.PropertyField(puddleEdgeIrregularity);
        EditorGUILayout.PropertyField(puddleEllipticity);
        EditorGUILayout.PropertyField(floorFriction);
        EditorGUILayout.PropertyField(floorDrag);
        EditorGUILayout.PropertyField(floorDragHeight);
        EditorGUILayout.PropertyField(cohesionStrength);
        EditorGUILayout.PropertyField(maxParticleSpeed);
        EditorGUILayout.PropertyField(settleBlendSeconds);
        EditorGUILayout.PropertyField(settledPressureScale);
        EditorGUILayout.PropertyField(settledVelocityDrag);
        EditorGUILayout.PropertyField(radialOutwardDrag);
        EditorGUILayout.PropertyField(settledFloorDrag);
        EditorGUILayout.PropertyField(sleepSpeed);
        EditorGUILayout.PropertyField(floorSleepHeight);
        EditorGUILayout.PropertyField(settledUpwardSpeedLimit);
        EditorGUILayout.PropertyField(spreadLimitRadius);
        EditorGUILayout.PropertyField(spreadLimitStrength);
        EditorGUILayout.PropertyField(settledSurfaceHeight);
        EditorGUILayout.PropertyField(surfaceFlattenStrength);
        EditorGUILayout.PropertyField(clickSpawnSize);
        EditorGUILayout.PropertyField(clickSpawnHeight);
        EditorGUILayout.PropertyField(clickDropSpeed);
        EditorGUILayout.PropertyField(autoFreezeSimulation);
        EditorGUILayout.PropertyField(freezeAfterSeconds);
        EditorGUILayout.PropertyField(useFrozenProxyRenderer);
        EditorGUILayout.PropertyField(frozenProxyRadiusScale);
        EditorGUILayout.PropertyField(frozenProxyHeightOffset);
        EditorGUILayout.PropertyField(frozenProxyOpacity);
        EditorGUILayout.PropertyField(moveParticles);

        showFloorDetection = EditorGUILayout.Foldout(showFloorDetection, "Floor Detection Details", true);
        if (showFloorDetection) {
            EditorGUILayout.PropertyField(floorMask);
            EditorGUILayout.PropertyField(floorRayStartHeight);
            EditorGUILayout.PropertyField(floorRayDistance);
            EditorGUILayout.PropertyField(floorSurfaceOffset);
        }
    }

    void DrawDebugSettings()
    {
        showDebug = EditorGUILayout.Foldout(showDebug, "Raw Inspector", true);
        if (showDebug) {
            DrawDefaultInspector();
        }
    }
}
