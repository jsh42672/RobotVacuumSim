@echo off
chcp 65001 >nul
setlocal EnableDelayedExpansion
rem S1 seed repeat: A / B / C3 x seed 7, 123 train -> export(best,last) -> eval, seed 42 reuses existing checkpoints.
rem   run_seeds.bat         full run (8000 iters) -> ml\runs\seeds
rem   run_seeds.bat smoke   flow test (20 iters, 2 images per set) -> ml\runs\seeds_smoke
set "PROJ=%~dp0"
if "%PROJ:~-1%"=="\" set "PROJ=%PROJ:~0,-1%"
cd /d "%PROJ%"

set "ENVDIR=%USERPROFILE%\anaconda3\envs\liquidseg"
set "PY=%ENVDIR%\python.exe"
set "PATH=%ENVDIR%;%ENVDIR%\Library\bin;%ENVDIR%\Scripts;%PATH%"
set "PYTHONUTF8=1"
set "PYTHONUNBUFFERED=1"
set "HF_HUB_OFFLINE=1"

if /i "%~1"=="smoke" (
    set "ROOT=ml\runs\seeds_smoke"
    set "ITERS=20"
    set "LIMIT=2"
    set "SEEDS=7"
) else (
    set "ROOT=ml\runs\seeds"
    set "ITERS=8000"
    set "LIMIT=0"
    set "SEEDS=7 123"
)
set "LOG=%ROOT%\log.txt"
set "DONE=%ROOT%\done.txt"
set "SETS=real_val,v4_flat_water,v4_flat_cola,v4_meta_water,v4_meta_cola,v4_empty,neg_mirror,neg_plastic_bag,neg_clear_sheet,neg_glass_plate,neg_steel_tray,neg_sticker,neg_light_patch,neg_dry_stain,clutter_seen_object,clutter_seen_combined,clutter_unseen_object,clutter_unseen_combined,unity_flat_water,unity_flat_cola,unity_meta_water,unity_meta_cola,unity_empty"
set "EVALSPLITS=ml\runs\splits_c3.json"
set /a FAILS=0
set "FAILLIST="

if not exist "%PY%" ( echo [error] conda env liquidseg missing: %PY% & exit /b 1 )
if not exist "%ROOT%" mkdir "%ROOT%"
if exist "%DONE%" move /y "%DONE%" "%ROOT%\done_prev.txt" >nul
echo [info] log %LOG%   done marker %DONE%
echo.>>"%LOG%"
echo ==== run_seeds start %date% %time% iters=%ITERS% ====>>"%LOG%"

for %%S in (%SEEDS%) do (
    call :train A %%S "--splits ml\splits.json --use real"
    call :train B %%S "--splits ml\splits.json --use real,synth --synth-weight 0.5"
    call :train C3 %%S "--splits ml\runs\splits_c3.json --use real,synth --synth-key synth_train_c3 --synth-weight 0.5 --meta-weight 0.15"
)

rem seed 42 = original checkpoints (not retrained)
call :reuse A ml\runs\A_real
call :reuse B ml\runs\B_real_synth
call :reuse C3 ml\runs\C3

for %%M in (A B C3) do (
    for %%S in (42 %SEEDS%) do call :evalone %%M %%S
)

call :step "summary"
"%PY%" ml\seeds_summary.py --root "%ROOT%" >>"%LOG%" 2>&1
call :result "summary"

echo ==== run_seeds end %date% %time% fails %FAILS% ====>>"%LOG%"
echo done %date% %time%  fails %FAILS% %FAILLIST%>"%DONE%"
type "%DONE%"
endlocal
exit /b 0

:train
set "OUT=%ROOT%\%1_s%2"
call :step "train %1 seed %2"
"%PY%" ml\train.py %~3 --iters %ITERS% --bs 8 --seed %2 --out "%OUT%" >>"%LOG%" 2>&1
call :result "train %1 seed %2"
call :export %1 %2 "%OUT%"
exit /b 0

:reuse
set "OUT=%ROOT%\%1_s42"
if not exist "%OUT%" mkdir "%OUT%"
call :export %1 42 "%~2"
exit /b 0

:export
set "DST=%ROOT%\%1_s%2"
for %%K in (best last) do (
    call :step "export %1 seed %2 %%K"
    "%PY%" ml\export_onnx.py --ckpt "%~3\%%K.pt" --out "%DST%\%%K.onnx" >>"%LOG%" 2>&1
    call :result "export %1 seed %2 %%K"
)
exit /b 0

:evalone
set "DST=%ROOT%\%1_s%2"
call :step "eval %1 seed %2"
"%PY%" ml\evaluate.py --splits "%EVALSPLITS%" --out "%DST%\eval" --summary "%DST%\eval\summary.md" --sets "%SETS%" --limit %LIMIT% --threshold 0.5 --model "best=%DST%\best.onnx" --model "last=%DST%\last.onnx" >>"%LOG%" 2>&1
call :result "eval %1 seed %2"
exit /b 0

:step
echo [%time%] start: %~1
echo ---- start: %~1  %date% %time% ---->>"%LOG%"
exit /b 0

:result
set "RC=%errorlevel%"
if "%RC%"=="0" (
    echo [%time%] ok: %~1
    echo ---- ok: %~1  %date% %time% ---->>"%LOG%"
) else (
    echo [%time%] FAIL: %~1  code %RC%
    echo ---- FAIL: %~1  code %RC%  %date% %time% ---->>"%LOG%"
    set /a FAILS+=1
    set "FAILLIST=!FAILLIST! [%~1]"
)
exit /b 0
