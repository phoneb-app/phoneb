# Optional: Expose PhoneB over Tailscale Funnel (works on 5G/LTE + coexists with Unicorn/AdGuard VPN)
# Requires Tailscale installed & signed in on PC.
$ErrorActionPreference = "Stop"

Write-Host "[1/2] Registering Tailscale Funnel /pb -> http://127.0.0.1:3910..."
& tailscale funnel --bg --https=10000 --set-path=/pb http://127.0.0.1:3910
if ($LASTEXITCODE -ne 0) {
    Write-Host "Fallback to default HTTPS port 443 (/pb)..."
    & tailscale funnel --bg --set-path=/pb http://127.0.0.1:3910
}
Write-Host "[2/2] Current Tailscale Funnel status:"
& tailscale funnel status
