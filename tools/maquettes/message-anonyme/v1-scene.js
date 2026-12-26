// The letter paper and the game's envelope in 3D over the real capture, then the real film of the letter burning.
// World units = pixels of the 1600 x 900 stage. One renderer for every frame; only the frames on screen are drawn.
import * as THREE from "three";
import { GLTFLoader } from "../objets-animes/trois/GLTFLoader.js";

const asked = new URLSearchParams(location.search);
const TEXTES = {
  court: "Kiwi ment. Hier il a dit qu'il était la Dryade.",
  long: "Kiwi est corrompu, soignez-la cette nuit s'il vous plaît, c'est pas une Anomalie",
  plein: "Écoutez-moi bien. Kiwi dit qu'elle est la Dryade, mais la première nuit elle a visité Brandon et le lendemain Brandon était corrompu. " +
    "Wouh l'a défendue deux fois sans raison, et Alex n'a jamais voté contre elle. Je ne peux pas dire qui je suis, sinon je suis mort demain. " +
    "Regardez les votes du premier jour : trois voix sur Mochi, toutes venues du même côté de la table. Si on enchaîne Kiwi aujourd'hui, on saura tout de suite. " +
    "Et surtout ne soignez pas Uptn, il ment aussi. Brûlez cette lettre.",
  vide: "",
};
const LIMITE = 512; // bytes, like the game
const octets = s => new TextEncoder().encode(s).length;
const couper = s => { while (octets(s) > LIMITE) s = s.slice(0, -1); return s; };

const clamp = (x, a = 0, b = 1) => Math.min(b, Math.max(a, x));
const seg = (t, a, b) => clamp((t - a) / (b - a));
const doux = k => k * k * (3 - 2 * k);
const sort = k => 1 - Math.pow(1 - k, 3);
const mix = (a, b, k) => a + (b - a) * k;
const rebond = k => k >= 1 ? 1 : 1 + 1.9 * Math.pow(k - 1, 3) + .9 * Math.pow(k - 1, 2);

// ---------- the scene ----------
const rendu = new THREE.WebGLRenderer({ antialias: true, alpha: true, preserveDrawingBuffer: true });
rendu.shadowMap.enabled = true;
rendu.shadowMap.type = THREE.PCFSoftShadowMap;
const scene = new THREE.Scene();
const cam = new THREE.PerspectiveCamera(2 * Math.atan(450 / 1900) * 180 / Math.PI, 16 / 9, 100, 4000);
cam.position.z = 1900;
scene.add(new THREE.HemisphereLight(0xfff6e6, 0x86705a, 1.68));
const soleil = new THREE.DirectionalLight(0xfff4e0, 1.62);
soleil.position.set(-420, 620, 1300);
soleil.castShadow = true;
soleil.shadow.mapSize.set(2048, 2048);
Object.assign(soleil.shadow.camera, { left: -900, right: 900, top: 600, bottom: -600, near: 100, far: 2600 });
soleil.shadow.radius = 5;
soleil.shadow.bias = -.0012;
scene.add(soleil);
const flamme = new THREE.PointLight(0xffcf98, 105000, 0, 2); // the candle, low on the right
flamme.position.set(330, -230, 330);
scene.add(flamme);
const sol = new THREE.Mesh(new THREE.PlaneGeometry(3000, 2000), new THREE.ShadowMaterial({ opacity: .5 }));
sol.receiveShadow = true;
scene.add(sol);

const texte = (url, srgb = true) => {
  const t = new THREE.TextureLoader().load(url, () => { tousSales = true; });
  if (srgb) t.colorSpace = THREE.SRGBColorSpace;
  t.anisotropy = 8;
  return t;
};
let tousSales = true;

// ---------- the envelope: back, pocket, flap that bends, and its seal on the flap ----------
const EW = 1.765, FLAP = .66;
const profFlap = u => .1 + .56 * (1 - Math.sqrt(Math.pow(2 * u - 1, 2) + .006)) / (1 - Math.sqrt(.006));
const profPoche = u => .025 + .4 * (1 - Math.sqrt(Math.pow(2 * u - 1, 2) + .012)) / (1 - Math.sqrt(.012));
const uni = texte("img/env_uni.webp");
const mat = (o = {}) => new THREE.MeshStandardMaterial({ roughness: .96, metalness: 0, map: uni, color: 0xf2f4ea, ...o });

