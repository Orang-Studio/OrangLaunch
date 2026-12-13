%global debug_package %{nil}
%global _build_id_links none
%global __brp_strip %{nil}
%global __brp_strip_static_archive %{nil}
%global __brp_strip_comment_note %{nil}
%global __brp_check_rpaths %{nil}

Name:           oranglauncher
Version:        10.1.0
Release:        1%{?dist}
Summary:        Modular Minecraft launcher with modpack and profile management
License:        GPL-3.0-or-later
URL:            https://oranges.lt
Packager:       adasjusk <adasjusk@oranges.lt>
ExclusiveArch:  x86_64 %{ix86} aarch64 riscv64

%ifarch x86_64
%global orang_arch x64
%endif
%ifarch %{ix86}
%global orang_arch x86
%endif
%ifarch aarch64
%global orang_arch arm64
%endif
%ifarch riscv64
%global orang_arch riscv64
%endif

Source0:        https://github.com/Orang-Studio/OrangLaunch/releases/download/%{version}/launcher_%{orang_arch}_linux_%{version}.tar.gz
Source1:        https://raw.githubusercontent.com/Orang-Studio/OrangLaunch/%{version}/LICENSE
Source2:        https://raw.githubusercontent.com/Orang-Studio/OrangLaunch/%{version}/oranglauncher/images/orange.png
Source3:        https://raw.githubusercontent.com/Orang-Studio/OrangLaunch/%{version}/packaging/assets/oranglauncher.desktop
Source4:        https://raw.githubusercontent.com/Orang-Studio/OrangLaunch/%{version}/packaging/assets/oranglauncher-mime.xml

AutoReqProv:    no

BuildRequires:  desktop-file-utils
BuildRequires:  gzip
BuildRequires:  tar

Requires:       alsa-lib
Requires:       dbus-libs
Requires:       fontconfig
Requires:       glibc
Requires:       libXcomposite
Requires:       libXdamage
Requires:       libXrandr
Requires:       libXtst
Requires:       libglvnd-opengl
Requires:       libxcb
Requires:       libxkbcommon
Requires:       libxkbcommon-x11
Requires:       mesa-libEGL
Requires:       mesa-libGL
Requires:       nss
Requires:       pciutils-libs
Requires:       pulseaudio-libs
Requires:       xcb-util-cursor
Requires:       xcb-util-image
Requires:       xcb-util-keysyms
Requires:       xcb-util-renderutil
Requires:       xcb-util-wm

%description
OrangLauncher is a modular Minecraft launcher featuring profile management,
Modrinth mrpack support, resource pack and shader management, and Microsoft
OAuth2 authentication.

%prep
%setup -q -c -n %{name}-%{version}
cp -p %{SOURCE1} LICENSE

%build

%install
install -dm755 %{buildroot}%{_libdir}/%{name}
install -dm755 %{buildroot}%{_bindir}
cp -a . %{buildroot}%{_libdir}/%{name}/
rm -f %{buildroot}%{_libdir}/%{name}/LICENSE
chmod -R a+rX %{buildroot}%{_libdir}/%{name}
find %{buildroot}%{_libdir}/%{name} -type d -exec chmod 0755 {} +
find %{buildroot}%{_libdir}/%{name} -type f -perm /111 -exec chmod 0755 {} +
find %{buildroot}%{_libdir}/%{name} -type f ! -perm /111 -exec chmod 0644 {} +
chmod 0755 %{buildroot}%{_libdir}/%{name}/launcher.bin

cat <<'EOF' > %{buildroot}%{_bindir}/%{name}
#!/bin/sh
LIBDIR="%{_libdir}/%{name}"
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
chmod 0755 %{buildroot}%{_bindir}/%{name}

desktop-file-install \
    --dir=%{buildroot}%{_datadir}/applications \
    %{SOURCE3}
install -Dm644 %{SOURCE4} %{buildroot}%{_datadir}/mime/packages/%{name}.xml
install -Dm644 %{SOURCE2} %{buildroot}%{_datadir}/icons/hicolor/256x256/apps/%{name}.png
install -Dm644 %{SOURCE2} %{buildroot}%{_datadir}/pixmaps/%{name}.png

%check
desktop-file-validate %{buildroot}%{_datadir}/applications/%{name}.desktop

%files
%license LICENSE
%{_bindir}/%{name}
%{_libdir}/%{name}/
%{_datadir}/applications/%{name}.desktop
%{_datadir}/mime/packages/%{name}.xml
%{_datadir}/icons/hicolor/256x256/apps/%{name}.png
%{_datadir}/pixmaps/%{name}.png

%changelog
* Sun Dec 13 2026 adasjusk <adasjusk@oranges.lt> - 10.1.0-1
- Release 10.1.0, game install and launch no longer need minecraft-launcher-lib

* Sat Dec 12 2026 adasjusk <adasjusk@oranges.lt> - 10.0.0-1
- Release 10.0.0 with standalone PySide6 and QtWebEngine Linux bundle

* Thu Dec 10 2026 adasjusk <adasjusk@oranges.lt> - 9.5.0-1
- Initial Fedora package for OrangLauncher 9.5.0
