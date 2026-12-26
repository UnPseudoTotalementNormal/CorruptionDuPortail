// Tour 2 : le téléphone sur sa petite table, et le fil depuis là. Une seule horloge ; chaque scène est redessinée à
// l'instant t. Fonds = vraies captures (fonds.py), table et téléphone = rendus (telephone.py … v2).
(() => {
  const VIENT = 800, SONNE = 1700, PRIS = 5600, PARLE = 6500, FIN = 13000;
  const COTE = 267;                                   // le cadre carré du rendu, en pixels d'écran
  const PLACE = { T1: [200, 420], T2: [200, 418], T3: [232, 474] };  // le centre du plateau
  const CARTES = { cote: [547, 291], bout: [1065, 291], bas: [677, 519] };
  const params = new URLSearchParams(location.search);
  let qui = params.get("qui") || "cote";

  const clamp = x => Math.max(0, Math.min(1, x));
  const pas = (t, a, d) => { const x = clamp((t - a) / d); return x * x * (3 - 2 * x); };
  const voix = t => {
    const s = t / 1000, phrase = clamp(4 * Math.sin(s * 1.15 + 0.4) + 1.6);
    return phrase * clamp(0.25 + 0.55 * Math.abs(Math.sin(s * 8.3)) * (0.6 + 0.4 * Math.sin(s * 3.1)) + 0.2 * Math.sin(s * 19));
  };
  const coup = (t, fin) => {
    if (t < SONNE || t >= fin) return 0;
    const p = (t - SONNE) % 1900;
    return clamp(p / 70) * clamp((1100 - p) / 160);
  };
  const el = (cls, html = "") => { const d = document.createElement("div"); d.className = cls; d.innerHTML = html; return d; };
  const img = (src, cls) => { const i = new Image(); i.src = "img/" + src + ".webp"; i.className = cls; i.alt = ""; i.draggable = false; return i; };

  /* ---------- la petite table : plateau et corps, combiné raccroché, combiné couché ---------- */
  function petiteTable(forme) {
    const c = forme === "T2" ? "_c" : "", g = el("mb-table");
    g.append(el("mb-halo"), img(forme === "T2" ? "pt_carree" : "pt_ronde", "mb-plateau"), img("pt_combine" + c, "mb-combine"), img("pt_pose" + c, "mb-pose"));
    g.halo = g.children[0]; g.plateau = g.children[1]; g.combine = g.children[2]; g.pose = g.children[3];
    return g;
  }
  // amp : la sonnerie ; dec : décroché ; la : la table est là ; lum : sa lumière
  function poseTable(g, t, { amp, dec, la, lum, retour }) {
    const tremble = amp * Math.sin(t / 13);
    g.style.transform = `translateX(${(1 - la) * -330}px)`;
    g.style.opacity = la > 0.002 ? 1 : 0;
    const f = `brightness(${lum}) saturate(${0.72 + 0.3 * lum})`;
    g.plateau.style.filter = g.combine.style.filter = g.pose.style.filter = f;
    g.combine.style.transform = `translate(${tremble * 1.3 + dec * 14}px, ${-amp * 4 - Math.abs(tremble) * 2.5 + dec * 46}px) rotate(${tremble * 1.8 - dec * 8}deg) scale(${1 + 0.07 * Math.sin(Math.PI * dec)})`;
    const passe = pas(dec, 0.45, 0.4);
    g.combine.style.opacity = 1 - passe; g.pose.style.opacity = passe;
    if (retour) { g.combine.style.transform = "none"; }
    g.halo.style.opacity = la * (0.25 + 0.75 * amp) * (1 - dec * 0.6);
  }

  /* ---------- le fil ---------- */
  // le long d'une courbe qui passe par des points (Catmull-Rom), une spire tous les `pasSpire` pixels
  function courbe(pts) {
    const p = [pts[0], ...pts, pts[pts.length - 1]], out = [];
    for (let i = 1; i < p.length - 2; i++) for (let k = 0; k < 40; k++) {
      const u = k / 40, u2 = u * u, u3 = u2 * u, [a, b, c, d] = [p[i - 1], p[i], p[i + 1], p[i + 2]];
      out.push([0, 1].map(j => 0.5 * (2 * b[j] + (c[j] - a[j]) * u + (2 * a[j] - 5 * b[j] + 4 * c[j] - d[j]) * u2 + (3 * b[j] - a[j] - 3 * c[j] + d[j]) * u3)));
    }
    out.push(pts[pts.length - 1]);
    return out;
  }
  function trajet(genre, dep, geo) {
    const { carte, bord, couloir, l: L = 118, h: H = 162 } = geo, [x, y] = carte, haut = y < couloir;
    if (genre === "L2") return haut ? [dep, [x + 3, y + H * 0.62]] : [dep, [x + 3, y + H * 0.4]];
    // des points rapprochés dans le couloir : un long segment ferait boucler la courbe dans les virages
    const fin = haut ? x + L / 2 - 46 : x - 92, droit = [];
    for (let q = bord + 74; q < fin - 40; q += 62) droit.push([q, couloir + 2 + 2 * Math.sin(q / 90)]);
    const debut = [dep, [(dep[0] + bord) / 2 + 6, (dep[1] + couloir) / 2 + 4], [bord + 22, couloir - 14]];
    if (haut) return [...debut, ...droit, [fin, couloir + 1], [x + L / 2 - 12, couloir - 9], [x + L / 2, y + H - 3]];
    return [...debut, ...droit, [fin, couloir + 10], [x - 48, couloir + 42], [x - 22, y + H * 0.42], [x + 3, y + H / 2]];
  }
  function tresse(svg, genre, points, ouvert, v, t) {
    const ligne = courbe(points), cum = [0];
    for (let i = 1; i < ligne.length; i++) cum.push(cum[i - 1] + Math.hypot(ligne[i][0] - ligne[i - 1][0], ligne[i][1] - ligne[i - 1][1]));
    const tot = cum[cum.length - 1], fin = tot * ouvert, r0 = genre === "L2" ? 3.4 : 5, spire = genre === "L2" ? 15 : 9, pts = [];
    let k = 0, x = points[0][0], y = points[0][1];
    for (let s = 0; s <= fin; s += 1) {
      while (k < cum.length - 2 && cum[k + 1] < s) k++;
      const f = clamp((s - cum[k]) / Math.max(1e-6, cum[k + 1] - cum[k])), a = ligne[k], b = ligne[k + 1];
      const dx = (b[0] - a[0]) / Math.max(1e-6, cum[k + 1] - cum[k]), dy = (b[1] - a[1]) / Math.max(1e-6, cum[k + 1] - cum[k]);
      const u = s / tot, bord = Math.min(1, s / 26, (tot - s) / 22), o = v * (genre === "L2" ? 7 : 4.5) * Math.sin(s / 26 - t / 45) * bord, r = r0 * Math.max(0, bord), w = s / spire * 2 * Math.PI;
      x = a[0] + (b[0] - a[0]) * f - dy * (o + r * Math.sin(w)) + dx * r * 0.7 * Math.cos(w);
      y = a[1] + (b[1] - a[1]) * f + dx * (o + r * Math.sin(w)) + dy * r * 0.7 * Math.cos(w);
      pts.push(x.toFixed(1) + " " + y.toFixed(1));
    }
    const d = pts.length > 1 ? "M" + pts.join("L") : "";
    for (let i = 0; i < 3; i++) svg.children[i].setAttribute("d", d);
    svg.children[1].style.stroke = `rgb(${122 + 80 * v}, ${27 + 26 * v}, ${21 + 12 * v})`;
    svg.children[3].setAttribute("cx", x); svg.children[3].setAttribute("cy", y);
    svg.children[3].style.opacity = ouvert > 0.02 ? 1 : 0;
  }
  function filSvg() {
    const f = document.createElementNS("http://www.w3.org/2000/svg", "svg");
    f.setAttribute("class", "mb-fil"); f.setAttribute("viewBox", "0 0 1600 900");
    f.innerHTML = "<path class='o'/><path class='a'/><path class='b'/><circle r='5.5'/>";
    return f;
  }

  /* ---------- chez celui qu'on appelle, ou chez le Messager ---------- */
  function scene(screen) {
    const o = { forme: screen.dataset.forme || "T1", fil: screen.dataset.fil || "L1", chez: screen.dataset.chez || "lie", objet: screen.dataset.objet || "P1", n: screen.dataset.n === "14" ? 14 : 8 };
    const st = el("stage"); screen.innerHTML = ""; screen.append(st);
    const mess = o.chez === "messager";
    const calme = img(o.n === 14 ? "calme14" : mess ? "mess_eveil" : "calme", "mb-fond"), lie = img(o.n === 14 ? "lie14" : mess ? "mess_dors" : "lie", "mb-fond");
    st.append(calme, lie);
    const geo = o.n === 14 ? window.MB14 : { bord: 338, couloir: 486, carte: CARTES[mess ? "cote" : qui] };
    const centre = o.n === 14 ? geo.centre : PLACE[o.forme], k = o.n === 14 ? geo.k : 1;
    const surTable = !(mess && o.objet === "P2");
    // l'extérieur se déplace au doigt (section 1), l'intérieur bouge avec la scène
    const place = el(screen.dataset.bouge ? "mb-place place" : "mb-place");
    if (screen.dataset.bouge) { place.dataset.name = "petite table"; place.dataset.x = centre[0]; place.dataset.y = centre[1] + COTE / 2; place.dataset.scale = 1; place.dataset.scaleMin = 0.7; place.dataset.scaleMax = 1.4; }
    else { place.style.left = centre[0] - COTE / 2 + "px"; place.style.top = centre[1] - COTE / 2 + "px"; place.style.transform = `scale(${k})`; }
    const g = petiteTable(o.forme === "T2" ? "T2" : "T1"); place.append(g);
    if (surTable) st.append(place);
    if (o.forme === "T3" && surTable && o.n !== 14) { // le guéridon repasse devant
      const gu = el("mb-gueridon"); gu.append(img(mess ? "mess_eveil" : "calme", "mb-fond")); st.append(gu);
    }
    let grand = null;
    if (!surTable) {
      grand = el("mb-grand"); grand.append(img("tel_corps", ""), img("tel_combine", ""), img("tel_pose", "")); st.append(grand);
    }
    const fil = filSvg(); st.append(fil);
    const mic = el("mb-mic", "<i></i><b class='r'></b><b class='r2'></b>"); st.append(mic);
    const mx = geo.mic || [geo.carte[0] + ({ cote: 47, bout: 47, bas: 47 }[qui] || 47), geo.carte[1] + 4];
    mic.style.left = mx[0] + "px"; mic.style.top = mx[1] + "px";
    const nom = qui === "cote" || mess ? null : el("mb-noms"); // Wouh change de place : son nom suit
    if (nom && o.n !== 14) {
      nom.innerHTML = `<span style="left:${CARTES.cote[0] + 5}px;top:${CARTES.cote[1] + 3}px">${qui === "bout" ? "Alex" : "Nour"}</span><span style="left:${geo.carte[0] + 5}px;top:${geo.carte[1] + 3}px">Wouh</span>`;
      st.insertBefore(nom, fil);
    }
    const mot = el("mb-mot", mess ? "Vous êtes en correspondance avec Poyo." : "Vous êtes en correspondance avec le Messager, Wouh.");
    st.append(mot);
    const patte = img("patte", "mb-patte"); st.append(patte);

    return t => {
      const fini = 1 - pas(t, FIN - 1500, 500), part = pas(t, FIN - 1000, 700);
      // où est la table maintenant : le doigt a pu la bouger
      const s = +(place.dataset.ps || 1) * (screen.dataset.bouge ? 1 : k), cx = place.dataset.px ? +place.dataset.px : centre[0], cy = place.dataset.py ? +place.dataset.py - COTE / 2 * s : centre[1];
      const dep = surTable ? [cx + 57 * s, cy - 40 * s] : [742, 716];
      if (!mess) {
        const amp = coup(t, PRIS), dec = pas(t, PRIS, 620) * fini, la = pas(t, VIENT, 750) * (1 - part), v = (t > PARLE ? voix(t) : 0) * fini;
        lie.style.opacity = pas(t, PRIS, 500) * fini;
        poseTable(g, t, { amp, dec, la, lum: 0.62 + 0.55 * amp + 0.16 * dec, retour: fini < 0.02 });
        fil.style.opacity = o.fil === "L0" ? 0 : 1;
        if (o.fil !== "L0") tresse(fil, o.fil, trajet(o.fil, dep, geo), pas(t, PRIS + 350, 800) * fini, v, t);
        mic.style.opacity = v > 0.03 ? 1 : 0;
        mic.children[1].style.opacity = clamp(v * 3); mic.children[2].style.opacity = clamp(v * 2.4 - 0.7);
        mot.style.opacity = pas(t, PRIS + 700, 500) * fini;
        const vient = pas(t, PRIS - 1300, 1000), va = pas(t, PRIS + 500, 900);
        patte.style.opacity = pas(t, PRIS - 1400, 250) * (1 - pas(t, PRIS + 1100, 300));
        const px = cx + 6 + (1 - vient) * 240 + va * 190, py = cy + (1 - vient) * 90 + va * 120;
        patte.style.transform = `translate(${px - 10}px, ${py - 8}px) scale(${1 - 0.14 * clamp(1 - Math.abs(t - PRIS) / 130)})`;
      } else {
        const dec = pas(t, 900, 560) * fini, nuit = pas(t, 2700, 900) * fini, v = (t > PARLE ? voix(t) : 0) * fini;
        const attend = t > SONNE + 900 && t < PRIS ? 0.4 * Math.max(0, Math.sin((t - SONNE) / 1900 * 2 * Math.PI)) : 0;
        const lum = 1.02 - nuit * (0.3 - attend);
        lie.style.opacity = nuit;
        if (surTable) poseTable(g, t, { amp: 0, dec, la: 1, lum, retour: fini < 0.02 });
        else {
          const q = pas(dec, 0.45, 0.4);
          grand.children[1].style.opacity = 1 - q; grand.children[2].style.opacity = q;
          grand.style.filter = `brightness(${lum * 0.95}) saturate(${0.7 + 0.3 * lum})`;
        }
        fil.style.opacity = 1;
        tresse(fil, "L1", surTable ? trajet("L1", dep, geo) : [dep, [650, 640], [610, 540], [606, 451]], pas(t, PRIS + 350, 800) * fini, v, t);
        mic.style.opacity = v > 0.03 ? 1 : 0;
        mic.children[1].style.opacity = clamp(v * 3); mic.children[2].style.opacity = clamp(v * 2.4 - 0.7);
        mot.style.opacity = pas(t, PRIS + 700, 500) * fini;
        const a = surTable ? [cx + 6, cy] : [768, 752], q = pas(t, 1050, 600), va = pas(t, 2000, 700);
        const px = a[0] + (605 - a[0]) * q + va * 120, py = a[1] + (385 - a[1]) * q + va * 160;
        patte.style.opacity = pas(t, 200, 250) * (1 - pas(t, 2400, 300));
        patte.style.transform = `translate(${px - 10}px, ${py - 8}px) scale(${1 - 0.14 * Math.max(clamp(1 - Math.abs(t - 860) / 120), clamp(1 - Math.abs(t - 1720) / 120))})`;
      }
    };
  }

  /* ---------- l'horloge ---------- */
  const scenes = new Map(), vus = new Set();
  let maintenant = +(params.get("at") || 3400), fige = params.has("at"), depuis = null;
  const tout = t => scenes.forEach((dessine, s) => { if (!vus.size || vus.has(s) || fige) dessine(t); });
  const io = new IntersectionObserver(es => es.forEach(e => e.isIntersecting ? vus.add(e.target) : vus.delete(e.target)), { rootMargin: "120px" });
  const bati = liste => {
    liste.forEach(s => { scenes.set(s, scene(s)); io.observe(s); });
    dispatchEvent(new Event("resize")); // le kit remet chaque .stage à l'échelle
    tout(maintenant);
  };
  document.addEventListener("mockforme", e => {
    const suit = [...e.detail.section.querySelectorAll(".mb-screen[data-suit-forme]")];
    suit.forEach(s => { s.dataset.forme = e.detail.forme; });
    bati(suit);
  });

  const peint = () => document.querySelectorAll(".mb-barre button, .mb-qui button").forEach(b => b.classList.toggle("on",
    b.dataset.qui ? b.dataset.qui === qui : fige ? +b.dataset.at === maintenant : b.dataset.at === "boucle"));
  document.addEventListener("click", e => {
    const b = e.target.closest(".mb-barre button, .mb-qui button"); if (!b) return;
    if (b.dataset.qui) { qui = b.dataset.qui; bati([...document.querySelectorAll(".mb-screen:not([data-bouge]):not([data-chez]):not([data-n])")]); }
    else if (b.dataset.at === "boucle") { fige = false; depuis = null; }
    else { fige = true; maintenant = +b.dataset.at; tout(maintenant); }
    peint();
  });

  bati([...document.querySelectorAll(".mb-screen")]); peint();
  document.addEventListener("mockplace", () => { if (fige) tout(maintenant); });
  const tourne = n => {
    if (!fige) { depuis ??= n; maintenant = (n - depuis) % FIN; tout(maintenant); }
    requestAnimationFrame(tourne);
  };
  requestAnimationFrame(tourne);
})();
