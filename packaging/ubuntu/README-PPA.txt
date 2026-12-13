OrangLauncher Ubuntu Package and PPA Build Guide
================================================

Supported Ubuntu series:
  - noble (24.04 LTS)
  - plucky (25.04)
  - oracular (24.10)
  - jammy (22.04 LTS)

Prerequisites on Ubuntu:
  sudo apt-get update
  sudo apt-get install -y build-essential debhelper devscripts dput curl

Build a local binary .deb for Ubuntu noble:
  ./packaging/ubuntu/build-ubuntu-deb.sh --series noble

Build a local binary .deb for Ubuntu plucky from an existing release tarball:
  ./packaging/ubuntu/build-ubuntu-deb.sh --series plucky --tarball launcher_x64_linux_10.1.0.tar.gz

Install the generated .deb:
  sudo apt install ./dist/ubuntu/oranglauncher_10.1.0-1ubuntu1~noble1_amd64.deb

Build and upload a signed source package to a Launchpad PPA:
  ./packaging/ubuntu/build-ubuntu-deb.sh --series noble --source-only --sign-key YOUR_GPG_KEY_ID
  dput ppa:orang-studio/oranglauncher dist/ubuntu/oranglauncher_10.1.0-1ubuntu1~noble1_source.changes

Repeat with --series plucky to publish for Ubuntu 25.04 as well.
