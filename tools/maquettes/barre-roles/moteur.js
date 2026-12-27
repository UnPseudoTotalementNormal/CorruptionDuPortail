// The role board of the game as real objects (cork, prints, pins, thread) under the game's own camera and lamp.
// Unit = one pixel of the 1600 x 900 screen, origin at its centre, y up, z toward the camera. The night's numbers are the
// scene's: camera 70 degrees, 15.01 units above the table (42.8 px a unit), board leaning 25 degrees, its lamp at (0, -5.26, 2).
import * as THREE from "three";
export { THREE };

const ICI = new URL(".", import.meta.url).href;
export const V = (x = 0, y = 0, z = 0) => new THREE.Vector3(x, y, z);
export const borne = (x, a = 0, b = 1) => Math.min(b, Math.max(a, x));
export const mix = (a, b, k) => a + (b - a) * k;
export const doux = x => { x = borne(x); return x * x * (3 - 2 * x); };
export const hasard = n => { const x = Math.sin(n * 127.1 + 11.7) * 43758.5453; return x - Math.floor(x); };
export const alea = (n, a) => (hasard(n) * 2 - 1) * a;                       // -a .. a, always the same for the same n
export const D = 450 / Math.tan(35 * Math.PI / 180);                         // the camera's height above the screen plane

// the cork, in its own units (the bar of today: 734 x 110), and where it stands at night and by day
export const LW = 734, LH = 110;
export const NUIT = { p: V(0, 268.4, 25.3), rx: 25 * Math.PI / 180, s: 1.15 }, JOUR = { p: V(678 - 800, 450 - 823, 0), rx: 0, s: .8424 };

// ---------------------------------------------------------------- pictures
const cam = new THREE.PerspectiveCamera(70, 16 / 9, 20, 2000); cam.position.set(0, 0, D);
const imgs = {}, texs = {};
const image = n => imgs[n] || (imgs[n] = new Promise((ok, no) => { const i = new Image(); i.onload = () => ok(i); i.onerror = () => no(new Error(n)); i.src = ICI + "tex/" + n + ".webp"; }));
export const PORTRAITS = ["abyss", "chasseuse", "gloubi", "dryade", "incomplet", "luma", "messager", "orpheline", "repenti", "robot", "technomancien", "uges", "vahal"];
const I = {};
export async function charge() {
  const noms = [...PORTRAITS, "logo_innocent", "logo_anomalie", "logo_solitaire", "m_corrompu", "liege", "liege_n", "bois"];
  await Promise.all([...noms.map(async n => { I[n] = await image(n); }), ...["40px Aurore", "40px Fell", "40px FellSC", "40px Garamond"].map(f => document.fonts.load(f))]);
}
const toile = (w, h) => { const c = document.createElement("canvas"); c.width = w; c.height = h; return [c, c.getContext("2d")]; };
const enTexture = (c, srgb = true) => { const t = new THREE.CanvasTexture(c); if (srgb) t.colorSpace = THREE.SRGBColorSpace; t.anisotropy = 8; return t; };
const memo = (k, f) => texs[k] || (texs[k] = f());

function grain(g, w, h, force, seed = 1) {                                    // paper fibres and dust
  const d = g.getImageData(0, 0, w, h), p = d.data; let s = seed * 7919 + 13;
  for (let i = 0; i < p.length; i += 4) { s = (s * 16807) % 2147483647; const v = (s / 2147483647 - .5) * force; p[i] += v; p[i + 1] += v; p[i + 2] += v * .9; }
  g.putImageData(d, 0, 0);
}
function taches(g, w, h, n, seed, coul = "90,52,20") {
  for (let i = 0; i < n; i++) { const x = hasard(seed + i) * w, y = hasard(seed + i + 50) * h, r = (.08 + hasard(seed + i + 90) * .3) * w, q = g.createRadialGradient(x, y, 0, x, y, r); q.addColorStop(0, `rgba(${coul},.16)`); q.addColorStop(.75, `rgba(${coul},.07)`); q.addColorStop(1, `rgba(${coul},0)`); g.fillStyle = q; g.fillRect(0, 0, w, h); }
}
function bords(g, w, h, a = .3, l = 26) {                                     // edges browned by time
  [[0, 0, l, 0], [w, 0, w - l, 0], [0, 0, 0, l], [0, h, 0, h - l]].forEach(q => { const d = g.createLinearGradient(...q); d.addColorStop(0, `rgba(70,38,14,${a})`); d.addColorStop(1, "rgba(70,38,14,0)"); g.fillStyle = d; g.fillRect(0, 0, w, h); });
}

