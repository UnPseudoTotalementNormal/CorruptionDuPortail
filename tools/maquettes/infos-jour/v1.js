// Le jour, en vraies captures : la piece est un panorama cousu depuis le jeu (la tete tourne), les cartes et les compteurs sont
// ceux de la capture, le tableau des roles est redessine avec les images du jeu (RoleBoardLayout, RoleBoard, DayScreenRows).
// Une disposition = ou vont les cartes, le tableau et les compteurs, en pixels d'un ecran de 1600 x 900.
(() => {
  const Q = new URLSearchParams(location.search), $ = (s, r = document) => r.querySelector(s), $$ = (s, r = document) => [...r.querySelectorAll(s)];
  const borne = (v, a = 0, b = 1) => Math.min(b, Math.max(a, v));
  const R = (k, camp, corrompu = false) => ({ k, camp, corrompu }), I = "innocent", A = "anomalie";
  const ROLES = {
    8: [R("uges", I), R("messager", I), R("incomplet", I, true), R("technomancien", I), R("repenti", I, true), R("abyss", A), R("vahal", A), R("dryade", I), R("gloubi", I, true), R("orpheline", I), R("luma", I)],
    14: [R("robot", "solitaire"), R("uges", I), R("uges", I), R("messager", I, true), R("incomplet", I), R("incomplet", I), R("technomancien", I), R("repenti", I, true), R("abyss", A), R("abyss", A), R("vahal", A),
      R("dryade", I), R("gloubi", I, true), R("orpheline", I), R("orpheline", I, true), R("chasseuse", I), R("luma", I)],
  };
  const groupes = l => l.reduce((g, r, i) => { const d = g[g.length - 1]; if (d && d.camp === r.camp) d.l.push({ r, i }); else g.push({ camp: r.camp, l: [{ r, i }] }); return g; }, []);

  // ---------- etat commun a tous les ecrans : ils montrent toujours la meme chose
  const REPOS = 7.3;                                            // l'angle de repos du jour, lu dans le jeu
  const E = { n: +(Q.get("n") || 8), lacet: +(Q.get("lacet") || 0), tangage: +(Q.get("tangage") || REPOS), vl: null, vt: null, cartes: true, roles: true, loin: false, votes: 1, temps: 118 };
  E.vl = E.lacet; E.vt = E.tangage;
  const ORDRE = { 8: [1, 6, 0, 3, 7, 2, 5, 4], 14: [1, 6, 0, 9, 3, 12, 7, 2, 11, 5, 4, 13, 8, 10] }, MON_VOTE = 5;
  if (Q.has("votes")) E.votes = +Q.get("votes");

  // ---------- la piece
  const VUE = { w: 1600, h: 900, fov: 54.5, lacet: 104, haut: -42, bas: 50 };
  const gl = (() => {
    const c = document.createElement("canvas"); c.width = 1600; c.height = 900;
    const g = c.getContext("webgl", { preserveDrawingBuffer: true, antialias: false }); if (!g) return null;
    const s = (t, x) => { const o = g.createShader(t); g.shaderSource(o, x); g.compileShader(o); return o; }, p = g.createProgram();
    g.attachShader(p, s(g.VERTEX_SHADER, "attribute vec2 a;varying vec2 v;void main(){v=a;gl_Position=vec4(a,0.,1.);}"));
    g.attachShader(p, s(g.FRAGMENT_SHADER, `precision highp float;varying vec2 v;uniform sampler2D t;uniform vec2 r;uniform vec4 b;
      void main(){vec3 d=vec3(v.x*b.x*16./9.,-v.y*b.x,1.);float c=cos(r.y),s=sin(r.y);d=vec3(d.x,d.y*c+d.z*s,d.z*c-d.y*s);c=cos(r.x);s=sin(r.x);d=vec3(d.x*c+d.z*s,d.y,d.z*c-d.x*s);
      float lo=atan(d.x,d.z),la=atan(d.y,length(d.xz));vec2 u=vec2((lo+b.y)/(2.*b.y),(la-b.z)/(b.w-b.z));gl_FragColor=vec4(u.x<0.||u.x>1.||u.y<0.||u.y>1.?vec3(0.):texture2D(t,u).rgb,1.);}`));
    g.linkProgram(p); g.useProgram(p); g.bindBuffer(g.ARRAY_BUFFER, g.createBuffer()); g.bufferData(g.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), g.STATIC_DRAW);
    g.enableVertexAttribArray(0); g.bindAttribLocation(p, 0, "a"); g.vertexAttribPointer(g.getAttribLocation(p, "a"), 2, g.FLOAT, false, 0, 0);
    const u = n => g.getUniformLocation(p, n), rad = Math.PI / 180, tex = {}; g.uniform4f(u("b"), Math.tan(VUE.fov / 2 * rad), VUE.lacet * rad, VUE.haut * rad, VUE.bas * rad);
    return { c, pret: n => !!tex[n], charge(n, im) {
      const m = g.getParameter(g.MAX_TEXTURE_SIZE); let src = im; if (im.width > m) { src = document.createElement("canvas"); src.width = m; src.height = Math.round(im.height * m / im.width); src.getContext("2d").drawImage(im, 0, 0, src.width, src.height); }
      const x = tex[n] = g.createTexture(); g.bindTexture(g.TEXTURE_2D, x); g.texImage2D(g.TEXTURE_2D, 0, g.RGB, g.RGB, g.UNSIGNED_BYTE, src);
      [[g.TEXTURE_WRAP_S, g.CLAMP_TO_EDGE], [g.TEXTURE_WRAP_T, g.CLAMP_TO_EDGE], [g.TEXTURE_MIN_FILTER, g.LINEAR], [g.TEXTURE_MAG_FILTER, g.LINEAR]].forEach(([k, w]) => g.texParameteri(g.TEXTURE_2D, k, w));
    }, dessine(n, l, t) { g.bindTexture(g.TEXTURE_2D, tex[n]); g.uniform2f(u("r"), l * rad, t * rad); g.drawArrays(g.TRIANGLES, 0, 3); } };
  })();

  // ---------- le tableau des roles
  const IMG = {}; const charge = (k, src) => new Promise(ok => { const i = new Image(); i.onload = () => { IMG[k] = i; ok(i); }; i.onerror = () => { console.error("image absente", src); ok(null); }; i.src = src; });
  const alea = i => { const d = Math.sin(((i + 3) * 3 + 1) * 127.1 + 11.7) * 43758.5453; return ((d - Math.floor(d)) * 2 - 1) * .055; };
  // couche : RoleBoardLayout.For, le tableau du jeu. w, h = le liege, sans son cadre.
  function planCouche(gr, w, h) {
    const u = h / 110, n = gr.reduce((s, g) => s + g.l.length, 0), pas = n + (gr.length - 1) * .42, st = Math.min(60, (w / u - 30) / (pas + .42)), ph = Math.min(55, Math.max(st * .97, Math.min(st * 1.18, 44.5)));
    const P = [], L = []; let x = -pas * st / 2;
    gr.forEach((g, gi) => { const c = x + g.l.length * st / 2; L.push({ x: c * u, y: -36.5 * u, t: Math.min(33, st * 1.05) * u, camp: g.camp });
      g.l.forEach((e, k) => { const at = x + (k + .5) * st, d = (at - c) / 70; P.push({ ...e, g: gi, x: at * u, y: -(6 + Math.min(5, d * d * 3)) * u, r: d * .035 - alea(e.i), t: ph * u, rang: 0 }); }); x += (g.l.length + .42) * st; });
    return { u, P, L, w, h };
  }
  // debout : le meme liege, les camps les uns sous les autres, le logo au-dessus de ses roles
  function planDebout(gr, col, pas, u) {
    const w = col * pas + 22, P = [], L = []; let y = 10;
    gr.forEach((g, gi) => { const lt = 31 * u; L.push({ x: 0, y: y + lt / 2, t: lt, camp: g.camp }); y += lt + 7;
      for (let k = 0; k < g.l.length; k += col) { const r = g.l.slice(k, k + col); r.forEach((e, j) => { const x = (j - (r.length - 1) / 2) * pas; P.push({ ...e, g: gi, x, y: y + 5 * u, r: x / pas * .03 - alea(e.i), t: pas * .93, rang: k / col }); }); y += pas; } y += 7; });
    const h = y + 4; P.forEach(p => p.y -= h / 2); L.forEach(l => l.y -= h / 2); return { u, P, L, w, h };
  }
  const CADRE = .09;                                            // le bois, en part de la hauteur du liege couche
  function fil(c, x0, y0, x1, y1, w, mou) {                     // une ombre, la laine, sa lumiere
    c.lineCap = "round"; for (const [dx, dy, l, k] of [[.4, 1.7, w * .95, "rgba(0,0,0,.34)"], [0, 0, w * .62, "#c3121d"], [-.2, -.35, w * .26, "rgba(255,96,84,.6)"]]) {
      c.strokeStyle = k; c.lineWidth = l; c.beginPath(); c.moveTo(x0 + dx, y0 + dy); c.quadraticCurveTo((x0 + x1) / 2 + dx, (y0 + y1) / 2 + mou * 2 + dy, x1 + dx, y1 + dy); c.stroke(); }
  }
  function photo(c, p, z) {                                     // z : 0 au repos, 1 decrochee sous le doigt
    const t = p.t, i = .0443 * t, e = 1 + 1.1 * z; c.save(); c.translate(p.x + (p.gx || 0) * z, p.y + (p.gy || 0) * z); c.rotate(p.r * (1 - .5 * z)); c.scale(e, e); c.translate(0, -5 * .85);
    c.globalAlpha = .85; c.drawImage(IMG.ombre, -t, -t / 2 + 1.5 + 2 * z, t * 2, t * 2); c.globalAlpha = 1; if (z > .02) { c.shadowColor = `rgba(232,205,70,${z})`; c.shadowBlur = 16 * z; }
    c.drawImage(IMG.papier, -t / 2, 0, t, t); c.shadowBlur = 0; c.shadowColor = "transparent"; c.drawImage(IMG[p.r_k || p.r0.k], -t / 2 + i, i, t - 2 * i, t - 2 * i); c.drawImage(IMG.voile, -t / 2, 0, t, t);
    if (p.r0.corrompu) { const m = t * .36; c.drawImage(IMG.corrompu, -t / 2 + 1, t - m - 1, m, m); }
    const k = 6.6 * .85 / .56; c.drawImage(IMG.clou, -k / 2, 5 * .85 - k / 2, k, k); c.restore();
  }
  let bois, cacheListe = new Map();
  const MARGE = 74;
  function peindre(cv, plan, z, dpr) {                          // z[i] : combien la photo i est decrochee
    const f = CADRE * (plan.debout ? 93 : plan.h), W = plan.w + 2 * f + 2 * MARGE, H = plan.h + 2 * f + 2 * MARGE, pw = Math.round(W * dpr), ph = Math.round(H * dpr);
    if (cv.width !== pw || cv.height !== ph) { cv.width = pw; cv.height = ph; } const c = cv.getContext("2d"); c.setTransform(dpr, 0, 0, dpr, 0, 0); c.clearRect(0, 0, W, H); c.imageSmoothingQuality = "high"; c.save(); c.translate(W / 2, H / 2);
    const x = -plan.w / 2, y = -plan.h / 2;
    c.save(); c.shadowColor = "rgba(0,0,0,.7)"; c.fillStyle = "#000"; for (const b of [7, 16]) { c.shadowBlur = b * dpr; c.fillRect(x - f + 1, y - f + 1, plan.w + 2 * f - 2, plan.h + 2 * f - 2); } c.restore();
    if (!bois) { bois = document.createElement("canvas"); bois.width = bois.height = 512; const b = bois.getContext("2d"); b.drawImage(IMG.bois, 0, 0); b.globalCompositeOperation = "multiply"; b.fillStyle = "rgb(120,79,48)"; b.fillRect(0, 0, 512, 512); }
    const motif = (im, e) => { const m = c.createPattern(im, "repeat"); m.setTransform(new DOMMatrix().translate(x, y).scale(e)); return m; };
    c.fillStyle = motif(bois, .43); c.fillRect(x - f, y - f, plan.w + 2 * f, plan.h + 2 * f); c.fillStyle = "rgb(52,30,14)"; c.fillRect(x - 1.9, y - 1.9, plan.w + 3.8, plan.h + 3.8);
    c.fillStyle = motif(IMG.liege, .1); c.fillRect(x, y, plan.w, plan.h); const o = 20; c.save(); c.beginPath(); c.rect(x, y, plan.w, plan.h); c.clip();
    for (const [a, b, d, e, q] of [[x, 0, x + o, 0, [x, y, o, plan.h]], [-x, 0, -x - o, 0, [-x - o, y, o, plan.h]], [0, y, 0, y + o, [x, y, plan.w, o]], [0, -y, 0, -y - o, [x, -y - o, plan.w, o]]]) {
      const g = c.createLinearGradient(a, b, d, e); g.addColorStop(0, "rgba(15,8,3,.6)"); g.addColorStop(.45, "rgba(15,8,3,.18)"); g.addColorStop(1, "rgba(15,8,3,0)"); c.fillStyle = g; c.fillRect(...q); } c.restore();
    const u = plan.u, clou = p => { const s = z[p.i] || 0; return [p.x + (p.gx || 0) * s, p.y + (p.gy || 0) * s]; };
    // d'un camp a l'autre, puis de chaque logo a ses roles ; debout, le fil d'une rangee du bas passe derriere les photos du dessus
    plan.L.slice(1).forEach((l, i) => { const m = plan.L[i]; plan.debout ? fil(c, m.x, m.y, l.x, l.y, 2.7 * u, 0) : fil(c, m.x, m.y, l.x, l.y, 2.7 * u, 5 * u); });
    const rangs = [...new Set(plan.P.map(p => p.rang))].sort((a, b) => b - a);
    rangs.forEach(k => { const l = plan.P.filter(p => p.rang === k); if (!plan.debout) l.forEach(p => { if (!(z[p.i] > .01)) photo(c, p, 0); });
      l.forEach(p => { const m = plan.L[p.g]; if (plan.debout) photo(c, p, 0); fil(c, m.x, m.y, ...clou(p), 3.5 * u, 0); });
      l.forEach(p => { const t = 6.6 * u / .56; c.drawImage(IMG.clou, p.x - t / 2, p.y - t / 2, t, t); }); });
    plan.L.forEach(l => { const t = l.t; c.drawImage(IMG.ombre_logo, l.x - t, l.y - t, 2 * t, 2 * t); c.drawImage(IMG.tranche, l.x - t / 2, l.y - t / 2 + 1, t, t); c.drawImage(IMG["l_" + l.camp], l.x - t / 2, l.y - t / 2, t, t); });
    c.save(); c.globalCompositeOperation = "multiply"; c.fillStyle = "rgb(255,228,178)"; c.fillRect(x - f, y - f, plan.w + 2 * f, plan.h + 2 * f); c.restore();   // la lumiere du jour, mesuree sur la capture
    plan.P.forEach(p => { if (z[p.i] > .01) photo(c, p, z[p.i]); }); c.restore();
  }
  function tableau(forme, n) {
    const k = forme + n; if (cacheListe.has(k)) return cacheListe.get(k); const gr = groupes(ROLES[n]);
    const p = forme === "debout" ? planDebout(gr, n === 8 ? 2 : 3, n === 8 ? 58 : 50, .85) : planCouche(gr, 620, 93.2); p.debout = forme === "debout"; p.f = CADRE * (p.debout ? 93 : p.h); p.W = p.w + 2 * p.f; p.H = p.h + 2 * p.f;
    p.P.forEach(q => { q.r0 = q.r_ || ROLES[n][q.i]; }); cacheListe.set(k, p); return p;
  }

  // ---------- les dispositions
  const C_L = 132 / 184, ECART = 14 / 132, MOT = 28, CHAT = 372, BORD = 14;
  const largeur = (n, w) => n * w + (n - 1) * w * ECART;
  function rangee(n, h, g, d, bas) {                            // une ligne droite, centree entre g et d, le bas des cartes a « bas »
    let w = h * C_L; const m = d - g; if (largeur(n, w) > m) { w *= m / largeur(n, w); h = w / C_L; } const x0 = (g + d) / 2 - largeur(n, w) / 2;
    return Array.from({ length: n }, (_, i) => ({ x: x0 + i * w * (1 + ECART), y: bas - h, h, cote: "bas" }));
  }
  function colonnes(n, col, haut, bas, hmax) {                  // des colonnes contre le bord droit
    const l = Math.ceil(n / col), pas = (bas - haut) / l, h = Math.min(hmax, pas - MOT), w = h * C_L, e = w * (1 + ECART), x0 = 1600 - BORD - (col * e - w * ECART), p = h + MOT;
    return Array.from({ length: n }, (_, i) => ({ x: x0 + (i % col) * e, y: haut + 2 + Math.floor(i / col) * Math.min(pas, p + 10), h, cote: "droite" }));
  }
  function cascade(n, col, haut, bas, h) {                      // l'une sur l'autre : on voit le haut de chacune
    const l = Math.ceil(n / col), pas = Math.min(h * .72, (bas - haut - h - 6) / (l - 1)), w = h * C_L, e = w * (1 + ECART), x0 = 1600 - BORD - (col * e - w * ECART);
    return Array.from({ length: n }, (_, i) => { const k = Math.floor(i / l), r = i % l; return { x: x0 + k * e, y: haut + 2 + r * pas, h, cote: "droite", mot: r === l - 1 ? 0 : pas, z: r }; });
  }
  const rentre = (l, sol) => l.map(p => ({ ...p, y: sol - p.h * .52, mot: p.h * .52, sort: sol - p.h - (sol >= 900 ? 34 : 24) }));
  // forme P0 a P4, taille C0 a C2 : { cartes, tableau, compteurs }
  function disposer(P, C, n) {
    const petit = C === "C1" ? .72 : 1, T = tableau(P === "P2" ? "debout" : "couche", n), H = 184 * petit, dr = 1600 - BORD, r = { T };
    if (P === "P0" || P === "P3") { r.t = { x: 359, y: 768, vers: "bas" }; r.k = { x: 1008, y: 783, vers: "bas" }; }
    if (P === "P1" || P === "P4") { r.t = { x: dr - T.W, y: 12, vers: "haut" }; r.k = { x: dr - 208, y: 128, vers: "haut" }; }
    if (P === "P2") { r.t = { x: dr - T.W, y: 12, vers: "droite" }; r.k = { x: dr - 206, y: 12 + T.H + 6, vers: "droite" }; }
    if (P === "P0") { r.c = rangee(n, H, 64, 1536, 722); if (C === "C2") r.c = rentre(r.c, 766); }
    if (P === "P1" || P === "P2") { r.c = rangee(n, H, CHAT, dr, 850); if (C === "C2") r.c = rentre(rangee(n, 184, CHAT, dr, 850), 900); }
    if (P === "P3") r.c = C === "C2" ? cascade(n, n > 8 ? 2 : 1, 48, 870, n > 8 ? 150 : 170) : colonnes(n, n > 8 ? 3 : 2, 46, 898, (n > 8 ? 140 : 184) * petit);
    if (P === "P4") r.c = C === "C2" ? cascade(n, n > 8 ? 2 : 1, 224, 870, n > 8 ? 140 : 160) : colonnes(n, n > 8 ? 3 : 2, 220, 898, 184 * petit * (n > 8 ? 1 : .9));
    return r;
  }
  const dehors = (p, w, h) => p.vers === "bas" || p.cote === "bas" ? { x: p.x, y: 960 } : p.vers === "haut" ? { x: p.x, y: -h - 60 } : { x: 1690, y: p.y };

  // ---------- un ecran
  const cadres = []; let forme = Q.get("forme") || "P1";
  class Cadre {
    constructor(el) {
      this.el = el; this.id = el.dataset.cadre; this.vu = false; this.z = {}; this.sur = null; this.surP = -1; this.sale = true; this.decale = {};
      el.innerHTML = `<div class="stage"><canvas class="ij-piece" width="1600" height="900"></canvas><img class="ij-touches" style="left:3.3px;top:8.3px;width:133.3px" src="img/touches_haut.webp" alt=""><img class="ij-touches" style="left:3.3px;top:100px;width:80px" src="img/touches.webp" alt="">
        <div class="ij-temps"></div><div class="ij-point"></div><div class="ij-chat"><p class="ij-onglets"><b>Tout</b> <span>Général</span> <span>Serveur</span> <span>Anomalies</span> <span>Encre</span></p><p>Simulated 2 : je crois que c'est le Repenti</p><p class="s">Simulated 5 est un innocent.</p><p>Simulated 3 : j'étais avec Luma cette nuit</p><p class="e">Entrée pour écrire</p></div>
        <div class="ij-cartes"></div><canvas class="ij-tableau"></canvas><img class="ij-compteurs" alt=""><div class="ij-noir"></div></div>`;
      this.piece = $(".ij-piece", el).getContext("2d"); this.tab = $(".ij-tableau", el); this.cartes = $(".ij-cartes", el); this.compt = $(".ij-compteurs", el);
      const ou = e => { const r = el.getBoundingClientRect(); return [(e.clientX - r.left) / r.width * 1600, (e.clientY - r.top) / r.height * 900]; };
      let g = null; const st = $(".stage", el);
      st.addEventListener("pointerdown", e => { const [x, y] = ou(e); g = { x, y, l: E.vl, t: E.vt, bouge: false, type: e.pointerType }; this.pointe(x, y); });
      addEventListener("pointermove", e => { if (g) { const [x, y] = ou(e), dx = x - g.x, dy = y - g.y; if (Math.abs(dx) + Math.abs(dy) > 9) { g.bouge = true; this.lache(); el.classList.add("tourne"); } if (g.bouge) { regarde(g.l - dx * .053, g.type === "mouse" ? g.t - dy * .053 : g.t); choisi("vue", null); } } });
      const fin = () => { if (g) el.classList.remove("tourne"); g = null; }; addEventListener("pointerup", fin); addEventListener("pointercancel", fin);
      st.addEventListener("pointermove", e => { if (!g && e.pointerType === "mouse") this.pointe(...ou(e)); }); st.addEventListener("pointerleave", e => { if (e.pointerType === "mouse") this.lache(); });
      this.batir();
    }
    get P() { return this.id[0] === "P" ? this.id : forme; } get C() { return this.id[0] === "C" ? this.id : "C0"; }
    batir() {
      const n = E.n; this.n = n; this.cartes.innerHTML = Array.from({ length: n }, (_, i) => `<div class="ij-carte" data-i="${i}"><i style="background-image:url(img/cartes${n}.webp);background-size:${n * 100}% 100%;background-position:${n > 1 ? i / (n - 1) * 100 : 0}% 0"></i><span class="ij-mot"></span>${i ? "" : '<span class="ij-moi"><img src="tex/moi.webp" alt="">Moi</span>'}</div>`).join("");
      this.l = $$(".ij-carte", this.cartes); this.compt.src = "img/compteurs" + n + ".webp"; this.z = {}; this.sur = null; this.surP = -1; this.placer(0); this.mots();
    }
    placer(s = .35) {
      const d = this.d = disposer(this.P, this.C, this.n), ouvC = E.cartes && !E.loin, ouvR = E.roles && !E.loin; let c = d.c;
      if (!E.roles && this.P === "P0") c = c.map(p => ({ ...p, y: p.y + 128, ...(p.sort ? { sort: p.sort + 128 } : {}) }));   // les roles fermes, les cartes prennent leur place, comme aujourd'hui
      this.pos = c; this.cartes.style.setProperty("--s", s + "s"); this.l.forEach((el, i) => this.poser(el, i, ouvC));
      const T = d.T, bouge = (el, x, y) => { el.style.transition = s ? `transform ${s}s cubic-bezier(.33,.9,.4,1)` : "none"; el.style.transform = `translate(${x}px,${y}px)`; };
      const t = ouvR ? d.t : { ...d.t, ...dehors(d.t, T.W, T.H) }, k = ouvR ? d.k : { ...d.k, ...dehors(d.k, 205, 80) };
      Object.assign(this.tab.style, { width: T.W + 2 * MARGE + "px", height: T.H + 2 * MARGE + "px" }); bouge(this.tab, t.x - MARGE, t.y - MARGE); bouge(this.compt, k.x, k.y); this.sale = true;
      // la photo decrochee reste dans l'ecran
      T.P.forEach(p => { const X = d.t.x + T.W / 2 + p.x, Y = d.t.y + T.H / 2 + p.y, g = p.t * 2.1, o = {}; o.gx = borne(X, g / 2 + 8, 1600 - g / 2 - 8) - X; o.gy = borne(Y - p.t * .3, 16, 890 - g) - Y; this.decale[p.i] = o; });
    }
    poser(el, i, ouvert = E.cartes && !E.loin) {
      const p = this.pos[i]; if (!p) return; const w = p.h * C_L, sur = this.sur === i; let { x, y, h } = p, e = h / 184;
      if (!ouvert) ({ x, y } = dehors(p, w, h)); else if (sur) { const h2 = Math.max(h * 1.13, 205); e = h2 / 184; x = borne(x + w / 2 - h2 * C_L / 2, 8, 1592 - h2 * C_L); y = p.sort !== undefined ? p.sort - (h2 - h) : borne(p.mot ? y - 6 : y + h / 2 - h2 / 2, 8, (p.cote === "bas" ? p.y + h + 6 : 868) - h2); }
      else if (i === MON_VOTE && E.votes >= 4) y -= .14 * h;
      el.style.transform = `translate(${x}px,${y}px) scale(${e})`; el.style.zIndex = sur ? 40 : p.z ? 2 + p.z : 2; el.style.setProperty("--f", (sur ? 17 : borne(16 * Math.sqrt(p.h / 184), 13.5, 16)) / e + "px");
      const dedans = p.mot && !sur; el.classList.toggle("dedans", !!dedans); el.style.clipPath = dedans && this.P === "P0" ? `inset(-60px -30px ${184 - p.mot / e}px -30px)` : ""; el.style.setProperty("--mot", dedans ? (p.mot / e - 25 / e) + "px" : "188px");
    }
    mots() { const o = ORDRE[this.n]; this.l.forEach((el, i) => { const v = o.indexOf(i) < E.votes; $(".ij-mot", el).textContent = v ? "A voté" : "N'a pas voté"; el.classList.toggle("ij-avote", v); this.poser(el, i); }); }
    pointe(x, y) {
      let c = null, z = -1; if (E.cartes && !E.loin) this.pos.forEach((p, i) => { const w = p.h * C_L; let y1 = p.y + p.h; if (this.sur === i) y1 = 900; if (p.sort !== undefined && this.P === "P0") y1 = Math.min(y1, 766); if (x > p.x - 4 && x < p.x + w + 4 && y > (this.sur === i && p.sort !== undefined ? p.sort : p.y) && y < y1 && (p.z || 0) >= z) { c = i; z = p.z || 0; } });
      const T = this.d.T, tx = x - this.d.t.x - T.W / 2, ty = y - this.d.t.y - T.H / 2; let ph = -1; if (E.roles && !E.loin) T.P.forEach(p => { if (Math.abs(tx - p.x) < p.t / 2 && ty > p.y - 5 && ty < p.y + p.t) ph = p.i; });
      if (ph >= 0) c = null; if (c !== this.sur) { const a = this.sur; this.sur = c; this.cartes.style.setProperty("--s", ".16s"); [a, c].forEach(i => i !== null && this.poser(this.l[i], i)); } if (ph !== this.surP) { this.surP = ph; this.sale = true; } this.el.style.cursor = ph >= 0 ? "pointer" : "";
    }
    lache() { if (this.sur !== null || this.surP >= 0) this.pointe(-99, -99); }
    image(dt, neuve) {
      if (neuve || this.neuf) { this.piece.drawImage(gl.c, 0, 0); this.neuf = false; }
      const T = this.d.T; let bouge = this.sale; T.P.forEach(p => { const v = this.surP === p.i ? 1 : 0, a = this.z[p.i] || 0; if (Math.abs(v - a) > .004) { this.z[p.i] = a + (v - a) * Math.min(1, dt * 13); bouge = true; } else this.z[p.i] = v; Object.assign(p, this.decale[p.i]); });
      const dpr = borne(this.el.clientWidth / 1600 * devicePixelRatio, .6, 2); if (bouge || this.dpr !== dpr) { peindre(this.tab, T, this.z, this.dpr = dpr); this.sale = false; }
    }
    leJour() {                                                  // les cartes et le tableau quittent la table pour l'ecran, dans le noir qui se leve
      const s = this.n; this.cartes.style.setProperty("--s", "0s"); this.l.forEach((el, i) => { const a = i / s * Math.PI * 2 + 1.57; el.style.transform = `translate(${800 + Math.cos(a) * 360 - 30}px,${560 + Math.sin(a) * 170 - 40}px) scale(.42)`; });
      const T = this.d.T; [[this.tab, 800 - T.W / 2 - MARGE, 250 - MARGE], [this.compt, 1180, 330]].forEach(([el, x, y]) => { el.style.transition = "none"; el.style.transform = `translate(${x}px,${y}px) scale(.8)`; }); void this.el.offsetWidth; setTimeout(() => this.placer(.8), 420);
    }
  }

  // ---------- commandes
  const regarde = (l, t) => { E.vl = borne(l, -60, 60); E.vt = borne(t, -12, 22); };
  const choisi = (a, v) => $$(`[data-${a}]`, $(".ij-barre") || document).forEach(b => b.classList.toggle("on", b.dataset[a] === String(v)));
  const tous = f => cadres.forEach(f); let minuteur;
  const VUES = { devant: [0, REPOS], gauche: [-45, REPOS], droite: [45, REPOS], bas: [0, 22] };
  document.addEventListener("click", e => {
    const b = e.target.closest(".ij-barre button"); if (!b) return; const d = b.dataset;
    if (d.vue) { regarde(...VUES[d.vue]); choisi("vue", d.vue); }
    if (d.n) { E.n = +d.n; choisi("n", E.n); neuve = true; tous(c => c.batir()); }
    if (d.rangee) { E[d.rangee] = !E[d.rangee]; b.classList.toggle("on", E[d.rangee]); tous(c => c.placer()); }
    if (d.scene === "jour") { regarde(0, REPOS); E.lacet = 0; E.tangage = REPOS; neuve = true; choisi("vue", "devant"); E.loin = false; E.votes = 0; tous(c => { c.mots(); c.el.classList.remove("leve"); void c.el.offsetWidth; c.el.classList.add("leve"); c.leJour(); }); }
    if (d.scene === "part") { E.loin = true; tous(c => c.placer()); clearTimeout(minuteur); minuteur = setTimeout(() => { E.loin = false; tous(c => c.placer()); }, 2600); }
  });
  addEventListener("mockforme", e => { forme = e.detail.forme || forme; tous(c => { if (c.id[0] === "C") c.placer(); }); });

  // ---------- la boucle
  let neuve = true, avant = 0; const fige = Q.has("fige");
  if (!fige) setInterval(() => { if (document.hidden) return; E.votes = E.votes >= E.n ? 1 : E.votes + 1; tous(c => { if (c.vu) { c.cartes.style.setProperty("--s", ".35s"); } c.mots(); }); }, 2300);
  if (!fige) setInterval(() => { E.temps = E.temps > 1 ? E.temps - 1 : 120; tous(c => { c.temps.textContent = E.temps; }); }, 1000);
  function image(ms) {
    requestAnimationFrame(image); const dt = Math.min(.1, (ms - avant) / 1000); avant = ms; const a = 1 - Math.exp(-dt * 9);
    if (Math.abs(E.vl - E.lacet) + Math.abs(E.vt - E.tangage) > .01) { E.lacet += (E.vl - E.lacet) * a; E.tangage += (E.vt - E.tangage) * a; neuve = true; }
    if (!cadres.some(c => c.vu)) return; if (!gl.pret(E.n)) return; const n = neuve; if (n) { gl.dessine(E.n, E.lacet, E.tangage); neuve = false; } tous(c => { if (n) c.neuf = true; if (c.vu) c.image(dt, false); });
  }
  const TEX = ["papier", "voile", "ombre", "clou", "tranche", "ombre_logo", "liege", "bois", "l_innocent", "l_anomalie", "l_solitaire", "corrompu", ...new Set([...ROLES[8], ...ROLES[14]].map(r => r.k))];
  function demarre() {
    if (!gl) { document.body.insertAdjacentHTML("afterbegin", "<p style='padding:16px'>Ce navigateur ne dessine pas la pièce (WebGL absent).</p>"); return; }
    Promise.all([...TEX.map(k => charge(k, "tex/" + (k === "corrompu" ? "l_corrompu" : k) + ".webp")), ...[8, 14].map(n => charge("pano" + n, "img/pano" + n + ".webp").then(i => i && gl.charge(n, i)))]).then(() => {
      $$("[data-cadre]").forEach(el => { const c = new Cadre(el); c.temps = $(".ij-temps", el); c.temps.textContent = E.temps; cadres.push(c); });
      const o = new IntersectionObserver(l => l.forEach(x => { const c = cadres.find(k => k.el === x.target); c.vu = x.isIntersecting; c.neuf = true; }), { rootMargin: "150px" }); cadres.forEach(c => o.observe(c.el));
      choisi("n", E.n); if (Q.has("carte")) tous(c => { c.sur = +Q.get("carte"); c.placer(0); }); if (Q.has("photo")) tous(c => { c.surP = +Q.get("photo"); }); if (Q.has("loin")) { E.loin = true; tous(c => c.placer(0)); }
      requestAnimationFrame(image); document.body.dataset.pret = 1;
    });
  }
  window.ijEtat = E; window.ijDisposer = disposer; demarre();
})();
