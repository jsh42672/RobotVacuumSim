using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>한 회차 결과(조건 + 지표)</summary>
public sealed class RunRecord
{
    public int index, seed, furniture, liquidCount, water, cola, negCount;
    public string model = "", room = "", floor = "", negKinds = "", endReason = "";
    public string robotStart = "", liquidPos = "", negPos = "";
    public float coverage;
    public LiveGtScorer.Metrics m = new LiveGtScorer.Metrics();

    public string ConditionKey => room + "|" + floor + "|" + robotStart + "|" + liquidPos + "|" + negPos;
    /// <summary>갇힘(30초 동안 순회율 증가 1%p 미만)으로 끝난 회차 — 요약에서 따로 셈</summary>
    public bool Stuck => endReason == "stuck";
    /// <summary>시뮬레이션 시간 기준 초당 추론이 27 미만(배속에서 추론이 따라오지 못함)</summary>
    public bool InferWarn => !double.IsNaN(m.inferPerSimSec) && m.inferPerSimSec < RepeatTestRunner.MinSimInferPerSec;
}

/// <summary>실행 묶음(단일 = 1행). 저장 폴더 outputs/runs/&lt;날짜시각&gt;/ (빌드는 persistentDataPath/runs)</summary>
public sealed class RunSet
{
    public string outDir = "", model = "", startedAt = "";
    public bool repeat; public int planned; public int baseSeed; public int timeScale = 1;
    public readonly List<RunRecord> records = new List<RunRecord>();
    public bool finished;

    static readonly CultureInfo CI = CultureInfo.InvariantCulture;
    static string D(double v, string f = "F4") => double.IsNaN(v) || double.IsInfinity(v) ? "" : v.ToString(f, CI);
    static string Q(string s) => "\"" + (s ?? "").Replace("\"", "'") + "\"";