function bordure(largeur, prof, sens) { // a texture with the edge of the flap or of the pocket: a pale lip and its dark line
  const c = document.createElement("canvas"); c.width = 1024; c.height = 580;
  const x = c.getContext("2d");
  const im = new Image();
  const t = new THREE.CanvasTexture(c); t.colorSpace = THREE.SRGBColorSpace; t.anisotropy = 8;
  im.onload = () => {
    x.drawImage(im, 0, 0, 1024, 580);
    x.filter = "blur(1.5px)";
    for (const [d, w, col] of [[0, 7, "rgba(96,62,28,.55)"], [7, 5, "rgba(255,240,205,.55)"]]) {
      x.strokeStyle = col; x.lineWidth = w; x.beginPath();
      for (let i = 0; i <= 80; i++) { const u = i / 80, y = (prof(u) + sens * (d + 2) / 580) * 580; i ? x.lineTo(u * 1024, y) : x.moveTo(0, y); }
      x.stroke();
    }
    t.needsUpdate = true; tousSales = true;
  };
  im.src = "img/env_uni.webp";
  return t;
}
function grille(nu, nv) {
  const g = new THREE.BufferGeometry(), idx = [];
  g.setAttribute("position", new THREE.BufferAttribute(new Float32Array((nu + 1) * (nv + 1) * 3), 3));
  g.setAttribute("uv", new THREE.BufferAttribute(new Float32Array((nu + 1) * (nv + 1) * 2), 2));
  for (let j = 0; j < nv; j++) for (let i = 0; i < nu; i++) {
    const a = j * (nu + 1) + i, b = a + nu + 1; // rows go down
    idx.push(a, b, a + 1, a + 1, b, b + 1);
  }
  g.setIndex(idx);
  return g;
}
const enveloppe = new THREE.Group();
scene.add(enveloppe);
{
  const dos = new THREE.Mesh(new THREE.PlaneGeometry(EW, 1), mat({ color: 0xbdb39c }));
  dos.position.z = -.022; dos.receiveShadow = true; dos.castShadow = true;
  enveloppe.add(dos);
  const g = grille(48, 10), p = g.attributes.position, uv = g.attributes.uv;
  for (let j = 0; j <= 10; j++) for (let i = 0; i <= 48; i++) {
    const u = i / 48, haut = .5 - profPoche(u), y = mix(haut, -.5, j / 10), k = j * 49 + i;
    p.setXYZ(k, (u - .5) * EW, y, .034 + .014 * Math.sin(Math.PI * u) * Math.sin(Math.PI * Math.min(1, j / 8)));
    uv.setXY(k, u, y + .5);
  }
  g.computeVertexNormals();
  const poche = new THREE.Mesh(g, mat({ map: bordure(1, profPoche, 1), side: THREE.DoubleSide }));
  poche.castShadow = poche.receiveShadow = true;
  enveloppe.add(poche);
}
const rabatG = grille(40, 22);
{
  const uv = rabatG.attributes.uv;
  for (let j = 0; j <= 22; j++) for (let i = 0; i <= 40; i++) { const u = i / 40; uv.setXY(j * 41 + i, u, 1 - profFlap(u) * j / 22); }
}
const rabatDehors = new THREE.Mesh(rabatG, mat({ map: bordure(1, profFlap, -1), side: THREE.FrontSide }));
const rabatDedans = new THREE.Mesh(rabatG, mat({ color: 0xcfc6ae, side: THREE.BackSide }));
rabatDehors.castShadow = rabatDehors.receiveShadow = rabatDedans.receiveShadow = true;
enveloppe.add(rabatDehors, rabatDedans);
const cachet = new THREE.Group();
enveloppe.add(cachet);
new GLTFLoader().load("img/enveloppe.glb", g => {
  const m = g.scene.getObjectByName("pict_envelope_low"), geo = m.geometry.clone();
  geo.computeBoundingBox();
  const b = geo.boundingBox;
  geo.translate(-(b.min.x + b.max.x) / 2, -(b.min.y + b.max.y) / 2, -b.min.z);
  const s = .34 / (b.max.x - b.min.x);
  geo.scale(s, s, s * 1.6);
  const c = texte("img/sceau.webp"), n = texte("img/sceau_n.webp", false);
  c.flipY = n.flipY = false;
  const seal = new THREE.Mesh(geo, new THREE.MeshStandardMaterial({ map: c, normalMap: n, roughness: .55 }));
  seal.castShadow = true;
  cachet.add(seal);
  tousSales = true;
});
const NP = 48, py = new Float32Array(NP + 1), pz = new Float32Array(NP + 1);
function plierRabat(theta) {
  const retard = -.42 * Math.sin(theta), pas = FLAP / NP;
  py[0] = .5; pz[0] = -.022;
  for (let i = 0; i < NP; i++) {
    const a = theta + retard * (i + .5) / NP;
    py[i + 1] = py[i] - Math.cos(a) * pas;
    pz[i + 1] = pz[i] + Math.sin(a) * pas;
  }
  const colle = Math.max(0, Math.cos(theta));
  const lire = (t, d) => { const x = clamp(d / FLAP) * NP, i = Math.min(NP - 1, x | 0); return mix(t[i], t[i + 1], x - i); };
  const p = rabatG.attributes.position;
  for (let j = 0; j <= 22; j++) for (let i = 0; i <= 40; i++) {
    const u = i / 40, d = profFlap(u) * j / 22;
    p.setXYZ(j * 41 + i, (u - .5) * EW, lire(py, d), lire(pz, d) + colle * .084 * (1 - Math.exp(-d * 22)));
  }
  p.needsUpdate = true;
  rabatG.computeVertexNormals();
  const d = .585, a = theta + retard * d / FLAP;
  cachet.position.set(0, lire(py, d) + Math.sin(a) * .006, lire(pz, d) + colle * .086 + Math.cos(a) * .006);
  cachet.rotation.x = -a;
}

// ---------- the sheet: it folds in two over its text ----------
const NC = 26, NR = 70;
class Feuille {
  // l: across the fold, h: along what folds; debout: the text reads along l (false: along h, F3)
  constructor(l, h, debout) {
    Object.assign(this, { l, h, debout });
    this.w = debout ? l : h; this.hh = debout ? h : l; // as it is read
    this.k = 2;
    this.face = this.toile(); this.verso = this.toile();
    this.g = grille(NC, NR);
    const uv = this.g.attributes.uv;
    for (let j = 0; j <= NR; j++) for (let i = 0; i <= NC; i++) {
      const u = i / NC, d = j / NR;
      debout ? uv.setXY(j * (NC + 1) + i, u, 1 - d) : uv.setXY(j * (NC + 1) + i, 1 - d, 1 - u);
    }
    // a hand-cut edge: a fixed noise on the border
    this.bord = Array.from({ length: 400 }, (_, i) => 1.5 * Math.sin(i * .55) * Math.sin(i * .17 + 2) + .5 * Math.sin(i * 1.3 + 1));
    this.groupe = new THREE.Group();
    const m = (t, side) => new THREE.MeshStandardMaterial({ map: t.tex, roughness: .97, side });
    this.recto = new THREE.Mesh(this.g, m(this.face, THREE.FrontSide));
    this.dosM = new THREE.Mesh(this.g, m(this.verso, THREE.BackSide));
    this.recto.castShadow = this.recto.receiveShadow = this.dosM.castShadow = this.dosM.receiveShadow = true;
    this.groupe.add(this.recto, this.dosM);
    this.groupe.visible = false;
    scene.add(this.groupe);
    this.plie(0, 1);
  }
  toile() {
    const c = document.createElement("canvas"); c.width = Math.round(this.w * this.k); c.height = Math.round(this.hh * this.k);
    const tex = new THREE.CanvasTexture(c); tex.colorSpace = THREE.SRGBColorSpace; tex.anisotropy = 8;
    return { c, x: c.getContext("2d"), tex };
  }
  plie(f, onde) {
    const cle = f.toFixed(4) + onde.toFixed(3);
    if (cle === this.cle) return;
    this.cle = cle;
    const { l, h, g } = this, p = g.attributes.position, mi = h / 2, r = 5.5, pas = h / NR;
    let y = 0, z = 0;
    for (let j = 0; j <= NR; j++) {
      const d = j * pas;
      for (let i = 0; i <= NC; i++) {
        const u = i / NC;
        let ex = 0, ey = 0;
        if (i === 0) ex = this.bord[j]; else if (i === NC) ex = this.bord[j + 90];
        if (j === 0) ey = this.bord[i + 200]; else if (j === NR) ey = this.bord[i + 260];
        const o = onde * (1 - f) * 5 * Math.sin(u * 4.2 + .6) * Math.sin(d / h * 3.4 + .5) + onde * (1 - f) * 7 * Math.pow(Math.abs(2 * u - 1), 3);
        p.setXYZ(j * (NC + 1) + i, (u - .5) * l + ex, y + ey, z + o);
      }
      // the angle turns around the middle: a soft fold, the end of the sheet lags behind
      const m = d + pas / 2, tour = f * Math.PI * seg(m, mi - r, mi + r);
      const a = tour - (m > mi ? .75 * Math.sin(Math.PI * f) * (m - mi) / mi : 0);
      y -= Math.cos(a) * pas; z += Math.sin(a) * pas;
    }
    p.needsUpdate = true;
    g.computeVertexNormals();
  }
}
const feuilles = { F1: new Feuille(620, 450, true), F2: new Feuille(604, 366, true), F3: new Feuille(396, 452, false) };