// a print of a role: `style` bord (a cream edge), carre (the same, square as today), pola (a wide foot with the name by hand)
export const FORMATS = { bord: [288, 384, 14, 14, 14], pola: [288, 384, 20, 20, 84], carre: [288, 288, 14, 14, 14] };
export const rapport = s => { const [w, h, c, a, b] = FORMATS[s]; return (h + a + b) / (w + 2 * c); };
export function tirage(k, nom, style, gris) {
  return memo([k, style, gris].join(), () => {
    const [w, h, c, haut, bas] = FORMATS[style], W = w + 2 * c, H = h + haut + bas, [cv, g] = toile(W, H), im = I[k], seed = k.length * 31 + k.charCodeAt(0);
    g.fillStyle = "#eee2c8"; g.fillRect(0, 0, W, H);
    taches(g, W, H, 4, seed); grain(g, W, H, 22, seed); bords(g, W, H, .28, 20);
    g.save(); if (gris) g.filter = "grayscale(1) contrast(.92) brightness(1.05)";
    const hs = Math.min(im.height, im.width * h / w); g.drawImage(im, 0, (im.height - hs) * .35, im.width, hs, c, haut, w, h); g.restore();
    const r = g.createLinearGradient(c, haut, c + w, haut + h); r.addColorStop(0, "rgba(255,240,215,.13)"); r.addColorStop(.35, "rgba(255,240,215,0)"); r.addColorStop(1, "rgba(20,8,2,.22)"); g.fillStyle = r; g.fillRect(c, haut, w, h);
    g.strokeStyle = "rgba(30,14,6,.55)"; g.lineWidth = 2; g.strokeRect(c, haut, w, h);
    if (bas > 40) {
      let t = 66; g.fillStyle = "#2a160c"; g.textAlign = "center"; g.textBaseline = "middle";
      do { g.font = `${t}px Aurore`; t -= 2; } while (g.measureText(nom).width > W - 14 && t > 26);
      g.fillText(nom, W / 2, h + haut + bas / 2 + 8);
    }
    return enTexture(cv);
  });
}

