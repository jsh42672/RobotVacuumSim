using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// D1: Claude Code 없이 Unity 단독(batchmode 포함)으로 밤새 데이터 생성.
///   Unity.exe -batchmode -projectPath . -executeMethod DataGenBatch.RunAll -logFile outputs/unity_gen.log   (run_datagen.bat)
/// - plan.md 사양: eval_set_v2(시드 0~9, 바닥 4×자세 5, Empty/Metaball/Flat × 물·콜라) → train_set(시드 100~174, Empty/Flat, 물 70·콜라 30)
///   공통: sRGB PNG, 1024 렌더 → 512 축소, M1 조명 분포, 웅덩이 거리 0.3m 이상, 가시성 재추첨
/// - 이어하기: 상태 파일(outputs/gen_state.json) + 러너 resume(파일이 다 있는 포즈 건너뜀, CSV 이어쓰기)
/// - 실패: 러너 예외 또는 15분 동안 새 이미지 없음 → Play 종료 후 같은 작업 다시 시작. 같은 포즈에서 2번 실패하면 gen_skip.txt 에 넣고 건너뜀
/// - 진행: outputs/gen_log.txt 에 100장마다 진행률·경과·예상 종료 (러너가 기록), 세트가 끝나면 tools/datagen_summary.py → excluded.csv, summary.txt
/// - 모두 끝나면 outputs/gen_done.txt, batchmode 면 Unity 종료
/// Play 진입·종료 때 도메인 리로드가 일어나므로 상태는 파일로만 이어감 (Library/DataGenActiveState.txt 가 현재 상태 파일 경로)
/// </summary>
[InitializeOnLoad]
public static class DataGenBatch
{
    [Serializable]
    public class Job
    {
        public string name, outRoot, variantMode;
        public int seedStart, seedCount, expected, maxImages;
        public bool metaball, done;
        public float colaFraction = 0.3f;
        // v3: 헷갈리는 물체·웅덩이 거리. 이전 작업은 기본값(없음, 0.3m)
        public string negMode = "none";
        public float negFraction = 0.25f, liquidDistMin = 0.3f, liquidVyMin = 0.25f;
        public bool negEval, balance;
        public int onlyPose = -1;
    }

    [Serializable]
    public class State
    {
        public List<Job> jobs = new List<Job>();
        public int current;
        public string phase = "start";        // start → playing → stopping → (다음 작업) … → finished
        public string stateFile, doneFile, logFile;
        public bool quitWhenDone;
        public string lastFaultPose = "";
        public int lastFaultCount, faultsTotal;
        public string startedAt;
    }

    const string Pointer = "Library/DataGenActiveState.txt";
    const string MainScenePath = "Assets/Scenes/MainScene.unity";
    const double StallSeconds = 15 * 60;

    static State st;
    static int lastImages = -1;
    static double lastProgressTime;
    static double nextTick;

    static DataGenBatch()
    {
        EditorApplication.update += Tick;
        if (File.Exists(Pointer))
        {
            var path = File.ReadAllText(Pointer).Trim();
            if (File.Exists(path)) st = JsonUtility.FromJson<State>(File.ReadAllText(path));
        }
    }

    // ── 진입점 ──────────────────────────────────────────────────────────────

    /// <summary>본 생성: eval_set_v2 → train_set. 이전 상태가 있으면 이어서</summary>
    public static void RunAll()
    {
        Begin("outputs/gen_state.json", "outputs/gen_done.txt", "outputs/gen_log.txt", new List<Job>
        {
            new Job { name = "eval_set_v2", outRoot = "outputs/eval_set_v2", variantMode = "eval_both", seedStart = 0, seedCount = 10, metaball = true,
                      expected = 10 * 4 * 5 * (1 + 2 * 2) },
            new Job { name = "train_set", outRoot = "outputs/train_set", variantMode = "train_mix", seedStart = 100, seedCount = 75, metaball = false, colaFraction = 0.3f,
                      expected = 75 * 4 * 5 * 2 },
        }, Application.isBatchMode);
    }

