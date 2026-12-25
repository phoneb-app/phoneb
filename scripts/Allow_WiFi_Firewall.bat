@echo off
chcp 65001 >nul
echo [PhoneB] 집 Wi-Fi 연결용 Windows 방화벽 규칙 등록 (사설 네트워크 전용, 공용망 차단)
powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process powershell -Verb RunAs -ArgumentList '-NoProfile -ExecutionPolicy Bypass -Command \"Remove-NetFirewallRule -DisplayName ''PhoneB Private WiFi 3910'' -ErrorAction SilentlyContinue; New-NetFirewallRule -DisplayName ''PhoneB Private WiFi 3910'' -Direction Inbound -Action Allow -Protocol TCP -LocalPort 3910 -RemoteAddress LocalSubnet -Profile Private | Out-Null; Write-Host ''완료! 이제 같은 집 Wi-Fi에서 QR 스캔으로 연결할 수 있습니다.'' -ForegroundColor Green; Start-Sleep -Seconds 3\"'"
