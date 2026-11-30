"""C5c 학습·평가 목록(ml/runs/splits_c5c.json).

- synth_train_c5c = splits_c5b.json 의 synth_train_c5b(C5b 합성 4,187장) + outputs/train_neg_v5dark3 의 음성 장면
  · hn_<종류>/Neg     : 어두운 헷갈리는 물체만 있는 장면(거울·비닐·투명 시트·유리 접시·쟁반·스티커)
  · clutter_bowl/Empty : wooden_bowl_02 잡동사니만 있는 어두운 장면
  · floor_<바닥>/Empty : 어두운 빈 바닥(마루·화강암, 주행 시점)
  액체 장면(Flat·NegFlat)은 넣지 않는다. 제외 규칙은 prepare_splits 와 같음(excluded.csv 이미지만 뺌).
- 나머지 키(real_train·real_val·eval_c5 등)는 splits_c5b.json 그대로. real_dark 는 평가 전용(학습 목록에 없는지 확인).
사용: python ml/make_splits_c5c.py
"""
import json
import os
import sys
from collections import Counter

sys.path.insert(0, os.path.dirname(__file__))
import prepare_splits as ps  # noqa: E402

ROOT = "outputs/train_neg_v5dark3"


def main():
    sp = json.load(open("ml/runs/splits_c5b.json", encoding="utf-8"))
    items = list(sp["synth_train_c5b"])
    added = Counter()
    for sub in sorted(os.listdir(ROOT)):
        d = os.path.join(ROOT, sub)
        if not os.path.isfile(os.path.join(d, "metadata.csv")):
            continue
        style = "Neg" if sub.startswith("hn_") else "Empty"
        got = ps.unity_items(d, [style], by_bundle=False)
        for st, its in got.items():
            items += its
            added[f"{sub}/{st}"] += len(its)
    sp["synth_train_c5c"] = items
    train_imgs = {it["img"] for k in ("real_train", "synth_train_c5c") for it in sp[k]}
    assert not any(it["img"] in train_imgs for it in sp["eval_c5"]["real_dark"])
    # 평가 세트 이미지가 학습에 들어가지 않았는지
    ev_imgs = {it["img"] for v in sp["eval_c5"].values() for it in v}
    assert not (ev_imgs & train_imgs)
    with open("ml/runs/splits_c5c.json", "w", encoding="utf-8") as f:
        json.dump(sp, f, ensure_ascii=False, indent=1)
    print("c5b", len(sp["synth_train_c5b"]), "c5c", len(items), "added", sum(added.values()), dict(added))


if __name__ == "__main__":
    main()