    const int NegKinds = 8, NegSeedsPerKind = 5;

    static List<Job> JobsV3(string root) => new List<Job>
    {
        // 기존 eval 구성(물체 없음)
        new Job { name = "eval_set_v3", outRoot = root + "/eval_set_v3", variantMode = "eval_both", seedStart = 0, seedCount = 10, metaball = true,
                  liquidDistMin = 0.15f, liquidVyMin = 0.20f, expected = 10 * 4 * 5 * (1 + 2 * 2) },
        // 물체 평가: 종류 8 × 시드 5 × 바닥 4 = 종류당 20 포즈, 포즈마다 Empty·Flat·NegFlat·Neg
        new Job { name = "eval_set_v3_neg", outRoot = root + "/eval_set_v3_neg", variantMode = "train_mix", seedStart = 500, seedCount = NegKinds * NegSeedsPerKind, metaball = false,
                  negMode = "eval", negEval = true, balance = true, onlyPose = 0, liquidDistMin = 0.15f, liquidVyMin = 0.20f, expected = NegKinds * NegSeedsPerKind * 4 * 4 },
        // 물체 포즈 2/7 → 이미지 기준 25%(물체만 12.5% + 액체와 함께 12.5%). 포즈당 2장, 물체 포즈는 3장 → 시드 66개로 약 3,017장
        new Job { name = "train_set_v3", outRoot = root + "/train_set_v3", variantMode = "train_mix", seedStart = 100, seedCount = 66, metaball = false, colaFraction = 0.3f,
                  negMode = "mix", negFraction = 2f / 7f, liquidDistMin = 0.15f, liquidVyMin = 0.20f, expected = 3017 },
    };

    /// <summary>v3 본 생성: eval_set_v3 → eval_set_v3_neg → train_set_v3 (run_datagen.bat)</summary>
    public static void RunAllV3() => Begin("outputs/gen_state_v3.json", "outputs/gen_done_v3.txt", "outputs/gen_log_v3.txt", JobsV3("outputs"), Application.isBatchMode);

    /// <summary>v3 테스트: 작업마다 5장 (outputs/gen_test_v3). 학습 작업은 물체 배치를 확인하려고 모든 포즈에 물체를 둔다</summary>
    public static void RunTestV3()
    {
        string root = "outputs/gen_test_v3"; var jobs = JobsV3(root);
        foreach (var j in jobs) { j.expected = 5; j.maxImages = 5; if (j.negMode == "mix") j.negFraction = 1f; }
        Begin(root + "/gen_state.json", root + "/gen_done.txt", root + "/gen_log.txt", jobs, Application.isBatchMode);
    }

    /// <summary>N1-E: 헷갈리는 물체 오탐 측정 세트(outputs/negatives_eval)</summary>
    public static void RunNegativesEval(string root, int maxImages)
    {
        var j = JobsV3("outputs")[1]; j.name = "negatives_eval"; j.outRoot = root; j.maxImages = maxImages; if (maxImages > 0) j.expected = maxImages;
        Begin(root + "_state.json", root + "_done.txt", root + "_log.txt", new List<Job> { j }, Application.isBatchMode);
    }

    /// <summary>테스트: outputs/gen_test 에 eval_set_v2 설정으로 maxImages 장 (batchmode 에서는 끝나면 종료)</summary>
    public static void RunTest() => RunTestWith("outputs/gen_test", 5);

    /// <summary>Editor 비교용: 같은 설정으로 다른 폴더에</summary>
    public static void RunTestWith(string root, int images)
    {
        Begin(root + "/gen_state.json", root + "/gen_done.txt", root + "/gen_log.txt", new List<Job>
        {
            new Job { name = "test_eval", outRoot = root + "/eval", variantMode = "eval_both", seedStart = 0, seedCount = 10, metaball = true,
                      expected = images, maxImages = images },
        }, Application.isBatchMode);
    }