    public static string NewOutDir()
    {
        string root = Application.isEditor ? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "outputs", "runs")) : Path.Combine(Application.persistentDataPath, "runs");
        string dir = Path.Combine(root, DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        Directory.CreateDirectory(dir);
        return dir.Replace('\\', '/');
    }

    public const string Header = "run,seed,model,room,floor,furniture,liquids,water,cola,neg_count,neg_kinds,iou,iou_median,precision,recall,detect_rate,liquids_detected,fp_rate,fp_count,empty_infer,visible_infer,inferences,first_detect_s,fps,fps_low1,infer_per_s,latency_ms,latency_p95_ms,coverage,duration_s,end_reason,detect_rate_seen,liquids_seen,liquids_seen_detected,stuck,time_scale,sim_duration_s,infer_per_sim_s,latency_sim_ms,infer_warn";

    public static string Row(RunRecord r)
    {
        var m = r.m;
        return r.index + "," + r.seed + "," + Q(r.model) + "," + r.room + "," + Q(r.floor) + "," + r.furniture + "," + r.liquidCount + "," + r.water + "," + r.cola + "," + r.negCount + "," + Q(r.negKinds) + "," +
               D(m.iouMean) + "," + D(m.iouMedian) + "," + D(m.precision) + "," + D(m.recall) + "," + D(m.DetectRate) + "," + m.liquidsDetected + "," + D(m.fpRate) + "," + m.falsePositives + "," + m.empty + "," + m.visible + "," + m.inferences + "," +
               D(m.firstDetectS, "F2") + "," + D(m.fpsMean, "F1") + "," + D(m.fpsLow1, "F1") + "," + D(m.inferPerSec, "F2") + "," + D(m.latencyMean, "F1") + "," + D(m.latencyP95, "F1") + "," + D(r.coverage / 100.0, "F3") + "," + D(m.durationS, "F1") + "," + r.endReason + "," +
               D(m.DetectRateSeen) + "," + m.liquidsSeen + "," + m.liquidsSeenDetected + "," + (r.Stuck ? 1 : 0) + "," +
               D(m.timeScale, "F2") + "," + D(m.simDurationS, "F1") + "," + D(m.inferPerSimSec, "F2") + "," + D(m.latencySimMean, "F1") + "," + (r.InferWarn ? 1 : 0);
    }

    public void Begin()
    {
        outDir = NewOutDir(); startedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        File.WriteAllText(Path.Combine(outDir, "runs.csv"), Header + "\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "conditions.csv"), "run,seed,room,floor,robot_start,liquids,negatives\n", new UTF8Encoding(false));
    }

    public void Append(RunRecord r)
    {
        records.Add(r);
        if (string.IsNullOrEmpty(outDir)) return;
        File.AppendAllText(Path.Combine(outDir, "runs.csv"), Row(r) + "\n", new UTF8Encoding(false));
        File.AppendAllText(Path.Combine(outDir, "conditions.csv"), r.index + "," + r.seed + "," + r.room + "," + Q(r.floor) + "," + Q(r.robotStart) + "," + Q(r.liquidPos) + "," + Q(r.negPos) + "\n", new UTF8Encoding(false));
    }

    public struct Stat { public double mean, std, min, max; public int n; }

    public static Stat Of(IEnumerable<double> xs)
    {
        var a = new List<double>(); foreach (var x in xs) if (!double.IsNaN(x) && !double.IsInfinity(x)) a.Add(x);
        var s = new Stat { n = a.Count, mean = double.NaN, std = double.NaN, min = double.NaN, max = double.NaN };
        if (a.Count == 0) return s;
        double sum = 0; foreach (var x in a) sum += x; s.mean = sum / a.Count;
        double v = 0; foreach (var x in a) v += (x - s.mean) * (x - s.mean);
        s.std = a.Count > 1 ? Math.Sqrt(v / (a.Count - 1)) : 0.0;
        s.min = a[0]; s.max = a[0]; foreach (var x in a) { s.min = Math.Min(s.min, x); s.max = Math.Max(s.max, x); }
        return s;
    }

    public static readonly (string key, string label, Func<RunRecord, double> get, bool pct)[] Metrics =
    {
        ("iou", "IoU", r => r.m.iouMean, false),
        ("precision", "precision", r => r.m.precision, false),
        ("recall", "recall", r => r.m.recall, false),
        ("detect_rate", "감지율(전체 액체)", r => r.m.DetectRate, true),
        ("detect_rate_seen", "감지율(시야에 든 액체)", r => r.m.DetectRateSeen, true),
        ("fp_rate", "오탐률", r => r.m.fpRate, true),
        ("first_detect_s", "첫 감지(s)", r => r.m.firstDetectS, false),
        ("fps", "화면 FPS", r => r.m.fpsMean, false),
        ("fps_low1", "1% low", r => r.m.fpsLow1, false),
        ("infer_per_s", "초당 추론(실제)", r => r.m.inferPerSec, false),
        ("infer_per_sim_s", "초당 추론(시뮬)", r => r.m.inferPerSimSec, false),
        ("latency_ms", "지연(실제 ms)", r => r.m.latencyMean, false),
        ("latency_sim_ms", "지연(시뮬 ms)", r => r.m.latencySimMean, false),
        ("coverage", "순회율", r => r.coverage / 100.0, true),
    };

    public Stat StatOf(Func<RunRecord, double> get, bool excludeStuck = false) { var l = new List<double>(); foreach (var r in records) if (!(excludeStuck && r.Stuck)) l.Add(get(r)); return Of(l); }
    public int StuckCount { get { int n = 0; foreach (var r in records) if (r.Stuck) n++; return n; } }

    public void WriteSummary()
    {
        if (string.IsNullOrEmpty(outDir)) return;
        var csv = new StringBuilder("metric,mean,std,min,max,n\n");
        var md = new StringBuilder();
        md.AppendLine("# 실행 요약 (" + startedAt + ")");
        md.AppendLine();
        md.AppendLine("- 모델: " + model + " · " + (repeat ? "반복 " + records.Count + "/" + planned + "회, 시작 시드 " + baseSeed : "단일 실행"));
        md.AppendLine("- 정의: IoU = GT 가 화면 0.25% 이상인 추론의 평균, precision/recall = 그 추론들의 픽셀 합산, 오탐률 = GT 0 인 추론 중 예측이 있는 비율, 감지율 = 액체 화면 영역 안 예측∩GT 0.1% 이상 1회 이상, FPS = 1000/평균 프레임 ms, 1% low = 1000/p99, 지연 = 캡처→표시");
        int warns = 0; var warnRuns = new List<string>(); foreach (var r in records) if (r.InferWarn) { warns++; warnRuns.Add(r.index.ToString()); }
        md.AppendLine("- 배속 " + timeScale + "x (Time.timeScale, 로봇 속도 그대로). 회차 시간·갇힘 판정·첫 감지는 시뮬레이션 초. 추론 목표 = 시뮬레이션 초당 30회(실제 " + (30 * timeScale) + "회/s). **시뮬 기준 초당 추론 " + RepeatTestRunner.MinSimInferPerSec + " 미만 경고 " + warns + "회**" + (warns > 0 ? " (회차 " + string.Join(", ", warnRuns) + ")" : ""));
        md.AppendLine("- 감지율 두 가지: 전체 액체 기준 / 로봇 카메라 시야에 든 액체 기준(그 액체 GT 가 화면 0.25% 이상인 추론이 1회 이상)");
        md.AppendLine("- GT 는 가구 가림을 반영하지 않음(가구 수는 runs.csv 에 기록)");
        var stuckRuns = new List<string>(); foreach (var r in records) if (r.Stuck) stuckRuns.Add(r.index + "(시드 " + r.seed + ")");
        int ends(string e) { int n = 0; foreach (var r in records) if (r.endReason == e) n++; return n; }
        md.AppendLine("- 종료 사유: 순회 완료 " + ends("coverage") + " · 시간 제한 " + ends("time_limit") + " · **갇힘 " + StuckCount + "**" + (stuckRuns.Count > 0 ? " (" + string.Join(", ", stuckRuns) + ")" : "") + " · 중단 " + ends("stopped") + " — 갇힘 = 30초 동안 순회율 증가 1%p 미만");
        md.AppendLine();
        md.AppendLine("| 지표 | 전체: 평균 ± 표준편차 | 최소 | 최대 | n | 갇힘 제외: 평균 ± 표준편차 | n |");
        md.AppendLine("|---|---|---|---|---|---|---|");
        csv.Clear(); csv.AppendLine("metric,mean,std,min,max,n,mean_no_stuck,std_no_stuck,n_no_stuck");
        foreach (var (key, label, get, pct) in Metrics)
        {
            var s = StatOf(get); var x = StatOf(get, true);
            csv.AppendLine(key + "," + D(s.mean) + "," + D(s.std) + "," + D(s.min) + "," + D(s.max) + "," + s.n + "," + D(x.mean) + "," + D(x.std) + "," + x.n);
            md.AppendLine("| " + label + " | " + Fmt(s.mean, pct) + " ± " + Fmt(s.std, pct) + " | " + Fmt(s.min, pct) + " | " + Fmt(s.max, pct) + " | " + s.n + " | " + Fmt(x.mean, pct) + " ± " + Fmt(x.std, pct) + " | " + x.n + " |");
        }
        csv.AppendLine("stuck_runs," + StuckCount + ",,,,,,," + records.Count);
        md.AppendLine();
        md.AppendLine("회차별 값은 runs.csv, 조건(방·바닥·로봇 시작·액체·물체 좌표)은 conditions.csv");
        File.WriteAllText(Path.Combine(outDir, "summary.csv"), csv.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "summary.md"), md.ToString(), new UTF8Encoding(false));
    }

    static string Fmt(double v, bool pct) => double.IsNaN(v) ? "-" : pct ? (v * 100).ToString("F1", CI) + "%" : v.ToString(v >= 100 ? "F0" : v >= 10 ? "F1" : "F3", CI);
}

