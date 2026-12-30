#!/usr/bin/env python3
"""Đóng VSIX thủ công (dùng khi build ngoài Windows).
Trên Windows/VS2022, MSBuild tự đóng VSIX chuẩn, không cần script này.
Lưu ý: bản đóng ngoài Windows không có Menus.ctmenu biên dịch từ VSCT
(VSCT.exe cần Windows), nên menu Tools/chuột phải có thể không hiện;
KHÔNG dùng script này để release cho user: thiếu Menus.ctmenu là cài xong không thấy menu/tool.
Bản release chính thức build bằng GitHub Actions windows-2022 (VS2022 17.x)."""
import pathlib
import re
import zipfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
# Project extension là VSIX classic (non-SDK): output ở bin/Release (không còn
# bin/Release/net48 của SDK-style). CopyBuildOutputToOutputDirectory=false nên
# DLL có thể chỉ nằm trong obj/Release hoặc trong chính file .vsix do MSBuild đóng;
# script dự phòng này tìm DLL ở mọi vị trí build đã biết.
_CANDIDATES = [
    ROOT / "src/VibeLor.VS2022/bin/Release",
    ROOT / "src/VibeLor.VS2022/obj/Release",
    ROOT / "src/VibeLor.VS2022/bin/Release/net48",
]
BIN = next((d for d in _CANDIDATES if (d / "VibeLor.VS2022.dll").exists()),
           _CANDIDATES[0])
OUT = ROOT / "release"
OUT.mkdir(exist_ok=True)

_SRC_MANIFEST = (ROOT / "src/VibeLor.VS2022/source.extension.vsixmanifest").read_text(encoding="utf-8")
VERSION = re.search(r'Identity[^>]*Version="([0-9.]+)"', _SRC_MANIFEST).group(1)

MANIFEST = f"""<?xml version="1.0" encoding="utf-8"?>
<PackageManifest Version="2.0.0" xmlns="http://schemas.microsoft.com/developer/vsx-schema/2011">
  <Metadata>
    <Identity Id="VibeLor.VS2022.5a8ccbe0-6532-4212-92d5-7fdb73dad0be" Version="{VERSION}" Language="neutral" Publisher="Enteesee" />
    <DisplayName>VibeLor for Visual Studio 2022</DisplayName>
    <Description>Vibe code A-Z trong Visual Studio 2022 với API OpenAI-compatible (Qwen 3.8 / gateway nội bộ): chat, agent sửa/tạo file có duyệt diff, build/test, terminal, gợi ý code inline, skill định hướng model yếu, ít token. Riêng tư: chỉ gọi Base URL bạn nhập, key mã hóa DPAPI, không telemetry.</Description>
    <MoreInfo>https://github.com/enteesee/vibelor-vs2022</MoreInfo>
    <Tags>AI, Qwen, agent, vibe coding, chat, copilot, cline, continue, code assistant</Tags>
  </Metadata>
  <Installation>
    <InstallationTarget Id="Microsoft.VisualStudio.Community" Version="[17.0,18.0)"><ProductArchitecture>amd64</ProductArchitecture></InstallationTarget>
    <InstallationTarget Id="Microsoft.VisualStudio.Pro" Version="[17.0,18.0)"><ProductArchitecture>amd64</ProductArchitecture></InstallationTarget>
    <InstallationTarget Id="Microsoft.VisualStudio.Enterprise" Version="[17.0,18.0)"><ProductArchitecture>amd64</ProductArchitecture></InstallationTarget>
  </Installation>
  <Dependencies>
    <Dependency Id="Microsoft.Framework.NDP" DisplayName="Microsoft .NET Framework" Version="[4.8,)" />
  </Dependencies>
  <Prerequisites>
    <Prerequisite Id="Microsoft.VisualStudio.Component.CoreEditor" Version="[17.0,18.0)" DisplayName="Visual Studio core editor" />
  </Prerequisites>
  <Assets>
    <Asset Type="Microsoft.VisualStudio.VsPackage" Path="VibeLor.VS2022.pkgdef" />
    <Asset Type="Microsoft.VisualStudio.MefComponent" Path="VibeLor.VS2022.dll" />
  </Assets>
</PackageManifest>
"""

CONTENT_TYPES = """<?xml version="1.0" encoding="utf-8"?>
<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
  <Default Extension="vsixmanifest" ContentType="text/xml" />
  <Default Extension="pkgdef" ContentType="text/plain" />
  <Default Extension="dll" ContentType="application/octet-stream" />
  <Default Extension="md" ContentType="text/markdown" />
</Types>
"""

def main():
    vsix_path = OUT / "VibeLor.VS2022.vsix"
    files = ["VibeLor.VS2022.dll", "VibeLor.Core.dll", "Newtonsoft.Json.dll",
             "VibeLor.VS2022.pkgdef"]
    dll = BIN / "VibeLor.VS2022.dll"
    if dll.exists():
        raw = dll.read_bytes()
        if b"Menus.ctmenu" not in raw and "Menus.ctmenu".encode("utf-16-le") not in raw:
            raise SystemExit("DLL thiếu Menus.ctmenu (chưa build bằng MSBuild VS2022) — đóng VSIX lúc này cài xong không thấy menu/tool. Dùng release CI Windows.")
    with zipfile.ZipFile(vsix_path, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("extension.vsixmanifest", MANIFEST)
        z.writestr("[Content_Types].xml", CONTENT_TYPES)
        for name in files:
            src = BIN / name
            if not src.exists():
                # pkgdef viết tay nằm ở thư mục project; DLL phụ có thể ở bin của Core
                for alt in (ROOT / "src/VibeLor.VS2022" / name,
                            ROOT / "src/VibeLor.Core/bin/Release/netstandard2.0" / name):
                    if alt.exists():
                        src = alt
                        break
            if not src.exists():
                raise SystemExit(
                    f"Không thấy {name} (đã tìm trong {BIN}). "
                    "Build extension bằng MSBuild VS2022 trước, hoặc dùng bản release CI Windows.")
            z.write(src, name)
        for skill in sorted((ROOT / "skills").glob("*.md")):
            z.write(skill, "skills/" + skill.name)
    print("VSIX:", vsix_path, vsix_path.stat().st_size, "bytes")

    zip_path = OUT / "VibeLor.VS2022-x64.zip"
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as z:
        z.write(vsix_path, "VibeLor.VS2022.vsix")
        z.write(ROOT / "README.md", "README.md")
        for skill in sorted((ROOT / "skills").glob("*.md")):
            z.write(skill, "skills/" + skill.name)
    print("ZIP x64:", zip_path, zip_path.stat().st_size, "bytes")

if __name__ == "__main__":
    main()
