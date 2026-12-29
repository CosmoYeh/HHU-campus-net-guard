$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$source = Join-Path $projectRoot 'src\CampusNetGuard.cs'
$configUiSource = Join-Path $projectRoot 'src\ConfigUi.cs'
$manifest = Join-Path $projectRoot 'src\app.manifest'
$dist = Join-Path $projectRoot 'dist'
$output = Join-Path $dist 'CampusNetGuard.exe'
$backgroundOutput = Join-Path $dist 'CampusNetGuardBg.exe'
$configUiOutput = Join-Path $projectRoot 'CampusNetGuardConfig.exe'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$framework = Split-Path -Parent $csc

if (-not (Test-Path -LiteralPath $csc)) {
    throw "未找到 .NET Framework 4.x 编译器：$csc"
}

New-Item -ItemType Directory -Path $dist -Force | Out-Null

$commonArguments = @(
    '/nologo'
    '/optimize+'
    '/codepage:65001'
    '/platform:x64'
    "/reference:$(Join-Path $framework 'System.Web.Extensions.dll')"
    "/reference:$(Join-Path $framework 'System.Security.dll')"
    "/reference:$(Join-Path $framework 'System.Numerics.dll')"
)

& $csc @commonArguments '/target:exe' "/out:$output" $source
if ($LASTEXITCODE -ne 0) {
    throw "控制台版编译失败，退出码：$LASTEXITCODE"
}

& $csc @commonArguments '/target:winexe' "/out:$backgroundOutput" $source
if ($LASTEXITCODE -ne 0) {
    throw "后台版编译失败，退出码：$LASTEXITCODE"
}

$configUiArguments = @(
    '/nologo'
    '/target:winexe'
    '/main:CampusNetGuard.ConfigUiProgram'
    '/win32manifest:' + $manifest
    '/optimize+'
    '/codepage:65001'
    '/platform:x64'
    "/out:$configUiOutput"
    "/reference:$(Join-Path $framework 'System.Web.Extensions.dll')"
    "/reference:$(Join-Path $framework 'System.Security.dll')"
    "/reference:$(Join-Path $framework 'System.Numerics.dll')"
    "/reference:$(Join-Path $framework 'System.Windows.Forms.dll')"
    "/reference:$(Join-Path $framework 'System.Drawing.dll')"
    $source
    $configUiSource
)

& $csc @configUiArguments
if ($LASTEXITCODE -ne 0) {
    throw "配置器编译失败，退出码：$LASTEXITCODE"
}

& $output selftest
if ($LASTEXITCODE -ne 0) {
    throw "自检失败，退出码：$LASTEXITCODE"
}

Get-Item -LiteralPath $output, $backgroundOutput, $configUiOutput | Select-Object FullName, Length, LastWriteTime
