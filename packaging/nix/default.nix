{
  lib,
  stdenv,
  fetchurl,
  autoPatchelfHook,
  makeDesktopItem,
  copyDesktopItems,
  alsa-lib,
  cups,
  dbus,
  expat,
  fontconfig,
  freetype,
  glib,
  glibc,
  libGL,
  libdrm,
  libglvnd,
  libpulseaudio,
  libxkbcommon,
  mesa,
  nspr,
  nss,
  pciutils,
  systemd,
  wayland,
  xorg,
  zlib,
  zstd,
}:

let
  version = "10.1.0";
  sources = {
    x86_64-linux = {
      archTag = "x64";
      hash = "sha256-WeJWFjm8kXkUtwrLY65kMpSFKXXSZ2PR5EimXJSiiKc=";
    };
    i686-linux = {
      archTag = "x86";
      hash = "sha256-QBMzw2t0H4fX8TWpiyrU8K9vsH4Kmar1r8WOAiKMbUw=";
    };
    aarch64-linux = {
      archTag = "arm64";
      hash = "sha256-PHYxbbt46NIp5qoolcFqhNKDErqGIhZwBaFkjLcols4=";
    };
    riscv64-linux = {
      archTag = "riscv64";
      hash = "sha256-9/1zJp5HzDOBMlc6pxD4rEnUX8IME6FjLJT0PvPuYVQ=";
    };
  };
  currentSource =
    sources.${stdenv.hostPlatform.system}
      or (throw "Unsupported system for oranglauncher: ${stdenv.hostPlatform.system}");
  runtimeLibs = [
    stdenv.cc.cc.lib
    alsa-lib
    cups
    dbus
    expat
    fontconfig
    freetype
    glib
    glibc
    libGL
    libdrm
    libglvnd
    libpulseaudio
    libxkbcommon
    mesa
    nspr
    nss
    pciutils
    systemd
    wayland
    xorg.libX11
    xorg.libXcomposite
    xorg.libXdamage
    xorg.libXext
    xorg.libXfixes
    xorg.libXi
    xorg.libXrandr
    xorg.libXrender
    xorg.libXtst
    xorg.libxcb
    xorg.xcbutil
    xorg.xcbutilcursor
    xorg.xcbutilimage
    xorg.xcbutilkeysyms
    xorg.xcbutilrenderutil
    xorg.xcbutilwm
    zlib
    zstd
  ];
in
stdenv.mkDerivation rec {
  pname = "oranglauncher";
  inherit version;

  src = fetchurl {
    url = "https://github.com/Orang-Studio/OrangLaunch/releases/download/${version}/launcher_${currentSource.archTag}_linux_${version}.tar.gz";
    hash = currentSource.hash;
  };

  nativeBuildInputs = [
    autoPatchelfHook
    copyDesktopItems
  ];

  buildInputs = runtimeLibs;

  autoPatchelfIgnoreMissingDeps = [
    "libwayland-egl.so.1"
    "libQt6WaylandClient.so.6"
    "libQt6WaylandEglClientHwIntegration.so.6"
    "libQt6WlShellIntegration.so.6"
  ];

  dontUnpack = true;
  dontConfigure = true;
  dontBuild = true;
  dontStrip = true;

  desktopItems = [
    (makeDesktopItem {
      name = "oranglauncher";
      desktopName = "OrangLauncher";
      genericName = "Minecraft Launcher";
      comment = "Modular Minecraft launcher with modpack and profile management";
      exec = "oranglauncher %f";
      icon = "oranglauncher";
      categories = [ "Game" ];
      keywords = [ "Minecraft" "Launcher" "Modrinth" "MrPack" ];
      mimeTypes = [ "application/x-modrinth-modpack+zip" "application/x-orangpack" ];
      startupWMClass = "oranglauncher";
    })
  ];

  installPhase = ''
    runHook preInstall

    mkdir -p $out/lib/oranglauncher $out/bin $out/share/mime/packages $out/share/icons/hicolor/256x256/apps
    tar -xzf $src -C $out/lib/oranglauncher
    chmod -R u+w,a+rX $out/lib/oranglauncher
    chmod 0755 $out/lib/oranglauncher/launcher.bin

    if [ -f $out/lib/oranglauncher/oranglauncher/images/orange.png ]; then
      install -Dm644 $out/lib/oranglauncher/oranglauncher/images/orange.png $out/share/icons/hicolor/256x256/apps/oranglauncher.png
    fi

    install -Dm644 ${../assets/oranglauncher-mime.xml} $out/share/mime/packages/oranglauncher.xml

    cat <<EOF > $out/bin/oranglauncher
    #!/bin/sh
    LIBDIR="$out/lib/oranglauncher"
    if [ -n "\${LD_LIBRARY_PATH:-}" ] && [ -z "\${LD_LIBRARY_PATH_ORIG:-}" ]; then
      export LD_LIBRARY_PATH_ORIG="\${LD_LIBRARY_PATH}"
    fi
    export LD_LIBRARY_PATH="\${LIBDIR}:\${LIBDIR}/PySide6/Qt/lib:${lib.makeLibraryPath runtimeLibs}\${LD_LIBRARY_PATH:+:\$LD_LIBRARY_PATH}"
    for p in "\${LIBDIR}/PySide6/Qt/libexec/QtWebEngineProcess" "\${LIBDIR}/PySide6/Qt/bin/QtWebEngineProcess" "\${LIBDIR}/QtWebEngineProcess" "\${LIBDIR}/PySide6/QtWebEngineProcess"; do
      if [ -x "\$p" ]; then
        export QTWEBENGINEPROCESS_PATH="\${QTWEBENGINEPROCESS_PATH:-\$p}"
        break
      fi
    done
    for r in "\${LIBDIR}/PySide6/Qt/resources" "\${LIBDIR}" "\${LIBDIR}/PySide6/resources"; do
      if [ -f "\$r/qtwebengine_resources.pak" ]; then
        export QTWEBENGINE_RESOURCES_PATH="\${QTWEBENGINE_RESOURCES_PATH:-\$r}"
        break
      fi
    done
    for l in "\${LIBDIR}/PySide6/Qt/translations/qtwebengine_locales" "\${LIBDIR}/qtwebengine_locales" "\${LIBDIR}/PySide6/Qt/resources/qtwebengine_locales"; do
      if [ -d "\$l" ]; then
        export QTWEBENGINE_LOCALES_PATH="\${QTWEBENGINE_LOCALES_PATH:-\$l}"
        break
      fi
    done
    exec "\${LIBDIR}/launcher.bin" "\$@"
    EOF
    chmod 0755 $out/bin/oranglauncher

    runHook postInstall
  '';

  preFixup = ''
    addAutoPatchelfSearchPath $out/lib/oranglauncher
    if [ -d $out/lib/oranglauncher/PySide6/Qt/lib ]; then
      addAutoPatchelfSearchPath $out/lib/oranglauncher/PySide6/Qt/lib
    fi
  '';

  meta = with lib; {
    description = "Modular Minecraft launcher with modpack and profile management";
    homepage = "https://oranges.lt";
    license = licenses.gpl3Plus;
    platforms = [ "x86_64-linux" "i686-linux" "aarch64-linux" "riscv64-linux" ];
    mainProgram = "oranglauncher";
    maintainers = [ { name = "adasjusk"; email = "adasjusk@oranges.lt"; } ];
    sourceProvenance = [ sourceTypes.binaryNativeCode ];
  };
}
