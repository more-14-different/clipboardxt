# Registers the developer-owned Debug logon task. This script never changes
# the Release-owned ClipboardX_AutoStart task or HKCU Run registration.
$ErrorActionPreference = "Stop"

$currentIdentity = [System.Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object System.Security.Principal.WindowsPrincipal($currentIdentity)
if (-not $principal.IsInRole([System.Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host "Requesting Administrator rights to register the developer task..." -ForegroundColor Yellow
    $arguments = @(
        "-NoProfile"
        "-ExecutionPolicy"
        "Bypass"
        "-File"
        "`"$PSCommandPath`""
    )
    $elevatedProcess = Start-Process powershell.exe -ArgumentList $arguments -Verb RunAs -Wait -PassThru
    exit $elevatedProcess.ExitCode
}

$ScriptPath = $PSCommandPath
$ToolsDir = Split-Path -Parent $ScriptPath
$RepositoryRoot = Split-Path -Parent $ToolsDir
$ProjectDir = Join-Path $RepositoryRoot "src\ClipboardX.Windows"
$ProjectFile = Join-Path $ProjectDir "ClipboardX.Windows.csproj"

# 1. Confirm or build Debug version
$output = & dotnet msbuild $ProjectFile -nologo -getProperty:TargetFramework -p:Configuration=Debug -p:ClipboardXProduct=Full
if ($LASTEXITCODE -ne 0) {
    throw "Failed to resolve TargetFramework from: $ProjectFile"
}
$values = @($output | ForEach-Object { "$_".Trim() } | Where-Object { $_ })
if ($values.Count -ne 1) {
    throw "Unexpected TargetFramework result from project: $($values -join ' | ')"
}
$tfm = $values[0]

$exeDir = Join-Path $ProjectDir "bin\Debug\$tfm"
$exePath = Join-Path $exeDir "ClipboardX.exe"

if (-not (Test-Path -LiteralPath $exePath)) {
    Write-Host "Debug executable not found. Building..." -ForegroundColor Cyan
    & dotnet build $ProjectFile -c Debug -p:ClipboardXProduct=Full
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $exePath)) {
        throw "Build failed or executable still missing: $exePath"
    }
}

# 2. Get local User and SID
$userName = $currentIdentity.Name
$userSid = $currentIdentity.User.Value

Write-Host "User:             $userName"
Write-Host "SID:              $userSid"
Write-Host "Executable:       $exePath"
Write-Host "WorkingDirectory: $exeDir"

# 3. Create or update scheduled task ClipboardX
$taskName = "ClipboardX"
$action = New-ScheduledTaskAction -Execute $exePath -WorkingDirectory $exeDir
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $userName
$principalObj = New-ScheduledTaskPrincipal -UserId $userSid -LogonType Interactive -RunLevel Highest
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan)

Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principalObj -Settings $settings -Force | Out-Null

Write-Host "`nSuccessfully created/updated scheduled task [$taskName]!`n" -ForegroundColor Green

# 4. Verify scheduled task
$task = Get-ScheduledTask -TaskName $taskName
$task | Select-Object TaskName, State,
    @{Name='RunLevel'; Expression={ $_.Principal.RunLevel }},
    @{Name='LogonType'; Expression={ $_.Principal.LogonType }},
    @{Name='UserId'; Expression={ $_.Principal.UserId }},
    @{Name='Execute'; Expression={ $_.Actions.Execute }},
    @{Name='WorkingDirectory'; Expression={ $_.Actions.WorkingDirectory }} | Format-List
