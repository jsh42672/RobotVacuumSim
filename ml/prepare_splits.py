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

데이터 v3 (모델 C / C_noneg):
  python ml/prepare_splits.py --real ExternalDatasets/train --split-from ml/splits.json \
      --synth-train outputs/train_set_v3 --eval-set outputs/eval_set_v2 --eval-v3 outputs/eval_set_v3 \
      --eval-neg outputs/eval_set_v3_neg --out ml/splits_v3.json

- synth_train: Flat/Flat_cola/Empty/Neg. 헷갈리는 물체(Neg)는 GT 가 모두 0 인지 확인한다.
  학습 세트의 "액체+물체"(NegFlat)는 Flat_* 폴더에 섞여 있어 metadata.csv 의 neg_kinds 로 구분한다
- synth_train_noneg: synth_train 에서 Neg 와 NegFlat 을 뺀 것(비교용 C_noneg)
- synth_train_c2(--synth-meta): synth_train + Metaball 학습 세트의 Metaball_* 이미지(meta=True. Empty 는 검사용이라 쓰지 않음)
- eval_v3: eval_set_v3 의 5세트(제외 규칙은 eval_unity 와 같음)
- eval_neg: eval_set_v3_neg 를 물체별로 나눈 세트
  neg_<물체>(물체만), negempty_<물체>(같은 자세의 빈 장면), negflat_<물체>(액체+물체), negbase_<물체>(같은 자세의 액체만).
  neg/negempty 는 액체와 무관하므로 제외 목록을 쓰지 않는다. negflat/negbase 는 제외 묶음과
  물체 영역이 액체 GT 와 겹치는 자세(GT 가 가림을 반영하지 않음)를 짝으로 함께 뺀다