/// <summary>
/// 반복 테스트: 회차 i 의 시드 = 시작 시드 + i. 시드 하나로 방(랜덤 선택 시)·바닥·헷갈리는 물체 수/종류/위치를 System.Random 으로,
/// 액체·로봇 시작 위치는 SimulationManager.scenarioSeed 로 결정한다. 1배속 고정, 회차 종료 = 순회 완료 / 시간 제한 / 20초 정지.
/// </summary>
[DisallowMultipleComponent]
public sealed class RepeatTestRunner : MonoBehaviour
{
    public struct Settings
    {
        public int count, baseSeed, maxNegatives, maxFurniture, timeScale; public bool randomRoom, randomNegatives, randomFurniture, writeFrameLogs; public float timeLimit;
    }
    public const float StuckWindowS = 30f, StuckMinGainPct = 1f, MinSimInferPerSec = 27f;
    public float IterationSimStartedAt { get; private set; }
    public int TimeScale => Mathf.Clamp(Config.timeScale, 1, 4);

    public bool Running { get; private set; }
    public int Current { get; private set; }
    public int Total { get; private set; }
    public RunSet Set { get; private set; }
    public float IterationStartedAt { get; private set; }
    public RunRecord Pending { get; private set; }
    public Settings Config { get; private set; }
    public string StatusText { get; private set; } = "";
    bool stopRequested;

