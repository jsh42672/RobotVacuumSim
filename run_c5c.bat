@echo off
chcp 65001 >nul
setlocal EnableDelayedExpansion
rem R5 C5c seed repeat: C5c x seed 42, 7, 123 train (C3 recipe, synth = C5b + train_neg_v5dark3 negatives) -> export(best,last). Eval is ml\eval_c5.py.
rem   run_c5c.bat         full run (8000 iters) -> ml\runs\seeds\C5c_s<seed>
rem   run_c5c.bat seed 123  one seed only (8000 iters)
rem   run_c5c.bat smoke   flow test (20 iters, seed 7) -> ml\runs\seeds_smoke\C5c_s7
set "PROJ=%~dp0"
if "%PROJ:~-1%"=="\" set "PROJ=%PROJ:~0,-1%"
cd /d "%PROJ%"
set "ENVDIR=%USERPROFILE%\anaconda3\envs\liquidseg"
set "PY=%ENVDIR%\python.exe"
set "PATH=%ENVDIR%;%ENVDIR%\Library\bin;%ENVDIR%\Scripts;%PATH%"
set "PYTHONUTF8=1"
set "PYTHONUNBUFFERED=1"
set "HF_HUB_OFFLINE=1"
if /i "%~1"=="seed" (
    set "ROOT=ml\runs\seeds"
    set "ITERS=8000"
    set "SEEDS=%~2"
    goto :cfgdone
)
if /i "%~1"=="smoke" (
    set "ROOT=ml\runs\seeds_smoke"
    set "ITERS=20"
    set "SEEDS=7"
) else (
    set "ROOT=ml\runs\seeds"
    set "ITERS=8000"
    set "SEEDS=42 7 123"
)
:cfgdone
set "LOG=%ROOT%\c5c_log.txt"
set "DONE=%ROOT%\c5c_done.txt"
set /a FAILS=0
set "FAILLIST="
if not exist "%PY%" ( echo [error] conda env liquidseg missing: %PY% & exit /b 1 )
if not exist "%ROOT%" mkdir "%ROOT%"
if exist "%DONE%" move /y "%DONE%" "%ROOT%\c5c_done_prev.txt" >nul
echo ==== run_c5c start !date! !time! iters=%ITERS% ====>>"%LOG%"
for %%S in (%SEEDS%) do call :train C5c %%S "--splits ml\runs\splits_c5c.json --use real,synth --synth-key synth_train_c5c --synth-weight 0.5 --meta-weight 0.15"
echo ==== run_c5c end !date! !time! fails !FAILS! ====>>"%LOG%"
echo done !date! !time!  fails !FAILS! !FAILLIST!>"%DONE%"
type "%DONE%"
endlocal
exit /b 0

:train
set "OUT=%ROOT%\%1_s%2"
call :step "train %1 seed %2"
"%PY%" ml\train.py %~3 --iters %ITERS% --bs 8 --seed %2 --out "%OUT%" >>"%LOG%" 2>&1
call :result "train %1 seed %2"
for %%K in (best last) do (
    call :step "export %1 seed %2 %%K"
    "%PY%" ml\export_onnx.py --ckpt "%OUT%\%%K.pt" --out "%OUT%\%%K.onnx" >>"%LOG%" 2>&1
    call :result "export %1 seed %2 %%K"
)
exit /b 0

:step
echo [!time!] start: %~1
echo ---- start: %~1  !date! !time! ---->>"%LOG%"
exit /b 0

:result
set "RC=%errorlevel%"
if "%RC%"=="0" (
    echo [!time!] ok: %~1
    echo ---- ok: %~1  !date! !time! ---->>"%LOG%"
) else (
    echo [!time!] FAIL: %~1  code %RC%
    echo ---- FAIL: %~1  code %RC%  !date! !time! ---->>"%LOG%"
    set /a FAILS+=1
    set "FAILLIST=!FAILLIST! [%~1]"
)
exit /b 0
