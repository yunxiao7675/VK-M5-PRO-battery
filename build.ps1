param([switch]$SkipTests)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$appProject = Join-Path $projectRoot 'source\VKMouseBattery\VKMouseBattery.csproj'
$testsProject = Join-Path $projectRoot 'tests\VKMouseBattery.Tests.csproj'
$setupSource = Join-Path $projectRoot 'source\VKMouseBattery.Setup\SetupProgram.cs'
$setupManifest = Join-Path $projectRoot 'source\VKMouseBattery.Setup\app.manifest'
$buildRoot = [System.IO.Path]::GetFullPath((Join-Path $projectRoot 'work\build'))
$appOutput = [System.IO.Path]::GetFullPath((Join-Path $buildRoot 'app'))
$testOutput = [System.IO.Path]::GetFullPath((Join-Path $buildRoot 'tests'))
$version = '1.1.8'
$setupOutput = [System.IO.Path]::GetFullPath((Join-Path $buildRoot "VKMouseBattery-Setup-v$version.exe"))
$deliverable = [System.IO.Path]::GetFullPath((Join-Path $projectRoot "outputs\VKMouseBattery-Setup-v$version.exe"))
$msbuild = 'E:\VSBuildTools2022\MSBuild\Current\Bin\MSBuild.exe'
$compiler = 'E:\VSBuildTools2022\MSBuild\Current\Bin\Roslyn\csc.exe'
$referenceDirectory = 'C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.7.2'

$requiredFiles = @($appProject, $setupSource, $setupManifest, $msbuild, $compiler, (Join-Path $referenceDirectory 'System.Windows.Forms.dll'))
if (-not $SkipTests) { $requiredFiles += $testsProject }
foreach ($required in $requiredFiles) {
    if (-not (Test-Path -LiteralPath $required)) { throw "缺少构建依赖：$required" }
}
$buildDirectories = @($appOutput, (Split-Path -Parent $deliverable))
if (-not $SkipTests) { $buildDirectories += $testOutput }
New-Item -ItemType Directory -Path $buildDirectories -Force | Out-Null

Write-Host '== 构建应用（.NET Framework 4.7.2 x64）=='
& $msbuild $appProject /t:Rebuild /m /nologo /v:minimal /p:Configuration=Release /p:Platform=AnyCPU "/p:OutputPath=$appOutput\"
if ($LASTEXITCODE -ne 0) { throw "应用构建失败，MSBuild exit code $LASTEXITCODE" }
$appExe = Join-Path $appOutput 'VKMouseBattery.exe'
$appConfig = Join-Path $appOutput 'VKMouseBattery.exe.config'
if (-not (Test-Path -LiteralPath $appExe)) { throw '构建未生成 VKMouseBattery.exe' }
if (-not (Test-Path -LiteralPath $appConfig)) { throw '构建未生成 VKMouseBattery.exe.config' }

if (-not $SkipTests) {
    Write-Host '== 构建测试程序=='
    & $msbuild $testsProject /t:Rebuild /m /nologo /v:minimal /p:Configuration=Release /p:Platform=AnyCPU "/p:OutputPath=$testOutput\"
    if ($LASTEXITCODE -ne 0) { throw "测试构建失败，MSBuild exit code $LASTEXITCODE" }

    Write-Host '== 运行自动化测试=='
    $testExe = Join-Path $testOutput 'VKMouseBattery.Tests.exe'
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw "自动化测试失败，exit code $LASTEXITCODE" }
} else {
    Write-Host '== 按请求跳过测试，只构建应用与安装包 =='
}

Write-Host '== 构建单用户安装包=='
$refs = @(
    "/reference:$referenceDirectory\mscorlib.dll",
    "/reference:$referenceDirectory\System.dll",
    "/reference:$referenceDirectory\System.Core.dll",
    "/reference:$referenceDirectory\System.Drawing.dll",
    "/reference:$referenceDirectory\System.Windows.Forms.dll"
)
$compilerArgs = @('/nologo','/target:winexe','/platform:x64','/langversion:7.3',"/out:$setupOutput","/win32manifest:$setupManifest") + $refs + @("/resource:$appExe,VKMouseBattery.Payload.exe","/resource:$appConfig,VKMouseBattery.Payload.exe.config",$setupSource)
& $compiler @compilerArgs
if ($LASTEXITCODE -ne 0) { throw "安装包构建失败，csc exit code $LASTEXITCODE" }
if (-not $SkipTests) {
    Write-Host '== 验证安装包平台检测 =='
    & $setupOutput --check-platform
    if ($LASTEXITCODE -ne 0) { throw "安装包平台检测失败，exit code $LASTEXITCODE" }
}
Copy-Item -LiteralPath $setupOutput -Destination $deliverable -Force
Write-Host "安装包：$deliverable"
Write-Host "应用：$appExe"
if (-not $SkipTests) { Write-Host "测试：$testExe" }
