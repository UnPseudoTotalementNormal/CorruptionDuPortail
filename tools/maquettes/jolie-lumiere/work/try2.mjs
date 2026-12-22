// try2.mjs <page url> <out folder> : opens the v2 page in a headless Chrome, phone then PC, and does what he will do: read, stop the
// films on a moment, drag the side table with the finger, change its height and the view. Never sends anything. Prints errors, saves pictures.
import { spawn } from "node:child_process";
import { mkdirSync, rmSync, writeFileSync } from "node:fs";
import { createServer } from "node:net";

const [url, out] = process.argv.slice(2);
mkdirSync(out, { recursive: true });
// a free port: 9333 belongs to another program of this PC, which closes any browser it finds there
const profile = out + "/.try", port = await new Promise(r => { const t = createServer().listen(0, "127.0.0.1", () => { const p = t.address().port; t.close(() => r(p)); }); });
const chrome = spawn(process.env.BROWSER || "C:/Program Files/Google/Chrome/Application/chrome.exe",
  ["--headless=new", "--no-first-run", "--user-data-dir=" + profile, "--remote-debugging-port=" + port, "--mute-audio", "--hide-scrollbars", "--autoplay-policy=no-user-gesture-required", "about:blank"], { stdio: "ignore" });
const wait = ms => new Promise(r => setTimeout(r, ms));
let target;
for (let i = 0; i < 60 && !target; i++) {
  await wait(250);
  try { target = (await (await fetch(`http://127.0.0.1:${port}/json`)).json()).find(t => t.type === "page"); } catch {}
}
const ws = new WebSocket(target.webSocketDebuggerUrl);
await new Promise(r => ws.addEventListener("open", r));
let id = 0; const pending = new Map(), problems = [], sent = [];
ws.addEventListener("message", m => {
  const d = JSON.parse(m.data);
  if (d.id) { pending.get(d.id)?.(d.result ?? d.error); pending.delete(d.id); return; }
  if (d.method === "Runtime.exceptionThrown") problems.push("exception: " + (d.params.exceptionDetails.exception?.description || d.params.exceptionDetails.text));
  if (d.method === "Runtime.consoleAPICalled" && d.params.type === "error") problems.push("console: " + d.params.args.map(a => a.value).join(" "));
  if (d.method === "Network.responseReceived" && d.params.response.status >= 400) problems.push(d.params.response.status + " " + d.params.response.url);
  if (d.method === "Network.requestWillBeSent" && d.params.request.url.includes("/retours")) sent.push(d.params.request.url);
});
const cdp = (method, params = {}) => new Promise(r => { const n = ++id; pending.set(n, r); ws.send(JSON.stringify({ id: n, method, params })); });
const run = async code => (await cdp("Runtime.evaluate", { expression: code, awaitPromise: true, returnByValue: true })).result?.value;
const shot = async name => writeFileSync(`${out}/${name}.jpg`, Buffer.from((await cdp("Page.captureScreenshot", { format: "jpeg", quality: 85 })).data, "base64"));
const touch = (type, x, y) => cdp("Input.dispatchTouchEvent", { type, touchPoints: type === "touchEnd" ? [] : [{ x, y }] });
const place = sel => run(`(() => { const e = document.querySelector(${JSON.stringify(sel)}); e.scrollIntoView({ block: "center" }); const b = e.getBoundingClientRect(); return [b.x, b.y, b.width, b.height]; })()`);
const films = () => run(`[...document.querySelectorAll("video.jn-film")].map(v => (v.paused ? "stop " : "play ") + v.currentTime.toFixed(2)).join(" | ")`);
const table = () => run(`document.getElementById("jn-table").getAttribute("src") + " loaded=" + (document.getElementById("jn-table").naturalWidth > 0) + " retour=[" + document.getElementById("jn-retour").dataset.retour + "]"`);
// a spot of the plan, in metres from the chair (right, ahead) → pixels of the screen
const spot = (x, ahead) => run(`(() => { const s = document.querySelector(".jn-plan"), p = new DOMPoint(${x}, ${-ahead}).matrixTransform(s.getScreenCTM()); return [p.x, p.y]; })()`);
await cdp("Page.enable"); await cdp("Runtime.enable"); await cdp("Network.enable");

