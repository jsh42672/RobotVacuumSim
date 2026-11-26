"""SegFormer-B0 액체 분할 학습.

실험 A (실사만):      python ml/train.py --splits ml/splits.json --use real --iters 8000 --seed 42 --out ml/runs/A_real
실험 B (실사+합성):   python ml/train.py --splits ml/splits.json --use real,synth --synth-weight 0.5 --iters 8000 --seed 42 --out ml/runs/B_real_synth

실험 C (v3 전체):     python ml/train.py --splits ml/splits_v3.json --use real,synth --synth-key synth_train --synth-weight 0.5 --iters 8000 --seed 42 --out ml/runs/C
실험 C_noneg (물체 뺌): 같은 명령에서 --synth-key synth_train_noneg --out ml/runs/C_noneg

실험 C2 (C + Metaball): --splits ml/splits_c2.json --synth-key synth_train_c2 --meta-weight 0.15 --out ml/runs/C2

- 사전학습: nvidia/mit-b0 (ImageNet 사전학습 인코더, Hugging Face)
- 2클래스(배경/액체), 손실 = CrossEntropy + Dice
- 실사와 합성을 함께 쓸 때는 한 배치에 두 종류가 고르게 섞이도록 가중 샘플링(--synth-weight)
- A/B 비교는 --iters(총 반복 수)와 --eval-every 를 같게 준다. eval-every 마다 실사 검증(real_val)
  mIoU 로 best.pt 저장, 로그는 log.csv
"""
import argparse
import csv
import os
import random
import time

import numpy as np
import torch
import torch.nn.functional as F
from torch.utils.data import DataLoader, WeightedRandomSampler

from common import SampleList, SegMetrics, ensure_dir, load_splits


def build_model(pretrained: str, random_init: bool = False):
    from transformers import SegformerConfig, SegformerForSemanticSegmentation
    id2label = {0: "background", 1: "liquid"}
    label2id = {v: k for k, v in id2label.items()}
    if random_init:  # 오프라인 테스트용
        cfg = SegformerConfig(num_labels=2, id2label=id2label, label2id=label2id)
        return SegformerForSemanticSegmentation(cfg)
    return SegformerForSemanticSegmentation.from_pretrained(
        pretrained, num_labels=2, id2label=id2label, label2id=label2id, ignore_mismatched_sizes=True)


def dice_loss(logits, target):
    prob = logits.softmax(1)[:, 1]
    t = target.float()
    inter = (prob * t).sum((1, 2))
    denom = prob.sum((1, 2)) + t.sum((1, 2))
    return (1 - (2 * inter + 1) / (denom + 1)).mean()


def forward_logits(model, x):
    logits = model(pixel_values=x).logits  # (B,2,H/4,W/4)
    return F.interpolate(logits, size=x.shape[-2:], mode="bilinear", align_corners=False)


def load_val(items, bs=8):
    """검증 이미지는 증강이 없으므로 한 번만 읽어 메모리에 둔다."""
    return list(DataLoader(SampleList(items, train=False), batch_size=bs, shuffle=False, num_workers=0))


