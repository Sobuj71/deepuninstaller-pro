# Test only: every program in the Software Installer list must exist in winget.
$ids = Select-String -Path src/DeepUninstaller/Services/SoftwareInstallerService.cs -Pattern 'new\("[^"]+", "([^"]+)"\)' -AllMatches |
  ForEach-Object { $_.Matches } | ForEach-Object { $_.Groups[1].Value }
if (-not (Get-Command winget -ErrorAction SilentlyContinue)) { Write-Host "::warning::winget is not on this runner; package names were not checked"; exit 0 }
$missing = @()
foreach ($id in $ids) {
  winget show --id $id --exact --source winget --accept-source-agreements --disable-interactivity | Out-Null
  if ($LASTEXITCODE -eq 0) { Write-Host "ok      $id" } else { Write-Host "MISSING $id ($LASTEXITCODE)"; $missing += $id }
}
Write-Host "::notice::Checked $($ids.Count) packages, missing: $($missing -join ', ')"
if ($missing.Count) {
  $found = winget search Avro --source winget --accept-source-agreements --disable-interactivity | Where-Object { $_ -match 'Avro' }
  Write-Host "::notice::Search for Avro: $($found -join ' | ')"
  exit 1
}
