"""ONNX 모델들을 같은 기준으로 평가한다(후처리 없는 원본 출력, 임계값 0.5).

python ml/evaluate.py --splits ml/splits.json --out ml/eval_results \
    --model old=Assets/MLModels/ONNX/segformer_b0_liquid_unity_half_pixel.onnx \
    --model A=Assets/MLModels/ONNX/segformer_b0_liquid_A.onnx \
    --model B=Assets/MLModels/ONNX/segformer_b0_liquid_B.onnx

평가 대상:
- real_val           : 실사 검증(학습에 안 쓴 20%)
- unity_flat_water / unity_flat_cola / unity_meta_water / unity_meta_cola : Unity 평가 세트(제외 묶음 빼고)
- unity_empty        : 빈 장면(오탐률 = 액체 픽셀이 하나라도 나온 이미지 비율)
결과: {out}/{모델}_{세트}.csv, 요약은 --summary(기본 {out}/summary.md)
추론은 기본 CPU. 설치된 onnxruntime-gpu 1.32 는 CUDA 13 이 필요해 cu124 환경에서 GPU 로 안 열린다(--gpu 로 시도 가능).
모델 하나가 없거나 실패해도 나머지는 계속하고, 실패가 있으면 종료 코드 1.
※ Unity 안에서의 최종 수치(후처리 포함)는 EvalReplayRunner 로 따로 측정한다.
"""
import argparse
import os

import numpy as np

from common import SampleList, SegMetrics, ensure_dir, load_splits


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
        prob = sess.run(["liquid_prob"], {"pixel_values": x[None]})[0][0, 0]
        m.add(prob >= threshold, y, os.path.basename(items[i]["img"]), items[i]["group"])
    return m


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--splits", required=True)
    ap.add_argument("--model", action="append", required=True, help="이름=경로.onnx")
    ap.add_argument("--out", default="ml/eval_results")
    ap.add_argument("--summary", default=None, help="요약 md 경로")
    ap.add_argument("--gpu", action="store_true")
    ap.add_argument("--limit", type=int, default=0, help="세트당 최대 장수(0=전부, 동작 확인용)")
    ap.add_argument("--threshold", type=float, default=0.5)
    a = ap.parse_args()

    sp = load_splits(a.splits)
    sets = {"real_val": sp["real_val"]}
    for style, items in sp.get("eval_unity", {}).items():
        sets[f"unity_{style}"] = items
    out = ensure_dir(a.out)

    table, failed = [], []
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
    lines += ["", "- 팀 모델(team)은 real_val 사진으로도 학습됐을 수 있어 real_val 수치가 부풀려질 수 있다.",
              "- A·B 의 best.pt 는 real_val mIoU 로 골랐다(real_val 수치는 둘 다 낙관적)."]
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
