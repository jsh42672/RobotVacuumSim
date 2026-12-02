# 실행 방법

로봇 청소기 카메라로 바닥의 액체(물·콜라)를 찾는 시뮬레이터다. 기본 모델은 SegFormer-b0 C5c이다.

## 요구 사양

- Windows 10/11 64비트
- DirectX 12를 지원하는 GPU. 추론은 Unity Sentis의 GPU Compute를 쓴다.
- 메모리는 16GB를 권장한다. 반복 테스트는 여유 메모리가 2.5GB 아래로 내려가면 기다린다.
- Editor로 실행하려면 Unity 6000.4.0f1(Unity 6.4)이 필요하다. URP, Sentis, AI Navigation 패키지는 프로젝트를 열면 함께 설치된다.

## Editor에서 실행

1. Unity Hub에서 이 폴더를 6000.4.0f1로 연다.
2. `Assets/Scenes/MainScene.unity`를 연다.
3. Game 뷰 해상도를 1920×1080(또는 16:9)으로 맞추고 Play를 누른다.
4. 실행 설정 화면에서 방 크기, 바닥, 액체, 조명, 모델을 고르고 **시뮬레이션 시작**을 누른다.

### 모델 선택

- 기본 모델은 **C5c**다(최종 모델, 어두운 합성 데이터와 어두운 음성 장면 보강). **추론 모델** 칩에서 이전 모델 **C3**, 비교용 **C5b**, C2_v4, B, DeepLabV3+, 팀 모델을 고를 수 있다.
- C5c는 어두운 방에서 C3보다 오탐 확정이 적지만, 밝은 방의 마스크 정확도(IoU)는 C3보다 조금 낮다. C5b는 사전 채택 기준(어두운 헷갈리는 물체 오탐)을 통과하지 못한 비교용 모델이다.

### 로봇 라이트(조도 센서)

- 로봇 라이트는 조도 센서로 자동으로 켜지고 꺼진다. 로봇 위치의 추정 조도가 50 lx 미만이면 켜고 80 lx를 넘으면 끄며, 주행 중 1초마다 다시 잰다.
- 그래서 밝음·매우 밝음에서는 보통 꺼지고 어두움·매우 어두움에서는 켜진다. 회차별 상태는 `runs.csv`의 `robot_light`·`light_lux` 열에 남는다.

## 빌드 exe 실행

- `Builds/RobotVacuumSim_v2/RobotVacuumSim.exe`를 실행한다. 폴더째 옮겨야 한다. `RobotVacuumSim_Data` 등이 exe 옆에 있어야 한다.
- 빌드 폴더는 git에 올리지 않는다. 다시 만들려면 Editor에서 **File → Build Profiles → Windows → Build**를 누르고 같은 폴더를 고른다.

## 반복 테스트

1. 실행 설정의 **실행 방식**에서 **반복**을 고른다.
2. 반복 설정 줄에서 회차 수, 시작 시드, 배속(1~4배), 시간 제한을 정한다. 필요하면 방 무작위, 헷갈리는 물체(거울·비닐 등) 최대 개수, 바닥 잡동사니 개수도 정한다.
3. **시뮬레이션 시작**을 누른다. 회차마다 방이 새로 만들어지고, 로봇이 순회를 마치거나 시간 제한에 걸리면 다음 회차로 넘어간다.
4. 모든 회차가 끝나면 **반복 실행 결과** 화면이 열린다. 회차별 결과와 물체별 오탐 탭이 있다. **CSV 저장**과 **로그 저장**은 결과 폴더에 파일을 다시 쓴다.

- 같은 시드는 같은 방, 같은 액체·물체 배치를 만든다. 모델끼리 비교할 때는 시드를 고정한다.
- 주행 중 **일시정지**와 **설정**(중단)을 쓸 수 있다. 중단해도 끝난 회차는 저장된다.

## 결과 파일 위치

- Editor: `outputs/runs/<날짜_시각>/`
- 빌드: `%USERPROFILE%\AppData\LocalLow\DefaultCompany\RobotVacuumSim\runs\<날짜_시각>\`

| 파일 | 내용 |
|---|---|
| `runs.csv` | 회차마다 한 줄. 시드, 방, IoU, 감지율, 오탐률, 순회율, FPS, 추론 지연, 종료 이유 등 |
| `summary.md` | 전체 평균 ± 표준편차 요약 |
| `objects.csv` | 물체(헷갈리는 물체·잡동사니·가구)별 오탐 기록 |
| `conditions.csv` | 회차별 방·바닥·액체·물체 배치 |
| `config.json` | 실행 설정(모델, 조명, 배속, 시간 제한 등) |

## 모델 교체

1. 새 모델을 ONNX로 내보낸다. 학습 체크포인트는 `ml/export_onnx.py --ckpt <best.pt> --out <이름>.onnx`로 변환한다. 입력은 1×3×512×512 RGB(0~1), 출력은 2클래스(배경·액체) 로짓이어야 한다.
2. ONNX 파일을 `Assets/MLModels/ONNX/`에 넣는다.
3. `Assets/ScriptableObjects/Inference/RobotViewSegFormerUnitySceneConfig_C5c.asset`을 복제해 이름을 바꾸고, **Model Asset**에 새 ONNX를 지정한다. 임계값(기본 0.50)도 여기서 바꾼다.
4. MainScene의 `RobotViewSegmentationSentisDetector`에서 **Model Slots**에 슬롯을 하나 추가하고, 라벨과 3에서 만든 설정을 넣는다. 실행 설정의 **추론 모델** 칩에 그 라벨이 나타난다.
5. 기본 모델을 바꾸려면 **Active Slot Index**를 그 슬롯 번호로 바꾸고, 칩의 "(기본)" 표시는 `SetupPanelUI.DefaultModelLabel`을 그 라벨로 바꾼다.

## 에셋 출처 요약

자세한 내용은 `outputs/report/asset_sources.md`에 있다.

- **로봇 청소기 모델:** "Robot Vacuum Cleaner" by GeniusPilot2016 (Sketchfab), CC BY 4.0. 저작자 표시가 필요하다.
- **바닥·벽 텍스처, 가구, 비닐봉지, 바닥 잡동사니 11종:** Poly Haven, CC0
- **금속 결·테이프 텍스처:** ambientCG, CC0
- **액체 텍스처 2장:** 3dtextures.me, CC0
- **글꼴:**
  - Pretendard 1.3.9: SIL OFL 1.1, `OFL.txt`를 같은 폴더에 함께 배포
  - LiberationSans: SIL OFL 1.1
- **직접 제작:** 거울·시트·유리판·쟁반·스티커 형상, 책장·골판지 상자·수납함(Cube 조합), 액체 메시와 마스크
- **고운 화강암 바닥:** 출처의 사용 허락을 확인하지 못했다. 그래서 장면에서는 Poly Haven `granite_tile`로 바꿨다. 다만 기존 합성 학습 데이터에는 이 바닥이 들어 있다.
