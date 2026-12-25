param(
    [string]$OutPath = ""
)

$ErrorActionPreference = "Stop"

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$rootDir = Split-Path -Parent $PSScriptRoot
$isDefaultOut = [string]::IsNullOrWhiteSpace($OutPath)
$outExe = if ($isDefaultOut) { Join-Path $rootDir "PhoneB.exe" } else { $OutPath }
$icoPath = Join-Path $PSScriptRoot "app.ico"

if ($isDefaultOut) {
    $running = Get-Process -Name "PhoneB" -ErrorAction SilentlyContinue
    if ($running) {
        $running | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 350
    }
}

# Generate crisp 64x64 PhoneB app.ico
Add-Type -AssemblyName System.Drawing
$size = 64
$bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.Clear([System.Drawing.Color]::Transparent)

$bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(15, 23, 42))
$pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(56, 189, 248), 4.0)
$g.FillRectangle($bgBrush, 14, 6, 36, 52)
$g.DrawRectangle($pen, 14, 6, 36, 52)
$dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(16, 185, 129))
$g.FillEllipse($dotBrush, 24, 22, 16, 16)
$barBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(148, 163, 184))
$g.FillRectangle($barBrush, 26, 48, 12, 3)

$ms = New-Object System.IO.MemoryStream
$bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
$pngBytes = $ms.ToArray()
$ms.Dispose()

$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]1)
$bw.Write([Byte]64); $bw.Write([Byte]64); $bw.Write([Byte]0); $bw.Write([Byte]0)
$bw.Write([UInt16]1); $bw.Write([UInt16]32)
$bw.Write([UInt32]$pngBytes.Length); $bw.Write([UInt32]22)
$bw.Write($pngBytes)
$bw.Close(); $fs.Close()
$barBrush.Dispose(); $dotBrush.Dispose(); $pen.Dispose(); $bgBrush.Dispose(); $g.Dispose(); $bmp.Dispose()

& $csc /nologo /target:winexe /optimize+ /platform:anycpu /utf8output /codepage:65001 `
    "/win32icon:$icoPath" `
    "/out:$outExe" `
    /r:System.dll `
    /r:System.Drawing.dll `
    /r:System.Windows.Forms.dll `
    /r:System.Web.Extensions.dll `
    (Join-Path $PSScriptRoot "ConfigStore.cs") `
    (Join-Path $PSScriptRoot "QrCodeGen.cs") `
    (Join-Path $PSScriptRoot "KoreanOtpParser.cs") `
    (Join-Path $PSScriptRoot "InputHelper.cs") `
    (Join-Path $PSScriptRoot "UpdateChecker.cs") `
    (Join-Path $PSScriptRoot "BridgeServer.cs") `
    (Join-Path $PSScriptRoot "ClipboardBridge.cs") `
    (Join-Path $PSScriptRoot "PopupOverlay.cs") `
    (Join-Path $PSScriptRoot "TrayHost.cs")

if ($LASTEXITCODE -ne 0) {
    Write-Error "Build failed: $LASTEXITCODE"
    exit $LASTEXITCODE
}
Write-Host "Built OK: $outExe ($((Get-Item $outExe).Length) bytes)"