export const kraft = (w, h, seed = 1, base = "#b98d58") => { const [c, g] = toile(w, h); g.fillStyle = base; g.fillRect(0, 0, w, h); taches(g, w, h, 6, seed, "70,38,12"); grain(g, w, h, 26, seed); g.globalAlpha = .05; for (let i = 0; i < h; i += 3) { g.fillStyle = hasard(i + seed) > .5 ? "#fff" : "#000"; g.fillRect(0, i, w, 1); } g.globalAlpha = 1; bords(g, w, h, .3, 18); return [c, g]; };
// torn outline: what is outside is taken off
function dechire(g, w, h, seed, a = 6, cotes = "hbgd") {
  g.globalCompositeOperation = "destination-in"; g.beginPath(); const pas = 9, m = (i, c) => cotes.includes(c) ? hasard(seed + i * 1.7) * a + (hasard(seed + i * .31) * a * .6) : 0;
  for (let x = 0; x <= w; x += pas) g.lineTo(x, m(x, "h")); for (let y = 0; y <= h; y += pas) g.lineTo(w - m(y + 300, "d"), y); for (let x = w; x >= 0; x -= pas) g.lineTo(x, h - m(x + 700, "b")); for (let y = h; y >= 0; y -= pas) g.lineTo(m(y + 900, "g"), y);
  g.closePath(); g.fillStyle = "#000"; g.fill(); g.globalCompositeOperation = "source-over";
}
export const CAMPS = { innocent: { nom: "Innocents", c: "#4f9a35", clair: "#7ed957" }, anomalie: { nom: "Anomalies", c: "#c01d1d", clair: "#ff3131" }, solitaire: { nom: "Solitaires", c: "#d07a1e", clair: "#ffbd59" } };
export function etiquette(camp, w = 300, h = 74, opt = {}) {
  return memo(["et", camp, w, h, opt.base, opt.nu].join(), () => {
    const [c, g] = kraft(w, h, camp.length, opt.base || "#e2cda2"); const s = h * .74; if (!opt.nu) g.drawImage(I["logo_" + camp], h * .2, (h - s) / 2, s, s);
    g.fillStyle = "#2c170b"; g.textBaseline = "middle"; g.textAlign = "left"; let t = h * .66; do { g.font = `${t}px FellSC`; t -= 1; } while (g.measureText(CAMPS[camp].nom).width > w - h * (opt.nu ? .6 : 1.35) && t > 12);
    g.fillText(CAMPS[camp].nom, h * (opt.nu ? .32 : 1.12), h * .54); dechire(g, w, h, camp.length * 3, 5, "gd"); return enTexture(c);
  });
}
export const JOURNAUX = [
  ["Les rôles se réveillent", "Les rôles se réveillent toujours dans le même ordre. Chacun a un temps pour agir ; s'il ne fait rien, la nuit continue. Les joueurs enchaînés ne se réveillent plus."],
  ["Abattre le portail", "Quand toutes les Anomalies sont enchaînées, Va'ahl a une dernière chance : abattre le portail. Il désigne un à un les joueurs dont le rôle est encore caché et devine leur rôle."],
  ["Lié par l'encre", "Chaque soir, il peut rendre visite à un joueur différent. Ainsi, il crée un groupe privé où lui et l'invité peuvent discuter jusqu'à la prochaine nuit."],
  ["Corrompu", "Un Innocent guéri de la corruption par Dr Gloubi ou la Dryade. On ne peut l'être qu'une fois par partie."]];
