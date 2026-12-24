#!/bin/bash
# Install .NET 9 SDK, build patched Cpp2IL, fetch game binaries, dump diffable-cs + isil.
set -euo pipefail
S=${DOW4_SCRATCH:-$HOME/.hermes/cache/scratch}
cd $S/cpp2il
if [ ! -x $S/dotnet9/dotnet ]; then
  curl -sSL https://dot.net/v1/dotnet-install.sh -o dotnet-install.sh
  bash dotnet-install.sh --channel 9.0 --install-dir $S/dotnet9 >/dev/null
fi
export DOTNET_ROOT=$S/dotnet9 PATH=$S/dotnet9:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1
if [ ! -d Cpp2IL ]; then
  git clone -q --depth 1 --branch 2022.1.0-pre-release.21 https://github.com/SamboyCoding/Cpp2IL.git
fi
sed -i 's/mrWords\[i\] < 0xC_0000/mrWords[i] < 0x40_0000/' Cpp2IL/LibCpp2IL/BinarySearcher.cs
grep -n '0x40_0000' Cpp2IL/LibCpp2IL/BinarySearcher.cs
dotnet build Cpp2IL/Cpp2IL/Cpp2IL.csproj -c Release -f net9.0 -v q -nologo 2>&1 | tail -3
DLL=$(find Cpp2IL/Cpp2IL/bin/Release -name Cpp2IL.dll | head -1); echo "DLL=$DLL"
mkdir -p game
G='~/.local/share/Steam/steamapps/common/DawnOfWar4/DawnOfWar4'
rsync -a "9900x:$G/GameAssembly.dll" "9900x:$G/DawnOfWar4_Data/il2cpp_data/Metadata/global-metadata.dat" game/
for fmt in diffable-cs isil; do
  [ -d out-$fmt ] && continue
  dotnet "$DLL" --force-binary-path game/GameAssembly.dll --force-metadata-path game/global-metadata.dat \
    --force-unity-version 6000.3.23f1 --output-as $fmt --output-to out-$fmt < /dev/null > log-$fmt.txt 2>&1 || { tail -20 log-$fmt.txt; exit 1; }
  echo "$fmt done: $(du -sh out-$fmt | cut -f1)"
done
