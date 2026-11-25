using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// 평가 세트 리플레이 평가: outputs/eval_set 의 RGB 를 모델 슬롯(SegFormer, DeepLabV3+)별로 추론해
/// GT 와 픽셀 비교 → outputs/eval/results.csv, 예측 마스크 PNG 저장.
/// excluded.csv 에 있는 (floor_key, seed, pose) 묶음은 제외.
/// </summary>
[DisallowMultipleComponent]
public sealed class EvalReplayRunner : MonoBehaviour
{
    public RobotViewSegmentationSentisDetector detector;
    public RobotDownCameraController robotCamera;
    public string evalSetRoot = "outputs/eval_set";
    public string outRoot     = "outputs/eval";
    public float inferenceTimeoutSeconds = 15f;
    public bool savePredPng = true;
    [Tooltip("평가 세트 PNG 가 sRGB 저장(11/24 이후, true) 인지 선형 저장(eval_set_run3 등, false) 인지")]
    public bool pngIsSrgb = true;
    [Tooltip("비우면 SegFormer·DeepLabV3+ 모두. 'SegFormer'·'DeepLabV3Plus'(종류) 또는 슬롯 이름 하나만")]
    public string modelFilter = "";

    [Header("State (read-only)")]
    public bool   isRunning;
    public int    processedCount;
    public int    totalCount;
    public string status = "idle";

    const string ResultsHeader =
        "model,style,floor_key,seed,pose,has_liquid,gt_px,pred_px,tp,fp,fn,iou,precision,recall,f1,detected,iou_flipy,infer_ms,rgb_path";

    struct Sample { public string style, floorKey, rgbPath, gtPath; public int seed, pose; public bool hasLiquid; }

    [ContextMenu("Run Eval Replay")]
    public void Run()
    {
        if (isRunning) return;
        StartCoroutine(RunCoroutine());
    }

