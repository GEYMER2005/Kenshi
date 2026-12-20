#!/usr/bin/env bash
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
qa="$(dirname "$here")"
temp="$(mktemp -d)"
trap 'rm -rf -- "$temp"' EXIT
export DOTNET_CLI_HOME="$temp/home" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
for d in catalog stamp; do
  mkdir -p "$temp/$d"
  cat > "$temp/$d/test.csproj" <<'EOF'
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><Nullable>enable</Nullable></PropertyGroup></Project>
EOF
done
cp "$here/CatalogTests.cs" "$temp/catalog/Program.cs"
cp "$qa/overlay/CatalogIdentity.cs" "$temp/catalog/"
cp "$here/DepotSaveStampTests.cs" "$temp/stamp/Program.cs"
cp "$qa/candidates/q036.12/DepotSaveStamp.cs" "$temp/stamp/"
mkdir -p "$temp/slots"
dotnet run --project "$temp/catalog/test.csproj" -c Release
dotnet run --project "$temp/stamp/test.csproj" -c Release -- "$temp/slots"