const papier = new Image();
papier.onload = () => { tousSales = true; };
papier.src = "img/papier.webp";

// ---------- the writing ----------
const POLICES = {
  fell: { css: '"Fell"', style: "italic ", max: 50, ligne: 1.14, gras: 0 },
  aurore: { css: '"Aurore"', style: "", max: 62, ligne: 1.24, gras: .9 },
  decoupe: { css: '"Fell"', style: "", max: 52, ligne: 1.36, gras: 0 },
};
const MORCEAUX = [
  ['"Fell"', "", "#efe6d0", "#1d1713"], ['"Liberation"', "bold ", "#f7f3e8", "#111"], ['"FellSC"', "", "#d9c7a0", "#2a1c12"], ['"Garamond"', "", "#e9dfc6", "#141414"],
  ['"Liberation"', "bold ", "#1c1a18", "#efe6d0"], ['"Garamond"', "", "#8f2a22", "#f5e9d2"], ['"Fell"', "italic ", "#f3ead6", "#3a1410"],
];
const hasard = n => { const s = Math.sin(n * 127.1 + 311.7) * 43758.5453; return s - Math.floor(s); };
function largeur(x, e, c, t) { // one character of cut-out paper, or a run of handwriting
  if (e !== "decoupe") return x.measureText(c).width;
  return c === " " ? t * .42 : t * .2 + mesure(x, c, t);
}
const mesures = new Map();
function mesure(x, c, t) {
  const k = c;
  if (!mesures.has(k)) { x.font = 'bold 100px "Liberation"'; mesures.set(k, x.measureText(c).width / 100); }
  return mesures.get(k) * t * .92;
}
function lignes(x, e, s, t, w) {
  const P = POLICES[e];
  if (e !== "decoupe") x.font = P.style + t + "px " + P.css;
  const mot = m => e === "decoupe" ? [...m].reduce((n, c) => n + largeur(x, e, c, t), 0) : x.measureText(m).width;
  const out = [];
  let i = 0;
  for (const para of s.split("\n")) {
    let ligne = "", debut = i, lw = 0;
    for (const m of para.match(/\s+|[^\s]+/g) || []) {
      const mw = mot(m);
      if (lw + mw > w && ligne.trim() && m.trim()) { out.push({ s: ligne, i: debut }); debut += ligne.length; ligne = ""; lw = 0; }
      if (mw > w) { // a word longer than the sheet is cut
        for (const c of m) { const cw = mot(c); if (lw + cw > w) { out.push({ s: ligne, i: debut }); debut += ligne.length; ligne = ""; lw = 0; } ligne += c; lw += cw; }
      } else { ligne += m; lw += mw; }
    }
    out.push({ s: ligne, i: debut });
    i = debut + ligne.length + 1;
  }
  return out;
}
function mise(x, e, s, w, h) { // the biggest writing that fits
  const P = POLICES[e];
  for (let t = P.max; ; t -= 1) {
    const L = lignes(x, e, s, t, w);
    if (L.length * t * P.ligne <= h || t <= 15) return { t, L };
  }
}
function ecrire(f, e, s, curseur, haut) {
  const P = POLICES[e], cle = [e, s, curseur, haut, papier.complete, pret].join("|");
  if (f.dit === cle) return;
  f.dit = cle;
  const { w, hh, k } = f, marge = 46;
  for (const v of [f.face, f.verso]) {
    const x = v.x;
    x.setTransform(k, 0, 0, k, 0, 0);
    x.globalAlpha = 1; x.filter = "none";
    if (papier.complete && papier.naturalWidth) x.drawImage(papier, 0, 0, w, hh); else { x.fillStyle = "#efe0bd"; x.fillRect(0, 0, w, hh); }
    // the edges a little burnt by the years, and the mark of the fold
    const bord = (x0, y0, x1, y1) => { const g = x.createLinearGradient(x0, y0, x1, y1); g.addColorStop(0, "rgba(126,82,36,.34)"); g.addColorStop(.35, "rgba(150,104,52,.1)"); g.addColorStop(1, "rgba(150,104,52,0)"); x.fillStyle = g; x.fillRect(0, 0, w, hh); };
    bord(0, 0, 46, 0); bord(w, 0, w - 46, 0); bord(0, 0, 0, 42); bord(0, hh, 0, hh - 42);
    const pli = f.debout ? [0, hh / 2, w, hh / 2] : [w / 2, 0, w / 2, hh];
    if (f !== feuilles.F2) for (const [d, c] of [[0, "rgba(120,82,40,.26)"], [2, "rgba(255,250,232,.5)"]]) {
      x.strokeStyle = c; x.lineWidth = 1.6; x.beginPath();
      x.moveTo(pli[0] + (f.debout ? 0 : d), pli[1] + (f.debout ? d : 0)); x.lineTo(pli[2] + (f.debout ? 0 : d), pli[3] + (f.debout ? d : 0)); x.stroke();
    }
  }
  const pose = (x, voir) => {
    x.textBaseline = "alphabetic";
    const vide = !s.length, dit = vide ? "Écrivez votre message anonyme…" : s, ecr = vide && e === "decoupe" ? "fell" : e, Q = POLICES[ecr];
    const W = w - 2 * marge, H = haut - marge - 26;
    const { t, L } = vide ? { t: Q.max * .86, L: lignes(x, ecr, dit, Q.max * .86, W) } : mise(x, ecr, dit, W, H);
    const pasL = t * Q.ligne;
    let cx = marge, cy = marge + t * .82;
    x.globalAlpha = voir * (vide ? .42 : .93);
    L.forEach((ligne, n) => {
      const y = marge + t * .82 + n * pasL;
      let px = marge;
      if (ecr === "decoupe") {
        [...ligne.s].forEach((c, j) => {
          const i = ligne.i + j, cw = largeur(x, ecr, c, t);
          if (c.trim()) {
            const h1 = hasard(i * 3.3 + c.charCodeAt(0)), h2 = hasard(i * 7.7 + 5), [pol, st, fond, encre] = MORCEAUX[Math.floor(h1 * MORCEAUX.length)];
            x.save();
            x.translate(px + cw / 2, y - t * .3 + (h2 - .5) * t * .12);
            x.rotate((hasard(i + 91) - .5) * .19);
            const a = cw * .5 + 1, b = t * .56;
            x.shadowColor = "rgba(50,28,8,.55)"; x.shadowBlur = 5 * k; x.shadowOffsetX = 1.4 * k; x.shadowOffsetY = 2 * k;
            x.fillStyle = fond; x.beginPath();
            x.moveTo(-a, -b + h1 * 3); x.lineTo(a - h2 * 2, -b); x.lineTo(a, b - h1 * 2); x.lineTo(-a + h2 * 3, b); x.closePath(); x.fill();
            x.shadowColor = "transparent";
            x.fillStyle = encre; x.textAlign = "center"; x.font = st + t * .98 + "px " + pol;
            const mw = x.measureText(c).width, serre = Math.min(1, (a * 2 - 2) / mw);
            x.scale(serre, 1); x.fillText(c, 0, t * .31);
            x.restore();
          }
          px += cw;
          if (i + 1 === curseur) { cx = px; cy = y; }
        });
        if (ligne.i === curseur) { cx = marge; cy = y; }
      } else {
        x.font = Q.style + t + "px " + Q.css; x.textAlign = "left";
        x.fillStyle = "#2b1a10"; x.fillText(ligne.s, marge, y);
        if (Q.gras) { x.strokeStyle = "#2b1a10"; x.lineWidth = Q.gras * t / 50; x.strokeText(ligne.s, marge, y); }
        if (!vide && curseur >= ligne.i && curseur <= ligne.i + ligne.s.length) { cx = marge + x.measureText(ligne.s.slice(0, curseur - ligne.i)).width; cy = y; }
      }
    });
    if (curseur >= 0 && voir === 1) {
      x.globalAlpha = .85; x.fillStyle = "#5a1d12";
      x.fillRect((vide ? marge - 7 : cx + 3), cy - t * .72, 2.6, t * .92);
    }
    x.globalAlpha = 1;
    return L.length;
  };
  pose(f.face.x, 1);
  pose(f.verso.x, .05); // the ink seen through the paper
  f.face.tex.needsUpdate = f.verso.tex.needsUpdate = true;
}
let pret = 0;
Promise.all(['50px "Aurore"', '40px "Fell"', 'italic 40px "Fell"', '40px "FellSC"', '40px "Garamond"', '40px "Liberation"'].map(f => document.fonts.load(f, "Écrié"))).then(() => { pret = 1; mesures.clear(); tousSales = true; });

