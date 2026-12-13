#!/bin/sh
set -e
curl -fsSL -o oranglauncher.spec https://raw.githubusercontent.com/Orang-Studio/OrangLaunch/main/packaging/fedora/oranglauncher.spec
sed -i "/^ExclusiveArch:/d" oranglauncher.spec
v=$(sed -n 's/^Version:[[:space:]]*//p' oranglauncher.spec)
b=https://github.com/Orang-Studio/OrangLaunch/releases/download/$v
sed -i "s|^Source0:.*|Source0:        $b/launcher_x64_linux_$v.tar.gz\nSource5:        $b/launcher_arm64_linux_$v.tar.gz\nSource6:        $b/launcher_x86_linux_$v.tar.gz|" oranglauncher.spec
sed -i 's|^%setup -q -c -n %{name}-%{version}$|%setup -q -c -T -n %{name}-%{version}\n%ifarch aarch64\ntar -xzf %{SOURCE5}\n%endif\n%ifarch %{ix86}\ntar -xzf %{SOURCE6}\n%endif\n%ifarch x86_64\ntar -xzf %{SOURCE0}\n%endif|' oranglauncher.spec
for s in $(sed -n "s/^Source[0-9]*:[[:space:]]*//p" oranglauncher.spec | sed "s/%{version}/$v/g"); do curl -fsSLO "$s"; done
