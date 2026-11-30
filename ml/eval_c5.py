"""R3 평가: C5·C3·B 각 seed(42·7·123) best.onnx → ml/runs/seeds/summary_c5.md (+ 모델별 결과 json 캐시)

세트(ml/runs/splits_c5.json):
  real_val, real_dark(정답 초안), 밝은 합성 v4b_*(eval_set_v4 밝은 샘플), 어두운 합성 v5d_{dark,vdark}_*(eval_set_v5dark),
  오탐: neg_v4b·neg_v5d(헷갈리는 물체만), v4b_empty·v5d_*_empty(빈 장면), clutter_{seen,unseen}_object(잡동사니만),
  물체 옆 액체 IoU: clutter_{seen,unseen}_combined
지표: IoU = 이미지별 평균(미탐지 0, SegMetrics), 오탐률 = 예측 면적이 화면 0.25% 이상인 이미지 비율(evaluate.FP_AREA)
판정(R3, 미리 정한 기준 — 조정 금지, C3 3 seed 평균 대비):
  a real_val ≥ C3 − 0.006
  b 밝은 합성 IoU 평균(v4b 물·콜라·볼록 물·볼록 콜라) ≥ C3 − 0.01
  c 어두운 합성 IoU 상승폭(v5d 어두움+매우 어두움 8세트 평균) ≥ 2 × max(C5 표준편차, C3 표준편차)
  d 헷갈리는 물체(밝음·어두움)·잡동사니(seen·unseen) 오탐률 각각 ≤ C3 + 2%p
  e real_dark IoU ≥ C3 − 2 × max(C5 표준편차, C3 표준편차)
사용: python ml/eval_c5.py [--models C3,B] [--only-cache]
"""
import argparse
import json
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(__file__))
from common import SIZE, load_splits  # noqa: E402
from evaluate import FP_AREA, make_session, run_set  # noqa: E402

ROOT = "ml/runs/seeds"
TAG, NEW = "c5", "C5"
SEEDS = [42, 7, 123]
LIQ4 = ["flat_water", "flat_cola", "meta_water", "meta_cola"]


def sets_of(sp):
    ev = sp["eval_c5"]
    s = {"real_val": sp["real_val"], "real_dark": ev["real_dark"]}
    s.update({k: v for k, v in ev.items() if k != "real_dark"})
    for k in ("clutter_seen_object", "clutter_unseen_object", "clutter_seen_combined", "clutter_unseen_combined"):
        s[k] = sp["eval_clutter"][k]
    return s


def eval_model(path, sets):
    sess = make_session(path)
    out = {}
    for name, items in sets.items():
        if not items:
            continue
        m = run_set(sess, items, 0.5)
        sm = m.summary()
        fp = float(np.mean([r["pred_px"] / (SIZE * SIZE) >= FP_AREA for r in m.rows if not r["has_liquid"]])) if any(not r["has_liquid"] for r in m.rows) else float("nan")
        out[name] = {"mIoU": sm["mIoU"], "n_liquid": sm["n_liquid"], "detect": sm["detect_rate"], "fp": fp, "n_empty": sm["n_empty"]}
        print(f"  {name}: n={len(items)} mIoU={sm['mIoU']:.3f} fp={fp:.3f}", flush=True)
    return out