    readonly List<HardNegativeObject> negs = new List<HardNegativeObject>();
    public IReadOnlyList<HardNegativeObject> Negatives => negs;

    public void RequestStop() => stopRequested = true;

    public IEnumerator Run(SimulationDashboard dash, SetupPanelUI setup, Settings s)
    {
        Running = true; stopRequested = false; Config = s;
        Total = Mathf.Clamp(s.count, 1, 100);
        Set = new RunSet { repeat = true, planned = Total, baseSeed = s.baseSeed, model = dash.CurrentModelName(), timeScale = Mathf.Clamp(s.timeScale, 1, 4) };
        Set.Begin();
        WriteConfig(setup, s);
        var sim = dash.simulationManager;
        bool prevDbg = sim != null && sim.autoCaptureDebugDetectFrames, prevFail = sim != null && sim.autoCaptureFailureFrames;
        if (sim != null) { sim.autoCaptureDebugDetectFrames = false; sim.autoCaptureFailureFrames = false; }   // 반복 중 캡처 이미지 저장 끔
        int furnitureBase = setup.configuredFurnitureCount;

        for (int i = 0; i < Total && !stopRequested; i++)
        {
            Current = i + 1;
            int seed = s.baseSeed + i;
            var rng = new System.Random(seed);
            int roomIdx = s.randomRoom ? rng.Next(3) : setup.selectedRoomSizeIndex;
            int floorIdx = rng.Next(4);
            int negN = s.randomNegatives ? rng.Next(0, Mathf.Clamp(s.maxNegatives, 0, 3) + 1) : 0;
            int negSeed = rng.Next();
            // 가구 수는 마지막에 뽑음(앞의 추첨 순서를 바꾸지 않아 기존 시드의 조건이 그대로 유지됨)
            int furnN = s.randomFurniture ? rng.Next(0, Mathf.Max(0, s.maxFurniture) + 1) : furnitureBase;
            setup.configuredFurnitureCount = furnN;

            StatusText = "회차 " + Current + "/" + Total + " 준비(방·바닥)";
            int[] sizes = { 4, 8, 12 };
            var room = dash.roomSizeManager;
            setup.SelectRoomSize(roomIdx);
            float limit = Time.realtimeSinceStartup + 40f;
            while (room != null && (room.IsRoomScenePending || room.LoadedRoomScene != room.roomScenePrefix + sizes[roomIdx]) && Time.realtimeSinceStartup < limit) yield return null;
            yield return new WaitForSecondsRealtime(0.5f);
            setup.SelectFloor(floorIdx);

            var rec = new RunRecord { index = Current, seed = seed, model = Set.model, room = sizes[roomIdx] + "x" + sizes[roomIdx], furniture = furnN };
            Pending = rec;
            if (dash.Scorer != null) { dash.Scorer.writeLogs = s.writeFrameLogs; dash.Scorer.logDir = s.writeFrameLogs ? Set.outDir + "/iter_" + Current.ToString("00") : ""; }
            bool ready = false;
            yield return dash.StartIterationAsync(seed, () =>
            {
                PlaceNegatives(negSeed, negN, sizes[roomIdx], dash.robotMovement);
                FillConditions(rec, dash);
                ready = true;
            });
            if (!ready) { rec.endReason = "start_failed"; Set.Append(rec); dash.EndIteration(); ClearNegatives(); continue; }

            IterationStartedAt = Time.realtimeSinceStartup;
            StatusText = "회차 " + Current + "/" + Total + " 주행";
            string reason = "";
            var robot = dash.robotMovement;
            float detectSince = -1f;
            // 배속: Time.timeScale 만 올림(로봇 속도 그대로). 아래 시간은 모두 시뮬레이션 시간(Time.time)
            //  - 추론은 SimulationManager 가 Time.time 기준 주기(1/30초)로 예약 → 시뮬레이션 초당 30회 = 실제 30·k 회/s
            float k = TimeScale;
            Time.timeScale = k;
            IterationSimStartedAt = Time.time;
            // 갇힘: 최근 30초(시뮬) 동안 순회율 증가가 1%p 미만(제자리에서 조금씩 움직이며 오탐을 쌓는 경우 포함)
            var covHist = new Queue<(float t, float cov)>();
            float nextCovSample = 0f;
            while (!stopRequested)
            {
                if (!Mathf.Approximately(Time.timeScale, k)) Time.timeScale = k;   // 배속 고정
                float now = Time.time;
                if (robot != null)
                {
                    if (robot.IsLiquidCurrentlyDetected) { if (detectSince < 0) detectSince = now; else if (now - detectSince > 1.5f) { dash.ContinueAfterDetection(); detectSince = -1f; } }
                    else detectSince = -1f;
                }
                if (now >= nextCovSample)
                {
                    nextCovSample = now + 1f;
                    float cov = dash.CoveragePercent();
                    covHist.Enqueue((now, cov));
                    while (covHist.Count > 1 && now - covHist.Peek().t > StuckWindowS + 0.5f) covHist.Dequeue();
                    var oldest = covHist.Peek();
                    if (now - IterationSimStartedAt >= StuckWindowS && now - oldest.t >= StuckWindowS - 0.5f && cov - oldest.cov < StuckMinGainPct) { reason = "stuck"; break; }
                }
                if (dash.IsExplorationComplete()) { reason = "coverage"; break; }
                if (now - IterationSimStartedAt >= s.timeLimit) { reason = "time_limit"; break; }
                yield return null;
            }
            if (stopRequested && reason == "") reason = "stopped";
            rec.endReason = reason;
            rec.coverage = dash.CoveragePercent();
            LiveGtScorer.Metrics got = null;
            yield return dash.Scorer.EndAsync(m => got = m);
            rec.m = got ?? new LiveGtScorer.Metrics();
            Set.Append(rec);
            Pending = null;
            Debug.Log("[Repeat] " + RunSet.Row(rec));
            dash.EndIteration();
            ClearNegatives();
            yield return new WaitForSecondsRealtime(1f);
        }

        if (sim != null) { sim.autoCaptureDebugDetectFrames = prevDbg; sim.autoCaptureFailureFrames = prevFail; }
        setup.configuredFurnitureCount = furnitureBase;
        if (dash.Scorer != null) { dash.Scorer.writeLogs = false; dash.Scorer.logDir = ""; }
        Set.finished = true;
        Set.WriteSummary();
        StatusText = "반복 끝 (" + Set.records.Count + "/" + Total + ")";
        Running = false;
        dash.OnRunSetFinished(Set);
    }