export function journal(i, w = 420, h = 300) {
  return memo("jo" + i + w, () => {
    const [titre, txt] = JOURNAUX[i % 4], [c, g] = toile(w, h); g.fillStyle = ["#d8c8a2", "#cdbb93", "#e0d2b0", "#c9b389"][i % 4]; g.fillRect(0, 0, w, h); taches(g, w, h, 5, i * 9 + 2);
    g.fillStyle = "#2b1c10"; g.textBaseline = "top"; let t = 50; do { g.font = `${t}px Fell`; t--; } while (g.measureText(titre).width > w - 36); g.fillText(titre, 18, 14); g.fillRect(18, 18 + t + 10, w - 36, 2);
    g.font = "19px Garamond"; const col = (w - 54) / 2; let x = 18, y = t + 40, l = ""; const mots = (txt + " " + txt).split(" ");
    for (const m of mots) { if (g.measureText(l + m).width > col) { g.fillText(l, x, y); l = ""; y += 21; if (y > h - 28) { y = t + 40; x += col + 18; if (x > w - 40) break; } } l += m + " "; }
    grain(g, w, h, 30, i + 3); bords(g, w, h, .35, 30); dechire(g, w, h, i * 5 + 1, 11); return enTexture(c);
  });
}
const torsade = () => memo("torsade", () => { const [c, g] = toile(32, 32); g.fillStyle = "#fff"; g.fillRect(0, 0, 32, 32); for (let y = -32; y < 64; y += 16) { const q = g.createLinearGradient(0, y, 6, y + 16); g.beginPath(); g.moveTo(0, y); g.lineTo(32, y + 32); g.lineTo(32, y + 37); g.lineTo(0, y + 5); g.closePath(); g.fillStyle = "rgba(0,0,0,.5)"; g.fill(); } const t = enTexture(c); t.wrapS = t.wrapT = THREE.RepeatWrapping; return t; });
const rond = () => memo("rond", () => { const [c, g] = toile(128, 128), q = g.createRadialGradient(64, 64, 0, 64, 64, 64); q.addColorStop(0, "rgba(255,255,255,1)"); q.addColorStop(.35, "rgba(255,255,255,.45)"); q.addColorStop(1, "rgba(255,255,255,0)"); g.fillStyle = q; g.fillRect(0, 0, 128, 128); return enTexture(c); });
const flou = () => memo("flou", () => { const [c, g] = toile(256, 128); g.filter = "blur(11px)"; g.fillStyle = "#000"; g.fillRect(28, 28, 200, 72); return enTexture(c); });
const dedans = () => memo("dedans", () => { const [c, g] = toile(734, 110); [[0, 0, 0, 24, .75], [0, 110, 0, 92, .5], [0, 0, 22, 0, .6], [734, 0, 712, 0, .6]].forEach(([a, b, x, y, k]) => { const q = g.createLinearGradient(a, b, x, y); q.addColorStop(0, `rgba(15,8,3,${k})`); q.addColorStop(1, "rgba(15,8,3,0)"); g.fillStyle = q; g.fillRect(0, 0, 734, 110); }); return enTexture(c); });

// ---------------------------------------------------------------- materials
const boisMat = () => memo("boisMat", () => { const t = enTexture(I.bois); t.wrapS = t.wrapT = THREE.RepeatWrapping; return new THREE.MeshStandardMaterial({ map: t, color: "#8a5a36", roughness: .6 }); });
export const matiere = (map, o = {}) => new THREE.MeshStandardMaterial({ map, roughness: .72, side: THREE.DoubleSide, ...o });
const metal = c => memo("metal" + c, () => new THREE.MeshPhongMaterial({ color: c, shininess: 95, specular: "#ffffff" }));
const laqueNoms = {};
const laque = c => laqueNoms[c] || (laqueNoms[c] = new THREE.MeshPhongMaterial({ color: c, shininess: 120, specular: "#ffe9d0", emissive: c, emissiveIntensity: .10 }));
export const ROUGE = "#ee2029";
const filMats = {};
export const filMat = (c = ROUGE, vif = 0) => filMats[c + vif] || (filMats[c + vif] = new THREE.MeshStandardMaterial({ color: c, map: torsade(), roughness: .8, emissive: vif ? "#ff7a24" : c, emissiveIntensity: vif ? 3.2 : .5 }));