def metric(res, key):
    """res = 세트별 결과 → 요약 지표"""
    g = lambda s, f="mIoU": res[s][f]
    v5 = [f"v5d_{st}_{l}" for st in ("dark", "vdark") for l in LIQ4]
    table = {
        "real_val": g("real_val"),
        "real_dark": g("real_dark"),
        "bright_iou": float(np.mean([g("v4b_" + l) for l in LIQ4])),
        **{"v4b_" + l: g("v4b_" + l) for l in LIQ4},
        "dark_iou": float(np.mean([g(s) for s in v5])),
        "v5d_dark_iou": float(np.mean([g(f"v5d_dark_{l}") for l in LIQ4])),
        "v5d_vdark_iou": float(np.mean([g(f"v5d_vdark_{l}") for l in LIQ4])),
        **{f"v5d_{st}_{l}": g(f"v5d_{st}_{l}") for st in ("dark", "vdark") for l in LIQ4},
        "fp_neg_v4b": g("neg_v4b", "fp"), "fp_neg_v5d": g("neg_v5d", "fp"),
        "fp_empty_v4b": g("v4b_empty", "fp"),
        "fp_empty_v5d": float(np.nanmean([g("v5d_dark_empty", "fp"), g("v5d_vdark_empty", "fp")])),
        "fp_clutter_seen": g("clutter_seen_object", "fp"), "fp_clutter_unseen": g("clutter_unseen_object", "fp"),
        "iou_clutter_seen": g("clutter_seen_combined"), "iou_clutter_unseen": g("clutter_unseen_combined"),
    }
    return table[key] if key else table


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--models", default="C5,C3,B")
    ap.add_argument("--only-cache", action="store_true", help="평가 없이 캐시로 요약만")
    ap.add_argument("--splits", default="ml/runs/splits_c5.json")
    ap.add_argument("--tag", default="c5", help="캐시·요약 이름(c5 | c5b). 캐시 eval_<tag>.json, 요약 summary_<tag>.md")
    ap.add_argument("--new", default="C5", help="판정할 새 모델 이름(C5 | C5b)")
    a = ap.parse_args()
    global TAG, NEW
    TAG, NEW = a.tag, a.new
    sp = load_splits(a.splits)
    sets = sets_of(sp)
    if not a.only_cache:
        for m in a.models.split(","):
            for s in SEEDS:
                d = f"{ROOT}/{m}_s{s}"
                cache = f"{d}/eval_{TAG}.json"
                if os.path.exists(cache) or (TAG == "c5c" and os.path.exists(f"{d}/eval_c5b.json")):
                    continue
                if not os.path.exists(f"{d}/best.onnx"):
                    print(f"[skip] {d}/best.onnx 없음", flush=True)
                    continue
                print(f"[eval] {m} seed {s}", flush=True)
                json.dump(eval_model(f"{d}/best.onnx", sets), open(cache, "w", encoding="utf-8"), indent=1)
    write_summary(sets)


