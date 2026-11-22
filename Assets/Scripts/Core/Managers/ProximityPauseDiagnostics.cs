public struct ProximityPauseSummary
{
    public string liquidName;
    public int inferenceSamples;
    public bool hadVisibleGroundTruth;
    public bool hadRawCandidate;
    public bool hadAcceptedMask;
    public bool hadPostProcessingRejection;
    public bool hadGtValidationPass;
    public bool hadGtValidationFailure;
    public bool registeredDetection;
    public float bestConfidence;
    public float bestRawConfidence;
    public float maxGroundTruthPixelRatio;
    public float maxRawPixelRatio;
    public float bestF1;
    public string lastRawRejectionReason;
    public string lastRawRejectionCategory;

    public string ToLogString()
    {
        return
            $"liquid={liquidName} samples={inferenceSamples} " +
            $"visibleGT={hadVisibleGroundTruth} raw={hadRawCandidate} acceptedMask={hadAcceptedMask} " +
            $"postReject={hadPostProcessingRejection} gtPass={hadGtValidationPass} gtFail={hadGtValidationFailure} " +
            $"registered={registeredDetection} bestConf={bestConfidence:F3} bestRaw={bestRawConfidence:F3} " +
            $"maxGT={maxGroundTruthPixelRatio:F5} maxRaw={maxRawPixelRatio:F5} bestF1={bestF1:F3} " +
            $"lastReject={lastRawRejectionReason} rejectCategory={lastRawRejectionCategory}";
    }
}

public sealed class ProximityPauseDiagnostics
{
    public bool IsInPause { get; private set; }
    public int TotalPauseCount { get; private set; }
    public int PausesWithVisibleGroundTruth { get; private set; }
    public int PausesWithRawCandidate { get; private set; }
    public int PausesWithAcceptedMask { get; private set; }
    public int PausesWithPostProcessingRejection { get; private set; }
    public int PausesRejectedByMinArea { get; private set; }
    public int PausesRejectedByMaxArea { get; private set; }
    public int PausesRejectedByGeometry { get; private set; }
    public int PausesRejectedByEdge { get; private set; }
    public int PausesRejectedByNoPixels { get; private set; }
    public int PausesRejectedByUnknownReason { get; private set; }
    public int PausesWithGtValidationPass { get; private set; }
    public int PausesWithGtValidationFailure { get; private set; }
    public int PausesWithRegisteredDetection { get; private set; }

    ProximityPauseSummary current;

    public void Reset()
    {
        IsInPause = false;
        TotalPauseCount = 0;
        PausesWithVisibleGroundTruth = 0;
        PausesWithRawCandidate = 0;
        PausesWithAcceptedMask = 0;
        PausesWithPostProcessingRejection = 0;
        PausesRejectedByMinArea = 0;
        PausesRejectedByMaxArea = 0;
        PausesRejectedByGeometry = 0;
        PausesRejectedByEdge = 0;
        PausesRejectedByNoPixels = 0;
        PausesRejectedByUnknownReason = 0;
        PausesWithGtValidationPass = 0;
        PausesWithGtValidationFailure = 0;
        PausesWithRegisteredDetection = 0;
        current = default;
    }

    public void BeginPause(string liquidName)
    {
        IsInPause = true;
        current = new ProximityPauseSummary {
            liquidName = string.IsNullOrWhiteSpace(liquidName) ? "unknown" : liquidName,
            bestConfidence = -1f,
            bestRawConfidence = -1f,
            lastRawRejectionReason = string.Empty,
            lastRawRejectionCategory = string.Empty
        };
    }

