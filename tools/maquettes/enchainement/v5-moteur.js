// Page v5 : chaque cadre rejoue un vrai film du jeu et dessine par-dessus ce qui change.
// Un cadre = un plan (quelle seconde du film à quel instant), des moments nommés, une fonction de dessin.
window.EC = (() => {
  const W = 1600, H = 900;
  const params = new URLSearchParams(location.search);
  const fige = params.get("at") !== null ? +params.get("at") : null;

  // ---- petites aides
  const c01 = u => Math.max(0, Math.min(1, u));
  const lerp = (a, b, u) => a + (b - a) * u;
  const doux = u => { u = c01(u); return u * u * (3 - 2 * u); };
  const sort = u => 1 - Math.pow(1 - c01(u), 3);
  const entre = (t, a, b) => c01((t - a) / (b - a));
  // monte de a à b, redescend de c à d
  const palier = (t, a, b, c, d) => t < c ? doux(entre(t, a, b)) : 1 - doux(entre(t, c, d));

  // ---- films : lus en mémoire (le serveur de maquettes ne sait pas donner un morceau de fichier)
  const urls = {};
  const film = nom => urls[nom] ||= fetch("film/" + nom + ".mp4").then(r => {
    if (!r.ok) throw new Error("film absent : " + nom);
    return r.blob();
  }).then(b => URL.createObjectURL(b));

  const images = {};
  const image = src => {
    if (!images[src]) { images[src] = new Image(); images[src].src = src; }
    return images[src];
  };

  const cadres = [];
  const VARS = {};

  function monte(el, id) {
    const def = VARS[id];
    el.innerHTML = '<video class="ec-film" muted playsinline preload="auto"></video><canvas class="ec-teinte" width="800" height="450"></canvas>'
      + '<canvas class="ec-dessin" width="1600" height="900"></canvas><canvas class="ec-lueur" width="800" height="450"></canvas>';
    el.style.background = 'url("captures/v5/' + id + '.jpg") 0 0 / 1600px 900px #000'; // sa capture, le temps que le film arrive
    const c = {
      id, el, def, vu: false, pret: false, depart: performance.now(), arret: null,
      video: el.querySelector("video"),
      teinte: el.querySelector(".ec-teinte").getContext("2d"),
      dessin: el.querySelector(".ec-dessin").getContext("2d"),
      lueur: el.querySelector(".ec-lueur").getContext("2d"),
    };
    c.teinte.scale(0.5, 0.5);
    c.lueur.scale(0.5, 0.5);
    cadres.push(c);
    return c;
  }

  async function charge(c) {
    const nom = c.def.film;
    if (c.charge === nom) return;
    c.charge = nom;
    c.pret = false;
    c.video.src = await film(nom);
    await new Promise(ok => { if (c.video.readyState >= 2) ok(); else c.video.addEventListener("loadeddata", ok, { once: true }); });
    c.pret = true;
  }

  // la seconde du film à l'instant t du cadre : plan = [[instant ms, seconde du film, vitesse], …]
  function seconde(plan, t) {
    let p = plan[0];
    for (const q of plan) if (t >= q[0]) p = q;
    return { s: p[1] + (t - p[0]) / 1000 * p[2], v: p[2] };
  }

  function cale(c, t) {
    const { s, v } = seconde(c.def.plan, t);
    const ecart = Math.abs(c.video.currentTime - s);
    if (c.arret !== null || fige !== null || v === 0) {
      if (!c.video.paused) c.video.pause();
      if (ecart > 0.02 && !c.video.seeking) c.video.currentTime = s;
    } else {
      if (Math.abs(c.video.playbackRate - v) > 0.01) c.video.playbackRate = v;
      if (ecart > 0.18 && !c.video.seeking) c.video.currentTime = s;
      if (c.video.paused) c.video.play().catch(() => {});
    }
  }

  function dessine(c, t) {
    const { teinte: m, dessin: n, lueur: l } = c;
    m.globalCompositeOperation = "source-over"; m.fillStyle = "#fff"; m.fillRect(0, 0, W, H);
    l.globalCompositeOperation = "source-over"; l.fillStyle = "#000"; l.fillRect(0, 0, W, H);
    n.setTransform(1, 0, 0, 1, 0, 0); n.globalAlpha = 1; n.globalCompositeOperation = "source-over"; n.clearRect(0, 0, W, H);
    if (c.def.dessine) c.def.dessine(c, t);
  }

  const temps = (c, now) => c.arret !== null ? c.arret : fige !== null ? fige : (now - c.depart) % c.def.fin;

  function tour(now) {
    let tousPrets = true, vus = 0;
    for (const c of cadres) {
      if (!c.vu) { if (!c.video.paused) c.video.pause(); continue; }
      vus++;
      if (!c.pret) { tousPrets = false; continue; }
      const t = temps(c, now);
      cale(c, t);
      if (c.video.seeking || c.video.readyState < 2) tousPrets = false;
      dessine(c, t);
    }
    // les captures attendent que l'image demandée soit là, plus quelques tours pour l'affichage
    tour.calme = tousPrets && vus ? (tour.calme || 0) + 1 : 0;
    window.__pret = tour.calme > 12;
    requestAnimationFrame(tour);
  }

  // ---- lumières et ombres
  // assombrit tout sauf des ovales [x, y, rayon x, rayon y, force]
  const nuitTmp = document.createElement("canvas"); nuitTmp.width = 800; nuitTmp.height = 450;
  function nuit(n, alpha, trous) {
    if (alpha <= 0) return;
    const g = nuitTmp.getContext("2d");
    g.setTransform(0.5, 0, 0, 0.5, 0, 0);
    g.globalCompositeOperation = "source-over"; g.clearRect(0, 0, W, H);
    g.fillStyle = "rgba(0,0,0," + alpha + ")"; g.fillRect(0, 0, W, H);
    g.globalCompositeOperation = "destination-out";
    for (const [x, y, rx, ry, f] of trous || []) ovale(g, x, y, rx, ry, [[0, "rgba(0,0,0," + f + ")"], [0.6, "rgba(0,0,0," + f * 0.85 + ")"], [1, "rgba(0,0,0,0)"]]);
    n.drawImage(nuitTmp, 0, 0, W, H);
  }
  function ovale(g, x, y, rx, ry, arrets) {
    g.save();
    g.translate(x, y); g.scale(1, ry / rx);
    const d = g.createRadialGradient(0, 0, 0, 0, 0, rx);
    for (const [p, col] of arrets) d.addColorStop(p, col);
    g.fillStyle = d; g.fillRect(-rx, -rx, 2 * rx, 2 * rx);
    g.restore();
  }
  // cône de lampe : sommet (x, y0), base (x1, y1) large de 2·l
  function cone(g, x, y0, x1, y1, l, col, a) {
    g.save();
    g.filter = "blur(14px)";
    const d = g.createLinearGradient(x, y0, x1, y1);
    d.addColorStop(0, "rgba(" + col + "," + a + ")"); d.addColorStop(0.55, "rgba(" + col + "," + a * 0.42 + ")"); d.addColorStop(1, "rgba(" + col + ",0)");
    g.fillStyle = d;
    g.beginPath(); g.moveTo(x - 26, y0); g.lineTo(x + 26, y0); g.lineTo(x1 + l, y1); g.lineTo(x1 - l, y1); g.closePath(); g.fill();
    g.restore();
  }

  // ---- barre des moments d'une section
  function barre(section) {
    const nav = section.querySelector(".ec-barre");
    if (!nav) return;
    const siens = () => cadres.filter(c => section.contains(c.el));
    const noms = [];
    for (const c of siens()) for (const [nom] of c.def.moments) if (!noms.includes(nom)) noms.push(nom);
    const boutons = [];
    const allume = b => boutons.forEach(x => x.classList.toggle("on", x === b));
    const ajoute = (texte, fn) => {
      const b = document.createElement("button");
      b.type = "button"; b.textContent = texte;
      b.onclick = () => { fn(); allume(b); };
      nav.appendChild(b); boutons.push(b);
      return b;
    };
    for (const nom of noms) ajoute(nom, () => siens().forEach(c => {
      const m = c.def.moments.find(x => x[0] === nom) || c.def.moments[c.def.moments.length - 1];
      c.arret = m[1];
    }));
    const boucle = ajoute("▶ En boucle", () => siens().forEach(c => { c.arret = null; c.depart = performance.now(); }));
    allume(boucle);
  }

  function lance() {
    document.querySelectorAll(".ec-stage").forEach(el => monte(el, el.dataset.v));
    document.querySelectorAll("section").forEach(barre);
    const oeil = new IntersectionObserver(es => es.forEach(e => {
      const c = cadres.find(x => x.el === e.target);
      if (e.isIntersecting && !c.vu) { c.vu = true; c.depart = performance.now(); charge(c).catch(() => {}); }
      if (!e.isIntersecting) c.vu = false;
    }), { rootMargin: "500px" });
    cadres.forEach(c => oeil.observe(c.el));
    requestAnimationFrame(tour);
  }

  return { W, H, VARS, c01, lerp, doux, sort, entre, palier, image, nuit, ovale, cone, lance, fige };
})();