    static void Begin(string stateFile, string doneFile, string logFile, List<Job> jobs, bool quit)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(stateFile));
        State prev = File.Exists(stateFile) ? JsonUtility.FromJson<State>(File.ReadAllText(stateFile)) : null;
        if (prev != null && prev.phase != "finished")
        {
            st = prev;                                  // 이어하기
            st.quitWhenDone = quit;
            if (st.phase != "start") st.phase = "start"; // 이전 실행이 중간에 끊김 → 현재 작업 다시 시작(resume)
            Log("이어하기: 작업 " + st.current + " (" + Cur?.name + ")");
        }
        else
        {
            st = new State { jobs = jobs, stateFile = stateFile, doneFile = doneFile, logFile = logFile, quitWhenDone = quit,
                             startedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) };
            if (File.Exists(doneFile)) File.Move(doneFile, doneFile + ".prev_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture));
            Log("시작: " + string.Join(", ", jobs.ConvertAll(j => j.name)));
        }
        Save();
        File.WriteAllText(Pointer, stateFile);
        nextTick = 0;
    }

    static Job Cur => st != null && st.current < st.jobs.Count ? st.jobs[st.current] : null;

    static void Save()
    {
        if (st == null) return;
        File.WriteAllText(st.stateFile, JsonUtility.ToJson(st, true));
    }

    static void Log(string msg)
    {
        string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  [DataGen] " + msg;
        Debug.Log(line);
        if (st != null && !string.IsNullOrEmpty(st.logFile))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(st.logFile));
            File.AppendAllText(st.logFile, line + Environment.NewLine);
        }
    }

    // ── 상태 기계 ───────────────────────────────────────────────────────────

    static void Tick()
    {
        if (st == null || st.phase == "finished") return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        double now = EditorApplication.timeSinceStartup;
        if (now < nextTick) return;
        nextTick = now + 1.0;

        bool playing = EditorApplication.isPlaying;
        bool changing = EditorApplication.isPlayingOrWillChangePlaymode != EditorApplication.isPlaying;
        if (changing) return;

        switch (st.phase)
        {
            case "start":
                if (playing) { EditorApplication.isPlaying = false; return; }
                if (Cur == null) { Finish(); return; }
                StartJob();
                return;

            case "playing":
                if (!playing)
                {
                    // 예기치 않게 Play 가 끝남 → 실패로 보고 다시 시작
                    RecordFault("Play 모드가 예기치 않게 종료");
                    st.phase = "start"; Save();
                    return;
                }
                var runner = UnityEngine.Object.FindAnyObjectByType<EvalSetCaptureRunner>();
                if (runner == null) return;
                if (lastImages != runner.ImagesThisRun) { lastImages = runner.ImagesThisRun; lastProgressTime = now; }
                if (runner.IsDone)
                {
                    Cur.done = true;
                    Log(Cur.name + " 캡처 끝 (이번 실행 " + runner.ImagesThisRun + "장)");
                    st.phase = "stopping"; Save();
                    EditorApplication.isPlaying = false;
                }
                else if (runner.Faulted || now - lastProgressTime > StallSeconds)
                {
                    RecordFault(runner.Faulted ? "러너 예외" : "15분 동안 새 이미지 없음");
                    st.phase = "stopping"; Save();
                    EditorApplication.isPlaying = false;
                }
                return;

            case "stopping":
                if (playing) return;
                if (Cur != null && Cur.done)
                {
                    RunSummary(Cur);
                    st.current++;
                }
                st.phase = "start"; Save();
                return;
        }
    }

    static void StartJob()
    {
        var job = Cur;
        var scene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
        var r = UnityEngine.Object.FindAnyObjectByType<EvalSetCaptureRunner>(FindObjectsInactive.Include);
        if (r == null) { Log("EvalSetCaptureRunner 없음 → 중단"); st.phase = "finished"; Save(); Quit(1); return; }
        r.outputRoot = job.outRoot;
        r.seedStart = job.seedStart; r.seedCount = job.seedCount;
        r.includeMetaball = job.metaball; r.flatWaterOnly = false;
        r.variantMode = job.variantMode; r.colaFraction = job.colaFraction;
        r.checkFrameLimit = 0; r.maxPoses = 0; r.maxImages = job.maxImages;
        r.balanceBrightDark = job.balance; r.forceKind = 0; r.runM1Checks = false; r.debugPreview = false;
        r.onlyFloorIdx = -1; r.onlyPoseIdx = job.onlyPose; r.ablations = "";
        r.negMode = job.negMode; r.negFraction = job.negFraction; r.negEvalVariant = job.negEval; r.negSeedsPerKind = NegSeedsPerKind;
        r.liquidDistMin = job.liquidDistMin; r.liquidVyMin = job.liquidVyMin;
        r.useLightingModel = true; r.useCameraModel = true; r.warmupRenders = 2; r.minPreviewVisibility = 0.25f;
        r.saveSrgbPng = true; r.exportWidth = 512; r.exportHeight = 512; r.renderResolution = 1024;
        r.resume = true; r.jobName = job.name; r.expectedImages = job.expected; r.progressLogPath = st.logFile;
        r.enabled = true; r.autoStart = true;
        Log(job.name + " 시작 (" + job.outRoot + ", 예상 " + job.expected + "장)");
        lastImages = -1; lastProgressTime = EditorApplication.timeSinceStartup;
        st.phase = "playing"; Save();
        EditorApplication.isPlaying = true;
    }

    static void RecordFault(string why)
    {
        st.faultsTotal++;
        string cur = "";
        var job = Cur;
        if (job != null)
        {
            string curPath = Path.Combine(job.outRoot, "gen_current.txt");
            if (File.Exists(curPath)) cur = File.ReadAllText(curPath).Trim();
        }
        if (cur == st.lastFaultPose) st.lastFaultCount++; else { st.lastFaultPose = cur; st.lastFaultCount = 1; }
        Log("실패: " + why + " (포즈 " + cur + ", 같은 포즈 " + st.lastFaultCount + "회, 누적 " + st.faultsTotal + ")");
        if (job != null && cur.Length > 0 && st.lastFaultCount >= 2)
        {
            File.AppendAllText(Path.Combine(job.outRoot, "gen_skip.txt"), cur + Environment.NewLine);
            Log("포즈 건너뛰기 목록에 추가: " + cur);
            st.lastFaultCount = 0; st.lastFaultPose = "";
        }
        Save();
    }

    static void RunSummary(Job job)
    {
        try
        {
            var psi = new ProcessStartInfo("python", "tools/datagen_summary.py \"" + job.outRoot + "\"")
            { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
              WorkingDirectory = Path.GetFullPath(".") };
            using (var p = Process.Start(psi))
            {
                string o = p.StandardOutput.ReadToEnd(), e = p.StandardError.ReadToEnd();
                p.WaitForExit();
                Log(job.name + " 검사·요약 끝 (exit " + p.ExitCode + ")\n" + o + e);
            }
        }
        catch (Exception ex) { Log(job.name + " 요약 실패: " + ex.Message); }
    }

    static void Finish()
    {
        st.phase = "finished"; Save();
        File.WriteAllText(st.doneFile, "done " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) +
                          "  started " + st.startedAt + "  faults " + st.faultsTotal + Environment.NewLine);
        Log("모두 끝: " + st.doneFile);
        if (File.Exists(Pointer)) File.Delete(Pointer);
        if (st.quitWhenDone) Quit(0);
    }

    static void Quit(int code)
    {
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }

    [MenuItem("Tools/Data Gen/Run All (이어하기)")]
    static void MenuRunAll() => RunAll();

    [MenuItem("Tools/Data Gen/Stop")]
    static void MenuStop()
    {
        if (st != null) { st.phase = "finished"; Save(); }
        if (File.Exists(Pointer)) File.Delete(Pointer);
        if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
    }
}
