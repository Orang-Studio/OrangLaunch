EAPI=8

inherit desktop xdg

DESCRIPTION="Modular Minecraft launcher with modpack and profile management"
HOMEPAGE="https://oranges.lt https://github.com/Orang-Studio/OrangLaunch"
SRC_URI="
	amd64? ( https://github.com/Orang-Studio/OrangLaunch/releases/download/${PV}/launcher_x64_linux_${PV}.tar.gz -> ${P}-linux-x64.tar.gz )
	x86? ( https://github.com/Orang-Studio/OrangLaunch/releases/download/${PV}/launcher_x86_linux_${PV}.tar.gz -> ${P}-linux-x86.tar.gz )
	arm64? ( https://github.com/Orang-Studio/OrangLaunch/releases/download/${PV}/launcher_arm64_linux_${PV}.tar.gz -> ${P}-linux-arm64.tar.gz )
	riscv? ( https://github.com/Orang-Studio/OrangLaunch/releases/download/${PV}/launcher_riscv64_linux_${PV}.tar.gz -> ${P}-linux-riscv64.tar.gz )
"
S="${WORKDIR}"

LICENSE="GPL-3+"
SLOT="0"
KEYWORDS="-* ~amd64 ~x86 ~arm64 ~riscv"
RESTRICT="mirror strip test"

QA_PREBUILT="opt/oranglauncher/*"

RDEPEND="
	dev-libs/nss
	media-libs/alsa-lib
	media-libs/fontconfig
	media-libs/libglvnd
	media-libs/libpulse
	media-libs/mesa
	sys-apps/dbus
	sys-apps/pciutils
	sys-libs/glibc
	x11-libs/libXcomposite
	x11-libs/libXdamage
	x11-libs/libXrandr
	x11-libs/libXtst
	x11-libs/libxcb
	x11-libs/libxkbcommon[X]
	x11-libs/xcb-util-cursor
	x11-libs/xcb-util-image
	x11-libs/xcb-util-keysyms
	x11-libs/xcb-util-renderutil
	x11-libs/xcb-util-wm
"

src_install() {
	insinto /opt/oranglauncher
	doins -r .

	fperms 0755 /opt/oranglauncher/launcher.bin
	find "${ED}/opt/oranglauncher" -type f -name QtWebEngineProcess -exec chmod 0755 {} +

	dodir /usr/bin
	cat <<'EOF' > "${ED}/usr/bin/oranglauncher" || die
#!/bin/sh
LIBDIR="/opt/oranglauncher"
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
	fperms 0755 /usr/bin/oranglauncher

	if [[ -f "${S}/oranglauncher/images/orange.png" ]]; then
		newicon -s 256 "${S}/oranglauncher/images/orange.png" oranglauncher.png
	fi

	make_desktop_entry \
		"oranglauncher %f" \
		"OrangLauncher" \
		"oranglauncher" \
		"Game;" \
		"GenericName=Minecraft Launcher\nMimeType=application/x-modrinth-modpack+zip;application/x-orangpack;\nStartupWMClass=oranglauncher"

	dodir /usr/share/mime/packages
	cat <<'EOF' > "${ED}/usr/share/mime/packages/oranglauncher.xml" || die
<?xml version="1.0" encoding="UTF-8"?>
<mime-info xmlns="http://www.freedesktop.org/standards/shared-mime-info">
  <mime-type type="application/x-modrinth-modpack+zip">
    <comment>Modrinth Modpack</comment>
    <comment xml:lang="lt">Modrinth modpaketas</comment>
    <icon name="oranglauncher"/>
    <glob pattern="*.mrpack"/>
  </mime-type>
</mime-info>
EOF
}
