using UnityEngine;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(Renderer))]
public sealed class MetaballLiquidFloorContact : MonoBehaviour
{
    [Header("Floor Contact")]
    [SerializeField] private Renderer floorRenderer;
    [SerializeField] private bool autoFindFloor = true;
    [SerializeField, Range(-0.025f, 0.02f)] private float floorContactOffset = 0.0008f;

    [Header("Liquid Thickness")]
    [SerializeField] private bool constrainWorldThickness = true;
    [SerializeField, Range(0.005f, 0.16f)] private float targetWorldThickness = 0.045f;

    [Header("Editor Update")]
    [SerializeField] private bool applyInEditMode = true;

    private Renderer liquidRenderer;
    private MeshFilter meshFilter;
    private bool applying;

    private void OnEnable()
    {
        CacheComponents();
        ApplyContact();
    }

    private void OnValidate()
    {
        floorContactOffset = Mathf.Clamp(floorContactOffset, 0f, 0.02f);
        targetWorldThickness = Mathf.Clamp(targetWorldThickness, 0.005f, 0.16f);

        if (!isActiveAndEnabled)
        {
            return;
        }

        CacheComponents();
        ApplyContact();
    }

    private void LateUpdate()
    {
        if (ShouldApplyContinuously(Application.isPlaying))
        {
            ApplyContact();
        }
    }

    public float ContactOffset
    {
        get => floorContactOffset;
        set
        {
            floorContactOffset = Mathf.Clamp(value, -0.025f, 0.02f);
            ApplyContact();
        }
    }

    public void Configure(Renderer floor, float worldThickness, float contactOffset)
    {
        floorRenderer = floor;
        targetWorldThickness = Mathf.Clamp(worldThickness, 0.005f, 0.16f);
        floorContactOffset = Mathf.Clamp(contactOffset, -0.025f, 0.02f);
        constrainWorldThickness = true;
        ApplyContact();
    }

    private bool ShouldApplyContinuously(bool isPlaying)
    {
        return !isPlaying && applyInEditMode;
    }

    private void CacheComponents()
    {
        if (liquidRenderer == null)
        {
            liquidRenderer = GetComponent<Renderer>();
        }

        if (meshFilter == null)
        {
            meshFilter = GetComponent<MeshFilter>();
        }
    }

    private void ApplyContact()
    {
        if (applying)
        {
            return;
        }

        CacheComponents();
        if (liquidRenderer == null)
        {
            return;
        }

        applying = true;
        try
        {
            if (floorRenderer == null && autoFindFloor)
            {
                floorRenderer = FindBestFloorRenderer();
            }

            if (constrainWorldThickness)
            {
                ApplyWorldThickness();
            }

            if (floorRenderer == null)
            {
                return;
            }

            Bounds floorBounds = floorRenderer.bounds;
            Bounds liquidBounds = liquidRenderer.bounds;
            float targetBottom = floorBounds.max.y + floorContactOffset;
            float yDelta = targetBottom - liquidBounds.min.y;

            if (Mathf.Abs(yDelta) > 0.00005f)
            {
                transform.position += Vector3.up * yDelta;
            }
        }
        finally
        {
            applying = false;
        }
    }

    private void ApplyWorldThickness()
    {
        if (meshFilter == null || meshFilter.sharedMesh == null)
        {
            return;
        }

        Bounds localBounds = meshFilter.sharedMesh.bounds;
        if (localBounds.size.y <= 0.0001f)
        {
            return;
        }

        float parentWorldY = transform.parent != null ? Mathf.Abs(transform.parent.lossyScale.y) : 1f;
        if (parentWorldY <= 0.0001f)
        {
            parentWorldY = 1f;
        }

        Vector3 localScale = transform.localScale;
        float targetLocalY = targetWorldThickness / (localBounds.size.y * parentWorldY);
        if (Mathf.Abs(localScale.y - targetLocalY) > 0.00005f)
        {
            localScale.y = targetLocalY;
            transform.localScale = localScale;
        }
    }

    private Renderer FindBestFloorRenderer()
    {
        Renderer[] renderers = FindObjectsByType<Renderer>();
        Renderer best = null;
        float bestScore = float.NegativeInfinity;
        Vector3 liquidCenter = liquidRenderer.bounds.center;

        foreach (Renderer candidate in renderers)
        {
            if (candidate == null || candidate == liquidRenderer || !candidate.enabled)
            {
                continue;
            }

            string lowerName = candidate.name.ToLowerInvariant();
            bool nameLooksLikeFloor = lowerName.Contains("floor")
                || lowerName.Contains("ground")
                || lowerName.Contains("tile");

            Bounds bounds = candidate.bounds;
            float verticalDistance = liquidCenter.y - bounds.max.y;
            if (verticalDistance < -0.1f || verticalDistance > 1.5f)
            {
                continue;
            }

            float horizontalDistance = Vector2.Distance(
                new Vector2(liquidCenter.x, liquidCenter.z),
                new Vector2(bounds.center.x, bounds.center.z));
            float footprintArea = Mathf.Max(0.001f, bounds.size.x * bounds.size.z);
            float score = (nameLooksLikeFloor ? 1000f : 0f) + footprintArea - horizontalDistance * 2f - Mathf.Abs(verticalDistance) * 20f;

            if (score > bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }

        return best;
    }
}
