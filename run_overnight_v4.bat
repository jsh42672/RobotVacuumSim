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
set "LOG=%RUNS%\v4_log.txt"
set "DONE=%RUNS%\v4_done.txt"
set "ITERS=8000"
set "SPLITS=ml\splits_v4.json"
set "SPLITS2=ml\splits_v4_c2.json"
set "UNITY=C:\Program Files\Unity\Hub\Editor\6000.4.0f1\Editor\Unity.exe"
set "METHOD=DataGenBatch.RunAllV4"
set "DATA=outputs"
set "GENDONE=outputs\gen_done_v4.txt"
set "GENLOG=outputs\unity_gen_v4"
set "MAXTRY=5"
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
if exist "%DONE%" move /y "%DONE%" "%RUNS%\v4_done_prev.txt" >nul

echo [안내] 진행: %LOG%   끝나면: %DONE%
echo        Unity Editor 와 GPU 를 쓰는 게임을 닫고 실행하세요. 창을 닫으면 중단됩니다.
echo.>>"%LOG%"
echo ==== run_overnight_v4 시작 %date% %time% ====>>"%LOG%"

call :start "1 데이터 생성 v4"
set /a TRY=0
:gen_loop
if exist "%GENDONE%" goto gen_end
if %TRY% geq %MAXTRY% goto gen_end
set /a TRY+=1
echo [%time%] Unity 실행 %TRY%/%MAXTRY%
>>"%LOG%" echo [%time%] Unity 실행 %TRY%/%MAXTRY%
start "" /wait "%UNITY%" -batchmode -projectPath "%PROJ%" -executeMethod %METHOD% -logFile "%GENLOG%.log"
>>"%LOG%" echo [%time%] Unity 종료 코드 %errorlevel%
if exist "%GENLOG%.log" copy /y "%GENLOG%.log" "%GENLOG%_run%TRY%.log" >nul
if not exist "%GENDONE%" timeout /t 20 /nobreak >nul
goto gen_loop
:gen_end
if exist "%GENDONE%" goto gen_ok
rem 다 못 만들었으면 만든 것만이라도 검사해 쓴다
for %%S in (eval_set_v4 eval_set_v4_neg train_set_v4 train_meta_v4) do if exist "%DATA%\%%S\metadata.csv" if not exist "%DATA%\%%S\excluded.csv" "%PY%" tools\datagen_summary.py "%DATA%/%%S" >>"%LOG%" 2>&1
call :setrc 1
goto gen_result
:gen_ok
call :setrc 0
:gen_result
call :result "1 데이터 생성 v4"

call :start "2 분할 C_v4"
"%PY%" ml\prepare_splits.py --real ExternalDatasets/train --split-from ml/splits.json --synth-train "%DATA%/train_set_v4" --eval-set outputs/eval_set_v2 --eval-v4 "%DATA%/eval_set_v4" --eval-neg "%DATA%/eval_set_v4_neg" --out "%SPLITS%" >>"%LOG%" 2>&1
call :result "2 분할 C_v4"

call :start "2 분할 C2_v4"
"%PY%" ml\prepare_splits.py --real ExternalDatasets/train --split-from ml/splits.json --synth-train "%DATA%/train_set_v4" --eval-set outputs/eval_set_v2 --eval-v4 "%DATA%/eval_set_v4" --eval-neg "%DATA%/eval_set_v4_neg" --synth-meta "%DATA%/train_meta_v4" --out "%SPLITS2%" >>"%LOG%" 2>&1
call :result "2 분할 C2_v4"

call :start "3 학습 C_v4"
"%PY%" ml\train.py --splits "%SPLITS%" --use real,synth --synth-key synth_train --synth-weight 0.5 --iters %ITERS% --bs 8 --seed 42 --out "%RUNS%\C_v4" >>"%LOG%" 2>&1
call :result "3 학습 C_v4"

call :start "3 학습 C2_v4"
"%PY%" ml\train.py --splits "%SPLITS2%" --use real,synth --synth-key synth_train_c2 --synth-weight 0.5 --meta-weight 0.15 --iters %ITERS% --bs 8 --seed 42 --out "%RUNS%\C2_v4" >>"%LOG%" 2>&1
call :result "3 학습 C2_v4"

call :start "4 export C_v4 best"
"%PY%" ml\export_onnx.py --ckpt "%RUNS%\C_v4\best.pt" --out "%ONNX%\segformer_b0_liquid_C_v4.onnx" >>"%LOG%" 2>&1
call :result "4 export C_v4 best"

call :start "4 export C_v4 last"
"%PY%" ml\export_onnx.py --ckpt "%RUNS%\C_v4\last.pt" --out "%RUNS%\onnx_last\C_v4_last.onnx" >>"%LOG%" 2>&1
call :result "4 export C_v4 last"

call :start "4 export C2_v4 best"
"%PY%" ml\export_onnx.py --ckpt "%RUNS%\C2_v4\best.pt" --out "%ONNX%\segformer_b0_liquid_C2_v4.onnx" >>"%LOG%" 2>&1
call :result "4 export C2_v4 best"

call :start "4 export C2_v4 last"
"%PY%" ml\export_onnx.py --ckpt "%RUNS%\C2_v4\last.pt" --out "%RUNS%\onnx_last\C2_v4_last.onnx" >>"%LOG%" 2>&1
call :result "4 export C2_v4 last"

call :start "5 평가 B C_v3 C_v4 C2_v4"
"%PY%" ml\evaluate.py --splits "%SPLITS%" --out "%RUNS%\eval_v4" --summary "%RUNS%\summary_v4.md" %EVALOPT% --model "B=Assets\MLModels\ONNX\segformer_b0_liquid_B.onnx" --model "C_v3=Assets\MLModels\ONNX\segformer_b0_liquid_C.onnx" --model "C_v4=%ONNX%\segformer_b0_liquid_C_v4.onnx" --model "C2_v4=%ONNX%\segformer_b0_liquid_C2_v4.onnx" >>"%LOG%" 2>&1
call :result "5 평가 B C_v3 C_v4 C2_v4"

echo ==== run_overnight_v4 끝 %date% %time%  실패 %FAILS% ====>>"%LOG%"
echo done %date% %time%  실패 %FAILS%건 %FAILLIST%>"%DONE%"
echo.
type "%DONE%"
if exist "%RUNS%\summary_v4.md" type "%RUNS%\summary_v4.md"
if not defined RUN_TRAIN_NOPAUSE pause
endlocal
exit /b 0

:setrc
exit /b %1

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
