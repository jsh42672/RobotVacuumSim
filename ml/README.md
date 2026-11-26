# ml/ — SegFormer 액체 분할 재학습

모든 명령은 프로젝트 루트(`C:\Projects\RobotVacuumSim2`)에서 실행한다.

## 0. 환경 (한 번만)
```
conda create -n liquidseg python=3.11 -y
conda activate liquidseg
pip install torch torchvision --index-url https://download.pytorch.org/whl/cu124
pip install -r ml/requirements.txt
python -c "import torch;print(torch.cuda.is_available())"   # True 여야 함
```

## 1. 데이터 목록 만들기
합성 학습 세트(`outputs/train_set`)는 평가 세트와 **다른 seed** 로 생성한다(Flat_water + Flat_cola + Empty).
새 세트는 sRGB 저장이라 `--synth-linear` / `--eval-linear` 를 쓰지 않는다. `ml/splits.json` 이 있으면 실사 분할은 그대로 재사용한다.
```
python ml/prepare_splits.py --real ExternalDatasets/train --synth-train outputs/train_set --eval-set outputs/eval_set_v2 --out ml/splits.json
```

## 2. 학습 (RTX 4080 기준 각 30~60분)
```
python ml/train.py --splits ml/splits.json --use real --iters 8000 --bs 8 --seed 42 --out ml/runs/A_real
python ml/train.py --splits ml/splits.json --use real,synth --synth-weight 0.5 --iters 8000 --bs 8 --seed 42 --out ml/runs/B_real_synth
```
- 사전학습 인코더 `nvidia/mit-b0` 를 Hugging Face 에서 자동으로 받는다.
- 전체(학습 A·B → export → 평가)는 프로젝트 루트의 `run_train.bat` 하나로 실행한다.
- 200 iter 마다 실사 검증(real_val) 결과가 `log.csv` 에 남고, 가장 좋은 가중치가 `best.pt`.

### 데이터 v3 (모델 C, 비교용 C_noneg)
```
python ml/prepare_splits.py --real ExternalDatasets/train --split-from ml/splits.json --synth-train outputs/train_set_v3 --eval-set outputs/eval_set_v2 --eval-v3 outputs/eval_set_v3 --eval-neg outputs/eval_set_v3_neg --out ml/splits_v3.json
```
전체(학습 C·C_noneg → export → 평가)는 `run_train_v3.bat`. C_noneg 은 합성 목록만 `synth_train_noneg`(헷갈리는 물체가 있는 이미지 제외)로 바꾼 것이다.

데이터 v4(봉투·얼룩·하이라이트 수정 후)는 `run_overnight_v4.bat` 하나로 생성 → 학습(C_v4, C2_v4) → export → 평가까지 실행한다.
C2(C + Metaball 학습 세트 `outputs/train_meta_v3`, 합성 배치의 15%)는 데이터 생성부터 평가까지 `run_overnight_c2.bat` 하나로 실행한다.

## 3. ONNX 내보내기 (Unity Sentis 형식)
```
python ml/export_onnx.py --ckpt ml/runs/A_real/best.pt       --out Assets/MLModels/ONNX/segformer_b0_liquid_A.onnx
python ml/export_onnx.py --ckpt ml/runs/B_real_synth/best.pt --out Assets/MLModels/ONNX/segformer_b0_liquid_B.onnx
```
입력 `pixel_values [1,3,512,512]`(ImageNet 정규화), 출력 `liquid_prob [1,1,512,512]`, opset 18, 가중치 내장.
Unity 설정은 `RobotViewSegFormerUnitySceneConfig_RgbRelaxed` 와 같게(ROI 없음, RGB, ImageNet 정규화, linear→sRGB) 새 config 를 만든다.

## 4. 평가 (같은 기준으로 비교)
```
python ml/evaluate.py --splits ml/splits.json --out ml/runs/eval --summary ml/runs/summary.md ^
  --model team=Assets/MLModels/segformer_onnx/segformer_b0_liquid.onnx ^
  --model A=Assets/MLModels/ONNX/segformer_b0_liquid_A.onnx ^
  --model B=Assets/MLModels/ONNX/segformer_b0_liquid_B.onnx
```
- 원본 출력(임계값 0.5, 후처리 없음) 기준. Unity 안 최종 수치는 EvalReplayRunner 로 따로 측정.
- 주의: 팀 모델(team)은 실사 158장 전체로 학습됐을 수 있어 real_val 수치가 부풀려질 수 있다.

## 전처리 규칙
이미지 전체를 512x512 로 리사이즈(종횡비 무시). 합성 GT 는 R>127, 실사 마스크는 검정이 아닌 픽셀이 액체.
