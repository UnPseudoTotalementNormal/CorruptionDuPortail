// Draws every frame of v1.html: one board per set of options (thread, print, turn), shared by its night, its day and its close view.
// The sections add up: a frame of the prints or of the turn is drawn with the thread he picked, and the turn with his prints.
import { charge, dessine, sous, borne } from "./moteur.js";
import { Barre, FILS, PHOTOS, TOURS, TABLES, ZONES, prets } from "./barre.js";
const P = new URLSearchParams(location.search), num = (k, d) => P.has(k) ? +P.get(k) : d;
const etat = { n: num("n", 8), T: num("at", 0), auto: !P.has("at"), factice: P.has("factice") }, cadres = [], scenes = {};
const DUREE = { 8: 2.6, 14: 2 }, doigt = { c: null, x: 0, y: 0 };

let votes = {}; const lisVotes = () => { try { votes = JSON.parse(localStorage.getItem("mock" + location.pathname) || "{}"); } catch { votes = {}; } }; lisVotes(); setInterval(lisVotes, 700);
const aime = (ids, d) => ids.filter(i => (votes[i] || {}).vote === "like").pop() || d;
function options(id) {                                                         // what a variant's frames are drawn with
  const F = FILS[id] ? id : P.get("forme") || window.brForme || aime(Object.keys(FILS), "F1"), Ph = PHOTOS[id] ? id : P.get("photo") || (TOURS[id] ? aime(Object.keys(PHOTOS), "P1") : "P1"), T = TOURS[id] ? id : "T1"; return [F, Ph, T];
}
const scene = id => { const [F, Ph, T] = options(id), k = [F, Ph, T, etat.n].join(); return scenes[k] || (scenes[k] = new Barre(TABLES[etat.n], { ...(FILS[F] || FILS.F1), photo: PHOTOS[Ph], tour: TOURS[T] })); };

document.querySelectorAll("[data-vue]").forEach(el => {
  const vue = el.dataset.vue, c = { el, id: el.closest("[data-id]") ? el.closest("[data-id]").dataset.id : P.get("only"), vue, mode: vue === "jour" ? "jour" : "nuit", cv: el.querySelector("canvas"), z: ZONES[vue], vu: false, survol: null, leve: vue + cadres.length }; cadres.push(c);
  if (vue !== "gros") { const [x, y, w, h] = c.z; Object.assign(c.cv.style, { left: x + "px", top: y + "px", width: w + "px", height: h + "px" }); }   // the canvas covers only what is drawn
  const ou = e => { const r = c.cv.getBoundingClientRect(); doigt.c = c; doigt.x = c.z[0] + (e.clientX - r.left) / r.width * c.z[2]; doigt.y = c.z[1] + (e.clientY - r.top) / r.height * c.z[3]; };
  c.cv.addEventListener("pointermove", ou); c.cv.addEventListener("pointerdown", ou); c.cv.addEventListener("pointerleave", e => { if (e.pointerType === "mouse" && doigt.c === c) doigt.c = null; });
});
const oeil = new IntersectionObserver(l => l.forEach(e => { cadres.find(c => c.el === e.target).vu = e.isIntersecting; }), { rootMargin: "120px" }); cadres.forEach(c => oeil.observe(c.el));

const boutons = (a, f) => document.querySelectorAll("button[data-" + a + "]").forEach(b => { b.onclick = () => f(b); });
const choisi = (a, b) => document.querySelectorAll("button[data-" + a + "]").forEach(x => x.classList.toggle("on", x === b));
boutons("t", b => { choisi("t", b); etat.auto = b.dataset.t === "auto"; etat.T = etat.auto ? 0 : +b.dataset.t; });
boutons("n", b => { choisi("n", b); etat.n = +b.dataset.n; if (etat.auto) etat.T = 0; const x = document.querySelector("[data-x0]"); if (x) x.src = etat.n === 14 ? "img/jour_14_actuel.webp" : "img/jour_actuel.webp"; });
boutons("f", b => { etat.factice = !etat.factice; b.classList.toggle("on", etat.factice); });

let avant = 0, qualite = 1, lent = 0; const mes = [];
function image(ms) {
  requestAnimationFrame(image); const dt = Math.min(.1, (ms - avant) / 1000); if (dt < .012) return; avant = ms; const t = ms / 1000, n = TABLES[etat.n].length, d0 = performance.now();
  if (etat.auto) { etat.T += dt / DUREE[etat.n]; if (etat.T > n + 1.6) etat.T = 0; }
  const Tv = !etat.auto && etat.T === 6.55 && etat.n === 14 ? 10.55 : etat.T;
  cadres.forEach(c => {
    if (!c.vu) return; const s = scene(c.id), T = c.mode === "jour" ? n : Math.min(Tv, n);
    let v = null; if (P.has("survol")) v = s.photos[+P.get("survol")]; else if (doigt.c === c) { s.maj(c.leve, c.mode, t, 0, { T, survol: s.photos.includes(c.survol) ? c.survol : null, factice: etat.factice }); v = sous(s, doigt.x, doigt.y); }
    c.survol = v; c.cv.style.cursor = v ? "pointer" : ""; s.maj(c.leve, c.mode, t, dt, { T, survol: v, factice: etat.factice });
    if (c.vue === "gros") {                                                    // the close view follows the role whose turn it is
      const p = s.photos[Math.min(n - 1, Math.floor(T))], x = borne(800 + p.base.x * 1.15 * 1.05 - c.z[2] / 2 + 14, 345, 1255 - c.z[2]); c.gx = c.gx === undefined || P.has("at") ? x : c.gx + (x - c.gx) * Math.min(1, dt * 2.2); c.z = [c.gx, ...c.z.slice(1)]; }
    const l = c.vue === "gros" ? c.el.clientWidth / c.z[2] : c.el.clientWidth / 1600; dessine(s, c.cv, c.z, borne(l * devicePixelRatio * qualite, .55, c.vue === "gros" ? 4 : 2));
  });
  if (P.has("mesure")) { mes.push(performance.now() - d0); if (mes.length === 90) { mes.sort((a, b) => a - b); document.body.dataset.mesure = [cadres.filter(c => c.vu).length, "cadres", mes[45].toFixed(1), "ms, pire", mes[88].toFixed(1), "images/s", (1 / lent).toFixed(0)].join(" "); mes.length = 0; } }
  lent = lent * .95 + dt * .05; if (lent > .05 && qualite > .6) { qualite -= .1; lent = .02; }
}
Promise.all([charge(), prets()]).then(() => { document.body.dataset.pret = 1; requestAnimationFrame(image); }).catch(e => { console.error("barre-roles", e); document.querySelector("section > h2").insertAdjacentHTML("afterend", "<p>Les images n'ont pas pu se charger : " + e.message + "</p>"); });