    void WriteConfig(SetupPanelUI setup, Settings s)
    {
        var sb = new StringBuilder("{\n");
        void P(string k, string v, bool last = false) => sb.Append("  \"" + k + "\": " + v + (last ? "\n" : ",\n"));
        P("model", "\"" + Set.model + "\"");
        P("count", s.count.ToString(CultureInfo.InvariantCulture));
        P("base_seed", s.baseSeed.ToString(CultureInfo.InvariantCulture));
        P("random_room", s.randomRoom ? "true" : "false");
        P("room_fixed", "\"" + setup.ResolveMapLabel() + "\"");
        P("random_negatives", s.randomNegatives ? "true" : "false");
        P("max_negatives", s.maxNegatives.ToString(CultureInfo.InvariantCulture));
        P("time_limit_s", s.timeLimit.ToString(CultureInfo.InvariantCulture));
        P("liquid_count", setup.configuredLiquidCount.ToString(CultureInfo.InvariantCulture));
        P("liquid_types", "\"" + setup.SelectedLiquidSummaryLabel() + "\"");
        P("furniture", setup.configuredFurnitureCount.ToString(CultureInfo.InvariantCulture));
        P("random_furniture", s.randomFurniture ? "true" : "false");
        P("max_furniture", s.maxFurniture.ToString(CultureInfo.InvariantCulture));
        P("stuck_rule", "\"" + StuckWindowS + "s 동안 순회율 증가 " + StuckMinGainPct + "%p 미만\"");
        P("frame_logs", s.writeFrameLogs ? "true" : "false");
        P("lighting", "\"" + setup.ResolveLightingLabel() + "\"");
        P("inference_rate_target", setup.configuredInferenceRate.ToString(CultureInfo.InvariantCulture));
        P("stop_on_detect", setup.stopRobotWhenOnnxDetectsLiquid ? "true" : "false");
        P("time_scale", Mathf.Clamp(s.timeScale, 1, 4).ToString(CultureInfo.InvariantCulture));
        P("inference_target", "\"시뮬레이션 초당 30회(실제 " + (30 * Mathf.Clamp(s.timeScale, 1, 4)) + "회/s)\"", true);
        sb.Append("}\n");
        File.WriteAllText(Path.Combine(Set.outDir, "config.json"), sb.ToString(), new UTF8Encoding(false));
    }