// ---------------------------------------------------------------- objects
export class Fil {                                                             // a thread drawn along f(u), u from 0 to `vu`
  constructor(sc, { n = 26, r = 1.15, mat = filMat(), ombre = true, m = 7 } = {}) {
    this.n = n; this.m = m; this.r = r; const g = new THREE.BufferGeometry(), N = (n + 1) * (m + 1), idx = [];
    ["position", "normal"].forEach(a => g.setAttribute(a, new THREE.BufferAttribute(new Float32Array(N * 3), 3))); g.setAttribute("uv", new THREE.BufferAttribute(new Float32Array(N * 2), 2));
    for (let i = 0; i < n; i++) for (let j = 0; j < m; j++) { const a = i * (m + 1) + j, b = a + m + 1; idx.push(a, b, a + 1, b, b + 1, a + 1); }
    g.setIndex(idx); this.o = new THREE.Mesh(g, mat); this.o.frustumCulled = false; this.o.castShadow = ombre; sc.add(this.o);
  }
  trace(f, vu = 1, r = this.r) {
    this.o.visible = vu > .004; if (!this.o.visible) return this;
    const { n, m } = this, g = this.o.geometry, P = g.attributes.position.array, Nn = g.attributes.normal.array, U = g.attributes.uv.array, pts = []; let s = 0, k = 0, q = 0;
    for (let i = 0; i <= n; i++) pts.push(f(i / n * vu));
    const t = V(), a = V(), b = V(), z = V(0, 0, 1);
    for (let i = 0; i <= n; i++) {
      t.subVectors(pts[Math.min(n, i + 1)], pts[Math.max(0, i - 1)]); if (t.lengthSq() < 1e-8) t.set(1, 0, 0); t.normalize(); a.crossVectors(z, t); if (a.lengthSq() < 1e-4) a.set(1, 0, 0); a.normalize(); b.crossVectors(t, a);
      if (i) s += pts[i].distanceTo(pts[i - 1]);
      for (let j = 0; j <= m; j++) { const w = j / m * Math.PI * 2, c = Math.cos(w), d = Math.sin(w), x = a.x * c + b.x * d, y = a.y * c + b.y * d, h = a.z * c + b.z * d; P[k] = pts[i].x + x * r; P[k + 1] = pts[i].y + y * r; P[k + 2] = pts[i].z + h * r; Nn[k] = x; Nn[k + 1] = y; Nn[k + 2] = h; k += 3; U[q++] = j / m; U[q++] = s / (r * 5.5); }
    }
    g.attributes.position.needsUpdate = g.attributes.normal.needsUpdate = g.attributes.uv.needsUpdate = true; return this;
  }
}
// from a to b: `mou` = how low it hangs, `vib` = how much it trembles
export const corde = (a, b, { mou = 0, vib = 0, t = 0, zmin = 3.2 } = {}) => u => { const k = 4 * u * (1 - u), v = vib * Math.sin(Math.PI * u) * Math.sin(t * 47); return V(mix(a.x, b.x, u), mix(a.y, b.y, u) - mou * k + v, Math.max(zmin, mix(a.z, b.z, u) - mou * .25 * k) + v * .4); };

export function epingle(sc, { c = "#b3121a", genre = "boule", r = 4.1, seed = 0 } = {}) {
  const g = new THREE.Group(), add = (geo, mat, z, rx = 0) => { const m = new THREE.Mesh(geo, mat); m.position.z = z; m.rotation.x = rx; m.castShadow = true; g.add(m); return m; };
  if (genre === "boule") { add(new THREE.CylinderGeometry(.55, .4, 9, 8), metal("#cfc8bd"), 4.5, Math.PI / 2); add(new THREE.SphereGeometry(r, 22, 16), laque(c), 10.5); }
  else if (genre === "clou") { const m = add(new THREE.SphereGeometry(r, 20, 10, 0, Math.PI * 2, 0, Math.PI / 2), metal(c), 5, Math.PI / 2); m.scale.y = .6; add(new THREE.CylinderGeometry(.7, .7, 6, 8), metal("#7b6640"), 3, Math.PI / 2); }
  else { add(new THREE.CylinderGeometry(.5, .4, 8, 8), metal("#cfc8bd"), 4, Math.PI / 2); add(new THREE.CylinderGeometry(r * .78, r * .95, 1.8, 20), laque(c), 6.6, Math.PI / 2); add(new THREE.CylinderGeometry(r * .82, r * .5, 6.4, 20), laque(c), 10.4, Math.PI / 2); add(new THREE.CylinderGeometry(r, r * .9, 1.8, 20), laque(c), 14, Math.PI / 2); }
  g.rotation.set(alea(seed + 3, .16) - .1, alea(seed + 5, .2), 0); sc.add(g); return g;
}
export function noeud(sc, r = 2.1, mat = filMat(), z = 5.6) {                          // the thread's turns around a pin
  const g = new THREE.Group(); [0, 1].forEach(i => { const m = new THREE.Mesh(new THREE.TorusGeometry(r, .95, 7, 18), mat); m.position.z = z + i * 1.5; m.rotation.set(.16 - i * .3, .12, i * 2); m.castShadow = true; g.add(m); }); sc.add(g); return g;
}
export function plan(sc, map, w, h, { z = .6, courbe = 0, coupe = false, seed = 0, ...o } = {}) {       // a sheet of paper, a little curled
  const g = new THREE.PlaneGeometry(w, h, 8, 8), p = g.attributes.position; if (courbe) { for (let i = 0; i < p.count; i++) { const x = p.getX(i) / w * 2, y = p.getY(i) / h * 2, bas = Math.max(0, -y), c = Math.max(0, x * (hasard(seed) > .5 ? 1 : -1)); p.setZ(i, courbe * (bas * bas * .55 + bas * c * c * .9 + x * x * .12)); } g.computeVertexNormals(); }
  const m = new THREE.Mesh(g, matiere(map, { alphaTest: coupe ? .5 : 0, ...o })); m.position.z = z; m.castShadow = m.receiveShadow = true; sc.add(m); return m;
}
export function lueur(sc, c = "#ffb45e") { const m = new THREE.Mesh(new THREE.PlaneGeometry(1, 1), new THREE.MeshBasicMaterial({ map: rond(), color: c, transparent: true, blending: THREE.AdditiveBlending, depthWrite: false })); sc.add(m); return m; }

