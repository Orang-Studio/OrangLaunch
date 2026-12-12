#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "${SCRIPT_DIR}/../.." && pwd)"

VERSION="$(sed -n 's/^CURRENT_VERSION = "\(.*\)"/\1/p' "${REPO_ROOT}/launcher.py" | head -n 1)"
VERSION="${VERSION:-10.0.0}"
ARCH=""
MODE="auto"
DIST_DIR=""
APP_BUNDLE=""
TARBALL=""
OUT_DIR="${REPO_ROOT}/dist/macos"
SIGN_IDENTITY="-"
BUILD_DMG=1
BUILD_VENV=1
PYTHON_BIN=""
export MACOSX_DEPLOYMENT_TARGET="${MACOSX_DEPLOYMENT_TARGET:-12.0}"

while [ $# -gt 0 ]; do
  case "$1" in
    --version)
      VERSION="$2"
      shift 2
      ;;
    --arch)
      ARCH="$2"
      shift 2
      ;;
    --mode)
      MODE="$2"
      shift 2
      ;;
    --app-bundle)
      APP_BUNDLE="$2"
      MODE="bundle"
      shift 2
      ;;
    --dist-dir)
      DIST_DIR="$2"
      MODE="binary"
      shift 2
      ;;
    --tarball)
      TARBALL="$2"
      MODE="binary"
      shift 2
      ;;
    --sign-identity)
      SIGN_IDENTITY="$2"
      shift 2
      ;;
    --python)
      PYTHON_BIN="$2"
      shift 2
      ;;
    --no-dmg)
      BUILD_DMG=0
      shift
      ;;
    --no-venv)
      BUILD_VENV=0
      shift
      ;;
    --out-dir)
      OUT_DIR="$2"
      shift 2
      ;;
    *)
      echo "Unknown option: $1" >&2
      exit 1
      ;;
  esac
done

ARCH="${ARCH:-$(uname -m)}"
case "${ARCH}" in
  x86_64|amd64|x64|intel)
    MAC_ARCH="x86_64"
    ARCH_TAG="x64"
    ;;
  arm64|aarch64|apple-silicon)
    MAC_ARCH="arm64"
    ARCH_TAG="arm64"
    ;;
  *)
    echo "Unsupported macOS architecture: ${ARCH} (expected x86_64 or arm64)" >&2
    exit 1
    ;;
esac

if [ "${MODE}" = "auto" ]; then
  if [ -n "${DIST_DIR}" ] || [ -n "${TARBALL}" ] || [ -d "${REPO_ROOT}/build/launcher.dist" ]; then
    MODE="binary"
  else
    MODE="source"
  fi
fi

if [ -z "${PYTHON_BIN}" ]; then
  for cand in python3.12 python3.13 python3.11 python3; do
    if command -v "${cand}" >/dev/null 2>&1; then
      PYTHON_BIN="$(command -v "${cand}")"
      break
    fi
  done
  PYTHON_BIN="${PYTHON_BIN:-python3}"
fi

WORK_DIR="$(mktemp -d)"
trap 'rm -rf "${WORK_DIR}"' EXIT

mkdir -p "${OUT_DIR}"
APP_DIR="${OUT_DIR}/OrangLauncher.app"
rm -rf "${APP_DIR}"
if [ "${MODE}" = "bundle" ]; then
  # Nuitka-built .app, Qt WebEngine only works from inside a real bundle
  cp -a "${APP_BUNDLE}" "${APP_DIR}"
else
mkdir -p "${APP_DIR}/Contents/MacOS" "${APP_DIR}/Contents/Resources"

sed "s|@VERSION@|${VERSION}|g" "${SCRIPT_DIR}/Info.plist.in" > "${APP_DIR}/Contents/Info.plist"
printf 'APPLORNG' > "${APP_DIR}/Contents/PkgInfo"

ICON_SRC="${REPO_ROOT}/oranglauncher/images/orange.png"
if [ -f "${ICON_SRC}" ]; then
  if command -v sips >/dev/null 2>&1 && command -v iconutil >/dev/null 2>&1; then
    ICONSET_DIR="${WORK_DIR}/oranglauncher.iconset"
    mkdir -p "${ICONSET_DIR}"
    sips -z 16 16     "${ICON_SRC}" --out "${ICONSET_DIR}/icon_16x16.png" >/dev/null
    sips -z 32 32     "${ICON_SRC}" --out "${ICONSET_DIR}/icon_16x16@2x.png" >/dev/null
    sips -z 32 32     "${ICON_SRC}" --out "${ICONSET_DIR}/icon_32x32.png" >/dev/null
    sips -z 64 64     "${ICON_SRC}" --out "${ICONSET_DIR}/icon_32x32@2x.png" >/dev/null
    sips -z 128 128   "${ICON_SRC}" --out "${ICONSET_DIR}/icon_128x128.png" >/dev/null
    sips -z 256 256   "${ICON_SRC}" --out "${ICONSET_DIR}/icon_128x128@2x.png" >/dev/null
    sips -z 256 256   "${ICON_SRC}" --out "${ICONSET_DIR}/icon_256x256.png" >/dev/null
    sips -z 512 512   "${ICON_SRC}" --out "${ICONSET_DIR}/icon_256x256@2x.png" >/dev/null
    sips -z 512 512   "${ICON_SRC}" --out "${ICONSET_DIR}/icon_512x512.png" >/dev/null
    sips -z 1024 1024 "${ICON_SRC}" --out "${ICONSET_DIR}/icon_512x512@2x.png" >/dev/null
    iconutil -c icns "${ICONSET_DIR}" -o "${APP_DIR}/Contents/Resources/oranglauncher.icns"
  else
    cp "${ICON_SRC}" "${APP_DIR}/Contents/Resources/oranglauncher.png"
  fi
