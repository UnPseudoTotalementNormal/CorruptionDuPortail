// The bar of today, improved: same cork, same place, the camp's logo above its roles. One board, its options:
// fil: camp (from the logo to each of its roles) or nuit (one thread, role to role), charge (cuttings, tape, more threads),
// photo: bord, carre or pola, tour: fil (the thread counts the time), feutre (a felt pen circle) or bleu (today's bar).
// maj(vue, mode, t, dt, etat):
// etat.T = where the night is, in roles (2.5 = halfway through the third role's turn), etat.survol = the print under the pointer.
import { THREE, V, Scene, Photo, Fil, corde, epingle, noeud, plan, lueur, journal, matiere, filMat, mix, borne, doux, alea, hasard, ROUGE } from "./moteur.js";

const R = (k, nom, camp, corrompu = false) => ({ k, nom, camp, corrompu });
export const TABLES = {
  8: [R("uges", "Ugës", "innocent"), R("messager", "Messager", "innocent"), R("incomplet", "Incomplet", "innocent"), R("technomancien", "Technomancien", "innocent"), R("repenti", "Repenti", "innocent", true),
    R("abyss", "Abyss", "anomalie"), R("vahal", "Va'ahl", "anomalie"), R("dryade", "Dryade", "innocent"), R("gloubi", "Dr Gloubi", "innocent", true), R("orpheline", "Orpheline", "innocent"), R("luma", "Luma", "innocent")],
  14: [R("robot", "Robot", "solitaire"), R("uges", "Ugës", "innocent"), R("uges", "Ugës", "innocent"), R("messager", "Messager", "innocent", true), R("incomplet", "Incomplet", "innocent"), R("incomplet", "Incomplet", "innocent"), R("technomancien", "Technomancien", "innocent"), R("repenti", "Repenti", "innocent", true),
    R("abyss", "Abyss", "anomalie"), R("abyss", "Abyss", "anomalie"), R("vahal", "Va'ahl", "anomalie"), R("dryade", "Dryade", "innocent"), R("gloubi", "Dr Gloubi", "innocent", true), R("orpheline", "Orpheline", "innocent"), R("orpheline", "Orpheline", "innocent", true), R("chasseuse", "Chasseuse", "innocent"), R("luma", "Luma", "innocent")] };
const FACTICE = "orpheline";

// consecutive roles of one camp make a group, as in the game; `extra` = the room its sign takes, in prints
function ranger(roles, { g = -345, d = 345, extra = .8, max = 60 } = {}) {
  const gr = []; roles.forEach((r, i) => { const a = gr[gr.length - 1]; const e = { r, i }; if (a && a.camp === r.camp) a.l.push(e); else gr.push({ camp: r.camp, l: [e] }); });
  const u = roles.length + gr.length * extra, pas = Math.min(max, (d - g) / u); let x = (g + d) / 2 - pas * u / 2;
  gr.forEach(q => { q.x0 = x; q.lx = x + pas * extra / 2; x += pas * extra; q.l.forEach(e => { e.x = x + pas / 2; x += pas; }); q.x1 = x; q.cx = (q.l[0].x + q.l[q.l.length - 1].x) / 2; });
  return { gr, pas };
}
const laMat = new Map(); const logoTex = c => { if (!laMat.has(c)) { const t = new THREE.TextureLoader().load(new URL("tex/logo_" + c + ".webp", import.meta.url).href); t.colorSpace = THREE.SRGBColorSpace; t.anisotropy = 8; laMat.set(c, t); } return laMat.get(c); };
function medaillon(sc, camp, d) {                                             // the camp's logo as an enamel badge
  const g = new THREE.Group(), a = new THREE.Mesh(new THREE.CylinderGeometry(d / 2, d / 2, 2.6, 40), new THREE.MeshPhongMaterial({ color: "#5b4322", shininess: 60, specular: "#ffdf9a" })), b = new THREE.Mesh(new THREE.CircleGeometry(d / 2 * .985, 40), new THREE.MeshPhongMaterial({ map: logoTex(camp), shininess: 45, specular: "#55462e", emissive: "#ffffff", emissiveMap: logoTex(camp), emissiveIntensity: .22 }));
  a.rotation.x = Math.PI / 2; a.position.z = 1.3; b.position.z = 2.7; a.castShadow = b.receiveShadow = true; g.add(a, b); sc.add(g); return g;
}
function aiguille(sc) {
  const g = new THREE.Group(), m = new THREE.MeshPhongMaterial({ color: "#d9d6cf", shininess: 140, specular: "#ffffff" }), c = new THREE.Mesh(new THREE.CylinderGeometry(.85, .12, 25, 10), m), o = new THREE.Mesh(new THREE.TorusGeometry(1.15, .45, 6, 14), m);
  c.rotation.z = Math.PI / 2; c.position.x = 12.5; o.position.x = -.6; o.scale.x = 1.7; [c, o].forEach(x => x.castShadow = true); g.add(c, o); sc.add(g); return g;
}

