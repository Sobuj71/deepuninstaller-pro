const panes = {
  programs: `
    <table class="mini-table">
      <thead><tr><th>Application</th><th>Size</th><th>Leftover Risk</th></tr></thead>
      <tbody>
        <tr><td>Adobe Photoshop 2024</td><td>3.42 GB</td><td><span class="badge badge-high">High</span></td></tr>
        <tr><td>Visual Studio 2022</td><td>18.2 GB</td><td><span class="badge badge-high">High</span></td></tr>
        <tr><td>Google Chrome</td><td>1.84 GB</td><td><span class="badge badge-ok">Medium</span></td></tr>
        <tr><td>Blender 4.2</td><td>920 MB</td><td><span class="badge badge-ok">Low</span></td></tr>
        <tr><td>Discord</td><td>412 MB</td><td><span class="badge badge-ok">Medium</span></td></tr>
      </tbody>
    </table>`,
  leftovers: `
    <table class="mini-table">
      <thead><tr><th>Detected Remnant</th><th>Scope</th><th>Status</th></tr></thead>
      <tbody>
        <tr><td>HKLM\\SOFTWARE\\Adobe\\Photoshop</td><td>Registry</td><td><span class="badge badge-ok">Safe</span></td></tr>
        <tr><td>AppData\\Roaming\\Adobe\\Cache</td><td>312 MB</td><td><span class="badge badge-ok">Safe</span></td></tr>
        <tr><td>ProgramData\\Adobe\\Setup</td><td>410 MB</td><td><span class="badge badge-ok">Safe</span></td></tr>
      </tbody>
    </table>`,
  junk: `
    <table class="mini-table">
      <thead><tr><th>Category</th><th>Recoverable</th><th>Safety</th></tr></thead>
      <tbody>
        <tr><td>Windows Temporary Files</td><td>1.64 GB</td><td><span class="badge badge-ok">High Safety</span></td></tr>
        <tr><td>Windows Update Cache</td><td>2.84 GB</td><td><span class="badge badge-ok">Safe</span></td></tr>
        <tr><td>Browser Cache (Chrome/Edge)</td><td>1.95 GB</td><td><span class="badge badge-ok">Safe</span></td></tr>
      </tbody>
    </table>`,
  vault: `
    <table class="mini-table">
      <thead><tr><th>Quarantined Item</th><th>Backup Type</th><th>Retention</th></tr></thead>
      <tbody>
        <tr><td>Adobe_Backup.reg</td><td>Registry Export</td><td><span class="badge badge-ok">14 Days</span></td></tr>
        <tr><td>AppData\\Photoshop</td><td>Directory</td><td><span class="badge badge-ok">14 Days</span></td></tr>
      </tbody>
    </table>`
};

const previewPane = document.getElementById("previewPane");
const sideTabs = document.querySelectorAll(".side-tab");

function renderPane(key) {
  previewPane.innerHTML = panes[key] || panes.programs;
  sideTabs.forEach((btn) => btn.classList.toggle("active", btn.dataset.pane === key));
}

sideTabs.forEach((btn) => btn.addEventListener("click", () => renderPane(btn.dataset.pane)));
renderPane("programs");

async function loadReleaseMetadata() {
  try {
    const res = await fetch("/version.json", { cache: "no-store" });
    if (!res.ok) return;
    const data = await res.json();

    const verLabel = `v${data.version} (Build ${data.buildNumber || 1}) • Windows x64`;
    document.getElementById("heroVersionTag").textContent = verLabel;
    document.getElementById("heroSize").textContent = `${data.sizeMB} MB`;
    if (data.portableSizeMB) document.getElementById("heroPortableSize").textContent = `${data.portableSizeMB} MB`;
    if (data.portableUrl) document.getElementById("heroPortableBtn")?.setAttribute("href", data.portableUrl);
    document.getElementById("metaDate").textContent = `Updated: ${data.releaseDate}`;
    document.getElementById("metaReq").textContent = data.requirements || "Windows 10 / 11 (x64)";
    document.getElementById("releaseHeading").textContent = `DeepUninstaller Pro v${data.version}`;
    document.getElementById("sha256Value").textContent = data.sha256;

    const dlUrl = data.downloadUrl || "/downloads/DeepUninstallerPro-Setup.exe";
    ["navDownloadBtn", "heroDownloadBtn", "footerDownloadBtn"].forEach((id) => {
      const el = document.getElementById(id);
      if (el) el.setAttribute("href", dlUrl);
    });

    const ul = document.getElementById("changelogList");
    ul.innerHTML = "";
    (data.changelog || []).forEach((item) => {
      const li = document.createElement("li");
      li.textContent = item;
      ul.appendChild(li);
    });
  } catch (err) {
    console.error("Failed to fetch version.json", err);
  }
}

loadReleaseMetadata();
