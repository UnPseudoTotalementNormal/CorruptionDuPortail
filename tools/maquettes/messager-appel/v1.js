// L'appel du Messager, vu par celui qui le reçoit. Une seule horloge pour toute la page : chaque scène est redessinée à
// l'instant t. Fonds = vraies captures (fonds.py), téléphone = rendu provisoire (telephone.py).
(() => {
  const SONNE = 1500, PRIS = 5400, PARLE = 6300, FIN = 12500;
  const CARTE = { x: 547, y: 291, w: 118, h: 162 };      // la carte de l'autre, au 2e rang de la table
  const MOI = { x: 417, y: 291, w: 118, h: 162 };
  const TEL = { x: 356, y: 636, k: 0.48 };               // coin haut gauche du cadre 659 x 404
  const params = new URLSearchParams(location.search);

  const clamp = x => Math.max(0, Math.min(1, x));
  const pas = (t, a, d) => { const x = clamp((t - a) / d); return x * x * (3 - 2 * x); };
  // une voix : des syllabes groupées en phrases, 0 à 1
  const voix = t => {
    const s = t / 1000, phrase = clamp(4 * Math.sin(s * 1.15 + 0.4) + 1.6);
    return phrase * clamp(0.25 + 0.55 * Math.abs(Math.sin(s * 8.3)) * (0.6 + 0.4 * Math.sin(s * 3.1)) + 0.2 * Math.sin(s * 19));
  };
  // la sonnerie : 1,1 s qui sonne, 0,8 s de silence
  const coup = (t, fin) => {
    if (t < SONNE || t >= fin) return 0;
    const p = (t - SONNE) % 1900;
    return clamp(p / 70) * clamp((1100 - p) / 160);
  };

  const el = (cls, html = "") => { const d = document.createElement("div"); d.className = cls; d.innerHTML = html; return d; };
  const img = (src, cls) => { const i = new Image(); i.src = "img/" + src + ".webp"; i.className = cls; i.alt = ""; return i; };

  function telephone(k) {
    const g = el("ma-tel");
    g.append(img("tel_corps", "ma-corps"), img("tel_combine", "ma-combine"), img("tel_pose", "ma-pose"));
    g.style.transform = `scale(${k})`;
    return g;
  }

  function micro() {
    return el("ma-mic", "<i></i><b class='r'></b><b class='r2'></b>");
  }

  /* ---------- une scène chez celui qu'on appelle ---------- */
  function scene(screen) {
    const o = { forme: screen.dataset.forme, appel: screen.dataset.appel || "C1", reponse: screen.dataset.reponse || "R1" };
    screen.innerHTML = "";
    const st = el("stage"); screen.append(st);
    const calme = img("calme", "ma-fond"), lie = img("lie", "ma-fond");
    st.append(calme, lie);
    const lampe = el("ma-lampe"); st.append(lampe);
    const lit = el("ma-carte"); st.append(lit);
    const colle = img("autocollant", "ma-colle"); st.append(colle);
    const mare = el("ma-mare"); st.append(mare);
    const fil = document.createElementNS("http://www.w3.org/2000/svg", "svg");
    fil.setAttribute("class", "ma-fil"); fil.setAttribute("viewBox", "0 0 1600 900");
    fil.innerHTML = "<path class='o'/><path class='a'/><path class='b'/>"; st.append(fil);
    const tel = telephone(TEL.k);
    if (o.forme === "F1") { tel.style.left = TEL.x + "px"; tel.style.top = TEL.y + "px"; st.append(tel); }
    const parch = el("ma-parch", "<div class='ma-clip'><div class='ma-papier'><span>Wouh vous appelle</span></div></div><div class='ma-rg'></div><div class='ma-rd'></div>");
    if (o.forme === "F2") st.append(parch);
    const mic = micro(); mic.style.left = "594px"; mic.style.top = "295px"; st.append(mic);
    const choix = el("ma-choix", "<span>Décrocher</span><span>Raccrocher</span>");
    const pc = { F1: [340, 812], F2: [640, 548], F3: [480, 470], F0: [480, 470] }[o.forme];
    choix.style.left = pc[0] + "px"; choix.style.top = pc[1] + "px";
    if (o.reponse === "R3") st.append(choix);
    const patte = img("patte", "ma-patte"); st.append(patte);
    const cible = o.reponse === "R3" ? [pc[0] + 60, pc[1] + 22]
      : { F1: [468, 728], F2: [800, 480], F3: [606, 390], F0: [0, 0] }[o.forme];

    return t => {
      const auto = o.reponse === "R2" || o.forme === "F0";
      const pris = auto ? SONNE + 3000 : PRIS;
      const amp = o.forme === "F0" ? 0 : coup(t, pris), dec = pas(t, pris, 520);
      const fini = 1 - pas(t, FIN - 700, 600);
      const ligne = o.forme === "F0" ? pas(t, SONNE, 500) : dec;
      const v = (t > pris + 900 ? voix(t) : 0) * fini;
      const tremble = amp * Math.sin(t / 13);
      lie.style.opacity = ligne * fini;
      // le téléphone sur la table
      if (o.forme === "F1") {
        const veille = Math.max(pas(t, SONNE, 250) * (0.72 + 0.28 * amp) * (1 - dec), dec * 0.62) * fini;
        tel.style.filter = `brightness(${0.42 + 0.78 * veille}) saturate(${0.62 + 0.5 * veille})`;
        const [corps, comb, pose] = tel.children;
        corps.style.transform = `rotate(${tremble * 0.5}deg)`;
        comb.style.transform = `translate(${tremble * 2.4 + dec * 90}px, ${-amp * 9 - Math.abs(tremble) * 5 - dec * 70}px) rotate(${tremble * 1.7 + dec * 24}deg)`;
        comb.style.opacity = dec < 1 ? (1 - pas(t, pris + 260, 260)) : 1 - fini;
        pose.style.opacity = pas(t, pris + 260, 260) * fini;
        pose.style.transform = `translate(${(1 - dec) * -60}px, ${(1 - dec) * -60}px)`;
        if (fini < 1) comb.style.transform = "none";
        mare.style.opacity = veille * (0.55 + 0.45 * amp);
      } else mare.style.opacity = 0;
      // le parchemin
      if (o.forme === "F2") {
        const ouvre = pas(t, SONNE, 650), brule = clamp((t - pris) / 1100), w = 541 * ouvre;
        parch.style.opacity = t < SONNE || brule >= 1 ? 0 : 1;
        parch.style.transform = `translate(${tremble * 2}px, 0) rotate(${tremble * 0.25}deg)`;
        parch.children[0].style.left = 541 - w + "px"; parch.children[0].style.width = 2 * w + "px";
        parch.children[0].firstChild.style.left = w - 541 + "px";
        parch.children[1].style.left = 541 - w + "px"; parch.children[2].style.left = 541 + w - 22 + "px";
        parch.children[1].style.opacity = parch.children[2].style.opacity = brule > 0.04 ? 0 : 1;
        const b = brule * 62;
        parch.children[0].style.webkitMaskImage = parch.children[0].style.maskImage = brule > 0
          ? `radial-gradient(ellipse ${b}% ${b * 3}% at 50% 60%, transparent 92%, #000 100%)` : "none";
        parch.style.setProperty("--braise", brule > 0 && brule < 1 ? 1 : 0);
        parch.style.setProperty("--b", b);
      }
      // sa carte
      const parleur = o.appel === "C3" ? ligne * (0.42 + 0.58 * v) * fini : 0;
      const sonneCarte = o.forme === "F3" ? pas(t, SONNE, 250) * (0.55 + 0.45 * amp) * (1 - dec) : 0;
      const l = Math.max(parleur, sonneCarte);
      lampe.style.opacity = l;
      lit.style.opacity = clamp(l * 6);
      const s = 1 + 0.09 * pas(t, SONNE, 300) * (o.forme === "F3" ? 1 - dec : 0) + 0.03 * parleur;
      lit.style.transform = `translate(${o.forme === "F3" ? tremble * 1.8 : 0}px, 0) scale(${s}) rotate(${o.forme === "F3" ? tremble * 1.1 : 0}deg)`;
      lit.style.filter = `brightness(${1 + 2.3 * l}) sepia(${0.35 * l})`;
      colle.style.opacity = o.forme === "F3" ? pas(t, SONNE, 250) * fini : 0;
      const pose2 = o.forme === "F3" ? dec : 1;
      colle.style.transform = `translate(${tremble * 2.4 - pose2 * 0}px, ${pose2 * 14}px) scale(${1 - 0.5 * pose2}) rotate(${tremble * 6}deg)`;
      colle.style.filter = `brightness(${1 - 0.35 * dec})`;
      // le fil entre les deux cartes
      fil.style.opacity = o.appel === "C2" ? 1 : 0;
      if (o.appel === "C2") tresse(fil, o.forme, ligne * fini, v, t);
      // le micro après le pseudo (logo-micro N1 et B3)
      mic.style.opacity = v > 0.03 ? 1 : 0;
      mic.children[1].style.opacity = clamp(v * 3); mic.children[2].style.opacity = clamp(v * 2.4 - 0.7);
      choix.style.opacity = pas(t, SONNE + 200, 300) * (1 - dec);
      // la patte : elle vient, clique, repart
      const vient = pas(t, pris - 1300, 1000), part = pas(t, pris + 500, 900);
      patte.style.opacity = auto ? 0 : pas(t, pris - 1400, 250) * (1 - pas(t, pris + 1100, 300));
      const px = cible[0] + (1 - vient) * 210 + part * 160, py = cible[1] + (1 - vient) * 130 + part * 110;
      patte.style.transform = `translate(${px - 10}px, ${py - 8}px) scale(${1 - 0.14 * clamp(1 - Math.abs(t - pris) / 130)})`;
    };
  }

  // un cordon en tire-bouchon, de mon téléphone (ou de ma carte) à la sienne ; il vibre avec la voix
  function tresse(svg, forme, ouvert, v, t) {
    const a = forme === "F1" ? [500, 700] : [MOI.x + 59, MOI.y + MOI.h - 2], b = [CARTE.x + 59, CARTE.y + CARTE.h - 3];
    const c = forme === "F1" ? [640, 580] : [(a[0] + b[0]) / 2, a[1] + 78];
    const n = 520, tours = forme === "F1" ? 26 : 24, pts = [];
    const lim = Math.floor(n * ouvert);
    for (let i = 0; i <= lim; i++) {
      const u = i / n, w = 1 - u;
      let x = w * w * a[0] + 2 * w * u * c[0] + u * u * b[0], y = w * w * a[1] + 2 * w * u * c[1] + u * u * b[1];
      const dx = 2 * w * (c[0] - a[0]) + 2 * u * (b[0] - c[0]), dy = 2 * w * (c[1] - a[1]) + 2 * u * (b[1] - c[1]);
      const l = Math.hypot(dx, dy), nx = -dy / l, ny = dx / l, bord = Math.min(1, 9 * u, 9 * w);
      const onde = v * 7 * Math.sin(u * 15 - t / 45) * bord, r = 6 * bord, f = u * tours * 2 * Math.PI;
      x += nx * (onde + r * Math.sin(f)) + dx / l * r * 0.7 * Math.cos(f);
      y += ny * (onde + r * Math.sin(f)) + dy / l * r * 0.7 * Math.cos(f);
      pts.push(x.toFixed(1) + " " + y.toFixed(1));
    }
    const d = pts.length > 1 ? "M" + pts.join("L") : "";
    svg.children[0].setAttribute("d", d); svg.children[1].setAttribute("d", d); svg.children[2].setAttribute("d", d);
    svg.children[1].style.stroke = `rgb(${120 + 80 * v}, ${26 + 26 * v}, ${20 + 12 * v})`;
  }

  /* ---------- la scène chez le Messager ---------- */
  function messager(screen) {
    screen.innerHTML = "";
    const st = el("stage"); screen.append(st);
    const eveil = img("mess_eveil", "ma-fond"), dort = img("mess_dors", "ma-fond");
    const tel = telephone(0.38); tel.style.left = "676px"; tel.style.top = "680px";
    const mare = el("ma-mare"); mare.style.left = "555px"; mare.style.top = "620px";
    const lit = el("ma-carte"), lampe = el("ma-lampe"), mic = micro(), patte = img("patte", "ma-patte");
    lit.style.backgroundImage = "radial-gradient(circle at 50% 60%, rgba(255, 150, 60, .13), transparent 75%), url(img/mess_dors.webp)";
    mic.style.left = "594px"; mic.style.top = "295px";
    st.append(eveil, dort, lampe, lit, mare, tel, mic, patte);
    return t => {
      const fini = 1 - pas(t, FIN - 700, 600), dec = pas(t, 900, 450) * fini, nuit = pas(t, 2600, 900) * fini;
      const repond = pas(t, PRIS, 400) * fini, v = (t > PARLE ? voix(t) : 0) * fini;
      const choisie = pas(t, 1500, 250) * (1 - pas(t, 2500, 300));
      dort.style.opacity = nuit;
      const [corps, comb, pose] = tel.children;
      comb.style.opacity = 1 - pas(t, 1080, 260) * fini; pose.style.opacity = pas(t, 1080, 260) * fini;
      comb.style.transform = fini < 1 ? "none" : `translate(${dec * 90}px, ${-dec * 70}px) rotate(${dec * 24}deg)`;
      corps.style.transform = "none";
      // tonalité : la lumière bat tant que l'autre n'a pas décroché
      const bat = t > SONNE + 700 && t < PRIS ? 0.35 + 0.35 * Math.max(0, Math.sin((t - SONNE) / 1900 * 2 * Math.PI)) : 0.62;
      const lum = 1 - nuit * (1 - bat);
      tel.style.filter = `brightness(${0.45 + 0.62 * lum}) saturate(${0.65 + 0.4 * lum})`;
      mare.style.opacity = nuit * bat * 0.9;
      const l = Math.max(repond * (0.42 + 0.58 * v), choisie * 0.5);
      lampe.style.opacity = l; lit.style.opacity = clamp(l * 6) * nuit; lit.style.filter = `brightness(${1 + 2.3 * l}) sepia(${0.35 * l})`;
      mic.style.opacity = v > 0.03 ? 1 : 0;
      mic.children[1].style.opacity = clamp(v * 3); mic.children[2].style.opacity = clamp(v * 2.4 - 0.7);
      const k = pas(t, 1000, 550), part = pas(t, 1900, 700);
      const px = 768 + (605 - 768) * k + part * 120, py = 752 + (385 - 752) * k + part * 160;
      patte.style.opacity = pas(t, 200, 250) * (1 - pas(t, 2300, 300));
      patte.style.transform = `translate(${px - 10}px, ${py - 8}px) scale(${1 - 0.14 * Math.max(clamp(1 - Math.abs(t - 850) / 120), clamp(1 - Math.abs(t - 1620) / 120))})`;
    };
  }

  /* ---------- l'horloge ---------- */
  let scenes = [];
  const bati = () => {
    scenes = [...document.querySelectorAll(".ma-screen")].map(s => ({ s, dessine: s.dataset.qui === "messager" ? messager(s) : scene(s) }));
    dispatchEvent(new Event("resize")); // le kit remet chaque .stage à l'échelle
    tout(maintenant);
  };
  let maintenant = +(params.get("at") || 3300), fige = params.has("at"), depuis = null;
  const vus = new Set();
  const tout = t => scenes.forEach(({ s, dessine }) => { if (!vus.size || vus.has(s) || fige) dessine(t); });
  const io = new IntersectionObserver(es => es.forEach(e => e.isIntersecting ? vus.add(e.target) : vus.delete(e.target)), { rootMargin: "120px" });

  document.addEventListener("mockforme", e => {
    const { forme, section } = e.detail;
    section.querySelectorAll(".ma-screen[data-suit-forme]").forEach(s => { s.dataset.forme = forme; });
    bati(); scenes.forEach(({ s }) => io.observe(s));
  });

  const barre = document.querySelector(".ma-barre");
  const peint = () => barre.querySelectorAll("button").forEach(b => b.classList.toggle("on", fige ? +b.dataset.at === maintenant : b.dataset.at === "boucle"));
  barre.addEventListener("click", e => {
    const b = e.target.closest("button"); if (!b) return;
    if (b.dataset.at === "boucle") { fige = false; depuis = null; } else { fige = true; maintenant = +b.dataset.at; tout(maintenant); }
    peint();
  });

  bati(); scenes.forEach(({ s }) => io.observe(s)); peint();
  const tourne = n => {
    if (!fige) { depuis ??= n; maintenant = (n - depuis) % FIN; tout(maintenant); }
    requestAnimationFrame(tourne);
  };
  requestAnimationFrame(tourne);
})();
