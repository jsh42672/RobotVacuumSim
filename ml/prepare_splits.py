"""학습/검증/평가 목록(splits.json)을 만든다.

사용 예 (프로젝트 루트에서):
  python ml/prepare_splits.py --real ExternalDatasets/train \
      --synth-train outputs/train_set --eval-set outputs/eval_set_v2 --out ml/splits.json

- real_train / real_val: 실사 이미지를 (바닥재 x 액체종류) 그룹별로 80/20 분할(seed 고정).
  --out 파일에 분할이 이미 있으면 그대로 재사용한다(--resplit 이면 새로 나눔)
- synth_train: 합성 학습 세트(평가 세트와 다른 seed 로 생성)의 Flat_water/Flat_cola/Empty.
  excluded.csv 에 있는 이미지만 뺀다(같은 자세의 Empty 는 정상 음성 샘플이라 남긴다)
- eval_unity: 평가 세트의 폴더별 세트(meta_water, meta_cola, flat_water, flat_cola, empty).
  excluded.csv 에 있는 (바닥, seed, 자세) 묶음을 전 스타일에서 뺀다(짝지은 비교)
"""
import argparse
import csv
import json
import os
import random
import re
from collections import Counter, defaultdict

NAME_RE = re.compile(r"^(?P<floor>[a-z]+)_s(?P<seed>\d+)_p(?P<pose>\d+)(?P<empty>_empty)?_rgb\.png$")
TRAIN_STYLES = ["Flat", "Flat_water", "Flat_cola", "Empty"]
EVAL_STYLES = ["Metaball", "Metaball_water", "Metaball_cola", "Flat", "Flat_water", "Flat_cola", "Empty"]


def real_items(root, val_ratio, seed):
    img_dir = os.path.join(root, "images")
    mask_dir = os.path.join(root, "masks")
    groups = defaultdict(list)
    for f in sorted(os.listdir(img_dir)):
        if not f.lower().endswith((".jpg", ".png")):
            continue
        stem = os.path.splitext(f)[0]
        mask = os.path.join(mask_dir, stem + ".png")
        if not os.path.exists(mask):
            continue
        group = re.sub(r"_\d+$", "", stem)  # 예: marble_water
        groups[group].append({"img": os.path.join(img_dir, f), "mask": mask, "kind": "real", "group": group})
    rng = random.Random(seed)
    train, val = [], []
    for g, items in sorted(groups.items()):
        rng.shuffle(items)
        n_val = max(1, round(len(items) * val_ratio))
        val += items[:n_val]
        train += items[n_val:]
    return train, val, {g: len(v) for g, v in groups.items()}


def name_key(fname):
    m = NAME_RE.match(fname)
    return (m["floor"], int(m["seed"]), int(m["pose"])) if m else None


def read_excluded(set_dir):
    """제외 이미지 {(스타일 폴더, 파일명)} 와 제외 묶음 {(바닥, seed, 자세)}. 옛 형식(floor_key 열)은 묶음만."""
    path = os.path.join(set_dir, "excluded.csv")
    files, keys = set(), set()
    if os.path.exists(path):
        with open(path, encoding="utf-8") as f:
            for row in csv.DictReader(f):
                if "rgb_path" in row:
                    parts = row["rgb_path"].replace("\\", "/").split("/")
                    files.add((parts[-2], parts[-1]))
                    key = name_key(parts[-1])
                    if key is None:
                        raise SystemExit(f"excluded.csv 파일명 형식을 알 수 없음: {row['rgb_path']}")
                    keys.add(key)
                else:
                    keys.add((row["floor_key"], int(row["seed"]), int(row["pose"])))
    return files, keys


