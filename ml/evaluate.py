"""ONNX 모델들을 같은 기준으로 평가한다(후처리 없는 원본 출력, 임계값 0.5).

python ml/evaluate.py --splits ml/splits.json --out ml/eval_results \
    --model old=Assets/MLModels/ONNX/segformer_b0_liquid_unity_half_pixel.onnx \
    --model A=Assets/MLModels/ONNX/segformer_b0_liquid_A.onnx \
    --model B=Assets/MLModels/ONNX/segformer_b0_liquid_B.onnx

평가 대상:
- real_val           : 실사 검증(학습에 안 쓴 20%)
- unity_flat_water / unity_flat_cola / unity_meta_water / unity_meta_cola : Unity 평가 세트(제외 묶음 빼고)
- unity_empty        : 빈 장면(오탐률 = 액체 픽셀이 하나라도 나온 이미지 비율)
- v3_* / v4_*        : eval_set_v3 / eval_set_v4 (교체된 바닥·가까운 거리 포함, v4 = 하이라이트 수정 후)
- neg_<물체>         : 헷갈리는 물체만. 오탐 = 예측 면적이 화면의 0.25% 이상, 물체 영역 안 예측 면적도 잰다
- negempty_<물체>    : 같은 자세의 빈 장면(오탐 비교 기준)
- negflat_<물체>     : 액체 + 물체의 액체 IoU / negbase_<물체> : 같은 자세의 액체만(비교 기준)
결과: {out}/{모델}_{세트}.csv, 요약은 --summary(기본 {out}/summary.md)
추론은 기본 CPU. 설치된 onnxruntime-gpu 1.32 는 CUDA 13 이 필요해 cu124 환경에서 GPU 로 안 열린다(--gpu 로 시도 가능).
모델 하나가 없거나 실패해도 나머지는 계속하고, 실패가 있으면 종료 코드 1.
※ Unity 안에서의 최종 수치(후처리 포함)는 EvalReplayRunner 로 따로 측정한다.
"""
import argparse
import os

import numpy as np
from PIL import Image

from common import SIZE, SampleList, SegMetrics, ensure_dir, load_splits

FP_AREA = 0.0025   # 오탐으로 세는 최소 예측 면적(화면 비율). 실시간 설정의 최소 면적과 같음


def make_session(path, gpu=False):
    import onnxruntime as ort
    prov = (["CUDAExecutionProvider"] if gpu else []) + ["CPUExecutionProvider"]
    try:
        return ort.InferenceSession(path, providers=prov)
    except Exception:
        # 외부 데이터(.onnx.data)를 쓰는 모델은 메모리에 합쳐서 연다(1학기 모델 등)
        import onnx
        m = onnx.load(path, load_external_data=True)
        return ort.InferenceSession(m.SerializeToString(), providers=prov)


def run_set(sess, items, threshold):
    ds = SampleList(items, train=False)
    m = SegMetrics()
    for i in range(len(ds)):
        x, y = ds[i]
        pred = sess.run(["liquid_prob"], {"pixel_values": x[None]})[0][0, 0] >= threshold
        m.add(pred, y, os.path.basename(items[i]["img"]), items[i]["group"])
        if "neg_mask" in items[i]:
            obj = load_obj_mask(items[i].get("neg_mask"))
            m.rows[-1].update(obj_px=int(obj.sum()), pred_in_obj_px=int((pred & obj).sum()))
    return m


def load_obj_mask(path):
    """물체 화면 영역(*_neg.png). 조명 얼룩처럼 형상이 없으면 모두 False."""
    if path is None:
        return np.zeros((SIZE, SIZE), bool)
    im = Image.open(path).convert("RGBA").resize((SIZE, SIZE), Image.NEAREST)
    return np.asarray(im)[..., 0] > 127


def neg_stats(rows):
    """물체만 있는 장면: 오탐 비율(화면 전체 / 물체 영역 안, 0.25% 이상), 물체 영역 안 예측 면적(화면 비율, 물체 면적 비율)."""
    px = SIZE * SIZE
    s = {"n": len(rows), "fp": sum(r["pred_px"] / px >= FP_AREA for r in rows),
         "pred_area": float(np.mean([r["pred_px"] / px for r in rows])) if rows else 0.0}
    o = [r for r in rows if r.get("obj_px", 0) > 0]
    s.update(n_obj=len(o), fp_in=sum(r["pred_in_obj_px"] / px >= FP_AREA for r in o),
             in_area=float(np.mean([r["pred_in_obj_px"] / px for r in o])) if o else 0.0,
             in_ratio=float(np.mean([r["pred_in_obj_px"] / r["obj_px"] for r in o])) if o else 0.0)
    return s


