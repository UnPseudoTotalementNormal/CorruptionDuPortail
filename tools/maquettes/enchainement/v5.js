// Page v5 : les variantes. Chaînes de la carte, cadrage et lumières sont tournés dans le jeu (films, un par cadre, déjà coupés) ;
// les votes en grand, la ligne du chat et les parchemins sont dessinés par-dessus.
(async () => {
  const { VARS, c01, lerp, doux, sort, entre, palier, image, lance } = EC;
  const REP = await (await fetch("film/reperes.json")).json();
  const RANG = [293, 436, 582, 728, 873, 1022, 1167, 1312]; // la rangée du jour (écran 1600 x 900) ; 1 = l'accusé

  // ---- le parchemin qui se déroule puis brûle (celui du réveil la nuit, tour-de-nuit v5 C3)
  const PW = 1060;
  function bruit(w, h, graine) {
    let g0 = graine;
    const rnd = () => (g0 = (g0 * 16807) % 2147483647) / 2147483647;
    const grille = g => { const gw = Math.ceil(w / g) + 2, a = new Float32Array(gw * (Math.ceil(h / g) + 2)); for (let i = 0; i < a.length; i++) a[i] = rnd(); return { g, gw, a }; };
    const o = [grille(46), grille(13)], sm = t => t * t * (3 - 2 * t), f = new Float32Array(w * h);
    const en = (q, x, y) => {
      const gx = x / q.g, gy = y / q.g, x0 = gx | 0, y0 = gy | 0, fx = sm(gx - x0), fy = sm(gy - y0), v = (i, j) => q.a[j * q.gw + i];
      return lerp(lerp(v(x0, y0), v(x0 + 1, y0), fx), lerp(v(x0, y0 + 1), v(x0 + 1, y0 + 1), fx), fy);
    };
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) f[y * w + x] = en(o[0], x, y) * .7 + en(o[1], x, y) * .3;
    return f;
  }
  function parchemin(lignes, ph) {
    const src = document.createElement("canvas"); src.width = PW; src.height = ph;
    const out = document.createElement("canvas"); out.width = PW; out.height = ph;
    const champ = new Float32Array(PW * ph), b = bruit(PW, ph, 23);
    for (let y = 0; y < ph; y++) for (let x = 0; x < PW; x++)
      champ[y * PW + x] = (1 - Math.hypot(1 - x / PW, (1 - y / ph) * .35) / 1.06) * .82 + b[y * PW + x] * .18;
    let px = null, dernier = -1;
    const papier = image("../common/parchment.webp");
    return (n, cx, cy, ouvert, p) => {
      if (ouvert <= .01 || !papier.complete) return;
      if (!px) {
        const g = src.getContext("2d", { willReadFrequently: true });
        g.drawImage(papier, 0, 0, 1024, 1024, 0, 0, PW, PW);
        g.fillStyle = "#3a2414"; g.textAlign = "center"; g.textBaseline = "middle";
        for (const [txt, taille, y] of lignes) { g.font = taille + 'px "Fell"'; g.fillText(txt, PW / 2, y); }
        px = g.getImageData(0, 0, PW, ph);
      }
      if (Math.abs(p - dernier) > .0005) {
        dernier = p;
        const g = out.getContext("2d"), im = g.createImageData(PW, ph), s = px.data, d = im.data;
        for (let i = 0; i < PW * ph; i++) {
          const v = champ[i] - p, j = i * 4;
          if (v < 0) continue;
          let r = s[j], gg = s[j + 1], bb = s[j + 2];
          if (v < .012) { const k = v / .012; r = lerp(255, 200, k); gg = lerp(210, 80, k); bb = lerp(120, 20, k); }
          else if (v < .045) { const k = (v - .012) / .033; r = lerp(60, r * .55, k); gg = lerp(28, gg * .45, k); bb = lerp(12, bb * .35, k); }
          else if (v < .11) { const k = (v - .045) / .065; r *= lerp(.55, 1, k); gg *= lerp(.45, 1, k); bb *= lerp(.35, 1, k); }
          d[j] = r; d[j + 1] = gg; d[j + 2] = bb; d[j + 3] = s[j + 3];
        }
        g.putImageData(im, 0, 0);
      }
      const w = PW * ouvert;
      n.save();
      if (p < .02) { n.shadowColor = "rgba(0,0,0,.75)"; n.shadowBlur = 30; n.shadowOffsetY = 12; }
      n.drawImage(out, (PW - w) / 2, 0, w, ph, cx - w / 2, cy - ph / 2, w, ph);
      n.shadowColor = "transparent";
      if (p < .02) for (const x of [cx - w / 2, cx + w / 2]) {
        const d = n.createLinearGradient(x - 11, 0, x + 11, 0);
        d.addColorStop(0, "#6b4a2a"); d.addColorStop(.5, "#c9a46a"); d.addColorStop(1, "#6b4a2a");
        n.fillStyle = d; n.fillRect(x - 11, cy - ph / 2 - 6, 22, ph + 12);
      }
      n.restore();
    };
  }

  // un film coupé, et ses moments nommés (ms)
  const film = (nom, moments, dessine) => ({ film: nom, plan: [[0, 0, 1]], fin: (REP[nom] || { duree: 5 }).duree * 1000 - 60, moments, dessine });

  // 1. les chaînes sur la carte
  for (const q of ["X0", "Q1", "Q2", "Q3"]) VARS[q] = film(q, [["Elles s'enroulent", 650], ["Fermées", 1250], ["De l'autre côté", 3300]]);

  // 2. le cadrage
  const cadre = [["Il part", 950], ["Il flotte", 2650], ["Son rôle", 4600], ["Écrasé", 6350], ["Il se relève", 7500]];
  for (const k of ["K0", "K1"]) VARS[k] = film(k, cadre);

  // 3. avant l'envol
  VARS.A0 = film("A0", [["Le résultat", 1200], ["Avant", 3800], ["Il part", 4950]]);
  VARS.A1 = film("A1", [["Le résultat", 700], ["Avant", 4150], ["Il part", 5150]]);
  VARS.A2 = film("A2", [["Le résultat", 1200], ["Avant", 3800], ["Il part", 4950]], (c, t) => {
    const n = c.dessin, vus = palier(t, 150, 450, 4300, 4600), grand = doux(entre(t, 1500, 2150));
    n.textAlign = "center"; n.textBaseline = "middle"; n.shadowColor = "#000";
    REP.A2.votes.forEach((v, i) => {
      const moi = i === 1;
      n.save();
      n.globalAlpha = vus * (moi ? 1 : 1 - .72 * grand);
      n.translate(RANG[i], REP.A2.y[i] + (moi ? 7 * grand : 0));
      n.scale(lerp(1, moi ? 2.1 : 1, grand), lerp(1, moi ? 2.1 : 1, grand));
      n.font = '17px "LiberationJeu"'; n.shadowBlur = 4;
      n.fillStyle = moi && grand > 0 ? "rgb(" + [lerp(174, 246, grand), lerp(185, 214, grand), lerp(182, 150, grand)].map(Math.round) + ")" : "#aeb9b6";
      n.fillText(v < 0 ? "Enchaîné" : "Votes : " + v, 0, 0);
      n.restore();
    });
    n.globalAlpha = vus * (1 - .72 * grand); n.font = '39px "GaramondJeu"'; n.shadowBlur = 6; n.fillStyle = "#d9cdb4";
    n.fillText("Skips : 0", 800, 322);
  });

  // 4. la révélation
  const carte = [["Elle se retourne", 1350], ["Son rôle", 2300], ["Elle repart", 3150]];
  VARS.B0 = film("B0", carte);
  VARS.B1 = film("B1", [["Elle se retourne", 1350], ["Son rôle", 2300], ["Elle repart", 3150], ["Un Innocent", 5800]]);
  VARS.B2 = film("B2", carte);

  // 5. là où rien n'est dit
  VARS.M1 = film("M1", [["Il revient", 1100], ["La ligne arrive", 2500]], (c, t) => {
    const n = c.dessin, u = doux(entre(t, 1500, 1900)), fond = image("img/v5/chat-vide.webp"), z = REP.M1.chat;
    if (u <= 0 || !fond.complete) return;
    n.save(); n.beginPath(); n.rect(z.x, z.y, z.l, z.h); n.clip();
    n.drawImage(fond, z.x, z.y, z.l, z.h);
    n.font = z.taille + 'px "FellIt"'; n.textBaseline = "alphabetic"; n.shadowColor = "#000"; n.shadowBlur = 3; n.fillStyle = z.col;
    const pas = z.pas * 2 * u;
    z.lignes.forEach((l, i) => n.fillText(l, z.tx, z.base + i * z.pas - pas));
    n.globalAlpha = doux(entre(t, 1750, 2100));
    n.fillText(z.neuf[0], z.tx, z.base + z.pas); n.fillText(z.neuf[1], z.tx, z.base + 2 * z.pas);
    n.restore();
  });
  const papierSoi = parchemin([["Vos pouvoirs sont perdus, pas votre voix", 58, 64]], 120);
  // la place du parchemin dans le jeu : le milieu de l'écran, 20 plus bas
  VARS.M2 = film("M2", [["Il est écrasé", 700], ["De retour à ta place", 4400], ["Il brûle", 6750]],
    (c, t) => papierSoi(c.dessin, 800, 470, sort(entre(t, 2950, 3400)), c01((t - 6350) / 1000) * 1.12));
  const papierE = parchemin([["Égalité, personne n'est enchaîné", 60, 64]], 120);
  VARS.M3 = film("M3", [["Le résultat", 1300], ["Le verdict", 3900], ["Il brûle", 5650]], (c, t) => {
    const n = c.dessin, a = palier(t, 200, 500, 2300, 2600);
    n.textAlign = "center"; n.textBaseline = "middle"; n.font = '17px "LiberationJeu"'; n.shadowColor = "#000"; n.shadowBlur = 4; n.fillStyle = "#aeb9b6"; n.globalAlpha = a;
    REP.M3.votes.forEach((v, i) => n.fillText(v < 0 ? "Enchaîné" : "Votes : " + v, RANG[i], REP.M3.y[i]));
    n.font = '39px "GaramondJeu"'; n.shadowBlur = 6; n.fillStyle = "#d9cdb4"; n.fillText("Skips : 0", 800, 322);
    n.globalAlpha = 1; n.shadowBlur = 0;
    papierE(n, 800, 470, sort(entre(t, 2700, 3150)), c01((t - 5200) / 1000) * 1.12);
    n.globalAlpha = doux(entre(t, 6150, 6600)); n.fillStyle = "#000"; n.fillRect(0, 0, 1600, 900); n.globalAlpha = 1; // la nuit tombe
  });

  await Promise.all(['60px "Fell"', '20px "FellIt"', '39px "GaramondJeu"', '17px "LiberationJeu"'].map(f => document.fonts.load(f).catch(() => {})));
  lance();
})();
