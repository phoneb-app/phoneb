@echo off
chcp 65001 >nul
echo [PhoneB] Tailscale Funnel 등록 중 (외부 5G/LTE 및 유니콘/AdGuard VPN 공존용)...
echo.
where tailscale >nul 2>&1
if errorlevel 1 (
    echo [오류] Tailscale이 설치되어 있지 않습니다.
    echo https://tailscale.com/download/windows 에서 설치 후 로그인한 뒤 다시 실행해 주세요.
    pause
    exit /b 1
)
echo [1/2] /pb -^> http://127.0.0.1:3910 연결 중...
tailscale funnel --bg --https=10000 --set-path=/pb http://127.0.0.1:3910
if errorlevel 1 (
    echo 443 기본 포트로 재시도 중...
    tailscale funnel --bg --set-path=/pb http://127.0.0.1:3910
)
echo.
echo [2/2] 현재 Tailscale Funnel 상태:
tailscale funnel status
echo.
echo 완료되었습니다. 이제 PhoneB 트레이에서 [QR로 폰 연결]을 열어 스캔하세요!
pause