def unity_items(set_dir, styles, by_bundle, linear=False):
    """by_bundle=True: 제외 묶음을 전 스타일에서 뺌(평가). False: 제외 이미지만 뺌(학습)."""
    ex_files, ex_keys = read_excluded(set_dir)
    out = defaultdict(list)
    for style in styles:
        d = os.path.join(set_dir, style)
        if not os.path.isdir(d):
            continue
        for f in sorted(os.listdir(d)):
            m = NAME_RE.match(f)
            if not m:
                continue
            if (name_key(f) in ex_keys) if by_bundle else ((style, f) in ex_files):
                continue
            rgb = f"{set_dir}/{style}/{f}".replace("\\", "/")
            gt = rgb.replace("_rgb.png", "_gt.png")
            if style != "Empty" and not os.path.exists(gt):
                raise SystemExit(f"GT 없음(빈 장면으로 잘못 학습될 수 있음): {rgb}")
            out[style].append({
                "img": rgb,
                "mask": gt if os.path.exists(gt) else None,
                "kind": "synth",
                "group": f"{style}/{m['floor']}",
                "linear": linear,
            })
    return out


def eval_set_name(style):
    return style.lower().replace("metaball", "meta")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--real", required=True)
    ap.add_argument("--synth-train", default=None)
    ap.add_argument("--eval-set", default=None)
    ap.add_argument("--val-ratio", type=float, default=0.2)
    ap.add_argument("--seed", type=int, default=0)
    ap.add_argument("--out", default="ml/splits.json")
    ap.add_argument("--resplit", action="store_true", help="기존 실사 분할을 무시하고 새로 나눔")
    ap.add_argument("--synth-linear", action="store_true", help="합성 학습 세트 PNG 가 선형 저장(옛 형식)")
    ap.add_argument("--eval-linear", action="store_true", help="평가 세트 PNG 가 선형 저장(예: eval_set_run3)")
    a = ap.parse_args()

    real_train, real_val, real_groups = real_items(a.real, a.val_ratio, a.seed)
    if os.path.exists(a.out) and not a.resplit:
        with open(a.out, encoding="utf-8") as f:
            old = json.load(f)
        if old.get("real_train") and old.get("real_val"):
            real_train, real_val = old["real_train"], old["real_val"]
            print("기존 실사 분할 재사용:", a.out)
    if {it["img"] for it in real_train} & {it["img"] for it in real_val}:
        raise SystemExit("real_train / real_val 이 겹침")
    splits = {"real_train": real_train, "real_val": real_val, "synth_train": [], "eval_unity": {}}

    if a.synth_train:
        st = unity_items(a.synth_train, TRAIN_STYLES, by_bundle=False, linear=a.synth_linear)
        splits["synth_train"] = [it for s in TRAIN_STYLES for it in st[s]]
        for s in TRAIN_STYLES:
            if st[s]:
                print(f"synth_train[{s}]={len(st[s])}")

    if a.eval_set:
        ev = unity_items(a.eval_set, EVAL_STYLES, by_bundle=True, linear=a.eval_linear)
        splits["eval_unity"] = {eval_set_name(s): ev[s] for s in EVAL_STYLES if ev[s]}
    if a.synth_train and a.eval_set:
        tr = {os.path.basename(it["img"]).split("_p")[0] for it in splits["synth_train"]}
        te = {os.path.basename(it["img"]).split("_p")[0] for v in splits["eval_unity"].values() for it in v}
        if tr & te:
            raise SystemExit(f"합성 학습·평가 세트의 (바닥, seed) 가 겹침: {sorted(tr & te)[:5]}")

    os.makedirs(os.path.dirname(a.out) or ".", exist_ok=True)
    with open(a.out, "w", encoding="utf-8") as f:
        json.dump(splits, f, ensure_ascii=False, indent=1)

    print("real groups:", real_groups)
    print("real_val groups:", dict(Counter(it["group"] for it in real_val)))
    print(f"real_train={len(real_train)} real_val={len(real_val)} synth_train={len(splits['synth_train'])}")
    for k, v in splits["eval_unity"].items():
        print(f"unity_{k}={len(v)}")
    print("saved", a.out)


if __name__ == "__main__":
    main()
