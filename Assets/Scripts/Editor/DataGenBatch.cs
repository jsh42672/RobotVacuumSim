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
        public bool flat = true;
        public float colaFraction = 0.3f;
        // v3: 헷갈리는 물체·웅덩이 거리. 이전 작업은 기본값(없음, 0.3m)
        public string negMode = "none";
        public bool cameraV5 = false, darkOnly = false;
        // R5: 조명 종류 강제(0 = 분포, 2 = 어두움만), 잡동사니 장면
        public int forceKind = 0;
        public bool trainClutter;
        public string clutterKinds = "";
        public float negFraction = 0.25f, liquidDistMin = 0.3f, liquidVyMin = 0.25f;
        public bool negEval, balance;
        public int onlyPose = -1;
        // 기준 노출 고정(0 = 첫 장면에서 잼)
        public float acesEv = 0f, meterTarget = 0f;
        // 미리보기용
        public int onlyFloor = -1, negOnlyKind = -1;
        public string ablations = "";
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

    /// <summary>T4: Metaball 학습 세트. 시드 300~329(평가 0~9·500~539, 학습 100~165 와 겹치지 않음) × 바닥 4 × 자세 5 = Metaball 600장(물 70·콜라 30) + 가시성 검사용 Empty 600장</summary>
    static List<Job> JobsMetaV3(string root) => new List<Job>
    {
        new Job { name = "train_meta_v3", outRoot = root + "/train_meta_v3", variantMode = "train_mix", seedStart = 300, seedCount = 30, metaball = true, flat = false, colaFraction = 0.3f,
                  liquidDistMin = 0.15f, liquidVyMin = 0.20f, expected = 30 * 4 * 5 * 2 },
    };

    /// <summary>T4 본 생성(run_overnight_c2.bat)</summary>
    public static void RunTrainMetaV3() => Begin("outputs/gen_state_meta_v3.json", "outputs/gen_done_meta_v3.txt", "outputs/gen_log_meta_v3.txt", JobsMetaV3("outputs"), Application.isBatchMode);

    /// <summary>T4 테스트: Metaball 5장 + Empty 5장 (outputs/gen_test_meta_v3)</summary>
    public static void RunTestMetaV3()
    {
        string root = "outputs/gen_test_meta_v3"; var jobs = JobsMetaV3(root);
        jobs[0].expected = 10; jobs[0].maxImages = 10;
        Begin(root + "/gen_state.json", root + "/gen_done.txt", root + "/gen_log.txt", jobs, Application.isBatchMode);
    }

    /// <summary>N1-E: 헷갈리는 물체 오탐 측정 세트(outputs/negatives_eval)</summary>
    public static void RunNegativesEval(string root, int maxImages)
    {
        var j = JobsV3("outputs")[1]; j.name = "negatives_eval"; j.outRoot = root; j.maxImages = maxImages; if (maxImages > 0) j.expected = maxImages;
        Begin(root + "_state.json", root + "_done.txt", root + "_log.txt", new List<Job> { j }, Application.isBatchMode);
    }

    // ── T5 데이터 v4: 봉투·마른 얼룩·하이라이트 수정 후 재생성. 사양은 v3 와 같음(기준 노출도 v3 생성 때 값으로 고정 → 이어하기에도 안 바뀜) ──
    static List<Job> JobsV4(string root)
    {
        var v3 = JobsV3(root); var meta = JobsMetaV3(root)[0];
        v3[0].acesEv = 6.04f; v3[0].meterTarget = 0.2260f;
        v3[1].acesEv = 5.51f; v3[1].meterTarget = 0.2081f;
        v3[2].acesEv = meta.acesEv = 5.75f; v3[2].meterTarget = meta.meterTarget = 0.2074f;
        var jobs = new List<Job> { v3[0], v3[1], v3[2], meta };
        foreach (var j in jobs) { j.name = j.name.Replace("_v3", "_v4"); j.outRoot = j.outRoot.Replace("_v3", "_v4"); }
        return jobs;
    }

    // ── R2 v5dark: v4 와 같은 시드·포즈·설정에서 조명 표본이 어두운 포즈만 V5 카메라 모델로 다시 렌더(밝은 샘플은 v4 그대로 사용) ──
    // 어두운 샘플 수(v4 메타데이터): eval 400, eval_neg 319, train 1181, train_meta 510 = 2410장
    static List<Job> JobsV5Dark(string root)
    {
        var jobs = JobsV4(root);
        int[] dark = { 400, 319, 1181, 510 };
        for (int i = 0; i < jobs.Count; i++)
        {
            var j = jobs[i];
            j.name = j.name.Replace("_v4", "_v5dark"); j.outRoot = j.outRoot.Replace("_v4", "_v5dark");
            j.cameraV5 = true; j.darkOnly = true; j.expected = dark[i];
        }
        return jobs;
    }

    /// <summary>R2 본 생성: eval_set_v5dark → eval_set_v5dark_neg → train_set_v5dark → train_meta_v5dark (run_datagen_v5dark.bat)</summary>
    public static void RunAllV5Dark() => Begin("outputs/gen_state_v5dark.json", "outputs/gen_done_v5dark.txt", "outputs/gen_log_v5dark.txt", JobsV5Dark("outputs"), Application.isBatchMode);

    /// <summary>R2 흐름 테스트: 작업마다 5장 = 20장 (outputs/gen_test_v5dark)</summary>
    public static void RunTestV5Dark()
    {
        string root = "outputs/gen_test_v5dark"; var jobs = JobsV5Dark(root);
        foreach (var j in jobs) { j.maxImages = 5; j.expected = 5; }
        Begin(root + "/gen_state.json", root + "/gen_done.txt", root + "/gen_log.txt", jobs, Application.isBatchMode);
    }

    // ── R4 v5dark2: v5dark 와 같은 방식, 로봇 라이트 R4 B(세기 320·60°·아래 4°)로 어두운 샘플만 다시 렌더 ──
    static List<Job> JobsV5Dark2(string root)
    {
        var jobs = JobsV5Dark(root);
        foreach (var j in jobs) { j.name = j.name.Replace("_v5dark", "_v5dark2"); j.outRoot = root + "/" + j.name; }   // 루트 이름에는 치환하지 않음
        return jobs;
    }

    // ── R5 train_neg_v5dark3: C5c 음성 보강. 어두움 조명만(forceKind 2), V5, 라이트 B. 시드 3000~3209(기존 학습·평가 0~9·100~174·300~329·500~539·1200~1300 과 안 겹침) ──
    // 헷갈리는 물체 6종(거울·비닐·투명 시트·유리 접시·쟁반·스티커) × 시드 15 × 바닥 4(자세 0): 포즈마다 Empty·Flat·NegFlat·Neg
    // wooden_bowl_02 잡동사니 시드 15 × 바닥 4(자세 0): Empty(잡동사니)·Flat
    // 빈 바닥: 마루(plank 0)·화강암(granite 2) 각 시드 50(자세 0): Empty·Flat
    static List<Job> JobsNegV5Dark3(string root)
    {
        string dir = root + "/train_neg_v5dark3";
        var jobs = new List<Job>();
        string[] kinds = { "mirror", "plasticbag", "clearsheet", "glassplate", "steeltray", "sticker" };
        Job Base(string name, int s0, int n) => new Job { name = "train_neg_v5dark3_" + name, outRoot = dir + "/" + name, variantMode = "train_mix",
            seedStart = s0, seedCount = n, metaball = false, colaFraction = 0.3f, onlyPose = 0, cameraV5 = true, darkOnly = true, forceKind = 2,
            liquidDistMin = 0.15f, liquidVyMin = 0.20f, acesEv = 5.75f, meterTarget = 0.2074f };
        for (int k = 0; k < kinds.Length; k++)
        {
            var j = Base("hn_" + kinds[k], 3000 + 15 * k, 15);
            j.negMode = "eval"; j.negOnlyKind = k; j.negEval = false; j.expected = 15 * 4 * 4;
            jobs.Add(j);
        }
        var bowl = Base("clutter_bowl", 3090, 15); bowl.trainClutter = true; bowl.clutterKinds = "wooden_bowl_02"; bowl.expected = 15 * 4 * 2; jobs.Add(bowl);
        var plank = Base("floor_plank", 3110, 50); plank.onlyFloor = 0; plank.expected = 50 * 2; jobs.Add(plank);
        var granite = Base("floor_granite", 3160, 50); granite.onlyFloor = 2; granite.expected = 50 * 2; jobs.Add(granite);
        return jobs;
    }

    /// <summary>R5 빈 바닥 추가: 처음 작업은 바닥당 50장이라 시드 3210~3309 로 마루·화강암 각 50장 더(합계 200장)</summary>
    static List<Job> JobsNegV5Dark3Floor2(string root)
    {
        var jobs = JobsNegV5Dark3(root);
        var plank = jobs[7]; var granite = jobs[8];
        plank.name += "2"; plank.outRoot += "2"; plank.seedStart = 3210;
        granite.name += "2"; granite.outRoot += "2"; granite.seedStart = 3260;
        return new List<Job> { plank, granite };
    }

    public static void RunNegV5Dark3Floor2() => Begin("outputs/gen_state_v5dark3_floor2.json", "outputs/gen_done_v5dark3_floor2.txt", "outputs/gen_log_v5dark3_floor2.txt", JobsNegV5Dark3Floor2("outputs"), Application.isBatchMode);

    /// <summary>R5 본 생성(run_datagen_v5dark3.bat)</summary>
    public static void RunAllNegV5Dark3() => Begin("outputs/gen_state_v5dark3.json", "outputs/gen_done_v5dark3.txt", "outputs/gen_log_v5dark3.txt", JobsNegV5Dark3("outputs"), Application.isBatchMode);

    /// <summary>R5 흐름 테스트: 투명 시트 8장 + 유리 접시 4장 + 잡동사니 4장 + 마루 4장 = 20장 (outputs/gen_test_v5dark3)</summary>
    public static void RunTestNegV5Dark3()
    {
        string root = "outputs/gen_test_v5dark3"; var jobs = JobsNegV5Dark3(root);
        var pick = new List<Job> { jobs[2], jobs[3], jobs[6], jobs[7] };
        int[] n = { 8, 4, 4, 4 };
        for (int i = 0; i < pick.Count; i++) { pick[i].maxImages = n[i]; pick[i].expected = n[i]; }
        Begin(root + "/gen_state.json", root + "/gen_done.txt", root + "/gen_log.txt", pick, Application.isBatchMode);
    }

    /// <summary>R4 본 생성(run_datagen_v5dark2.bat)</summary>
    public static void RunAllV5Dark2() => Begin("outputs/gen_state_v5dark2.json", "outputs/gen_done_v5dark2.txt", "outputs/gen_log_v5dark2.txt", JobsV5Dark2("outputs"), Application.isBatchMode);

    /// <summary>R4 흐름 테스트: 작업마다 5장 = 20장 (outputs/gen_test_v5dark2)</summary>
    public static void RunTestV5Dark2()
    {
        string root = "outputs/gen_test_v5dark2"; var jobs = JobsV5Dark2(root);
        foreach (var j in jobs) { j.maxImages = 5; j.expected = 5; }
        Begin(root + "/gen_state.json", root + "/gen_done.txt", root + "/gen_log.txt", jobs, Application.isBatchMode);
    }

    /// <summary>v4 본 생성: eval_set_v4 → eval_set_v4_neg → train_set_v4 → train_meta_v4 (run_overnight_v4.bat)</summary>
    public static void RunAllV4() => Begin("outputs/gen_state_v4.json", "outputs/gen_done_v4.txt", "outputs/gen_log_v4.txt", JobsV4("outputs"), Application.isBatchMode);

    /// <summary>v4 테스트: 작업마다 5장, Metaball 은 5쌍 (outputs/gen_test_v4)</summary>
    public static void RunTestV4()
    {
        string root = "outputs/gen_test_v4"; var jobs = JobsV4(root);
        foreach (var j in jobs) { j.maxImages = j.metaball && !j.flat ? 10 : 5; j.expected = j.maxImages; if (j.negMode == "mix") j.negFraction = 1f; }
        Begin(root + "/gen_state.json", root + "/gen_done.txt", root + "/gen_log.txt", jobs, Application.isBatchMode);
    }

    // ── T5 미리보기 ──
    static Job HlJob(string root, int floor, int seed, int pose, bool cola, string ab) =>
        new Job { name = "hl_f" + floor + "_s" + seed + "_p" + pose, outRoot = root + "/f" + floor + "_s" + seed + "_p" + pose, variantMode = "train_mix", colaFraction = cola ? 1f : 0f,
                  seedStart = seed, seedCount = 1, onlyFloor = floor, onlyPose = pose, metaball = true, liquidDistMin = 0.15f, liquidVyMin = 0.20f, expected = 3, ablations = ab };

    /// <summary>웅덩이 하이라이트: 문제 장면을 항목별로 바꿔 다시 찍음. ab = "이름:속성=값;..."</summary>
    public static void RunPreviewHighlight(string root, string ab)
    {
        var jobs = new List<Job> { HlJob(root, 0, 9, 3, true, ab), HlJob(root, 3, 8, 4, false, ab), HlJob(root, 1, 2, 0, false, ab), HlJob(root, 1, 1, 0, false, ab), HlJob(root, 2, 3, 0, false, ab), HlJob(root, 0, 8, 0, false, ab) };
        Begin(root + "/gen_state.json", root + "/gen_done.txt", root + "/gen_log.txt", jobs, Application.isBatchMode);
    }

    /// <summary>하이라이트 전후: eval_set 과 같은 방식(물·콜라 둘 다, 앞 시드부터)으로 문제 장면이 든 시드만</summary>
    public static void RunPreviewHighlightEval(string root)
    {
        Job J(int floor, int s0, int n) => new Job { name = "ev_f" + floor, outRoot = root + "/f" + floor + "_s" + s0, variantMode = "eval_both", seedStart = s0, seedCount = n, onlyFloor = floor, metaball = true,
            liquidDistMin = 0.15f, liquidVyMin = 0.20f, expected = n * 25 };
        Begin(root + "/gen_state.json", root + "/gen_done.txt", root + "/gen_log.txt", new List<Job> { J(0, 8, 2), J(3, 7, 2), J(1, 0, 3) }, Application.isBatchMode);
    }

    /// <summary>물체 미리보기: 종류마다 시드 5 × 바닥 4 로(밝음·어두움 번갈아)</summary>
    public static void RunPreviewNeg(string root, string kinds, int seedStart)
    {
        var jobs = new List<Job>();
        foreach (var k in kinds.Split(','))
            jobs.Add(new Job { name = "neg" + k, outRoot = root + "/kind" + k, variantMode = "train_mix", seedStart = seedStart, seedCount = NegSeedsPerKind, metaball = false, negMode = "eval", negOnlyKind = int.Parse(k),
                               balance = true, onlyPose = 0, liquidDistMin = 0.15f, liquidVyMin = 0.20f, acesEv = 5.75f, meterTarget = 0.2074f, expected = NegSeedsPerKind * 4 * 4 });
        Begin(root + "/gen_state.json", root + "/gen_done.txt", root + "/gen_log.txt", jobs, Application.isBatchMode);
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
        r.includeMetaball = job.metaball; r.includeFlat = job.flat; r.flatWaterOnly = false;
        r.variantMode = job.variantMode; r.colaFraction = job.colaFraction;
        r.checkFrameLimit = 0; r.maxPoses = 0; r.maxImages = job.maxImages;
        r.balanceBrightDark = job.balance; r.forceKind = job.forceKind; r.runM1Checks = false; r.debugPreview = false;
        r.onlyFloorIdx = job.onlyFloor; r.onlyPoseIdx = job.onlyPose; r.ablations = job.ablations;
        r.negMode = job.negMode; r.negFraction = job.negFraction; r.negEvalVariant = job.negEval; r.negSeedsPerKind = NegSeedsPerKind; r.negOnlyKind = job.negOnlyKind;
        r.fixedAcesEv = job.acesEv; r.fixedMeterTarget = job.meterTarget;
        r.liquidDistMin = job.liquidDistMin; r.liquidVyMin = job.liquidVyMin;
        r.useLightingModel = true; r.useCameraModel = true; r.warmupRenders = 2; r.minPreviewVisibility = 0.25f;
        r.cameraModelV5 = job.cameraV5; r.darkOnly = job.darkOnly;
        r.trainClutter = job.trainClutter; if (!string.IsNullOrEmpty(job.clutterKinds)) r.clutterKinds = job.clutterKinds;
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