    IEnumerator RunCoroutine()
    {
        isRunning = true; processedCount = 0;
        string projRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string setRoot  = Path.Combine(projRoot, evalSetRoot);
        string outDir   = Path.Combine(projRoot, outRoot);
        Directory.CreateDirectory(outDir);

        if (detector == null || robotCamera == null || robotCamera.targetTexture == null)
        {
            status = "error: detector/camera RT 없음"; Debug.LogError("[EvalReplay] " + status);
            isRunning = false; yield break;
        }

        var samples = LoadSamples(projRoot, setRoot, out int excludedRows);
        Debug.Log("[EvalReplay] 샘플 " + samples.Count + "개 (제외 행 " + excludedRows + ")");

        // 모델 슬롯: SegFormer, DeepLabV3Plus
        var slots = new List<int>();
        for (int i = 0; i < detector.modelSlots.Length; i++)
        {
            var c = detector.modelSlots[i].config;
            if (c != null && (c.modelType == RobotViewSegmentationModelType.SegFormer ||
                              c.modelType == RobotViewSegmentationModelType.DeepLabV3Plus) &&
                (string.IsNullOrEmpty(modelFilter) || c.modelType.ToString() == modelFilter ||
                 detector.modelSlots[i].label == modelFilter))
                slots.Add(i);
        }
        // 같은 종류의 슬롯이 여럿이면(예: 팀 SegFormer 와 재학습 B) 슬롯 이름으로 구분해 결과가 섞이지 않게 한다
        var typeCount = new Dictionary<RobotViewSegmentationModelType, int>();
        foreach (int i in slots)
        {
            var t = detector.modelSlots[i].config.modelType;
            typeCount[t] = typeCount.TryGetValue(t, out int n) ? n + 1 : 1;
        }
        totalCount = samples.Count * slots.Count;

        string resultsPath = Path.Combine(outDir, "results.csv");
        File.WriteAllText(resultsPath, ResultsHeader + Environment.NewLine);

        RenderTextureDescriptor desc = robotCamera.targetTexture.descriptor;
        desc.depthBufferBits = 0; desc.mipCount = 1; desc.useMipMap = false; desc.msaaSamples = 1;
        var replayRT = new RenderTexture(desc) { name = "EvalReplayRT" };
        replayRT.Create();

        bool prevCont = detector.runContinuously;
        bool prevEnabled = detector.inferenceEnabled;
        int prevSlot = detector.activeSlotIndex;
        detector.runContinuously = false;

        foreach (int slot in slots)
        {
            if (!detector.SwitchModelSlot(slot)) { Debug.LogError("[EvalReplay] 슬롯 전환 실패 " + slot); continue; }
            var slotType = detector.modelSlots[slot].config.modelType;
            string modelKey = typeCount[slotType] > 1 && !string.IsNullOrEmpty(detector.modelSlots[slot].label)
                ? detector.modelSlots[slot].label
                : slotType == RobotViewSegmentationModelType.SegFormer ? "SegFormer" : "DeepLabV3Plus";
            detector.runContinuously = false;
            detector.SetInferenceEnabled(true);
            yield return null;

            var sb = new StringBuilder();
            for (int si = 0; si < samples.Count; si++)
            {
                var s = samples[si];
                status = modelKey + " " + (si + 1) + "/" + samples.Count;

                // sRGB PNG: sRGB 텍스처로 읽어 선형 RT 로 Blit → 실행 중 로봇 카메라 RT(선형 값)와 같은 입력
                var tex = new Texture2D(2, 2, TextureFormat.ARGB32, false, pngIsSrgb ? false : !replayRT.sRGB);
                tex.LoadImage(File.ReadAllBytes(s.rgbPath));
                Graphics.Blit(tex, replayRT);
                Destroy(tex);

                int beforeSucc = detector.SuccessfulInferenceCount;
                int beforeFail = detector.FailedInferenceCount;
                float t0 = Time.realtimeSinceStartup;
                detector.SetExternalSourceTexture(replayRT);
                detector.RunInference(null);
                float deadline = t0 + inferenceTimeoutSeconds;
                yield return null;
                while (detector.SuccessfulInferenceCount <= beforeSucc &&
                       detector.FailedInferenceCount <= beforeFail &&
                       Time.realtimeSinceStartup < deadline)
                    yield return null;
                float inferMs = (Time.realtimeSinceStartup - t0) * 1000f;

                bool ok = detector.SuccessfulInferenceCount > beforeSucc;
                Texture2D pred = ok ? detector.LatestResultMaskSnapshot : null;
                if (!ok) Debug.LogWarning("[EvalReplay] 추론 실패/타임아웃: " + modelKey + " " + s.rgbPath);

                // GT (LoadImage → row 0 = 이미지 아래, pred snapshot 과 같은 Unity 텍스처 방향)
                var gtTex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                gtTex.LoadImage(File.ReadAllBytes(s.gtPath));
                int W = gtTex.width, H = gtTex.height;
                Color32[] gtPix = gtTex.GetPixels32();
                Destroy(gtTex);

                bool[] predMask = new bool[W * H];
                if (pred != null)
                {
                    int PW = pred.width, PH = pred.height;
                    Color32[] pp = pred.GetPixels32();
                    for (int y = 0; y < H; y++)
                    {
                        int py = Mathf.Min(PH - 1, y * PH / H);
                        for (int x = 0; x < W; x++)
                        {
                            int px = Mathf.Min(PW - 1, x * PW / W);
                            predMask[y * W + x] = pp[py * PW + px].a > 0;
                        }
                    }
                }

                long tp = 0, fp = 0, fn = 0, gtPx = 0, predPx = 0, tpFlip = 0;
                for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    bool g = gtPix[i].r > 127;
                    bool p = predMask[i];
                    if (g) gtPx++;
                    if (p) predPx++;
                    if (g && p) tp++; else if (p) fp++; else if (g) fn++;
                    if (g && predMask[(H - 1 - y) * W + x]) tpFlip++;
                }
                float iou  = (tp + fp + fn) > 0 ? tp / (float)(tp + fp + fn) : float.NaN;
                float prec = (tp + fp) > 0 ? tp / (float)(tp + fp) : float.NaN;
                float rec  = (tp + fn) > 0 ? tp / (float)(tp + fn) : float.NaN;
                float f1   = (!float.IsNaN(prec) && !float.IsNaN(rec) && prec + rec > 0f) ? 2f * prec * rec / (prec + rec) : (gtPx > 0 ? 0f : float.NaN);
                long unionFlip = gtPx + predPx - tpFlip;
                float iouFlip = unionFlip > 0 ? tpFlip / (float)unionFlip : float.NaN;

                if (savePredPng && ok)
                {
                    string pdir = Path.Combine(outDir, modelKey, s.style);
                    Directory.CreateDirectory(pdir);
                    var outTex = new Texture2D(W, H, TextureFormat.R8, false, true);
                    var bytes = new byte[W * H];
                    for (int i = 0; i < bytes.Length; i++) bytes[i] = predMask[i] ? (byte)255 : (byte)0;
                    outTex.LoadRawTextureData(bytes); outTex.Apply(false, false);
                    string name = Path.GetFileNameWithoutExtension(s.rgbPath).Replace("_rgb", "") + "_pred.png";
                    File.WriteAllBytes(Path.Combine(pdir, name), outTex.EncodeToPNG());
                    Destroy(outTex);
                }

                sb.Append(string.Join(",",
                    modelKey, s.style, s.floorKey,
                    s.seed.ToString(CultureInfo.InvariantCulture), s.pose.ToString(CultureInfo.InvariantCulture),
                    s.hasLiquid.ToString(), gtPx.ToString(CultureInfo.InvariantCulture), predPx.ToString(CultureInfo.InvariantCulture),
                    tp.ToString(CultureInfo.InvariantCulture), fp.ToString(CultureInfo.InvariantCulture), fn.ToString(CultureInfo.InvariantCulture),
                    F(iou), F(prec), F(rec), F(f1),
                    ok ? (predPx > 0).ToString() : "",
                    F(iouFlip), inferMs.ToString("0.#", CultureInfo.InvariantCulture),
                    s.rgbPath.Replace(projRoot + Path.DirectorySeparatorChar, "")));
                sb.Append(Environment.NewLine);
                processedCount++;
                if (sb.Length > 16000) { File.AppendAllText(resultsPath, sb.ToString()); sb.Clear(); }
            }
            File.AppendAllText(resultsPath, sb.ToString());
            Debug.Log("[EvalReplay] " + modelKey + " 완료");
        }

