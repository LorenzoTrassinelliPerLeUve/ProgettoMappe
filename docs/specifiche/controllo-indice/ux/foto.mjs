// Schermate «dopo» della pagina «Analisi e controllo dell'indice» rifatta (task #505). Stesso metodo di ../schermate/foto.mjs:
// proxy davanti all'Api locale che finge solo il login (utente 9001, Perleuve), Chromium via DevTools, azioni come un consulente.
// Uso (dalla radice, dopo dotnet build):
//   FOTO=docs/specifiche/controllo-indice/ux/foto.mjs USCITA=docs/specifiche/controllo-indice/ux/dopo docs/specifiche/controllo-indice/schermate/giro.sh
import http from "node:http";
import fs from "node:fs";
import path from "node:path";
import { spawn } from "node:child_process";

const uscita = process.argv[2] ?? "dopo";
fs.mkdirSync(uscita, { recursive: true });
const API = "http://127.0.0.1:5861", WEB = "http://127.0.0.1:5860";
const NOMI = { "1": "Michele Satta", "2": "Cusumano - Tenuta Ficuzza" };

const proxy = http.createServer(async (req, res) => {
  const url = new URL(req.url, API);
  if (req.method === "POST" && url.pathname === "/api/accesso/verifica") {
    res.writeHead(200, { "content-type": "application/json" });
    return res.end(JSON.stringify({ id: 9001, nome: "Consulente Perleuve" }));
  }
  const corpo = [];
  for await (const c of req) corpo.push(c);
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

async function scheda(larghezza, altezza, mobile = false) {
  const { targetId } = await cdp("Target.createTarget", { url: "about:blank" });
  const { sessionId } = await cdp("Target.attachToTarget", { targetId, flatten: true });
  const s = (m, p) => cdp(m, p, sessionId);
  await s("Page.enable");
  await s("Emulation.setDeviceMetricsOverride", { width: larghezza, height: altezza, deviceScaleFactor: 1, mobile });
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

const AIUTI = `
  window.__p = ms => new Promise(r => setTimeout(r, ms));
  window.__nomi = ${JSON.stringify(NOMI)};
  window.__rinomina = () => document.querySelectorAll('.ib-filtri select option').forEach(o => { if (window.__nomi[o.value]) o.text = window.__nomi[o.value]; });
  window.__righe = () => [...document.querySelectorAll('.ib-tabella-controllo > tbody > tr')];
  window.__apri = async riga => { riga.querySelector('.ib-nome-vigneto').click(); for (let i = 0; i < 20 && !document.querySelector('.ib-pannello'); i++) await __p(200); await __p(600); };
  window.__scheda = nome => [...document.querySelectorAll('.ib-pannello .ib-scheda')].find(s => s.querySelector('header strong').innerText.startsWith(nome));
  window.__tasto = (dove, testo) => [...dove.querySelectorAll('button')].find(b => b.innerText.trim().startsWith(testo));
  window.__correggi = async (nome, valore, motivo) => {
    let s = __scheda(nome); if (!s) return 'manca ' + nome;
    __tasto(s, 'Correggi')?.click(); await __p(600); s = __scheda(nome);
    const [v, m] = s.querySelectorAll('.ib-modulo-correzione input');
    v.value = valore; v.dispatchEvent(new Event('change', { bubbles: true })); await __p(300);
    m.value = motivo; m.dispatchEvent(new Event('change', { bubbles: true })); await __p(300);
    __tasto(__scheda(nome), 'Salva').click(); await __p(1800);
    return nome + ': ' + (document.querySelector('.ib-esito-pannello')?.innerText ?? '');
  };
  window.__riquadro = async testo => { [...document.querySelectorAll('.ib-riquadro')].find(b => b.innerText.includes(testo))?.click(); await __p(1200); };`;

async function foto(nome, indirizzo, azioni, { larghezza = 1366, altezza = 900, intera = false, mobile = false } = {}) {
  const { targetId, s, valuta } = await scheda(larghezza, altezza, mobile);
  await s("Page.navigate", { url: WEB + indirizzo });
  let ok = false;
  for (let i = 0; i < 120 && !ok; i++) { await attesa(250); ok = await valuta("document.querySelectorAll('.ib-tabella-controllo > tbody > tr').length > 0").catch(() => false); }
  await attesa(3000);
  await valuta(AIUTI + "1");
  await valuta("__rinomina(), 1");
  if (azioni) console.log(`  ${nome}: ${await valuta(azioni).catch(e => e.message)}`);
  await valuta("__rinomina(), 1");
  await attesa(800);
  if (intera) {
    await valuta("window.scrollTo(0, 0), 1");
    const h = await valuta("Math.max(document.documentElement.scrollHeight, document.body.scrollHeight)");
    const { data } = await s("Page.captureScreenshot", { format: "png", captureBeyondViewport: true, clip: { x: 0, y: 0, width: larghezza, height: Math.min(h, 9000), scale: 1 } });
    fs.writeFileSync(path.join(uscita, nome + ".png"), Buffer.from(data, "base64"));
  } else {
    const vista = await s("Page.captureScreenshot", { format: "png" });
    fs.writeFileSync(path.join(uscita, nome + ".png"), Buffer.from(vista.data, "base64"));
  }
  console.log(`${nome}: ${ok ? "pronta" : "NON pronta"}`);
  await cdp("Target.closeTarget", { targetId });
}

const SATTA = "/indice-bigot/controllo?azienda=1&anno=2026", FICUZZA = "/indice-bigot/controllo?azienda=2&anno=2026";

// (1) Satta: percorso, riquadri e tabella per gravità.
await foto("1-satta-computer", SATTA, null, { intera: true });

// (2) Pannello del primo vigneto «da guardare» o con dati mancanti: avvisi spiegati e le 9 schede.
await foto("2-satta-pannello", SATTA, `(async () => {
  const riga = __righe()[0]; await __apri(riga);
  return riga.querySelector('.ib-nome-vigneto').innerText; })()`);

// (3) Correzione come il consulente (caso Satta): sanità 100% e produzione +20%.
await foto("3-satta-correzione", SATTA, `(async () => {
  const riga = __righe().find(r => /^9 su 9/.test(r.cells[2]?.innerText ?? '')) ?? __righe()[0]; await __apri(riga);
  const a = await __correggi('Sanità', '100', 'Selezione in campo: grappoli danneggiati scartati');
  const b = await __correggi('Produzione', '+20%', 'Quota scartata in campo');
  return riga.querySelector('.ib-nome-vigneto').innerText + ' | ' + a + ' | ' + b; })()`);

// (4) Dopo la correzione: riquadro «Corretti» con indice nel database e corretto affiancati.
await foto("4-satta-corretti", SATTA + "&vedi=corretti", null);

// (5) Ricostruzione proposta, con il pulsante grande.
await foto("5-satta-ricostruzione", SATTA, `(async () => {
  __tasto(document, 'Cerca le ricostruzioni')?.click();
  for (let i = 0; i < 120 && !/ricostruzion/.test(document.querySelector('.ib-passi')?.innerText.split('Pubblica')[0].split('Correggi')[1] ?? '') ; i++) await __p(500);
  for (let i = 0; i < 120 && __tasto(document, 'Cerca le ricostruzioni'); i++) await __p(500);
  for (const riga of __righe()) {
    await __apri(riga);
    const b = __tasto(document.querySelector('.ib-pannello'), 'Usa la ricostruzione');
    if (b) { b.closest('.ib-scheda').scrollIntoView({ block: 'center' }); return riga.querySelector('.ib-nome-vigneto').innerText; }
  }
  return 'nessuna proposta'; })()`);

// (6) Ficuzza: riquadro «Dati incompleti» e avvisi spiegati nel pannello.
await foto("6-ficuzza-computer", FICUZZA, null, { intera: true });
await foto("7-ficuzza-pannello", FICUZZA, `(async () => {
  const riga = __righe()[0]; await __apri(riga);
  return riga.querySelector('.ib-nome-vigneto').innerText + ': ' + (document.querySelector('.ib-avvisi-chiari')?.innerText.slice(0, 200) ?? ''); })()`);

// (7) Tablet in verticale (820 × 1180): passi in colonna, tabella a schede, pannello a tutta larghezza.
await foto("8-ficuzza-tablet", FICUZZA, null, { larghezza: 820, altezza: 1180, mobile: true });
await foto("9-ficuzza-tablet-pannello", FICUZZA, `(async () => { await __apri(__righe()[0]); return 'ok'; })()`, { larghezza: 820, altezza: 1180, mobile: true });

ws.close(); chrome.kill(); proxy.close();
process.exit(0);
