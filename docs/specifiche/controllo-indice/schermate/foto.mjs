// Schermate per Giovanni (task #501), stesso metodo di ../../portale-ux/foto.mjs: un proxy davanti all'Api locale che finge
// solo il login (utente 9001, Perleuve) e Chromium pilotato via DevTools. Le azioni usano la pagina come un consulente:
// tocchi e campi veri, niente dati scritti a mano nell'archivio.
// Uso: node foto.mjs CARTELLA-USCITA   (Api su 5861, Web su 5860 che parla col proxy 5862)
import http from "node:http";
import fs from "node:fs";
import path from "node:path";
import { spawn } from "node:child_process";

const uscita = process.argv[2] ?? "schermate";
fs.mkdirSync(uscita, { recursive: true });
const API = "http://127.0.0.1:5861", WEB = "http://127.0.0.1:5860";
// Nell'Api di prova le aziende si chiamano «di esempio»: nel menù si scrive il nome vero dei dati copiati.
const NOMI = { "1": "Michele Satta", "2": "Cusumano - Tenuta Ficuzza" };

const proxy = http.createServer(async (req, res) => {
  const url = new URL(req.url, API);
  if (req.method === "POST" && url.pathname === "/api/accesso/verifica") {
    res.writeHead(200, { "content-type": "application/json" });
    return res.end(JSON.stringify({ id: 9001, nome: "Consulente Perleuve" }));
  }
  const corpo = [];
  for await (const c of req) corpo.push(c);
  // Le intestazioni di collegamento (corpo a pezzi delle PUT) non si inoltrano: fetch le rifiuta.
  const { connection, "transfer-encoding": _, "content-length": __, ...intestazioni } = req.headers;
  const r = await fetch(API + req.url, { method: req.method, headers: { ...intestazioni, host: "127.0.0.1:5861" }, body: corpo.length ? Buffer.concat(corpo) : undefined }).catch(e => (console.log("proxy:", e.message), null));
  if (!r) { res.writeHead(502); return res.end(); }
  res.writeHead(r.status, { "content-type": r.headers.get("content-type") ?? "application/octet-stream" });
  res.end(Buffer.from(await r.arrayBuffer()));
});
await new Promise(ok => proxy.listen(5862, "127.0.0.1", ok));

const tmp = process.env.TMPDIR ?? "/tmp";
fs.rmSync(`${tmp}/ci-chrome`, { recursive: true, force: true });
const chrome = spawn(process.env.CHROMIUM ?? `${process.env.HOME}/.cache/ms-playwright/chromium-1243/chrome-linux64/chrome`,
  ["--headless=new", "--no-sandbox", "--no-proxy-server", "--disable-dev-shm-usage", "--remote-debugging-port=9344", `--user-data-dir=${tmp}/ci-chrome`, "--no-first-run",
   "--disable-gpu", "--lang=it-IT", "about:blank"], { stdio: ["ignore", "ignore", fs.openSync(`${tmp}/ci-chrome.log`, "w")] });
const attesa = ms => new Promise(ok => setTimeout(ok, ms));
let wsUrl;
for (let i = 0; i < 50 && !wsUrl; i++) { await attesa(200); wsUrl = await fetch("http://127.0.0.1:9344/json/version").then(r => r.json()).then(j => j.webSocketDebuggerUrl).catch(() => null); }
const ws = new WebSocket(wsUrl);
await new Promise(ok => ws.addEventListener("open", ok));
let seq = 0; const attese = new Map();
ws.addEventListener("message", e => { const m = JSON.parse(e.data); if (m.id && attese.has(m.id)) { attese.get(m.id)(m); attese.delete(m.id); } });
const cdp = (method, params = {}, sessionId) => new Promise((ok, ko) => { const id = ++seq; attese.set(id, m => m.error ? ko(new Error(method + ": " + m.error.message)) : ok(m.result)); ws.send(JSON.stringify({ id, method, params, sessionId })); });

async function scheda(larghezza, altezza) {
  const { targetId } = await cdp("Target.createTarget", { url: "about:blank" });
  const { sessionId } = await cdp("Target.attachToTarget", { targetId, flatten: true });
  const s = (m, p) => cdp(m, p, sessionId);
  await s("Page.enable");
  await s("Emulation.setDeviceMetricsOverride", { width: larghezza, height: altezza, deviceScaleFactor: 1, mobile: false });
  const valuta = async espr => (await s("Runtime.evaluate", { expression: espr, returnByValue: true, awaitPromise: true })).result.value;
  return { targetId, s, valuta };
}

{
  const { targetId, s, valuta } = await scheda(1366, 768);
  await s("Page.navigate", { url: WEB + "/accesso?ReturnUrl=%2F" });
  for (let i = 0; i < 40 && !(await valuta("!!document.querySelector('input[name=\"Dati.NomeUtente\"]')").catch(() => false)); i++) await attesa(250);
  await valuta(`(() => { document.querySelector('input[name="Dati.NomeUtente"]').value = 'consulente';
    document.querySelector('input[name="Dati.Password"]').value = 'prova'; document.querySelector('input[name="Dati.Password"]').form.submit(); return 1; })()`);
  await attesa(3000);
  console.log("accesso:", await valuta("location.pathname"));
  await cdp("Target.closeTarget", { targetId });
}