    public void ObserveResult(
        RobotViewSegmentationResult result,
        float visibleGroundTruthThreshold,
        bool gtValidationPass,
        bool registeredDetection)
    {
        if (!IsInPause) {
            BeginPause("unknown");
        }

        current.inferenceSamples++;

        if (result == null) {
            return;
        }

        RobotViewSegmentationMetrics metrics = result.metrics ?? new RobotViewSegmentationMetrics();
        current.bestConfidence = UnityEngine.Mathf.Max(current.bestConfidence, result.confidence);
        current.bestRawConfidence = UnityEngine.Mathf.Max(current.bestRawConfidence, result.rawConfidence);
        current.maxRawPixelRatio = UnityEngine.Mathf.Max(current.maxRawPixelRatio, result.rawLiquidPixelRatio);
        current.bestF1 = UnityEngine.Mathf.Max(current.bestF1, metrics.f1Score);

        if (result.hasGroundTruthMetrics) {
            current.maxGroundTruthPixelRatio = UnityEngine.Mathf.Max(
                current.maxGroundTruthPixelRatio,
                metrics.groundTruthLiquidPixelRatio);
            if (metrics.groundTruthLiquidPixelRatio >= visibleGroundTruthThreshold) {
                current.hadVisibleGroundTruth = true;
            }
        }

        string rawReason = result.rawRejectionReason ?? string.Empty;
        string rawCategory = CategorizeRawRejectionReason(rawReason);

        if (result.hasRawCandidate) {
            current.hadRawCandidate = true;
            if (!IsAcceptedRawReason(rawReason)) {
                current.lastRawRejectionReason = rawReason;
                current.lastRawRejectionCategory = rawCategory;
            }
        }
        else if (!string.IsNullOrWhiteSpace(rawReason)) {
            current.lastRawRejectionReason = rawReason;
            current.lastRawRejectionCategory = rawCategory;
        }

        if (result.HasLiquid) {
            current.hadAcceptedMask = true;
        }

        if (result.hasRawCandidate && !result.HasLiquid) {
            current.hadPostProcessingRejection = true;
        }

        if (gtValidationPass) {
            current.hadGtValidationPass = true;
        }
        else if (result.HasLiquid && result.hasGroundTruthMetrics) {
            current.hadGtValidationFailure = true;
        }

        if (registeredDetection) {
            current.registeredDetection = true;
        }
    }

    public ProximityPauseSummary EndPause()
    {
        if (!IsInPause) {
            return current;
        }

        IsInPause = false;
        TotalPauseCount++;
        if (current.hadVisibleGroundTruth) PausesWithVisibleGroundTruth++;
        if (current.hadRawCandidate) PausesWithRawCandidate++;
        if (current.hadAcceptedMask) PausesWithAcceptedMask++;
        if (current.hadPostProcessingRejection) PausesWithPostProcessingRejection++;
        if (current.hadPostProcessingRejection || current.lastRawRejectionCategory == "no_pixels") {
            CountRejectionCategory(current.lastRawRejectionCategory);
        }
        if (current.hadGtValidationPass) PausesWithGtValidationPass++;
        if (current.hadGtValidationFailure) PausesWithGtValidationFailure++;
        if (current.registeredDetection) PausesWithRegisteredDetection++;
        return current;
    }

    public static string CategorizeRawRejectionReason(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) {
            return string.Empty;
        }

        if (Contains(reason, "accepted")) {
            return "accepted";
        }

        if (Contains(reason, "no pixels")) {
            return "no_pixels";
        }

        if (Contains(reason, "below minimum")) {
            return "min_area";
        }

        if (Contains(reason, "above maximum")) {
            return "max_area";
        }

        if (Contains(reason, "bbox")) {
            return "geometry";
        }

        if (Contains(reason, "edge")) {
            return "edge";
        }

        return "unknown";
    }

    static bool Contains(string value, string text)
    {
        return value.IndexOf(text, System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static bool IsAcceptedRawReason(string reason)
    {
        return CategorizeRawRejectionReason(reason) == "accepted";
    }

    void CountRejectionCategory(string category)
    {
        switch (category) {
            case "min_area":
                PausesRejectedByMinArea++;
                break;
            case "max_area":
                PausesRejectedByMaxArea++;
                break;
            case "geometry":
                PausesRejectedByGeometry++;
                break;
            case "edge":
                PausesRejectedByEdge++;
                break;
            case "no_pixels":
                PausesRejectedByNoPixels++;
                break;
            case "":
                break;
            default:
                PausesRejectedByUnknownReason++;
                break;
        }
    }
}
