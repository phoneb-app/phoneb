$ErrorActionPreference = "Stop"

$rootDir = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path (Join-Path $rootDir "PhoneB.exe"))) {
    $rootDir = $PSScriptRoot
}
$vbsPath = Join-Path $rootDir "run_hidden.vbs"
$exePath = Join-Path $rootDir "PhoneB.exe"
if (-not (Test-Path $exePath)) {
    Write-Error "PhoneB.exe not found in $rootDir"
    exit 1
}

$taskName = "PhoneBAutoStart"
$userId = "$env:USERDOMAIN\$env:USERNAME"
$action = if (Test-Path $vbsPath) {
    New-ScheduledTaskAction -Execute "wscript.exe" -Argument "`"$vbsPath`"" -WorkingDirectory $rootDir
} else {
    New-ScheduledTaskAction -Execute $exePath -Argument "--replace" -WorkingDirectory $rootDir
}
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $userId
$principal = New-ScheduledTaskPrincipal -UserId $userId -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet `
    -AllowStartIfOnBatteries `
    -DontStopIfGoingOnBatteries `
    -ExecutionTimeLimit (New-TimeSpan -Seconds 0) `
    -MultipleInstances IgnoreNew

Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principal -Settings $settings `
    -Description "Starts PhoneB silently at Windows logon." -Force | Out-Null

Write-Host "Registered Windows logon startup task '$taskName' for $userId." -ForegroundColor Green
