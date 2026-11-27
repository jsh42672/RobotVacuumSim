using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// 같은 카메라 행렬에서 앞에 보이는 물체의 정수 ID를 픽셀마다 기록한다.
internal sealed class ObjectExposureCounter : IDisposable
{
    sealed class Entry
    {
        public ObjectExposureResult description;
        public readonly List<(Renderer renderer, int submeshes)> meshes = new List<(Renderer, int)>();
        public Light spot;
        public float spotRadius;
    }

    readonly List<Entry> entries = new List<Entry>();
    readonly CommandBuffer commands = new CommandBuffer { name = "Robot camera object identities" };
    static readonly int ObjectId = Shader.PropertyToID("_SimulationObjectId");
    static readonly int SpotOrigin = Shader.PropertyToID("_SimulationSpotOrigin");
    static readonly int SpotDirection = Shader.PropertyToID("_SimulationSpotDirection");
    static readonly int SpotRight = Shader.PropertyToID("_SimulationSpotRight");
    static readonly int SpotUp = Shader.PropertyToID("_SimulationSpotUp");
    static readonly int SpotCookie = Shader.PropertyToID("_SimulationSpotCookie");
    Material material;
    RenderTexture target;
    public int Count => entries.Count;

    public void Begin(int width, int height)
    {
        entries.Clear();
        foreach (var manager in UnityEngine.Object.FindObjectsByType<FurnitureManager>(FindObjectsSortMode.InstanceID))
            foreach (var furniture in manager.Spawned)
            {
                if (furniture == null) continue;
                string kind = furniture.name.Replace("(Clone)", "").Replace("Furn_", "");
                Add(furniture, "furniture", kind, kind, "");
            }
        foreach (var clutter in UnityEngine.Object.FindObjectsByType<ClutterObject>(FindObjectsSortMode.InstanceID))
            Add(clutter.gameObject, "clutter", clutter.Kind, clutter.label, clutter.C3TrainingGroup);
        foreach (var negative in HardNegativeObject.Active)
        {
            if (negative == null) continue;
            string kind = negative.kind.ToString();
            var item = Add(negative.gameObject, "hard_negative", kind, kind, "");
            if (item != null && negative.kind == HardNegativeKind.LightPatch)
            {
                item.spot = negative.GetComponentInChildren<Light>();
                item.spotRadius = negative.Radius;
            }
        }
        if (material == null)
        {
            var shader = Resources.Load<Shader>("SimulationObjectIdentity");
            if (shader != null && shader.isSupported) material = new Material(shader);
            else Debug.LogWarning("[ObjectExposure] 물체 ID 셰이더를 사용할 수 없습니다.");
        }
        if (target != null && target.width == width && target.height == height) return;
        ReleaseTarget();
        target = new RenderTexture(width, height, 24, RenderTextureFormat.R8, RenderTextureReadWrite.Linear)
        {
            name = "Robot camera object identities", filterMode = FilterMode.Point
        };
        target.Create();
    }

    Entry Add(GameObject root, string category, string kind, string label, string group)
    {
        if (!root.activeInHierarchy) return null;
        if (Count >= byte.MaxValue)
        {
            Debug.LogWarning("[ObjectExposure] 회차당 기록 가능한 물체 255개를 초과했습니다.");
            return null;
        }
        var item = new Entry
        {
            description = new ObjectExposureResult
            {
                id = Count + 1, category = category, kind = kind,
                label = string.IsNullOrEmpty(label) ? kind : label, trainingGroup = group,
                position = root.transform.position
            }
        };
        foreach (var renderer in root.GetComponentsInChildren<Renderer>())
        {
            if (renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly || renderer.name == HardNegativeObject.ShadowName) continue;
            var mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh != null) item.meshes.Add((renderer, mesh.subMeshCount));
        }
        entries.Add(item);
        return item;
    }

    public RenderTexture Render(Camera camera)
    {
        if (Count == 0 || material == null || target == null || !target.IsCreated()) return null;
        commands.Clear();
        commands.SetRenderTarget(target);
        commands.ClearRenderTarget(true, true, Color.clear);
        commands.SetViewProjectionMatrices(camera.worldToCameraMatrix, GL.GetGPUProjectionMatrix(camera.projectionMatrix, true));
        foreach (var item in entries)
        {
            if (item.spot == null || !item.spot.isActiveAndEnabled) continue;
            var light = item.spot;
            var spot = light.transform;
            var position = spot.position;
            var direction = spot.forward;
            commands.SetGlobalFloat(ObjectId, item.description.id / 255f);
            commands.SetGlobalVector(SpotOrigin, new Vector4(position.x, position.y, position.z, light.range));
            commands.SetGlobalVector(SpotDirection, new Vector4(direction.x, direction.y, direction.z, Mathf.Tan(light.spotAngle * Mathf.Deg2Rad * 0.5f)));
            commands.SetGlobalVector(SpotRight, spot.right);
            commands.SetGlobalVector(SpotUp, spot.up);
            commands.SetGlobalTexture(SpotCookie, light.cookie != null ? light.cookie : Texture2D.whiteTexture);
            var center = item.description.position;
            float size = item.spotRadius * 2f;
            commands.DrawProcedural(Matrix4x4.TRS(center, Quaternion.identity, new Vector3(size, 1f, size)), material, 1, MeshTopology.Triangles, 6);
        }
        foreach (var item in entries)
        {
            commands.SetGlobalFloat(ObjectId, item.description.id / 255f);
            foreach (var (renderer, submeshes) in item.meshes)
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                    (camera.cullingMask & (1 << renderer.gameObject.layer)) == 0) continue;
                for (int sm = 0; sm < submeshes; sm++) commands.DrawRenderer(renderer, material, sm, 0);
            }
        }
        Graphics.ExecuteCommandBuffer(commands);
        return target;
    }

    public ObjectExposureResult[] NewResults()
    {
        var results = new ObjectExposureResult[Count];
        for (int i = 0; i < Count; i++) results[i] = entries[i].description;
        return results;
    }

    void ReleaseTarget()
    {
        if (target == null) return;
        target.Release();
        UnityEngine.Object.Destroy(target);
        target = null;
    }

    public void Dispose()
    {
        ReleaseTarget();
        commands.Dispose();
        if (material != null) UnityEngine.Object.Destroy(material);
    }
}

public struct ObjectExposureResult
{
    public int id, exposures, falsePositives, falseConfirmations;
    public string category, kind, label, trainingGroup;
    public Vector3 position;
}
