# Generates a standard PEM RSA-2048 keypair compatible with .NET 8 (ImportFromPem) AND Cloudflare Workers Web Crypto API (pkcs8)
$rsa = [System.Security.Cryptography.RSA]::Create(2048)
$publicPem = $rsa.ExportSubjectPublicKeyInfoPem()
$privatePem = $rsa.ExportPkcs8PrivateKeyPem()

Set-Content -Path "public_key_EMBED_IN_APP.pem" -Value $publicPem -Encoding UTF8
Set-Content -Path "private_key_CF_SECRET_PKCS8.pem" -Value $privatePem -Encoding UTF8

Write-Host "Generated RSA-2048 PEM keypair:"
Write-Host "1. Paste public_key_EMBED_IN_APP.pem into src/DeepUninstaller/Security/LicenseVerifier.cs (EmbeddedPublicKeyPem)."
Write-Host "2. Upload private_key_CF_SECRET_PKCS8.pem to Cloudflare Worker Secret: npx wrangler secret put RSA_PRIVATE_KEY_PKCS8"
Write-Host "3. NEVER commit private_key_CF_SECRET_PKCS8.pem to GitHub!"
