#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "${SCRIPT_DIR}/../.." && pwd)"

VERSION="$(sed -n 's/^CURRENT_VERSION = "\(.*\)"/\1/p' "${REPO_ROOT}/launcher.py" | head -n 1)"
VERSION="${VERSION:-10.0.0}"
ARCH=""
TARBALL=""
DIST_DIR=""
SOURCE_MODE=0
OUT_DIR="${REPO_ROOT}/dist/debian"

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
    --source)
      SOURCE_MODE=1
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

if [ -z "${ARCH}" ]; then
  if command -v dpkg >/dev/null 2>&1; then
    ARCH="$(dpkg --print-architecture)"
  else
    ARCH="$(uname -m)"
  fi
fi

case "${ARCH}" in
  amd64|x86_64|x64)
    DEB_ARCH="amd64"
    TARBALL_ARCH="x64"
    ;;
  i386|i686|x86)
    DEB_ARCH="i386"
    TARBALL_ARCH="x86"
    ;;
  arm64|aarch64)
    DEB_ARCH="arm64"
    TARBALL_ARCH="arm64"
    ;;
  riscv64)
    DEB_ARCH="riscv64"
    TARBALL_ARCH="riscv64"
    ;;
  *)
    echo "Unsupported Debian architecture: ${ARCH} (expected amd64, i386, arm64, or riscv64)" >&2
    exit 1
    ;;
esac

WORK_DIR="$(mktemp -d)"
trap 'rm -rf "${WORK_DIR}"' EXIT

STAGE_DIR="${WORK_DIR}/oranglauncher-${VERSION}"
mkdir -p "${STAGE_DIR}/debian/source" "${STAGE_DIR}/payload" "${STAGE_DIR}/assets" "${OUT_DIR}"

cp -a "${SCRIPT_DIR}/control" "${STAGE_DIR}/debian/control"
cp -a "${SCRIPT_DIR}/rules" "${STAGE_DIR}/debian/rules"
sed "1s|^oranglauncher ([^)]*) |oranglauncher (${VERSION}-1) |" "${SCRIPT_DIR}/changelog" > "${STAGE_DIR}/debian/changelog"
cp -a "${SCRIPT_DIR}/copyright" "${STAGE_DIR}/debian/copyright"
cp -a "${SCRIPT_DIR}/install" "${STAGE_DIR}/debian/install"
cp -a "${SCRIPT_DIR}/source/format" "${STAGE_DIR}/debian/source/format"
chmod 0755 "${STAGE_DIR}/debian/rules"

install -Dm644 "${REPO_ROOT}/packaging/assets/oranglauncher.desktop" "${STAGE_DIR}/assets/oranglauncher.desktop"
install -Dm644 "${REPO_ROOT}/packaging/assets/oranglauncher-mime.xml" "${STAGE_DIR}/assets/oranglauncher.xml"

if [ "${SOURCE_MODE}" -eq 1 ]; then
  if ! command -v dpkg-deb >/dev/null 2>&1; then
    echo "dpkg-deb is required for --source Debian builds." >&2
    exit 1
  fi
  PKG_ROOT="${WORK_DIR}/pkgroot"
  mkdir -p \
    "${PKG_ROOT}/DEBIAN" \
    "${PKG_ROOT}/usr/bin" \
    "${PKG_ROOT}/usr/share/oranglauncher" \
    "${PKG_ROOT}/usr/share/applications" \
    "${PKG_ROOT}/usr/share/mime/packages" \
    "${PKG_ROOT}/usr/share/icons/hicolor/256x256/apps" \
    "${PKG_ROOT}/usr/share/doc/oranglauncher"

  cp "${REPO_ROOT}/launcher.py" "${PKG_ROOT}/usr/share/oranglauncher/launcher.py"
  cp -a "${REPO_ROOT}/oranglauncher" "${PKG_ROOT}/usr/share/oranglauncher/oranglauncher"
  if command -v python3 >/dev/null 2>&1 && python3 -m pip --version >/dev/null 2>&1; then
    mkdir -p "${PKG_ROOT}/usr/share/oranglauncher/vendor"
    python3 -m pip install --no-deps --no-compile --target "${PKG_ROOT}/usr/share/oranglauncher/vendor" minecraft_launcher_lib || true
  fi
  chmod -R a+rX "${PKG_ROOT}/usr/share/oranglauncher"

  install -Dm644 "${STAGE_DIR}/assets/oranglauncher.desktop" "${PKG_ROOT}/usr/share/applications/oranglauncher.desktop"
  install -Dm644 "${STAGE_DIR}/assets/oranglauncher.xml" "${PKG_ROOT}/usr/share/mime/packages/oranglauncher.xml"
  install -Dm644 "${REPO_ROOT}/oranglauncher/images/orange.png" "${PKG_ROOT}/usr/share/icons/hicolor/256x256/apps/oranglauncher.png"
  install -Dm644 "${STAGE_DIR}/debian/copyright" "${PKG_ROOT}/usr/share/doc/oranglauncher/copyright"

  cat <<'EOF' > "${PKG_ROOT}/usr/bin/oranglauncher"
