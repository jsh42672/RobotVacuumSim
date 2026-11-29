"""C5 학습·평가 목록(ml/runs/splits_c5.json).

- synth_train_c5: C3 학습셋(synth_train_c3)에서 train_set_v4·train_meta_v4 의 어두운 샘플(dark_scene=True)을 빼고
  같은 시드·포즈의 train_set_v5dark(Flat_water·Flat_cola·Empty·Neg)·train_meta_v5dark(Metaball_*, meta=True)로 바꾼다.
  밝은 샘플과 잡동사니 학습셋(train_clutter_v5)은 그대로. 제외 규칙은 prepare_splits 와 같음(학습: excluded.csv 이미지만 뺌).
- real_train / real_val: C3 와 같음. real_dark(ExternalDatasets/real_dark)는 평가 전용 키 eval_c5.real_dark 에만 둔다(학습 금지).
- eval_c5: C5 평가용 세트
  v4b_<style>   : eval_set_v4 중 밝은 샘플(C3 의 eval_v4 목록에서 밝은 것만)
  v5d_dark_<style> / v5d_vdark_<style> : eval_set_v5dark 를 주변 배율로 나눔(어두움 = 1/4·1/16, 매우 어두움 = 1/64·1/256·0). 제외 묶음은 짝으로 뺌
  neg_v4b / neg_v5d : 헷갈리는 물체만 있는 장면(밝음 v4 / 어두움 v5dark), negempty 짝 포함
  real_dark      : 어두운 실사 32장(정답 초안)
사용: python ml/make_splits_c5.py
"""
import csv
import json
import os
import sys
from collections import Counter

sys.path.insert(0, os.path.dirname(__file__))
import prepare_splits as ps  # noqa: E402

BS = chr(92)


def dark_names(set_dir):
    out = {}
    with open(os.path.join(set_dir, "metadata.csv"), encoding="utf-8") as f:
        for r in csv.DictReader(f):
            k = tuple(r["rgb_path"].replace(BS, "/").split("/")[-2:])
            out[k] = (r["dark_scene"] == "True", r["light_ambient"])
    return out


def key_of(path):
    return tuple(path.replace(BS, "/").split("/")[-2:])


def main():
    import argparse
    ap = argparse.ArgumentParser()
    ap.add_argument("--dark", default="v5dark", help="어두운 데이터 접미사(v5dark | v5dark2)")
    ap.add_argument("--out", default="ml/runs/splits_c5.json")
    ap.add_argument("--key", default="synth_train_c5")
    a = ap.parse_args()
    D = a.dark
    c3 = json.load(open("ml/runs/splits_c3.json", encoding="utf-8"))
    sp = {k: v for k, v in c3.items()}
    d_train = dark_names("outputs/train_set_v4")
    d_meta = dark_names("outputs/train_meta_v4")

    kept, removed = [], Counter()
    for it in c3["synth_train_c3"]:
        p = it["img"].replace(BS, "/")
        src = d_train if "/train_set_v4/" in p else d_meta if "/train_meta_v4/" in p else None
        if src is not None and src.get(key_of(p), (False, ""))[0]:
            removed["train_meta_v4" if src is d_meta else "train_set_v4"] += 1
            continue
        kept.append(it)
    new_train = ps.unity_items(f"outputs/train_set_{D}", ["Flat_water", "Flat_cola", "Empty", "Neg"], by_bundle=False)
    new_meta = ps.unity_items(f"outputs/train_meta_{D}", ["Metaball_water", "Metaball_cola"], by_bundle=False)
    added = Counter()
    for style, items in new_train.items():
        kept += items; added[f"train_set_{D}/" + style] += len(items)
    for style, items in new_meta.items():
        for it in items:
            it["meta"] = True
        kept += items; added[f"train_meta_{D}/" + style] += len(items)
    sp[a.key] = kept

    # 평가 세트
    ev = {}
    d_eval = dark_names("outputs/eval_set_v4")
    for style, items in c3["eval_v4"].items():
        ev["v4b_" + style] = [it for it in items if not d_eval.get(key_of(it["img"]), (False, ""))[0]]
    v5 = ps.unity_items(f"outputs/eval_set_{D}", ["Metaball_water", "Metaball_cola", "Flat_water", "Flat_cola", "Empty"], by_bundle=True)
    d_v5 = dark_names(f"outputs/eval_set_{D}")
    for style, items in v5.items():
        name = ps.eval_set_name(style)
        for step, amb in (("dark", ("0.25", "0.0625")), ("vdark", ("0.0156", "0.0039", "0"))):
            ev[f"v5d_{step}_{name}"] = [it for it in items if d_v5[key_of(it["img"])][1] in amb]
    d_neg4 = dark_names("outputs/eval_set_v4_neg")
    neg4 = [it for k, v in c3["eval_neg"].items() if k.startswith("neg_") for it in v]
    negempty4 = [it for k, v in c3["eval_neg"].items() if k.startswith("negempty_") for it in v]
    ev["neg_v4b"] = [it for it in neg4 if not d_neg4.get(key_of(it["img"]), (False, ""))[0]]
    ev["negempty_v4b"] = [it for it in negempty4 if not d_neg4.get(key_of(it["img"]), (False, ""))[0]]
    neg5, dropped = ps.neg_eval_sets(f"outputs/eval_set_{D}_neg")
    ev["neg_v5d"] = [it for k, v in neg5.items() if k.startswith("neg_") for it in v]
    ev["negempty_v5d"] = [it for k, v in neg5.items() if k.startswith("negempty_") for it in v]
    rd = json.load(open("ExternalDatasets/real_dark/manifest.json", encoding="utf-8"))
    ev["real_dark"] = [{"img": f"ExternalDatasets/real_dark/images/{m['name']}.jpg", "mask": f"ExternalDatasets/real_dark/masks/{m['name']}.png",
                        "kind": "real", "group": f"{m['floor']}_{m['liquid']}/{m['source']}"} for m in rd]
    sp["eval_c5"] = ev
    # real_dark 가 학습 목록에 없는지 확인
    train_imgs = {it["img"] for k in ("real_train", a.key) for it in sp[k]}
    assert not any(it["img"] in train_imgs for it in ev["real_dark"])
    with open(a.out, "w", encoding="utf-8") as f:
        json.dump(sp, f, ensure_ascii=False, indent=1)
    print("removed", dict(removed), "added", dict(added), "c3", len(c3["synth_train_c3"]), "c5", len(kept))
    print({k: len(v) for k, v in ev.items()}, "neg5 dropped", dict(dropped))


if __name__ == "__main__":
    main()