// Funzioni dentro la pagina: aspettare, aprire il dettaglio di un vigneto, scrivere una correzione come il consulente.
const AIUTI = `
  window.__p = ms => new Promise(r => setTimeout(r, ms));
  window.__nomi = ${JSON.stringify(NOMI)};
  window.__rinomina = () => document.querySelectorAll('.ib-filtri select option').forEach(o => { if (window.__nomi[o.value]) o.text = window.__nomi[o.value]; });
  window.__righe = () => [...document.querySelectorAll('.ib-tabella-controllo > tbody > tr:not(.ib-dettaglio)')];
  window.__apri = async riga => { [...riga.querySelectorAll('button')].find(b => /Dettaglio/.test(b.innerText))?.click(); await __p(1500); };
  window.__parametro = breve => [...document.querySelectorAll('.ib-tabella-parametri tbody tr')].find(r => r.cells[0]?.innerText.trim().startsWith(breve));
  window.__scrivi = async (breve, valore, motivo) => {
    const r = __parametro(breve); if (!r) return 'manca ' + breve;
    const [v, m] = r.querySelectorAll('.ib-correzione input');
    v.value = valore; v.dispatchEvent(new Event('change', { bubbles: true })); await __p(300);
    m.value = motivo; m.dispatchEvent(new Event('change', { bubbles: true })); await __p(300);
    [...r.querySelectorAll('button')].find(b => b.innerText.trim() === 'Salva').click(); await __p(1800);
    return breve + ': ' + (document.querySelector('.ib-controllo p[role=status]')?.innerText ?? '');
  };`;

async function foto(nome, indirizzo, azioni, { larghezza = 1366, altezza = 900, intera = true } = {}) {
  const { targetId, s, valuta } = await scheda(larghezza, altezza);
  await s("Page.navigate", { url: WEB + indirizzo });
  let ok = false;
  for (let i = 0; i < 120 && !ok; i++) { await attesa(250); ok = await valuta("document.querySelectorAll('.ib-tabella-controllo > tbody > tr').length > 0").catch(() => false); }
  await attesa(3000);
  await valuta(AIUTI + "1");
  await valuta("__rinomina(), 1");
  if (azioni) console.log(`  ${nome}: ${await valuta(azioni).catch(e => e.message)}`);
  await valuta("__rinomina(), 1");
  await attesa(800);
  const vista = await s("Page.captureScreenshot", { format: "png" });
  fs.writeFileSync(path.join(uscita, nome + ".png"), Buffer.from(vista.data, "base64"));
  if (intera) {
    await valuta("window.scrollTo(0, 0), 1");
    const h = await valuta("Math.max(document.documentElement.scrollHeight, document.body.scrollHeight)");
    const { data } = await s("Page.captureScreenshot", { format: "png", captureBeyondViewport: true, clip: { x: 0, y: 0, width: larghezza, height: Math.min(h, 12000), scale: 1 } });
    fs.writeFileSync(path.join(uscita, nome + "-intera.png"), Buffer.from(data, "base64"));
  }
  console.log(`${nome}: ${ok ? "pronta" : "NON pronta"}`);
  await cdp("Target.closeTarget", { targetId });
}

const SATTA = "/indice-bigot/controllo?azienda=1&anno=2026", FICUZZA = "/indice-bigot/controllo?azienda=2&anno=2026";

// (1) Satta, vista intera: doppio calcolo e avvisi.
await foto("1-satta-2026", SATTA, null);

// (2) Correzione a mano sul primo vigneto con tutti i 9 parametri: sanità 100% e produzione +20% (quota scartata).
await foto("2-satta-correzione", SATTA, `(async () => {
  // Il primo vigneto con 9 parametri e sanità sotto il 100%: lì la correzione si vede.
  let riga = null;
  for (const r of __righe().filter(r => /^9 /.test(r.cells[1]?.innerText ?? ''))) {
    await __apri(r);
    if (!/^100/.test(__parametro('Sanità')?.cells[1]?.innerText ?? '100')) { riga = r; break; }
  }
  if (!riga) return 'nessun vigneto con sanità sotto il 100%';
  const nome = riga.cells[0].innerText;
  const a = await __scrivi('Sanità', '100', 'Selezione in campo: grappoli danneggiati scartati');
  const b = await __scrivi('Produzione', '+20%', 'Quota scartata in campo');
  __righe().find(r => r.cells[0].innerText === nome)?.scrollIntoView({ block: 'start' }); window.scrollBy(0, -80);
  return nome + ' | ' + a + ' | ' + b; })()`, { altezza: 1000, intera: false });

// (3) Ricostruzione proposta dello stress idrico, con il motivo.
await foto("3-satta-ricostruzione", SATTA, `(async () => {
  [...document.querySelectorAll('button')].find(b => /Proponi le ricostruzioni/.test(b.innerText))?.click();
  for (let i = 0; i < 120 && !/propost|niente da ricostruire/.test(document.querySelector('.ib-riassunto')?.innerText ?? ''); i++) await __p(500);
  for (const riga of __righe()) {
    await __apri(riga);
    const r = __parametro('Stress idrico');
    if (r && /Proposta da rivedere/.test(r.innerText)) { r.scrollIntoView({ block: 'center' }); return riga.cells[0].innerText + ': ' + r.querySelector('.ib-attenzione')?.innerText; }
  }
  return 'nessuna proposta di stress idrico: ' + (document.querySelector('.ib-riassunto')?.innerText ?? ''); })()`, { altezza: 1000, intera: false });

// (4) Cusumano Ficuzza: avvisi di qualità di un'azienda con dati incompleti.
await foto("4-ficuzza-avvisi", FICUZZA, null);
await foto("4-ficuzza-avvisi-dettaglio", FICUZZA, `(async () => {
  const riga = __righe().find(r => /⚠/.test(r.cells[5]?.innerText ?? '')); if (!riga) return 'nessun avviso';
  await __apri(riga); document.querySelector('.ib-avvisi')?.scrollIntoView({ block: 'start' }); window.scrollBy(0, -80);
  return riga.cells[0].innerText + ': ' + document.querySelector('.ib-avvisi')?.innerText; })()`, { altezza: 1000, intera: false });

ws.close(); chrome.kill(); proxy.close();
process.exit(0);
