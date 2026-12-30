# Build extension trên Windows + Visual Studio 2022 (Professional/Community/Enterprise)
# Chạy từ thư mục gốc repo:  powershell -ExecutionPolicy Bypass -File scripts\build.ps1
$ErrorActionPreference = "Stop"

# Pin đúng VS2022 (17.x): vswhere -latest có thể chọn VS2026/Build Tools, msbuild
# trên PATH có thể là VS2019 — cả hai đều cho VSIX không đúng chuẩn máy 17.9.5.
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
if (-not (Test-Path $vswhere)) { throw "Không thấy vswhere. Cài Visual Studio 2022 + workload 'Visual Studio extension development'." }
$vsPath = & $vswhere -version "[17.0,18.0)" -products * -requires Microsoft.Component.MSBuild -property installationPath | Select-Object -First 1
if (-not $vsPath) { throw "Không thấy Visual Studio 2022 (17.x). VibeLor build theo SDK baseline 17.0 cho VS2022, không build bằng VS2026." }
$msbuild = Join-Path $vsPath "MSBuild\Current\Bin\MSBuild.exe"
if (-not (Test-Path $msbuild)) { throw "Không thấy MSBuild trong $vsPath" }
Write-Host "MSBuild VS2022: $msbuild"

# Rebuild (không build tăng dần) để không giao nhầm DLL/VSIX cũ
& $msbuild src/VibeLor.VS2022/VibeLor.VS2022.csproj /t:Rebuild /p:Configuration=Release /p:Platform=AnyCPU /p:DeployExtension=false /restore /v:m
if ($LASTEXITCODE -ne 0) { throw "Build lỗi, xem log phía trên." }

$vsix = Get-ChildItem -Recurse -Filter *.vsix src/VibeLor.VS2022/bin -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $vsix) {
    throw "Build xong nhưng không thấy file .vsix trong src\VibeLor.VS2022\bin. Kiểm tra workload 'Visual Studio extension development' đã cài chưa, rồi build lại."
}
# Kiểm ruột VSIX: thiếu DLL/pkgdef/Newtonsoft/skills là extension hỏng, không giao
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::OpenRead($vsix.FullName)
try {
    $entries = $zip.Entries | ForEach-Object { $_.FullName -replace '\\', '/' }
    foreach ($required in @('extension.vsixmanifest','VibeLor.VS2022.dll','VibeLor.VS2022.pkgdef','VibeLor.Core.dll','Newtonsoft.Json.dll','skills/00-core.md')) {
        if ($entries -notcontains $required) { throw "VSIX thiếu '$required' — build hỏng, không cài bản này." }
    }
    $dll = $zip.Entries | Where-Object { $_.FullName -eq 'VibeLor.VS2022.dll' } | Select-Object -First 1
    $stream = $dll.Open()
    try { $ms = New-Object System.IO.MemoryStream; $stream.CopyTo($ms); $bytes = $ms.ToArray() } finally { $stream.Dispose() }
    $text = [System.Text.Encoding]::Unicode.GetString($bytes) + [System.Text.Encoding]::ASCII.GetString($bytes)
    foreach ($needle in @('VSPackage.resources','Menus.ctmenu')) {
        if (-not $text.Contains($needle)) { throw "DLL thiếu '$needle' — cài xong sẽ không thấy menu/tool." }
    }
} finally { $zip.Dispose() }
Write-Host ""
Write-Host "Build xong, ruột VSIX đủ. File VSIX: $($vsix.FullName)"
Write-Host "Cài: đóng Visual Studio, double-click file .vsix, chọn Visual Studio 2022, Install."
Write-Host "Mở lại VS2022: View > Other Windows > VibeLor (Ctrl+Alt+Shift+I)."
