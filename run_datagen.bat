@echo off
chcp 65001 >nul
echo [안내] Unity Editor 를 닫고 실행하세요. batchmode 는 열린 Editor 와 같은 프로젝트를 동시에 열 수 없습니다.
echo        진행: outputs\gen_log_v3.txt   Unity 로그: outputs\unity_gen_v3.log   끝나면 outputs\gen_done_v3.txt
setlocal
set "UNITY=C:\Program Files\Unity\Hub\Editor\6000.4.0f1\Editor\Unity.exe"
set "PROJ=%~dp0"
if "%PROJ:~-1%"=="\" set "PROJ=%PROJ:~0,-1%"
cd /d "%PROJ%"
if not exist outputs mkdir outputs

rem 데이터 생성 v3 (eval_set_v3 → eval_set_v3_neg → train_set_v3). 비정상 종료 시 gen_done_v3.txt 가 생길 때까지 최대 5번 다시 실행 (이어하기)
for /l %%i in (1,1,5) do (
    if exist "outputs\gen_done_v3.txt" goto :done
    echo [%%i/5] %date% %time% Unity 실행
    "%UNITY%" -batchmode -projectPath "%PROJ%" -executeMethod DataGenBatch.RunAllV3 -logFile "outputs\unity_gen_v3.log"
    echo [%%i/5] %date% %time% Unity 종료 코드 %errorlevel%
    if exist "outputs\unity_gen_v3.log" copy /y "outputs\unity_gen_v3.log" "outputs\unity_gen_v3_run%%i.log" >nul
)

:done
if exist "outputs\gen_done_v3.txt" (
    echo 완료: outputs\gen_done_v3.txt
    type "outputs\gen_done_v3.txt"
) else (
    echo 5번 실행했지만 끝나지 않았습니다. outputs\gen_log_v3.txt 와 outputs\unity_gen_v3_run*.log 를 확인하세요.
)
endlocal
