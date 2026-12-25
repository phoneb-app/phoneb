@echo off
chcp 65001 >nul
set "EXE_PATH=%~dp0PhoneB.exe"
if not exist "%EXE_PATH%" (
    echo [오류] 같은 폴더에 PhoneB.exe 파일이 없습니다.
    pause
    exit /b 1
)
reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v "PhoneB" /t REG_SZ /d "\"%EXE_PATH%\" --replace" /f >nul
if errorlevel 1 (
    echo [오류] 자동 실행 등록에 실패했습니다.
    pause
    exit /b 1
)
echo.
echo ============================================================
echo  [PhoneB] 윈도우 시작 시 자동 실행 등록 완료!
echo  경로: %EXE_PATH%
echo  (트레이 아이콘 우클릭 메뉴에서도 언제든 ON/OFF 할 수 있습니다)
echo ============================================================
echo.
timeout /t 3 >nul