#!/bin/sh
set -eu
DATADIR="/usr/share/oranglauncher"
if [ -d "${DATADIR}/vendor" ]; then
  export PYTHONPATH="${DATADIR}/vendor${PYTHONPATH:+:${PYTHONPATH}}"
fi
exec python3 "${DATADIR}/launcher.py" "$@"
EOF
  chmod 0755 "${PKG_ROOT}/usr/bin/oranglauncher"

  INSTALLED_SIZE="$(du -sk "${PKG_ROOT}/usr" | awk '{print $1}')"
  cat <<EOF > "${PKG_ROOT}/DEBIAN/control"
Package: oranglauncher
Version: ${VERSION}-1
Section: games
Priority: optional
Architecture: ${DEB_ARCH}
Installed-Size: ${INSTALLED_SIZE}
Maintainer: adasjusk <adasjusk@oranges.lt>
Homepage: https://oranges.lt
Depends: python3, python3-pyside6.qtwidgets, python3-pyside6.qtgui, python3-pyside6.qtcore, python3-pyside6.qtnetwork, python3-requests, python3-socks, python3-cryptography
Recommends: python3-pyside6.qtwebenginewidgets, python3-pyside6.qtmultimedia, libglfw3, libopenal1, xdg-utils
Description: Modular Minecraft launcher with modpack and profile management
 OrangLauncher is a modular and customizable Minecraft launcher built with
 Python and PySide6. It supports multi-profile management, Modrinth mrpack
 modpacks, resource packs, shaders, and Microsoft OAuth2 authentication.
EOF

  dpkg-deb --build --root-owner-group "${PKG_ROOT}" "${OUT_DIR}/oranglauncher_${VERSION}-1_${DEB_ARCH}.deb"
  echo "Debian (${DEB_ARCH}, source) package written to ${OUT_DIR}"
  exit 0
fi

if [ -n "${DIST_DIR}" ]; then
  cp -a "${DIST_DIR}/." "${STAGE_DIR}/payload/"
elif [ -n "${TARBALL}" ]; then
  tar -xzf "${TARBALL}" -C "${STAGE_DIR}/payload"
elif [ -d "${REPO_ROOT}/build/launcher.dist" ]; then
  cp -a "${REPO_ROOT}/build/launcher.dist/." "${STAGE_DIR}/payload/"
else
  URL="https://github.com/Orang-Studio/OrangLaunch/releases/download/${VERSION}-Linux/launcher_${TARBALL_ARCH}_linux_${VERSION}.tar.gz"
  ARCHIVE="${WORK_DIR}/launcher_${TARBALL_ARCH}_linux_${VERSION}.tar.gz"
  curl -fL "${URL}" -o "${ARCHIVE}"
  tar -xzf "${ARCHIVE}" -C "${STAGE_DIR}/payload"
fi

ICON_SRC="${REPO_ROOT}/oranglauncher/images/orange.png"
if [ ! -f "${ICON_SRC}" ]; then
  ICON_SRC="${STAGE_DIR}/payload/oranglauncher/images/orange.png"
fi
install -Dm644 "${ICON_SRC}" "${STAGE_DIR}/assets/oranglauncher.png"