// ---------- where everything is, for each layout ----------
const REPOS = { x: 208, y: 617, h: 39, rz: 0, rx: 0, ry: 0, rabat: 0 };
const BOUGIE = { x: 943, y: 646, h: 82, rz: .267, rx: 0, ry: 0, rabat: 0 };
const vers = (a, b, k, arc = 0) => {
  const o = {};
  for (const n in a) o[n] = mix(a[n], b[n], k);
  const s = Math.sin(Math.PI * k);
  o.y -= arc * s; o.rx += -.45 * s * (arc ? 1 : 0); o.ry += .35 * s * (arc ? 1 : 0);
  return o;
};
const OUVERT = 3.36;
// ouvre(t), ecrit, envoie(t): the envelope, the sheet (x, y of its top edge), how much of the writing screen is there.
// gl: end of the slide (what a drag or a hold drives) ; vol: the envelope leaves ; feu: the film takes over.
const FORME = {
  F1: {
    fond: "img/fond_flou.webp", ombre: .55, ox: 800, oy: 420, to: 1.2, gl: .84, ferme: 1.12, vol: 1.16, feu: 1.72, champ: [490, 105, 620, 450], bouton: [1286, 800],
    ouvre(t) {
      const A = { ...REPOS, x: 800, y: 600, h: 390 };
      const env = t < .52 ? vers(REPOS, A, doux(seg(t, 0, .52)), 60) : { ...A, y: mix(600, 780, doux(seg(t, .7, 1.1))) };
      env.rabat = OUVERT * doux(seg(t, .38, .66));
      const haut = sort(seg(t, .6, .92));
      return { env, f: { x: 800, y: mix(425, 105, haut), pli: 1 - doux(seg(t, .82, 1.2)), la: t > .5 }, voile: doux(seg(t, .15, .7)), ui: seg(t, 1, 1.2) };
    },
    envoie(t) {
      const y = mix(780, 610, doux(seg(t, .22, .62)));
      const env = { ...REPOS, x: 800, y, h: 390, rabat: OUVERT * (1 - doux(seg(t, .82, 1.1))) };
      const e = t < this.vol ? env : vers({ ...env, rabat: 0 }, BOUGIE, doux(seg(t, this.vol, this.feu)), 40);
      return { env: e, f: { x: 800, y: mix(105, y - 172, doux(seg(t, .46, .84))), pli: doux(seg(t, 0, .46)), la: t < 1.12 }, voile: 1 - doux(seg(t, 1.0, 1.6)), ui: 1 - seg(t, 0, .2) };
    },
  },
  F2: {
    fond: "img/fond_ecrit.webp", ombre: .62, ox: 600, oy: 660, to: .98, gl: .4, ferme: .7, vol: .74, feu: 1.3, champ: [298, 440, 604, 260],
    ouvre(t) {
      const A = { ...REPOS, x: 600, y: 800, h: 385 };
      const env = t < .5 ? vers(REPOS, A, doux(seg(t, 0, .5)), 70) : { ...A, y: mix(800, 884, doux(seg(t, .5, .95))) };
      env.rabat = OUVERT * doux(seg(t, .34, .62));
      return { env, f: { x: 600, y: mix(env.y - 178, 440, rebond(seg(t, .55, .95))), pli: 0, la: t > .4 }, voile: doux(seg(t, .15, .7)), ui: seg(t, .8, .98) };
    },
    envoie(t, monte) {
      const y = mix(884, 720, doux(seg(t, .16, .62)));
      const env = { ...REPOS, x: 600, y, h: 385, rabat: OUVERT * (1 - doux(seg(t, .38, .68))) };
      const e = t < this.vol ? env : vers({ ...env, rabat: 0 }, BOUGIE, doux(seg(t, this.vol, this.feu)), 60);
      return { env: e, f: { x: 600, y: mix(440 - monte, y - 178, doux(seg(t, 0, .4))), pli: 0, la: t < .7 }, voile: 1 - doux(seg(t, .5, 1.1)), ui: 1 - seg(t, 0, .2) };
    },
  },
  F3: {
    fond: "img/fond_ecrit.webp", ombre: .5, ox: 560, oy: 650, to: 1.2, gl: .98, ferme: 1.26, vol: 1.3, feu: 1.86, champ: [238, 458, 452, 396], table: true,
    ouvre(t) {
      const A = { ...REPOS, x: 838, y: 656, h: 262, rz: Math.PI / 2 + .02 };
      const env = vers(REPOS, A, doux(seg(t, 0, .5)), t < .5 ? 80 : 0);
      env.rabat = Math.PI * doux(seg(t, .42, .7));
      return { env, f: { x: mix(958, 690, sort(seg(t, .62, .94))), y: 656, pli: 1 - doux(seg(t, .88, 1.2)), la: t > .5 }, voile: doux(seg(t, .15, .7)), ui: seg(t, 1, 1.2) };
    },
    envoie(t) {
      const env = { ...REPOS, x: 838, y: 656, h: 262, rz: Math.PI / 2 + .02, rabat: Math.PI * (1 - doux(seg(t, .98, 1.24))) };
      const e = t < this.vol ? env : vers({ ...env, rabat: 0 }, BOUGIE, doux(seg(t, this.vol, this.feu)), 60);
      const k = doux(seg(t, .56, .98));
      return { env: e, f: { x: mix(690, 958, k), y: 656, pli: doux(seg(t, 0, .46)), la: t < 1.26 }, voile: 1 - doux(seg(t, 1.1, 1.7)), ui: 1 - seg(t, 0, .2),
        pousse: { k: seg(t, .34, .54) * (1 - seg(t, 1.0, 1.2)), x: mix(690, 958, k) - 226 } };
    },
  },
  X0: { // today's panel: the envelope leaves the small table by itself, as in the game
    to: .5, gl: .3, ferme: .4, vol: .25, feu: .86, champ: [128, 199, 1338, 600],
    ouvre: t => ({ env: { ...REPOS }, panneau: seg(t, 0, .5) }),
    envoie: t => ({ env: vers(REPOS, BOUGIE, doux(seg(t, .25, .86)), 60), panneau: 1 - seg(t, 0, .5) }),
  },
};
const FILM = 3.45, REPOS_S = 1.15, FIN = .9;