export class Photo {                                                           // hangs from its pin (the group's origin)
  constructor(sc, role, w, { style = "bord", pin = null, tenue = 5, courbe = 5, seed = 0, relief = 1.2 } = {}) {
    const h = w * rapport(style); Object.assign(this, { role, w, h, style, tenue, seed, base: { x: 0, y: 0, r: 0, z: 0, s: 1 }, leve: {}, r0: alea(seed * 3 + 1, .055) });
    this.o = new THREE.Group(); this.i = new THREE.Group(); this.o.add(this.i); sc.add(this.o);
    this.m = plan(this.i, tirage(role.k, role.nom, style, false), w, h, { z: relief, courbe, seed: seed + 7 }); this.m.position.y = tenue - h / 2; this.m.userData.photo = this;
    this.marques = new THREE.Group(); this.i.add(this.marques);
    this.lotus = plan(this.marques, memo("lotus", () => enTexture(I.m_corrompu)), w * .38, w * .38, { z: 4 + courbe * .5, coupe: true }); const [, , , , pied] = FORMATS[style] || [0, 0, 0, 0, 0]; this.lotus.position.set(-w * .30, tenue - h + w * .2 + (pied > 40 ? pied / (FORMATS[style][0] + 2 * FORMATS[style][2]) * w : 0), 4 + courbe * .5);
    if (pin) { this.pin = epingle(this.i, { ...pin, seed }); }
  }
  // where the thread is tied, in the board's units
  attache(z = 7) { const s = this.o.scale.x; return V(this.o.position.x, this.o.position.y, this.o.position.z + z * s); }
  maj(vue, dt, { survol = false, eveil = 0, t = 0, haut = .75, gros = 1.15, cote = 0, factice = false, souffle = 0, corrompu = this.role.corrompu, retrait = 0, monte = 3 } = {}) {
    const L = this.leve[vue] || (this.leve[vue] = { s: 0, e: 0 }); L.s += (survol - L.s) * Math.min(1, dt * 11); L.e += (eveil - L.e) * Math.min(1, dt * 6); L.r = (L.r || 0) + ((survol ? 0 : retrait) - (L.r || 0)) * Math.min(1, dt * 5); this.m.material.color.setScalar(1 - .42 * L.r);
    const k = L.s, e = L.e * (1 - k), b = this.base, bal = (souffle || 0) * Math.sin(t * 1.7 + this.seed) + L.e * .025 * Math.sin(t * 3.1);
    this.o.position.set(b.x + k * cote, b.y + k * haut * this.h * b.s + e * monte, b.z + k * 46 + e * 7); this.o.scale.setScalar(b.s * (1 + k * gros + e * .10)); this.o.rotation.z = (b.r + this.r0 * (1 - e)) * (1 - k) + bal * (1 - k); this.o.rotation.x = -k * this.incline;
    const map = tirage(this.role.k, this.role.nom, this.style, factice); if (this.m.material.map !== map) this.m.material.map = map;
    this.lotus.visible = !!corrompu; return this;
  }
}
Photo.prototype.incline = 0;

