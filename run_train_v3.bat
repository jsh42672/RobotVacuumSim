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
set "LOG=%RUNS%\train_v3_log.txt"
set "DONE=%RUNS%\train_v3_done.txt"
set "ITERS=8000"
set "SPLITS=ml\splits_v3.json"
set "EVALOPT="
set /a FAILS=0
set "FAILLIST="

if not exist "%PY%" (
    echo [오류] conda env liquidseg 가 없습니다: %PY%
    pause
    exit /b 1
)
if not exist "%RUNS%" mkdir "%RUNS%"
if not exist "%RUNS%\onnx_last" mkdir "%RUNS%\onnx_last"
if not exist "%RUNS%\onnx_v3" mkdir "%RUNS%\onnx_v3"
if exist "%DONE%" move /y "%DONE%" "%RUNS%\train_v3_done_prev.txt" >nul

echo [안내] 진행: %LOG%   끝나면: %DONE%
echo        GPU 를 쓰는 게임·Unity 를 닫고 실행하세요. 창을 닫으면 중단됩니다.
echo.>>"%LOG%"
echo ==== run_train_v3 시작 %date% %time% ====>>"%LOG%"

call :start "1 학습 C - 실사+v3 전체"
"%PY%" ml\train.py --splits %SPLITS% --use real,synth --synth-key synth_train --synth-weight 0.5 --iters %ITERS% --bs 8 --seed 42 --out "%RUNS%\C" >>"%LOG%" 2>&1
call :result "1 학습 C - 실사+v3 전체"

call :start "2 학습 C_noneg - 실사+v3 물체 뺌"
"%PY%" ml\train.py --splits %SPLITS% --use real,synth --synth-key synth_train_noneg --synth-weight 0.5 --iters %ITERS% --bs 8 --seed 42 --out "%RUNS%\C_noneg" >>"%LOG%" 2>&1
call :result "2 학습 C_noneg - 실사+v3 물체 뺌"

call :start "3 export C best"
"%PY%" ml\export_onnx.py --ckpt "%RUNS%\C\best.pt" --out "%ONNX%\segformer_b0_liquid_C.onnx" >>"%LOG%" 2>&1
call :result "3 export C best"

call :start "3 export C last"
"%PY%" ml\export_onnx.py --ckpt "%RUNS%\C\last.pt" --out "%RUNS%\onnx_last\C_last.onnx" >>"%LOG%" 2>&1
call :result "3 export C last"

call :start "3 export C_noneg best"
"%PY%" ml\export_onnx.py --ckpt "%RUNS%\C_noneg\best.pt" --out "%RUNS%\onnx_v3\segformer_b0_liquid_C_noneg.onnx" >>"%LOG%" 2>&1
call :result "3 export C_noneg best"

call :start "3 export C_noneg last"
"%PY%" ml\export_onnx.py --ckpt "%RUNS%\C_noneg\last.pt" --out "%RUNS%\onnx_last\C_noneg_last.onnx" >>"%LOG%" 2>&1
call :result "3 export C_noneg last"

call :start "4 평가 team A B C C_noneg"
"%PY%" ml\evaluate.py --splits %SPLITS% --out "%RUNS%\eval_v3" --summary "%RUNS%\summary_v3.md" %EVALOPT% --model "team=Assets\MLModels\segformer_onnx\segformer_b0_liquid.onnx" --model "A=Assets\MLModels\ONNX\segformer_b0_liquid_A.onnx" --model "B=Assets\MLModels\ONNX\segformer_b0_liquid_B.onnx" --model "C=%ONNX%\segformer_b0_liquid_C.onnx" --model "C_noneg=%RUNS%\onnx_v3\segformer_b0_liquid_C_noneg.onnx" >>"%LOG%" 2>&1
call :result "4 평가 team A B C C_noneg"

echo ==== run_train_v3 끝 %date% %time%  실패 %FAILS% ====>>"%LOG%"
echo done %date% %time%  실패 %FAILS%건 %FAILLIST%>"%DONE%"
echo.
type "%DONE%"
if exist "%RUNS%\summary_v3.md" type "%RUNS%\summary_v3.md"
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
