@echo off
chcp 65001 >nul
rem R4 (light B): v4 와 같은 시드·포즈에서 어두운 샘플만 V5 카메라 모델로 다시 렌더 (eval_set_v5dark2 → eval_set_v5dark2_neg → train_set_v5dark2 → train_meta_v5dark2)
rem 사용: run_datagen_v5dark2.bat        본실행 (outputs\gen_done_v5dark2.txt)
rem       run_datagen_v5dark2.bat test   20장 흐름 테스트 (outputs\gen_test_v5dark2\gen_done.txt)
echo [안내] Unity Editor 를 닫고 실행하세요. batchmode 는 열린 Editor 와 같은 프로젝트를 동시에 열 수 없습니다.
setlocal EnableDelayedExpansion
set "UNITY=C:\Program Files\Unity\Hub\Editor\6000.4.0f1\Editor\Unity.exe"
set "PROJ=%~dp0"
if "%PROJ:~-1%"=="\" set "PROJ=%PROJ:~0,-1%"
cd /d "%PROJ%"
if not exist outputs mkdir outputs

if /i "%~1"=="test" (
    set "METHOD=DataGenBatch.RunTestV5Dark2"
    set "DONE=outputs\gen_test_v5dark2\gen_done.txt"
    set "ULOG=outputs\unity_gen_test_v5dark2"
    if not exist "outputs\gen_test_v5dark2" mkdir "outputs\gen_test_v5dark2"
) else (
    set "METHOD=DataGenBatch.RunAllV5Dark2"
    set "DONE=outputs\gen_done_v5dark2.txt"
    set "ULOG=outputs\unity_gen_v5dark2"
)
echo        진행: %METHOD%   끝나면: %DONE%

rem 괄호 안 시각·종료 코드는 지연 확장(!time!)으로 찍는다(%time% 은 블록을 읽을 때 한 번만 확장됨)
rem 비정상 종료 시 done 파일이 생길 때까지 최대 5번 다시 실행 (이어하기)
for /l %%i in (1,1,5) do (
    if exist "%DONE%" goto :done
    echo [%%i/5] !date! !time! Unity 실행
    "%UNITY%" -batchmode -projectPath "%PROJ%" -executeMethod %METHOD% -logFile "%ULOG%.log"
    echo [%%i/5] !date! !time! Unity 종료 코드 !errorlevel!
    if exist "%ULOG%.log" copy /y "%ULOG%.log" "%ULOG%_run%%i.log" >nul
)

:done
if exist "%DONE%" (
    echo 완료: %DONE%
    type "%DONE%"
) else (
    echo 5번 실행했지만 끝나지 않았습니다. 진행 로그와 %ULOG%_run*.log 를 확인하세요.
)
endlocal
