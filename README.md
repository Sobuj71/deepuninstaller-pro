# DeepUninstaller Pro v2.6 (Windows Installer)

Complete native Windows 10/11 (.NET 8 WPF) software uninstaller & system optimization suite with:
- **Official Inno Setup Installer (`installer/setup.iss`)** featuring an **automatic `.NET 8 Desktop Runtime (x64)` checker & silent downloader**.
- **Portable ZIP (Pendrive Edition)** built alongside the installer.

---

## Download
Get the latest version from the **[latest release page](https://github.com/Sobuj71/deepuninstaller-pro/releases/latest)**:
- `DeepUninstallerPro-Setup.exe`: the installer. The app keeps itself updated after this.
- `DeepUninstallerPro-Portable.zip`: the portable (pendrive) edition. It does not auto-update.

The app checks for new releases at startup and every 6 hours. When a new version is found, it downloads and verifies it (SHA-256) in the background. You then choose **Install now**, and the app restarts with the new version.

## Build
Push to `main` (or run the workflow by hand). GitHub Actions builds `DeepUninstallerPro-Setup.exe`, `DeepUninstallerPro-Portable.zip` and `version.json`, and attaches them to the run as an artifact (kept 14 days).

## Website and license server
The Cloudflare download website (`website/`), the Cloudflare Workers + D1 license server (`license-server/`), `wrangler.toml` and the Cloudflare deploy steps were removed on 2026-12-21. They can be restored from git history (commit `ac964fc`) when needed. The online license check is turned off, so the app makes no license-server requests. Updates come from GitHub Releases.