    public static void FillConditions(RunRecord rec, SimulationDashboard dash, IReadOnlyList<HardNegativeObject> negList = null)
    {
        var ci = CultureInfo.InvariantCulture;
        var fm = dash.floorRandomizer;
        var fmat = fm != null && fm.floorRenderer != null ? fm.floorRenderer.sharedMaterial : null;
        rec.floor = fmat != null ? fmat.name.Replace("MAT_Floor_", "").Replace("_URP", "") : (fm != null ? fm.CurrentFloorLabel : "");
        var rp = dash.robotMovement != null ? dash.robotMovement.transform.position : Vector3.zero;
        rec.robotStart = rp.x.ToString("F3", ci) + " " + rp.z.ToString("F3", ci);
        var parts = new List<string>(); rec.water = rec.cola = 0;
        try
        {
            var ls = new List<GameObject>(GameObject.FindGameObjectsWithTag("Liquid"));
            ls.Sort((a, b) => a.transform.position.x != b.transform.position.x ? a.transform.position.x.CompareTo(b.transform.position.x) : a.transform.position.z.CompareTo(b.transform.position.z));
            foreach (var g in ls)
            {
                bool cola = g.name.IndexOf("cola", StringComparison.OrdinalIgnoreCase) >= 0;
                if (cola) rec.cola++; else rec.water++;
                var p = g.transform.position;
                parts.Add((cola ? "cola" : "water") + "@" + p.x.ToString("F3", ci) + " " + p.z.ToString("F3", ci) + " s" + g.transform.lossyScale.x.ToString("F3", ci));
            }
        }
        catch (UnityException) { }
        rec.liquidCount = rec.water + rec.cola;
        rec.liquidPos = string.Join("; ", parts);
        var runner = dash.Runner;
        var nl = negList ?? (runner != null ? runner.Negatives : null);
        var np = new List<string>(); var kinds = new List<string>();
        if (nl != null) foreach (var o in nl) { if (o == null) continue; kinds.Add(o.kind.ToString()); var p = o.transform.position; np.Add(o.kind + "@" + p.x.ToString("F3", ci) + " " + p.z.ToString("F3", ci) + " r" + o.Radius.ToString("F2", ci)); }
        rec.negCount = kinds.Count; rec.negKinds = string.Join(" ", kinds); rec.negPos = string.Join("; ", np);
    }

