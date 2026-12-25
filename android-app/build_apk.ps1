$ErrorActionPreference = "Stop"
$projDir = $PSScriptRoot
$rootDir = Split-Path -Parent $projDir
$logFile = Join-Path $rootDir "_apk_build.log"
$doneFile = Join-Path $rootDir "_apk_build.done"
if (Test-Path $doneFile) { Remove-Item $doneFile -Force }

function Log($msg) {
    $line = "[$(Get-Date -Format 'HH:mm:ss')] $msg"
    Write-Host $line
    Add-Content -Path $logFile -Value $line -Encoding UTF8
}
Set-Content -Path $logFile -Value "=== PhoneB Android APK Build ===" -Encoding UTF8

try {
    $jdk17 = Get-ChildItem "C:\Program Files\Eclipse Adoptium","C:\Program Files\Microsoft","C:\Android" -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match "jdk-17|jdk17|temurin-17" } | Select-Object -First 1
    if (-not $jdk17) { throw "JDK 17 not found" }
    $env:JAVA_HOME = $jdk17.FullName
    $env:PATH = "$($env:JAVA_HOME)\bin;$env:PATH"
    $env:ANDROID_HOME = "C:\Android\Sdk"
    $env:ANDROID_SDK_ROOT = "C:\Android\Sdk"
    Log "JAVA_HOME=$($env:JAVA_HOME)"

    $ksDir = Join-Path $projDir "keystore"
    New-Item -ItemType Directory -Force -Path $ksDir | Out-Null
    $ksPath = Join-Path $ksDir "phoneb.jks"
    if (-not (Test-Path $ksPath)) {
        Log "Generating PhoneB release keystore..."
        $ErrorActionPreference = "Continue"
        & "$($env:JAVA_HOME)\bin\keytool.exe" -genkeypair -v `
            -keystore $ksPath `
            -alias phoneb `
            -keyalg RSA -keysize 2048 -validity 10000 `
            -storepass "PhoneBRelease2026!" -keypass "PhoneBRelease2026!" `
            -dname "CN=PhoneB, OU=Release, O=PhoneB, L=Seoul, S=Seoul, C=KR" >> $logFile 2>&1
        $ErrorActionPreference = "Stop"
        if (-not (Test-Path $ksPath)) { throw "Keystore generation failed" }
    }

    $gradleBat = "C:\Android\gradle-8.10.2\bin\gradle.bat"
    if (-not (Test-Path $gradleBat)) { throw "Gradle 8.10.2 not found at $gradleBat" }

    Push-Location $projDir
    $ErrorActionPreference = "Continue"
    Log "Running :app:testDebugUnitTest..."
    & $gradleBat :app:testDebugUnitTest --no-daemon >> $logFile 2>&1
    $testRc = $LASTEXITCODE
    Log "testDebugUnitTest exit code: $testRc"
    if ($testRc -ne 0) { Pop-Location; throw "Unit tests failed (rc=$testRc)" }

    Log "Running :app:assembleRelease..."
    & $gradleBat :app:assembleRelease --no-daemon >> $logFile 2>&1
    $apkRc = $LASTEXITCODE
    Log "assembleRelease exit code: $apkRc"
    Pop-Location
    $ErrorActionPreference = "Stop"
    if ($apkRc -ne 0) { throw "assembleRelease failed (rc=$apkRc)" }

    $builtApk = Join-Path $projDir "app\build\outputs\apk\release\app-release.apk"
    if (-not (Test-Path $builtApk)) { throw "Built APK not found at $builtApk" }
    $distDir = Join-Path $rootDir "dist"
    New-Item -ItemType Directory -Force -Path $distDir | Out-Null
    $outApk = Join-Path $distDir "PhoneB.apk"
    Copy-Item -LiteralPath $builtApk -Destination $outApk -Force
    $size = (Get-Item $outApk).Length
    $sha = (Get-FileHash -Algorithm SHA256 $outApk).Hash

    # Verify signature & zero REQUEST_INSTALL_PACKAGES
    & "C:\Android\Sdk\build-tools\35.0.0\apksigner.bat" verify $outApk >> $logFile 2>&1
    if ($LASTEXITCODE -ne 0) { throw "apksigner verify failed" }
    $perms = & "C:\Android\Sdk\build-tools\35.0.0\aapt2.exe" dump permissions $outApk
    if ($perms -match "REQUEST_INSTALL_PACKAGES") { throw "Forbidden REQUEST_INSTALL_PACKAGES detected!" }

    Log "APK_BUILT_OK: $outApk ($size bytes, SHA256=$sha)"
    Set-Content -Path $doneFile -Value "OK|$outApk|$size|$sha" -Encoding UTF8
} catch {
    Log "BUILD_ERROR: $($_.Exception.Message)"
    Set-Content -Path $doneFile -Value "FAIL|$($_.Exception.Message)" -Encoding UTF8
    exit 1
}
