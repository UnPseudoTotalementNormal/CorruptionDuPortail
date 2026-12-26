// try.mjs <page url> <out folder> : opens the mockup page in a headless Edge, phone then PC, and does what he will do: turn a
// head with the finger, full screen, vote, look at the sections that follow. Prints errors, saves pictures.
import { spawn } from "node:child_process";
import { mkdirSync, rmSync, writeFileSync } from "node:fs";
import { createServer } from "node:net";

const [url, out] = process.argv.slice(2);
mkdirSync(out, { recursive: true });
// a free port: 9333 belongs to another program of this PC, which closes any browser it finds there
const profile = out + "/.try", port = await new Promise(r => { const t = createServer().listen(0, "127.0.0.1", () => { const p = t.address().port; t.close(() => r(p)); }); });
const edge = spawn(process.env.BROWSER || "C:/Program Files/Google/Chrome/Application/chrome.exe",
  ["--headless=new", "--no-first-run", "--user-data-dir=" + profile, "--remote-debugging-port=" + port, "--mute-audio", "--hide-scrollbars", "--autoplay-policy=no-user-gesture-required", "--enable-logging=stderr", "about:blank"], { stdio: ["ignore", "ignore", "pipe"] });
const wait = ms => new Promise(r => setTimeout(r, ms));
let target;
for (let i = 0; i < 60 && !target; i++) {
  await wait(250);
  try { target = (await (await fetch(`http://127.0.0.1:${port}/json`)).json()).find(t => t.type === "page"); } catch {}
}
const ws = new WebSocket(target.webSocketDebuggerUrl);
await new Promise(r => ws.addEventListener("open", r));
let finished = false;
let id = 0; const pending = new Map(), problems = [];
ws.addEventListener("message", m => {
  const d = JSON.parse(m.data);
  if (d.id) { pending.get(d.id)?.(d.result ?? d.error); pending.delete(d.id); return; }
  if (d.method === "Runtime.exceptionThrown") problems.push("exception: " + (d.params.exceptionDetails.exception?.description || d.params.exceptionDetails.text));
  if (d.method === "Runtime.consoleAPICalled" && d.params.type === "error") problems.push("console: " + d.params.args.map(a => a.value).join(" "));
  if (d.method === "Network.responseReceived" && d.params.response.status >= 400) problems.push(d.params.response.status + " " + d.params.response.url);
});
let step = "", edgeEnd = "still running", said = "";
edge.on("exit", (code, signal) => { edgeEnd = "exit " + code + " " + signal; });
edge.stderr.on("data", d => { said = (said + d).slice(-1500); });
ws.addEventListener("close", async e => {
  if (finished) return;
  await wait(1500);
  console.log("BROWSER GONE at", step, "code", e.code, "| edge:", edgeEnd, "|", problems.join(" | "), "|", said);
  edge.kill(); process.exit(2);
});
const cdp = (method, params = {}) => new Promise(r => { const n = ++id; pending.set(n, r); ws.send(JSON.stringify({ id: n, method, params })); });
const run = async code => (await cdp("Runtime.evaluate", { expression: code, awaitPromise: true, returnByValue: true })).result?.value;
const shot = async name => { step = name; writeFileSync(`${out}/${name}.jpg`, Buffer.from((await cdp("Page.captureScreenshot", { format: "jpeg", quality: 85 })).data, "base64")); };
const touch = (type, x, y) => cdp("Input.dispatchTouchEvent", { type, touchPoints: type === "touchEnd" ? [] : [{ x, y }] });
await cdp("Page.enable"); await cdp("Runtime.enable"); await cdp("Network.enable");

