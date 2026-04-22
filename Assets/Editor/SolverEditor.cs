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
        float liquidSize = EditorGUILayout.Slider(new GUIContent("Liquid Size", "Controls puddle radius and related spawn/spread size."), puddleRadius.floatValue, 0.3f, 12f);
        if (EditorGUI.EndChangeCheck()) {
            puddleRadius.floatValue = liquidSize;
            spreadLimitRadius.floatValue = liquidSize * 1.15f;
            clickSpawnSize.floatValue = Mathf.Clamp(liquidSize * 0.4f, 0.3f, 6f);
            Vector3 bounds = new Vector3(liquidSize * 1.5f, Mathf.Max(1f, liquidSize), liquidSize * 1.5f);
            minBounds.vector3Value = -bounds;
            maxBounds.vector3Value = bounds;
        }

        EditorGUI.BeginChangeCheck();
        float thickness = EditorGUILayout.Slider(new GUIContent("Thickness", "Visual/settled height of the puddle."), puddleDepth.floatValue, 0.03f, 1.5f);
        if (EditorGUI.EndChangeCheck()) {
            puddleDepth.floatValue = thickness;
            settledSurfaceHeight.floatValue = Mathf.Max(0.02f, thickness * 0.85f);
            floorSleepHeight.floatValue = Mathf.Max(0.08f, thickness * 1.8f);
        }

        EditorGUI.BeginChangeCheck();
        float particleVisualSize = EditorGUILayout.Slider(new GUIContent("Particle Visual Size", "Bigger values look smoother but thicker."), particleRenderSize.floatValue, 0.05f, 1.5f);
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