// ---------- a frame ----------
const cadres = [];
let moment = asked.get("at") || "", lent = asked.has("lent"), choix = asked.get("texte") || "court", quatorze = asked.has("quatorze");
class Cadre {
  constructor(stage) {
    this.stage = stage; this.screen = stage.closest(".screen");
    const q = c => stage.querySelector("." + c);
    Object.assign(this, { fond: q("ma-fond"), ecrit: q("ma-ecrit"), ombre: q("ma-ombre"), film: q("ma-film"), panneau: q("ma-panneau"), champ: q("ma-champ"), gl: q("ma-gl"),
      lettre: q("ma-lettre"), saisie: q("ma-saisie"), planche: q("ma-planche"), retour: q("ma-retour"), patte: q("ma-patte"), pousse: q("ma-pousse") });
    const v = stage.closest(".variant"); // gone in a capture (?only=)
    this.main = v ? v.querySelector(".ma-main") : document.createElement("button");
    this.x = this.gl.getContext("2d");
    for (const n of ["loadeddata", "seeked"]) this.film.addEventListener(n, () => { this.sale = true; }); // frozen on a moment: drawn again once the picture is there
    this.ecriture = stage.dataset.ecriture; this.geste = stage.dataset.geste; this.boucle = stage.dataset.boucle;
    this.t = 0; this.vu = false; this.sale = true;
    this.mode = ""; // "" = the scenario plays ; else he plays: repos, ouvre, ecrit, range, envoie, fini
    this.mt = 0; this.texte = ""; this.force = 0; this.monte = 0;
    this.brancher();
  }
  get nom() { const d = this.stage.dataset.dessin; return d === "suit" ? (window.MA_FORME.get(this.stage.closest("section")) || asked.get("forme") || "F1") : d; }
  get F() { return FORME[this.nom] || FORME.F1; }

