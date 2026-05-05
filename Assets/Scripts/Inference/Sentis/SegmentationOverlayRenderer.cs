using UnityEngine;
using UnityEngine.UI;

public class SegmentationOverlayRenderer : MonoBehaviour
{
    [Header("References")]
    public RobotViewSegmentationDetector detector;
    public RawImage overlayImage;

    [Header("Settings")]
    [Range(0f, 1f)]
    public float overlayAlpha = 0.5f;
    public bool showOverlay = true;

    void Start()
    {
        ApplyTexture();
    }

    void Update()
    {
        ApplyTexture();

        if (overlayImage != null) {
            overlayImage.color = new Color(1f, 1f, 1f, showOverlay ? overlayAlpha : 0f);
        }
    }

    [ContextMenu("Toggle Overlay")]
    public void ToggleOverlay() => showOverlay = !showOverlay;

    void ApplyTexture()
    {
        if (overlayImage != null && detector != null && detector.outputMaskTexture != null) {
            overlayImage.texture = detector.outputMaskTexture;
        }
    }
}
