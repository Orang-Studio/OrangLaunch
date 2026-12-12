class Oranglauncher < Formula
  desc "Modular Minecraft launcher with modpack and profile management"
  homepage "https://oranges.lt"
  version "10.0.0"
  license "GPL-3.0-or-later"

  on_linux do
    on_intel do
      url "https://github.com/Orang-Studio/OrangLaunch/releases/download/10.0.0/launcher_x64_linux_10.0.0.tar.gz"
      sha256 "ed0e43ab986fb1e71123391c1abfa8591b45a15c601176c6ba6f8701727d331e"
    end

    on_arm do
      url "https://github.com/Orang-Studio/OrangLaunch/releases/download/10.0.0/launcher_arm64_linux_10.0.0.tar.gz"
      sha256 "081d5c6a1778d6f4742e49b1a8f54c8825225d75d61df4abd30b599830da49ad"
    end

    depends_on "alsa-lib"
    depends_on "dbus"
    depends_on "fontconfig"
    depends_on "libxkbcommon"
    depends_on "mesa"
    depends_on "nss"
  end

  on_macos do
    url "https://github.com/Orang-Studio/OrangLaunch/archive/refs/tags/10.0.0.tar.gz"
    sha256 "179a70e286d0dd155a95f45eb6e9c4d74f257caaec341cff7f39b5fe074ea353"

    depends_on "python@3.12"
  end

  def install
    if OS.linux?
      libexec.install Dir["*"]
      chmod 0755, libexec/"launcher.bin"

      (bin/"oranglauncher").write <<~EOS
        #!/bin/sh
        LIBDIR="#{libexec}"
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
      EOS
      chmod 0755, bin/"oranglauncher"

      if (libexec/"oranglauncher/images/orange.png").exist?
        (share/"icons/hicolor/256x256/apps").install libexec/"oranglauncher/images/orange.png" => "oranglauncher.png"
      end

      (share/"applications/oranglauncher.desktop").write <<~EOS
        [Desktop Entry]
        Type=Application
        Name=OrangLauncher
        GenericName=Minecraft Launcher
        GenericName[en]=Minecraft Launcher
        GenericName[lt]=Minecraft paleidiklis
        Comment=Modular Minecraft launcher with modpack and profile management
        Comment[lt]=Modulinis Minecraft paleidiklis su modpaketais ir profiliais
        Exec=#{opt_bin}/oranglauncher %f
        Icon=oranglauncher
        Terminal=false
        Categories=Game;
        Keywords=Minecraft;Launcher;Modrinth;MrPack;
        MimeType=application/x-modrinth-modpack+zip;application/x-orangpack;
        StartupNotify=true
        StartupWMClass=oranglauncher
      EOS

      (share/"mime/packages/oranglauncher.xml").write <<~EOS
        <?xml version="1.0" encoding="UTF-8"?>
        <mime-info xmlns="http://www.freedesktop.org/standards/shared-mime-info">
          <mime-type type="application/x-modrinth-modpack+zip">
            <comment>Modrinth Modpack</comment>
            <comment xml:lang="lt">Modrinth modpaketas</comment>
            <icon name="oranglauncher"/>
            <glob pattern="*.mrpack"/>
          </mime-type>
        </mime-info>
      EOS
    else
      python = Formula["python@3.12"].opt_bin/"python3.12"
      venv = libexec/"venv"
      system python, "-m", "venv", venv
      reqs = (buildpath/"requirements.txt").readlines.reject { |l| l.strip.casecmp("nuitka").zero? || l.strip.empty? }
      system venv/"bin/pip", "install", "--no-cache-dir", *reqs.map(&:strip)
      libexec.install "launcher.py", "oranglauncher"

      (bin/"oranglauncher").write <<~EOS
        #!/bin/sh
        export QT_MAC_WANTS_LAYER="${QT_MAC_WANTS_LAYER:-1}"
        exec "#{venv}/bin/python" "#{libexec}/launcher.py" "$@"
      EOS
      chmod 0755, bin/"oranglauncher"
    end
  end

  def caveats
    return unless OS.mac?

    <<~EOS
      OrangLauncher works on both Apple Silicon (arm64) and Intel / Hackintosh (x86_64) Macs.
      For Java runtimes via Homebrew (optional - OrangLauncher can also download Adoptium automatically):
        brew install openjdk@21
      For system GLFW/OpenAL libraries (optional):
        brew install glfw openal-soft
    EOS
  end

  test do
    assert_predicate bin/"oranglauncher", :exist?
    assert_predicate bin/"oranglauncher", :executable?
  end
end
