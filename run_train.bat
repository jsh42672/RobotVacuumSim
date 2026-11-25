@echo off
chcp 65001 >nul
setlocal
set "PROJ=%~dp0"
if "%PROJ:~-1%"=="\" set "PROJ=%PROJ:~0,-1%"
cd /d "%PROJ%"

set "ENVDIR=%USERPROFILE%\anaconda3\envs\liquidseg"
set "PY=%ENVDIR%\python.exe"
set "PATH=%ENVDIR%;%ENVDIR%\Library\bin;%ENVDIR%\Scripts;%PATH%"
set "PYTHONUTF8=1"
set "PYTHONUNBUFFERED=1"
set "HF_HUB_OFFLINE=1"
set "RUNS=ml\runs"
set "ONNX=Assets\MLModels\ONNX"
set "LOG=%RUNS%\train_log.txt"
set "DONE=%RUNS%\train_done.txt"
set "ITERS=8000"
set /a FAILS=0
set "FAILLIST="

if not exist "%PY%" (
    echo [오류] conda env liquidseg 가 없습니다: %PY%
    pause
    exit /b 1
)
if not exist "%RUNS%" mkdir "%RUNS%"
if exist "%DONE%" move /y "%DONE%" "%RUNS%\train_done_prev.txt" >nul

echo [안내] 진행: %LOG%   끝나면: %DONE%
echo        GPU 를 쓰는 게임·Unity 를 닫고 실행하세요. 창을 닫으면 중단됩니다.
echo.>>"%LOG%"
echo ==== run_train 시작 %date% %time% ====>>"%LOG%"

call :start "1 학습 A (실사만)"
"%PY%" ml\train.py --splits ml\splits.json --use real --iters %ITERS% --bs 8 --seed 42 --out "%RUNS%\A_real" >>"%LOG%" 2>&1
call :result "1 학습 A"

call :start "2 학습 B (실사+합성 0.5)"
"%PY%" ml\train.py --splits ml\splits.json --use real,synth --synth-weight 0.5 --iters %ITERS% --bs 8 --seed 42 --out "%RUNS%\B_real_synth" >>"%LOG%" 2>&1
call :result "2 학습 B"

call :start "3 export A"
"%PY%" ml\export_onnx.py --ckpt "%RUNS%\A_real\best.pt" --out "%ONNX%\segformer_b0_liquid_A.onnx" >>"%LOG%" 2>&1
call :result "3 export A"

call :start "3 export B"
"%PY%" ml\export_onnx.py --ckpt "%RUNS%\B_real_synth\best.pt" --out "%ONNX%\segformer_b0_liquid_B.onnx" >>"%LOG%" 2>&1
call :result "3 export B"

call :start "4 평가 (team, A, B)"
"%PY%" ml\evaluate.py --splits ml\splits.json --out "%RUNS%\eval" --summary "%RUNS%\summary.md" --model "team=Assets\MLModels\segformer_onnx\segformer_b0_liquid.onnx" --model "A=%ONNX%\segformer_b0_liquid_A.onnx" --model "B=%ONNX%\segformer_b0_liquid_B.onnx" >>"%LOG%" 2>&1
call :result "4 평가"

echo ==== run_train 끝 %date% %time%  실패 %FAILS% ====>>"%LOG%"
echo done %date% %time%  실패 %FAILS%건 %FAILLIST%>"%DONE%"
echo.
type "%DONE%"
if exist "%RUNS%\summary.md" type "%RUNS%\summary.md"
if not defined RUN_TRAIN_NOPAUSE pause
endlocal
exit /b 0

:start
echo [%time%] 시작: %~1
echo.>>"%LOG%"
echo ---- 시작: %~1  %date% %time% ---->>"%LOG%"
exit /b 0

:result
set "RC=%errorlevel%"
if "%RC%"=="0" (
    echo [%time%] 성공: %~1
    echo ---- 성공: %~1  %date% %time% ---->>"%LOG%"
) else (
    echo [%time%] 실패: %~1  종료 코드 %RC%
    echo ---- 실패: %~1  종료 코드 %RC%  %date% %time% ---->>"%LOG%"
    set /a FAILS+=1
    call set "FAILLIST=%%FAILLIST%% [%~1]"
)
exit /b 0