def neg_lines(rows):
    """rows[(모델, 세트)] = 이미지별 행 → 헷갈리는 물체 표 두 개."""
    models = list(dict.fromkeys(m for m, _ in rows))
    kinds = list(dict.fromkeys(s[4:] for _, s in rows if s.startswith("neg_")))
    if not kinds:
        return []
    get = lambda m, p, k: [r for kk in (kinds if k == "합계" else [k]) for r in rows.get((m, f"{p}_{kk}"), [])]
    iou = lambda rs: float(np.mean([r["iou"] for r in rs])) if rs else float("nan")
    L = ["", "## 헷갈리는 물체만 있는 장면 (neg_*)", "",
         "오탐 = 예측 면적이 화면의 0.25% 이상. 물체 영역 = 물체가 화면에서 차지하는 부분(조명 얼룩은 형상이 없어 '-').", "",
         "| 모델 | 물체 | n | 오탐 비율 | 물체 없는 같은 장면 | 물체 영역 안 0.25% 이상 | 물체 영역 안 예측 면적(화면 %) | 물체 면적 중 예측 |", "|---|---|---|---|---|---|---|---|"]
    for m in models:
        for k in kinds + ["합계"]:
            s, e = neg_stats(get(m, "neg", k)), neg_stats(get(m, "negempty", k))
            if not s["n"]:
                continue
            ins = (f"{s['fp_in']}/{s['n_obj']} | {s['in_area']:.2%} | {s['in_ratio']:.1%}" if s["n_obj"] else "- | - | -")
            L.append(f"| {m} | {k} | {s['n']} | {s['fp'] / s['n']:.1%} | {e['fp']}/{e['n']} | {ins} |")
    L += ["", "## 액체 + 헷갈리는 물체 (negflat_*)", "",
          "액체만 = 같은 자세의 물체 없는 장면(negbase_*). 두 세트는 짝이 같다.", "",
          "| 모델 | 물체 | 짝 | 액체만 IoU | 액체+물체 IoU | 차이 | 0.05 넘게 하락 | 물체 영역 안 0.25% 이상 |", "|---|---|---|---|---|---|---|---|"]
    for m in models:
        for k in kinds + ["합계"]:
            f, b = get(m, "negflat", k), get(m, "negbase", k)
            if not f or len(f) != len(b):
                continue
            s = neg_stats(f)
            drop = sum(x["iou"] < y["iou"] - 0.05 for x, y in zip(f, b))
            L.append(f"| {m} | {k} | {len(f)} | {iou(b):.3f} | {iou(f):.3f} | {iou(f) - iou(b):+.3f} | {drop}/{len(f)} | "
                     + (f"{s['fp_in']}/{s['n_obj']} |" if s["n_obj"] else "- |"))
    return L


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--splits", required=True)
    ap.add_argument("--model", action="append", required=True, help="이름=경로.onnx")
    ap.add_argument("--out", default="ml/eval_results")
    ap.add_argument("--summary", default=None, help="요약 md 경로")
    ap.add_argument("--gpu", action="store_true")
    ap.add_argument("--limit", type=int, default=0, help="세트당 최대 장수(0=전부, 동작 확인용)")
    ap.add_argument("--sets", default="", help="쉼표로 고른 세트만(동작 확인용, 빈 값 = 전부)")
    ap.add_argument("--threshold", type=float, default=0.5)
    a = ap.parse_args()

    sp = load_splits(a.splits)
    sets = {"real_val": sp["real_val"]}
    for key, prefix in (("eval_unity", "unity_"), ("eval_v3", "v3_"), ("eval_v4", "v4_"), ("eval_neg", ""), ("eval_clutter", "")):
        for style, items in sp.get(key, {}).items():
            sets[prefix + style] = items
    if a.sets:
        sets = {k: sets[k] for k in a.sets.split(",")}
    out = ensure_dir(a.out)

    table, failed, neg_rows = [], [], {}
    for spec in a.model:
        name, path = spec.split("=", 1)
        try:
            sess = make_session(path, a.gpu)
        except Exception as e:
            print(f"[실패] {name} 모델을 열 수 없음: {path}: {e}", flush=True)
            failed.append((name, path))
            continue
        for set_name, items in sets.items():
            if a.limit:
                items = items[:a.limit]
            if not items:
                continue
            m = run_set(sess, items, a.threshold)
            m.write_rows(os.path.join(out, f"{name}_{set_name}.csv"))
            s = m.summary()
            if set_name in sp.get("eval_neg", {}):
                neg_rows[(name, set_name)] = m.rows
                if set_name.startswith("neg_"):
                    s.update(neg_stats(m.rows))
            else:
                table.append((name, set_name, s))
            print(name, set_name, {k: round(v, 3) if isinstance(v, float) else v for k, v in s.items()})

    lines = ["# 모델 비교 (원본 출력, 임계값 %.2f, 후처리 없음)" % a.threshold, "",
             "| 모델 | 세트 | n | mIoU | Precision | Recall | F1 | 탐지율 | IoU≥0.5 | 빈 장면 오탐 |",
             "|---|---|---|---|---|---|---|---|---|---|"]
    for name, set_name, s in table:
        if s["n_liquid"] == 0:
            lines.append(f"| {name} | {set_name} | {s['n_empty']} | - | - | - | - | - | - | {s['empty_fp_rate']:.1%} |")
        else:
            lines.append(f"| {name} | {set_name} | {s['n_liquid']} | {s['mIoU']:.3f} | {s['precision']:.3f} | "
                         f"{s['recall']:.3f} | {s['F1']:.3f} | {s['detect_rate']:.1%} | {s['iou_ge_0.5']:.1%} | - |")
    lines += neg_lines(neg_rows)
    lines += ["", "- 팀 모델(team)은 real_val 사진으로도 학습됐을 수 있어 real_val 수치가 부풀려질 수 있다.",
              "- A·B·C 의 best.pt 는 real_val mIoU 로 골랐다(real_val 수치는 모두 낙관적)."]
    lines += [f"- 평가 실패: {n} ({p})" for n, p in failed]
    summary = a.summary or os.path.join(out, "summary.md")
    ensure_dir(os.path.dirname(summary) or ".")
    with open(summary, "w", encoding="utf-8") as f:
        f.write("\n".join(lines) + "\n")
    print("\n".join(lines))
    if failed:
        raise SystemExit(1)


if __name__ == "__main__":
    main()
