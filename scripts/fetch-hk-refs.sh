#!/usr/bin/env bash
# Download the pinned Hollow Knight reference zips and extract them for the CI build.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
CACHE_DIR="${HK_CACHE_DIR:-$ROOT/.hk-cache}"
REFS_DIR="${HK_REFS_DIR:-$ROOT/HKManaged}"

mkdir -p "$CACHE_DIR" "$REFS_DIR" "$REFS_DIR/Mods"

download() {
  local url="$1"
  local dest="$2"
  local sha="$3"
  local attempt delay=4

  if [[ -f "$dest" ]] && echo "$sha  $dest" | sha256sum -c --status; then
    echo "Using cached $(basename "$dest")"
    return 0
  fi

  for attempt in 1 2 3 4 5; do
    echo "Downloading $(basename "$dest") (attempt $attempt/5)"
    rm -f "$dest.part"
    if curl -fsSL --http1.1 --connect-timeout 30 --max-time 180 -o "$dest.part" "$url" \
      && echo "$sha  $dest.part" | sha256sum -c --status; then
      mv "$dest.part" "$dest"
      echo "Downloaded $(basename "$dest")"
      return 0
    fi
    echo "Download failed for $(basename "$dest")"
    if [[ "$attempt" -lt 5 ]]; then
      echo "Waiting ${delay}s before retry"
      sleep "$delay"
      delay=$((delay * 2))
    fi
  done

  echo "Unable to download $url" >&2
  return 1
}

extract_zip() {
  local zip="$1"
  local dest="$2"
  mkdir -p "$dest"
  unzip -o -q "$zip" -d "$dest"
}

# Unity and PlayMaker compile references, pinned to a public GitHub commit.
# files.hk-modding.org is not used.
REF_BASE="https://github.com/ZRace/ZRace/raw/a8788af70694e9ad2c3b642a71f9a49a53809754/ZRace/Build/ZRace_Data/Managed"
download "$REF_BASE/PlayMaker.dll" "$CACHE_DIR/PlayMaker.dll" "c846ec9b56134c9d4a8c82ba347a61775aa777b1f1e922d0f6d75bf665c59ae7"
download "$REF_BASE/UnityEngine.dll" "$CACHE_DIR/UnityEngine.dll" "6c59b2cd3292fa7742f3a16ad9e96999625d1613a91e70818fd782dec1229e66"
download "$REF_BASE/UnityEngine.CoreModule.dll" "$CACHE_DIR/UnityEngine.CoreModule.dll" "73c552a6ab83358f9b41939daabc58d42dbbef9184472f4314e7245fb8bfabcc"
download "$REF_BASE/UnityEngine.ImageConversionModule.dll" "$CACHE_DIR/UnityEngine.ImageConversionModule.dll" "391b5394e27d448a0848019d2b34142ab62edb1ae26e9ea10eb8cae3330a7ebf"
download "$REF_BASE/UnityEngine.InputLegacyModule.dll" "$CACHE_DIR/UnityEngine.InputLegacyModule.dll" "6c88358fbc2a21033d82a0ff0d1f3f0e4e16bf569d613b183308120cafcdad99"
download "$REF_BASE/UnityEngine.TextRenderingModule.dll" "$CACHE_DIR/UnityEngine.TextRenderingModule.dll" "5fba4ebc5d2cf526e59109189862a688c5e1d22e1e7df3d621bcf6d63851872d"
download "$REF_BASE/UnityEngine.UI.dll" "$CACHE_DIR/UnityEngine.UI.dll" "c7544881076348b183e49e23b1dbcd7ff8eb91429d6e4b54036f3a246f6fd0a7"
download "$REF_BASE/UnityEngine.UIModule.dll" "$CACHE_DIR/UnityEngine.UIModule.dll" "7f6e28ba248aea1f3fd34d8fd8399d0693523edac12d2f8073714844479ac5f6"
download "$REF_BASE/UnityEngine.AnimationModule.dll" "$CACHE_DIR/UnityEngine.AnimationModule.dll" "eb4f5931ff5596d4915baabdd07ddae6900e5492a583ef088d06b0c0ef82c426"

# Modding API v77, pinned GitHub release.
download \
  "https://github.com/hk-modding/api/releases/download/1.5.78.11833-77/moddingapi.v77.linux.zip" \
  "$CACHE_DIR/moddingapi.v77.linux.zip" \
  "5d2327d76b2c48e2694e43e90689d867eaa9ac1d9e6fd2998c93087de7b61ddb"

download \
  "https://github.com/syyePhenomenol/MapChanger/releases/download/v1.3.12/MapChanger.zip" \
  "$CACHE_DIR/MapChanger.zip" \
  "a01a05560d46f680addea289ba7a0ecccf3b5e026d60090cfe97e81333e928a1"

download \
  "https://github.com/BadMagic100/HollowKnight.MagicUI/releases/download/v1.10.9277.8364/MagicUI.zip" \
  "$CACHE_DIR/MagicUI.zip" \
  "eed36275276ea1bc5e8538a7e77a70d4dc47e13e7938585e51575d4d1d946d05"

download \
  "https://github.com/PrashantMohta/Satchel/releases/download/v0.9.4/Satchel.zip" \
  "$CACHE_DIR/Satchel.zip" \
  "8999115b7a8e1f3c3303ccb3fb5fb57d536830bcecd74b4b11d6bf145fdf4e08"

download \
  "https://github.com/fifty-six/HollowKnight.Vasi/releases/download/v2/Vasi.zip" \
  "$CACHE_DIR/Vasi.zip" \
  "b93fa7ecdf40d5f91f942acfd31cd2a5243551720c96e18dde99fd64919162ec"

for name in PlayMaker.dll UnityEngine.dll UnityEngine.CoreModule.dll UnityEngine.ImageConversionModule.dll UnityEngine.InputLegacyModule.dll UnityEngine.TextRenderingModule.dll UnityEngine.UI.dll UnityEngine.UIModule.dll UnityEngine.AnimationModule.dll; do
  cp "$CACHE_DIR/$name" "$REFS_DIR/$name"
done
extract_zip "$CACHE_DIR/moddingapi.v77.linux.zip" "$REFS_DIR"
extract_zip "$CACHE_DIR/MapChanger.zip" "$REFS_DIR/Mods/MapChanger"
extract_zip "$CACHE_DIR/MagicUI.zip" "$REFS_DIR/Mods/MagicUI"
extract_zip "$CACHE_DIR/Satchel.zip" "$REFS_DIR/Mods/Satchel"
extract_zip "$CACHE_DIR/Vasi.zip" "$REFS_DIR/Mods/Vasi"

test -f "$REFS_DIR/Assembly-CSharp.dll"
test -f "$REFS_DIR/MMHOOK_Assembly-CSharp.dll"
test -f "$REFS_DIR/UnityEngine.dll"
test -f "$REFS_DIR/PlayMaker.dll"
test -f "$REFS_DIR/Mods/MapChanger/MapChanger.dll"
test -f "$REFS_DIR/Mods/MagicUI/MagicUI.dll"
echo "Hollow Knight references ready in $REFS_DIR"
