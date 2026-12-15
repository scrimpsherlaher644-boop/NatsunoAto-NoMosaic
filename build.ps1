<#
  一键编译脚本
  用法：
    .\build.ps1 -GameDir "D:\Games\NatsunoAto"
  如果本机已把 dotnet 加入 PATH，直接用 `dotnet build` 也行。
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$GameDir,

    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

$project = Join-Path $PSScriptRoot "src\NatsunoAtoNoMosaic.csproj"
if (-not (Test-Path $project)) { throw "找不到工程文件：$project" }
if (-not (Test-Path (Join-Path $GameDir "BepInEx"))) {
    throw "目标目录里没有 BepInEx：$GameDir`n请先让游戏跑起来一次，确认 BepInEx 已正确安装并生成了 interop 目录。"
}

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { throw "找不到 dotnet 命令，请先安装 .NET SDK 8.x（或把 dotnet.exe 加入 PATH）。" }

Write-Host "编译中（GameDir=$GameDir）…" -ForegroundColor Cyan
& $dotnet build $project -c $Configuration -v q --nologo "-p:GameDir=$GameDir"
if ($LASTEXITCODE -ne 0) { throw "编译失败，退出码 $LASTEXITCODE" }

$built = Join-Path $PSScriptRoot "src\bin\$Configuration\NatsunoAtoNoMosaic.dll"
if (-not (Test-Path $built)) { throw "没有找到产物：$built" }

$plugins = Join-Path $GameDir "BepInEx\plugins"
New-Item -ItemType Directory -Force -Path $plugins | Out-Null
Copy-Item $built -Destination $plugins -Force

Write-Host "完成：已复制到 $plugins" -ForegroundColor Green
Write-Host "启动游戏后检查 BepInEx\LogOutput.log，应出现：URP Render hooks = 2 与 mosaic=2" -ForegroundColor Yellow