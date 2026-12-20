const CORS_HEADERS = {
  "Access-Control-Allow-Origin": "*",
  "Access-Control-Allow-Methods": "GET, POST, DELETE, OPTIONS",
  "Access-Control-Allow-Headers": "Content-Type, Authorization"
};

function jsonResponse(data, status = 200) {
  return new Response(JSON.stringify(data), {
    status,
    headers: { "Content-Type": "application/json", ...CORS_HEADERS }
  });
}

function generateLicenseKey(tier = "PRO") {
  const alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
  const prefix = tier.toUpperCase() === "ENTERPRISE" ? "DU-ENT" : "DU-PRO";
  const bytes = new Uint8Array(16);
  crypto.getRandomValues(bytes);
  let raw = "";
  for (let i = 0; i < 16; i++) {
    raw += alphabet[bytes[i] % alphabet.length];
  }
  return `${prefix}-${raw.slice(0, 4)}-${raw.slice(4, 8)}-${raw.slice(8, 12)}-${raw.slice(12, 16)}`;
}

function constantTimeEqual(a, b) {
  if (typeof a !== "string" || typeof b !== "string" || a.length !== b.length) return false;
  let diff = 0;
  for (let i = 0; i < a.length; i++) {
    diff |= a.charCodeAt(i) ^ b.charCodeAt(i);
  }
  return diff === 0;
}

function isAdminAuthorized(request, env) {
  const secret = env.ADMIN_SECRET;
  if (!secret) return false;
  const auth = request.headers.get("Authorization") || "";
  const token = auth.startsWith("Bearer ") ? auth.slice(7).trim() : "";
  return constantTimeEqual(token, secret);
}

function pemToArrayBuffer(pem) {
  const clean = pem
    .replace(/-----BEGIN PRIVATE KEY-----/g, "")
    .replace(/-----END PRIVATE KEY-----/g, "")
    .replace(/\s+/g, "");
  const binary = atob(clean);
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
  return bytes.buffer;
}

function arrayBufferToBase64(buffer) {
  const bytes = new Uint8Array(buffer);
  let bin = "";
  for (let i = 0; i < bytes.length; i++) bin += String.fromCharCode(bytes[i]);
  return btoa(bin);
}

async function signOfflineToken(payloadObj, env) {
  const pem = env.RSA_PRIVATE_KEY_PKCS8;
  if (!pem || !pem.includes("PRIVATE KEY")) return null;

  try {
    const key = await crypto.subtle.importKey(
      "pkcs8",
      pemToArrayBuffer(pem),
      { name: "RSASSA-PKCS1-v1_5", hash: "SHA-256" },
      false,
      ["sign"]
    );

    const payloadJson = JSON.stringify(payloadObj);
    const dataBytes = new TextEncoder().encode(payloadJson);
    const sigBuffer = await crypto.subtle.sign("RSASSA-PKCS1-v1_5", key, dataBytes);

    return `${arrayBufferToBase64(dataBytes)}.${arrayBufferToBase64(sigBuffer)}`;
  } catch (err) {
    console.error("RSA signing error:", err);
    return null;
  }
}

async function logAudit(env, eventType, licenseKey, hwid, details, ip) {
  try {
    await env.DB.prepare(
      "INSERT INTO audit_logs (event_type, license_key, hwid, details, ip_address) VALUES (?, ?, ?, ?, ?)"
    ).bind(eventType, licenseKey || "", hwid || "", details || "", ip || "").run();
  } catch { /* ignore audit write failure */ }
}

