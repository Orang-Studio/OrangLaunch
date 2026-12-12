#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "${SCRIPT_DIR}/../.." && pwd)"

VERSION="$(sed -n 's/^CURRENT_VERSION = "\(.*\)"/\1/p' "${REPO_ROOT}/launcher.py" | head -n 1)"
VERSION="${VERSION:-10.0.0}"
ARCH=""
TARBALL=""
DIST_DIR=""
OUT_DIR="${REPO_ROOT}/dist/appimage"
APPIMAGETOOL="${APPIMAGETOOL:-}"
DOWNLOAD_TOOL=0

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
    --tarball)
      TARBALL="$2"
      shift 2
      ;;
    --dist-dir)
      DIST_DIR="$2"
      shift 2
      ;;
    --out-dir)
      OUT_DIR="$2"
      shift 2
      ;;
    --appimagetool)
      APPIMAGETOOL="$2"
      shift 2
      ;;
    --download-appimagetool)
      DOWNLOAD_TOOL=1
      shift
      ;;
    *)
      echo "Unknown option: $1" >&2
      exit 1
      ;;
  esac
done

ARCH="${ARCH:-$(uname -m)}"
case "${ARCH}" in
  x86_64|amd64|x64)
    APPIMAGE_ARCH="x86_64"
    TARBALL_ARCH="x64"
    ;;
  i386|i686|x86)
    APPIMAGE_ARCH="i686"
    TARBALL_ARCH="x86"
    ;;
  aarch64|arm64)
    APPIMAGE_ARCH="aarch64"
    TARBALL_ARCH="arm64"
    ;;
  riscv64)
    APPIMAGE_ARCH="riscv64"
    TARBALL_ARCH="riscv64"
    ;;
  *)
    echo "Unsupported AppImage architecture: ${ARCH} (expected x86_64, i686, aarch64, or riscv64)" >&2
    exit 1
    ;;
esac

WORK_DIR="$(mktemp -d)"
trap 'rm -rf "${WORK_DIR}"' EXIT

APPDIR="${WORK_DIR}/OrangLauncher.AppDir"
mkdir -p \
  "${APPDIR}/usr/bin" \
  "${APPDIR}/usr/lib/oranglauncher" \
  "${APPDIR}/usr/share/applications" \
  "${APPDIR}/usr/share/icons/hicolor/256x256/apps" \
  "${APPDIR}/usr/share/mime/packages" \
  "${APPDIR}/usr/share/metainfo" \
  "${OUT_DIR}"

if [ -n "${DIST_DIR}" ]; then
  cp -a "${DIST_DIR}/." "${APPDIR}/usr/lib/oranglauncher/"
elif [ -n "${TARBALL}" ]; then
  tar -xzf "${TARBALL}" -C "${APPDIR}/usr/lib/oranglauncher"
elif [ -d "${REPO_ROOT}/build/launcher.dist" ]; then
  cp -a "${REPO_ROOT}/build/launcher.dist/." "${APPDIR}/usr/lib/oranglauncher/"
else
  URL="https://github.com/Orang-Studio/OrangLaunch/releases/download/${VERSION}-Linux/launcher_${TARBALL_ARCH}_linux_${VERSION}.tar.gz"
  ARCHIVE="${WORK_DIR}/launcher_${TARBALL_ARCH}_linux_${VERSION}.tar.gz"
  curl -fL "${URL}" -o "${ARCHIVE}"
  tar -xzf "${ARCHIVE}" -C "${APPDIR}/usr/lib/oranglauncher"
fi

chmod -R a+rX "${APPDIR}/usr/lib/oranglauncher"
find "${APPDIR}/usr/lib/oranglauncher" -type d -exec chmod 0755 {} +
find "${APPDIR}/usr/lib/oranglauncher" -type f -perm /111 -exec chmod 0755 {} +
find "${APPDIR}/usr/lib/oranglauncher" -type f ! -perm /111 -exec chmod 0644 {} +
chmod 0755 "${APPDIR}/usr/lib/oranglauncher/launcher.bin"

ln -sf ../lib/oranglauncher/launcher.bin "${APPDIR}/usr/bin/oranglauncher"

install -Dm755 "${SCRIPT_DIR}/AppRun" "${APPDIR}/AppRun"
install -Dm644 "${REPO_ROOT}/packaging/assets/oranglauncher.desktop" "${APPDIR}/oranglauncher.desktop"
install -Dm644 "${REPO_ROOT}/packaging/assets/oranglauncher.desktop" "${APPDIR}/usr/share/applications/oranglauncher.desktop"
install -Dm644 "${REPO_ROOT}/packaging/assets/oranglauncher-mime.xml" "${APPDIR}/usr/share/mime/packages/oranglauncher.xml"
install -Dm644 "${REPO_ROOT}/packaging/flatpak/lt.oranges.OrangLauncher.metainfo.xml" "${APPDIR}/usr/share/metainfo/lt.oranges.OrangLauncher.metainfo.xml"

ICON_SRC="${REPO_ROOT}/oranglauncher/images/orange.png"
if [ ! -f "${ICON_SRC}" ]; then
  ICON_SRC="${APPDIR}/usr/lib/oranglauncher/oranglauncher/images/orange.png"
fi
install -Dm644 "${ICON_SRC}" "${APPDIR}/oranglauncher.png"
install -Dm644 "${ICON_SRC}" "${APPDIR}/usr/share/icons/hicolor/256x256/apps/oranglauncher.png"
ln -sf oranglauncher.png "${APPDIR}/.DirIcon"

if [ -z "${APPIMAGETOOL}" ]; then
  if command -v appimagetool >/dev/null 2>&1; then
    APPIMAGETOOL="$(command -v appimagetool)"
  elif [ "${DOWNLOAD_TOOL}" -eq 1 ]; then
    TOOL_ARCH="$(uname -m)"
    APPIMAGETOOL="${WORK_DIR}/appimagetool-${TOOL_ARCH}.AppImage"
    curl -fL "https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-${TOOL_ARCH}.AppImage" -o "${APPIMAGETOOL}"
    chmod 0755 "${APPIMAGETOOL}"
  else
    echo "appimagetool not found. Install appimagetool or pass --download-appimagetool." >&2
    exit 1
  fi
fi

OUTPUT_FILE="${OUT_DIR}/OrangLauncher-${VERSION}-${APPIMAGE_ARCH}.AppImage"
ARCH="${APPIMAGE_ARCH}" "${APPIMAGETOOL}" "${APPDIR}" "${OUTPUT_FILE}"
chmod 0755 "${OUTPUT_FILE}"
echo "Built ${OUTPUT_FILE}"