class Piste extends Scene {
  constructor(roles, o) { super(o); this.roles = roles; this.n = roles.length; }
  photo(role, w, o) { const p = new Photo(this.g, role, w, o); this.photos.push(p); return p; }
  etapes(T) { const fini = T >= this.n; return { fini, i: fini ? this.n - 1 : Math.floor(T), f: fini ? 1 : T - Math.floor(T) }; }
  // every print, then the little light on the one whose turn it is
  poses(vue, mode, dt, t, e, o = {}) {
    const { i, fini } = this.etapes(e.T), actif = mode === "nuit" && !fini;
    this.photos.forEach((p, j) => p.maj(vue, dt, { survol: e.survol === p, eveil: actif && j === i ? 1 : 0, retrait: actif && j !== i ? 1 : 0, t, factice: e.factice && p.role.k === FACTICE, ...(mode === 'nuit' ? { haut: .12, gros: .95 } : { haut: .72, gros: 1 }), ...(typeof o === "function" ? o(p, j) : o) }));
    const p = this.photos[i]; this.sansFeu(); this.halo = this.halo || lueur(this.g); this.halo.visible = actif; if (actif) { const b = p.base, a = .26 + .04 * Math.sin(t * 5.3); this.halo.position.set(b.x, b.y - p.h * .45, .9); this.halo.scale.set(p.w * 2.5, p.h * 1.8, 1); this.halo.material.opacity = a; }
    this.eclaire(actif ? V(p.base.x, p.base.y) : null, actif ? 1 : 0); return { i, fini, actif };
  }
}
Piste.prototype.feu = function (v, c, f) { v.trace(c, f); if (!this.braise) { this.braise = lueur(this.g, "#ff9a3c"); this.braise2 = lueur(this.g, "#fff0c8"); } const p = c(f); [[this.braise, 26, .85], [this.braise2, 8, 1]].forEach(([b, s, o]) => { b.visible = true; b.position.set(p.x, p.y, p.z + 2.5); b.scale.set(s, s, 1); b.material.opacity = o; }); };
Piste.prototype.sansFeu = function () { if (this.braise) this.braise.visible = this.braise2.visible = false; };
const vibre = (f, a = 2.4) => a * Math.exp(-f * 10);