@torch.no_grad()
def evaluate(model, items, batches, device, threshold=0.5):
    model.eval()
    m = SegMetrics()
    k = 0
    for x, y in batches:
        x = x.to(device)
        prob = forward_logits(model, x).softmax(1)[:, 1].cpu().numpy()
        for i in range(prob.shape[0]):
            it = items[k]
            m.add(prob[i] >= threshold, y[i].numpy(), os.path.basename(it["img"]), it["group"])
            k += 1
    return m


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--splits", required=True)
    ap.add_argument("--use", default="real", help="real | real,synth | synth")
    ap.add_argument("--synth-key", default="synth_train", help="splits 의 합성 목록 이름(synth_train | synth_train_noneg | synth_train_c2)")
    ap.add_argument("--meta-weight", type=float, default=0.0, help="합성 표본 중 Metaball(meta=True) 비율. 0 = 장수대로")
    ap.add_argument("--out", required=True)
    ap.add_argument("--pretrained", default="nvidia/mit-b0")
    ap.add_argument("--iters", type=int, default=8000, help="총 반복 수(A·B 같게)")
    ap.add_argument("--eval-every", type=int, default=200, help="실사 검증 주기(반복 수)")
    ap.add_argument("--log-every", type=int, default=100, help="손실 출력 주기(반복 수)")
    ap.add_argument("--bs", type=int, default=8)
    ap.add_argument("--lr", type=float, default=6e-5)
    ap.add_argument("--synth-weight", type=float, default=0.5, help="합성 샘플이 차지할 배치 비율(real,synth 일 때)")
    ap.add_argument("--seed", type=int, default=0)
    ap.add_argument("--workers", type=int, default=4)
    ap.add_argument("--random-init", action="store_true", help="오프라인 코드 테스트용")
    a = ap.parse_args()

    random.seed(a.seed); np.random.seed(a.seed); torch.manual_seed(a.seed)
    device = "cuda" if torch.cuda.is_available() else "cpu"
    out = ensure_dir(a.out)
    sp = load_splits(a.splits)
    use = set(a.use.split(","))

    real = sp["real_train"] if "real" in use else []
    synth = sp[a.synth_key] if "synth" in use else []
    items = real + synth
    if not items:
        raise SystemExit("학습 데이터가 없습니다. --use 와 splits.json 을 확인하세요.")

    if real and synth:
        w_real = (1 - a.synth_weight) / len(real)
        w_syn = a.synth_weight / len(synth)
        n_meta = sum(bool(it.get("meta")) for it in synth)
        if a.meta_weight > 0:
            if not 0 < n_meta < len(synth):
                raise SystemExit(f"--meta-weight 를 쓰려면 Metaball 과 나머지가 모두 있어야 함: {n_meta}/{len(synth)}")
            w_meta = a.synth_weight * a.meta_weight / n_meta
            w_rest = a.synth_weight * (1 - a.meta_weight) / (len(synth) - n_meta)
            weights = [w_real] * len(real) + [w_meta if it.get("meta") else w_rest for it in synth]
            print(f"Metaball {n_meta}장, 합성 배치의 {a.meta_weight:.0%}")
        else:
            weights = [w_real] * len(real) + [w_syn] * len(synth)
    else:
        weights = [1.0] * len(items)
    sampler = WeightedRandomSampler(weights, num_samples=a.iters * a.bs, replacement=True)
    dl = DataLoader(SampleList(items, train=True), batch_size=a.bs, sampler=sampler,
                    num_workers=a.workers, drop_last=True, pin_memory=(device == "cuda"))

    model = build_model(a.pretrained, a.random_init).to(device)
    head = [p for n, p in model.named_parameters() if "decode_head" in n]
    enc = [p for n, p in model.named_parameters() if "decode_head" not in n]
    opt = torch.optim.AdamW([{"params": enc, "lr": a.lr}, {"params": head, "lr": a.lr * 10}], weight_decay=0.01)
    sched = torch.optim.lr_scheduler.LambdaLR(opt, lambda s: (1 - min(s, a.iters) / a.iters) ** 1.0)
    scaler = torch.amp.GradScaler("cuda", enabled=(device == "cuda"))
    cls_w = torch.tensor([1.0, 3.0], device=device)  # 액체 픽셀이 적어서 가중

    log_path = os.path.join(out, "log.csv")
    with open(log_path, "w", newline="") as f:
        csv.writer(f).writerow(["iter", "loss", "val_mIoU", "val_precision", "val_recall", "val_F1", "sec"])

    best = -1.0
    val = sp["real_val"]
    val_batches = load_val(val)
    print(f"device={device} real={len(real)} synth={len(synth)} val={len(val)} iters={a.iters} bs={a.bs} seed={a.seed}")
    model.train()
    losses = []          # 마지막 검증 이후 손실
    recent = []          # 마지막 출력 이후 손실
    t_start = t_eval = t_log = time.time()
    for it, (x, y) in enumerate(dl, 1):
        x, y = x.to(device, non_blocking=True), y.to(device, non_blocking=True)
        with torch.autocast(device_type="cuda", dtype=torch.float16, enabled=(device == "cuda")):
            logits = forward_logits(model, x)
            loss = F.cross_entropy(logits, y, weight=cls_w) + dice_loss(logits.float(), y)
        opt.zero_grad(set_to_none=True)
        scaler.scale(loss).backward()
        scaler.step(opt)
        scaler.update()
        sched.step()
        v = loss.item()
        if not np.isfinite(v):
            raise SystemExit(f"손실이 유한하지 않음: iter {it} loss {v}")
        losses.append(v)
        recent.append(v)
        if it % a.log_every == 0:
            now = time.time()
            print(f"it {it:5d}/{a.iters} loss {np.mean(recent):.4f} {(now - t_log) / len(recent):.3f}s/it", flush=True)
            recent, t_log = [], now
        if it % a.eval_every == 0 or it == a.iters:
            t0 = time.time()
            s = evaluate(model, val, val_batches, device).summary()
            model.train()
            sec = time.time() - t_eval
            print(f"it {it:5d} loss {np.mean(losses):.4f} real_val mIoU {s['mIoU']:.3f} "
                  f"P {s['precision']:.3f} R {s['recall']:.3f} F1 {s['F1']:.3f} ({sec:.0f}s)", flush=True)
            with open(log_path, "a", newline="") as f:
                csv.writer(f).writerow([it, f"{np.mean(losses):.4f}", f"{s['mIoU']:.4f}", f"{s['precision']:.4f}",
                                        f"{s['recall']:.4f}", f"{s['F1']:.4f}", f"{sec:.0f}"])
            torch.save(model.state_dict(), os.path.join(out, "last.pt"))
            if s["mIoU"] > best:
                best = s["mIoU"]
                torch.save(model.state_dict(), os.path.join(out, "best.pt"))
            losses, t_eval = [], time.time()
            t_log += t_eval - t0  # 검증 시간은 s/it 에서 뺀다
    print(f"total {time.time() - t_start:.0f}s")
    print(f"best real_val mIoU = {best:.4f}  -> {os.path.join(out, 'best.pt')}")


if __name__ == "__main__":
    main()
