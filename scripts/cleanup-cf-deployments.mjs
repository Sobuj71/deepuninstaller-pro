const accountId = process.env.CLOUDFLARE_ACCOUNT_ID;
const apiToken = process.env.CLOUDFLARE_API_TOKEN;
const projectName = process.env.CF_PAGES_PROJECT || "deepuninstaller-pro";

if (!accountId || !apiToken) {
  console.log("Skipping Cloudflare cleanup: missing CLOUDFLARE_ACCOUNT_ID or CLOUDFLARE_API_TOKEN.");
  process.exit(0);
}

const headers = {
  Authorization: `Bearer ${apiToken}`,
  "Content-Type": "application/json"
};

async function run() {
  const listUrl = `https://api.cloudflare.com/client/v4/accounts/${accountId}/pages/projects/${projectName}/deployments`;
  const res = await fetch(listUrl, { headers });
  const data = await res.json();

  if (!data.success || !Array.isArray(data.result)) {
    console.error("Could not list deployments:", JSON.stringify(data.errors || data));
    process.exit(0);
  }

  // Keep ONLY the newest deployment (index 0); delete all previous ones
  const sorted = data.result.sort((a, b) => new Date(b.created_on) - new Date(a.created_on));
  const oldDeployments = sorted.slice(1);

  console.log(`Total deployments: ${sorted.length}. Keeping latest (${sorted[0]?.id}). Deleting ${oldDeployments.length} old deployments...`);

  for (const dep of oldDeployments) {
    const delUrl = `${listUrl}/${dep.id}?force=true`;
    const delRes = await fetch(delUrl, { method: "DELETE", headers });
    const delJson = await delRes.json();
    if (delJson.success) {
      console.log(`Deleted old deployment: ${dep.id}`);
    } else {
      console.warn(`Could not delete ${dep.id}:`, JSON.stringify(delJson.errors || delJson));
    }
  }
}

run().catch((err) => {
  console.error("Cleanup script error:", err);
  process.exit(0);
});
