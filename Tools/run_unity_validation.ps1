param(
    [Parameter(Mandatory=$true)]
    [ValidateSet('EditMode','PlayMode','Windows','Android')]
    [string]$Stage,
    [string]$PythonPath
)
$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot
$validationRoot = Join-Path $repository 'ReleaseValidation\current'
$projectPath = Join-Path $validationRoot 'CleanUnityProject'
$evidencePath = Join-Path $validationRoot 'evidence'
$editorPath = 'C:\Program Files\Unity\Hub\Editor\6000.3.5f2\Editor\Unity.exe'
if (!$PythonPath) { $PythonPath = Join-Path $repository 'Services\.venv-vector\Scripts\python.exe' }
if (!(Test-Path -LiteralPath $PythonPath)) { throw 'Set -PythonPath to a Python interpreter with the validation tool dependencies.' }
if (!(Test-Path -LiteralPath (Join-Path $projectPath 'Packages\manifest.json'))) { throw 'Initialize the isolated validation project first.' }
New-Item -ItemType Directory -Path $evidencePath -Force | Out-Null
$logPath = Join-Path $evidencePath ($Stage + '.log')
$xmlPath = Join-Path $evidencePath ($Stage + '.xml')
$historyPath = Join-Path $evidencePath ('history\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + $Stage + '-' + [guid]::NewGuid().ToString('N').Substring(0,8))
foreach ($priorPath in @($logPath, $xmlPath, (Join-Path $evidencePath ($Stage + '-input.json')), (Join-Path $evidencePath ($Stage + '-process.json')), (Join-Path $evidencePath ($Stage + '-validation.json')))) {
    if (Test-Path -LiteralPath $priorPath) {
        New-Item -ItemType Directory -Path $historyPath -Force | Out-Null
        Move-Item -LiteralPath $priorPath -Destination (Join-Path $historyPath ([IO.Path]::GetFileName($priorPath)))
    }
}
if ($Stage -eq 'Windows' -or $Stage -eq 'Android') {
    $platformFolder = if ($Stage -eq 'Windows') { 'Win64' } else { 'Android' }
    $buildsRoot = [IO.Path]::GetFullPath((Join-Path $projectPath 'Builds'))
    $buildPath = [IO.Path]::GetFullPath((Join-Path $buildsRoot $platformFolder))
    if ([IO.Directory]::GetParent($buildPath).FullName -ne $buildsRoot) { throw 'Build history target escapes the clean validation project.' }
    if (Test-Path -LiteralPath $buildPath) {
        New-Item -ItemType Directory -Path $historyPath -Force | Out-Null
        Move-Item -LiteralPath $buildPath -Destination (Join-Path $historyPath $platformFolder)
    }
}
& $PythonPath (Join-Path $PSScriptRoot 'release_validation.py') begin-stage $Stage
if ($LASTEXITCODE -ne 0) { throw 'Input provenance validation failed; repackage/refresh before running Unity.' }
$editorArgs = @('-batchmode','-projectPath',$projectPath,'-logFile',$logPath)
if ($Stage -eq 'EditMode' -or $Stage -eq 'PlayMode') {
    $editorArgs += @('-runTests','-testPlatform',$Stage,'-testResults',$xmlPath)
} elseif ($Stage -eq 'Windows') {
    $editorArgs += @('-quit','-buildTarget','Win64','-executeMethod','XRAI.Toolkit.Studio.Editor.XraiExampleSceneGenerator.BuildStandaloneExamplePlayer')
} else {
    $editorArgs += @('-quit','-buildTarget','Android','-executeMethod','XRAI.Toolkit.Studio.Editor.XraiExampleSceneGenerator.BuildAndroidArm64Il2CppTest')
}
$runStarted = [DateTime]::UtcNow
$timer = [Diagnostics.Stopwatch]::StartNew()
$processExitCode = 1
$launchError = $null
try {
    $editorProcess = Start-Process -FilePath $editorPath -ArgumentList $editorArgs -WindowStyle Hidden -PassThru
    $editorProcess.WaitForExit()
    $editorProcess.Refresh()
    $processExitCode = $editorProcess.ExitCode
} catch {
    $launchError = $_.Exception.Message
}
$record = [ordered]@{
    stage=$Stage
    exit_code=$processExitCode
    launch_error=$launchError
    input_sha256=(Get-FileHash -LiteralPath (Join-Path $evidencePath ($Stage + '-input.json')) -Algorithm SHA256).Hash.ToLowerInvariant()
    project=$projectPath
    arguments=$editorArgs
    started_utc=$runStarted.ToString('o')
    completed_utc=[DateTime]::UtcNow.ToString('o')
    elapsed_seconds=$timer.Elapsed.TotalSeconds
    graphics_enabled=$true
}
$record | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $evidencePath ($Stage + '-process.json')) -Encoding UTF8
$record | ConvertTo-Json -Depth 5
& $PythonPath (Join-Path $PSScriptRoot 'release_validation.py') verify-stage $Stage
exit $LASTEXITCODE