def write_summary(sets):
    R = {}
    def cache_of(m, s):
        # C5c 평가 세트(splits_c5c 의 eval_c5)는 splits_c5b 와 같다 → C5b·C3·B 는 eval_c5b.json 재사용
        c = f"{ROOT}/{m}_s{s}/eval_{TAG}.json"
        if not os.path.exists(c) and TAG == "c5c":
            c = f"{ROOT}/{m}_s{s}/eval_c5b.json"
        return c
    for m in dict.fromkeys((NEW, "C5b", "C3", "B") if TAG == "c5c" else (NEW, "C3", "B")):
        rs = [json.load(open(cache_of(m, s), encoding="utf-8")) for s in SEEDS if os.path.exists(cache_of(m, s))]
        if len(rs) == len(SEEDS):
            R[m] = [metric(r, None) for r in rs]
    ms = lambda m, k: (float(np.mean([t[k] for t in R[m]])), float(np.std([t[k] for t in R[m]])))
    rows = [("real_val mIoU", "real_val", "iou"), ("real_dark mIoU (정답 초안 기준)", "real_dark", "iou"),
            ("밝은 합성 IoU 평균(v4 밝음 4종)", "bright_iou", "iou"), ("  v4 밝음 평면 물", "v4b_flat_water", "iou"), ("  v4 밝음 평면 콜라", "v4b_flat_cola", "iou"),
            ("  v4 밝음 볼록 물", "v4b_meta_water", "iou"), ("  v4 밝음 볼록 콜라", "v4b_meta_cola", "iou"),
            ("어두운 합성 IoU 평균(v5dark 8세트)", "dark_iou", "iou"), ("  v5dark 어두움(1/4·1/16) 4종 평균", "v5d_dark_iou", "iou"), ("  v5dark 매우 어두움(1/64·1/256·0) 4종 평균", "v5d_vdark_iou", "iou")]
    rows += [(f"  v5dark {st} {l}", f"v5d_{st}_{l}", "iou") for st in ("dark", "vdark") for l in LIQ4]
    rows += [("헷갈리는 물체 오탐(밝음 v4)", "fp_neg_v4b", "pct"), ("헷갈리는 물체 오탐(어두움 v5dark)", "fp_neg_v5d", "pct"),
             ("빈 장면 오탐(밝음 v4)", "fp_empty_v4b", "pct"), ("빈 장면 오탐(어두움 v5dark)", "fp_empty_v5d", "pct"),
             ("잡동사니 seen 오탐", "fp_clutter_seen", "pct"), ("잡동사니 unseen 오탐", "fp_clutter_unseen", "pct"),
             ("물체 옆 액체 IoU seen", "iou_clutter_seen", "iou"), ("물체 옆 액체 IoU unseen", "iou_clutter_unseen", "iou")]
    n = {k: len(v) for k, v in sets.items()}
    desc = {"c5": "어두운 합성 = v5dark", "c5b": "어두운 합성 = v5dark2, 로봇 라이트 R4 B", "c5c": "C5b 데이터 + train_neg_v5dark3(어두운 헷갈리는 물체·wooden_bowl·빈 바닥 음성)"}.get(TAG, "")
    L = [f"# {NEW} 평가 요약 ({ {'c5': 'R3', 'c5b': 'R4', 'c5c': 'R5'}.get(TAG, TAG)})", "",
         f"- 모델: {NEW}({desc}), " + ", ".join(m for m in R if m != NEW) + " — 각 seed 42·7·123, best.onnx(real_val 로 고른 체크포인트). 임계값 0.5, 후처리 없음, CPU onnxruntime.",
         "- IoU = 이미지별 평균(미탐지 0). 오탐률 = 예측 면적이 화면 0.25% 이상인 이미지 비율. 평균 ± 표준편차(seed 3개, 모집단 표준편차).",
         "- **real_dark 는 정답 초안 기준**(6장 원본 GT + 26장 수동 다각형 초안, 사용자 확인 전). 평가 전용 — 학습·모델 선택에 안 씀.",
         f"- 장수: real_val {n['real_val']}, real_dark {n['real_dark']}, v4 밝음 스타일별 {n['v4b_flat_water']}, v5dark 어두움 스타일별 {n['v5d_dark_flat_water']}, 매우 어두움 {n['v5d_vdark_flat_water']}, "
         f"헷갈리는 물체 밝음 {n['neg_v4b']}·어두움 {n['neg_v5d']}, 잡동사니 seen {n['clutter_seen_object']}·unseen {n['clutter_unseen_object']}.", "",
         "| 지표 | " + " | ".join(R) + " |", "|---|" + "---:|" * len(R)]
    fmt = lambda v, s, t: (f"{v:.3f} ± {s:.3f}" if t == "iou" else f"{v:.1%} ± {s:.1%}")
    for lab, k, t in rows:
        L.append(f"| {lab} | " + " | ".join(fmt(*ms(m, k), t) for m in R) + " |")
    if NEW in R and "C3" in R:
        c5 = lambda k: ms(NEW, k); c3 = lambda k: ms("C3", k)
        res = []
        a = c5("real_val")[0] >= c3("real_val")[0] - 0.006
        res.append(("a real_val ≥ C3 − 0.006", f"{NEW} {c5('real_val')[0]:.4f} / 기준 {c3('real_val')[0] - 0.006:.4f}", a))
        b = c5("bright_iou")[0] >= c3("bright_iou")[0] - 0.01
        res.append(("b 밝은 합성 IoU ≥ C3 − 0.01", f"{NEW} {c5('bright_iou')[0]:.4f} / 기준 {c3('bright_iou')[0] - 0.01:.4f}", b))
        gain = c5("dark_iou")[0] - c3("dark_iou")[0]; thr = 2 * max(c5("dark_iou")[1], c3("dark_iou")[1])
        res.append(("c 어두운 합성 IoU 상승 ≥ 2 × max(표준편차)", f"상승 {gain:+.4f} / 기준 {thr:.4f}", gain >= thr))
        dd = []
        for k in ("fp_neg_v4b", "fp_neg_v5d", "fp_clutter_seen", "fp_clutter_unseen"):
            ok = c5(k)[0] <= c3(k)[0] + 0.02
            dd.append(f"{k} {c5(k)[0]:.1%}≤{c3(k)[0] + 0.02:.1%}{'' if ok else '(실패)'}")
        d_ok = all(c5(k)[0] <= c3(k)[0] + 0.02 for k in ("fp_neg_v4b", "fp_neg_v5d", "fp_clutter_seen", "fp_clutter_unseen"))
        res.append(("d 물체·잡동사니 오탐 ≤ C3 + 2%p", ", ".join(dd), d_ok))
        thr_e = c3("real_dark")[0] - 2 * max(c5("real_dark")[1], c3("real_dark")[1])
        res.append(("e real_dark IoU ≥ C3 − 2 × max(표준편차)", f"{NEW} {c5('real_dark')[0]:.4f} / 기준 {thr_e:.4f}", c5("real_dark")[0] >= thr_e))
        adopt = all(r[2] for r in res)
        L += ["", "## 채택 판정 (C3 3 seed 평균 대비, 미리 정한 기준)", "", "| 항목 | 값 | 결과 |", "|---|---|---|"]
        L += [f"| {r[0]} | {r[1]} | {'통과' if r[2] else '실패'} |" for r in res]
        L += ["", f"**판정: {NEW + ' 채택' if adopt else 'C3 유지'}**", ""]
        json.dump({"adopt": adopt, "items": [(r[0], r[1], r[2]) for r in res]}, open(f"{ROOT}/{TAG}_decision.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    open(f"{ROOT}/summary_{TAG}.md", "w", encoding="utf-8").write("\n".join(L) + "\n")
    print("\n".join(L))


if __name__ == "__main__":
    main()