// ---- the phone
await cdp("Emulation.setDeviceMetricsOverride", { width: 412, height: 860, deviceScaleFactor: 2, mobile: true });
await cdp("Emulation.setTouchEmulationEnabled", { enabled: true });
await cdp("Page.navigate", { url }); await wait(2500);
const place = sel => run(`(() => { const e = document.querySelector(${JSON.stringify(sel)}); e.scrollIntoView({ block: "center" }); const b = e.getBoundingClientRect(); return [b.x, b.y, b.width, b.height]; })()`);
console.log("wider than the screen:", await run("document.documentElement.scrollWidth + ' / ' + innerWidth"));
let b = await place('.variant[data-id="L2"] .screen'); await wait(1800);
console.log("film plays:", await run(`(() => { const v = document.querySelector('.variant[data-id="L2"] video'); return [v.paused, v.currentTime.toFixed(2), v.classList.contains("on")].join(" "); })()`));
await shot("tel_L2");
await touch("touchStart", b[0] + 250, b[1] + 100);
for (let i = 1; i <= 12; i++) { await touch("touchMove", b[0] + 250 - i * 14, b[1] + 100 + (i % 2)); await wait(30); }
await touch("touchEnd"); await wait(700);
console.log("after a drag:", await run(`(() => { const v = document.querySelector('.variant[data-id="L2"] .jl-vue').vue; return [v.yaw.toFixed(1), v.turned, v.canvas.hidden].join(" "); })()`), "scrolled", await run("Math.round(document.querySelector('.variant[data-id=\"L2\"] .screen').getBoundingClientRect().y)"), "was", Math.round(b[1]));
await shot("tel_L2_tourne");
await run(`document.querySelector('.variant[data-id="L2"] .jl-grand').click()`); await wait(1200);
await shot("tel_plein");
await touch("touchStart", 200, 300);
for (let i = 1; i <= 12; i++) { await touch("touchMove", 200, 300 + i * 16); await wait(30); }
await touch("touchEnd"); await wait(600);
console.log("full screen, dragged along the long side:", await run(`(() => { const v = document.querySelector('.variant[data-id="L2"] .jl-vue, .jl-plein .jl-vue').vue; return [v.yaw.toFixed(1), v.pitch.toFixed(1)].join(" "); })()`));
await shot("tel_plein_tourne");
await run(`document.querySelector('.jl-fermer').click()`); await wait(500);
console.log("frame back in its place:", await run(`!!document.querySelector('.variant[data-id="L2"] .screen .jl-vue') && !document.querySelector('.jl-plein')`));

// ---- the PC: buttons, vote, sections that follow
await cdp("Emulation.setTouchEmulationEnabled", { enabled: false });
await cdp("Emulation.setDeviceMetricsOverride", { width: 1500, height: 1000, deviceScaleFactor: 1, mobile: false });
await run("localStorage.clear()"); await cdp("Page.reload"); await wait(2500);
await place('.variant[data-id="L4"] .screen'); await wait(900);
await run(`document.querySelector('[data-tete="droite"]').click()`); await wait(2200); await shot("pc_L4_droite");
await run(`document.querySelector('[data-tete="face"]').click()`); await wait(1200);
await run(`document.querySelector('.variant[data-id="L4"] .like').click()`); await wait(400);
await place('.variant[data-id="V2"] .screen'); await wait(1800);
console.log("after a 👍 on L4:", await run(`[...document.querySelectorAll("section[data-suit] .jl-vue")].map(s => s.closest(".variant").dataset.id + "=" + (s.vue.film || s.vue.poster.getAttribute("src"))).join(", ")`));
console.log("V2 says:", await run(`document.querySelector('[data-dit="2"]').textContent`));
await shot("pc_V2_L4");
await place('.variant[data-id="D1"] .screen'); await wait(900); await shot("pc_D1_L4");
await run("localStorage.clear()");
console.log(problems.length ? "PROBLEMS\n" + [...new Set(problems)].join("\n") : "no error");
console.log("done"); finished = true; edge.removeAllListeners("exit"); edge.kill(); await wait(400);
try { rmSync(profile, { recursive: true, force: true }); } catch {}
process.exit(0);