  // ----- the scenario -----
  plan() {
    const F = this.F, s = TEXTES[choix], frappe = clamp(s.length * .055, .5, 2.8), G = this.geste === "bouton" ? F.gl : 1.05;
    const p = { ouvre: REPOS_S };
    p.tape = p.ouvre + F.to + .15; p.tapeFin = p.tape + frappe;
    p.envoie = p.tapeFin + (this.boucle === "ecrit" ? 4 : .95);
    p.glisse = p.envoie + G; p.feu = p.glisse + F.feu - F.gl; p.fin = p.feu + FILM; p.total = p.fin + FIN;
    if (this.boucle === "ecrit") p.total = p.envoie;
    Object.assign(p, { frappe, G });
    return p;
  }
  instant(nom) {
    const p = this.plan(), F = this.F;
    if (!isNaN(+nom)) return +nom / 1000;
    if (this.boucle === "ecrit" && nom !== "sort") return p.tapeFin + .8;
    return { sort: p.ouvre + F.to * .72, ecrit: p.tapeFin + .02, glisse: p.envoie + p.G * (this.nom === "F2" ? .5 : .72), ferme: p.glisse + (F.ferme - F.gl) * .45, brule: p.feu + 1.15 }[nom] ?? 0;
  }
  etat() { // {phase, t, texte, curseur, patte}
    const F = this.F;
    if (this.mode) {
      const blink = this.mode === "ecrit" && document.activeElement === this.saisie && performance.now() % 1000 < 550;
      const cur = blink ? this.saisie.selectionStart : -1;
      if (this.mode === "envoie") return { phase: "envoie", t: this.mt, texte: this.texte, curseur: -1 };
      if (this.mode === "ecrit") return { phase: this.force > 0 ? "envoie" : "ecrit", t: this.force * F.gl, texte: this.texte, curseur: this.force > 0 ? -1 : cur };
      if (this.mode === "range") return { phase: "ouvre", t: F.to - this.mt, texte: this.texte, curseur: -1 };
      return { phase: this.mode, t: this.mt, texte: this.texte, curseur: -1 };
    }
    const p = this.plan(), t = this.t, s = TEXTES[choix];
    const n = Math.round(clamp((t - p.tape) / p.frappe) * s.length), dit = t < p.tape ? "" : s.slice(0, n);
    const cur = t > p.ouvre + F.to && t < p.envoie && (t < p.tapeFin || (t * 2 % 2) < 1.1) ? n : -1;
    let phase = "repos", tt = 0;
    if (t >= p.fin) phase = "fini";
    else if (t >= p.envoie && this.boucle !== "ecrit") { phase = "envoie"; const u = t - p.envoie; tt = u < p.G ? (this.geste === "bouton" ? u : doux(u / p.G) * F.gl) : F.gl + u - p.G; }
    else if (t >= p.ouvre + F.to) phase = "ecrit";
    else if (t >= p.ouvre) { phase = "ouvre"; tt = t - p.ouvre; }
    return { phase, t: tt, texte: dit, curseur: cur, patte: this.pattes(p, t) };
  }
  pattes(p, t) { // the pointer of the scenario: on the letter, then on what sends
    if (this.boucle === "ecrit") return null;
    if (t < p.ouvre + .35) { const k = doux(seg(t, .15, .8)); return { x: mix(470, 214, k), y: mix(770, 622, k), o: seg(t, .05, .3) * (1 - seg(t, p.ouvre + .1, p.ouvre + .35)), clic: t > p.ouvre - .16 && t < p.ouvre + .08 }; }
    const a = t - p.tapeFin, G = p.G, F = this.F;
    if (a < 0 || t > p.glisse + .4) return null;
    const o = seg(a, .06, .3) * (1 - seg(t, p.glisse + .1, p.glisse + .4)), k = doux(seg(a, .1, .8)), u = t - p.envoie;
    if (this.geste === "tire") {
      const d = this.nom === "F3" ? [[330, 760], [640, 760]] : this.nom === "F2" ? [[600, 560], [600, 800]] : [[800, 470], [800, 640]], g = doux(clamp(u / G));
      return u < 0 ? { x: mix(1180, d[0][0], k), y: mix(850, d[0][1], k), o, clic: a > .85 } : { x: mix(d[0][0], d[1][0], g), y: mix(d[0][1], d[1][1], g), o, clic: u < G };
    }
    const X = this.nom === "X0" ? [1450, 862] : this.F.bouton ? [this.F.bouton[0] + 14, this.F.bouton[1] + 14] : [1196, 800];
    return { x: mix(1000, X[0], k), y: mix(880, X[1], k), o, clic: this.geste === "tenir" ? u > -.05 && u < G : u > -.12 && u < .12 };
  }