// ---- the phone
await cdp("Emulation.setDeviceMetricsOverride", { width: 412, height: 860, deviceScaleFactor: 2, mobile: true });
await cdp("Emulation.setTouchEmulationEnabled", { enabled: true });
await cdp("Page.navigate", { url }); await wait(2500);
console.log("wider than the screen:", await run("document.documentElement.scrollWidth + ' / ' + innerWidth"));
await shot("tel_haut");
await place('.variant[data-id="X0"] .screen'); await wait(2500);
console.log("films in a loop:", await films());
await run(`document.querySelector('[data-moment="5.6"]').click()`); await wait(900);
console.log("on « Tu joues »:", await films());
await place('.variant[data-id="T1"] .screen'); await wait(400); await shot("tel_T1");
await place(".jn-plan"); await wait(700);
console.log("side table:", await table()); await shot("tel_table");
const scrolled = await run("scrollY");
let [ax, ay] = await spot(-9, 11), [bx, by] = await spot(12, 7.5);
await touch("touchStart", ax, ay);
for (let i = 1; i <= 14; i++) { await touch("touchMove", ax + (bx - ax) * i / 14, ay + (by - ay) * i / 14); await wait(25); }
await touch("touchEnd"); await wait(700);
console.log("dragged with the finger:", await table(), "| page scrolled by", (await run("scrollY")) - scrolled);
await run(`document.querySelector('[data-vue="regard"]').click()`); await wait(600); await shot("tel_table_glissee");
await run(`(() => { const r = document.querySelector(".jn-reglage input"); r.value = 0; r.dispatchEvent(new Event("input", { bubbles: true })); })()`); await wait(500);
console.log("lowered:", await table());
await run(`document.querySelector("[data-remettre]").click()`); await wait(500);
console.log("put back:", await table());

// ---- the PC
await cdp("Emulation.setTouchEmulationEnabled", { enabled: false });
await cdp("Emulation.setDeviceMetricsOverride", { width: 1500, height: 1000, deviceScaleFactor: 1, mobile: false });
await run("localStorage.clear()"); await cdp("Page.reload"); await wait(2500);
await shot("pc_haut");
await place('.variant[data-id="X0"] .screen'); await wait(3500);
console.log("PC, films in a loop:", await films());
await run(`document.querySelector("[data-lent]").click()`); await wait(1500);
console.log("PC, slow motion:", await run(`document.querySelector("video.jn-film").playbackRate`), await films());
await place(".jn-plan"); await wait(700);
[ax, ay] = await spot(-9, 11); [bx, by] = await spot(-15, 4);
await cdp("Input.dispatchMouseEvent", { type: "mousePressed", x: ax, y: ay, button: "left", clickCount: 1 });
for (let i = 1; i <= 10; i++) { await cdp("Input.dispatchMouseEvent", { type: "mouseMoved", x: ax + (bx - ax) * i / 10, y: ay + (by - ay) * i / 10, button: "left", buttons: 1 }); await wait(20); }
await cdp("Input.dispatchMouseEvent", { type: "mouseReleased", x: bx, y: by, button: "left", clickCount: 1 }); await wait(700);
console.log("PC, dragged with the mouse:", await table()); await shot("pc_table");
await run("localStorage.clear()");
console.log("answers sent:", sent.length);
console.log(problems.length ? "PROBLEMS\n" + [...new Set(problems)].join("\n") : "no error");
chrome.kill(); await wait(400);
try { rmSync(profile, { recursive: true, force: true }); } catch {}
process.exit(0);