        detector.ClearExternalSourceTexture();
        if (prevSlot >= 0 && prevSlot != detector.activeSlotIndex) detector.SwitchModelSlot(prevSlot);
        detector.runContinuously = prevCont;
        detector.SetInferenceEnabled(prevEnabled);
        replayRT.Release(); Destroy(replayRT);
        status = "done " + processedCount + "/" + totalCount;
        Debug.Log("[EvalReplay] " + status + " → " + resultsPath);
        isRunning = false;
    }

    static string F(float v) => float.IsNaN(v) ? "" : v.ToString("0.#####", CultureInfo.InvariantCulture);

    List<Sample> LoadSamples(string projRoot, string setRoot, out int excludedRows)
    {
        excludedRows = 0;
        var excluded = new HashSet<string>();
        string exPath = Path.Combine(setRoot, "excluded.csv");
        if (File.Exists(exPath))
        {
            var lines = File.ReadAllLines(exPath);
            if (lines.Length > 0)
            {
                var h = Split(lines[0]);
                int iF = h.IndexOf("floor_key"), iS = h.IndexOf("seed"), iP = h.IndexOf("pose");
                int iRgb = h.IndexOf("rgb_path");   // 11/25 형식: 이미지 경로 → 같은 (바닥, seed, 자세) 묶음을 전 스타일에서 제외
                for (int i = 1; i < lines.Length; i++)
                {
                    if (string.IsNullOrWhiteSpace(lines[i])) continue;
                    var c = Split(lines[i]);
                    if (iF >= 0) { excluded.Add(c[iF] + "|" + c[iS] + "|" + c[iP]); continue; }
                    var m = System.Text.RegularExpressions.Regex.Match(c[iRgb], @"([a-z]+)_s(\d+)_p(\d+)(_empty)?_rgb\.png$");
                    if (!m.Success) { Debug.LogError("[EvalReplay] excluded.csv 파일명 형식 오류: " + c[iRgb]); continue; }
                    excluded.Add(m.Groups[1].Value + "|" + int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)
                                 + "|" + int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture));
                }
            }
        }

        var list = new List<Sample>();
        var md = File.ReadAllLines(Path.Combine(setRoot, "metadata.csv"));
        var hdr = Split(md[0]);
        int cStyle = hdr.IndexOf("style"), cKey = hdr.IndexOf("floor_key"), cSeed = hdr.IndexOf("seed"),
            cPose = hdr.IndexOf("pose"), cLiq = hdr.IndexOf("has_liquid"),
            cRgb = hdr.IndexOf("rgb_path"), cGt = hdr.IndexOf("gt_path");
        for (int i = 1; i < md.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(md[i])) continue;
            var c = Split(md[i]);
            string key = c[cKey] + "|" + c[cSeed] + "|" + c[cPose];
            if (excluded.Contains(key)) { excludedRows++; continue; }
            list.Add(new Sample
            {
                style = c[cStyle], floorKey = c[cKey],
                seed = int.Parse(c[cSeed], CultureInfo.InvariantCulture),
                pose = int.Parse(c[cPose], CultureInfo.InvariantCulture),
                hasLiquid = c[cLiq] == "True",
                rgbPath = Path.GetFullPath(Path.Combine(projRoot, c[cRgb])),
                gtPath  = Path.GetFullPath(Path.Combine(projRoot, c[cGt]))
            });
        }
        return list;
    }

    static List<string> Split(string line)
    {
        var res = new List<string>(); var cur = new StringBuilder(); bool q = false;
        for (int i = 0; i < line.Length; i++)
        {
            char ch = line[i];
            if (q)
            {
                if (ch == '"') { if (i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; } else q = false; }
                else cur.Append(ch);
            }
            else if (ch == '"') q = true;
            else if (ch == ',') { res.Add(cur.ToString()); cur.Clear(); }
            else cur.Append(ch);
        }
        res.Add(cur.ToString());
        return res;
    }
}