  // ----- drawing -----
  dessine() {
    const F = this.F, nom = this.nom, e = this.etat(), x0 = nom === "X0", ph = e.phase;
    let P;
    if (ph === "repos" || ph === "fini") P = { env: { ...REPOS }, voile: 0, ui: 0, panneau: 0 };
    else if (ph === "ouvre") P = F.ouvre(e.t);
    else if (ph === "ecrit") P = F.ouvre(F.to);
    else P = F.envoie(e.t, this.monte);
    const feu = ph === "envoie" && e.t >= F.feu ? e.t - F.feu : ph === "fini" ? FILM : -1;
    const op = (el, v) => { const s = v.toFixed(3); if (el.dataset.o !== s) { el.dataset.o = s; el.style.opacity = s; } };

    // F2: the sheet comes out more when the message is long
    if (nom === "F2" && ph === "ecrit") {
      const long = clamp((e.texte.length - 60) / 160) * 74;
      this.monte += (long - this.monte) * (moment ? 1 : .15);
      P.f.y -= this.monte;
    } else if (ph === "repos" || ph === "ouvre") this.monte = 0;

    const fond14 = quatorze && !x0;
    const src = x0 ? "" : fond14 ? "img/fond14.webp" : F.fond;
    if (src && this.ecrit.getAttribute("src") !== src) this.ecrit.src = src;
    this.ecrit.style.filter = fond14 && nom === "F1" ? "blur(11px) brightness(1.5)" : fond14 ? "brightness(1.5)" : "";
    op(this.ecrit, x0 ? 0 : P.voile);
    this.ombre.style.setProperty("--ox", (F.ox || 800) + "px"); this.ombre.style.setProperty("--oy", (F.oy || 500) + "px");
    op(this.ombre, x0 ? 0 : P.voile * F.ombre);
    op(this.panneau, x0 ? P.panneau : 0); op(this.champ, x0 ? P.panneau : 0);
    if (x0) {
      const s = this.champ.firstElementChild;
      if (s.textContent !== e.texte) s.textContent = e.texte;
      s.style.transform = `translateX(${Math.min(0, 1330 - s.offsetWidth)}px)`; // one line only: the start goes out of the field
    }
    op(this.planche, x0 || this.geste === "tire" ? 0 : ph === "envoie" && this.geste === "tenir" && e.t < F.gl ? 1 : P.ui || 0);
    op(this.retour, x0 ? 0 : P.ui || 0);
    if (!x0) { const [bx, by] = F.bouton || [1182, fond14 ? 868 : 786]; this.planche.style.left = bx + "px"; this.planche.style.top = by + "px"; }
    this.planche.classList.toggle("vide", !e.texte.trim());
    this.planche.classList.toggle("appui", !!(e.patte && e.patte.clic && ph !== "repos" && ph !== "ouvre") || !!this.tient);

    // the pointer of the scenario, the paw that pushes
    if (e.patte) {
      const img = e.patte.clic ? "../curseur-patte/img/patte_clic.png" : "../curseur-patte/img/patte_idle.png";
      if (this.patte.getAttribute("src") !== img) this.patte.src = img;
      this.patte.style.transform = `translate(${e.patte.x - 14}px, ${e.patte.y - 8}px)`;
    }
    op(this.patte, e.patte ? e.patte.o : 0);
    if (P.pousse && P.pousse.k > 0 && this.geste !== "tire") { // dragged by hand: his own paw does it
      const k = doux(P.pousse.k);
      this.pousse.style.transform = `translate(${P.pousse.x - 128 - (1 - k) * 190}px, ${620 + (1 - k) * 130}px) rotate(78deg)`;
      op(this.pousse, k);
    } else op(this.pousse, 0);

    // the film of the burning letter
    if (feu >= 0) {
      if (this.film.preload !== "auto") { this.film.preload = "auto"; this.film.load(); }
      if (this.film.readyState >= 2) {
        const dt = Math.abs(this.film.currentTime - feu);
        if (moment || lent) { this.film.pause(); if (dt > .02) this.film.currentTime = Math.min(feu, FILM); }
        else if (feu < FILM - .05) { if (dt > .25) this.film.currentTime = feu; if (this.film.paused) this.film.play().catch(() => {}); }
      }
      op(this.film, this.film.readyState >= 2 ? seg(feu, 0, .07) || (moment ? 1 : 0) : 0);
    } else {
      op(this.film, 0);
      if (!this.film.paused) this.film.pause();
      if (this.film.readyState >= 1 && this.film.currentTime > 0) this.film.currentTime = 0;
      if (ph === "envoie" && this.film.preload !== "auto") { this.film.preload = "auto"; this.film.load(); }
    }

    // the 3D
    const dpr = Math.min(2, devicePixelRatio || 1), w = Math.min(1600, Math.round(this.screen.clientWidth * dpr)), h = Math.round(w * 9 / 16);
    if (this.gl.width !== w || this.gl.height !== h) { this.gl.width = w; this.gl.height = h; }
    this.x.clearRect(0, 0, w, h);
    if (ph === "fini" || feu >= .07 && this.film.readyState >= 2 && +this.film.dataset.o === 1) return; // the film has it now
    const E = P.env;
    enveloppe.position.set(E.x - 800, 450 - E.y, 0);
    enveloppe.rotation.set(E.rx, E.ry, E.rz);
    enveloppe.scale.setScalar(E.h);
    plierRabat(E.rabat);
    for (const n in feuilles) feuilles[n].groupe.visible = false;
    if (P.f && P.f.la) {
      const f = feuilles[nom];
      ecrire(f, this.ecriture, e.texte, e.curseur, nom === "F2" ? 262 + this.monte + 30 : f.hh - 8);
      f.plie(P.f.pli, nom === "F2" ? .5 : 1);
      f.groupe.visible = true;
      f.groupe.position.set(P.f.x - 800, 450 - P.f.y, -2.5);
      f.groupe.rotation.set(0, 0, nom === "F3" ? -Math.PI / 2 : 0);
    }
    const table = !!F.table;
    sol.position.z = table ? -9 : -70;
    sol.material.opacity = table ? .55 : .2;
    if (rendu.domElement.width !== w || rendu.domElement.height !== h) rendu.setSize(w, h, false);
    rendu.render(scene, cam);
    this.x.drawImage(rendu.domElement, 0, 0);
  }