// ---------------------------------------------------------------- the scene of one direction
export class Scene {
  constructor({ liege = true } = {}) {
    this.sc = new THREE.Scene(); this.g = new THREE.Group(); this.sc.add(this.g); this.photos = [];
    this.amb = new THREE.HemisphereLight("#ffe3c2", "#6b4630", 1); this.sc.add(this.amb);
    this.spot = new THREE.SpotLight("#ffd199", 1, 0, 1.02, .55, 2); this.spot.position.set(-40, 420, 440); this.spot.target.position.copy(NUIT.p); this.sc.add(this.spot, this.spot.target);
    this.jour = new THREE.DirectionalLight("#ffdcb4", 1); this.sc.add(this.jour, this.jour.target);
    [this.spot, this.jour].forEach(l => { l.castShadow = true; l.shadow.radius = 3.2; l.shadow.intensity = .82; l.shadow.bias = -.0016; l.shadow.normalBias = 1.1; }); this.spot.shadow.mapSize.set(3072, 2048); this.jour.shadow.mapSize.set(2560, 1024);
    this.spot.shadow.camera.near = 120; this.spot.shadow.camera.far = 1300;
    this.eveil = new THREE.PointLight("#ffae58", 0, 150, 1.3); this.sc.add(this.eveil);
    this.table = new THREE.Mesh(new THREE.PlaneGeometry(1600, 900), new THREE.ShadowMaterial({ opacity: .42 })); this.table.receiveShadow = true; this.sc.add(this.table);
    if (liege) this.liege();
  }
  liege(w = LW, h = LH) {
    const f = n => { const t = enTexture(I[n], n === "liege"); t.wrapS = t.wrapT = THREE.RepeatWrapping; t.repeat.set(5.9 * w / LW, .885 * h / LH); return t; };
    const m = new THREE.Mesh(new THREE.BoxGeometry(w, h, 8), new THREE.MeshStandardMaterial({ map: f("liege"), normalMap: f("liege_n"), normalScale: new THREE.Vector2(.9, .9), roughness: 1 })); m.position.z = -4; m.receiveShadow = m.castShadow = true;
    const c = new THREE.Group(), e = 10, b = boisMat(), p = (x, y, l, H, r) => { const G = new THREE.BoxGeometry(l, H, 8), uv = G.attributes.uv; for (let i = 0; i < uv.count; i++) uv.setXY(i, uv.getX(i) * l / 240, uv.getY(i) * H / 90 + r); const q = new THREE.Mesh(G, b); q.position.set(x, y, 1); q.castShadow = q.receiveShadow = true; c.add(q); };
    p(0, h / 2 + e / 2, w + 2 * e, e, .1); p(0, -h / 2 - e / 2, w + 2 * e, e, .5); p(-w / 2 - e / 2, 0, e, h, .3); p(w / 2 + e / 2, 0, e, h, .8);
    const o = new THREE.Mesh(new THREE.PlaneGeometry(w, h), new THREE.MeshBasicMaterial({ map: dedans(), transparent: true, depthWrite: false })); o.position.z = .25; o.renderOrder = 1; c.add(o);
    const s = new THREE.Mesh(new THREE.PlaneGeometry((w + 20) * 1.28, (h + 20) * 1.78), new THREE.MeshBasicMaterial({ map: flou(), transparent: true, opacity: .8, depthWrite: false })); s.position.z = -9; s.renderOrder = -2; c.add(s);
    this.planche = new THREE.Group(); this.planche.add(m, c); this.cadre = c; this.g.add(this.planche); return this.planche;
  }
  pose({ p, rx, s }) { this.g.position.copy(p); this.g.rotation.x = rx; this.g.scale.setScalar(s); }
  // night: the cork's lamp; day: the room's light, from the upper left
  mode(m) {
    const n = m === "nuit"; this.m = m; this.pose(n ? NUIT : JOUR); this.spot.visible = n; this.jour.visible = !n; this.table.visible = n; if (this.cadre) this.cadre.visible = !n; Photo.prototype.incline = n ? NUIT.rx : 0;
    this.spot.intensity = REG.spot; this.spot.color.set(REG.coul); this.amb.intensity = n ? REG.amb : REG.ambJ; this.jour.intensity = REG.jour; this.jour.color.set(REG.coulJ);
    if (!n) { const c = this.g.position, q = this.jour.shadow.camera, z = this.zoneJour || [340, 90]; this.jour.position.set(c.x - 150, c.y + 260, 420); this.jour.target.position.copy(c); q.left = -z[0]; q.right = z[0]; q.top = z[1]; q.bottom = -z[1]; q.near = 100; q.far = 900; q.updateProjectionMatrix(); }
  }
  eclaire(p, k) { this.eveil.visible = true; this.eveil.intensity = 620 * k; if (p) { this.g.updateMatrixWorld(); this.eveil.position.copy(this.g.localToWorld(V(p.x, p.y - 20, 60))); } }
}