export default {
  async fetch(request, env) {
    if (request.method === "OPTIONS") {
      return new Response(null, { headers: CORS_HEADERS });
    }

    const url = new URL(request.url);
    const path = url.pathname;
    const ip = request.headers.get("CF-Connecting-IP") || "unknown";

    // ---------------- PUBLIC CLIENT ENDPOINTS (Windows App) ----------------
    if (path === "/api/activate" && request.method === "POST") {
      try {
        const { licenseKey, hwid, machineName } = await request.json();
        const key = (licenseKey || "").trim().toUpperCase();
        const hw = (hwid || "").trim().toUpperCase();

        if (!key || !hw) {
          return jsonResponse({ valid: false, message: "License key and HWID are required." }, 400);
        }

        const lic = await env.DB.prepare("SELECT * FROM licenses WHERE license_key = ?").bind(key).first();
        if (!lic) {
          await logAudit(env, "ACTIVATE_DENIED", key, hw, "Key not found", ip);
          return jsonResponse({ valid: false, message: "License key not found." }, 404);
        }

        if (lic.is_revoked === 1) {
          await logAudit(env, "ACTIVATE_DENIED", key, hw, "Key revoked", ip);
          return jsonResponse({ valid: false, message: "This license key has been revoked." }, 403);
        }

        if (new Date(lic.expires_utc).getTime() < Date.now()) {
          await logAudit(env, "ACTIVATE_DENIED", key, hw, "Key expired", ip);
          return jsonResponse({ valid: false, message: `License expired on ${lic.expires_utc.slice(0, 10)}.` }, 403);
        }

        const existing = await env.DB.prepare(
          "SELECT * FROM activations WHERE license_id = ? AND hwid = ?"
        ).bind(lic.id, hw).first();

        if (existing) {
          await env.DB.prepare(
            "UPDATE activations SET last_seen_at = datetime('now'), machine_name = ?, ip_address = ? WHERE id = ?"
          ).bind(machineName || existing.machine_name, ip, existing.id).run();
        } else {
          const countRow = await env.DB.prepare(
            "SELECT COUNT(*) as cnt FROM activations WHERE license_id = ?"
          ).bind(lic.id).first();

          if (lic.max_devices > 0 && countRow.cnt >= lic.max_devices) {
            await logAudit(env, "ACTIVATE_LIMIT", key, hw, `Limit reached (${countRow.cnt}/${lic.max_devices})`, ip);
            return jsonResponse({
              valid: false,
              message: `Device limit reached (${countRow.cnt}/${lic.max_devices}). Contact support to reset HWID.`
            }, 403);
          }

          await env.DB.prepare(
            "INSERT INTO activations (license_id, hwid, machine_name, ip_address) VALUES (?, ?, ?, ?)"
          ).bind(lic.id, hw, machineName || "Windows PC", ip).run();
        }

        const payload = {
          LicenseKey: lic.license_key,
          Owner: lic.owner_name,
          Tier: lic.tier,
          HardwareId: hw,
          ExpiresUtc: lic.expires_utc
        };

        const signedToken = await signOfflineToken(payload, env);
        await logAudit(env, "ACTIVATE_OK", key, hw, `Activated on ${machineName || "Windows PC"}`, ip);

        return jsonResponse({
          valid: true,
          message: `Activated ${lic.tier} license for ${lic.owner_name}.`,
          license: payload,
          signedToken
        });
      } catch (err) {
        return jsonResponse({ valid: false, message: `Activation error: ${err.message}` }, 500);
      }
    }

    if (path === "/api/verify" && request.method === "POST") {
      try {
        const { licenseKey, hwid } = await request.json();
        const lic = await env.DB.prepare("SELECT * FROM licenses WHERE license_key = ?")
          .bind((licenseKey || "").trim().toUpperCase()).first();

        if (!lic || lic.is_revoked === 1 || new Date(lic.expires_utc).getTime() < Date.now()) {
          return jsonResponse({ valid: false });
        }

        const act = await env.DB.prepare("SELECT id FROM activations WHERE license_id = ? AND hwid = ?")
          .bind(lic.id, (hwid || "").trim().toUpperCase()).first();

        return jsonResponse({ valid: Boolean(act), tier: lic.tier, expiresUtc: lic.expires_utc });
      } catch {
        return jsonResponse({ valid: false }, 400);
      }
    }

    // ---------------- ADMIN API ENDPOINTS ----------------
    if (path.startsWith("/api/admin/")) {
      if (!isAdminAuthorized(request, env)) {
        return jsonResponse({ error: "Unauthorized. Invalid or missing ADMIN_SECRET." }, 401);
      }

      if (path === "/api/admin/stats" && request.method === "GET") {
        const total = await env.DB.prepare("SELECT COUNT(*) as c FROM licenses").first();
        const active = await env.DB.prepare(
          "SELECT COUNT(*) as c FROM licenses WHERE is_revoked = 0 AND expires_utc > datetime('now')"
        ).first();
        const revoked = await env.DB.prepare("SELECT COUNT(*) as c FROM licenses WHERE is_revoked = 1").first();
        const devices = await env.DB.prepare("SELECT COUNT(*) as c FROM activations").first();
        const rsaReady = Boolean(env.RSA_PRIVATE_KEY_PKCS8 && env.RSA_PRIVATE_KEY_PKCS8.includes("PRIVATE KEY"));

        return jsonResponse({
          totalLicenses: total.c,
          activeLicenses: active.c,
          revokedLicenses: revoked.c,
          boundDevices: devices.c,
          rsaSigningEnabled: rsaReady
        });
      }

      if (path === "/api/admin/licenses" && request.method === "GET") {
        const { results: licenses } = await env.DB.prepare(
          "SELECT * FROM licenses ORDER BY id DESC LIMIT 200"
        ).all();

        const { results: activations } = await env.DB.prepare(
          "SELECT * FROM activations ORDER BY activated_at DESC"
        ).all();

        const byLic = new Map();
        for (const act of activations) {
          if (!byLic.has(act.license_id)) byLic.set(act.license_id, []);
          byLic.get(act.license_id).push(act);
        }

        const enriched = licenses.map((l) => ({
          ...l,
          devices: byLic.get(l.id) || []
        }));

        return jsonResponse({ licenses: enriched });
      }

      if (path === "/api/admin/licenses" && request.method === "POST") {
        const body = await request.json();
        const owner = (body.ownerName || "Customer").trim();
        const email = (body.email || "").trim();
        const tier = body.tier === "Enterprise" ? "Enterprise" : "Pro";
        const maxDevices = Math.max(0, parseInt(body.maxDevices ?? 1, 10));
        const durationDays = Math.max(1, parseInt(body.durationDays ?? 365, 10));
        const note = (body.note || "").trim();
        const optionalHwid = (body.hwid || "").trim().toUpperCase();

        const expiresDate = new Date(Date.now() + durationDays * 86400000).toISOString();
        const licenseKey = generateLicenseKey(tier);

        const inserted = await env.DB.prepare(
          "INSERT INTO licenses (license_key, owner_name, email, tier, max_devices, expires_utc, note) VALUES (?, ?, ?, ?, ?, ?, ?)"
        ).bind(licenseKey, owner, email, tier, maxDevices, expiresDate, note).run();

        const offlineToken = await signOfflineToken({
          LicenseKey: licenseKey,
          Owner: owner,
          Tier: tier,
          HardwareId: optionalHwid || "*",
          ExpiresUtc: expiresDate
        }, env);

        await logAudit(env, "ADMIN_CREATE", licenseKey, optionalHwid, `Created ${tier} key for ${owner}`, ip);

        return jsonResponse({
          id: inserted.meta.last_row_id,
          licenseKey,
          expiresUtc: expiresDate,
          offlineToken
        }, 201);
      }

      const revokeMatch = path.match(/^\/api\/admin\/licenses\/(\d+)\/revoke$/);
      if (revokeMatch && request.method === "POST") {
        const id = Number(revokeMatch[1]);
        const current = await env.DB.prepare("SELECT license_key, is_revoked FROM licenses WHERE id = ?").bind(id).first();
        if (!current) return jsonResponse({ error: "Not found" }, 404);

        const nextState = current.is_revoked === 1 ? 0 : 1;
        await env.DB.prepare("UPDATE licenses SET is_revoked = ? WHERE id = ?").bind(nextState, id).run();
        await logAudit(env, nextState ? "ADMIN_REVOKE" : "ADMIN_RESTORE", current.license_key, "", "Status toggled", ip);
        return jsonResponse({ ok: true, is_revoked: nextState });
      }

      const resetMatch = path.match(/^\/api\/admin\/licenses\/(\d+)\/reset-hwid$/);
      if (resetMatch && request.method === "POST") {
        const id = Number(resetMatch[1]);
        const current = await env.DB.prepare("SELECT license_key FROM licenses WHERE id = ?").bind(id).first();
        if (!current) return jsonResponse({ error: "Not found" }, 404);

        await env.DB.prepare("DELETE FROM activations WHERE license_id = ?").bind(id).run();
        await logAudit(env, "ADMIN_RESET_HWID", current.license_key, "", "All bound devices cleared", ip);
        return jsonResponse({ ok: true });
      }

      const delMatch = path.match(/^\/api\/admin\/licenses\/(\d+)$/);
      if (delMatch && request.method === "DELETE") {
        const id = Number(delMatch[1]);
        const current = await env.DB.prepare("SELECT license_key FROM licenses WHERE id = ?").bind(id).first();
        await env.DB.batch([
          env.DB.prepare("DELETE FROM activations WHERE license_id = ?").bind(id),
          env.DB.prepare("DELETE FROM licenses WHERE id = ?").bind(id)
        ]);
        await logAudit(env, "ADMIN_DELETE", current?.license_key || "", "", "License deleted", ip);
        return jsonResponse({ ok: true });
      }

      if (path === "/api/admin/logs" && request.method === "GET") {
        const { results } = await env.DB.prepare(
          "SELECT * FROM audit_logs ORDER BY id DESC LIMIT 100"
        ).all();
        return jsonResponse({ logs: results });
      }

      return jsonResponse({ error: "Endpoint not found" }, 404);
    }

    // Serve Admin Panel static assets from ./public
    if (env.ASSETS) {
      return env.ASSETS.fetch(request);
    }

    return new Response("DeepUninstaller Pro License Server Running.", { status: 200 });
  }
};
