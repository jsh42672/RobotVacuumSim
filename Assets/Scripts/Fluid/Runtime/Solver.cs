using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class Solver : MonoBehaviour
{
    const int numHashes = 1<<20;
    const int numThreads = 1<<10; // Compute shader dependent value.
    public int numParticles = 1024;
    public float initSize = 10;
    public float radius = 1;
    public float gasConstant = 2000;
    public float restDensity = 10;
    public float mass = 1;
    public float density = 1;
    public float viscosity = 0.01f;
    public float gravity = 9.8f;
    public float deltaTime = 0.001f;

    public Vector3 minBounds = new Vector3(-10, -10, -10);
    public Vector3 maxBounds = new Vector3(10, 10, 10);
    public float floorY = 0;

    [Header("Floor Detection")]
    public bool useTransformAsPuddleCenter = true;
    public bool autoDetectFloor = true;
    public LayerMask floorMask = ~0;
    public float floorRayStartHeight = 10f;
    public float floorRayDistance = 30f;
    public float floorSurfaceOffset = 0.02f;
    [Range(0f, 1f)] public float minimumFloorNormalY = 0.7f;
    public bool preferLowestDetectedSurface = true;

    [Header("Puddle Preset")]
    public bool usePuddlePreset = true;
    public Vector3 puddleCenter = Vector3.zero;
    public float puddleRadius = 3f;
    public float puddleDepth = 0.12f;
    public float puddleSpawnJitter = 0.08f;
    public float puddleEdgeIrregularity = 0.22f;
    public float puddleEllipticity = 0.16f;
    public float floorFriction = 0.55f;
    public float floorDrag = 4f;
    public float floorDragHeight = 0.6f;
    public float cohesionStrength = 6f;
    public float maxParticleSpeed = 5f;
    public float settleAfterSeconds = 1.5f;
    public float settleBlendSeconds = 1.2f;
    public float settledPressureScale = 0.05f;
    public float settledVelocityDrag = 18f;
    public float radialOutwardDrag = 18f;
    public float settledFloorDrag = 8f;
    public float sleepSpeed = 0.04f;
    public float floorSleepHeight = 0.18f;
    public float settledUpwardSpeedLimit = 0.015f;
    public float spreadLimitRadius = 3.4f;
    public float spreadLimitStrength = 0f;
    public float settledSurfaceHeight = 0.06f;
    public float surfaceFlattenStrength = 18f;
    [Range(0f, 1f)] public float edgeHeightDrop = 0.65f;
    [Range(0f, 1f)] public float edgeHeightStartNormalized = 0.45f;
    [Range(0.5f, 4f)] public float edgeHeightExponent = 1.6f;
    public float clickSpawnSize = 1.2f;
    public float clickSpawnHeight = 0.25f;
    public float clickDropSpeed = 0.5f;

    [Header("Freeze Optimization")]
    public bool autoFreezeSimulation = true;
    public float freezeAfterSeconds = 2f;

    [Header("Frozen Render Optimization")]
    public bool useFrozenProxyRenderer = true;
    public float frozenProxyRadiusScale = 1.05f;
    public float frozenProxyHeightOffset = 0.012f;
    public float frozenProxyOpacity = 0.38f;

    [Header("Render Mode")]
    public bool useGpuParticleRenderer = false;
    public float proxyVisibilityBoostWhenGpuDisabled = 1.35f;
    public float proxyMinOpacityWhenGpuDisabled = 0.18f;
    public float proxyExtraHeightWhenGpuDisabled = 0.006f;

    [Header("Proxy Diagnostics")]
    public bool enableProxyDiagnosticsShortcut = true;
    public KeyCode toggleProxyDiagnosticKey = KeyCode.F12;
    public bool debugForceOpaqueProxy = false;
    public Color debugProxyColor = new Color(0.1f, 1f, 0.35f, 0.92f);
    public bool debugUse3DMarker = true;
    public float debugMarkerHeight = 0.12f;
    public float debugMarkerRadiusScale = 0.35f;

    public ComputeShader solverShader;

    public Shader renderShader;
    public Material renderMat;
    public bool useUniqueRuntimeMaterial = true;

    public Mesh particleMesh;
    public float particleRenderSize = 0.12f;

    public Mesh sphereMesh;

    public Color primaryColor;
    public Color secondaryColor;

    [Header("Lighting Response")]
    public Color liquidLightingTint = Color.white;
    public float liquidLightingBrightness = 1f;
    public float liquidLightingOpacityMultiplier = 1f;
    public float liquidLightingSpecularBoost = 1f;
    public float frozenProxyOpacityMultiplier = 1f;

    private Material renderMatTemplate;
    private bool ownsRuntimeRenderMaterial;

    private ComputeBuffer hashesBuffer;
    private ComputeBuffer globalHashCounterBuffer;
    private ComputeBuffer localIndicesBuffer;
    private ComputeBuffer inverseIndicesBuffer;
    private ComputeBuffer particlesBuffer;
    private ComputeBuffer sortedBuffer;
    private ComputeBuffer forcesBuffer;
    private ComputeBuffer groupArrBuffer;
    private ComputeBuffer hashDebugBuffer;
    private ComputeBuffer hashValueDebugBuffer;
    private ComputeBuffer meanBuffer;
    private ComputeBuffer covBuffer;
    private ComputeBuffer principleBuffer;
    private ComputeBuffer hashRangeBuffer;

    private ComputeBuffer quadInstancedArgsBuffer;
    private ComputeBuffer sphereInstancedArgsBuffer;

    private int solverFrame = 0;

    public int moveParticles = 10;

    private double lastFrameTimestamp = 0;
    private double totalFrameTime = 0;
    private float simulationTime = 0;
    private bool simulationFrozen = false;

    // @Temp: Just for fun.
    private int boundsState = 0;
    private float waveTime = 0;
    private Vector4[] boxPlanes = new Vector4[7];
    private Vector4[] wavePlanes = new Vector4[7];
    private Vector4[] groundPlanes = new Vector4[7];

    struct Particle {
        public Vector4 pos; // with pressure.
        public Vector4 vel;
    }

    private bool paused = false;
    private bool usePositionSmoothing = true;

    private CommandBuffer commandBuffer;
    private Mesh screenQuadMesh;
    private bool commandBufferAttached = false;
    private Camera cachedMainCamera;
    private GameObject frozenProxyObject;
    private Mesh frozenProxyMesh;
    private MeshFilter frozenProxyMeshFilter;
    private MeshRenderer frozenProxyMeshRenderer;
    private Material frozenProxyMaterial;
    private GameObject diagnosticMarkerObject;
    private MeshRenderer diagnosticMarkerRenderer;
    private MeshFilter diagnosticMarkerMeshFilter;
    private Material diagnosticMarkerMaterial;

    Vector4 GetPlaneEq(Vector3 p, Vector3 n) {
        return new Vector4(n.x, n.y, n.z, -Vector3.Dot(p, n));
    }

    Vector2 Rotate2D(Vector2 value, float angleRadians) {
        float s = Mathf.Sin(angleRadians);
        float c = Mathf.Cos(angleRadians);
        return new Vector2(
            value.x * c - value.y * s,
            value.x * s + value.y * c
        );
    }

    float SamplePolarPerlin(float theta, float seedX, float seedY, float frequency)
    {
        float x = Mathf.Cos(theta) * frequency + seedX;
        float y = Mathf.Sin(theta) * frequency + seedY;
        return Mathf.PerlinNoise(x, y) * 2f - 1f;
    }

    float EvaluateOutlineScale(float theta, float irregularity, float centerHash, float phaseA, float phaseB)
    {
        if (irregularity <= 0.0001f) {
            return 1f;
        }

        float coarse = SamplePolarPerlin(theta + phaseA * 0.21f, centerHash * 5.31f + 1.7f, centerHash * 9.17f + 3.9f, 0.85f);
        float medium = SamplePolarPerlin(theta * 1.7f - phaseB * 0.12f, centerHash * 11.4f + 8.2f, centerHash * 6.7f + 4.6f, 1.95f);
        float jagged = SamplePolarPerlin(theta * 4.6f + phaseA * 0.45f, centerHash * 14.8f + 2.1f, centerHash * 18.1f + 6.3f, 4.4f);
        jagged = Mathf.Sign(jagged) * Mathf.Pow(Mathf.Abs(jagged), 0.58f);

        float sector = SamplePolarPerlin(theta * 0.55f + phaseB * 0.2f, centerHash * 3.6f + 2.5f, centerHash * 2.4f + 7.7f, 0.42f);
        float jaggedBoost = Mathf.Lerp(0.55f, 1.35f, Mathf.InverseLerp(-0.2f, 0.65f, sector));

        float sharpSpikes = Mathf.Sin(theta * 9.5f + phaseA * 0.8f) * 0.5f + 0.5f;
        sharpSpikes = Mathf.Pow(sharpSpikes, 4.2f) - 0.1f;

        float smoothLobe = Mathf.Sin(theta * 2.3f - phaseB * 0.5f) * 0.5f + 0.5f;
        smoothLobe = Mathf.Lerp(-0.18f, 0.22f, smoothLobe);

        float outlineScale =
            1f +
            coarse * irregularity * 0.24f +
            medium * irregularity * 0.15f +
            jagged * irregularity * 0.08f * jaggedBoost +
            sharpSpikes * irregularity * 0.035f +
            smoothLobe * irregularity * 0.12f;

        return Mathf.Clamp(outlineScale, 0.76f, 1.22f);
    }

    float GetRenderRadius()
    {
        float size01 = Mathf.InverseLerp(0.08f, 4f, puddleRadius);
        float renderMultiplier = Mathf.Lerp(0.82f, 0.52f, size01);
        return particleRenderSize * renderMultiplier;
    }

    bool TryDetectFloor(Vector3 worldPosition, out float detectedFloorY) {
        Vector3 rayStart = new Vector3(worldPosition.x, worldPosition.y + floorRayStartHeight, worldPosition.z);
        RaycastHit[] hits = Physics.RaycastAll(rayStart, Vector3.down, floorRayDistance, floorMask, QueryTriggerInteraction.Ignore);

        if (hits == null || hits.Length == 0) {
            detectedFloorY = floorY;
            return false;
        }

        float selectedY = float.MaxValue;
        bool foundCandidate = false;

        for (int i = 0; i < hits.Length; i++) {
            RaycastHit hit = hits[i];

            if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) {
                continue;
            }

            if (hit.normal.y < minimumFloorNormalY) {
                continue;
            }

            float candidateY = hit.point.y;

            if (!foundCandidate) {
                selectedY = candidateY;
                foundCandidate = true;
                continue;
            }

            if (preferLowestDetectedSurface) {
                selectedY = Mathf.Min(selectedY, candidateY);
            }
            else {
                selectedY = Mathf.Max(selectedY, candidateY);
            }
        }

        if (!foundCandidate) {
            detectedFloorY = floorY;
            return false;
        }

        detectedFloorY = selectedY + floorSurfaceOffset;
        return true;
    }

    void SetPuddleCenterAndFloor(Vector3 center, bool detectFloor) {
        Vector3 nextCenter = center;

        if (detectFloor && TryDetectFloor(center, out float detectedFloorY)) {
            floorY = detectedFloorY;
            nextCenter.y = detectedFloorY;
        }
        else {
            nextCenter.y = floorY;
        }

        puddleCenter = nextCenter;
    }

    public void SpawnPuddle(Vector3 center) {
        SetPuddleCenterAndFloor(center, autoDetectFloor);
        ResetSimulationState();

        if (particlesBuffer == null) {
            return;
        }

        Particle[] particles = new Particle[numParticles];
        InitPuddleParticles(particles);
        particlesBuffer.SetData(particles);

        solverShader.SetFloat("simulationTime", simulationTime);
        UpdateParams();
        UpdateSolverShaderParams();
        RefreshRenderMaterialBindings();
        UpdateFrozenProxyAppearance();
    }

    public void RespawnPuddle() {
        Vector3 center = useTransformAsPuddleCenter ? transform.position : puddleCenter;
        SpawnPuddle(center);
    }

    public bool IsInitialized() {
        return particlesBuffer != null;
    }

    public void SetRenderMaterialTemplate(Material materialTemplate) {
        if (materialTemplate == null) {
            return;
        }

        if (Application.isPlaying && renderMatTemplate == materialTemplate && renderMat != null) {
            RefreshRenderMaterialBindings();
            return;
        }

        renderMatTemplate = materialTemplate;

        if (Application.isPlaying) {
            ReleaseRuntimeRenderMaterial();

            if (useUniqueRuntimeMaterial) {
                renderMat = new Material(materialTemplate);
                renderMat.name = $"{materialTemplate.name} ({name})";
                ownsRuntimeRenderMaterial = true;
            }
            else {
                renderMat = materialTemplate;
                ownsRuntimeRenderMaterial = false;
            }
        }
        else {
            renderMat = materialTemplate;
            ownsRuntimeRenderMaterial = false;
        }

        RefreshRenderMaterialBindings();

        if (commandBuffer != null) {
            UpdateCommandBuffer();
        }
    }

    public void RefreshRenderMaterialBindings() {
        if (renderMat == null) {
            return;
        }

        if (particlesBuffer != null) {
            renderMat.SetBuffer("particles", particlesBuffer);
        }

        if (principleBuffer != null) {
            renderMat.SetBuffer("principle", principleBuffer);
        }

        renderMat.SetColor("_PrimaryColor", GetLitPrimaryColor().linear);
        renderMat.SetColor("_SecondaryColor", GetLitSecondaryColor().linear);
        if (renderMat.HasProperty("_FoamColor")) {
            renderMat.SetColor("_FoamColor", GetFoamColor().linear);
        }
        if (renderMat.HasProperty("_SpecularColor")) {
            renderMat.SetColor("_SpecularColor", GetSpecularColor().linear);
        }
        if (renderMat.HasProperty("_Opacity")) {
            renderMat.SetFloat("_Opacity", Mathf.Clamp01(liquidLightingOpacityMultiplier));
        }
        renderMat.SetInt("usePositionSmoothing", usePositionSmoothing ? 1 : 0);
        renderMat.SetFloat("radius", GetRenderRadius());
    }

    public void ApplyLightingResponse(Color tint, float brightness, float opacityMultiplier, float specularBoost, float nextFrozenProxyOpacityMultiplier)
    {
        liquidLightingTint = tint;
        liquidLightingBrightness = Mathf.Max(0.1f, brightness);
        liquidLightingOpacityMultiplier = Mathf.Clamp(opacityMultiplier, 0.05f, 2f);
        liquidLightingSpecularBoost = Mathf.Max(0.1f, specularBoost);
        frozenProxyOpacityMultiplier = Mathf.Clamp(nextFrozenProxyOpacityMultiplier, 0.05f, 2f);
        RefreshRenderMaterialBindings();
        UpdateFrozenProxyAppearance();
    }

    public void ResetLightingResponse()
    {
        ApplyLightingResponse(Color.white, 1f, 1f, 1f, 1f);
    }

    void ReleaseRuntimeRenderMaterial() {
        if (!ownsRuntimeRenderMaterial || renderMat == null) {
            return;
        }

        Destroy(renderMat);
        ownsRuntimeRenderMaterial = false;
    }

    void ResetSimulationState() {
        simulationTime = 0;
        simulationFrozen = false;

        if (solverShader != null) {
            solverShader.SetFloat("simulationTime", simulationTime);
        }

        SetFrozenRenderMode(false);
    }

    void FreezeSimulation() {
        if (simulationFrozen || solverShader == null || particlesBuffer == null) {
            return;
        }

        solverShader.Dispatch(solverShader.FindKernel("FreezeParticles"), Mathf.CeilToInt((float)numParticles / numThreads), 1, 1);
        simulationFrozen = true;
        SetFrozenRenderMode(true);
    }

    Camera GetMainCamera() {
        if (cachedMainCamera == null) {
            cachedMainCamera = Camera.main;
        }

        return cachedMainCamera;
    }

    void SetCommandBufferActive(bool active) {
        if (!useGpuParticleRenderer) {
            active = false;
        }

        Camera mainCamera = GetMainCamera();
        if (mainCamera == null || commandBuffer == null) {
            return;
        }

        if (active && !commandBufferAttached) {
            mainCamera.AddCommandBuffer(CameraEvent.AfterForwardAlpha, commandBuffer);
            commandBufferAttached = true;
        }
        else if (!active && commandBufferAttached) {
            mainCamera.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, commandBuffer);
            commandBufferAttached = false;
        }
    }

    Mesh CreateFrozenProxyMesh(int segments = 48) {
        Mesh mesh = new Mesh();
        Vector3[] vertices = new Vector3[segments + 1];
        Vector2[] uv = new Vector2[segments + 1];
        int[] triangles = new int[segments * 3];

        vertices[0] = Vector3.zero;
        uv[0] = new Vector2(0.5f, 0.5f);

        for (int i = 0; i < segments; i++) {
            float angle = (i / (float)segments) * Mathf.PI * 2f;
            float x = Mathf.Cos(angle);
            float z = Mathf.Sin(angle);
            vertices[i + 1] = new Vector3(x, 0f, z);
            uv[i + 1] = new Vector2(x * 0.5f + 0.5f, z * 0.5f + 0.5f);

            int tri = i * 3;
            triangles[tri + 0] = 0;
            triangles[tri + 1] = i + 1;
            triangles[tri + 2] = (i + 1) % segments + 1;
        }

        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        // Give the otherwise-flat disc a small thickness in bounds so frustum culling
        // does not drop it when viewed at shallow angles.
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(2.1f, 0.08f, 2.1f));
        return mesh;
    }

    Material CreateVisibleProxyMaterial()
    {
        Shader proxyShader = Shader.Find("Hidden/FrozenPuddle");
        if (proxyShader == null) {
            proxyShader = Shader.Find("Sprites/Default");
        }
        if (proxyShader == null) {
            proxyShader = Shader.Find("Unlit/Color");
        }
        if (proxyShader == null) {
            proxyShader = Shader.Find("Universal Render Pipeline/Unlit");
        }
        if (proxyShader == null) {
            proxyShader = Shader.Find("Universal Render Pipeline/Simple Lit");
        }
        if (proxyShader == null) {
            proxyShader = Shader.Find("Universal Render Pipeline/Lit");
        }
        if (proxyShader == null) {
            proxyShader = Shader.Find("Standard");
        }

        if (proxyShader == null) {
            return null;
        }

        Material material = new Material(proxyShader);
        material.name = $"{name} Visible Proxy";

        if (material.HasProperty("_Surface")) {
            material.SetFloat("_Surface", 1f);
        }
        if (material.HasProperty("_Blend")) {
            material.SetFloat("_Blend", 0f);
        }
        if (material.HasProperty("_AlphaClip")) {
            material.SetFloat("_AlphaClip", 0f);
        }
        if (material.HasProperty("_SrcBlend")) {
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        }
        if (material.HasProperty("_DstBlend")) {
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        }
        if (material.HasProperty("_ZWrite")) {
            material.SetFloat("_ZWrite", 1f);
        }
        if (material.HasProperty("_Cull")) {
            material.SetFloat("_Cull", (float)CullMode.Off);
        }
        if (material.HasProperty("_Smoothness")) {
            material.SetFloat("_Smoothness", 0.92f);
        }
        if (material.HasProperty("_SceneColorBlend")) {
            material.SetFloat("_SceneColorBlend", 0.55f);
        }
        if (material.HasProperty("_RefractionStrength")) {
            material.SetFloat("_RefractionStrength", 0.025f);
        }
        if (material.HasProperty("_NormalStrength")) {
            material.SetFloat("_NormalStrength", 0.7f);
        }
        if (material.HasProperty("_Metallic")) {
            material.SetFloat("_Metallic", 0f);
        }
        if (material.HasProperty("_SpecColor")) {
            material.SetColor("_SpecColor", Color.white * 0.25f);
        }
        if (material.HasProperty("_EmissionColor")) {
            material.SetColor("_EmissionColor", Color.black);
        }
        if (material.HasProperty("_MainTex")) {
            material.SetTexture("_MainTex", Texture2D.whiteTexture);
        }
        if (material.HasProperty("_BaseMap")) {
            material.SetTexture("_BaseMap", Texture2D.whiteTexture);
        }

        material.renderQueue = 3000;
        return material;
    }

    void EnsureFrozenProxyRenderer() {
        if (frozenProxyObject != null) {
            return;
        }

        frozenProxyObject = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        frozenProxyObject.name = $"{name}_FrozenProxy";
        frozenProxyObject.transform.SetParent(transform, false);
        Collider frozenCollider = frozenProxyObject.GetComponent<Collider>();
        if (frozenCollider != null) {
            Destroy(frozenCollider);
        }

        frozenProxyMeshFilter = frozenProxyObject.GetComponent<MeshFilter>();
        frozenProxyMeshRenderer = frozenProxyObject.GetComponent<MeshRenderer>();

        frozenProxyMaterial = CreateVisibleProxyMaterial();
        if (frozenProxyMaterial != null) {
            frozenProxyMeshRenderer.sharedMaterial = frozenProxyMaterial;
        }

        frozenProxyMeshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        frozenProxyMeshRenderer.receiveShadows = false;
        frozenProxyMeshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        frozenProxyMeshRenderer.allowOcclusionWhenDynamic = false;
        frozenProxyMeshRenderer.enabled = frozenProxyMaterial != null;

        if (frozenProxyMaterial == null) {
            Debug.LogWarning("A visible puddle proxy shader could not be created. Liquid proxy rendering has been disabled.");
            useFrozenProxyRenderer = false;
        }

        frozenProxyObject.SetActive(useFrozenProxyRenderer && frozenProxyMaterial != null);
        UpdateFrozenProxyAppearance();
    }

    void EnsureDiagnosticMarker()
    {
        if (diagnosticMarkerObject != null) {
            return;
        }

        diagnosticMarkerObject = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        diagnosticMarkerObject.name = $"{name}_DiagnosticMarker";
        diagnosticMarkerObject.transform.SetParent(transform, false);

        Collider diagnosticCollider = diagnosticMarkerObject.GetComponent<Collider>();
        if (diagnosticCollider != null) {
            Destroy(diagnosticCollider);
        }

        diagnosticMarkerMeshFilter = diagnosticMarkerObject.GetComponent<MeshFilter>();
        diagnosticMarkerRenderer = diagnosticMarkerObject.GetComponent<MeshRenderer>();

        Shader diagnosticShader = Shader.Find("Sprites/Default");
        if (diagnosticShader == null) {
            diagnosticShader = Shader.Find("Unlit/Color");
        }
        if (diagnosticShader != null) {
            diagnosticMarkerMaterial = new Material(diagnosticShader);
            diagnosticMarkerMaterial.name = $"{name} Diagnostic Marker";
            if (diagnosticMarkerMaterial.HasProperty("_Color")) {
                diagnosticMarkerMaterial.SetColor("_Color", debugProxyColor);
            }
            if (diagnosticMarkerMaterial.HasProperty("_MainTex")) {
                diagnosticMarkerMaterial.SetTexture("_MainTex", Texture2D.whiteTexture);
            }
            diagnosticMarkerRenderer.sharedMaterial = diagnosticMarkerMaterial;
        }

        diagnosticMarkerRenderer.shadowCastingMode = ShadowCastingMode.Off;
        diagnosticMarkerRenderer.receiveShadows = false;
        diagnosticMarkerRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        diagnosticMarkerObject.SetActive(false);
    }

    void UpdateFrozenProxyAppearance() {
        if (frozenProxyObject == null) {
            return;
        }

        float effectiveHeightOffset = frozenProxyHeightOffset;
        if (!useGpuParticleRenderer) {
            effectiveHeightOffset += proxyExtraHeightWhenGpuDisabled;
        }

        float aspectX = 1f + puddleEllipticity;
        float aspectZ = Mathf.Max(0.6f, 1f - puddleEllipticity * 0.75f);

        frozenProxyObject.transform.position = new Vector3(puddleCenter.x, floorY + effectiveHeightOffset, puddleCenter.z);
        frozenProxyObject.transform.rotation = Quaternion.identity;
        float proxyThickness = Mathf.Clamp(settledSurfaceHeight * 0.075f, 0.0018f, 0.008f);
        frozenProxyObject.transform.localScale = new Vector3(
            puddleRadius * frozenProxyRadiusScale * aspectX * 2.03f,
            proxyThickness,
            puddleRadius * frozenProxyRadiusScale * aspectZ * 2.03f
        );
        frozenProxyObject.SetActive(useFrozenProxyRenderer);

        if (frozenProxyMaterial == null) {
            return;
        }

        Color litPrimaryColor = GetLitPrimaryColor();
        Color litSecondaryColor = GetLitSecondaryColor();
        Color fillColor = Color.Lerp(litPrimaryColor, litSecondaryColor, 0.35f);

        float opacity = frozenProxyOpacity * frozenProxyOpacityMultiplier;
        if (!useGpuParticleRenderer) {
            opacity = Mathf.Max(proxyMinOpacityWhenGpuDisabled, opacity * proxyVisibilityBoostWhenGpuDisabled);
        }

        if (debugForceOpaqueProxy) {
            fillColor = debugProxyColor;
            opacity = Mathf.Max(opacity, debugProxyColor.a);
        }

        fillColor.a = Mathf.Clamp01(opacity);

        if (frozenProxyMaterial.HasProperty("_BaseColor")) {
            frozenProxyMaterial.SetColor("_BaseColor", fillColor);
        }
        if (frozenProxyMaterial.HasProperty("_FillColor")) {
            frozenProxyMaterial.SetColor("_FillColor", fillColor);
        }
        if (frozenProxyMaterial.HasProperty("_EdgeColor")) {
            Color edgeColor = Color.Lerp(fillColor, Color.white, 0.35f);
            edgeColor.a = Mathf.Clamp01(opacity * 0.75f);
            frozenProxyMaterial.SetColor("_EdgeColor", edgeColor);
        }
        if (frozenProxyMaterial.HasProperty("_Color")) {
            frozenProxyMaterial.SetColor("_Color", fillColor);
        }
        if (frozenProxyMaterial.HasProperty("_BaseMap")) {
            frozenProxyMaterial.SetTexture("_BaseMap", Texture2D.whiteTexture);
        }
        if (frozenProxyMaterial.HasProperty("_Opacity")) {
            frozenProxyMaterial.SetFloat("_Opacity", Mathf.Clamp01(opacity));
        }
        if (frozenProxyMaterial.HasProperty("_ShapeParams")) {
            frozenProxyMaterial.SetVector("_ShapeParams", new Vector4(aspectX, aspectZ, 0.35f, 0.55f));
        }
        if (frozenProxyMaterial.HasProperty("_NoiseParams")) {
            frozenProxyMaterial.SetVector("_NoiseParams", new Vector4(puddleCenter.x, puddleCenter.z, Mathf.Clamp01(puddleEdgeIrregularity), 2.4f));
        }
        if (frozenProxyMaterial.HasProperty("_DetailParams")) {
            frozenProxyMaterial.SetVector("_DetailParams", new Vector4(0f, 6f, 0.2f, 11f));
        }
        if (frozenProxyMaterial.HasProperty("_SceneColorBlend")) {
            frozenProxyMaterial.SetFloat("_SceneColorBlend", 0.55f);
        }
        if (frozenProxyMaterial.HasProperty("_RefractionStrength")) {
            frozenProxyMaterial.SetFloat("_RefractionStrength", 0.025f);
        }
        if (frozenProxyMaterial.HasProperty("_NormalStrength")) {
            frozenProxyMaterial.SetFloat("_NormalStrength", 0.7f);
        }
        if (frozenProxyMaterial.HasProperty("_Smoothness")) {
            frozenProxyMaterial.SetFloat("_Smoothness", 0.92f);
        }

        frozenProxyMaterial.renderQueue = 3000;

        if (debugUse3DMarker) {
            EnsureDiagnosticMarker();
        }

        if (diagnosticMarkerObject != null) {
            float markerRadius = Mathf.Max(0.08f, puddleRadius * frozenProxyRadiusScale * debugMarkerRadiusScale);
            diagnosticMarkerObject.transform.position = new Vector3(
                puddleCenter.x,
                floorY + effectiveHeightOffset + debugMarkerHeight * 0.5f,
                puddleCenter.z
            );
            diagnosticMarkerObject.transform.rotation = Quaternion.identity;
            diagnosticMarkerObject.transform.localScale = new Vector3(markerRadius, debugMarkerHeight * 0.5f, markerRadius);
            diagnosticMarkerObject.SetActive(debugForceOpaqueProxy && debugUse3DMarker);

            if (diagnosticMarkerMaterial != null && diagnosticMarkerMaterial.HasProperty("_Color")) {
                diagnosticMarkerMaterial.SetColor("_Color", debugProxyColor);
            }
        }
    }

    Color GetLitPrimaryColor()
    {
        return ApplyLightingToColor(primaryColor);
    }

    Color GetLitSecondaryColor()
    {
        return ApplyLightingToColor(secondaryColor);
    }

    Color GetFoamColor()
    {
        Color foamColor = Color.Lerp(GetLitPrimaryColor(), Color.white, 0.4f);
        foamColor.a = Mathf.Clamp01(Mathf.Max(primaryColor.a, secondaryColor.a));
        return foamColor;
    }

    Color GetSpecularColor()
    {
        Color specularColor = Color.Lerp(liquidLightingTint, Color.white, 0.45f);
        specularColor *= Mathf.Max(0.1f, liquidLightingBrightness * liquidLightingSpecularBoost);
        specularColor.a = 1f;
        return specularColor;
    }

    Color ApplyLightingToColor(Color baseColor)
    {
        Color litColor = new Color(
            baseColor.r * liquidLightingTint.r,
            baseColor.g * liquidLightingTint.g,
            baseColor.b * liquidLightingTint.b,
            baseColor.a
        );
        litColor *= liquidLightingBrightness;
        litColor.a = baseColor.a;
        return litColor;
    }

    void ToggleProxyDiagnosticMode()
    {
        debugForceOpaqueProxy = !debugForceOpaqueProxy;
        UpdateFrozenProxyAppearance();

        string shaderName = frozenProxyMaterial != null && frozenProxyMaterial.shader != null
            ? frozenProxyMaterial.shader.name
            : "None";

        Debug.Log(
            $"{name} proxy diagnostic {(debugForceOpaqueProxy ? "ON" : "OFF")} | " +
            $"active={useFrozenProxyRenderer} shader={shaderName} " +
            $"pos={frozenProxyObject?.transform.position} scale={frozenProxyObject?.transform.localScale}");
    }

    void SetFrozenRenderMode(bool frozen) {
        SetCommandBufferActive(useGpuParticleRenderer);
        EnsureFrozenProxyRenderer();
        UpdateFrozenProxyAppearance();

        if (frozenProxyObject != null) {
            frozenProxyObject.SetActive(useFrozenProxyRenderer);
        }
    }

    void UpdateSolverShaderParams() {
        float simRadius = Mathf.Max(radius, 0.0001f);

        solverShader.SetFloat("radiusSqr", simRadius * simRadius);
        solverShader.SetFloat("radius", simRadius);
        solverShader.SetFloat("gasConst", gasConstant);
        solverShader.SetFloat("restDensity", restDensity);
        solverShader.SetFloat("mass", mass);
        solverShader.SetFloat("viscosity", viscosity);
        solverShader.SetFloat("gravity", gravity);
        solverShader.SetFloat("deltaTime", deltaTime);
        solverShader.SetFloat("floorFriction", floorFriction);
        solverShader.SetFloat("floorDrag", floorDrag);
        solverShader.SetFloat("floorDragHeight", floorDragHeight);
        solverShader.SetFloat("cohesionStrength", cohesionStrength);
        solverShader.SetFloat("maxParticleSpeed", maxParticleSpeed);
        solverShader.SetFloat("simulationTime", simulationTime);
        solverShader.SetFloat("settleAfterSeconds", settleAfterSeconds);
        solverShader.SetFloat("settleBlendSeconds", settleBlendSeconds);
        solverShader.SetFloat("settledPressureScale", settledPressureScale);
        solverShader.SetFloat("settledVelocityDrag", settledVelocityDrag);
        solverShader.SetFloat("radialOutwardDrag", radialOutwardDrag);
        solverShader.SetFloat("settledFloorDrag", settledFloorDrag);
        solverShader.SetFloat("sleepSpeed", sleepSpeed);
        solverShader.SetFloat("floorSleepHeight", floorSleepHeight);
        solverShader.SetFloat("settledUpwardSpeedLimit", settledUpwardSpeedLimit);
        solverShader.SetFloat("spreadLimitRadius", spreadLimitRadius);
        solverShader.SetFloat("spreadLimitStrength", spreadLimitStrength);
        solverShader.SetFloat("settledSurfaceHeight", settledSurfaceHeight);
        solverShader.SetFloat("surfaceFlattenStrength", surfaceFlattenStrength);
        solverShader.SetFloat("edgeHeightDrop", edgeHeightDrop);
        solverShader.SetFloat("edgeHeightStartNormalized", edgeHeightStartNormalized);
        solverShader.SetFloat("edgeHeightExponent", edgeHeightExponent);
        solverShader.SetVector("puddleCenter", new Vector4(puddleCenter.x, puddleCenter.y, puddleCenter.z, 0));
        solverShader.SetFloat("moveAreaSize", clickSpawnSize);

        float poly6 = 315f / (64f * Mathf.PI * Mathf.Pow(simRadius, 9f));
        float spiky = 45f / (Mathf.PI * Mathf.Pow(simRadius, 6f));
        float visco = 45f / (Mathf.PI * Mathf.Pow(simRadius, 6f));

        solverShader.SetFloat("poly6Coeff", poly6);
        solverShader.SetFloat("spikyCoeff", spiky);
        solverShader.SetFloat("viscoCoeff", visco * viscosity);
    }

    void BindComputeBuffers() {
        if (hashesBuffer == null || particlesBuffer == null || sortedBuffer == null) {
            return;
        }

        for (int i = 0; i < 14; i++) {
            solverShader.SetBuffer(i, "hashes", hashesBuffer);
            solverShader.SetBuffer(i, "globalHashCounter", globalHashCounterBuffer);
            solverShader.SetBuffer(i, "localIndices", localIndicesBuffer);
            solverShader.SetBuffer(i, "inverseIndices", inverseIndicesBuffer);
            solverShader.SetBuffer(i, "particles", particlesBuffer);
            solverShader.SetBuffer(i, "sorted", sortedBuffer);
            solverShader.SetBuffer(i, "forces", forcesBuffer);
            solverShader.SetBuffer(i, "groupArr", groupArrBuffer);
            solverShader.SetBuffer(i, "hashDebug", hashDebugBuffer);
            solverShader.SetBuffer(i, "mean", meanBuffer);
            solverShader.SetBuffer(i, "cov", covBuffer);
            solverShader.SetBuffer(i, "principle", principleBuffer);
            solverShader.SetBuffer(i, "hashRange", hashRangeBuffer);
            solverShader.SetBuffer(i, "hashValueDebug", hashValueDebugBuffer);
        }
    }

    void UpdateParams() {
        if (Input.GetKeyDown(KeyCode.X)) {
            boundsState++;
        }

        Vector4[] currPlanes;
        switch (boundsState) {
            case 0: currPlanes = boxPlanes;
            break;

            case 1: currPlanes = wavePlanes;
            break;

            default: currPlanes = groundPlanes;
            break;
        }

        if (currPlanes == wavePlanes) {
            waveTime += deltaTime;
        }

        boxPlanes[0] = GetPlaneEq(new Vector3(0, floorY, 0), Vector3.up);
        boxPlanes[1] = GetPlaneEq(new Vector3(0, 100, 0), Vector3.down);
        boxPlanes[2] = GetPlaneEq(new Vector3(-50, 0, 0), Vector3.right);
        boxPlanes[3] = GetPlaneEq(new Vector3(50, 0, 0), Vector3.left);
        boxPlanes[4] = GetPlaneEq(new Vector3(0, 0, -50), Vector3.forward);
        boxPlanes[5] = GetPlaneEq(new Vector3(0, 0, 50), Vector3.back);

        wavePlanes[0] = GetPlaneEq(new Vector3(0, floorY, 0), Vector3.up);
        wavePlanes[1] = GetPlaneEq(new Vector3(0, 100, 0), Vector3.down);
        wavePlanes[2] = GetPlaneEq(new Vector3(-50 + Mathf.Pow(Mathf.Sin(waveTime*0.2f),8) * 25f, 0, 0), Vector3.right);
        wavePlanes[3] = GetPlaneEq(new Vector3(50, 0, 0), Vector3.left);
        wavePlanes[4] = GetPlaneEq(new Vector3(0, 0, -50), Vector3.forward);
        wavePlanes[5] = GetPlaneEq(new Vector3(0, 0, 50), Vector3.back);

        groundPlanes[0] = GetPlaneEq(new Vector3(0, floorY, 0), Vector3.up);
        groundPlanes[1] = GetPlaneEq(new Vector3(0, 100, 0), Vector3.down);

        solverShader.SetVectorArray("planes", currPlanes);
    }

    void InitPuddleParticles(Particle[] particles) {
        float thinDepth = Mathf.Max(0.02f, puddleDepth);
        int layers = Mathf.Max(1, Mathf.CeilToInt(thinDepth / Mathf.Max(radius * 0.28f, 0.001f)));
        int samplesPerLayer = Mathf.CeilToInt((float)numParticles / layers);
        float goldenAngle = Mathf.PI * (3f - Mathf.Sqrt(5f));
        float jitter = Mathf.Max(0, puddleSpawnJitter) * Mathf.Max(radius, 0.001f);
        float irregularity = Mathf.Clamp01(puddleEdgeIrregularity);
        float ellipticity = Mathf.Clamp(puddleEllipticity, 0f, 0.75f);
        float centerHash = Mathf.Abs(Mathf.Sin(Vector3.Dot(puddleCenter, new Vector3(12.9898f, 78.233f, 37.719f))) * 43758.5453f);
        float phaseA = Mathf.Repeat(centerHash * 6.28318f, 6.28318f);
        float phaseB = Mathf.Repeat(centerHash * 10.1664f, 6.28318f);
        float rotation = Mathf.Repeat(centerHash * 4.7123f, 6.28318f);
        float aspectX = 1f + ellipticity;
        float aspectZ = Mathf.Max(0.6f, 1f - ellipticity * 0.75f);
        float surfaceLift = Mathf.Min(0.02f, thinDepth * 0.3f);

        for (int i = 0; i < numParticles; i++) {
            int layer = i % layers;
            int sample = i / layers;
            float t = (sample + 0.5f) / samplesPerLayer;
            float edgeBlend = Mathf.SmoothStep(0.18f, 1f, t);
            float edgeBand = Mathf.SmoothStep(0.62f, 1f, t);
            float theta = sample * goldenAngle;
            float edgeWave = EvaluateOutlineScale(theta, irregularity, centerHash, phaseA, phaseB);

            float packedT = Mathf.Sqrt(t);

            float baseRadius = Mathf.Max(0.08f, puddleRadius) * Mathf.Lerp(1f, edgeWave, edgeBlend);
            Vector2 planarLocal = new Vector2(
                Mathf.Cos(theta) * packedT * baseRadius * aspectX,
                Mathf.Sin(theta) * packedT * baseRadius * aspectZ
            );

            float edgeInset = Mathf.Lerp(0.998f, 0.972f, edgeBand);
            planarLocal *= edgeInset;

            float localJitter = Mathf.Lerp(jitter * 0.11f, jitter * 0.02f, edgeBlend);
            planarLocal += Random.insideUnitCircle * localJitter;

            float inset = Mathf.Lerp(0.996f, 0.972f, edgeBlend);
            float normalizedEdge = Mathf.Sqrt(
                Mathf.Pow(planarLocal.x / Mathf.Max(0.0001f, baseRadius * aspectX * inset), 2f) +
                Mathf.Pow(planarLocal.y / Mathf.Max(0.0001f, baseRadius * aspectZ * inset), 2f)
            );
            if (normalizedEdge > 1f) {
                planarLocal /= normalizedEdge;
            }

            Vector2 planar = Rotate2D(planarLocal, rotation);

            Vector3 pos = puddleCenter + new Vector3(
                planar.x,
                floorY + surfaceLift + ((layer + 0.35f) / layers) * thinDepth,
                planar.y
            );

            particles[i].pos = pos;
            particles[i].vel = Vector4.zero;
        }
    }

    void InitDamBreakParticles(Particle[] particles) {
        // Two dam break situation.
        Vector3 origin1 = new Vector3(
            Mathf.Lerp(minBounds.x, maxBounds.x, 0.25f),
            floorY + initSize * 0.5f,
            Mathf.Lerp(minBounds.z, maxBounds.z, 0.25f)
        );
        Vector3 origin2 = new Vector3(
            Mathf.Lerp(minBounds.x, maxBounds.x, 0.75f),
            floorY + initSize * 0.5f,
            Mathf.Lerp(minBounds.z, maxBounds.z, 0.75f)
        );

        for (int i = 0; i < numParticles; i++) {
            Vector3 pos = new Vector3(
                Random.Range(0f, 1f) * initSize - initSize * 0.5f,
                Random.Range(0f, 1f) * initSize,
                Random.Range(0f, 1f) * initSize - initSize * 0.5f
            );

            pos += (i % 2 == 0) ? origin1 : origin2;

            particles[i].pos = pos;
            particles[i].vel = Vector4.zero;
        }
    }

    void Start() {
        if (usePuddlePreset) {
            boundsState = 2;
        }

        Vector3 initialCenter = useTransformAsPuddleCenter ? transform.position : puddleCenter;
        SetPuddleCenterAndFloor(initialCenter, autoDetectFloor);

        Particle[] particles = new Particle[numParticles];

        if (usePuddlePreset) {
            InitPuddleParticles(particles);
        }
        else {
            InitDamBreakParticles(particles);
        }

        solverShader.SetInt("numHash", numHashes);
        solverShader.SetInt("numParticles", numParticles);
        UpdateSolverShaderParams();

        UpdateParams();

        hashesBuffer = new ComputeBuffer(numParticles, 4);

        globalHashCounterBuffer = new ComputeBuffer(numHashes, 4);

        localIndicesBuffer = new ComputeBuffer(numParticles, 4);

        inverseIndicesBuffer = new ComputeBuffer(numParticles, 4);

        particlesBuffer = new ComputeBuffer(numParticles, 4 * 8);
        particlesBuffer.SetData(particles);

        sortedBuffer = new ComputeBuffer(numParticles, 4 * 8);

        forcesBuffer = new ComputeBuffer(numParticles * 2, 4 * 4);

        int groupArrLen = Mathf.CeilToInt(numHashes / 1024f);
        groupArrBuffer = new ComputeBuffer(groupArrLen, 4);

        hashDebugBuffer = new ComputeBuffer(4, 4);
        hashValueDebugBuffer = new ComputeBuffer(numParticles, 4 * 3);

        meanBuffer = new ComputeBuffer(numParticles, 4 * 4);
        covBuffer = new ComputeBuffer(numParticles * 2, 4 * 3);
        principleBuffer = new ComputeBuffer(numParticles * 4, 4 * 3);
        hashRangeBuffer = new ComputeBuffer(numHashes, 4 * 2);

        BindComputeBuffers();

        SetRenderMaterialTemplate(renderMat);

        quadInstancedArgsBuffer = new ComputeBuffer(1, sizeof(uint) * 5, ComputeBufferType.IndirectArguments);

        uint[] args = new uint[5];
        args[0] = particleMesh.GetIndexCount(0);
        args[1] = (uint) numParticles;
        args[2] = particleMesh.GetIndexStart(0);
        args[3] = particleMesh.GetBaseVertex(0);
        args[4] = 0;

        quadInstancedArgsBuffer.SetData(args);

        sphereInstancedArgsBuffer = new ComputeBuffer(1, sizeof(uint) * 5, ComputeBufferType.IndirectArguments);

        uint[] args2 = new uint[5];
        args2[0] = sphereMesh.GetIndexCount(0);
        args2[1] = (uint) numParticles;
        args2[2] = sphereMesh.GetIndexStart(0);
        args2[3] = sphereMesh.GetBaseVertex(0);
        args2[4] = 0;

        sphereInstancedArgsBuffer.SetData(args2);

        screenQuadMesh = new Mesh();
        screenQuadMesh.vertices = new Vector3[4] {
            new Vector3( 1.0f , 1.0f,  0.0f),
            new Vector3(-1.0f , 1.0f,  0.0f),
            new Vector3(-1.0f ,-1.0f,  0.0f),
            new Vector3( 1.0f ,-1.0f,  0.0f),
        };
        screenQuadMesh.uv = new Vector2[4] {
            new Vector2(1, 0),
            new Vector2(0, 0),
            new Vector2(0, 1),
            new Vector2(1, 1)
        };
        screenQuadMesh.triangles = new int[6] { 0, 1, 2, 2, 3, 0 };

        if (useGpuParticleRenderer) {
            commandBuffer = new CommandBuffer();
            commandBuffer.name = "Fluid Render";

            UpdateCommandBuffer();
            SetCommandBufferActive(true);
        }

        EnsureFrozenProxyRenderer();
        UpdateFrozenProxyAppearance();
        SetFrozenRenderMode(false);

    }

    void Update() {
            // Update solver.
        {
            if (enableProxyDiagnosticsShortcut && Input.GetKeyDown(toggleProxyDiagnosticKey)) {
                ToggleProxyDiagnosticMode();
            }

            if (!useGpuParticleRenderer && commandBufferAttached) {
                SetCommandBufferActive(false);
            }

            UpdateParams();
            if (!paused) {
                simulationTime += Time.deltaTime;
            }
            UpdateSolverShaderParams();
            BindComputeBuffers();

            if (Input.GetKeyDown(KeyCode.P)) {
                paused = !paused;
            }

            if (Input.GetKeyDown(KeyCode.Z)) {
                usePositionSmoothing = !usePositionSmoothing;
                Debug.Log("usePositionSmoothing: " + usePositionSmoothing);
            }

            RefreshRenderMaterialBindings();
            EnsureFrozenProxyRenderer();
            UpdateFrozenProxyAppearance();

            if (!paused && autoFreezeSimulation && !simulationFrozen && simulationTime >= Mathf.Max(0, freezeAfterSeconds)) {
                FreezeSimulation();
            }

            if (simulationFrozen) {
                lastFrameTimestamp = Time.realtimeSinceStartupAsDouble;
                return;
            }

            double solverStart = Time.realtimeSinceStartupAsDouble;

            solverShader.Dispatch(solverShader.FindKernel("ResetCounter"), Mathf.CeilToInt((float)numHashes / numThreads), 1, 1);
            solverShader.Dispatch(solverShader.FindKernel("InsertToBucket"), Mathf.CeilToInt((float)numParticles / numThreads), 1, 1);

            // Debug
            if (Input.GetKeyDown(KeyCode.C)) {
                uint[] debugResult = new uint[4];

                hashDebugBuffer.SetData(debugResult);

                solverShader.Dispatch(solverShader.FindKernel("DebugHash"), Mathf.CeilToInt((float)numHashes / numThreads), 1, 1);

                hashDebugBuffer.GetData(debugResult);

                uint usedHashBuckets = debugResult[0];
                uint maxSameHash = debugResult[1];

                Debug.Log($"Total buckets: {numHashes}, Used buckets: {usedHashBuckets}, Used rate: {(float)usedHashBuckets / numHashes * 100}%");
                Debug.Log($"Avg hash collision: {(float)numParticles / usedHashBuckets}, Max hash collision: {maxSameHash}");
            }

            solverShader.Dispatch(solverShader.FindKernel("PrefixSum1"), Mathf.CeilToInt((float)numHashes / numThreads), 1, 1);

            // @Important: Because of the way prefix sum algorithm implemented,
            // Currently maximum numHashes value is numThreads^2.
            Debug.Assert(numHashes <= numThreads*numThreads);
            solverShader.Dispatch(solverShader.FindKernel("PrefixSum2"), 1, 1, 1);

            solverShader.Dispatch(solverShader.FindKernel("PrefixSum3"), Mathf.CeilToInt((float)numHashes / numThreads), 1, 1);
            solverShader.Dispatch(solverShader.FindKernel("Sort"), Mathf.CeilToInt((float)numParticles / numThreads), 1, 1);
            solverShader.Dispatch(solverShader.FindKernel("CalcHashRange"), Mathf.CeilToInt((float)numHashes / numThreads), 1, 1);

            // Debug
            if (Input.GetKeyDown(KeyCode.C)) {
                uint[] debugResult = new uint[4];

                int[] values = new int[numParticles * 3];

                hashDebugBuffer.SetData(debugResult);

                solverShader.Dispatch(solverShader.FindKernel("DebugHash"), Mathf.CeilToInt((float)numHashes / numThreads), 1, 1);

                hashDebugBuffer.GetData(debugResult);

                uint totalAccessCount = debugResult[2];
                uint totalNeighborCount = debugResult[3];

                Debug.Log($"Total access: {totalAccessCount}, Avg access: {(float)totalAccessCount / numParticles}, Avg accept: {(float)totalNeighborCount / numParticles}");
                Debug.Log($"Average accept rate: {(float)totalNeighborCount / totalAccessCount * 100}%");

                hashValueDebugBuffer.GetData(values);

                HashSet<Vector3Int> set = new HashSet<Vector3Int>();
                for (int i = 0; i < numParticles; i++) {
                    Vector3Int vi = new Vector3Int(values[i*3+0], values[i*3+1], values[i*3+2]);
                    set.Add(vi);
                }

                Debug.Log($"Total unique hash keys: {set.Count}, Ideal bucket load: {(float)set.Count / numHashes * 100}%");
            }

            if (!paused) {
                for (int iter = 0; iter < 1; iter++) {
                    solverShader.Dispatch(solverShader.FindKernel("CalcPressure"), Mathf.CeilToInt((float)numParticles / 128), 1, 1);
                    solverShader.Dispatch(solverShader.FindKernel("CalcForces"), Mathf.CeilToInt((float)numParticles / 128), 1, 1);
                    solverShader.Dispatch(solverShader.FindKernel("CalcPCA"), Mathf.CeilToInt((float)numParticles / numThreads), 1, 1);
                    solverShader.Dispatch(solverShader.FindKernel("Step"), Mathf.CeilToInt((float)numParticles / numThreads), 1, 1);
                }

                solverFrame++;

                if (solverFrame > 1) {
                    totalFrameTime += Time.realtimeSinceStartupAsDouble - lastFrameTimestamp;
                }

                if (solverFrame == 400 || solverFrame == 1200) {
                    Debug.Log($"Avg frame time at #{solverFrame}: {totalFrameTime / (solverFrame-1) * 1000}ms.");
                }
            }

            lastFrameTimestamp = Time.realtimeSinceStartupAsDouble;
        }
    }

    void UpdateCommandBuffer() {
        if (!useGpuParticleRenderer || commandBuffer == null) {
            return;
        }

        commandBuffer.Clear();

        int[] worldPosBufferIds = new int[] {
            Shader.PropertyToID("worldPosBuffer1"),
            Shader.PropertyToID("worldPosBuffer2")
        };

        commandBuffer.GetTemporaryRT(worldPosBufferIds[0], Screen.width, Screen.height, 0, FilterMode.Point, RenderTextureFormat.ARGBFloat);
        commandBuffer.GetTemporaryRT(worldPosBufferIds[1], Screen.width, Screen.height, 0, FilterMode.Point, RenderTextureFormat.ARGBFloat);

        int depthId = Shader.PropertyToID("depthBuffer");
        commandBuffer.GetTemporaryRT(depthId, Screen.width, Screen.height, 32, FilterMode.Point, RenderTextureFormat.Depth);

        commandBuffer.SetRenderTarget((RenderTargetIdentifier)worldPosBufferIds[0], (RenderTargetIdentifier)depthId);
        commandBuffer.ClearRenderTarget(true, true, Color.clear);

        commandBuffer.DrawMeshInstancedIndirect(
            sphereMesh,
            0,  // submeshIndex
            renderMat,
            0,  // shaderPass
            sphereInstancedArgsBuffer
        );

        int depth2Id = Shader.PropertyToID("depth2Buffer");
        commandBuffer.GetTemporaryRT(depth2Id, Screen.width, Screen.height, 32, FilterMode.Point, RenderTextureFormat.Depth);

        commandBuffer.SetRenderTarget((RenderTargetIdentifier)worldPosBufferIds[0], (RenderTargetIdentifier)depth2Id);
        commandBuffer.ClearRenderTarget(true, true, Color.clear);

        commandBuffer.SetGlobalTexture("depthBuffer", depthId);

        commandBuffer.DrawMesh(
            screenQuadMesh,
            Matrix4x4.identity,
            renderMat,
            0, // submeshIndex
            1  // shaderPass
        );

        int normalBufferId = Shader.PropertyToID("normalBuffer");
        commandBuffer.GetTemporaryRT(normalBufferId, Screen.width, Screen.height, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf);

        int colorBufferId = Shader.PropertyToID("colorBuffer");
        commandBuffer.GetTemporaryRT(colorBufferId, Screen.width, Screen.height, 0, FilterMode.Point, RenderTextureFormat.RGHalf);

        commandBuffer.SetRenderTarget(new RenderTargetIdentifier[] { normalBufferId, colorBufferId }, (RenderTargetIdentifier)depth2Id);
        commandBuffer.ClearRenderTarget(false, true, Color.clear);

        commandBuffer.SetGlobalTexture("worldPosBuffer", worldPosBufferIds[0]);

        commandBuffer.DrawMeshInstancedIndirect(
            particleMesh,
            0,  // submeshIndex
            renderMat,
            2,  // shaderPass
            quadInstancedArgsBuffer
        );

        commandBuffer.SetGlobalTexture("normalBuffer", normalBufferId);
        commandBuffer.SetGlobalTexture("colorBuffer", colorBufferId);

        commandBuffer.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);

        commandBuffer.DrawMesh(
            screenQuadMesh,
            Matrix4x4.identity,
            renderMat,
            0, // submeshIndex
            3  // shaderPass
        );
    }

    void LateUpdate() {
        if (!useGpuParticleRenderer || !commandBufferAttached) {
            return;
        }

        Camera mainCamera = GetMainCamera();
        if (mainCamera == null) {
            return;
        }

        Matrix4x4 view = mainCamera.worldToCameraMatrix;

        Shader.SetGlobalMatrix("inverseV", view.inverse);
        Shader.SetGlobalMatrix("inverseP", mainCamera.projectionMatrix.inverse);
    }

    void OnDisable() {
        SetCommandBufferActive(false);

        if (hashesBuffer != null) hashesBuffer.Dispose();
        if (globalHashCounterBuffer != null) globalHashCounterBuffer.Dispose();
        if (localIndicesBuffer != null) localIndicesBuffer.Dispose();
        if (inverseIndicesBuffer != null) inverseIndicesBuffer.Dispose();
        if (particlesBuffer != null) particlesBuffer.Dispose();
        if (sortedBuffer != null) sortedBuffer.Dispose();
        if (forcesBuffer != null) forcesBuffer.Dispose();
        if (groupArrBuffer != null) groupArrBuffer.Dispose();
        if (hashDebugBuffer != null) hashDebugBuffer.Dispose();
        if (hashValueDebugBuffer != null) hashValueDebugBuffer.Dispose();
        if (meanBuffer != null) meanBuffer.Dispose();
        if (covBuffer != null) covBuffer.Dispose();
        if (principleBuffer != null) principleBuffer.Dispose();
        if (hashRangeBuffer != null) hashRangeBuffer.Dispose();

        if (quadInstancedArgsBuffer != null) quadInstancedArgsBuffer.Dispose();
        if (sphereInstancedArgsBuffer != null) sphereInstancedArgsBuffer.Dispose();
        if (commandBuffer != null) commandBuffer.Release();
        ReleaseRuntimeRenderMaterial();
        if (frozenProxyMaterial != null) Destroy(frozenProxyMaterial);
        if (frozenProxyMesh != null) Destroy(frozenProxyMesh);
        if (diagnosticMarkerMaterial != null) Destroy(diagnosticMarkerMaterial);
        if (diagnosticMarkerObject != null) Destroy(diagnosticMarkerObject);
        if (frozenProxyObject != null) Destroy(frozenProxyObject);
    }
}
