public static class ProximityPauseEventCsv
{
    public const string Header =
        "session_start_utc,pause_index,elapsed_sec,sim_time_sec," +
        "robot_pos_x,robot_pos_z," +
        "model_type,model_file,liquid_type,floor,lighting," +
        "liquid_name,inference_samples," +
        "visible_gt,raw_candidate,accepted_mask,post_reject,gt_pass,gt_fail,registered," +
        "best_confidence,best_raw_confidence,max_gt_pixel_ratio,max_raw_pixel_ratio,best_f1," +
        "last_reject_reason,reject_category";

    public static string ToCsvLine(
        string sessionStartUtc,
        int pauseIndex,
        float elapsedSeconds,
        float simTimeSeconds,
        float robotPosX,
        float robotPosZ,
        string modelType,
        string modelFile,
        string liquidType,
        string floor,
        string lighting,
        ProximityPauseSummary summary)
    {
        return
            $"{CsvEscape(sessionStartUtc)},{pauseIndex},{elapsedSeconds:F2},{simTimeSeconds:F2}," +
            $"{robotPosX:F2},{robotPosZ:F2}," +
            $"{CsvEscape(modelType)},{CsvEscape(modelFile)},{CsvEscape(liquidType)},{CsvEscape(floor)},{CsvEscape(lighting)}," +
            $"{CsvEscape(summary.liquidName)},{summary.inferenceSamples}," +
            $"{Bool(summary.hadVisibleGroundTruth)},{Bool(summary.hadRawCandidate)},{Bool(summary.hadAcceptedMask)}," +
            $"{Bool(summary.hadPostProcessingRejection)},{Bool(summary.hadGtValidationPass)},{Bool(summary.hadGtValidationFailure)}," +
            $"{Bool(summary.registeredDetection)}," +
            $"{summary.bestConfidence:F3},{summary.bestRawConfidence:F3}," +
            $"{summary.maxGroundTruthPixelRatio:F5},{summary.maxRawPixelRatio:F5},{summary.bestF1:F3}," +
            $"{CsvEscape(summary.lastRawRejectionReason)},{CsvEscape(summary.lastRawRejectionCategory)}";
    }

    static string Bool(bool value)
    {
        return value ? "1" : "0";
    }

    static string CsvEscape(string value)
    {
        if (string.IsNullOrEmpty(value)) {
            return "";
        }

        if (value.Contains(",") || value.Contains("\"") || value.Contains("\n") || value.Contains("\r")) {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        return value;
    }
}
