#!/bin/sh
set -eu

SCRIPT_DIR="$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)"
REPO_ROOT="$(CDPATH= cd -- "${SCRIPT_DIR}/../.." && pwd)"

VERSION="$(sed -n 's/^CURRENT_VERSION = "\(.*\)"/\1/p' "${REPO_ROOT}/launcher.py" | head -n 1 || true)"
VERSION="${VERSION:-10.0.0}"
ARCH="amd64"
MODE="auto"
TARBALL=""
DIST_DIR=""
OUT_DIR="${REPO_ROOT}/dist/freebsd"
ABI=""
PYTHON_BIN=""
VENDOR_MLIB=1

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
    --tarball)
      TARBALL="$2"
      MODE="binary"
      shift 2
      ;;
    --dist-dir)
      DIST_DIR="$2"
      MODE="binary"
      shift 2
      ;;
    --abi)
      ABI="$2"
      shift 2
      ;;
    --python)
      PYTHON_BIN="$2"
      shift 2
      ;;
    --no-vendor-mlib)
      VENDOR_MLIB=0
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

case "${ARCH}" in
  amd64|x86_64|x64)
    FBSD_ARCH="amd64"
    TARBALL_ARCH="x64"
    ;;
  aarch64|arm64)
    FBSD_ARCH="aarch64"
    TARBALL_ARCH="arm64"
    ;;
  *)
    echo "Unsupported FreeBSD arch: ${ARCH} (expected amd64 or aarch64)" >&2
    exit 1
    ;;
esac

if [ -z "${ABI}" ]; then
  if command -v pkg >/dev/null 2>&1; then
    ABI="$(pkg config ABI 2>/dev/null || true)"
  fi
  if [ -z "${ABI}" ]; then
    if [ "$(uname -s 2>/dev/null || echo '')" = "FreeBSD" ]; then
      FBSD_MAJOR="$(uname -r 2>/dev/null | cut -d. -f1 | tr -cd '0-9')"
    else
      FBSD_MAJOR="14"
    fi
    FBSD_MAJOR="${FBSD_MAJOR:-14}"
    ABI="FreeBSD:${FBSD_MAJOR}:${FBSD_ARCH}"
  fi
fi

if [ "${MODE}" = "auto" ]; then
  if [ -n "${DIST_DIR}" ] || [ -n "${TARBALL}" ] || [ -d "${REPO_ROOT}/build/launcher.dist" ]; then
    MODE="binary"
  else
    MODE="source"
  fi
fi

if [ -z "${PYTHON_BIN}" ]; then
  for cand in python3.12 python3.11 python3.13 python3; do
    if command -v "${cand}" >/dev/null 2>&1; then
      PYTHON_BIN="$(command -v "${cand}")"
      break
    fi
  done
  PYTHON_BIN="${PYTHON_BIN:-/usr/local/bin/python3.11}"
fi

PY_FLAVOR="$(basename "${PYTHON_BIN}" | sed -n 's/^python\([0-9]*\)\.\([0-9]*\).*/py\1\2/p')"
PY_FLAVOR="${PY_FLAVOR:-py311}"

WORK_DIR="$(mktemp -d)"
trap 'rm -rf "${WORK_DIR}"' EXIT

STAGE_DIR="${WORK_DIR}/stage"
mkdir -p \
  "${STAGE_DIR}/usr/local/bin" \
  "${STAGE_DIR}/usr/local/share/applications" \
  "${STAGE_DIR}/usr/local/share/mime/packages" \
  "${STAGE_DIR}/usr/local/share/icons/hicolor/256x256/apps" \
  "${STAGE_DIR}/usr/local/share/licenses/oranglauncher-${VERSION}" \
  "${OUT_DIR}"

