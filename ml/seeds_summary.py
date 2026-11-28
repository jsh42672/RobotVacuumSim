"""S1 seed 반복 요약: ml/runs/seeds/<모델>_s<seed>/eval/{best,last}_<세트>.csv → summary_seeds.md

지표(원본 출력, 임계값 0.5, 후처리 없음)
- mIoU: 액체가 있는 이미지의 IoU 평균(미탐지 = 0)
- 오탐률: 예측 면적이 화면의 0.25% 이상인 이미지 비율(evaluate.FP_AREA, C3 채택 판정과 같은 기준)
- 평균 ± 표준편차는 seed 3개(42, 7, 123)의 표본 표준편차(ddof=1)
"""
import argparse
import csv
import math
from pathlib import Path
from statistics import mean, stdev

FP_AREA = 0.0025
PX = 512 * 512
MODELS = ["A", "B", "C3"]
SEEDS = [42, 7, 123]
NEG = ["neg_mirror", "neg_plastic_bag", "neg_clear_sheet", "neg_glass_plate",
       "neg_steel_tray", "neg_sticker", "neg_light_patch", "neg_dry_stain"]
# (열 이름, 세트 목록, 지표, 높을수록 좋은가)
METRICS = [
    ("real_val mIoU", ["real_val"], "iou", True),
    ("v4 물", ["v4_flat_water"], "iou", True),
    ("v4 콜라", ["v4_flat_cola"], "iou", True),
    ("v4 볼록 물", ["v4_meta_water"], "iou", True),
    ("v4 볼록 콜라", ["v4_meta_cola"], "iou", True),
    ("v4 빈 장면 오탐", ["v4_empty"], "fp", False),
    ("v4_neg 합계 오탐", NEG, "fp", False),
    ("잡동사니 seen 물체 오탐", ["clutter_seen_object"], "fp", False),
    ("잡동사니 unseen 물체 오탐", ["clutter_unseen_object"], "fp", False),
    ("seen 물체 옆 액체 IoU", ["clutter_seen_combined"], "iou", True),
    ("unseen 물체 옆 액체 IoU", ["clutter_unseen_combined"], "iou", True),
    ("v2 물", ["unity_flat_water"], "iou", True),
    ("v2 콜라", ["unity_flat_cola"], "iou", True),
    ("v2 볼록 물", ["unity_meta_water"], "iou", True),
    ("v2 볼록 콜라", ["unity_meta_cola"], "iou", True),
    ("v2 빈 장면 오탐", ["unity_empty"], "fp", False),
]
# 판정할 주요 차이: (비교, 지표 이름들)
JUDGE = [
    (("A", "B"), ["real_val mIoU", "v4 물", "v4 콜라", "v4 볼록 물", "v4 볼록 콜라", "v4_neg 합계 오탐", "v2 물", "v2 콜라"]),
    (("B", "C3"), ["real_val mIoU", "v4 물", "v4 볼록 물", "v4_neg 합계 오탐", "잡동사니 seen 물체 오탐",
                   "잡동사니 unseen 물체 오탐", "seen 물체 옆 액체 IoU", "unseen 물체 옆 액체 IoU"]),
]


def rows(path):
    with path.open(encoding="utf-8-sig", newline="") as f:
        return list(csv.DictReader(f))


def value(root, model, seed, ckpt, sets, kind):
    data = []
    for s in sets:
        p = root / f"{model}_s{seed}" / "eval" / f"{ckpt}_{s}.csv"
        if not p.is_file():
            return None
        data += rows(p)
    if kind == "iou":
        v = [float(r["iou"]) for r in data if r["has_liquid"] == "1"]
    else:
        v = [int(r["pred_px"]) / PX >= FP_AREA for r in data]
    return (mean(v), len(v)) if v else None


def fmt(vals, kind):
    if not vals:
        return "-"
    k = 100 if kind == "fp" else 1
    unit = "%" if kind == "fp" else ""
    d = 1 if kind == "fp" else 3
    m = mean(vals) * k
    if len(vals) < 2:
        return f"{m:.{d}f}{unit} (n={len(vals)})"
    return f"{m:.{d}f} ± {stdev(vals) * k:.{d}f}{unit}" + ("" if len(vals) == 3 else f" (n={len(vals)})")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--root", default="ml/runs/seeds")
    root = Path(ap.parse_args().root)
    table = {}  # (ckpt, model, metric) -> [seed 값]
    counts = {}
    raw = ["| 모델 | seed | 체크포인트 | " + " | ".join(m[0] for m in METRICS) + " |",
           "|" + "---|" * (3 + len(METRICS))]
    for ckpt in ("best", "last"):
        for model in MODELS:
            for seed in SEEDS:
                cells = []
                for name, sets, kind, _ in METRICS:
                    r = value(root, model, seed, ckpt, sets, kind)
                    if r is not None:
                        table.setdefault((ckpt, model, name), []).append(r[0])
                        counts[name] = r[1]
                        cells.append(f"{r[0]*100:.1f}%" if kind == "fp" else f"{r[0]:.3f}")
                    else:
                        cells.append("-")
                raw.append(f"| {model} | {seed} | {ckpt} | " + " | ".join(cells) + " |")

    out = ["# S1 학습 seed 반복 (A·B·C3 × seed 42·7·123)", "",
           "원본 출력, 임계값 0.5, 후처리 없음. 값은 seed 3개 평균 ± 표본 표준편차. "
           "오탐은 예측 면적이 화면의 0.25% 이상인 이미지 비율. seed 42는 기존 체크포인트를 그대로 썼다.",
           "best.pt는 real_val mIoU로 고른 체크포인트라 best의 real_val은 낙관적이다.", ""]
    for ckpt in ("best", "last"):
        out += [f"## {ckpt}.pt", "", "| 지표 | n | A | B | C3 |", "|---|---:|---|---|---|"]
        for name, _, kind, _ in METRICS:
            out.append(f"| {name} | {counts.get(name, '-')} | " +
                       " | ".join(fmt(table.get((ckpt, m, name), []), kind) for m in MODELS) + " |")
        out.append("")
    out += ["## 주요 차이 판정", "",
            "기준: |평균 차이| > 두 모델 seed 표준편차 중 큰 값의 2배 → **뚜렷함**, 1~2배 → 약함, 1배 이하 → seed 변동과 구분 안 됨. "
            "best.pt 기준이며 괄호는 last.pt 판정.", ""]
    for (x, y), names in JUDGE:
        parts = []
        for name in names:
            kind = next(m[2] for m in METRICS if m[0] == name)
            verdicts = []
            for ckpt in ("best", "last"):
                a, b = table.get((ckpt, x, name), []), table.get((ckpt, y, name), [])
                if len(a) < 2 or len(b) < 2:
                    verdicts.append(("?", float("nan")))
                    continue
                diff = mean(b) - mean(a)
                sd = max(stdev(a), stdev(b))
                ratio = abs(diff) / sd if sd > 0 else math.inf
                verdicts.append(("뚜렷함" if ratio > 2 else "약함" if ratio > 1 else "구분 안 됨", diff))
            k = 100 if kind == "fp" else 1
            unit = "%p" if kind == "fp" else ""
            (vb, db), (vl, _) = verdicts
            parts.append(f"{name} {db * k:+.{1 if kind == 'fp' else 3}f}{unit} {vb}({vl})")
        out.append(f"- **{x}→{y}**: " + "; ".join(parts))
    out += ["", "## seed별 원값", ""] + raw + [""]
    (root / "summary_seeds.md").write_text("\n".join(out) + "\n", encoding="utf-8")
    print("\n".join(out))


if __name__ == "__main__":
    main()
