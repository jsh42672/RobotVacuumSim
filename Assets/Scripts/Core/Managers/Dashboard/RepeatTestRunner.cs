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
    /// <summary>바닥 잡동사니(Poly Haven 실물 모델) 수·종류·위치</summary>
    public int clutterCount; public string clutterKinds = "", clutterPos = "";
    public string robotStart = "", liquidPos = "", negPos = "";
    public float coverage;
    /// <summary>회차 시간 제한(시뮬 s), 갇힘 복구 시도 수, 감지 후 정지(감지 정지 + 근접 완전 정지)에 쓴 시뮬 초, 준비 시도 수</summary>
    public float timeLimitS, detectStopS; public int recoveries, setupTries = 1;
    /// <summary>도달 가능 칸 수(가구 제외, NavMesh 경로 기준), 마무리 단계 목적지 수, 마무리 단계 시작(시뮬 s, -1 = 없음)</summary>
    public int reachableCells, finishTargets; public float finishStartS = -1f;
    public int targetFurniture, targetLiquids, targetClutter, clearRoomCells, placedRoomCells;
    public int placementSeed;
    /// <summary>판단 방식: prediction(모델 예측) / gt(정답 위치 근접, 이전 방식)</summary>
    public string decisionMode = "";
    /// <summary>조명: 밝기 단계(시작 화면 라벨), 천장(주변) 배율(LiveLightingModel), 로봇 라이트 켬</summary>
    public string lightStep = ""; public float lightAmbient = 1f; public bool robotLight; public float lightLux = -1f;
    public double DetectStopRatio => m != null && m.simDurationS > 0 ? detectStopS / m.simDurationS : double.NaN;
    public LiveGtScorer.Metrics m = new LiveGtScorer.Metrics();

    public string ConditionKey => room + "|" + floor + "|" + robotStart + "|" + liquidPos + "|" + negPos;
    /// <summary>갇힘(30초 동안 순회율 증가 1%p 미만)으로 끝난 회차 — 요약에서 따로 셈</summary>
    public bool Stuck => endReason == "stuck";
    /// <summary>시뮬레이션 시간 기준 초당 추론이 27 미만(배속에서 추론이 따라오지 못함)</summary>
    public float inferTargetHz = 30f;
    /// <summary>시뮬레이션 기준 초당 추론 / 목표</summary>
    public double InferTargetRatio => !double.IsNaN(m.inferPerSimSec) && inferTargetHz > 0 ? m.inferPerSimSec / inferTargetHz : double.NaN;
    /// <summary>시뮬 기준 초당 추론이 목표의 90% 미만(30Hz 면 27 미만)</summary>
    public bool InferWarn => !double.IsNaN(InferTargetRatio) && InferTargetRatio < RepeatTestRunner.MinInferRatio;
    /// <summary>회차 시작 때 여유 메모리(GB)와 메모리 대기 시간(실제 s)</summary>
    public double memFreeGB = double.NaN; public float memWaitS;
}

/// <summary>실행 묶음(단일 = 1행). 저장 폴더 outputs/runs/&lt;날짜시각&gt;/ (빌드는 persistentDataPath/runs)</summary>
public sealed class RunSet
{
    public string outDir = "", model = "", startedAt = "";
    public bool repeat; public int planned; public int baseSeed; public int timeScale = 1; public int editorPauses;
    public float inferTargetHz = 30f; public bool fastMode, backgroundLoad, filterOn;
    public readonly List<RunRecord> records = new List<RunRecord>();
    public bool finished;
    public string stopReason = "";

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

    public const string Header = "run,seed,model,room,floor,furniture,liquids,water,cola,neg_count,neg_kinds,iou,iou_median,precision,recall,detect_rate,liquids_detected,fp_rate,fp_count,empty_infer,visible_infer,inferences,first_detect_s,fps,fps_low1,infer_per_s,latency_ms,latency_p95_ms,coverage,duration_s,end_reason,detect_rate_seen,liquids_seen,liquids_seen_detected,stuck,time_scale,sim_duration_s,infer_per_sim_s,latency_sim_ms,infer_warn,filter_on,iou_f,fp_rate_f,first_detect_f_s,first_detect_delay_f_s,fp_event_rate,fp_event_rate_f,fp_events,fp_saved,time_limit_s,recoveries,detect_stop_s,detect_stop_ratio,setup_tries,infer_target_hz,infer_target_ratio,mem_free_gb,mem_wait_s,reachable_cells,finish_targets,finish_start_s,decision_mode,confirms_correct,confirms_false,confirmed_liquids,confirmed_liquid_rate,false_stop_s,correct_stop_s,approach_cancels,cancel_time_s,clutter_count,clutter_kinds,target_furniture,target_liquids,target_clutter,clear_room_cells,placed_room_cells,placement_seed,light_step,light_ambient,robot_light,light_lux,infer_below_18";

    public static string Row(RunRecord r)
    {
        var m = r.m;
        return r.index + "," + r.seed + "," + Q(r.model) + "," + r.room + "," + Q(r.floor) + "," + r.furniture + "," + r.liquidCount + "," + r.water + "," + r.cola + "," + r.negCount + "," + Q(r.negKinds) + "," +
               D(m.iouMean) + "," + D(m.iouMedian) + "," + D(m.precision) + "," + D(m.recall) + "," + D(m.DetectRate) + "," + m.liquidsDetected + "," + D(m.fpRate) + "," + m.falsePositives + "," + m.empty + "," + m.visible + "," + m.inferences + "," +
               D(m.firstDetectS, "F2") + "," + D(m.fpsMean, "F1") + "," + D(m.fpsLow1, "F1") + "," + D(m.inferPerSec, "F2") + "," + D(m.latencyMean, "F1") + "," + D(m.latencyP95, "F1") + "," + D(r.coverage / 100.0, "F3") + "," + D(m.durationS, "F1") + "," + r.endReason + "," +
               D(m.DetectRateSeen) + "," + m.liquidsSeen + "," + m.liquidsSeenDetected + "," + (r.Stuck ? 1 : 0) + "," +
               D(m.timeScale, "F2") + "," + D(m.simDurationS, "F1") + "," + D(m.inferPerSimSec, "F2") + "," + D(m.latencySimMean, "F1") + "," + (r.InferWarn ? 1 : 0) + "," +
               (m.filterOn ? 1 : 0) + "," + D(m.iouMeanF) + "," + D(m.fpRateF) + "," + D(m.firstDetectSF, "F2") + "," + D(m.FirstDetectDelayF, "F2") + "," + D(m.fpEventRate) + "," + D(m.fpEventRateF) + "," + m.fpEvents + "," + m.fpSaved + "," +
               D(r.timeLimitS, "F0") + "," + r.recoveries + "," + D(r.detectStopS, "F1") + "," + D(r.DetectStopRatio, "F3") + "," + r.setupTries + "," +
               D(r.inferTargetHz, "F0") + "," + D(r.InferTargetRatio, "F3") + "," + D(r.memFreeGB, "F1") + "," + D(r.memWaitS, "F0") + "," + r.reachableCells + "," + r.finishTargets + "," + D(r.finishStartS, "F1") + "," +
               r.decisionMode + "," + m.confirmsCorrect + "," + m.confirmsFalse + "," + m.confirmedLiquids + "," + D(m.ConfirmedLiquidRate, "F3") + "," + D(m.falseStopS, "F1") + "," + D(m.correctStopS, "F1") + "," + m.approachCancels + "," + D(m.cancelTimeS, "F1") + "," + r.clutterCount + "," + Q(r.clutterKinds) + "," +
               r.targetFurniture + "," + r.targetLiquids + "," + r.targetClutter + "," + r.clearRoomCells + "," + r.placedRoomCells + "," + r.placementSeed + "," +
               Q(r.lightStep) + "," + D(r.lightAmbient, "F5") + "," + (r.robotLight ? 1 : 0) + "," + D(r.lightLux, "F1") + "," +
               (!double.IsNaN(r.m.inferPerSimSec) && r.m.inferPerSimSec < 18.0 ? 1 : 0);   // 추론 시뮬레이션 초당 18 미만 회차 표시
    }