if [ "${MODE}" = "binary" ]; then
  mkdir -p "${STAGE_DIR}/usr/local/lib/oranglauncher"
  if [ -n "${DIST_DIR}" ]; then
    cp -R "${DIST_DIR}/." "${STAGE_DIR}/usr/local/lib/oranglauncher/"
  elif [ -n "${TARBALL}" ]; then
    tar -xzf "${TARBALL}" -C "${STAGE_DIR}/usr/local/lib/oranglauncher"
  elif [ -d "${REPO_ROOT}/build/launcher.dist" ]; then
    cp -R "${REPO_ROOT}/build/launcher.dist/." "${STAGE_DIR}/usr/local/lib/oranglauncher/"
  else
    URL="https://github.com/Orang-Studio/OrangLaunch/releases/download/${VERSION}-FreeBSD/launcher_${TARBALL_ARCH}_freebsd_${VERSION}.tar.gz"
    ARCHIVE="${WORK_DIR}/launcher_${TARBALL_ARCH}_freebsd_${VERSION}.tar.gz"
    fetch -o "${ARCHIVE}" "${URL}" 2>/dev/null || curl -fL "${URL}" -o "${ARCHIVE}"
    tar -xzf "${ARCHIVE}" -C "${STAGE_DIR}/usr/local/lib/oranglauncher"
  fi
  chmod -R a+rX "${STAGE_DIR}/usr/local/lib/oranglauncher"
  find "${STAGE_DIR}/usr/local/lib/oranglauncher" -type d -exec chmod 0755 {} +
  find "${STAGE_DIR}/usr/local/lib/oranglauncher" -type f -perm -100 -exec chmod 0755 {} +
  find "${STAGE_DIR}/usr/local/lib/oranglauncher" -type f ! -perm -100 -exec chmod 0644 {} +
  if [ -f "${STAGE_DIR}/usr/local/lib/oranglauncher/launcher.bin" ]; then
    chmod 0755 "${STAGE_DIR}/usr/local/lib/oranglauncher/launcher.bin"
  fi

  cat <<'EOF' > "${STAGE_DIR}/usr/local/bin/oranglauncher"
#!/bin/sh
set -eu
LIBDIR="/usr/local/lib/oranglauncher"
for p in \
  "${LIBDIR}/PySide6/Qt/libexec/QtWebEngineProcess" \
  "${LIBDIR}/PySide6/Qt/bin/QtWebEngineProcess" \
  "${LIBDIR}/QtWebEngineProcess" \
  "/usr/local/libexec/qt6/QtWebEngineProcess"
do
  if [ -x "$p" ]; then
    export QTWEBENGINEPROCESS_PATH="${QTWEBENGINEPROCESS_PATH:-$p}"
    break
  fi
done
for r in \
  "${LIBDIR}/PySide6/Qt/resources" \
  "${LIBDIR}" \
  "/usr/local/share/qt6/resources"
do
  if [ -f "$r/qtwebengine_resources.pak" ]; then
    export QTWEBENGINE_RESOURCES_PATH="${QTWEBENGINE_RESOURCES_PATH:-$r}"
    break
  fi
done
for l in \
  "${LIBDIR}/PySide6/Qt/translations/qtwebengine_locales" \
  "${LIBDIR}/qtwebengine_locales" \
  "/usr/local/share/qt6/translations/qtwebengine_locales"
do
  if [ -d "$l" ]; then
    export QTWEBENGINE_LOCALES_PATH="${QTWEBENGINE_LOCALES_PATH:-$l}"
    break
  fi
done
exec "${LIBDIR}/launcher.bin" "$@"
EOF
  chmod 0755 "${STAGE_DIR}/usr/local/bin/oranglauncher"
else
  DATADIR="${STAGE_DIR}/usr/local/share/oranglauncher"
  mkdir -p "${DATADIR}"
  cp "${REPO_ROOT}/launcher.py" "${DATADIR}/launcher.py"
  cp -R "${REPO_ROOT}/oranglauncher" "${DATADIR}/oranglauncher"
  if [ "${VENDOR_MLIB}" -eq 1 ]; then
    mkdir -p "${DATADIR}/vendor"
    if "${PYTHON_BIN}" -m pip --version >/dev/null 2>&1; then
      "${PYTHON_BIN}" -m pip install --no-deps --no-compile --target "${DATADIR}/vendor" minecraft_launcher_lib || true
    fi
  fi
  chmod -R a+rX "${DATADIR}"
  sed \
    -e "s|%%PREFIX%%|/usr/local|g" \
    -e "s|%%DATADIR%%|/usr/local/share/oranglauncher|g" \
    -e "s|%%PYTHON_CMD%%|${PYTHON_BIN}|g" \
    "${SCRIPT_DIR}/port/files/oranglauncher.in" > "${STAGE_DIR}/usr/local/bin/oranglauncher"
  chmod 0755 "${STAGE_DIR}/usr/local/bin/oranglauncher"
fi

cp "${REPO_ROOT}/packaging/assets/oranglauncher.desktop" "${STAGE_DIR}/usr/local/share/applications/oranglauncher.desktop"
cp "${REPO_ROOT}/packaging/assets/oranglauncher-mime.xml" "${STAGE_DIR}/usr/local/share/mime/packages/oranglauncher.xml"
cp "${REPO_ROOT}/oranglauncher/images/orange.png" "${STAGE_DIR}/usr/local/share/icons/hicolor/256x256/apps/oranglauncher.png"
cp "${REPO_ROOT}/LICENSE" "${STAGE_DIR}/usr/local/share/licenses/oranglauncher-${VERSION}/LICENSE"
chmod 0644 \
  "${STAGE_DIR}/usr/local/share/applications/oranglauncher.desktop" \
  "${STAGE_DIR}/usr/local/share/mime/packages/oranglauncher.xml" \
  "${STAGE_DIR}/usr/local/share/icons/hicolor/256x256/apps/oranglauncher.png" \
  "${STAGE_DIR}/usr/local/share/licenses/oranglauncher-${VERSION}/LICENSE"

