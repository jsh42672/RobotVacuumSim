"""공통 유틸: 데이터셋, 전처리, 지표.

전처리 규칙(Unity 추론과 동일하게 유지):
- 입력은 정사각형 512x512 RGB (sRGB), ImageNet mean/std 정규화
- 이미지 전체를 512x512 로 리사이즈(종횡비 무시). 팀 SegFormer(Assets/MLModels/segformer_onnx)와
  Unity 설정(RobotViewSegFormerUnitySceneConfig_RgbRelaxed: ROI 없음)이 이 방식이다.
  (참고: ONNX 폴더의 구 모델 segformer_b0_liquid_unity_half_pixel 은 아래 60% ROI 방식으로 학습됨)
- 학습 시 증강: 좌우 반전, 밝기·대비·채도, 80~100% 영역 랜덤 크롭
- 마스크: 실사는 검정이 아닌 픽셀 = 액체, 합성 GT 는 R > 127 = 액체
- 합성 RGB PNG: 11/24 이후 세트는 sRGB 저장(그대로 사용). 이전 세트(eval_set_run3 등)는 선형 저장이라
  prepare_splits 의 --eval-linear / --synth-linear 로 표시하면 sRGB 로 변환해서 읽는다.
"""
import csv
import json
import os
import random

import numpy as np
from PIL import Image, ImageEnhance

IMAGENET_MEAN = np.array([0.485, 0.456, 0.406], dtype=np.float32)
IMAGENET_STD = np.array([0.229, 0.224, 0.225], dtype=np.float32)
SIZE = 512


def linear_to_srgb_img(img: Image.Image) -> Image.Image:
    """Unity 로봇 카메라 PNG 는 선형 값으로 저장된다. 디텍터가 추론 직전에 하는 것과 같은 sRGB 변환."""
    x = np.asarray(img.convert("RGB"), dtype=np.float32) / 255.0
    y = np.where(x <= 0.0031308, x * 12.92, 1.055 * np.power(np.clip(x, 0, 1), 1 / 2.4) - 0.055)
    return Image.fromarray((np.clip(y, 0, 1) * 255 + 0.5).astype(np.uint8))


def to_tensor_input(img: Image.Image) -> np.ndarray:
    """PIL RGB (SIZE x SIZE) -> float32 CHW, ImageNet 정규화."""
    arr = np.asarray(img.convert("RGB"), dtype=np.float32) / 255.0
    arr = (arr - IMAGENET_MEAN) / IMAGENET_STD
    return arr.transpose(2, 0, 1).copy()


def load_real_mask(path: str) -> np.ndarray:
    m = np.asarray(Image.open(path).convert("RGB"))
    return (m.sum(axis=2) > 0).astype(np.uint8)


def load_synth_mask(path: str) -> np.ndarray:
    m = np.asarray(Image.open(path).convert("RGBA"))
    return (m[..., 0] > 127).astype(np.uint8)


def random_crop(img: Image.Image, mask: np.ndarray, min_scale=0.8):
    w, h = img.size
    s = random.uniform(min_scale, 1.0)
    cw, ch = int(w * s), int(h * s)
    x0 = random.randint(0, w - cw)
    y0 = random.randint(0, h - ch)
    return img.crop((x0, y0, x0 + cw, y0 + ch)), mask[y0:y0 + ch, x0:x0 + cw]


def resize_pair(img: Image.Image, mask: np.ndarray):
    img = img.resize((SIZE, SIZE), Image.BILINEAR)
    m = Image.fromarray(mask * 255).resize((SIZE, SIZE), Image.NEAREST)
    return img, (np.asarray(m) > 127).astype(np.uint8)


def augment(img: Image.Image, mask: np.ndarray):
    if random.random() < 0.5:
        img = img.transpose(Image.FLIP_LEFT_RIGHT)
        mask = mask[:, ::-1].copy()
    img = ImageEnhance.Brightness(img).enhance(random.uniform(0.7, 1.3))
    img = ImageEnhance.Contrast(img).enhance(random.uniform(0.7, 1.3))
    img = ImageEnhance.Color(img).enhance(random.uniform(0.8, 1.2))
    return img, mask


class SampleList:
    """splits.json 의 항목: {"img": 경로, "mask": 경로 또는 null, "kind": "real"|"synth", "group": 메타}."""

    def __init__(self, items, train: bool):
        self.items = items
        self.train = train

    def __len__(self):
        return len(self.items)

    def __getitem__(self, i):
        it = self.items[i]
        img = Image.open(it["img"]).convert("RGB")
        if it["kind"] == "synth" and it.get("linear", False):
            img = linear_to_srgb_img(img)
        if it["mask"] is None:
            mask = np.zeros((img.size[1], img.size[0]), np.uint8)
        elif it["kind"] == "real":
            mask = load_real_mask(it["mask"])
        else:
            mask = load_synth_mask(it["mask"])
        if self.train and random.random() < 0.5:
            img, mask = random_crop(img, mask)
        img, mask = resize_pair(img, mask)
        if self.train:
            img, mask = augment(img, mask)
        return to_tensor_input(img), mask.astype(np.int64)


# ---------- 지표 ----------
class SegMetrics:
    """이미지별 IoU 평균(mIoU, 미탐지=0), 픽셀 합산 precision/recall/F1, 탐지율, 빈 장면 오탐률."""

    def __init__(self):
        self.ious, self.detect, self.empty_fp = [], [], []
        self.tp = self.fp = self.fn = 0
        self.rows = []

    def add(self, pred: np.ndarray, gt: np.ndarray, name: str = "", group: str = ""):
        pred = pred.astype(bool)
        gt = gt.astype(bool)
        tp = int((pred & gt).sum())
        fp = int((pred & ~gt).sum())
        fn = int((~pred & gt).sum())
        if gt.any():
            union = tp + fp + fn
            iou = tp / union if union else 0.0
            self.ious.append(iou)
            self.detect.append(bool(pred.any()))
            self.tp += tp
            self.fp += fp
            self.fn += fn
            self.rows.append({"name": name, "group": group, "has_liquid": 1, "iou": round(iou, 4),
                              "pred_px": int(pred.sum()), "gt_px": int(gt.sum())})
        else:
            self.empty_fp.append(bool(pred.any()))
            self.rows.append({"name": name, "group": group, "has_liquid": 0, "iou": "",
                              "pred_px": int(pred.sum()), "gt_px": 0})

    def summary(self):
        p = self.tp / (self.tp + self.fp) if self.tp + self.fp else 0.0
        r = self.tp / (self.tp + self.fn) if self.tp + self.fn else 0.0
        f1 = 2 * p * r / (p + r) if p + r else 0.0
        return {
            "n_liquid": len(self.ious),
            "mIoU": float(np.mean(self.ious)) if self.ious else 0.0,
            "precision": p,
            "recall": r,
            "F1": f1,
            "detect_rate": float(np.mean(self.detect)) if self.detect else 0.0,
            "iou_ge_0.5": float(np.mean([v >= 0.5 for v in self.ious])) if self.ious else 0.0,
            "n_empty": len(self.empty_fp),
            "empty_fp_rate": float(np.mean(self.empty_fp)) if self.empty_fp else 0.0,
        }

    def write_rows(self, path):
        if not self.rows:
            return
        with open(path, "w", newline="", encoding="utf-8") as f:
            w = csv.DictWriter(f, fieldnames=list(self.rows[0].keys()))
            w.writeheader()
            w.writerows(self.rows)


def load_splits(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def ensure_dir(p):
    os.makedirs(p, exist_ok=True)
    return p