"""
import argparse
import csv
import json
import os
import random
import re
from collections import Counter, defaultdict

import numpy as np
from PIL import Image

NAME_RE = re.compile(r"^(?P<floor>[a-z]+)_s(?P<seed>\d+)_p(?P<pose>\d+)(?P<empty>_empty)?_rgb\.png$")
TRAIN_STYLES = ["Flat", "Flat_water", "Flat_cola", "Empty", "Neg", "NegFlat", "NegFlat_water", "NegFlat_cola"]
META_STYLES = ["Metaball_water", "Metaball_cola"]
NEG_NAMES = {"Mirror": "mirror", "PlasticBag": "plastic_bag", "ClearSheet": "clear_sheet", "GlassPlate": "glass_plate",
             "SteelTray": "steel_tray", "Sticker": "sticker", "LightPatch": "light_patch", "DryStain": "dry_stain"}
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


def read_meta(set_dir):
    """metadata.csv 를 {(스타일 폴더, 파일명): 행} 으로 읽는다."""
    out = {}
    with open(os.path.join(set_dir, "metadata.csv"), encoding="utf-8") as f:
        for row in csv.DictReader(f):
            out[tuple(row["rgb_path"].replace("\\", "/").split("/")[-2:])] = row
    return out


def liquid_px(path):
    """GT 또는 물체 영역 PNG 를 bool 배열로 (R > 127)"""
    return np.asarray(Image.open(path).convert("RGBA"))[..., 0] > 127


def unity_items(set_dir, styles, by_bundle, linear=False):
    """by_bundle=True: 제외 묶음을 전 스타일에서 뺌(평가). False: 제외 이미지만 뺌(학습).
    학습(by_bundle=False)이고 metadata 에 물체 열이 있으면 물체가 보이는 이미지에 neg=True 를 달고 group 을 NegFlat_* 로 적는다."""
    ex_files, ex_keys = read_excluded(set_dir)
    meta = read_meta(set_dir) if not by_bundle else {}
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
            if style == "Neg" and liquid_px(gt).any():
                raise SystemExit(f"Neg 인데 GT 가 0 이 아님: {rgb}")
            item = {
                "img": rgb,
                "mask": gt if os.path.exists(gt) else None,
                "kind": "synth",
                "group": f"{style}/{m['floor']}",
                "linear": linear,
            }
            if not by_bundle:
                row = meta.get((style, f), {})
                if style.startswith("Neg") or int(row.get("neg_n") or 0) > 0:
                    item["neg"] = True
                    if not style.startswith("Neg"):
                        item["group"] = f"Neg{style}/{m['floor']}"
            out[style].append(item)
    return out


def neg_eval_sets(set_dir):
    """eval_set_v3_neg 를 물체별 neg/negempty/negflat/negbase 세트로 나눈다."""
    _, ex_keys = read_excluded(set_dir)
    meta = read_meta(set_dir)
    by_key = defaultdict(dict)   # (바닥, seed, 자세) -> {Neg|Empty|NegFlat|Flat: (스타일 폴더, 파일명)}
    for (style, f) in meta:
        by_key[name_key(f)][style.split("_")[0]] = (style, f)

    def item(sf, floor):
        rgb = f"{set_dir}/{sf[0]}/{sf[1]}".replace("\\", "/")
        gt, neg = rgb.replace("_rgb.png", "_gt.png"), rgb.replace("_rgb.png", "_neg.png")
        if not os.path.exists(rgb) or not os.path.exists(gt):
            raise SystemExit(f"파일 없음: {rgb}")
        it = {"img": rgb, "mask": gt, "kind": "synth", "group": f"{sf[0]}/{floor}", "linear": False}
        if os.path.exists(neg):
            it["neg_mask"] = neg
        return it

    sets = {f"{p}_{n}": [] for p in ("neg", "negempty", "negflat", "negbase") for n in NEG_NAMES.values()}
    dropped = Counter()
    for key in sorted(by_key):
        d = by_key[key]
        if "Neg" not in d or "Empty" not in d:
            dropped["Neg/Empty 짝 없음"] += 1   # 생성이 덜 끝난 자세
            continue
        name = NEG_NAMES[meta[d["Neg"]]["neg_kinds"]]
        a, e = item(d["Neg"], key[0]), item(d["Empty"], key[0])
        for it in (a, e):
            if liquid_px(it["mask"]).any():
                raise SystemExit(f"{it['img']}: GT 가 0 이 아님")
        sets[f"neg_{name}"].append(a)
        sets[f"negempty_{name}"].append(e)
        if "NegFlat" not in d or "Flat" not in d:
            dropped["물체 배치 실패"] += 1
            continue
        if NEG_NAMES[meta[d["NegFlat"]]["neg_kinds"]] != name:
            raise SystemExit(f"물체 종류가 다름: {key}")
        if key in ex_keys:
            dropped["excluded.csv 묶음"] += 1
            continue
        b, c = item(d["NegFlat"], key[0]), item(d["Flat"], key[0])
        if (liquid_px(b["mask"]) & liquid_px(b["neg_mask"])).any():
            dropped["물체·액체 겹침"] += 1
            continue
        sets[f"negflat_{name}"].append(b)
        sets[f"negbase_{name}"].append(c)
    return sets, dropped


def eval_set_name(style):
    return style.lower().replace("metaball", "meta")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--real", required=True)
    ap.add_argument("--synth-train", default=None)
    ap.add_argument("--eval-set", default=None)
    ap.add_argument("--eval-v3", default=None)
    ap.add_argument("--eval-v4", default=None)
    ap.add_argument("--eval-neg", default=None)
    ap.add_argument("--synth-meta", default=None, help="Metaball 학습 세트(train_meta_v3)")
    ap.add_argument("--split-from", default=None, help="실사 분할을 가져올 기존 splits json(기본 --out)")
    ap.add_argument("--val-ratio", type=float, default=0.2)
    ap.add_argument("--seed", type=int, default=0)
    ap.add_argument("--out", default="ml/splits.json")
    ap.add_argument("--resplit", action="store_true", help="기존 실사 분할을 무시하고 새로 나눔")
    ap.add_argument("--synth-linear", action="store_true", help="합성 학습 세트 PNG 가 선형 저장(옛 형식)")
    ap.add_argument("--eval-linear", action="store_true", help="평가 세트 PNG 가 선형 저장(예: eval_set_run3)")
    a = ap.parse_args()

    real_train, real_val, real_groups = real_items(a.real, a.val_ratio, a.seed)
    src = a.split_from or a.out
    if a.split_from and not os.path.exists(src):
        raise SystemExit(f"--split-from 파일 없음: {src}")
    if os.path.exists(src) and not a.resplit:
        with open(src, encoding="utf-8") as f:
            old = json.load(f)
        if old.get("real_train") and old.get("real_val"):
            real_train, real_val = old["real_train"], old["real_val"]
            print("기존 실사 분할 재사용:", src)
    if {it["img"] for it in real_train} & {it["img"] for it in real_val}:
        raise SystemExit("real_train / real_val 이 겹침")
    splits = {"real_train": real_train, "real_val": real_val, "synth_train": [], "eval_unity": {}}

    if a.synth_train:
        st = unity_items(a.synth_train, TRAIN_STYLES, by_bundle=False, linear=a.synth_linear)
        splits["synth_train"] = [it for s in TRAIN_STYLES for it in st[s]]
        splits["synth_train_noneg"] = [it for it in splits["synth_train"] if not it.get("neg")]
        if a.synth_meta:
            if not os.path.exists(os.path.join(a.synth_meta, "excluded.csv")):
                raise SystemExit(f"excluded.csv 없음(생성 검사가 끝나지 않음): {a.synth_meta}")
            mt = unity_items(a.synth_meta, META_STYLES, by_bundle=False)
            meta = [dict(it, meta=True) for s in META_STYLES for it in mt[s]]
            if not meta:
                raise SystemExit(f"Metaball 이미지가 없음: {a.synth_meta}")
            splits["synth_train_c2"] = splits["synth_train"] + meta
        for k in [k for k in ("synth_train", "synth_train_noneg", "synth_train_c2") if k in splits]:
            for g, n in sorted(Counter(it["group"].split("/")[0] for it in splits[k]).items()):
                print(f"{k}[{g}]={n}")

    if a.eval_set:
        ev = unity_items(a.eval_set, EVAL_STYLES, by_bundle=True, linear=a.eval_linear)
        splits["eval_unity"] = {eval_set_name(s): ev[s] for s in EVAL_STYLES if ev[s]}
    if a.eval_v3:
        ev = unity_items(a.eval_v3, EVAL_STYLES, by_bundle=True)
        splits["eval_v3"] = {eval_set_name(s): ev[s] for s in EVAL_STYLES if ev[s]}
    if a.eval_v4:
        ev = unity_items(a.eval_v4, EVAL_STYLES, by_bundle=True)
        splits["eval_v4"] = {eval_set_name(s): ev[s] for s in EVAL_STYLES if ev[s]}
    if a.eval_neg and not os.path.exists(os.path.join(a.eval_neg, "metadata.csv")):
        print("[경고] 물체 평가 세트 없음, 건너뜀:", a.eval_neg)
    elif a.eval_neg:
        splits["eval_neg"], dropped = neg_eval_sets(a.eval_neg)
        print("eval_neg 에서 뺀 negflat/negbase 짝:", dict(dropped))
    ev_all = [it for k in ("eval_unity", "eval_v3", "eval_v4", "eval_neg") for v in splits.get(k, {}).values() for it in v]
    if splits["synth_train"] and ev_all:
        tr = {os.path.basename(it["img"]).split("_p")[0] for it in splits.get("synth_train_c2", splits["synth_train"])}
        te = {os.path.basename(it["img"]).split("_p")[0] for it in ev_all}
        if tr & te:
            raise SystemExit(f"합성 학습·평가 세트의 (바닥, seed) 가 겹침: {sorted(tr & te)[:5]}")

    os.makedirs(os.path.dirname(a.out) or ".", exist_ok=True)
    with open(a.out, "w", encoding="utf-8") as f:
        json.dump(splits, f, ensure_ascii=False, indent=1)

    print("real groups:", real_groups)
    print("real_val groups:", dict(Counter(it["group"] for it in real_val)))
    print(f"real_train={len(real_train)} real_val={len(real_val)} synth_train={len(splits['synth_train'])} "
          f"synth_train_noneg={len(splits.get('synth_train_noneg', []))}")
    for key, prefix in (("eval_unity", "unity_"), ("eval_v3", "v3_"), ("eval_v4", "v4_"), ("eval_neg", "")):
        for k, v in splits.get(key, {}).items():
            print(f"{prefix}{k}={len(v)}")
    print("saved", a.out)


if __name__ == "__main__":
    main()