    public void Begin()
    {
        outDir = NewOutDir(); startedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        File.WriteAllText(Path.Combine(outDir, "runs.csv"), Header + "\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "conditions.csv"), "run,seed,room,floor,robot_start,liquids,negatives,clutter\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "objects.csv"), "run,seed,object_id,category,kind,label,c3_training_group,x,z,exposures,false_positives,false_confirmations\n", new UTF8Encoding(false));
    }

    public void Append(RunRecord r)
    {
        records.Add(r);
        if (string.IsNullOrEmpty(outDir)) return;
        File.AppendAllText(Path.Combine(outDir, "runs.csv"), Row(r) + "\n", new UTF8Encoding(false));
        File.AppendAllText(Path.Combine(outDir, "conditions.csv"), r.index + "," + r.seed + "," + r.room + "," + Q(r.floor) + "," + Q(r.robotStart) + "," + Q(r.liquidPos) + "," + Q(r.negPos) + "," + Q(r.clutterPos) + "\n", new UTF8Encoding(false));
        if (r.m.objects.Length == 0) return;
        var rows = new StringBuilder();
        foreach (var o in r.m.objects)
            rows.AppendLine($"{r.index},{r.seed},{o.id},{Q(o.category)},{Q(o.kind)},{Q(o.label)},{Q(o.trainingGroup)}," +
                $"{D(o.position.x)},{D(o.position.z)},{o.exposures},{o.falsePositives},{o.falseConfirmations}");
        File.AppendAllText(Path.Combine(outDir, "objects.csv"), rows.ToString(), new UTF8Encoding(false));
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
        ("infer_target_ratio", "추론 목표 달성률(시뮬)", r => r.InferTargetRatio, true),
        ("latency_ms", "지연(실제 ms)", r => r.m.latencyMean, false),
        ("latency_sim_ms", "지연(시뮬 ms)", r => r.m.latencySimMean, false),
        ("coverage", "순회율", r => r.coverage / 100.0, true),
        ("sim_duration_s", "회차 시간(시뮬 s)", r => r.m.simDurationS, false),
        ("detect_stop_ratio", "감지 후 정지 시간 비율", r => r.DetectStopRatio, true),
        ("recoveries", "갇힘 복구 시도", r => r.recoveries, false),
        ("confirms_correct", "맞은 확정(회)", r => r.m.confirmsCorrect, false),
        ("confirms_false", "틀린 확정(회)", r => r.m.confirmsFalse, false),
        ("confirmed_liquid_rate", "확정으로 찾은 액체 비율", r => r.m.ConfirmedLiquidRate, true),
        ("false_stop_s", "틀린 확정 정지(시뮬 s)", r => r.m.falseStopS, false),
        ("approach_cancels", "접근 후 취소(회)", r => r.m.approachCancels, false),
        ("cancel_time_s", "취소에 쓴 시간(시뮬 s)", r => r.m.cancelTimeS, false),
        ("iou_f", "IoU(필터)", r => r.m.iouMeanF, false),
        ("fp_rate_f", "오탐률(필터)", r => r.m.fpRateF, true),
        ("first_detect_f_s", "첫 감지(필터, s)", r => r.m.firstDetectSF, false),
        ("first_detect_delay_f_s", "필터 첫 감지 지연 증가(s)", r => r.m.FirstDetectDelayF, false),
        ("fp_event_rate", "오탐 사건률", r => r.m.fpEventRate, true),
        ("fp_event_rate_f", "오탐 사건률(필터)", r => r.m.fpEventRateF, true),
    };

    public Stat StatOf(Func<RunRecord, double> get, bool excludeStuck = false) { var l = new List<double>(); foreach (var r in records) if (!(excludeStuck && r.Stuck)) l.Add(get(r)); return Of(l); }
    public int StuckCount { get { int n = 0; foreach (var r in records) if (r.Stuck) n++; return n; } }

    public IReadOnlyCollection<ObjectExposureResult> ObjectTotals()
    {
        var totals = new SortedDictionary<string, ObjectExposureResult>(StringComparer.Ordinal);
        foreach (var r in records)
            foreach (var o in r.m.objects)
            {
                string key = o.category + "/" + o.kind;
                if (!totals.TryGetValue(key, out var total)) total = o;
                else
                {
                    total.exposures += o.exposures;
                    total.falsePositives += o.falsePositives;
                    total.falseConfirmations += o.falseConfirmations;
                }
                totals[key] = total;
            }
        return totals.Values;
    }

    public static string ObjectCategoryLabel(string category) => category switch
    {
        "clutter" => "잡동사니", "furniture" => "가구", "hard_negative" => "헷갈리는 물체", _ => category
    };

    public static string ObjectFalsePositiveRate(ObjectExposureResult o) =>
        o.exposures == 0 ? "–" : (100.0 * o.falsePositives / o.exposures).ToString("F2", CI) + "%";

    void WriteObjectSummary()
    {
        int frames = 0, scoredWithObjects = 0, fp = 0, confirmations = 0;
        foreach (var r in records)
        {
            if (r.m.objects.Length > 0) scoredWithObjects += r.m.inferences;
            frames += r.m.objectFrames;
            fp += r.m.fpEvents;
            confirmations += r.m.confirmsFalse;
        }
        var md = new StringBuilder("# 종류별 오탐\n\n");
        md.AppendLine("- 노출은 추론 화면에서 가려지지 않은 물체 픽셀이 1개 이상인 경우 물체당 한 번 센다.");
        md.AppendLine("- 오탐 사건은 기존 A1 기준을 적용한다. 정답 밖 예측과 보이는 표면의 겹침 픽셀이 가장 많은 물체 한 개에 귀속한다.");
        md.AppendLine("- 틀린 확정은 확정에 쓴 프레임 전체의 겹침 픽셀을 종류별 물체 인스턴스마다 합산하고 최댓값인 한 물체에 귀속한다. 동률은 회차 내 물체 ID가 작은 쪽을 택한다.");
        md.AppendLine("- 조명 얼룩의 물체 영역은 스포트라이트와 쿠키가 바닥에 만드는 투영으로 계산한다.");
        md.AppendLine($"- 물체가 배치된 회차의 물체 마스크 채점 추론 {frames:N0}/{scoredWithObjects:N0}회.");
        md.AppendLine();
        md.AppendLine("| 분류 | 종류 | C3 학습 | 노출 | 오탐 | 오탐/노출 | 틀린 확정 |");
        md.AppendLine("|---|---|---|---:|---:|---:|---:|");
        foreach (var o in ObjectTotals())
        {
            md.AppendLine($"| {ObjectCategoryLabel(o.category)} | {o.label} (`{o.kind}`) | {o.trainingGroup} | {o.exposures} | {o.falsePositives} | {ObjectFalsePositiveRate(o)} | {o.falseConfirmations} |");
            fp -= o.falsePositives;
            confirmations -= o.falseConfirmations;
        }
        md.AppendLine();
        md.AppendLine($"물체에 귀속되지 않은 오탐 {fp}회, 틀린 확정 {confirmations}회. 개별 물체는 `objects.csv`에 기록된다.");
        File.WriteAllText(Path.Combine(outDir, "object_fp_summary.md"), md.ToString(), new UTF8Encoding(false));
    }

    public void WriteSummary()
    {
        if (string.IsNullOrEmpty(outDir)) return;
        var csv = new StringBuilder("metric,mean,std,min,max,n\n");
        var md = new StringBuilder();
        md.AppendLine("# 실행 요약 (" + startedAt + ")");
        md.AppendLine();
        md.AppendLine("- 모델: " + model + " · " + (repeat ? "반복 " + records.Count + "/" + planned + "회, 시작 시드 " + baseSeed : "단일 실행"));
        if (stopReason != "") md.AppendLine("- 중단 사유: " + stopReason);
        md.AppendLine("- 정의: IoU = GT 가 화면 0.25% 이상인 추론의 평균, precision/recall = 그 추론들의 픽셀 합산, 오탐률 = GT 0 인 추론 중 예측이 있는 비율, 감지율 = 액체 화면 영역 안 예측∩GT 0.1% 이상 1회 이상, FPS = 1000/평균 프레임 ms, 1% low = 1000/p99, 지연 = 캡처→표시");
        int warns = 0; var warnRuns = new List<string>(); foreach (var r in records) if (r.InferWarn) { warns++; warnRuns.Add(r.index.ToString()); }
        if (backgroundLoad) md.AppendLine("- **백그라운드 부하 있음(게임 실행 중)** — FPS·지연 수치는 보고서용이 아니라 참고용");
        md.AppendLine("- 배속 " + timeScale + "x (Time.timeScale, 로봇 속도 그대로)" + (fastMode ? " · **빠른 모드**(탑뷰 렌더 끔, 화면 글자 1초 간격, 프레임 상한 " + RepeatTestRunner.FastModeFps + ")" : " · 일반 모드") + ". 회차 시간·갇힘 판정·첫 감지는 시뮬레이션 초. 추론 목표 = 시뮬레이션 초당 " + inferTargetHz.ToString("F0", CI) + "회(실제 " + (inferTargetHz * timeScale).ToString("F0", CI) + "회/s). **목표의 " + (RepeatTestRunner.MinInferRatio * 100).ToString("F0", CI) + "% 미만 경고 " + warns + "회**" + (warns > 0 ? " (회차 " + string.Join(", ", warnRuns) + ")" : ""));
        if (editorPauses > 0) md.AppendLine("- 에디터 일시정지(콘솔 Error Pause 등) " + editorPauses + "회 → 자동으로 다시 진행");
        md.AppendLine("- 로봇 판단: " + (records.Count > 0 && records[0].decisionMode == "prediction" ? "**모델 예측 기반**(필터 확정 감지 → 바닥 투영점 접근 0.45m → 다음 추론 3회 중 2회가 0.3m 이내면 탐지 확정, 정답은 채점에만 사용)" : "정답 위치 기반 근접(이전 방식)") +
                      ". 맞은 확정 = 확정에 쓴 추론의 예측이 정답 액체와 화면 0.1% 이상 겹침, 틀린 확정 = 그 밖(오탐으로 멈춤)");
        md.AppendLine("- 감지율 두 가지: 전체 액체 기준 / 로봇 카메라 시야에 든 액체 기준(그 액체 GT 가 화면 0.25% 이상인 추론이 1회 이상)");
        var scg = UnityEngine.Object.FindAnyObjectByType<LiveGtScorer>();
        md.AppendLine(scg != null && scg.occludeGt ? "- GT 는 가구·헷갈리는 물체에 가려진 액체 픽셀을 뺌(깊이 비교)" : "- GT 는 가구 가림을 반영하지 않음(가구 수는 runs.csv 에 기록)");
        bool fOn = records.Count > 0 && records[0].m.filterOn;
        md.AppendLine("- 시간 일관성 필터: " + (fOn ? "**켬**(로봇 정지·화면 마스크를 확정 감지로 제한)" : "끔(필터 지표는 같은 추론에 필터를 적용했을 때 값)") + " — 예측 중심을 바닥에 투영해 최근 3회 중 2회 이상 15cm 이내에서 감지될 때 확정. (필터) 지표는 확정 안 된 예측을 없는 것으로 봄");
        md.AppendLine("- 오탐 사건(fp_event_rate) = 예측 면적 0.25% 이상이면서 GT 0 이거나 예측의 50% 이상이 GT 밖인 추론 / 채점된 추론. 이미지 fp/ (회차당 최대 " + LiveGtScorer.MaxFpPerRun + "장), 기록 fp/fp_log.csv");
        var stuckRuns = new List<string>(); foreach (var r in records) if (r.Stuck) stuckRuns.Add(r.index + "(시드 " + r.seed + ")");
        int ends(string e) { int n = 0; foreach (var r in records) if (r.endReason == e) n++; return n; }
        md.AppendLine("- 종료 사유: 순회 완료(도달 가능 칸 98%) " + ends("coverage") + " · 시간 제한 " + ends("time_limit") + " · **갇힘 " + StuckCount + "**" + (stuckRuns.Count > 0 ? " (" + string.Join(", ", stuckRuns) + ")" : "") + " · 준비 실패 " + ends("setup_fail") + " · 중단 " + ends("stopped") +
                      " — 순회율 = 로봇 몸체(NavMeshAgent 반경)가 덮을 수 있는 바닥 칸(0.05m, 도달 가능한 NavMesh 에서 몸체 반경 이내, 가구·벽 아래 제외) 중 몸체가 지나간 칸(프레임 사이 이동 선분에서 몸체 반경 이내) 비율. 지그재그가 끝나면 안 간 칸을 가까운 순서로 방문(마무리 단계). 시간 제한(안전장치) = 4x4 300s · 8x8 900s · 12x12 1800s(시뮬) 또는 설정값. 순회율이 30초 동안 1%p 미만으로 늘고(마무리 단계는 3칸 미만) 최근 5초간 경로 목표에 가까워지지 않으면 복구를 시작한다. 0.3m 후진과 재계획 최대 두 번 후에도 진전이 없으면 갇힘으로 종료한다.");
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
        WriteLightingSummary(md);
        md.AppendLine("회차별 값은 runs.csv, 조건(방·바닥·로봇 시작·액체·물체 좌표)은 conditions.csv");
        File.WriteAllText(Path.Combine(outDir, "summary.csv"), csv.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "summary.md"), md.ToString(), new UTF8Encoding(false));
        WriteObjectSummary();
    }

    /// <summary>조명 단계(밝기 단계 × 로봇 라이트)별 IoU·감지율·오탐률·틀린 확정 — summary.md 절과 lighting_summary.csv</summary>
    void WriteLightingSummary(StringBuilder md)
    {
        var groups = new SortedDictionary<string, List<RunRecord>>(StringComparer.Ordinal);
        foreach (var r in records)
        {
            string key = (string.IsNullOrEmpty(r.lightStep) ? "-" : r.lightStep) + "|" + (r.robotLight ? "켬" : "끔");
            if (!groups.TryGetValue(key, out var l)) groups[key] = l = new List<RunRecord>();
            l.Add(r);
        }
        var csv = new StringBuilder("light_step,robot_light,ambient,runs,iou_mean,iou_std,detect_rate_mean,detect_rate_seen_mean,fp_rate_mean,fp_rate_std,confirms_false_total,confirms_false_mean\n");
        md.AppendLine("## 조명 단계별");
        md.AppendLine();
        md.AppendLine("밝기 단계는 시작 화면 라벨, 주변 배율은 데이터 생성과 같은 조명 모델의 천장 조명 배율(구운 조명 포함), 로봇 라이트는 데이터 생성의 헤드라이트('매우 강').");
        md.AppendLine();
        md.AppendLine("| 밝기 단계 | 로봇 라이트 | 주변 배율 | 회차 | IoU | 감지율(전체) | 감지율(시야) | 오탐률 | 틀린 확정(합계) |");
        md.AppendLine("|---|---|---:|---:|---|---|---|---|---:|");
        foreach (var kv in groups)
        {
            var l = kv.Value; var parts = kv.Key.Split('|');
            Stat S(Func<RunRecord, double> g) { var xs = new List<double>(); foreach (var r in l) xs.Add(g(r)); return Of(xs); }
            var iou = S(r => r.m.iouMean); var det = S(r => r.m.DetectRate); var seen = S(r => r.m.DetectRateSeen); var fp = S(r => r.m.fpRate);
            int wrong = 0; foreach (var r in l) wrong += r.m.confirmsFalse;
            md.AppendLine($"| {parts[0]} | {parts[1]} | {l[0].lightAmbient.ToString("0.####", CI)} | {l.Count} | {Fmt(iou.mean, false)} ± {Fmt(iou.std, false)} | {Fmt(det.mean, true)} | {Fmt(seen.mean, true)} | {Fmt(fp.mean, true)} ± {Fmt(fp.std, true)} | {wrong} |");
            csv.AppendLine(Q(parts[0]) + "," + (parts[1] == "켬" ? 1 : 0) + "," + D(l[0].lightAmbient, "F5") + "," + l.Count + "," + D(iou.mean) + "," + D(iou.std) + "," + D(det.mean) + "," + D(seen.mean) + "," + D(fp.mean) + "," + D(fp.std) + "," + wrong + "," + D(wrong / (double)l.Count, "F3"));
        }
        md.AppendLine();
        File.WriteAllText(Path.Combine(outDir, "lighting_summary.csv"), csv.ToString(), new UTF8Encoding(false));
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
        public int count, baseSeed, maxNegatives, maxFurniture, timeScale; public bool randomRoom, randomNegatives, randomFurniture, writeFrameLogs, timeLimitByRoom, fastMode, backgroundLoad; public float timeLimit;
        /// <summary>바닥 잡동사니 최대 수(0 = 없음, 회차마다 0~N 랜덤)</summary>
        public int maxClutter; public bool clutterFixed;
        public float density;
    }
    public const float StuckWindowS = 30f, StuckMinGainPct = 1f, MinInferRatio = 0.9f;
    public const float MinFreeMemGB = 2.5f, MemWaitMaxS = 1800f;
    public const int FastModeFps = 120;
    /// <summary>반복 테스트 빠른 모드 중(화면 갱신 최소화)</summary>
    public static bool FastModeActive { get; private set; }
    public const float SetupTimeoutS = 60f, CoverageDonePct = 98f, RecoveryCheckS = 15f, RecoveryBackupM = 0.3f, FinishTargetTimeoutS = 25f;
    public const int MaxRecoveries = 2;
    const float RouteProgressGraceS = 5f, RouteProgressMetres = 0.15f;
    const float MinimumReachableFraction = 0.70f;
    const int PlacementAttempts = 5;
    static readonly int[] RoomSizes = { 4, 8, 12 };
    static readonly int[] DensityLiquids = { 4, 9, 15 };
    static readonly int[] DensityClutter = { 8, 20, 40 };
    static readonly int[] DensityFurniture = { 2, 4, 6 };
    /// <summary>회차 시간 제한(시뮬레이션 초, 안전장치): 4x4 300 · 8x8 900 · 12x12 1800</summary>
    public static float RoomTimeLimit(int size) => size <= 4 ? 300f : size <= 8 ? 900f : 1800f;

    static IEnumerator Wrap(IEnumerator e, Action done) { yield return e; done?.Invoke(); }

    /// <summary>갇힘 복구 1회: 0.3m 후진 후 아직 안 간 가장 가까운 칸으로 경로 재계획</summary>
    static bool TryRecover(SimulationDashboard dash, BasicRobotNavMovement robot, RunRecord rec)
    {
        if (robot == null) return false;
        var tracker = dash.coverageTracker;
        Vector3? target = tracker != null ? tracker.GetNearestUnvisitedCell(robot.transform.position) : null;
        if (!robot.BeginStuckRecovery(target, RecoveryBackupM)) return false;
        rec.recoveries++;
        Debug.Log("[Repeat] 갇힘 복구 " + rec.recoveries + "회 (순회 " + dash.CoveragePercent().ToString("F1") + "%)");
        return true;
    }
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

    // 반복 시작 때 바꾼 설정을 되돌리는 정리(정상 종료·강제 중단 공통)
    System.Action _restore;

    /// <summary>
    /// '설정'으로 중단: 코루틴이 멈춘 뒤에도 실행 상태가 남지 않게 정리한다(Running=false, 설정 원복).
    /// 예전에는 대시보드가 코루틴만 멈춰 Running 이 true 로 남아 Play 를 다시 시작해야 했다.
    /// </summary>
    public void ForceEnd()
    {
        stopRequested = true;
        if (!Running) return;
        _restore?.Invoke(); _restore = null;
        Pending = null;
        if (PredictionDecisionController.Instance != null) PredictionDecisionController.Instance.End();
        StatusText = "반복 중단 (" + (Set != null ? Set.records.Count : 0) + "/" + Total + ")";
        Running = false;
    }

    /// <summary>반복 중 에디터가 멈춘 횟수(콘솔 Error Pause 등). 멈추면 바로 다시 진행</summary>
    public int EditorPauses { get; private set; }
#if UNITY_EDITOR
    void OnEditorPause(UnityEditor.PauseState st)
    {
        if (st != UnityEditor.PauseState.Paused || !Running) return;
        EditorPauses++;
        Debug.LogWarning("[Repeat] 에디터 일시정지 감지(콘솔 Error Pause 로 보임) → 반복 테스트 계속 진행 (" + EditorPauses + "회)");
        UnityEditor.EditorApplication.isPaused = false;
    }
    void OnDisable() { UnityEditor.EditorApplication.pauseStateChanged -= OnEditorPause; }
#endif

    public IEnumerator Run(SimulationDashboard dash, SetupPanelUI setup, Settings s)
    {
        Running = true; stopRequested = false; Config = s; EditorPauses = 0;
        int prevFps = Application.targetFrameRate;
        FastModeActive = s.fastMode;
        if (s.fastMode) Application.targetFrameRate = FastModeFps;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.pauseStateChanged += OnEditorPause;
#endif
        Total = Mathf.Clamp(s.count, 1, 100);
        Set = new RunSet { repeat = true, planned = Total, baseSeed = s.baseSeed, model = dash.CurrentModelName(), timeScale = Mathf.Clamp(s.timeScale, 1, 4),
                           inferTargetHz = Mathf.Clamp(setup.configuredInferenceRate, 1f, 30f), fastMode = s.fastMode, backgroundLoad = s.backgroundLoad, filterOn = TemporalLiquidFilter.Active };
        Set.Begin();
        WriteConfig(setup, s);
        var sim = dash.simulationManager;
        bool prevDbg = sim != null && sim.autoCaptureDebugDetectFrames, prevFail = sim != null && sim.autoCaptureFailureFrames;
        if (sim != null) { sim.autoCaptureDebugDetectFrames = false; sim.autoCaptureFailureFrames = false; }   // 반복 중 캡처 이미지 저장 끔
        int furnitureBase = setup.configuredFurnitureCount, liquidsBase = setup.configuredLiquidCount;
        bool useDensity = s.density > 0f;
        float density = useDensity ? Mathf.Clamp(s.density, 0.5f, 2f) : 1f;
        var liquidManager = sim != null ? sim.liquidRandomizer : null;
        bool previousStrictSpacing = liquidManager != null && liquidManager.StrictPlacementSpacing;
        if (liquidManager != null && useDensity) liquidManager.StrictPlacementSpacing = true;
        var furnitureManager = dash.furnitureRandomizer;
        bool previousPerimeter = furnitureManager != null && furnitureManager.PreferPerimeterPlacement;
        if (furnitureManager != null && useDensity) furnitureManager.PreferPerimeterPlacement = true;
        _restore = () =>
        {
            if (sim != null) { sim.autoCaptureDebugDetectFrames = prevDbg; sim.autoCaptureFailureFrames = prevFail; }
            setup.configuredFurnitureCount = furnitureBase;
            setup.configuredLiquidCount = liquidsBase;
            if (liquidManager != null) liquidManager.StrictPlacementSpacing = previousStrictSpacing;
            if (furnitureManager != null) furnitureManager.PreferPerimeterPlacement = previousPerimeter;
            if (dash.Scorer != null) { dash.Scorer.writeLogs = false; dash.Scorer.logDir = ""; dash.Scorer.fpDir = ""; }
#if UNITY_EDITOR
            UnityEditor.EditorApplication.pauseStateChanged -= OnEditorPause;
#endif
            FastModeActive = false;
            if (s.fastMode) Application.targetFrameRate = prevFps;
        };
        var clearanceTracker = dash.coverageTracker;
        var navAgent = dash.robotMovement != null ? dash.robotMovement.GetComponent<UnityEngine.AI.NavMeshAgent>() : null;
        float footprint = navAgent != null ? navAgent.radius : 0.16f;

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
            // 잡동사니는 그 뒤에 뽑음(기존 시드의 방·바닥·물체·가구 조건 유지)
            int clutterN = s.maxClutter > 0 ? rng.Next(0, s.maxClutter + 1) : 0;
            if (s.clutterFixed) clutterN = Mathf.Max(0, s.maxClutter);   // 고정 개수(추첨 순서는 그대로)
            int clutterSeed = rng.Next();
            if (useDensity)
            {
                furnN = Mathf.RoundToInt(DensityFurniture[roomIdx] * density);
                clutterN = Mathf.RoundToInt(DensityClutter[roomIdx] * density);
                setup.configuredLiquidCount = Mathf.RoundToInt(DensityLiquids[roomIdx] * density);
            }
            setup.configuredFurnitureCount = furnN;

            int[] sizes = RoomSizes;
            var rec = new RunRecord { index = Current, seed = seed, model = Set.model, room = sizes[roomIdx] + "x" + sizes[roomIdx], furniture = furnN, inferTargetHz = Set.inferTargetHz };
            rec.targetFurniture = furnN; rec.targetClutter = clutterN; rec.targetLiquids = setup.configuredLiquidCount;
            // 다음 회차 전 여유 메모리가 회복되지 않으면 완료된 회차만 보존한다.
            {
                float w0 = Time.realtimeSinceStartup;
                double mem = SystemMemory.AvailableGB();
                while (!double.IsNaN(mem) && mem < MinFreeMemGB && Time.realtimeSinceStartup - w0 < MemWaitMaxS && !stopRequested)
                {
                    StatusText = "회차 " + Current + "/" + Total + " 메모리 대기 (여유 " + mem.ToString("F1") + "GB < " + MinFreeMemGB + "GB)";
                    yield return new WaitForSecondsRealtime(2f);
                    mem = SystemMemory.AvailableGB();
                }
                rec.memFreeGB = mem; rec.memWaitS = Time.realtimeSinceStartup - w0;
                if (rec.memWaitS > 1f) Debug.Log("[Repeat] 메모리 대기 " + rec.memWaitS.ToString("F0") + "s (여유 " + mem.ToString("F1") + "GB)");
                if (stopRequested) break;
                if (!double.IsNaN(mem) && mem < MinFreeMemGB)
                {
                    Set.stopReason = "여유 메모리 2.5GB 미만이 30분 동안 회복되지 않음";
                    Debug.LogWarning("[Repeat] " + Set.stopReason);
                    break;
                }
            }
            Pending = rec;
            if (dash.Scorer != null) { dash.Scorer.writeLogs = s.writeFrameLogs; dash.Scorer.logDir = s.writeFrameLogs ? Set.outDir + "/iter_" + Current.ToString("00") : ""; dash.Scorer.fpDir = Set.outDir + "/fp"; dash.Scorer.fpTag = "iter_" + Current.ToString("00"); }

            // 준비(방·바닥·시나리오): 실제 시간 60초 제한 → 같은 시드로 1회 재시도 → 실패하면 setup_fail 로 기록하고 다음 회차
            bool ready = false;
            for (int attempt = 1; attempt <= (useDensity ? PlacementAttempts : 2) && !ready && !stopRequested; attempt++)
            {
                rec.setupTries = attempt;
                StatusText = "회차 " + Current + "/" + Total + " 준비(방·바닥)" + (attempt > 1 ? " 재시도" : "");
                float deadline = Time.realtimeSinceStartup + SetupTimeoutS;
                var room = dash.roomSizeManager;
                setup.SelectRoomSize(roomIdx);
                while (room != null && (room.IsRoomScenePending || room.LoadedRoomScene != room.roomScenePrefix + sizes[roomIdx]) && Time.realtimeSinceStartup < deadline) yield return null;
                yield return new WaitForSecondsRealtime(0.5f);
                setup.SelectFloor(floorIdx);
                if (useDensity && rec.clearRoomCells == 0 && clearanceTracker != null)
                {
                    dash.furnitureRandomizer?.ClearAll();
                    ClearNegatives();
                    yield return null;
                    Physics.SyncTransforms();
                    rec.clearRoomCells = clearanceTracker.CountConnectedPlacementCells(Vector3.zero, footprint);
                }
                int variant = useDensity ? (attempt - 1) * 100003 : 0;
                rec.placementSeed = unchecked(seed + variant) & int.MaxValue;
                bool started = false, placed = false;
                var co = dash.StartCoroutine(Wrap(dash.StartIterationAsync(seed, () =>
                {
                    PlaceNegatives(unchecked(negSeed + variant), negN, sizes[roomIdx], dash.robotMovement);
                    PlaceClutter(unchecked(clutterSeed + variant), clutterN, sizes[roomIdx], dash.robotMovement, useDensity);
                    FillConditions(rec, dash);
                    if (useDensity)
                    {
                        Physics.SyncTransforms();
                        rec.placedRoomCells = clearanceTracker != null && dash.robotMovement != null
                            ? clearanceTracker.CountConnectedPlacementCells(dash.robotMovement.transform.position, footprint) : 0;
                        rec.furniture = dash.furnitureRandomizer != null ? dash.furnitureRandomizer.Spawned.Count : 0;
                    }
                    placed = !useDensity || (rec.clearRoomCells > 0 &&
                        rec.placedRoomCells >= rec.clearRoomCells * MinimumReachableFraction &&
                        rec.furniture == furnN && rec.clutterCount == clutterN && rec.liquidCount == rec.targetLiquids);
                    if (!placed)
                        Debug.LogWarning($"[Repeat] 배치 다시 뽑기 ({attempt}/{PlacementAttempts}) 도달 {rec.placedRoomCells}/{rec.clearRoomCells}, 가구 {rec.furniture}/{furnN}, 액체 {rec.liquidCount}/{rec.targetLiquids}, 잡동사니 {rec.clutterCount}/{clutterN}");
                }, () => placed, rec.placementSeed), () => started = true));
                while (!started && Time.realtimeSinceStartup < deadline && !stopRequested) yield return null;
                ready = started && placed;
                if (!ready)
                {
                    if (co != null) dash.StopCoroutine(co);
                    if (!started)
                        Debug.LogWarning("[Repeat] 회차 " + Current + " 준비 시간 초과(" + SetupTimeoutS + "s, 시도 " + attempt + ")");
                    dash.EndIteration(); ClearNegatives();
                    yield return new WaitForSecondsRealtime(1f);
                }
            }
            if (!ready)
            {
                rec.endReason = stopRequested ? "stopped" : "setup_fail";
                rec.m = new LiveGtScorer.Metrics();
                Set.Append(rec); Pending = null;
                if (dash.Scorer != null && dash.Scorer.Running) dash.Scorer.End();
                continue;
            }

            IterationStartedAt = Time.realtimeSinceStartup;
            StatusText = "회차 " + Current + "/" + Total + " 주행";
            string reason = "";
            var robot = dash.robotMovement;
            float detectSince = -1f;
            // 회차 시간 제한: 방 크기 비례(4x4 150s · 8x8 300s · 12x12 600s, 시뮬레이션 시간) 또는 설정값
            float timeLimit = s.timeLimitByRoom ? RoomTimeLimit(sizes[roomIdx]) : s.timeLimit;
            rec.timeLimitS = timeLimit;
            // 배속: Time.timeScale 만 올림(로봇 속도 그대로). 아래 시간은 모두 시뮬레이션 시간(Time.time)
            //  - 추론은 SimulationManager 가 Time.time 기준 주기(1/30초)로 예약 → 시뮬레이션 초당 30회 = 실제 30·k 회/s
            float k = TimeScale;
            Time.timeScale = k;
            IterationSimStartedAt = Time.time;
            // 갇힘: 30초(시뮬) 동안 순회율 증가 1%p 미만(또는 경로 계획이 끝났는데 95% 미만) → 0.3m 후진 + 가장 가까운 안 간 칸으로 재계획(최대 2번, 각 15초 확인)
            //       그래도 진전 없으면 stuck 으로 끝냄. 진전이 생기면 시도 횟수는 다시 0
            var covHist = new Queue<(float t, float cov)>();
            var shortestRemaining = new Dictionary<Vector3Int, float>();
            float lastRouteProgressAt = float.NegativeInfinity;
            float nextCovSample = 0f;
            int episodeTries = 0; float recoverAt = -1f, recoverCov = 0f;
            float finishAt = -1f; Vector3 finishTarget = default;
            var tracker = dash.coverageTracker;
            while (!stopRequested)
            {
                if (Time.timeScale == 0f) {
                    yield return null;
                    continue;
                }
                if (!Mathf.Approximately(Time.timeScale, k)) Time.timeScale = k;   // 배속 고정
                float now = Time.time;
                if (robot != null)
                {
                    if (robot.IsLiquidCurrentlyDetected) { if (detectSince < 0) detectSince = now; else if (now - detectSince > 1.5f) { dash.ContinueAfterDetection(); detectSince = -1f; } }
                    else detectSince = -1f;
                    // 감지 후 정지(감지 정지 + 근접 완전 정지)에 쓴 시간
                    if (robot.IsLiquidCurrentlyDetected || robot.IsInProximityFullStop) rec.detectStopS += Time.deltaTime;
                }
                float cov = dash.CoveragePercent();
                if (cov >= CoverageDonePct) { reason = "coverage"; break; }
                if (tracker != null) rec.reachableCells = tracker.ValidCellCount;
                if (now - IterationSimStartedAt >= timeLimit) { reason = "time_limit"; break; }
                if (now >= nextCovSample)
                {
                    nextCovSample = now + 1f;
                    covHist.Enqueue((now, cov));
                    while (covHist.Count > 1 && now - covHist.Peek().t > StuckWindowS + 0.5f) covHist.Dequeue();
                    var oldest = covHist.Peek();
                    bool waitingDetect = robot != null && robot.IsLiquidCurrentlyDetected;
                    if (robot != null && robot.TryGetRemainingCoveragePath(out var goal, out float remaining))
                    {
                        var cell = Vector3Int.RoundToInt(goal * 20f);
                        if (!shortestRemaining.TryGetValue(cell, out float best) || best - remaining >= RouteProgressMetres)
                        {
                            shortestRemaining[cell] = remaining;
                            lastRouteProgressAt = now;
                        }
                    }
                    // 이미 방문한 칸을 가로질러도 완전한 경로에서 목표에 가까워지면 진행 중이다.
                    // 같은 목표로 되돌아가는 경우에는 기존 최단 잔여 거리보다 가까워져야 한다.
                    bool routeProgressing = now - lastRouteProgressAt <= RouteProgressGraceS;
                    if (recoverAt >= 0f)
                    {
                        // 복구 후 15초 안에 1%p 이상 늘면 해결
                        if (cov - recoverCov >= StuckMinGainPct) { recoverAt = -1f; episodeTries = 0; covHist.Clear(); covHist.Enqueue((now, cov)); }
                        else if (now - recoverAt >= RecoveryCheckS && !routeProgressing)
                        {
                            recoverAt = -1f;
                            if (episodeTries >= MaxRecoveries) { reason = "stuck"; break; }
                            if (TryRecover(dash, robot, rec)) { episodeTries++; recoverAt = now; recoverCov = cov; }
                            else { reason = "stuck"; break; }
                        }
                    }
                    else if (!waitingDetect)
                    {
                        // 마무리 단계: 지그재그 계획이 끝나면 안 간 도달 가능 칸을 가까운 순서로 방문
                        bool planDone = robot != null && robot.IsSweepPlanComplete;
                        if (planDone && tracker != null)
                        {
                            if (rec.finishStartS < 0f) { rec.finishStartS = now - IterationSimStartedAt; Debug.Log("[Repeat] 마무리 단계 시작 (순회 " + cov.ToString("F1") + "%)"); }
                            if (robot.IsFinishTargetActive && finishAt >= 0f && now - finishAt > FinishTargetTimeoutS && !routeProgressing)
                            { tracker.MarkUnreachable(finishTarget); robot.CancelFinishTarget(); }
                            if (!robot.IsFinishTargetActive)
                            {
                                Vector3? t = null;
                                for (int tries = 0; tries < 5; tries++)
                                {
                                    t = tracker.GetNearestUnvisitedCell(robot.transform.position);
                                    if (!t.HasValue) break;
                                    if (robot.GoToFinishTarget(t.Value)) break;
                                    tracker.MarkUnreachable(t.Value); t = null;
                                }
                                if (!t.HasValue && tracker.GetNearestUnvisitedCell(robot.transform.position) == null) { reason = "coverage"; break; }   // 갈 수 있는 안 간 칸이 없음
                                if (t.HasValue) { finishTarget = t.Value; finishAt = now; rec.finishTargets++; }
                            }
                        }
                        float minGain = planDone && tracker != null && tracker.ValidCellCount > 0 ? Mathf.Min(StuckMinGainPct, 300f / tracker.ValidCellCount) : StuckMinGainPct;
                        bool noGain = now - IterationSimStartedAt >= StuckWindowS && now - oldest.t >= StuckWindowS - 0.5f && cov - oldest.cov < minGain;
                        if (noGain && !routeProgressing)
                        {
                            if (episodeTries >= MaxRecoveries || !TryRecover(dash, robot, rec)) { reason = "stuck"; break; }
                            episodeTries++; recoverAt = now; recoverCov = cov;
                        }
                    }
                }
                yield return null;
            }
            if (stopRequested && reason == "") reason = "stopped";
            rec.endReason = reason;
            rec.coverage = dash.CoveragePercent();
            rec.decisionMode = PredictionDecisionController.Instance != null && PredictionDecisionController.Instance.PredictionMode ? "prediction" : "gt";
            if (PredictionDecisionController.Instance != null) PredictionDecisionController.Instance.End();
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

        _restore?.Invoke(); _restore = null;
        Set.finished = true;
        Set.editorPauses = EditorPauses;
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
        P("time_limit_s", s.timeLimitByRoom ? "\"방 비례(안전장치): 4x4 300 · 8x8 900 · 12x12 1800\"" : s.timeLimit.ToString(CultureInfo.InvariantCulture));
        P("coverage_done_pct", CoverageDonePct.ToString(CultureInfo.InvariantCulture));
        P("decision_mode", setup.decisionByPrediction ? "\"prediction: 필터 확정 감지 → 바닥 투영점 접근(0.45m) → 3회 중 2회(0.3m) 확정\"" : "\"gt: 정답 위치 기반 근접 감속·정지(이전 방식)\"");
        P("coverage_basis", "\"NavMesh 경로로 갈 수 있는 바닥 칸(가구 제외) + 지그재그 뒤 마무리 단계\"");
        P("max_clutter", s.maxClutter.ToString(CultureInfo.InvariantCulture));
        P("clutter_fixed", s.clutterFixed ? "true" : "false");
        P("density_multiplier", s.density.ToString(CultureInfo.InvariantCulture));
        P("liquid_placement", "\"지그재그 경로 전체를 3구간으로 고르게\"");
        P("stuck_recovery", "\"0.3m 후진 + 가장 가까운 안 간 칸 재계획, 최대 2번(각 15초)\"");
        P("setup_timeout_s", SetupTimeoutS.ToString(CultureInfo.InvariantCulture));
        P("liquid_count", setup.configuredLiquidCount.ToString(CultureInfo.InvariantCulture));
        P("liquid_types", "\"" + setup.SelectedLiquidSummaryLabel() + "\"");
        P("furniture", setup.configuredFurnitureCount.ToString(CultureInfo.InvariantCulture));
        P("random_furniture", s.randomFurniture ? "true" : "false");
        P("max_furniture", s.maxFurniture.ToString(CultureInfo.InvariantCulture));
        P("stuck_rule", "\"" + StuckWindowS + "s 동안 순회율 증가 " + StuckMinGainPct + "%p 미만이며 최근 " + RouteProgressGraceS + "s 경로 진행 없음\"");
        P("frame_logs", s.writeFrameLogs ? "true" : "false");
        var sc = FindAnyObjectByType<LiveGtScorer>();
        P("temporal_filter", TemporalLiquidFilter.Active ? "true" : "false");
        P("gt_occlusion", sc != null && sc.occludeGt ? "true" : "false");
        P("lighting", "\"" + setup.ResolveLightingLabel() + "\"");
        P("inference_rate_target", setup.configuredInferenceRate.ToString(CultureInfo.InvariantCulture));
        P("stop_on_detect", setup.stopRobotWhenOnnxDetectsLiquid ? "true" : "false");
        P("time_scale", Mathf.Clamp(s.timeScale, 1, 4).ToString(CultureInfo.InvariantCulture));
        P("inference_target", "\"시뮬레이션 초당 " + Set.inferTargetHz.ToString("F0", CultureInfo.InvariantCulture) + "회(실제 " + (Set.inferTargetHz * Mathf.Clamp(s.timeScale, 1, 4)).ToString("F0", CultureInfo.InvariantCulture) + "회/s)\"");
        P("fast_mode", s.fastMode ? "true" : "false");
        P("min_free_mem_gb", MinFreeMemGB.ToString(CultureInfo.InvariantCulture));
        P("mem_wait_max_s", MemWaitMaxS.ToString(CultureInfo.InvariantCulture));
        P("background_load", s.backgroundLoad ? "\"백그라운드 부하 있음(게임 실행 중) — FPS·지연은 참고용\"" : "\"없음\"", true);
        sb.Append("}\n");
        File.WriteAllText(Path.Combine(Set.outDir, "config.json"), sb.ToString(), new UTF8Encoding(false));
    }

    public static void FillConditions(RunRecord rec, SimulationDashboard dash, IReadOnlyList<HardNegativeObject> negList = null)
    {
        var ci = CultureInfo.InvariantCulture;
        rec.lightStep = dash.setupPanel != null ? dash.setupPanel.LightBrightnessStepLabel : "";
        rec.lightAmbient = LiveLightingModel.CurrentAmbient;
        rec.robotLight = LiveLightingModel.CurrentHeadOn;
        rec.lightLux = LiveLightingModel.SensorLux;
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
        var cl = runner != null ? runner.Clutter : null;
        var ck = new List<string>(); var cp = new List<string>();
        if (cl != null) foreach (var o in cl) { if (o == null) continue; ck.Add(o.Kind); var p = o.transform.position; cp.Add(o.Kind + "@" + p.x.ToString("F3", ci) + " " + p.z.ToString("F3", ci) + " y" + o.transform.eulerAngles.y.ToString("F0", ci)); }
        rec.clutterCount = ck.Count; rec.clutterKinds = string.Join(" ", ck); rec.clutterPos = string.Join("; ", cp);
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

    // ── 바닥 잡동사니 ──
    readonly List<ClutterObject> clutter = new List<ClutterObject>();
    public IReadOnlyList<ClutterObject> Clutter => clutter;

    /// <summary>바닥 잡동사니 count 개: 종류 중복 없음, 액체 0.6m·로봇 1.0m·물체/잡동사니 0.5m·가구 바깥(반지름+0.05m) 이상, 벽에서 반지름+0.1m, 무작위 회전</summary>
    public void PlaceClutter(int seed, int count, float roomSize, BasicRobotNavMovement robot, bool allowRepeats = false)
    {
        ClearClutter();
        if (count <= 0) return;
        var prefabs = Resources.LoadAll<ClutterObject>("Clutter");
        var pool = new List<ClutterObject>(prefabs);
        pool.Sort((a, b) => string.CompareOrdinal(a.Kind, b.Kind));
        var rng = new System.Random(seed);
        var liquids = new List<Vector3>();
        try { foreach (var g in GameObject.FindGameObjectsWithTag("Liquid")) liquids.Add(g.transform.position); } catch (UnityException) { }
        var furn = new List<Bounds>();
        foreach (var fmgr in FindObjectsByType<FurnitureManager>(FindObjectsSortMode.None))
            foreach (var g in fmgr.Spawned) { if (g == null) continue; bool any = false; Bounds b = default; foreach (var r in g.GetComponentsInChildren<Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); } if (any) furn.Add(b); }
        var fm = FindAnyObjectByType<FloorManager>();
        float floorY = fm != null && fm.floorRenderer != null ? fm.floorRenderer.bounds.max.y : 0f, half = roomSize * 0.5f;
        Vector3 rp = robot != null ? robot.transform.position : Vector3.zero;
        for (int i = 0; i < count; i++)
        {
            if (pool.Count == 0)
            {
                if (!allowRepeats || prefabs.Length == 0) break;
                pool.AddRange(prefabs);
                pool.Sort((a, b) => string.CompareOrdinal(a.Kind, b.Kind));
            }
            var prefab = pool[rng.Next(pool.Count)]; pool.Remove(prefab);
            float rad = prefab.Radius;
            for (int t = 0; t < 200; t++)
            {
                var p = new Vector3((float)(rng.NextDouble() * 2 - 1) * (half - rad - 0.1f), floorY, (float)(rng.NextDouble() * 2 - 1) * (half - rad - 0.1f));
                float yaw = (float)rng.NextDouble() * 360f;
                var p2 = new Vector2(p.x, p.z);
                bool ok = Vector2.Distance(p2, new Vector2(rp.x, rp.z)) > 1.0f;
                foreach (var l in liquids) ok &= Vector2.Distance(p2, new Vector2(l.x, l.z)) > (allowRepeats ? 0.35f : 0.6f) + rad;
                foreach (var n in negs) ok &= n == null || Vector2.Distance(p2, new Vector2(n.transform.position.x, n.transform.position.z)) > 0.5f + rad;
                foreach (var c in clutter) ok &= Vector2.Distance(p2, new Vector2(c.transform.position.x, c.transform.position.z)) > (allowRepeats ? c.Radius + rad + 0.05f : 0.5f);
                foreach (var b in furn) { float dx = Mathf.Max(b.min.x - p.x, 0f, p.x - b.max.x), dz = Mathf.Max(b.min.z - p.z, 0f, p.z - b.max.z); ok &= Mathf.Sqrt(dx * dx + dz * dz) > rad + 0.05f; }
                if (!ok) continue;
                var obj = Instantiate(prefab, p, Quaternion.Euler(0f, yaw, 0f));
                clutter.Add(obj); break;
            }
        }
    }

    public void ClearClutter()
    {
        foreach (var o in clutter) if (o != null) { o.gameObject.SetActive(false); Destroy(o.gameObject); }
        clutter.Clear();
    }

    public void ClearNegatives()
    {
        ClearClutter();
        foreach (var o in negs) if (o != null) { o.gameObject.SetActive(false); Destroy(o.gameObject); }
        negs.Clear();
    }

    void OnDestroy() => ClearNegatives();
}