export class Barre extends Piste {
  constructor(roles, { fil = "camp", charge = false, photo = "bord", tour = "fil" } = {}) {
    super(roles); Object.assign(this, { fil, tour }); const nuit = fil === "nuit", { gr, pas } = ranger(roles, { g: nuit ? -330 : -352, d: nuit ? 342 : 352, extra: .42, max: 60 }), large = { bord: 54, carre: 55, pola: 47.5 }[photo], w = Math.min(large, pas * .97 + (roles.length > 14 ? 8 : 0)), laiton = { c: "#c9a14c", genre: "clou" }; this.gr = gr; this.rayons = []; this.extra = [];
    const haut = photo === "carre" ? 6 : 13, LY = 36.5;          // the pins' line, and the logos' own above it
    if (charge) [[-318, 8, 104, .09, 0], [-206, -14, 118, -.07, 1], [-92, 16, 106, .05, 2], [14, -12, 122, -.05, 3], [122, 14, 108, .08, 1], [226, -14, 114, -.06, 0], [318, 10, 104, .05, 2]].forEach(([x, y, l, r, k], i) => { const m = plan(this.g, journal(k, 420 + i % 2, 300), l, l * .72, { z: .5 + i * .12, coupe: true, courbe: 2, seed: i }); m.position.set(x, y, .5 + i * .12); m.rotation.z = r; });
    const scotch = matiere(null, { color: "#d9c48b", transparent: true, opacity: .62, roughness: .35, depthWrite: false });
    gr.forEach((q, gi) => {
      const d = Math.min(33, pas * 1.05); q.m = medaillon(this.g, q.camp, d); q.m.position.set(q.cx, LY, 5); q.m.rotation.z = alea(gi, .12);
      if (nuit) { const c = epingle(this.g, { ...laiton, r: 2.6, seed: gi }); c.position.set(q.cx, LY + d / 2 - 2.5, 6.5); }
      if (charge) [0, 1].forEach(n => new Fil(this.g, { n: 60, r: .95, mat: this.feutre(), ombre: false, m: 5 }).trace(u => { const a = u * 6.9 + gi + n, s = d * .60; return V(q.cx + Math.cos(a) * s * (1.02 + .06 * Math.sin(a * 2 + n) + n * .09), LY + Math.sin(a) * s * (.92 + .05 * Math.cos(a * 3) + n * .08), 4.2); }));
      q.l.forEach(e => {
        const dx = (e.x - q.cx) / 70, ph = this.photo(e.r, w, { style: photo, pin: { ...laiton, r: 2.9 }, courbe: charge ? 6 : 5, seed: e.i + 3 }); if (charge) ph.r0 *= 1.9;
        ph.base = { x: e.x, y: haut + (nuit ? (e.i % 2 ? -2 : 2) : Math.min(5, dx * dx * 3)), r: nuit ? 0 : -dx * .035, z: (e.i % 2) + (charge ? 2 : 0), s: 1 }; ph.nd = noeud(ph.i, 2.1, filMat(), 2.2); e.ph = ph;
        if (charge && e.i % 3 !== 1) { const a = new THREE.Mesh(new THREE.PlaneGeometry(w * .5, 9), scotch); a.position.set(w * .32, 1.5, 3.4); a.rotation.z = -.5; ph.i.add(a); }
        if (!nuit) this.rayons.push({ q, ph, f: new Fil(this.g, { r: 1.15 }), v: new Fil(this.g, { r: 1.45, mat: filMat("#ff3a22", 1), ombre: false }) }); });
    });
    if (nuit) {
      const bob = new THREE.Group(), bois = new THREE.MeshStandardMaterial({ color: "#a9743f", roughness: .5 }), rouge = new THREE.MeshStandardMaterial({ color: ROUGE, map: filMat().map.clone(), roughness: .8, emissive: ROUGE, emissiveIntensity: .12 }); rouge.map.repeat.set(1, 7); rouge.map.rotation = Math.PI / 2; rouge.map.needsUpdate = true;
      [[11, 3.4, 13.5, bois], [11, 3.4, -13.5, bois], [8.6, 24, 0, rouge], [3, 34, 0, bois]].forEach(([r, h, y, m]) => { const c = new THREE.Mesh(new THREE.CylinderGeometry(r, r, h, 28), m); c.position.y = y; c.castShadow = c.receiveShadow = true; bob.add(c); }); bob.position.set(-348, -29, 10); this.g.add(bob); this.bob = bob; this.aig = aiguille(this.g); this.finV = V(353, -20, 7); this.fils = [...this.photos, 0].map(() => new Fil(this.g, { n: 22, r: 1.2 }));
    } else {
      // the camps held together (Poyo, 26/12: no thread to the corners of the board)
      gr.slice(1).forEach((q, i) => new Fil(this.g, { n: 40, r: .85 }).trace(corde(V(gr[i].cx, 36.5, 4.4), V(q.cx, 36.5, 4.4), { mou: 5, zmin: 2 })));
    }
    if (charge) { const cl = []; for (let i = 0; i < 11; i++) { const v = V(-335 + i * 67 + alea(i + 8, 16), -50 + hasard(i + 3) * 3, 4); epingle(this.g, { ...laiton, r: 2.2, seed: i }).position.set(v.x, v.y, 0); cl.push(v); }
      this.photos.forEach((ph, i) => { [i % 2].forEach(k => { const x = ph.base.x + (k ? 1 : -1) * (48 + hasard(i * 3 + k) * 75), c = cl.reduce((s, q) => Math.abs(q.x - x) < Math.abs(s.x - x) ? q : s); this.extra.push({ a: i, c, f: new Fil(this.g, { n: 30, r: 1 }) }); }); if (i % 3 === 0 && i + 3 < this.n) this.extra.push({ a: i, b: i + 3, f: new Fil(this.g, { n: 30, r: 1 }) }); }); }
    this.cercle = new Fil(this.g, { n: 90, r: 1.5, mat: this.feutre(), ombre: false, m: 5 });
    this.bleu = new THREE.Mesh(new THREE.PlaneGeometry(1, 1), new THREE.MeshBasicMaterial({ color: "#3a4c96" })); this.g.add(this.bleu);
  }
  feutre() { return this._f || (this._f = new THREE.MeshStandardMaterial({ color: "#ff1c22", emissive: "#ff1c22", emissiveIntensity: .75, roughness: .5 })); }
  maj(vue, mode, t, dt, e) {
    this.mode(mode); const { i, actif, fini } = this.poses(vue, mode, dt, t, e), f = this.etapes(e.T).f, n = this.n, jour = mode === "jour";
    this.rayons.forEach(({ q, ph, f: x, v }, j) => { const on = actif && j === i, c = corde(V(q.cx, 36.5, 4.6), ph.attache(4), { mou: 0, vib: on ? vibre(f, 3) : 0, t }); x.trace(c); v.o.visible = false; if (on && this.tour === "fil") this.feu(v, c, f); });
    if (this.fils) {                                                           // sewn up to the role whose turn it is, then on to the next one
      const pt = k => k < 0 ? V(-340, -26, 14) : k < n ? this.photos[k].attache(4) : this.finV, P = jour || fini ? n + 1 : this.tour === "fil" ? i + 1 + doux(f) : i + doux(f * 7); let bout = null, dir = V(1, 0, 0);
      this.fils.forEach((x, j) => { const A = pt(j - 1), B = pt(j), v = borne(P - j); if (v >= 1) { x.trace(corde(A, B, { mou: 4 + hasard(j) * 2, vib: actif && j === i ? vibre(f) : 0, t })); return; } if (v <= 0) { x.o.visible = false; return; } const Q = V().lerpVectors(A, B, v); Q.z += 11 * Math.sin(Math.PI * v) + 3; x.trace(corde(A, Q, { mou: 5 * (1 - v) + 3, t })); bout = Q; dir = B.clone().sub(A); });
      this.photos.forEach((p, j) => p.nd.visible = j + 1 <= P + .001); const pose = !bout && P >= n; if (!bout) { bout = pose ? this.finV : pt(Math.min(n - 1, Math.floor(P) - 1)).add(V(1, 0, 6)); dir = pose ? V(.55, -1, 0) : V(1, .28, 0); } this.aig.position.copy(bout); this.aig.rotation.set(0, pose ? .1 : -.12, Math.atan2(dir.y, dir.x)); this.bob.rotation.y = -P * 1.7;
    }
    this.extra.forEach(l => { const A = this.photos[l.a].attache(4), B = (l.c || this.photos[l.b].attache(4)).clone(); if (l.c) { A.z = 2; B.z = 2.4; } l.f.trace(corde(A, B, { mou: 0, zmin: l.c ? 1.9 : 8, vib: actif && (l.a === i || l.b === i) ? vibre(f, 3) : 0, t })); });
    this.cercle.o.visible = this.bleu.visible = false; if (!actif) return; const p = this.photos[i], b = p.base;
    if (this.tour === "feutre") { const x = b.x, y = b.y + p.tenue - p.h / 2, a = p.w * .69, h = p.h * .59; this.cercle.trace(u => { const w = 1.9 + u * 11.4, k = 1 + .05 * Math.sin(w * 1.7) + u * .09; return V(x + Math.cos(w) * a * k, y + Math.sin(w) * h * k * .98, 17); }, doux(f)); }
    if (this.tour === "bleu") { const r = Math.max(.02, 1 - f), L = p.w * 1.1; this.bleu.visible = true; this.bleu.scale.set(L * r, 5.5, 1); this.bleu.position.set(b.x - L / 2 + L * r / 2, b.y + p.tenue - p.h * 1.1 + 1.2, 15); }
  }
}
export const FILS = { F1: { fil: "camp" }, F2: { fil: "nuit" }, F3: { fil: "camp", charge: true } }, PHOTOS = { P1: "bord", P2: "carre", P3: "pola" }, TOURS = { T0: "bleu", T1: "fil", T2: "feutre" };
export const ZONES = { nuit: [320, 40, 960, 290], jour: [330, 640, 700, 260], gros: [372, 92, 345, 150] };
export const prets = () => Promise.all(["innocent", "anomalie", "solitaire"].map(c => new Promise(ok => { const t = logoTex(c); const v = () => t.image && t.image.complete !== false && t.image.width ? ok() : setTimeout(v, 30); v(); })));
