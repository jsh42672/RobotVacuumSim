using UnityEngine;

public class MetaballDropController : MonoBehaviour
{
    [Header("Drop Path")]
    [SerializeField] private Vector3 startPosition = new(0f, 2.1f, 0f);
    [SerializeField] private Vector3 impactPosition = new(0f, 0.32f, 0f);
    [SerializeField] private Vector3 settledPosition = new(0f, 0.12f, 0f);

    [Header("Scale States")]
    [SerializeField] private Vector3 fallingStartScale = new(1.7f, 1.7f, 1.7f);
    [SerializeField] private Vector3 fallingEndScale = new(1.35f, 3.1f, 1.35f);
    [SerializeField] private Vector3 impactSpreadScale = new(4.7f, 0.92f, 3.8f);
    [SerializeField] private Vector3 settledScale = new(4.7f, 0.92f, 3.8f);

    [Header("Timing")]
    [SerializeField, Min(0.01f)] private float fallDuration = 0.9f;
    [SerializeField, Min(0.01f)] private float impactDuration = 0.18f;
    [SerializeField, Min(0.01f)] private float settleDuration = 0.42f;
    [SerializeField] private bool playOnEnable = true;
    [SerializeField] private bool freezeMetaballOnSettled = true;

    [Header("Editor Preview")]
    [SerializeField] private bool showSettledInEditMode = false;

    private float elapsed;
    private bool isPlaying;

    private void OnEnable()
    {
        if (playOnEnable && Application.isPlaying)
        {
            RestartDrop();
            return;
        }

        ApplyConfiguredPreviewState();
    }

    private void OnValidate()
    {
        fallDuration = Mathf.Max(0.01f, fallDuration);
        impactDuration = Mathf.Max(0.01f, impactDuration);
        settleDuration = Mathf.Max(0.01f, settleDuration);

        if (!Application.isPlaying)
        {
            ApplyConfiguredPreviewState();
        }
    }

    private void Update()
    {
        if (!Application.isPlaying || !isPlaying)
        {
            return;
        }

        elapsed += Time.deltaTime;
        ApplyTimeline(elapsed);
    }

    public void RestartDrop()
    {
        elapsed = 0f;
        isPlaying = true;
        RecenterPathToCurrentHorizontalPosition();
        FreezeMetaballIfNeeded();
        ApplyTimeline(0f);
    }

    public void Configure(
        Vector3 newStartPosition,
        Vector3 newImpactPosition,
        Vector3 newSettledPosition,
        Vector3 newFallingStartScale,
        Vector3 newFallingEndScale,
        Vector3 newImpactSpreadScale,
        Vector3 newSettledScale,
        bool resetTransform = true)
    {
        startPosition = newStartPosition;
        impactPosition = newImpactPosition;
        settledPosition = newSettledPosition;
        fallingStartScale = newFallingStartScale;
        fallingEndScale = newFallingEndScale;
        impactSpreadScale = newImpactSpreadScale;
        settledScale = newSettledScale;
        if (resetTransform)
        {
            ApplyConfiguredPreviewState();
        }
    }

    public void ApplySettledState()
    {
        isPlaying = false;
        transform.localPosition = settledPosition;
        transform.localScale = settledScale;
        FreezeMetaballIfNeeded();
    }

    public void SetShowSettledInEditMode(bool enabled)
    {
        showSettledInEditMode = enabled;
        if (!Application.isPlaying)
        {
            ApplyConfiguredPreviewState();
        }
    }

    private void ApplyInitialState()
    {
        if (!Application.isPlaying)
        {
            RecenterPathToCurrentHorizontalPosition();
        }

        transform.localPosition = startPosition;
        transform.localScale = fallingStartScale;
    }

    private void ApplyConfiguredPreviewState()
    {
        if (!Application.isPlaying && showSettledInEditMode)
        {
            RecenterPathToCurrentHorizontalPosition();
            ApplySettledState();
            return;
        }

        ApplyInitialState();
    }

    private void RecenterPathToCurrentHorizontalPosition()
    {
        Vector3 currentPosition = transform.localPosition;
        startPosition.x = currentPosition.x;
        startPosition.z = currentPosition.z;
        impactPosition.x = currentPosition.x;
        impactPosition.z = currentPosition.z;
        settledPosition.x = currentPosition.x;
        settledPosition.z = currentPosition.z;
    }

    private void ApplyTimeline(float time)
    {
        if (time <= fallDuration)
        {
            float t = EaseInQuadratic(time / fallDuration);
            transform.localPosition = Vector3.LerpUnclamped(startPosition, impactPosition, t);
            transform.localScale = Vector3.LerpUnclamped(fallingStartScale, fallingEndScale, Smooth01(t));
            return;
        }

        time -= fallDuration;
        if (time <= impactDuration)
        {
            float t = SpringOut(time / impactDuration);
            transform.localPosition = Vector3.LerpUnclamped(impactPosition, settledPosition, Smooth01(time / impactDuration));
            transform.localScale = Vector3.LerpUnclamped(fallingEndScale, impactSpreadScale, t);
            return;
        }

        time -= impactDuration;
        if (time <= settleDuration)
        {
            float t = Smooth01(time / settleDuration);
            transform.localPosition = settledPosition;
            transform.localScale = Vector3.LerpUnclamped(impactSpreadScale, settledScale, t);
            return;
        }

        ApplySettledState();
    }

    private static float Smooth01(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - (2f * t));
    }

    private static float EaseInQuadratic(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t;
    }

    private static float SpringOut(float t)
    {
        t = Mathf.Clamp01(t);
        float overshoot = Mathf.Sin(t * Mathf.PI) * 0.08f;
        return Smooth01(t) + overshoot;
    }

    private void FreezeMetaballIfNeeded()
    {
        if (!freezeMetaballOnSettled || !TryGetComponent(out MCBlob blob))
        {
            return;
        }

        blob.FreezeMesh();
    }
}