fi

if [ "${MODE}" = "binary" ]; then
  PAYLOAD_DIR="${APP_DIR}/Contents/MacOS/runtime"
  mkdir -p "${PAYLOAD_DIR}"
  if [ -n "${DIST_DIR}" ]; then
    cp -a "${DIST_DIR}/." "${PAYLOAD_DIR}/"
  elif [ -n "${TARBALL}" ]; then
    tar -xzf "${TARBALL}" -C "${PAYLOAD_DIR}"
  elif [ -d "${REPO_ROOT}/build/launcher.dist" ]; then
    cp -a "${REPO_ROOT}/build/launcher.dist/." "${PAYLOAD_DIR}/"
  else
    URL="https://github.com/Orang-Studio/OrangLaunch/releases/download/${VERSION}-macOS/launcher_${ARCH_TAG}_macos_${VERSION}.tar.gz"
    ARCHIVE="${WORK_DIR}/launcher_${ARCH_TAG}_macos_${VERSION}.tar.gz"
    curl -fL "${URL}" -o "${ARCHIVE}"
    tar -xzf "${ARCHIVE}" -C "${PAYLOAD_DIR}"
  fi
  chmod -R a+rX "${PAYLOAD_DIR}"
  if [ -f "${PAYLOAD_DIR}/launcher.bin" ]; then
    chmod 0755 "${PAYLOAD_DIR}/launcher.bin"
  fi

  cat <<'EOF' > "${APP_DIR}/Contents/MacOS/oranglauncher"
#!/bin/sh
set -eu
HERE="$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)"
RUNTIME="${HERE}/runtime"
export QT_MAC_WANTS_LAYER="${QT_MAC_WANTS_LAYER:-1}"
exec "${RUNTIME}/launcher.bin" "$@"
EOF
  chmod 0755 "${APP_DIR}/Contents/MacOS/oranglauncher"
else
  RES_DIR="${APP_DIR}/Contents/Resources"
  cp "${REPO_ROOT}/launcher.py" "${RES_DIR}/launcher.py"
  cp -R "${REPO_ROOT}/oranglauncher" "${RES_DIR}/oranglauncher"
  cp "${REPO_ROOT}/LICENSE" "${RES_DIR}/LICENSE"

  if [ "${BUILD_VENV}" -eq 1 ]; then
    "${PYTHON_BIN}" -m venv "${RES_DIR}/venv"
    grep -vi '^nuitka' "${REPO_ROOT}/requirements.txt" | sed '/^[[:space:]]*$/d' > "${WORK_DIR}/reqs.txt"
    "${RES_DIR}/venv/bin/pip" install --no-cache-dir -r "${WORK_DIR}/reqs.txt"
  fi

  cat <<'EOF' > "${APP_DIR}/Contents/MacOS/oranglauncher"
#!/bin/sh
set -eu
HERE="$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)"
RES="${HERE}/../Resources"
export QT_MAC_WANTS_LAYER="${QT_MAC_WANTS_LAYER:-1}"
if [ -x "${RES}/venv/bin/python" ]; then
  exec "${RES}/venv/bin/python" "${RES}/launcher.py" "$@"
fi
for py in /opt/homebrew/bin/python3 /usr/local/bin/python3 python3; do
  if command -v "$py" >/dev/null 2>&1; then
    exec "$py" "${RES}/launcher.py" "$@"
  fi
done
echo "Python 3 not found for OrangLauncher." >&2
exit 1
EOF
  chmod 0755 "${APP_DIR}/Contents/MacOS/oranglauncher"
fi

fi

if command -v codesign >/dev/null 2>&1 && [ -n "${SIGN_IDENTITY}" ]; then
  codesign --force --deep --sign "${SIGN_IDENTITY}" "${APP_DIR}" || true
fi

TAR_OUT="${OUT_DIR}/launcher_${ARCH_TAG}_macos_${VERSION}.tar.gz"
tar -czf "${TAR_OUT}" -C "${OUT_DIR}" "OrangLauncher.app"
echo "Built macOS app bundle: ${APP_DIR}"
echo "Built macOS tarball:    ${TAR_OUT}"

if [ "${BUILD_DMG}" -eq 1 ]; then
  if command -v hdiutil >/dev/null 2>&1; then
    DMG_STAGE="${WORK_DIR}/dmg-stage"
    mkdir -p "${DMG_STAGE}"
    cp -a "${APP_DIR}" "${DMG_STAGE}/"
    ln -s /Applications "${DMG_STAGE}/Applications"
    DMG_OUT="${OUT_DIR}/OrangLauncher-${VERSION}-${ARCH_TAG}.dmg"
    rm -f "${DMG_OUT}"
    hdiutil create \
      -volname "OrangLauncher ${VERSION}" \
      -srcfolder "${DMG_STAGE}" \
      -ov \
      -format UDZO \
      "${DMG_OUT}"
    echo "Built macOS disk image: ${DMG_OUT}"
  else
    echo "hdiutil not available on this host; skipped .dmg creation (app bundle and tarball are ready in ${OUT_DIR})."
  fi
fi