PLIST_FILE="${WORK_DIR}/pkg-plist"
(
  cd "${STAGE_DIR}/usr/local"
  find . -type f -o -type l | sed 's|^\./||' | sort
) > "${PLIST_FILE}"

FLATSIZE="$(du -sk "${STAGE_DIR}/usr/local" | awk '{print $1 * 1024}')"
MANIFEST_FILE="${WORK_DIR}/+MANIFEST"

if [ "${MODE}" = "binary" ]; then
  DEPS_BLOCK='deps: {
  "openjdk21": {origin: "java/openjdk21", version: "21"},
  "glfw": {origin: "graphics/glfw", version: "3"},
  "openal-soft": {origin: "audio/openal-soft", version: "1"},
  "xdg-utils": {origin: "devel/xdg-utils", version: "1"}
}'
else
  DEPS_BLOCK="deps: {
  \"${PY_FLAVOR}-pyside6\": {origin: \"devel/pyside6\", version: \"6\"},
  \"${PY_FLAVOR}-requests\": {origin: \"www/py-requests\", version: \"2\"},
  \"${PY_FLAVOR}-pysocks\": {origin: \"net/py-pysocks\", version: \"1\"},
  \"${PY_FLAVOR}-cryptography\": {origin: \"security/py-cryptography\", version: \"41\"},
  \"openjdk21\": {origin: \"java/openjdk21\", version: \"21\"},
  \"glfw\": {origin: \"graphics/glfw\", version: \"3\"},
  \"openal-soft\": {origin: \"audio/openal-soft\", version: \"1\"},
  \"xdg-utils\": {origin: \"devel/xdg-utils\", version: \"1\"}
}"
fi

cat <<EOF > "${MANIFEST_FILE}"
name: "oranglauncher"
origin: "games/oranglauncher"
version: "${VERSION}"
comment: "Modular Minecraft launcher with modpack and profile management"
maintainer: "adasjusk <adasjusk@oranges.lt>"
www: "https://oranges.lt"
abi: "${ABI}"
arch: "${ABI}"
prefix: "/usr/local"
flatsize: ${FLATSIZE}
licenselogic: "single"
licenses: ["GPLv3+"]
categories: ["games", "python"]
desc: <<EOD
OrangLauncher is a modular and customizable Minecraft launcher built with
Python and PySide6. It supports multi-profile and instance management,
Modrinth (.mrpack) modpacks, resource packs, shaders, FreeBSD OpenJDK
integration, LWJGL 3 FreeBSD natives, and Microsoft OAuth2 authentication.
EOD
${DEPS_BLOCK}
scripts: {
  post-install: <<EOD
if command -v update-desktop-database >/dev/null 2>&1; then
  update-desktop-database -q /usr/local/share/applications || true
fi
if command -v update-mime-database >/dev/null 2>&1; then
  update-mime-database /usr/local/share/mime >/dev/null 2>&1 || true
fi
if command -v gtk-update-icon-cache >/dev/null 2>&1; then
  gtk-update-icon-cache -q -t -f /usr/local/share/icons/hicolor || true
fi
EOD
  post-deinstall: <<EOD
if command -v update-desktop-database >/dev/null 2>&1; then
  update-desktop-database -q /usr/local/share/applications || true
fi
if command -v update-mime-database >/dev/null 2>&1; then
  update-mime-database /usr/local/share/mime >/dev/null 2>&1 || true
fi
EOD
}
EOF

if command -v pkg >/dev/null 2>&1; then
  pkg create -m "${WORK_DIR}" -r "${STAGE_DIR}" -p "${PLIST_FILE}" -o "${OUT_DIR}"
  echo "FreeBSD package created in ${OUT_DIR} (mode=${MODE}, abi=${ABI})"
else
  STAGE_TAR="${OUT_DIR}/oranglauncher_${FBSD_ARCH}_freebsd_${VERSION}_stage.tar.gz"
  tar -czf "${STAGE_TAR}" -C "${STAGE_DIR}/usr/local" .
  cp "${MANIFEST_FILE}" "${OUT_DIR}/+MANIFEST"
  cp "${PLIST_FILE}" "${OUT_DIR}/pkg-plist"
  echo "FreeBSD 'pkg' tool not found on host; wrote staged tarball (${STAGE_TAR}), +MANIFEST, and pkg-plist to ${OUT_DIR}."
  echo "Run on FreeBSD: pkg create -m <manifest_dir> -r <stage_dir> -p pkg-plist -o ."
fi