    // LiveVerifyRunner.PlaceHardNegatives 와 같은 규칙: 종류 중복 없음(조명 얼룩 제외), 액체 0.8m·로봇 1.0m·서로 0.8m 이상, 벽에서 반지름+0.05m, 평가 변형
    public void PlaceNegatives(int seed, int count, float roomSize, BasicRobotNavMovement robot)
    {
        ClearNegatives();
        if (count <= 0) return;
        var prefabs = Resources.LoadAll<HardNegativeObject>("HardNegatives");
        var pool = new List<HardNegativeObject>();
        foreach (var p in prefabs) if (p.kind != HardNegativeKind.LightPatch) pool.Add(p);
        pool.Sort((a, b) => ((int)a.kind).CompareTo((int)b.kind));
        var rng = new System.Random(seed);
        var liquids = new List<Vector3>();
        try { foreach (var g in GameObject.FindGameObjectsWithTag("Liquid")) liquids.Add(g.transform.position); } catch (UnityException) { }
        var fm = FindAnyObjectByType<FloorManager>();
        float floorY = fm != null && fm.floorRenderer != null ? fm.floorRenderer.bounds.max.y : 0f, half = roomSize * 0.5f;
        Vector3 rp = robot != null ? robot.transform.position : Vector3.zero;
        for (int i = 0; i < count && pool.Count > 0; i++)
        {
            var prefab = pool[rng.Next(pool.Count)]; pool.Remove(prefab);
            for (int t = 0; t < 200; t++)
            {
                var p = new Vector3((float)(rng.NextDouble() * 2 - 1) * (half - 0.5f), floorY, (float)(rng.NextDouble() * 2 - 1) * (half - 0.5f));
                bool ok = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(rp.x, rp.z)) > 1.0f;
                foreach (var l in liquids) ok &= Vector2.Distance(new Vector2(p.x, p.z), new Vector2(l.x, l.z)) > 0.8f;
                foreach (var n in negs) ok &= Vector2.Distance(new Vector2(p.x, p.z), new Vector2(n.transform.position.x, n.transform.position.z)) > 0.8f;
                if (!ok) continue;
                var obj = Instantiate(prefab, p, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
                obj.Build(rng.Next(1, 1000000), true);
                if (Mathf.Abs(p.x) > half - obj.Radius - 0.05f || Mathf.Abs(p.z) > half - obj.Radius - 0.05f) { obj.gameObject.SetActive(false); Destroy(obj.gameObject); continue; }
                negs.Add(obj); break;
            }
        }
    }

    public void ClearNegatives()
    {
        foreach (var o in negs) if (o != null) { o.gameObject.SetActive(false); Destroy(o.gameObject); }
        negs.Clear();
    }

    void OnDestroy() => ClearNegatives();
}
