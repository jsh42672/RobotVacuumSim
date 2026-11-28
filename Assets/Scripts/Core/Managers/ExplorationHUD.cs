using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

/// <summary>
/// Exploration coverage HUD used for debugging autonomous movement.
/// </summary>
public class ExplorationHUD : MonoBehaviour
{
    [Header("References")]
    public BasicRobotNavMovement robotMovement;

    [Header("Visibility")]
    public bool visibleOnStart = false;
    public KeyCode toggleHudKey = KeyCode.F3;

    [Header("Coverage Tracking")]
    public float cellSize = 0.5f;
    public float explorationRadius = 0.5f;

    [Header("Speed Control")]
    public KeyCode speedToggleKey = KeyCode.BackQuote;
    public float[] speedLevels = { 1f, 2f, 5f };

    [Header("UI Style")]
    public float panelHeight = 52f;
    public Color fillColor = new Color(0.18f, 0.82f, 0.42f, 1f);
    public Color barBackColor = new Color(0.10f, 0.10f, 0.10f, 1f);
    public Color panelBackColor = new Color(0.04f, 0.04f, 0.04f, 0.92f);
    public Color labelColor = new Color(0.92f, 0.96f, 1f, 1f);

    private readonly HashSet<Vector2Int> navCells = new HashSet<Vector2Int>();
    private readonly HashSet<Vector2Int> exploredCells = new HashSet<Vector2Int>();
    private bool gridReady;
    private int speedIndex;
    private float baseFixedDeltaTime;
    private bool isVisible;

    private GameObject rootCanvas;
    private RectTransform fillRect;
    private Text progressLabel;
    private Text speedLabel;

    void Awake()
    {
        if (speedToggleKey == KeyCode.Tab) {
            speedToggleKey = KeyCode.BackQuote;
        }
    }

    void Start()
    {
        baseFixedDeltaTime = Time.fixedDeltaTime;
        BuildUI();
        SetVisible(visibleOnStart);
        StartCoroutine(DelayedGridBuild());
    }

    IEnumerator DelayedGridBuild()
    {
        yield return null;
        BuildGrid();
    }

    void BuildGrid()
    {
        NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
        if (tri.vertices == null || tri.vertices.Length == 0) {
            Debug.LogWarning("ExplorationHUD: no NavMesh data found. Coverage tracking disabled.");
            gridReady = true;
            return;
        }

        Bounds bounds = new Bounds(tri.vertices[0], Vector3.zero);
        foreach (Vector3 vertex in tri.vertices) {
            bounds.Encapsulate(vertex);
        }

        float sampleY = bounds.center.y;
        float snapRadius = cellSize * 0.76f;

        for (float x = bounds.min.x - cellSize; x <= bounds.max.x + cellSize; x += cellSize) {
            for (float z = bounds.min.z - cellSize; z <= bounds.max.z + cellSize; z += cellSize) {
                if (NavMesh.SamplePosition(new Vector3(x, sampleY, z), out _, snapRadius, NavMesh.AllAreas)) {
                    navCells.Add(ToCell(x, z));
                }
            }
        }

        gridReady = true;
    }

    void Update()
    {
        if (gridReady && robotMovement != null && Tracker() == null) {
            MarkExplored(robotMovement.transform.position);
        }

        if (Input.GetKeyDown(toggleHudKey)) {
            SetVisible(!isVisible);
        }

        if (Input.GetKeyDown(speedToggleKey)) {
            CycleSpeed();
        }

        RefreshUI();
    }

    void MarkExplored(Vector3 position)
    {
        int radiusInCells = Mathf.CeilToInt(explorationRadius / cellSize);
        Vector2Int center = ToCell(position.x, position.z);

        for (int dx = -radiusInCells; dx <= radiusInCells; dx++) {
            for (int dz = -radiusInCells; dz <= radiusInCells; dz++) {
                if (dx * dx + dz * dz > radiusInCells * radiusInCells) {
                    continue;
                }

                Vector2Int cell = new Vector2Int(center.x + dx, center.y + dz);
                if (navCells.Contains(cell)) {
                    exploredCells.Add(cell);
                }
            }
        }
    }

    Vector2Int ToCell(float x, float z)
    {
        return new Vector2Int(Mathf.RoundToInt(x / cellSize), Mathf.RoundToInt(z / cellSize));
    }

    // 순회율 추적기가 있으면 그 칸·기준(몸체 반경, 0.05m 칸)을 그대로 쓴다 — 표시와 기록 수치가 같아야 함
    ExplorationCoverageTracker Tracker() =>
        robotMovement != null ? (robotMovement.coverageTracker != null ? robotMovement.coverageTracker : robotMovement.GetComponent<ExplorationCoverageTracker>()) : null;

    float Coverage()
    {
        var t = Tracker();
        if (t != null) return t.GetCoveragePercent() / 100f;
        return navCells.Count > 0 ? (float)exploredCells.Count / navCells.Count : 0f;
    }

    int CoverageCellTotal()
    {
        var t = Tracker();
        return t != null ? t.ValidCellCount : navCells.Count;
    }

