@echo off
chcp 65001 >nul
echo [안내] Unity Editor 를 닫고 실행하세요. batchmode 는 열린 Editor 와 같은 프로젝트를 동시에 열 수 없습니다.
echo        v3 테스트 작업마다 5장: outputs\gen_test_v3   Unity 로그: outputs\unity_gen_test_v3.log
setlocal
set "UNITY=C:\Program Files\Unity\Hub\Editor\6000.4.0f1\Editor\Unity.exe"
set "PROJ=%~dp0"
if "%PROJ:~-1%"=="\" set "PROJ=%PROJ:~0,-1%"
cd /d "%PROJ%"
if not exist outputs mkdir outputs
for /l %%i in (1,1,5) do (
    if exist "outputs\gen_test_v3\gen_done.txt" goto :done
    echo [%%i/5] %date% %time% Unity 실행
    "%UNITY%" -batchmode -projectPath "%PROJ%" -executeMethod DataGenBatch.RunTestV3 -logFile "outputs\unity_gen_test_v3.log"
    echo [%%i/5] %date% %time% Unity 종료 코드 %errorlevel%
)
:done
if exist "outputs\gen_test_v3\gen_done.txt" (type "outputs\gen_test_v3\gen_done.txt") else (echo 테스트가 끝나지 않았습니다. outputs\unity_gen_test_v3.log 확인)
endlocal
