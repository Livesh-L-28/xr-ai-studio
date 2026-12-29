param(
    [Parameter(Mandatory=$true)][string]$InstalledPostgresRoot,
    [Parameter(Mandatory=$true)][string]$Destination,
    [Parameter(Mandatory=$true)][string]$PgvectorSource,
    [Parameter(Mandatory=$true)][string]$VisualStudioVcVars
)
$ErrorActionPreference = 'Stop'
$sourceRoot = (Resolve-Path -LiteralPath $InstalledPostgresRoot).Path
$extensionRoot = (Resolve-Path -LiteralPath $PgvectorSource).Path
$compilerSetup = (Resolve-Path -LiteralPath $VisualStudioVcVars).Path
$destinationRoot = [IO.Path]::GetFullPath($Destination)
foreach ($argumentPath in @($sourceRoot, $extensionRoot, $compilerSetup, $destinationRoot)) {
    if ($argumentPath -match '["%\r\n]') { throw 'Paths containing quotes, percent signs or line breaks are unsupported.' }
}
if ($destinationRoot -eq $sourceRoot -or $destinationRoot.StartsWith($sourceRoot.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'The isolated destination must be outside the installed PostgreSQL directory.'
}
if ((Test-Path -LiteralPath $destinationRoot) -and @(Get-ChildItem -LiteralPath $destinationRoot -Force).Count -gt 0) {
    throw 'Refusing to alter an existing nonempty destination. Choose a new project-owned directory.'
}
if (!(Test-Path -LiteralPath (Join-Path $extensionRoot 'Makefile.win'))) { throw 'Select the upstream pgvector source directory.' }
foreach ($requiredDirectory in @('bin','lib','include','share')) {
    if (!(Test-Path -LiteralPath (Join-Path $sourceRoot $requiredDirectory))) { throw ('Incomplete PostgreSQL installation: ' + $requiredDirectory) }
}
New-Item -ItemType Directory -Path $destinationRoot -Force | Out-Null
foreach ($directoryName in @('bin','lib','include','share')) {
    Copy-Item -LiteralPath (Join-Path $sourceRoot $directoryName) -Destination (Join-Path $destinationRoot $directoryName) -Recurse
}
$buildScript = Join-Path $destinationRoot 'build-extension.cmd'
$scriptText = @"
@echo off
call "$compilerSetup"
if errorlevel 1 exit /b %errorlevel%
set "PGROOT=$destinationRoot"
cd /d "$extensionRoot"
nmake /F Makefile.win
if errorlevel 1 exit /b %errorlevel%
nmake /F Makefile.win install
exit /b %errorlevel%
"@
[IO.File]::WriteAllText($buildScript, $scriptText, [Text.Encoding]::ASCII)
$stdoutPath = Join-Path $destinationRoot 'build-extension.log'
$stderrPath = Join-Path $destinationRoot 'build-extension-stderr.log'
$buildProcess = Start-Process -FilePath $env:ComSpec -ArgumentList ('/d /c ""' + $buildScript + '""') -WindowStyle Hidden -Wait -PassThru -RedirectStandardOutput $stdoutPath -RedirectStandardError $stderrPath
Get-Content -LiteralPath $stdoutPath
Get-Content -LiteralPath $stderrPath
if ($buildProcess.ExitCode -ne 0) { throw ('pgvector build failed: ' + $buildProcess.ExitCode) }
$libraryPath = Join-Path $destinationRoot 'lib\vector.dll'
if (!(Test-Path -LiteralPath $libraryPath)) { throw 'Build returned without the required vector.dll.' }
$postgresVersion = & (Join-Path $destinationRoot 'bin\postgres.exe') --version
$sourceCommit = & git -C $extensionRoot rev-parse HEAD
if ($LASTEXITCODE -ne 0) { throw 'Cannot record pgvector source provenance.' }
[ordered]@{
    postgres_version=$postgresVersion
    pgvector_source_commit=$sourceCommit
    pgvector_source=$extensionRoot
    installed_postgres_modified=$false
    vector_dll_sha256=(Get-FileHash -LiteralPath $libraryPath -Algorithm SHA256).Hash.ToLowerInvariant()
    acceptance='NOT_RUN'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $destinationRoot 'isolated-installation.json') -Encoding UTF8
Write-Output $destinationRoot
