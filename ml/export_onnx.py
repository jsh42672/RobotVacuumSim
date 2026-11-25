"""학습한 SegFormer 를 Unity Sentis 용 ONNX 로 내보낸다.

python ml/export_onnx.py --ckpt ml/runs/B_real_synth/best.pt --out Assets/MLModels/ONNX/segformer_b0_liquid_B.onnx

1학기 모델(segformer_b0_liquid_unity_half_pixel.onnx)과 같은 형식:
- 입력  pixel_values [1,3,512,512]  (RGB, ImageNet mean/std 정규화)
- 출력  liquid_prob  [1,1,512,512]  (액체 확률, softmax 후 클래스 1)
- opset 18, Resize 의 coordinate_transformation_mode 를 half_pixel 로 통일(Sentis 호환)
- 가중치를 파일 하나에 포함(.onnx.data 외부 파일 없음)
"""
import argparse

import numpy as np
import onnx
import torch
import torch.nn.functional as F

from train import build_model


class Wrapper(torch.nn.Module):
    def __init__(self, model):
        super().__init__()
        self.model = model

    def forward(self, pixel_values):
        logits = self.model(pixel_values=pixel_values).logits
        logits = F.interpolate(logits, size=pixel_values.shape[-2:], mode="bilinear", align_corners=False)
        return logits.softmax(1)[:, 1:2]


def fix_resize(model_proto):
    n_fixed = 0
    for node in model_proto.graph.node:
        if node.op_type != "Resize":
            continue
        for attr in node.attribute:
            if attr.name == "coordinate_transformation_mode" and attr.s != b"half_pixel":
                attr.s = b"half_pixel"
                n_fixed += 1
    return n_fixed


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--ckpt", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--pretrained", default="nvidia/mit-b0")
    ap.add_argument("--random-init", action="store_true")
    a = ap.parse_args()

    model = build_model(a.pretrained, a.random_init)
    model.load_state_dict(torch.load(a.ckpt, map_location="cpu"))
    w = Wrapper(model).eval()
    x = torch.randn(1, 3, 512, 512)
    with torch.no_grad():
        ref = w(x).numpy()

    tmp = a.out + ".tmp.onnx"
    torch.onnx.export(w, (x,), tmp, input_names=["pixel_values"], output_names=["liquid_prob"],
                      opset_version=18, do_constant_folding=True, dynamo=False)
    m = onnx.load(tmp, load_external_data=True)
    n = fix_resize(m)
    onnx.save_model(m, a.out, save_as_external_data=False)
    onnx.checker.check_model(a.out)
    import os
    os.remove(tmp)
    if os.path.exists(tmp + ".data"):
        os.remove(tmp + ".data")

    import onnxruntime as ort
    sess = ort.InferenceSession(a.out, providers=["CPUExecutionProvider"])
    out = sess.run(["liquid_prob"], {"pixel_values": x.numpy()})[0]
    diff = float(np.abs(out - ref).max())
    ops = sorted({nd.op_type for nd in m.graph.node})
    print(f"saved {a.out}  resize_fixed={n}  max|onnx-torch|={diff:.2e}  output={out.shape}")
    print("ops:", ", ".join(ops))
    if diff > 1e-3:
        raise SystemExit("ONNX 출력이 PyTorch 와 다릅니다. 확인 필요.")


if __name__ == "__main__":
    main()
