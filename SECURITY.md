# Security Policy
This is OrangLauncher Supported versions also bugfixes get released once a month.
If you want to make this open to more distros, contribute.

## Supported Versions
The Operating systems support, also we do not support python version of windows because issues and lag.

| Platform             | Supported          | Where                        |
| -------------------- | ------------------ | ---------------------------- |
| Arch/CachyOS/SteamOS | :white_check_mark: | AUR                          |
| Windows              | :white_check_mark: | .msi and .zip from Releases  |
| Fedora Linux         | :white_check_mark: | COPR                         |
| Ubuntu Linux         | :white_check_mark: | PPA                          |
| Debian Linux         | :white_check_mark: | .deb from Releases           |
| AppImage             | :white_check_mark: | Releases                     |
| macOS                | :white_check_mark: | .dmg from Releases           |
| FreeBSD              | :white_check_mark: | .pkg from Releases           |
| Nixpkgs              | :hourglass:        | in progress                  |
| Flatpak              | :x:                |                              |
| Gentoo Linux         | :x:                |                              |
| Homebrew             | :white_check_mark: | orang-studio/tap             |

## Reporting a Vulnerability

Go to issues tab and report here the vulnerability if you see any or pull request if you know how to code.

## Security Overview

OrangLauncher is designed with security as a core principle:

-  **Open Source**: All code available for audit
-  **No Telemetry**: Optional telemetry deletion of microslop
-  **Verified Downloads**: SHA-1 hashing for integrity
-  **Sandboxed Plugins**: Almost full access to launcher internals except some
-  **Regular Updates**: Security patches released quickly, sometimes

## Account Security

### Microsoft Account Safety

OrangLauncher uses Microsoft's official authentication:

1. **OAuth2 Flow**: Never handles passwords directly
3. **Token Refresh**: Automatic renewal before expiration
4. **Single Sign-On**: Integrated with Microsoft account

**Security Recommendations**:
- :white_check_mark: Enable 2-factor authentication on Microsoft account
- :white_check_mark: Use strong, unique passwords
- :white_check_mark: Regularly check account login history
- :white_check_mark: DO NOT PRESS LINKS ON PUBLIC SERVERS THAT YOU DON'T KNOW, INCLUDING GIVEAWAYS IF THEY ARE NOT FROM SERVER WEBSITE!!!
- :white_check_mark: Revoke access if launcher access compromised

### Plugin Sandboxing

Plugins run in restricted environment with limited access:

**Plugins CAN:**
- Access profile/instance data
- Display UI elements
- Read game logs
- Create new profiles (with user interaction)

**Plugins CANNOT:**
- Execute arbitrary system commands
- Access other user files
- Modify launcher core functionality yet somewhat
- Access other profiles token data