  // ----- he plays -----
  brancher() {
    const pos = e => { const r = this.stage.getBoundingClientRect(); return [(e.clientX - r.left) / r.width * 1600, (e.clientY - r.top) / r.height * 900]; };
    this.main.onclick = () => { this.mode ? this.lacher() : this.prendre("repos", ""); };
    this.lettre.onclick = () => this.passe("ouvre");
    this.stage.addEventListener("click", e => {
      if (this.mode || e.target === this.lettre) return;
      if (this.boucle === "ecrit" || this.etat().phase === "ecrit") { this.prendre("ecrit", this.etat().texte); this.saisie.focus(); }
      else this.prendre("repos", "");
    });
    this.saisie.addEventListener("input", () => {
      const s = couper(this.saisie.value);
      if (s !== this.saisie.value) this.saisie.value = s;
      this.texte = s; this.sale = true;
    });
    const refuse = () => { this.stage.querySelector(".ma-gl").classList.remove("ma-secoue"); void this.gl.offsetWidth; this.gl.classList.add("ma-secoue"); };
    const part = depuis => { this.saisie.blur(); this.force = 0; this.passe("envoie", depuis); };
    this.planche.onclick = () => { if (this.mode === "ecrit" && this.geste === "bouton") this.texte.trim() ? part(0) : refuse(); };
    this.planche.addEventListener("pointerdown", e => {
      if (this.mode !== "ecrit" || this.geste !== "tenir") return;
      e.preventDefault(); this.planche.setPointerCapture(e.pointerId);
      if (!this.texte.trim()) return refuse();
      this.saisie.blur(); this.tient = true;
    });
    for (const n of ["pointerup", "pointercancel"]) this.planche.addEventListener(n, () => { this.tient = false; });
    this.planche.addEventListener("contextmenu", e => e.preventDefault());
    // G2: the sheet follows the finger towards the envelope
    this.saisie.addEventListener("pointerdown", e => { if (this.mode === "ecrit" && this.geste === "tire") this.prise = { p: pos(e), id: e.pointerId, va: false }; });
    addEventListener("pointermove", e => {
      if (!this.prise || e.pointerId !== this.prise.id) return;
      const [x, y] = pos(e), d = this.nom === "F3" ? x - this.prise.p[0] : y - this.prise.p[1];
      if (!this.prise.va && d > 14) { if (!this.texte.trim()) { this.prise = null; return refuse(); } this.prise.va = true; this.saisie.blur(); getSelection().removeAllRanges(); }
      if (this.prise.va) { e.preventDefault(); this.force = clamp((d - 14) / 270, .001, 1); this.sale = true; }
    }, { passive: false });
    const lacheFeuille = () => { if (!this.prise) return; const va = this.prise.va; this.prise = null; if (va && this.force > .82) part(this.F.gl * this.force); };
    addEventListener("pointerup", lacheFeuille); addEventListener("pointercancel", lacheFeuille);
    this.retour.onclick = () => { if (this.mode === "ecrit") { this.saisie.blur(); this.passe("range"); } };
    this.stage.addEventListener("contextmenu", e => { e.preventDefault(); if (this.mode === "ecrit") { this.saisie.blur(); this.passe("range"); } });
  }
  prendre(mode, s) {
    this.texte = s; this.saisie.value = s; this.force = 0; this.passe(mode);
    this.main.textContent = "Revoir en boucle"; this.main.classList.add("on");
  }
  lacher() { this.saisie.blur(); this.mode = ""; this.t = 0; this.force = 0; this.zone(); this.main.textContent = "Essayer"; this.main.classList.remove("on"); this.sale = true; }
  passe(mode, t = 0) {
    this.mode = mode; this.mt = t; this.zone(); this.sale = true;
    if (mode === "ecrit") this.saisie.focus({ preventScroll: true });
  }
  zone() {
    const [x, y, w, h] = this.F.champ, on = this.mode === "ecrit", x0 = this.nom === "X0";
    Object.assign(this.saisie.style, { display: on ? "block" : "none", left: x + "px", top: y + "px", width: w + "px", height: h + "px", touchAction: this.geste === "tire" ? "none" : "" });
    this.lettre.classList.toggle("on", this.mode === "repos");
    this.planche.style.pointerEvents = on && this.geste !== "tire" ? "auto" : "none";
    this.retour.style.pointerEvents = on ? "auto" : "none";
    if (x0) Object.assign(this.planche.style, { left: "1450px", top: "856px", width: "300px", height: "88px", margin: "-44px 0 0 -150px" });
  }
  avance(dt) {
    const F = this.F;
    if (!this.mode) {
      if (moment) this.t = this.instant(moment);
      else { this.t += dt; const p = this.plan(); if (this.t > p.total) this.t = this.boucle === "ecrit" ? p.ouvre + F.to : 0; }
      return;
    }
    this.mt += dt;
    if (this.mode === "ouvre" && this.mt >= F.to) this.passe("ecrit");
    else if (this.mode === "range" && this.mt >= F.to) this.passe("repos");
    else if (this.mode === "envoie" && this.mt >= F.feu + FILM) this.passe("fini");
    else if (this.mode === "fini" && this.mt >= FIN) { this.texte = ""; this.saisie.value = ""; this.passe("repos"); }
    if (this.mode === "ecrit" && !this.prise) {
      if (this.tient) { this.force = Math.min(1, this.force + dt); if (this.force >= 1) { this.tient = false; this.force = 0; this.passe("envoie", F.gl); } }
      else if (this.force > 0) this.force = Math.max(0, this.force - dt * 2.6);
    }
  }
}
document.querySelectorAll(".ma-stage").forEach(s => cadres.push(new Cadre(s)));
const oeil = new IntersectionObserver(L => L.forEach(e => { const c = cadres.find(c => c.screen === e.target); c.vu = e.isIntersecting; c.sale = true; }), { rootMargin: "60px" });
cadres.forEach(c => oeil.observe(c.screen));
window.MA_REDESSINE = () => cadres.forEach(c => { if (c.stage.dataset.dessin === "suit") { c.t = 0; if (c.mode) c.lacher(); c.sale = true; } });
window.MA_CADRES = cadres;
window.MA_MOMENT = ms => { moment = String(ms); peindre(); };
if (asked.has("pos")) setTimeout(() => console.log("POS" + JSON.stringify(cadres.map(c => {
  const r = c.screen.getBoundingClientRect();
  return [c.stage.closest(".variant").dataset.id, r.left, r.top + scrollY, r.width, r.height].map(n => typeof n === "number" ? Math.round(n) : n);
}))), 1500);

// ---------- the bar ----------
const barre = [...document.querySelectorAll(".ma-barre [data-moment]")], dits = [...document.querySelectorAll(".ma-barre [data-texte]")];
const peindre = () => {
  barre.forEach(b => b.classList.toggle("on", b.dataset.moment === moment));
  dits.forEach(b => b.classList.toggle("on", b.dataset.texte === choix));
  document.querySelectorAll("[data-lent]").forEach(b => b.classList.toggle("on", lent));
  document.querySelectorAll("[data-quatorze]").forEach(b => b.classList.toggle("on", quatorze));
  cadres.forEach(c => c.sale = true);
};
const reprendre = () => cadres.forEach(c => { if (c.mode) c.lacher(); });
barre.forEach(b => b.onclick = () => { reprendre(); moment = b.dataset.moment; if (!moment) cadres.forEach(c => c.t = 0); peindre(); });
dits.forEach(b => b.onclick = () => { reprendre(); choix = b.dataset.texte; cadres.forEach(c => c.t = 0); if (choix !== "court" && !moment) moment = ""; peindre(); });
document.querySelectorAll("[data-lent]").forEach(b => b.onclick = () => { lent = !lent; peindre(); });
document.querySelectorAll("[data-quatorze]").forEach(b => b.onclick = () => { quatorze = !quatorze; if (quatorze) moment = "ecrit"; reprendre(); peindre(); });
peindre();

let avant = performance.now(), n = 0;
function tour(now) {
  const dt = Math.min(.05, (now - avant) / 1000) * (lent ? .25 : 1);
  avant = now;
  for (const c of cadres) {
    if (!c.vu && !asked.has("only")) continue;
    c.avance(dt);
    if (!moment || c.mode || c.sale || tousSales || n < 400) c.dessine();
    c.sale = false;
  }
  tousSales = false; n++;
  requestAnimationFrame(tour);
}
requestAnimationFrame(tour);
