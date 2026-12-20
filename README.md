# DeepUninstaller Pro v2.6 (Windows Installer + Cloudflare Website + License Server)

Complete native Windows 10/11 (.NET 8 WPF) software uninstaller & system optimization suite with:
- **Official Inno Setup Installer (`installer/setup.iss`)** featuring an **automatic `.NET 8 Desktop Runtime (x64)` checker & silent downloader**.
- **Cloudflare Pages Download Website (`website/`)** auto-updated via GitHub Actions with SHA-256 checksums and automatic deletion of old deployments.
- **Cloudflare Workers + D1 License Server & Admin Panel (`license-server/`)** with HWID device binding, device-limit enforcement, instant HWID reset, revocation, and RSA-2048 offline token signing.

---

## Part 1: Deploy Windows App + Download Website (GitHub Actions -> Cloudflare Pages)
1. Create a Cloudflare Pages project named `deepuninstaller-pro`.
2. In GitHub **Settings -> Secrets and variables -> Actions**, add:
   - `CLOUDFLARE_API_TOKEN` (Cloudflare Pages: Edit)
   - `CLOUDFLARE_ACCOUNT_ID`
3. Push to `main`. GitHub Actions builds `DeepUninstallerPro-Setup.exe`, updates `website/version.json`, deploys to Cloudflare Pages, and deletes old deployments automatically.

---

## Part 2: Deploy Cloudflare Workers + D1 License Server & Admin Panel
Run these commands inside the `license-server/` folder using Wrangler CLI:

```powershell
cd license-server

# 1. Create D1 Database (copy the returned database_id into license-server/wrangler.toml)
npx wrangler d1 create deepuninstaller-license-db

# 2. Initialize tables in D1
npx wrangler d1 execute deepuninstaller-license-db --remote --file=./schema.sql

# 3. Set Admin Panel password secret
npx wrangler secret put ADMIN_SECRET

# 4. (Optional) Generate RSA-2048 PEM keys for offline token signing
# Run ..\scripts\generate-rsa-keys.ps1, then upload private_key_CF_SECRET_PKCS8.pem:
npx wrangler secret put RSA_PRIVATE_KEY_PKCS8

# 5. Deploy License API + Admin Panel
npx wrangler deploy
```

After deploying, copy your Worker URL (e.g., `https://deepuninstaller-license.<your-subdomain>.workers.dev`) into `LicenseApiBaseUrl` inside `src/DeepUninstaller/Security/LicenseVerifier.cs` and push to `main`.
