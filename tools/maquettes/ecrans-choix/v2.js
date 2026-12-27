// Écrans de choix v2 : l'éventail du jeu, habillé de six façons (le moteur est celui de v1.js). Un état {step, hp, hr, tp, tr} ; le
// moteur le fait avancer (boucle, moments, souris) et retrouve la carte visée d'après les places au repos.
(() => {
  const I = "img/";
  const R = {
    gardien: ["Le Gardien", "elu"], messager: ["Le Messager", "elu", "Chaque soir, il peut rendre visite à un joueur différent."],
    incomplet: ["L'Incomplet", "elu", "Il peut copier tous les pouvoirs d'un autre innocent disponible pour le reste de la partie."],
    techno: ["Le Technomancien", "elu", "Chaque soir, il pose une balise sur un joueur."],
    luma: ["Luma, la croupière", "elu", "Elle choisit un rôle innocent. S'il est présent dans la partie, elle doit deviner à quel joueur il appartient."],
    dryade: ["La Dryade", "elu", "Elle connaît l'état de corruption et de soin des différents innocents."],
    gloubi: ["Dr Gloubi", "elu", "Il connaît l'état de corruption et de soin des différents innocents."],
    orpheline: ["L'Orpheline", "elu", "Elle apprend quels rôles innocents l'ont ciblée cette nuit."],
    uges: ["Ugës, l'Imposteur", "elu"], geolier: ["Geôlier", "elu"], nara: ["Nara, l'oracle brisée", "elu"],
    origine: ["ORIGINE, l'Omniscient", "elu"], repenti: ["Le Repenti", "elu", "Il connaît son propre état de corruption."],
    robot: ["Le Robot", "solitaire"], chasseuse: ["La Chasseuse de Primes", "solitaire"],
    vahal: ["Va'ahl, Le Mage Occulte", "anomalie"], abyss: ["Abyss, L'Extension du Néant", "anomalie"]
  };
  const ROLES = {
    5: ["messager", "techno", "gloubi", "orpheline", "uges"],
    9: ["messager", "incomplet", "techno", "luma", "dryade", "gloubi", "orpheline", "uges", "robot"],
    17: ["messager", "incomplet", "techno", "luma", "dryade", "gloubi", "orpheline", "uges", "gardien", "geolier", "nara", "origine", "repenti", "robot", "chasseuse", "vahal", "abyss"]
  };
  const JOUEURS = {
    5: ["Uptn", "Kiwi", "Wouh", "Brandon", "Machi"],
    9: ["Uptn", "Kiwi", "Wouh", "Brandon", "Alex", "Nour", "Machi", "Hat Kid", "Isa1708"],
    14: ["Uptn", "Kiwi", "Wouh", "Brandon", "Alex", "Nour", "Machi", "Hat Kid", "Isa1708", "Pley", "Juno", "MaximilienLeGrand", "Zoé", "Barnabé"]
  };
  const Q1 = "Choisissez un joueur à enchaîner.", Q2 = "Choisissez le rôle supposé de ce joueur.";
  const params = new URLSearchParams(location.search);
  const cas = { 5: [5, 5], 9: [9, 9], 14: [14, 17] };
  let N = +(params.get("n") || 9);

  const el = (cls, parent, html) => { const e = document.createElement("div"); e.className = cls; if (html !== undefined) e.innerHTML = html; if (parent) parent.append(e); return e; };
  const long = n => (n.length > 16 ? " long" : "");
  // A thing placed by its centre; o = opacity, z = order, d = delay in ms, b = brightness.
  const put = (e, p) => {
    e.style.transform = `translate(${p.x.toFixed(1)}px, ${p.y.toFixed(1)}px) rotate(${p.r || 0}deg) scale(${p.s === undefined ? 1 : p.s})${p.f ? " rotateY(180deg)" : ""}`;
    if (p.o !== undefined) e.style.opacity = p.o;
    if (p.z !== undefined) e.style.zIndex = p.z;
    e.style.transitionDelay = (p.d || 0) + "ms";
    e.style.filter = p.b === undefined || p.b === 1 ? "" : `brightness(${p.b})`;
  };

  // ---------- the case shown ----------
  function donnees() {
    const [np, nr] = cas[N], j = JOUEURS[np], alex = j.indexOf("Alex");
    const p = j.map((n, i) => ({ n, i, moi: i === 0, chaine: i === alex, ok: i !== 0 && i !== alex }));
    return { p, r: ROLES[nr].map((k, i) => ({ k, i, n: R[k][0], f: R[k][1], t: R[k][2] || "" })), cible: j.indexOf("Machi"), role: ROLES[nr].indexOf("gloubi"), dernier: j.length };
  }
  // The night's table, as the game deals it.
  function table(D, i) {
    const n = D.p.length, haut = n <= 6 ? n : n <= 12 ? 6 : 7, bas = n - haut, pas = n > 12 ? 128 : 135;
    const l = i < haut ? 0 : 1, c = l ? i - haut : i, k = l ? bas : haut;
    return { x: 800 + (c - (k - 1) / 2) * pas, y: n <= 6 ? 430 : l ? 606 : 370 };
  }
  // Centred rows of n places.
  function rangees(n, lignes, cx, y0, px, py) {
    const out = [], base = Math.floor(n / lignes), plus = n % lignes; let y = y0;
    for (let l = 0; l < lignes; l++) { const k = base + (l < plus ? 1 : 0); for (let c = 0; c < k; c++) out.push({ x: cx + (c - (k - 1) / 2) * px, y }); y += py; }
    return out;
  }
  // The fan in the game (eventail-roles v1 A1).
  function eventail(n, cx, y, span, w, tour = 30, chute = 78) {
    const pas = Math.min(w * .98, span / Math.max(1, n - 1)), t = Math.min(tour, n * 5.4);
    return Array.from({ length: n }, (_, i) => { const u = n > 1 ? i / (n - 1) * 2 - 1 : 0; return { x: cx + u * pas * (n - 1) / 2, y: y + u * u * chute * Math.min(1, n / 8), r: u * t / 2, w, h: w * 1.39 }; });
  }
  const monte = (s, k = 1.22, haut = 108) => { const a = s.r * Math.PI / 180; return { x: s.x + Math.sin(a) * haut, y: s.y - Math.cos(a) * haut, r: s.r, s: k, z: 220, o: 1 }; };

  // ---------- pieces of the game ----------
  function decor(st, droite = true) {
    const o = { bg: el("ec-bg", st), droite: droite ? el("ec-droite", st) : null };
    o.liege = el("ec-liege", o.bg);
    return o;
  }
  function touches(st) {
    const k = el("ec-keys", st);
    k.innerHTML = [["menu", "Échap", 0, 0], ["bug", "F8", 72, 0], ["tab", "Tab", 0, 96], ["notes", "N", 0, 176], ["roles", "R", 0, 256]].map(a => `<i style="left:${a[2]}px;top:${a[3]}px"><img src="${I}k_${a[0]}.png">${a[1]}</i>`).join("") +
      `<i class="dos" style="top:336px"><img src="${I}k_left.png">Clic<br>droit</i>`;
    k.style.zIndex = 500;
    return k;
  }
  const carteJ = (st, p, w) => {
    const c = el("ec-pc" + (p.ok ? "" : " face"), st); c.style.setProperty("--w", w + "px");
    const role = p.moi ? "abyss" : "gardien";
    c.innerHTML = p.ok ? `<div class="nm${long(p.n)}">${p.n}</div>` : `<div class="nm">${p.n}</div><div class="art" style="background-image:url(${I}r_${role}.webp)"></div><div class="rl">${p.moi ? "Abyss" : "Le Gardien"}</div>${p.chaine ? '<div class="ch"></div>' : ""}`;
    return c;
  };
  const carteR = (st, r, w) => {
    const c = el("ec-rc", st, `<div class="art" style="background-image:url(${I}r_${r.k}.webp)"></div><div class="nm${long(r.n)}">${r.n}</div>`);
    c.style.setProperty("--w", w + "px"); return c;
  };
  const choix = S => S.step !== "table";
  const classes = (st, S) => { for (const k of ["table", "joueur", "role", "fin"]) st.classList.toggle(k, S.step === k); st.classList.toggle("choix", choix(S)); };
  const vise = (l, i) => l.forEach((e, k) => e.classList.toggle("vise", k === i));

  // ---------- v2 : the game's own fan (RoleFanLayout, 43 px per unit), six dressings around it ----------
  const LARG = 270, HAUT = 378;
  function eventailJeu(n, epingle) {
    const u = 43, span = (epingle ? 19 : 24) * u, c = (n - 1) / 2, pas = n > 1 ? Math.min(5 * u, span / (n - 1)) : 0, ang = n > 1 ? Math.min(8, 36 / (n - 1)) : 0;
    return Array.from({ length: n }, (_, i) => { const d = i - c, k = c > 0 ? d / c : 0; return { x: (epingle ? 680 : 800) + d * pas, y: 676 + k * k * 86, r: d * ang, w: LARG, h: HAUT }; });
  }
  function levee(s, droite) {                                            // H2 : up along its slant, 1.22, between the screen's edge and the pinned card
    const a = s.r * Math.PI / 180, large = 1.22 * (LARG * Math.abs(Math.cos(a)) + HAUT * Math.abs(Math.sin(a))) / 2;
    return { x: Math.max(16 + large, Math.min(droite - 16 - large, s.x + Math.sin(a) * 172)), y: s.y - Math.cos(a) * 172, r: s.r, s: 1.22, z: 220, o: 1, w: LARG * 1.22, h: HAUT * 1.22 };
  }
  const CIBLE = { x: 1412, y: 450, w: 202 };
  const interieur = (n, k, logo, dos) => `<div class="in">${dos ? '<div class="art dosj"></div>' : `<div class="art" style="background-image:url(${I}r_${k}.webp)"></div>`}<div class="cad"></div><div class="nm${long(n)}">${n}</div><div class="tr">${logo ? `<img src="${I}logo_${logo}.webp">` : ""}<span>${n}</span></div><div class="ref"></div></div>`;
  const chat = i => [1, 6, 0, 2, 3, 7, 4, 5][i % 8];

  function scene(st, D, o) {
    const g = decor(st), F = o.forme, ok = D.p.filter(p => p.ok), m = D.r.length, evj = o.joueurs === "eventail";
    const fond = el("lay fond" + F, st), wt = 122;
    const pj = D.p.map(p => { const c = carteJ(st, p, wt); if (F === "E4" || F === "E6") { c.classList.add("hab"); el("cad", c); } return c; });
    // players as a fan (J2): their own big cards, the table's ones fade
    const sj = evj ? eventailJeu(ok.length, false) : null, kj = evj ? ok.map(p => el("k kj", st, interieur(p.n, "", "", true))) : [];
    const cible = D.p.map(p => { if (!p.ok) return null; const c = carteJ(st, p, CIBLE.w); c.classList.add("cible"); if (F === "E4" || F === "E6") { c.classList.add("hab"); el("cad", c); } return c; });
    const kr = D.r.map(r => el("k", st, interieur(r.n, r.k, r.f))), sr = eventailJeu(m, true);
    kr.forEach((e, i) => { const c = (window.COULEURS || {})[D.r[i].k] || [255, 200, 120]; e.style.setProperty("--c", c.join(",")); });
    const dessus = el("lay dessus" + F, st), titre = el("titre2", st), sp = D.p.map((p, i) => p.ok && { ...table(D, i), w: wt, h: wt * 1.39 });
    if (evj) ok.forEach((p, k) => { sp[p.i] = sj[k]; });

    // what each dressing adds
    let nuit, art, tapis, ecrit = q => { titre.textContent = q; };
    if (F === "E1") { nuit = el("nuit", fond); el("cone", fond); for (let i = 0; i < 16; i++) { const p = el("grain", dessus); p.style.left = 300 + (i * 173) % 900 + "px"; p.style.top = 190 + (i * 97) % 620 + "px"; p.style.animationDelay = -i * .9 + "s"; } }
    if (F === "E2") { el("noir2", fond); el("foyer", fond); for (let i = 0; i < 18; i++) { const p = el("braise2", dessus); p.style.left = 240 + (i * 211) % 900 + "px"; p.style.animationDelay = -i * .47 + "s"; p.style.animationDuration = 3.6 + (i * 7 % 5) * .5 + "s"; } }
    if (F === "E3") { art = {}; el("noir2", fond); D.r.forEach(r => { const e = el("uni", fond); e.style.backgroundImage = `url(${I}u_${r.k}.webp)`; art["r" + r.i] = e; }); ok.forEach((p, k) => { const e = el("uni chatu", fond); e.style.backgroundImage = `url(${I}chat${chat(k)}_lit.webp)`; art["j" + p.i] = e; }); el("teinte", dessus); }
    if (F === "E4") el("noir2", fond);
    if (F === "E5") {
      el("noir2", fond); tapis = el("lune", fond); el("feutre", tapis);
      const u = st.dataset.uid;
      tapis.insertAdjacentHTML("beforeend", `<svg viewBox="0 0 1600 900" width="1600" height="900" fill="none" stroke="#d3a24c" stroke-linecap="round"><g style="filter:drop-shadow(0 2px 1px rgba(20,2,2,.9))"><ellipse cx="760" cy="1010" rx="1172" ry="844" stroke-width="4" stroke-dasharray="9 3"/><ellipse cx="760" cy="1010" rx="1154" ry="826" stroke-width="2" stroke-dasharray="6 3" stroke="#a87a30"/></g></svg>`);
      const f = el("fente2", fond); f.style.left = CIBLE.x + "px"; f.style.top = CIBLE.y + "px";
      ecrit = q => { const d = q === Q1 && !evj ? "M330 244Q800 182 1270 244" : "M190 330Q680 100 1170 330"; titre.innerHTML = `<svg viewBox="0 0 1600 900" width="1600" height="900"><defs><pattern id="${u}or" width="6" height="6" patternUnits="userSpaceOnUse" patternTransform="rotate(18)"><rect width="6" height="6" fill="#dcae55"/><rect width="2.6" height="6" fill="#f7dc96"/><rect x="4.6" width="1.4" height="6" fill="#9b6a22"/></pattern></defs><path id="${u}arc" d="${d}" fill="none"/><text text-anchor="middle" fill="url(#${u}or)"><textPath href="#${u}arc" startOffset="50%">${q}</textPath></text></svg>`; };
    }
    if (F === "E6") {
      el("noir2", fond);
      ecrit = q => { const l = q.length > 35 ? 430 : 360, a = 800 - l, b = 800 + l; titre.innerHTML = `<svg viewBox="0 0 1600 300" width="1600" height="300"><defs><pattern id="${st.dataset.uid}pap" width="1600" height="900" patternUnits="userSpaceOnUse"><image href="../common/parchment.webp" x="-200" y="-300" width="2000" height="1100" preserveAspectRatio="none"/></pattern><path id="${st.dataset.uid}ban" d="M${a} 118Q800 62 ${b} 118" fill="none"/></defs><g style="filter:drop-shadow(0 9px 10px rgba(0,0,0,.65))"><path fill="url(#${st.dataset.uid}pap)" d="M${a + 6} 88L${a - 74} 116L${a - 46} 144L${a - 70} 186L${a + 40} 148ZM${b - 6} 88L${b + 74} 116L${b + 46} 144L${b + 70} 186L${b - 40} 148Z"/><path fill="#4a270c" fill-opacity=".55" d="M${a + 6} 88L${a - 74} 116L${a - 46} 144L${a - 70} 186L${a + 40} 148ZM${b - 6} 88L${b + 74} 116L${b + 46} 144L${b + 70} 186L${b - 40} 148Z"/><path fill="url(#${st.dataset.uid}pap)" stroke="#5b3c1c" stroke-width="2" d="M${a} 76Q800 20 ${b} 76L${b} 150Q800 94 ${a} 150Z"/></g><text text-anchor="middle"><textPath href="#${st.dataset.uid}ban" startOffset="50%">${q}</textPath></text></svg>`; };
    }
    let dit = "";
    return {
      sp, sr, leve: (S, i) => S.step === "role" ? levee(sr[i], CIBLE.x - 101) : evj && sj[ok.indexOf(D.p[i])] ? levee(sj[ok.indexOf(D.p[i])], 1600) : null,
      paint(S) {
        const on = choix(S), role = S.step === "role" || S.step === "fin", libre = S.step === "joueur" && S.hp < 0 || S.step === "role" && S.hr < 0;
        const q = role ? Q2 : Q1; if (q !== dit) { dit = q; ecrit(q); } titre.classList.toggle("la", S.step === "joueur" || S.step === "role");
        titre.classList.toggle("pas1", !role && !evj);
        g.droite.style.opacity = on ? 0 : 1;
        const flou = { E1: "", E2: "brightness(.42)", E3: "brightness(.34) saturate(.7)", E4: "brightness(.34) saturate(.75)", E5: "brightness(.3)", E6: "brightness(.46) saturate(.8)" }[F]; g.bg.style.filter = on ? flou : "";
        // where the light looks
        const vj = S.step === "joueur" && S.hp >= 0 ? (evj ? levee(sj[ok.indexOf(D.p[S.hp])], 1600) : sp[S.hp]) : null, vr = S.step === "role" && S.hr >= 0 ? levee(sr[S.hr], CIBLE.x - 101) : null, v = vj || vr;
        const L = S.step === "fin" ? { x: CIBLE.x, y: CIBLE.y, r: 520 } : v ? { x: v.x, y: v.y, r: vr || evj ? 700 : 440 } : role || evj ? { x: role ? 680 : 800, y: 640, r: 1000 } : { x: 800, y: 480, r: 780 };
        st.style.setProperty("--lx", L.x + "px"); st.style.setProperty("--ly", L.y + "px"); st.style.setProperty("--lr", L.r + "px");
        st.classList.toggle("flash", F === "E1" && S.step === "fin");
        const lum = (x, y, a, b) => F === "E1" && v ? Math.max(a, b - Math.hypot(x - L.x, y - L.y) / L.r * (b - a) * 1.25) : null;
        if (art) { const k = S.step === "joueur" && S.hp >= 0 ? "j" + S.hp : role && (S.hr >= 0 || S.tr >= 0) ? "r" + (S.step === "fin" ? S.tr : S.hr) : ""; Object.entries(art).forEach(([n, e]) => e.classList.toggle("on", n === k)); const c = role && k ? (window.COULEURS || {})[D.r[+k.slice(1)].k] : null; st.style.setProperty("--c", (c || [255, 190, 120]).join(",")); }
        const vifs = { E1: 1.35, E2: 1.25, E3: 1.4, E4: 1.5, E5: 1.45, E6: 1 }[F], haut = { E1: 1.9, E2: 2, E3: 1.9, E4: 1.9, E5: 2, E6: 1.06 }[F];
        pj.forEach((c, i) => {
          const p = D.p[i], t = table(D, i), h = S.hp === i && S.step === "joueur";
          if (!on) put(c, { ...t, o: 1, z: 10 });
          else if (S.step === "joueur" && !evj) put(c, { x: t.x, y: t.y - (h ? 10 : 0), s: h ? 1.2 : 1, z: h ? 60 : 20, o: p.ok ? 1 : F === "E5" ? 0 : .9, b: p.ok ? (h ? haut : lum(t.x, t.y, .8, 1.9) || (S.hp >= 0 ? vifs * .86 : vifs)) : .34 });
          else put(c, { ...t, o: i === S.tp || evj && S.step === "joueur" && p.ok ? 0 : F === "E5" ? 0 : F === "E3" ? .06 : .16, z: 5, b: .5 });
          c.classList.toggle("vise", h);
        });
        kj.forEach((c, k) => {
          const i = ok[k].i, s = sj[k], h = S.hp === i && S.step === "joueur";
          if (S.step === "joueur") put(c, h ? { ...levee(s, 1600), b: haut * .82 } : { ...s, s: 1, o: 1, z: 100 + k, b: (S.hp >= 0 ? vifs * .8 : vifs) * .95, d: libre ? Math.abs(k - (ok.length - 1) / 2) * 34 : 0 });
          else put(c, { x: 800, y: 1180, r: 0, s: .9, o: 0, z: 100 + k });
          c.classList.toggle("vise", h);
        });
        cible.forEach((c, i) => { if (!c) return; const t = evj ? levee(sj[ok.indexOf(D.p[i])], 1600) : table(D, i), moi = role && i === S.tp; put(c, moi ? { x: CIBLE.x, y: CIBLE.y, s: 1, o: 1, z: 60, b: F === "E6" ? 1 : 1.65 } : { x: t.x, y: t.y, s: evj ? 1.5 : wt / CIBLE.w, o: 0, z: 2 }); });
        kr.forEach((c, i) => {
          const s = sr[i], h = S.hr === i && S.step === "role", pris = S.step === "fin" && i === S.tr;
          if (S.step === "role") put(c, h ? { ...levee(s, CIBLE.x - 101), b: F === "E2" ? 1.12 : 1.08 } : { ...s, s: 1, o: 1, z: 100 + i, b: S.hr >= 0 ? (lum(s.x, s.y, .4, 1) || { E2: .62, E3: .5, E4: .68, E5: .72, E6: .9 }[F]) : { E1: .92, E2: .84, E3: .9, E4: .92, E5: .95, E6: 1 }[F], d: libre ? 60 + Math.abs(i - (m - 1) / 2) * 30 : 0 });
          else if (pris) put(c, { x: CIBLE.x + 4, y: CIBLE.y + 26, r: -4, s: .74, z: 240, o: 1, b: 1.12, d: F === "E2" ? 260 : 0 });
          else if (S.step === "fin" && F === "E2") put(c, { ...s, s: 1, o: 1, z: 100 + i, b: .8 });
          else if (S.step === "fin") put(c, { x: 680, y: 1190, r: 0, s: .92, o: 0, z: 100 + i, d: Math.abs(i - S.tr) * 24 });
          else put(c, { x: 680, y: 1190, r: 0, s: .92, o: 0, z: 100 + i });
          c.classList.toggle("vise", h || pris); c.classList.toggle("feu", F === "E2" && S.step === "fin" && !pris); c.querySelector(".in").style.animationDelay = Math.abs(i - S.tr) * 45 + "ms";
        });
      }
    };
  }
  const V = new Proxy({}, { get: () => (st, D) => scene(st, D, { forme: st.dataset.forme, joueurs: st.dataset.joueurs || "table" }) });

  // ---------- engine ----------
  const cadres = [];
  function monteCadre(st) {
    const D = donnees(), v = st.dataset.v; st.textContent = ""; st.className = "stage ec-s " + st.dataset.forme + " " + (st.dataset.noms || "N0"); st.dataset.uid = "u" + v + (st.dataset.n || "");
    const o = V[v](st, D); touches(st);
    const patte = document.createElement("img"); patte.src = I + "patte.webp"; patte.className = "ec-patte"; st.append(patte);
    const c = { st, D, o, patte, S: { step: "table", hp: -1, hr: -1, tp: -1, tr: -1 } };
    st.cadre = c; st.classList.add("net"); rend(c, etat(D, 0)); void st.offsetWidth; requestAnimationFrame(() => requestAnimationFrame(() => st.classList.remove("net")));   // first state in place, nothing flies in
    return c;
  }
  function rend(c, S) {
    if (JSON.stringify(S) === JSON.stringify(c.S) && c.vu) return; c.vu = true; c.S = S; classes(c.st, S); c.o.paint(S);
    if (!c.main) { const s = S.step === "joueur" ? c.o.sp[S.hp] : S.step === "role" ? c.o.sr[S.hr] : null; c.patte.style.opacity = s ? 1 : 0; if (s) c.patte.style.transform = `translate(${s.x + 6}px, ${s.y + 26}px)`; }
  }
  // The scenario: [ms, state]
  function scenario(D) {
    const b = { hp: -1, hr: -1, tp: -1, tr: -1 }, c = D.cible, r = D.role, a = D.p.findIndex(p => p.n === "Wouh"), a2 = D.p.findIndex(p => p.n === "Brandon");
    return [[0, { ...b, step: "table" }], [1100, { ...b, step: "joueur" }], [2700, { ...b, step: "joueur", hp: a }], [3500, { ...b, step: "joueur", hp: a2 }], [4300, { ...b, step: "joueur", hp: c }],
      [5700, { ...b, step: "role", tp: c }], [7500, { ...b, step: "role", tp: c, hr: Math.max(0, r - 3) }], [8300, { ...b, step: "role", tp: c, hr: r - 1 }], [9100, { ...b, step: "role", tp: c, hr: r }], [10900, { ...b, step: "fin", tp: c, tr: r }], [13000, { ...b, step: "table", retour: true }]];
  }
  const FIN = 13900;
  const MOMENTS = [["La table", 0], ["Choisir un joueur", 1100], ["Viser", 4300], ["Choisir son rôle", 5700], ["Viser", 9100], ["Choisi", 10900]];
  const etat = (D, t) => { let S = null; for (const [q, s] of scenario(D)) if (t >= q) S = s; return S; };
  let boucle = true, t0 = performance.now(), fige = 0;

  function tour(now) {
    const t = boucle ? (now - t0) % FIN : fige;
    for (const c of cadres) { if (!c.visible) continue; if (c.main) { if (boucle && now - c.main > 5000) { c.main = 0; c.st.classList.remove("main"); } else continue; } rend(c, etat(c.D, c.st.dataset.depart === 'role' && t < 5700 && t >= 1100 ? 5700 : t)); }
    requestAnimationFrame(tour);
  }
  const touche = (slots, x, y, garde, haut) => {
    if (garde >= 0 && haut && dans(haut, x, y) && !slots.some(q => q && dans(q, x, y))) return garde;   // gone up onto the risen card: it keeps the mouse
    if (garde >= 0 && slots[garde]) { const s = slots[garde]; if (Math.abs(x - s.x) < s.w * .5 && Math.abs(y - s.y) < s.h * .5 && !slots.some((q, i) => q && i > garde && dans(q, x, y))) return garde; }
    for (let i = slots.length - 1; i >= 0; i--) if (slots[i] && dans(slots[i], x, y)) return i;
    return -1;
  };
  const dans = (s, x, y) => { const a = -(s.r || 0) * Math.PI / 180, dx = x - s.x, dy = y - s.y, u = dx * Math.cos(a) - dy * Math.sin(a), w = dx * Math.sin(a) + dy * Math.cos(a); return Math.abs(u) <= s.w / 2 && Math.abs(w) <= s.h / 2; };
  function souris(c) {
    const st = c.st, lieu = e => { const r = st.getBoundingClientRect(), k = 1600 / r.width; return [(e.clientX - r.left) * k, (e.clientY - r.top) * k]; };
    const bouge = e => {
      const c = st.cadre, [x, y] = lieu(e); c.main = performance.now(); st.classList.add("main");
      const S = { ...c.S };
      if (S.step === "table" || S.step === "fin") { if (S.step === "table") Object.assign(S, { step: "joueur", hp: -1, hr: -1, tp: -1, tr: -1 }); }
      else if (S.step === "joueur") S.hp = touche(c.o.sp, x, y, S.hp, S.hp >= 0 && c.o.leve(S, S.hp)); else S.hr = touche(c.o.sr, x, y, S.hr, S.hr >= 0 && c.o.leve(S, S.hr));
      const k = st.querySelector('.k.vise .in'), h = S.step === 'role' && S.hr >= 0 ? c.o.leve(S, S.hr) : null; if (k && h) { k.style.setProperty('--mx', ((x - h.x) / h.w).toFixed(3)); k.style.setProperty('--my', ((y - h.y) / h.h).toFixed(3)); }
      delete S.retour; rend(c, S); c.patte.style.opacity = 1; c.patte.style.transform = `translate(${x - 14}px, ${y - 8}px)`;
    };
    st.addEventListener("pointermove", bouge);
    st.addEventListener("pointerdown", bouge);
    st.addEventListener("click", e => {
      const c = st.cadre; bouge(e); const S = { ...c.S };
      if (S.step === "joueur" && S.hp >= 0) Object.assign(S, { step: "role", tp: S.hp, hp: -1, hr: -1 });
      else if (S.step === "role" && S.hr >= 0) { Object.assign(S, { step: "fin", tr: S.hr, hr: -1 }); clearTimeout(c.apres); c.apres = setTimeout(() => { if (c.S.step === "fin") { rend(c, { step: "table", hp: -1, hr: -1, tp: -1, tr: -1, retour: true }); } }, 2100); }
      else return; rend(c, S);
    });
    st.addEventListener("contextmenu", e => { e.preventDefault(); const c = st.cadre, S = { ...c.S }; c.main = performance.now(); if (S.step === "role") Object.assign(S, { step: "joueur", tp: -1, hr: -1, hp: -1 }); else if (S.step === "joueur") Object.assign(S, { step: "table", hp: -1, retour: true }); rend(c, S); });
    st.addEventListener("pointerleave", () => { st.cadre.patte.style.opacity = 0; });
  }

  document.querySelectorAll("[data-v]").forEach((st, i) => { st.dataset.n = i; const c = monteCadre(st); cadres.push(c); souris(c); });
  const vus = new IntersectionObserver(l => l.forEach(x => { const c = cadres.find(k => k.st.parentElement === x.target); if (c) { c.visible = x.isIntersecting; } }), { rootMargin: "80px" });
  cadres.forEach(c => vus.observe(c.st.parentElement));

  // The sections drawn in the dressing he chose (mock.js says which).
  addEventListener("mockforme", e => {
    e.detail.section.querySelectorAll("[data-v]").forEach(st => { if (st.dataset.forme === e.detail.forme) return; st.dataset.forme = e.detail.forme; const i = cadres.indexOf(st.cadre), vu = st.cadre.visible; cadres[i] = monteCadre(st); cadres[i].visible = vu; });
  });

  const bar = document.getElementById("ec-bar");
  if (bar) {
    bar.innerHTML = "<b>Moment</b>" + MOMENTS.map((m, i) => `<button data-m="${m[1]}">${m[0]}</button>`).join("") + '<button data-m="loop" class="on">▶ En boucle</button><b>Partie</b>' + [[5, "5 joueurs"], [9, "9 joueurs"], [14, "14 joueurs, 17 rôles"]].map(a => `<button data-n="${a[0]}"${a[0] === N ? ' class="on"' : ""}>${a[1]}</button>`).join("");
    bar.addEventListener("click", e => {
      const b = e.target.closest("button"); if (!b) return;
      if (b.dataset.m) { boucle = b.dataset.m === "loop"; fige = boucle ? 0 : +b.dataset.m; t0 = performance.now(); cadres.forEach(c => { c.main = 0; c.st.classList.remove("main"); }); bar.querySelectorAll("[data-m]").forEach(x => x.classList.toggle("on", x === b)); }
      else { N = +b.dataset.n; bar.querySelectorAll("[data-n]").forEach(x => x.classList.toggle("on", x === b)); cadres.forEach((c, i) => { const v = c.visible; cadres[i] = monteCadre(c.st); cadres[i].visible = v; }); t0 = performance.now(); }
    });
  }
  // ?at=<ms> : every frame frozen there, for the captures. The states before it are played so that nothing jumps.
  if (params.has("at")) {
    boucle = false; fige = 0; const but = +params.get("at");
    vus.disconnect(); cadres.forEach(c => { c.st.dataset.fige = "1"; });   // no transition: the still is the arrived state
    document.body.classList.add("ec-fixe");
    const la = () => cadres.forEach(c => { c.visible = c.st.getClientRects().length > 0; }); la(); setTimeout(la, 50);
    if (bar) bar.querySelectorAll("[data-m]").forEach(x => x.classList.toggle("on", +x.dataset.m === but));
    setTimeout(() => { fige = but >= 5700 ? 4300 : 0; }, 60); setTimeout(() => { fige = but; }, 500);
  }
  requestAnimationFrame(tour);
})();
