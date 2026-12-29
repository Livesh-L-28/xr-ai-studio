param([string]$PythonPath)
$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot
$validationRoot = Join-Path $repository 'ReleaseValidation\current\XritAdapterCompatibility'
$project = Join-Path $validationRoot 'CleanUnityProject'
$evidence = Join-Path $validationRoot 'evidence'
if (!$PythonPath) { $PythonPath = Join-Path $repository 'Services\.venv-vector\Scripts\python.exe' }
if (!(Test-Path -LiteralPath (Join-Path $validationRoot 'adapter-input.json'))) { throw 'Run python Tools/xrit_validation.py prepare first.' }
New-Item -ItemType Directory -Path $evidence -Force | Out-Null
$history = Join-Path $evidence ('history\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
foreach ($name in @('PlayMode.log','PlayMode.xml','PlayMode-process.json','adapter-validation.json')) {
    $prior = Join-Path $evidence $name
    if (Test-Path -LiteralPath $prior) {
        New-Item -ItemType Directory -Path $history -Force | Out-Null
        Move-Item -LiteralPath $prior -Destination (Join-Path $history $name)
    }
}
$editor = 'C:\Program Files\Unity\Hub\Editor\6000.3.5f2\Editor\Unity.exe'
$argsList = @('-batchmode', '-projectPath', $project, '-logFile', (Join-Path $evidence 'PlayMode.log'), '-runTests', '-testPlatform', 'PlayMode', '-testFilter', 'XRAI.Toolkit.XRInteraction.Tests', '-testResults', (Join-Path $evidence 'PlayMode.xml'))
$started = [DateTime]::UtcNow
$process = Start-Process -FilePath $editor -ArgumentList $argsList -WindowStyle Hidden -PassThru
$process.WaitForExit()
$process.Refresh()
$record = [ordered]@{started_utc=$started.ToString('o'); completed_utc=[DateTime]::UtcNow.ToString('o'); exit_code=$process.ExitCode; arguments=$argsList; input_sha256=(Get-FileHash -LiteralPath (Join-Path $validationRoot 'adapter-input.json') -Algorithm SHA256).Hash.ToLowerInvariant()}
$record | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $evidence 'PlayMode-process.json') -Encoding UTF8
& $PythonPath (Join-Path $PSScriptRoot 'xrit_validation.py') verify
exit $LASTEXITCODE
