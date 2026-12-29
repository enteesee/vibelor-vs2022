# Build extension trên Windows + Visual Studio 2022 (Professional/Community/Enterprise)
# Chạy từ thư mục gốc repo:  powershell -ExecutionPolicy Bypass -File scripts\build.ps1
$ErrorActionPreference = "Stop"

$msbuild = Get-Command msbuild -ErrorAction SilentlyContinue
if (-not $msbuild) {
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    if (Test-Path $vswhere) {
        $vsPath = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -property installationPath
        $msbuildPath = Join-Path $vsPath "MSBuild\Current\Bin\MSBuild.exe"
        if (Test-Path $msbuildPath) { $msbuild = $msbuildPath }
    }
}
if (-not $msbuild) { throw "Không thấy MSBuild. Cài Visual Studio 2022 + workload 'Visual Studio extension development'." }

& $msbuild src/IndustrialAI.VS2022/IndustrialAI.VS2022.csproj /p:Configuration=Release /p:Platform=AnyCPU /p:DeployExtension=false /restore /v:m
if ($LASTEXITCODE -ne 0) { throw "Build lỗi, xem log phía trên." }

$vsix = Get-ChildItem -Recurse -Filter *.vsix src/IndustrialAI.VS2022/bin/Release | Select-Object -First 1
Write-Host ""
Write-Host "Build xong. File VSIX: $($vsix.FullName)"
Write-Host "Cài: đóng Visual Studio, double-click file .vsix, chọn Visual Studio 2022, Install."
Write-Host "Mở lại VS2022: Tools > Industrial AI Assistant (Ctrl+Alt+I)."