// ---------------------------------------------------------------- one renderer for every frame of the page
export const REG = { spot: 1.45e6, amb: .36, coul: "#ffe0b8", expo: 1, jour: 1.62, ambJ: .8, coulJ: "#ffffff" }; let rendu, RW = 0, RH = 0; export const lerendu = () => rendu;
export function dessine(scene, canvas, [x, y, w, h], ech) {
  if (!rendu) { rendu = new THREE.WebGLRenderer({ antialias: true, alpha: true, preserveDrawingBuffer: true }); rendu.shadowMap.enabled = true; rendu.shadowMap.type = THREE.PCFShadowMap; rendu.setPixelRatio(1); rendu.setClearColor(0, 0); rendu.toneMapping = THREE.ACESFilmicToneMapping; rendu.toneMappingExposure = REG.expo; }
  const W = Math.round(w * ech), H = Math.round(h * ech); if (W > RW || H > RH) { RW = Math.max(RW, W); RH = Math.max(RH, H); rendu.setSize(RW, RH, false); }
  if (canvas.width !== W || canvas.height !== H) { canvas.width = W; canvas.height = H; }
  cam.setViewOffset(1600, 900, x, y, w, h); rendu.setViewport(0, 0, W, H); rendu.setScissor(0, 0, W, H); rendu.setScissorTest(true); rendu.clear(); rendu.render(scene.sc, cam);
  const g = canvas.getContext("2d"); g.clearRect(0, 0, W, H); g.drawImage(rendu.domElement, 0, RH - H, W, H, 0, 0, W, H);
}
const rayon = new THREE.Raycaster();
export function sous(scene, x, y) {                                            // the print under a point of the 1600 x 900 screen
  cam.clearViewOffset(); cam.updateMatrixWorld(); rayon.setFromCamera(new THREE.Vector2(x / 800 - 1, 1 - y / 450), cam);
  scene.g.updateMatrixWorld(true); const t = rayon.intersectObjects(scene.photos.map(p => p.m), false)[0]; return t ? t.object.userData.photo : null;
}
export const ecran = (x, y, z = 0) => V((x - 800) * (D - z) / D, (450 - y) * (D - z) / D, z);          // a pixel of the screen, at a height
