# DeepUninstaller Pro v2.6 (Windows Installer)

Complete native Windows 10/11 (.NET 8 WPF) software uninstaller & system optimization suite with:
- **Official Inno Setup Installer (`installer/setup.iss`)** featuring an **automatic `.NET 8 Desktop Runtime (x64)` checker & silent downloader**.
- **Portable ZIP (Pendrive Edition)** built alongside the installer.

---

## Build
Push to `main` (or run the workflow by hand). GitHub Actions builds `DeepUninstallerPro-Setup.exe`, `DeepUninstallerPro-Portable.zip` and `version.json`, and attaches them to the run as an artifact (kept 14 days).

## Website and license server
The Cloudflare download website (`website/`), the Cloudflare Workers + D1 license server (`license-server/`), `wrangler.toml` and the Cloudflare deploy steps were removed on 2026-12-21. They can be restored from git history (commit `ac964fc`) when needed. Until then, the app's update check and online license check point at addresses that are not live.