HOST_DEB_ARCH="$(dpkg --print-architecture 2>/dev/null || echo "")"
if command -v dpkg-buildpackage >/dev/null 2>&1 && [ "${HOST_DEB_ARCH}" = "${DEB_ARCH}" ]; then
  (
    cd "${STAGE_DIR}"
    dpkg-buildpackage -us -uc -b
  )
  cp -a "${WORK_DIR}"/*.deb "${OUT_DIR}/"
elif command -v dpkg-deb >/dev/null 2>&1; then
  PKG_ROOT="${WORK_DIR}/pkgroot"
  mkdir -p \
    "${PKG_ROOT}/DEBIAN" \
    "${PKG_ROOT}/usr/bin" \
    "${PKG_ROOT}/usr/lib/oranglauncher" \
    "${PKG_ROOT}/usr/share/applications" \
    "${PKG_ROOT}/usr/share/mime/packages" \
    "${PKG_ROOT}/usr/share/icons/hicolor/256x256/apps" \
    "${PKG_ROOT}/usr/share/doc/oranglauncher"

  cp -a "${STAGE_DIR}/payload/." "${PKG_ROOT}/usr/lib/oranglauncher/"
  chmod -R a+rX "${PKG_ROOT}/usr/lib/oranglauncher"
  find "${PKG_ROOT}/usr/lib/oranglauncher" -type d -exec chmod 0755 {} +
  find "${PKG_ROOT}/usr/lib/oranglauncher" -type f -perm /111 -exec chmod 0755 {} +
  find "${PKG_ROOT}/usr/lib/oranglauncher" -type f ! -perm /111 -exec chmod 0644 {} +
  chmod 0755 "${PKG_ROOT}/usr/lib/oranglauncher/launcher.bin"

  install -Dm644 "${STAGE_DIR}/assets/oranglauncher.desktop" "${PKG_ROOT}/usr/share/applications/oranglauncher.desktop"
  install -Dm644 "${STAGE_DIR}/assets/oranglauncher.xml" "${PKG_ROOT}/usr/share/mime/packages/oranglauncher.xml"
  install -Dm644 "${STAGE_DIR}/assets/oranglauncher.png" "${PKG_ROOT}/usr/share/icons/hicolor/256x256/apps/oranglauncher.png"
  install -Dm644 "${STAGE_DIR}/debian/copyright" "${PKG_ROOT}/usr/share/doc/oranglauncher/copyright"

  cat <<'EOF' > "${PKG_ROOT}/usr/bin/oranglauncher"
#!/bin/sh
LIBDIR="/usr/lib/oranglauncher"
for p in "${LIBDIR}/PySide6/Qt/libexec/QtWebEngineProcess" "${LIBDIR}/PySide6/Qt/bin/QtWebEngineProcess" "${LIBDIR}/QtWebEngineProcess" "${LIBDIR}/PySide6/QtWebEngineProcess"; do
  if [ -x "$p" ]; then
    export QTWEBENGINEPROCESS_PATH="${QTWEBENGINEPROCESS_PATH:-$p}"
    break
  fi
done
for r in "${LIBDIR}/PySide6/Qt/resources" "${LIBDIR}" "${LIBDIR}/PySide6/resources"; do
  if [ -f "$r/qtwebengine_resources.pak" ]; then
    export QTWEBENGINE_RESOURCES_PATH="${QTWEBENGINE_RESOURCES_PATH:-$r}"
    break
  fi
done
for l in "${LIBDIR}/PySide6/Qt/translations/qtwebengine_locales" "${LIBDIR}/qtwebengine_locales" "${LIBDIR}/PySide6/Qt/resources/qtwebengine_locales"; do
  if [ -d "$l" ]; then
    export QTWEBENGINE_LOCALES_PATH="${QTWEBENGINE_LOCALES_PATH:-$l}"
    break
  fi
done
exec "${LIBDIR}/launcher.bin" "$@"
EOF
  chmod 0755 "${PKG_ROOT}/usr/bin/oranglauncher"

  INSTALLED_SIZE="$(du -sk "${PKG_ROOT}/usr" | awk '{print $1}')"
  cat <<EOF > "${PKG_ROOT}/DEBIAN/control"
Package: oranglauncher
Version: ${VERSION}-1
Section: games
Priority: optional
Architecture: ${DEB_ARCH}
Installed-Size: ${INSTALLED_SIZE}
Maintainer: adasjusk <adasjusk@oranges.lt>
Homepage: https://oranges.lt
Depends: libc6, libgl1, libegl1, libxkbcommon0, libxkbcommon-x11-0, libfontconfig1, libdbus-1-3, libnss3, libxcomposite1, libxdamage1, libxrandr2, libxtst6, libasound2t64 | libasound2, libpulse0, libpci3, libxcb-cursor0, libxcb-icccm4, libxcb-image0, libxcb-keysyms1, libxcb-render-util0, libxcb-shape0, libxcb-xkb1
Description: Modular Minecraft launcher with modpack and profile management
 OrangLauncher is a modular and customizable Minecraft launcher built with
 Python and PySide6. It supports multi-profile management, Modrinth mrpack
 modpacks, resource packs, shaders, and Microsoft OAuth2 authentication.
EOF

  dpkg-deb --build --root-owner-group "${PKG_ROOT}" "${OUT_DIR}/oranglauncher_${VERSION}-1_${DEB_ARCH}.deb"
else
  echo "Neither dpkg-buildpackage nor dpkg-deb found." >&2
  exit 1
fi

echo "Debian (${DEB_ARCH}) package written to ${OUT_DIR}"