    void CycleSpeed()
    {
        speedIndex = (speedIndex + 1) % speedLevels.Length;
        float scale = speedLevels[speedIndex];
        Time.timeScale = scale;
        Time.fixedDeltaTime = baseFixedDeltaTime * scale;
    }

    void RefreshUI()
    {
        float pct = Coverage();

        if (fillRect != null) {
            fillRect.anchorMax = new Vector2(pct, 1f);
        }

        if (progressLabel != null) {
            string status = gridReady || Tracker() != null ? $"{pct * 100f:F1}%" : "측정 중...";
            progressLabel.text = $"탐색 완료 {status}   (몸체가 덮을 수 있는 바닥 {CoverageCellTotal()}칸 기준)";
        }

        if (speedLabel != null) {
            speedLabel.text = $"[{speedToggleKey}]\n배속: {Time.timeScale:F0}x";
        }
    }

    void SetVisible(bool visible)
    {
        isVisible = visible;
        if (rootCanvas != null) {
            rootCanvas.SetActive(visible);
        }
    }

    void BuildUI()
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        rootCanvas = new GameObject("ExplorationHUD_Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

        Canvas canvas = rootCanvas.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 998;

        CanvasScaler scaler = rootCanvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform panel = MakeRect("BottomPanel", rootCanvas.transform);
        panel.anchorMin = new Vector2(0f, 0f);
        panel.anchorMax = new Vector2(1f, 0f);
        panel.pivot = new Vector2(0.5f, 0f);
        panel.sizeDelta = new Vector2(0f, panelHeight);
        panel.anchoredPosition = Vector2.zero;
        MakeImage(panel.gameObject, panelBackColor, false);

        RectTransform barArea = MakeRect("BarArea", panel);
        barArea.anchorMin = new Vector2(0f, 0f);
        barArea.anchorMax = new Vector2(1f, 1f);
        barArea.offsetMin = new Vector2(16f, 10f);
        barArea.offsetMax = new Vector2(-184f, -10f);

        RectTransform barBackground = MakeRect("BarBackground", barArea);
        barBackground.anchorMin = Vector2.zero;
        barBackground.anchorMax = Vector2.one;
        barBackground.offsetMin = Vector2.zero;
        barBackground.offsetMax = Vector2.zero;
        MakeImage(barBackground.gameObject, barBackColor, false);

        fillRect = MakeRect("BarFill", barBackground);
        fillRect.anchorMin = new Vector2(0f, 0f);
        fillRect.anchorMax = new Vector2(0f, 1f);
        fillRect.offsetMin = Vector2.zero;
        fillRect.offsetMax = Vector2.zero;
        MakeImage(fillRect.gameObject, fillColor, false);

        RectTransform progressRect = MakeRect("ProgressLabel", barArea);
        progressRect.anchorMin = Vector2.zero;
        progressRect.anchorMax = Vector2.one;
        progressRect.offsetMin = Vector2.zero;
        progressRect.offsetMax = Vector2.zero;
        progressLabel = MakeText(progressRect.gameObject, font, 14, TextAnchor.MiddleCenter, labelColor);
        Shadow shadow = progressRect.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.9f);
        shadow.effectDistance = new Vector2(1f, -1f);

        RectTransform speedButtonRect = MakeRect("SpeedButton", panel);
        speedButtonRect.anchorMin = new Vector2(1f, 0f);
        speedButtonRect.anchorMax = new Vector2(1f, 1f);
        speedButtonRect.offsetMin = new Vector2(-172f, 8f);
        speedButtonRect.offsetMax = new Vector2(-12f, -8f);

        Image speedButtonImage = MakeImage(speedButtonRect.gameObject, new Color(0.12f, 0.22f, 0.44f, 0.95f), true);
        Button speedButton = speedButtonRect.gameObject.AddComponent<Button>();
        speedButton.targetGraphic = speedButtonImage;
        speedButton.onClick.AddListener(CycleSpeed);

        ColorBlock colors = speedButton.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.4f, 1.4f, 1.4f, 1f);
        colors.pressedColor = new Color(0.6f, 0.6f, 0.6f, 1f);
        speedButton.colors = colors;

        RectTransform speedLabelRect = MakeRect("SpeedLabel", speedButtonRect);
        speedLabelRect.anchorMin = Vector2.zero;
        speedLabelRect.anchorMax = Vector2.one;
        speedLabelRect.offsetMin = Vector2.zero;
        speedLabelRect.offsetMax = Vector2.zero;
        speedLabel = MakeText(speedLabelRect.gameObject, font, 13, TextAnchor.MiddleCenter, labelColor);
    }

    RectTransform MakeRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    Image MakeImage(GameObject go, Color color, bool raycast)
    {
        Image image = go.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = raycast;
        return image;
    }

    Text MakeText(GameObject go, Font font, int size, TextAnchor anchor, Color color)
    {
        Text text = go.AddComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.alignment = anchor;
        text.color = color;
        text.raycastTarget = false;
        return text;
    }
}


