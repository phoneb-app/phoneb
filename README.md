# PhoneB — Windows ↔ Android 초경량 연속성 브리지

> **공식 다운로드 & 3분 설치 가이드:** [https://phoneb-app.github.io/phoneb/](https://phoneb-app.github.io/phoneb/)

## 주요 기능
- **한국형 인증번호(OTP) 자동입력:** SMS · 카카오 알림톡 · PASS · 토스 · 은행 OTP 정밀 파싱 + 크롬/웨일 자동입력(6칸 분리 박스 지원) + 20초 뒤 이전 클립보드 안전 복구
- **Android 15/16 완벽 대응:** `RECEIVE_SMS`로 OS 알림 마스킹 우회, `specialUse` 백그라운드 상시 유지, 삼성 One UI 피싱 오탐 방지(무드로퍼 R8 4.4MB 경량 APK)
- **싱글·듀얼 모니터 완벽 대응 & 6종 네이티브 UI 테마 · 빠른 답장:** `WS_EX_NOACTIVATE` 무포커스 Windows 11 둥근 카드, 문자·메신저 `[답장]` 버튼(한글 IME 미니 답장창 → 전송 후 원래 창 포커스 자동 복귀), 모니터 1대 전체화면 게임·영상 중 일반 알림 자동 억제(OTP·전화 유지), 4개 모서리 위치 선택, HiDPI(125~200%) 자동 스케일링, 6종 테마 + 카카오톡 일반 알림 기본 숨김(알림톡 OTP만 통과)
- **양방향 고화질(20MB)·다중 사진 전송:** 폰 공유 → PC 다운로드 폴더+썸네일 팝업+클립보드 자동복사 / PC `Win+Shift+S`·`Ctrl+C` + `Ctrl+Alt+B`(트레이에서 단축키 자유 변경·끄기 가능) → 폰 갤러리 `PhoneB` 앨범 저장
- **초경량 Zero-Idle:** 순수 C# (.NET Framework 4.x) 단일 `.exe` — 유휴 CPU `0.0%`, RAM `~25 MB`, GPU/VRAM `0 MB`
- **보안:** `0.0.0.0` 및 공인 IP 바인딩 금지, 60초 1회용 QR 페어링, 256-bit Bearer + HMAC-SHA256, 집 Wi-Fi 직결 및 Tailscale Funnel TLS 지원
- **자동 업데이트:** GitHub Releases 연동 (PC 1클릭 자동 업데이트 · Android 새 버전 배너 알림)

## 개발자 빌드 방법
- PC: `powershell -ExecutionPolicy Bypass -File pc-app\build.ps1`
- Android: `powershell -ExecutionPolicy Bypass -File android-app\build_apk.ps1`
- 원클릭 GitHub 릴리즈 배포: `powershell -ExecutionPolicy Bypass -File release_github.ps1 -Version "1.0.1" -Notes "변경사항"`
