// Écrans de choix v1 : huit directions jouées par le même scénario. Chaque variante dessine un état {step, hp, hr, tp, tr} ; le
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

  // ---------- the eight directions ----------
  const V = {
    A(st, D) {
      const g = decor(st), halo = el("halo", st), big = D.p.length > 12, wj = 128;
      const pj = D.p.map(p => carteJ(st, p, wj)), wr = 218, pr = D.r.map(r => carteR(st, r, wr));
      const bande = el("bande", st, "<span></span>"), mot = bande.firstChild;
      const lieu = i => { const t = table(D, i); return big ? { x: 800 + (t.x - 800) * 1.14, y: t.y === 370 ? 368 : 626 } : { x: 800 + (t.x - 800) * 1.27, y: D.p.length <= 6 ? 440 : t.y === 370 ? 350 : 622 }; };
      const k = big ? 1.08 : 1.24;
      const sr = eventail(D.r.length, 640, 752, 830, wr);
      return {
        sp: D.p.map((p, i) => p.ok && { ...lieu(i), w: wj * k, h: wj * k * 1.39 }), sr,
        paint(S) {
          g.bg.style.filter = choix(S) ? "blur(2.5px) brightness(.42) saturate(.85)" : ""; g.droite.style.opacity = choix(S) ? .12 : 1;
          mot.textContent = S.step === "joueur" || S.step === "table" ? Q1 : Q2;
          halo.style.opacity = S.step === "role" || S.step === "fin" ? 1 : 0;
          pj.forEach((c, i) => {
            const p = D.p[i], t = table(D, i), v = S.hp === i;
            if (S.step === "table") put(c, { ...t, s: .96, o: 1, z: 10 });
            else if (S.step === "joueur") p.ok ? put(c, { x: lieu(i).x, y: lieu(i).y - (v ? 14 : 0), s: v ? k * 1.12 : k, o: 1, z: v ? 60 : 30, b: v ? 1.9 : S.hp >= 0 ? 1.12 : 1.4, d: i * 14 }) : put(c, { ...t, s: .96, o: .22, z: 5, b: .5 });
            else if (i === S.tp) put(c, { x: 1420, y: 430, s: 1.85, o: 1, z: 40, b: 1.8 });
            else put(c, { ...t, s: .96, o: .16, z: 5, b: .5 });
            c.classList.toggle("vise", v && S.step === "joueur");
          });
          pr.forEach((c, i) => {
            const s = sr[i];
            if (S.step === "role") put(c, S.hr === i ? { ...monte(s), b: 1.12 } : { ...s, s: 1, z: 100 + i, o: 1, b: S.hr >= 0 ? .74 : .92, d: i * 22 });
            else if (S.step === "fin" && i === S.tr) put(c, { x: 1420, y: 452, r: -5, s: 1.02, z: 240, o: 1, b: 1.15 });
            else put(c, { x: 640, y: 1130, r: 0, s: .9, z: 100 + i, o: 0 });
          });
          vise(pr, S.step === "role" ? S.hr : -1);
        }
      };
    },

    B(st, D) {
      const g = decor(st); el("nuit", st);
      const q1 = el("craie", st, Q1), q2 = el("craie", st, "Choisissez le rôle<br>supposé de ce joueur."); q1.style.top = "716px"; q2.style.top = "300px"; q2.style.lineHeight = "1.12";
      const wj = 118, pj = D.p.map(p => carteJ(st, p, wj)), wr = 176, pr = D.r.map(r => carteR(st, r, wr));
      el("cone", st); for (let i = 0; i < 16; i++) { const p = el("grain", st); p.style.left = 420 + (i * 173) % 780 + "px"; p.style.top = 190 + (i * 97) % 520 + "px"; p.style.animationDelay = -i * .9 + "s"; }
      const n = D.r.length, etal = Math.min(156, 128 * n / 3), rx = 520, ry = 330;
      const sr = D.r.map((_, i) => { const a = (n > 1 ? i / (n - 1) - .5 : 0) * etal * Math.PI / 180; return { x: 800 + Math.sin(a) * rx, y: 296 + Math.cos(a) * ry, r: -a * 180 / Math.PI * .62, w: wr, h: wr * 1.39 }; });
      const but = { x: 800, y: 168 };
      return {
        sp: D.p.map((p, i) => p.ok && { ...table(D, i), w: wj, h: wj * 1.39 }), sr,
        paint(S) {
          let lx = 800, ly = 440, lr = 980;
          if (S.step === "joueur") { if (S.hp >= 0) { const t = table(D, S.hp); lx = t.x; ly = t.y; lr = 430; } else { lx = 800; ly = 480; lr = 760; } }
          if (S.step === "role") { if (S.hr >= 0) { lx = sr[S.hr].x; ly = sr[S.hr].y - 40; lr = 470; } else { lx = 800; ly = 420; lr = 820; } }
          if (S.step === "fin") { lx = but.x; ly = but.y + 40; lr = 380; }
          st.style.setProperty("--lx", lx + "px"); st.style.setProperty("--ly", ly + "px"); st.style.setProperty("--lr", lr + "px");
          st.classList.toggle("flash", S.step === "fin");
          g.droite.style.opacity = choix(S) ? 0 : 1; q1.style.opacity = S.step === "joueur" ? .92 : 0; q2.style.opacity = S.step === "role" ? .92 : 0;
          const lum = (x, y) => { const d = Math.hypot(x - lx, y - ly); return Math.max(.62, 2.1 - d / lr * 1.9); };
          pj.forEach((c, i) => {
            const p = D.p[i], t = table(D, i), v = S.hp === i;
            if (S.step === "table") put(c, { ...t, o: 1, z: 10 });
            else if (S.step === "joueur") put(c, { x: t.x, y: t.y - (v ? 6 : 0), s: v ? 1.17 : 1, o: 1, z: v ? 60 : 20, b: p.ok ? lum(t.x, t.y) : .3 });
            else if (i === S.tp) put(c, { ...but, s: 1.28, o: 1, z: 40, b: 1.55 });
            else put(c, { ...t, o: S.step === "role" ? 0 : .0, z: 5, b: .2 });
          });
          pr.forEach((c, i) => {
            const s = sr[i], v = S.hr === i;
            if (S.step === "role") put(c, v ? { x: s.x + (but.x - s.x) * .09, y: s.y - 44, r: s.r * .5, s: 1.3, z: 220, b: 1.22, o: 1 } : { ...s, s: 1, z: 100 + i, o: 1, b: S.hr >= 0 ? Math.min(1, lum(s.x, s.y) * .62) : .86, d: Math.abs(i - (n - 1) / 2) * 34 });
            else if (S.step === "fin" && i === S.tr) put(c, { x: but.x + 8, y: but.y + 22, r: 4, s: .92, z: 230, b: 1.25, o: 1 });
            else put(c, { x: 800, y: 1060, r: 0, s: .9, z: 100 + i, o: 0 });
          });
        }
      };
    },

    C(st, D) {
      const g = decor(st), wj = 118, pj = D.p.map(p => carteJ(st, p, wj));
      el("mur", st); const note = el("note", st, "<span></span>");
      const NS = "http://www.w3.org/2000/svg", svg = document.createElementNS(NS, "svg"); st.append(svg);
      svg.innerHTML = '<g fill="none" stroke-linecap="round"><path stroke="#1a0503" stroke-opacity=".45" stroke-width="7" transform="translate(5 10)"/><path stroke="#8e0f12" stroke-width="7"/><path stroke="#d9322c" stroke-width="4.4"/><path stroke="#ff8d7a" stroke-width="2" stroke-dasharray="3 7"/></g>';
      const fils = [...svg.querySelectorAll("path")];
      const n = D.r.length, lignes = n > 10 ? 3 : 2, w = n > 10 ? 138 : n > 6 ? 188 : 214;
      const rg = rangees(n, lignes, 1000, n > 10 ? 178 : n > 6 ? 246 : 250, n > 10 ? 166 : n > 6 ? 216 : 262, n > 10 ? 268 : 390);
      const tord = i => ((i * 37) % 9 - 4) * .9;
      const ph = D.r.map((r, i) => { const e = el("photo", st, `<div class="art" style="background-image:url(${I}r_${r.k}.webp)"></div><div class="nm${r.n.length > 20 ? " tres" : long(r.n)}">${r.n}</div>`); e.style.setProperty("--w", w + "px"); return e; });
      const pinsJ = D.p.map(p => p.ok ? el("pin", st) : null), pinsR = D.r.map(() => el("pin", st)), pinC = el("pin", st);
      const but = { x: 232, y: 560 }, tete = s => ({ x: s.x, y: s.y - s.h / 2 - 3 });
      const sr = rg.map((s, i) => ({ ...s, r: tord(i), w, h: w * 1.42 })), sp = D.p.map((p, i) => p.ok && { ...table(D, i), w: wj, h: wj * 1.39 });
      const main = { x: 800, y: 912 };
      let fil = { a: { ...main }, b: { ...main }, mou: 60 }, anim = 0;
      const trace = f => { const mx = (f.a.x + f.b.x) / 2, my = (f.a.y + f.b.y) / 2 + f.mou; const d = `M${f.a.x} ${f.a.y} Q${mx} ${my} ${f.b.x} ${f.b.y}`; fils.forEach(p => p.setAttribute("d", d)); };
      const vers = (a, b, mou, ms = 420) => {
        const de = JSON.parse(JSON.stringify(fil)), t0 = performance.now(); cancelAnimationFrame(anim);
        const pas = t => { const u = Math.min(1, (t - t0) / ms), e = 1 - Math.pow(1 - u, 3), m = (x, y) => x + (y - x) * e;
          fil = { a: { x: m(de.a.x, a.x), y: m(de.a.y, a.y) }, b: { x: m(de.b.x, b.x), y: m(de.b.y, b.y) }, mou: m(de.mou, mou) + Math.sin(u * 13) * 16 * (1 - u) }; trace(fil); if (u < 1) anim = requestAnimationFrame(pas); };
        if (document.hidden || st.dataset.fige) { fil = { a, b, mou }; trace(fil); } else anim = requestAnimationFrame(pas);
      };
      return {
        sp, sr,
        paint(S) {
          const mur = S.step === "role" || S.step === "fin";
          g.bg.style.filter = S.step === "joueur" ? "brightness(.72)" : ""; g.bg.style.transform = mur ? "translateY(34%) scale(1.12)" : ""; g.droite.style.opacity = choix(S) ? 0 : 1;
          note.firstChild.textContent = mur ? Q2 : Q1; note.firstChild.style.fontSize = "";
          pj.forEach((c, i) => {
            const p = D.p[i], t = table(D, i), v = S.hp === i;
            if (S.step === "table") put(c, { ...t, o: 1, z: 10 });
            else if (S.step === "joueur") put(c, { x: t.x, y: t.y - (v ? 5 : 0), r: v ? -2.2 : 0, s: v ? 1.13 : 1, o: 1, z: v ? 60 : 12, b: p.ok ? (v ? 1.9 : 1.45) : .42 });
            else if (i === S.tp) put(c, { ...but, r: -2.5, s: 1.72, o: 1, z: 50, b: 1.75 });
            else put(c, { x: t.x, y: t.y + 560, o: 0, z: 5 });
          });
          pinsJ.forEach((e, i) => { if (!e) return; const s = tete(sp[i]); put(e, { x: s.x, y: s.y - (S.hp === i ? 8 : 0), s: S.step === "joueur" ? 1 : 0, o: S.step === "joueur" ? 1 : 0, d: S.step === "joueur" ? i * 26 : 0 }); });
          put(pinC, { x: but.x, y: but.y - 146, s: mur ? 1.15 : 0, o: mur ? 1 : 0, d: mur ? 420 : 0 });
          ph.forEach((e, i) => {
            const s = sr[i], v = S.hr === i && S.step === "role", pris = S.step === "fin" && i === S.tr;
            if (mur) put(e, { x: s.x, y: s.y - (v || pris ? 4 : 0), r: v || pris ? s.r * .3 : s.r, s: v || pris ? 1.17 : 1, o: 1, z: v || pris ? 70 : 40 + i, b: S.step === "fin" ? (pris ? 1.1 : .42) : S.hr >= 0 ? (v ? 1.08 : .74) : .9, d: S.step === "role" && S.hr < 0 ? 260 + i * 34 : 0 });
            else put(e, { x: s.x, y: s.y - 930, r: s.r, o: 1, z: 40 });
          });
          pinsR.forEach((e, i) => { const s = sr[i], v = (S.hr === i && S.step === "role") || (S.step === "fin" && i === S.tr); put(e, { x: s.x + (v ? 0 : Math.sin(s.r * .017) * s.h / 2), y: s.y - s.h / 2 * (v ? 1.17 : 1) + 2, s: mur ? 1 : 0, o: mur ? 1 : 0, d: S.step === "role" && S.hr < 0 ? 420 + i * 34 : 0 }); });
          svg.style.opacity = S.step === "table" ? 0 : 1; svg.style.transition = "opacity .25s";
          if (S.step === "table") vers(main, main, 0, 1);
          else if (S.step === "joueur") { if (S.hp >= 0) { const s = tete(sp[S.hp]); vers(main, { x: s.x, y: s.y - 8 }, 44); } else vers(main, { x: 800, y: 770 }, 6); }
          else { const a = { x: but.x, y: but.y - 146 }, i = S.step === "fin" ? S.tr : S.hr; if (i >= 0) { const s = sr[i]; vers(a, { x: s.x, y: s.y - s.h / 2 * 1.17 + 2 }, S.step === "fin" ? 0 : 96); } else vers(a, { x: a.x + 190, y: a.y + 40 }, 90, 700); }
        }
      };
    },

    D(st, D) {
      const g = decor(st), wj = 118, pj = D.p.map(p => carteJ(st, p, wj));
      const L = el("livre", st); el("cuir", L);
      const pg = el("page pg", L), pd = el("page pd", L); el("page tourne", L);
      const g1 = el("vue", pg), g2 = el("vue", pg), d1 = el("vue", pd), d2 = el("vue", pd);
      g1.innerHTML = `<h4>${Q1}</h4><div class="trait"></div>`; g2.innerHTML = `<h4>${Q2}</h4><div class="trait"></div>`;
      const n = D.p.length - 1, deux = n > 8, pas = deux ? 66 : Math.min(74, 500 / n), libre = D.p.filter(p => !p.moi);
      const li = {}, sp = D.p.map(() => null);
      libre.forEach((p, k) => {
        const col = deux ? k % 2 : 0, row = deux ? Math.floor(k / 2) : k, e = el("li" + (p.ok ? "" : " non"), g1, p.n);
        const x = deux ? 62 + col * 262 : 206, y = 186 + row * pas; e.style.left = x + "px"; e.style.top = y + "px"; if (p.n.length > 14) e.style.fontSize = "33px";
        li[p.i] = e; if (p.ok) sp[p.i] = { x: 210 + x + 60, y: 86 + y + 20, w: deux ? 250 : 380, h: pas };
      });
      const grande = D.p.map(p => { if (!p.ok) return null; const c = carteJ(d1, p, 300); c.classList.add("pc-coin"); return c; });
      const nr = D.r.length, cols = nr > 9 ? 5 : 3, w = nr > 9 ? 84 : 128, px = nr > 9 ? 103 : 168, py = nr > 9 ? 142 : 192, sr = [];
      const gr = D.r.map((r, i) => {
        const c = i % cols, l = Math.floor(i / cols), x = 294 + (c - (cols - 1) / 2) * px, y = (nr > 9 ? 170 : 166) + l * py;
        const e = el("grav", g2); e.style.cssText = `--w:${w}px;left:${x - w / 2}px;top:${y}px;background-image:url(${I}r_${r.k}.webp)`;
        const t = el("gn", g2, r.n.split(",")[0].replace(/^(La Chasseuse).*/, "$1")); t.style.cssText = `--w:${w}px;left:${x - w / 2}px;top:${y + w * 1.2 + 11}px;${nr > 9 ? "font-size:14px" : ""}`;
        sr.push({ x: 210 + x, y: 86 + y + w * .6 + 8, w: px - 6, h: py - 8 }); return e;
      });
      const est = el("est", d2), pl = el("planche", d2), nom = el("pn", d2), txt = el("pt", d2), encre = el("encre", d2, '<svg viewBox="0 0 588 120" width="588" height="120" fill="none" stroke="#8d1a12" stroke-width="5" stroke-linecap="round"><path pathLength="1" d="M418 30C360 8 214 6 164 34C118 62 176 100 296 102C410 104 462 74 430 42C410 24 350 14 296 16"/></svg>');
      const vide = el("grav", d1); vide.style.cssText = "--w:300px;left:144px;top:130px;height:417px;background:none;filter:none;mix-blend-mode:normal;opacity:.55;box-shadow:0 0 0 2px rgba(58,30,12,.5), 0 0 0 9px rgba(58,30,12,.08), 0 0 0 11px rgba(58,30,12,.4)";
      return {
        sp, sr,
        paint(S) {
          const role = S.step === "role" || S.step === "fin";
          g.bg.style.filter = choix(S) ? "brightness(.36) blur(1.5px)" : ""; g.droite.style.opacity = choix(S) ? 0 : 1;
          pj.forEach((c, i) => put(c, { ...table(D, i), o: 1, z: 10, b: choix(S) ? .35 : 1 }));
          g1.style.opacity = role ? 0 : 1; g2.style.opacity = role ? 1 : 0; d1.style.opacity = role ? 0 : 1; d2.style.opacity = role ? 1 : 0;
          [g1, g2, d1, d2].forEach(e => e.style.transitionDelay = role && S.step === "role" && S.hr < 0 ? ".3s" : "0s");
          Object.entries(li).forEach(([i, e]) => e.classList.toggle("vise", S.hp === +i && S.step === "joueur"));
          grande.forEach((c, i) => c && put(c, { x: 294, y: 338, r: S.hp === i ? 1.5 : 7, s: S.hp === i ? 1 : .94, o: S.hp === i ? 1 : 0, z: 5 }));
          vise(gr, S.step === "fin" ? S.tr : S.hr);
          const r = D.r[S.step === "fin" ? S.tr : S.hr];
          est.textContent = S.tp >= 0 ? D.p[S.tp].n + " :" : ""; pl.style.opacity = r ? 1 : .35; pl.style.backgroundImage = r ? `url(${I}r_${r.k}.webp)` : "none";
          nom.textContent = r ? r.n : ""; nom.style.fontSize = r && r.n.length > 20 ? "31px" : ""; txt.textContent = r && S.step !== "fin" ? r.t : ""; 
          encre.firstChild.style.transform = `scaleX(${r ? Math.max(.8, Math.min(1.75, r.n.length / 11)) : 1})`;
        }
      };
    },

    E(st, D) {
      const g = decor(st); el("fond", st);
      const sc = el("scene", st), sol = el("sol", sc); el("bois", sol); el("chauffe", sol); el("trace", sol); el("braise", sol);
      const rayon = el("rayon", sol);
      const texte = el("txt", sol);
      const ecrit = q => { texte.innerHTML = `<svg viewBox="0 0 1600 1600" width="1600" height="1600"><path id="${st.dataset.uid}arc" d="M455 800 A345 345 0 0 0 1145 800" fill="none"/><text text-anchor="middle" style="font-size:${q.length > 35 ? 52 : 61}px"><textPath href="#${st.dataset.uid}arc" startOffset="50%">${q}</textPath></text></svg>`; };
      const T = 64 * Math.PI / 180, P = 1500, ox = 800, oy = 60, cy = 560;           // the ground's own projection, for what stands on it
      const proj = (X, Y) => { const k = P / (P - Y * Math.sin(T)); return { x: ox + X * k, y: oy + (cy - oy + Y * Math.cos(T)) * k, k }; };
      const ronde = (n, rayonR, a0, a1) => Array.from({ length: n }, (_, i) => { const a = (n > 1 ? a0 + (a1 - a0) * i / (n - 1) : 270) * Math.PI / 180; return { X: Math.cos(a) * rayonR, Y: Math.sin(a) * rayonR, a: a * 180 / Math.PI }; });
      const ok = D.p.filter(p => p.ok), wj = D.p.length > 12 ? 158 : 204, wr = D.r.length > 10 ? 158 : 204;
      const pj = D.p.map(p => carteJ(st, p, wj)), pr = D.r.map(r => carteR(st, r, wr)), pieds = [...D.p, ...D.r].map(() => el("pied", st));
      const debout = (q, w) => { const p = proj(q.X, q.Y), h = w * 1.39 * p.k; return { x: p.x, y: p.y - h / 2, s: p.k, w: w * p.k, h, px: p.x, py: p.y, a: q.a, Y: q.Y }; };
      const rj = ronde(ok.length, 566, 184, 356).map(q => debout(q, wj)), sr = ronde(D.r.length, 580, 181, 359).map(q => debout(q, wr));
      const sp = D.p.map(() => null); ok.forEach((p, k) => sp[p.i] = rj[k]);
      const cen = debout({ X: 0, Y: 20, a: 0 }, wj);
      return {
        sp, sr,
        paint(S) {
          g.droite.style.opacity = choix(S) ? 0 : 1; if (choix(S)) ecrit(S.step === "joueur" ? Q1 : S.step === "role" ? Q2 : "");
          const s = S.step === "joueur" ? sp[S.hp] : S.step === "role" ? sr[S.hr] : null;
          rayon.style.opacity = s ? 1 : 0; if (s) rayon.style.transform = `rotate(${s.a}deg)`;
          pj.forEach((c, i) => {
            const t = table(D, i), q = sp[i], v = S.hp === i && S.step === "joueur";
            if (S.step === "table") put(c, { ...t, s: 118 / wj, o: 1, z: 10 });
            else if (S.step === "joueur") q ? put(c, { x: q.x, y: q.y - (v ? 26 : 0), s: q.s * (v ? 1.14 : 1), o: 1, z: v ? 300 : 100 + Math.round(q.py), b: v ? 2 : S.hp >= 0 ? 1 : 1.45, d: S.hp < 0 ? i * 30 : 0 }) : put(c, { ...t, s: .5, o: 0, z: 1 });
            else if (i === S.tp) put(c, { x: cen.x, y: cen.y - 6, s: cen.s * 1.12, o: S.step === "fin" ? 0 : 1, z: 700, b: 1.7 });
            else put(c, q ? { x: q.x, y: q.y + 70, s: q.s * .8, o: 0, z: 1 } : { ...t, o: 0, z: 1 });
            c.classList.toggle("vise", v);
          });
          pr.forEach((c, i) => {
            const q = sr[i], v = S.hr === i && S.step === "role";
            if (S.step === "role") put(c, { x: q.x, y: v ? Math.max(q.h * .61 + 14, q.y - 34) : q.y, s: q.s * (v ? 1.22 : 1), o: 1, z: v ? 800 : 100 + Math.round(q.py), b: v ? 1.12 : S.hr >= 0 ? .6 : .88, d: S.hr < 0 ? 180 + i * 34 : 0 });
            else if (S.step === "fin" && i === S.tr) put(c, { x: cen.x, y: cen.y - 26, s: 1.42, o: 1, z: 800, b: 1.2 });
            else put(c, { x: q.x, y: q.y + 90, s: q.s * .8, o: 0, z: 1 });
            c.classList.toggle("vise", v || (S.step === "fin" && i === S.tr));
          });
          pieds.forEach((e, i) => { const j = i < D.p.length, k = j ? i : i - D.p.length, q = j ? sp[k] : sr[k], on = q && (j ? S.step === "joueur" : S.step === "role"), v = j ? S.hp === k : S.hr === k; put(e, { x: q ? q.px : 800, y: q ? q.py : 700, s: v ? 1.5 : .8, o: on ? (v ? 1 : .4) : 0, z: 90 }); });
        }
      };
    },

    F(st, D) {
      const g = decor(st), tapis = el("tapis", st), drap = el("drap", tapis);
      const co = (x, y, r) => `<g transform="translate(${x} ${y}) rotate(${r})"><path d="M0 74V0H74M14 60V14H60M14 14L44 44M30 58C30 40 40 30 58 30"/><circle cx="50" cy="50" r="7"/></g>`;
      tapis.insertAdjacentHTML("beforeend", `<svg class="brod" viewBox="0 0 1140 832" fill="none" stroke="#d3a24c" stroke-width="3.4" stroke-dasharray="8 2.4" stroke-linecap="round" style="filter:drop-shadow(0 2px 1px rgba(20,2,2,.9))"><rect x="22" y="22" width="1096" height="788" rx="3"/><rect x="34" y="34" width="1072" height="764" rx="2" stroke-width="1.8" stroke="#a87a30"/>${co(48, 48, 0)}${co(1092, 48, 90)}${co(1092, 784, 180)}${co(48, 784, 270)}</svg>`);
      const t = el("titre", tapis), roule = el("roule", st), fj = el("fente", st), fr = el("fente", st);
      const X = 230, ok = D.p.filter(p => p.ok), n = ok.length, lp = n > 8 ? 3 : n > 4 ? 2 : 1, wj = n > 8 ? 138 : n > 4 ? 184 : 214;
      const rj = rangees(n, lp, 800, n > 8 ? 262 : n > 4 ? 312 : 470, wj * 1.24, wj * 1.39 + (n > 8 ? 18 : 44)), sp = D.p.map(() => null); ok.forEach((p, k) => sp[p.i] = { ...rj[k], w: wj, h: wj * 1.39 });
      const m = D.r.length, lr = m > 10 ? 3 : 2, wr = m > 10 ? 122 : m > 6 ? 152 : 200, rr = rangees(m, lr, 926, m > 10 ? 258 : m > 6 ? 318 : 316, m > 10 ? 132 : m > 6 ? 166 : 236, wr * 1.39 + (m > 10 ? 24 : 66));
      const sr = rr.map(s => ({ ...s, w: wr, h: wr * 1.39 }));
      const pj = D.p.map(p => carteJ(st, p, wj)), pr = D.r.map(r => carteR(st, r, wr)), A = { x: 392, y: 290 }, B = { x: 392, y: 590 };
      put(fj, { ...A }); put(fr, { ...B });
      return {
        sp, sr,
        paint(S) {
          g.bg.style.filter = choix(S) ? "brightness(.5)" : ""; g.droite.style.opacity = choix(S) ? .1 : 1; st.style.setProperty("--d", choix(S) ? "832px" : "0px"); roule.style.opacity = choix(S) ? 0 : 1; roule.style.transitionDelay = choix(S) ? ".72s" : "0s"; if (S.step === "table" && !S.retour) roule.style.opacity = 0;
          t.textContent = S.step === "joueur" || S.step === "table" ? Q1 : Q2;
          const role = S.step === "role" || S.step === "fin"; fj.style.opacity = role ? 1 : 0; fr.style.opacity = role ? 1 : 0;
          pj.forEach((c, i) => {
            const tb = table(D, i), q = sp[i], v = S.hp === i && S.step === "joueur";
            if (S.step === "table") put(c, { ...tb, s: 118 / wj, o: 1, z: 10 });
            else if (S.step === "joueur") q ? put(c, { x: q.x, y: q.y - (v ? 14 : 0), r: v ? 0 : ((i * 7) % 5 - 2) * .35, s: v ? 1.14 : 1, o: 1, z: v ? 60 : 30, b: v ? 2 : 1.5, d: S.hp < 0 ? 160 + i * 36 : 0 }) : put(c, { ...tb, s: 118 / wj, o: 0, z: 5 });
            else if (i === S.tp) put(c, { ...A, s: 180 / wj, o: 1, z: 60, b: 1.7 });
            else put(c, { x: 398, y: 960, s: .9, o: 0, z: 5 });
            c.classList.toggle("vise", v);
          });
          pr.forEach((c, i) => {
            const q = sr[i], v = S.hr === i && S.step === "role";
            if (S.step === "role") put(c, { x: v ? Math.min(q.x, 1316 - wr * (m > 10 ? .75 : .62)) : q.x, y: q.y - (v ? 12 : 0), r: v ? 0 : ((i * 11) % 5 - 2) * .35, s: v ? (m > 10 ? 1.5 : 1.24) : 1, o: 1, z: v ? 220 : 100 + i, b: v ? 1.12 : S.hr >= 0 ? .84 : .95, d: S.hr < 0 ? 200 + i * 38 : 0 });
            else if (S.step === "fin" && i === S.tr) put(c, { ...B, s: 180 / wr, o: 1, z: 230, b: 1.1 });
            else put(c, { x: 1500, y: 960, r: 20, s: .9, o: 0, z: 90 });
            c.classList.toggle("vise", v);
          });
        }
      };
    },

    G(st, D) {
      const g = decor(st), wjt = 118, pj = D.p.map(p => carteJ(st, p, wjt)); el("noir", st);
      const proj = el("proj", st), im = D.r.map(r => { const e = el("", proj); e.style.backgroundImage = `url(${I}r_${r.k}.webp)`; return e; });
      const ombre = el("ombre", st), flamme = el("flamme", st), q = el("lum", st);
      const ok = D.p.filter(p => p.ok), n = ok.length, genre = i => [1, 6, 0, 2, 3, 7, 4, 5][i % 8];
      const deux = n > 8, sp = D.p.map(() => null), pos = {};
      ok.forEach((p, k) => {
        let m = n, j = k, haut = 0;
        if (deux) { const f = Math.ceil(n / 2) - 1; if (k < f) { m = f; haut = 1; } else { m = n - f; j = k - f; } }
        const u = m > 1 ? j / (m - 1) * 2 - 1 : 0, e = Math.abs(u);
        const s = haut ? .36 : (deux ? .5 : n > 5 ? .6 : .72) + e * e * (deux ? .03 : .12);
        pos[p.i] = { x: 800 + u * (haut ? 560 : deux ? 650 : n > 5 ? 640 : 520), y: haut ? 270 : (deux ? 610 : 480) + e * e * 40, s, haut };
        const a = pos[p.i]; sp[p.i] = { x: a.x, y: a.y, w: deux ? 200 : 210, h: 560 * s * .9 };
      });
      const chats = D.p.map((p, i) => { if (!p.ok) return null; const c = el("chat", st), b = genre(ok.indexOf(p)); c.innerHTML = `<div class="paup" style="background-image:url(${I}chat${b}_nuit.webp);animation-delay:${-i * .83}s"></div><div class="jour" style="background-image:url(${I}chat${b}_lit.webp);opacity:0"></div>`; return c; });
      const noms = D.p.map(p => p.ok ? el("nomc", st, p.n) : null);
      const wr = 178, pr = D.r.map(r => carteR(st, r, wr)), sr = eventail(D.r.length, 800, 800, 960, wr, 24, 46), but = { x: 800, y: 430, s: .82 };
      return {
        sp, sr,
        paint(S) {
          g.droite.style.opacity = choix(S) ? 0 : 1; pj.forEach((c, i) => put(c, { ...table(D, i), o: choix(S) ? 0 : 1, z: 10 }));
          const role = S.step === "role" || S.step === "fin";
          q.textContent = role ? Q2 : Q1; q.style.opacity = S.step === "joueur" || S.step === "role" ? 1 : 0; q.style.top = role ? "30px" : "120px";
          if (deux && !role) q.style.top = "30px";
          im.forEach((e, i) => e.style.opacity = role && (S.step === "fin" ? S.tr : S.hr) === i ? 1 : 0); proj.style.opacity = role && (S.hr >= 0 || S.step === "fin") ? 1 : 0;
          const cb = S.tp >= 0 ? genre(ok.indexOf(D.p[S.tp])) : 0; ombre.style.backgroundImage = `url(${I}chat${cb}_nuit.webp)`;
          put(ombre, { x: but.x + 34, y: but.y - 6, s: but.s * 1.12, o: role && (S.hr >= 0 || S.step === "fin") ? .72 : 0 }); ombre.style.filter = "brightness(0) blur(16px)";
          chats.forEach((c, i) => {
            if (!c) return; const a = pos[i], v = S.hp === i && S.step === "joueur", moi = role && i === S.tp, jour = c.lastChild;
            if (S.step === "table") put(c, { x: a.x, y: a.y + 60, s: a.s, o: 0, z: 50 });
            else if (S.step === "joueur") put(c, { x: a.x, y: a.y - (v ? 10 : 0), s: a.s * (v ? 1.1 : 1), o: 1, z: v ? 90 : a.haut ? 50 : 60, d: S.hp < 0 ? i * 40 : 0 });
            else put(c, moi ? { ...but, o: 1, z: 70 } : { x: 800 + (a.x - 800) * 1.9, y: a.y + 40, s: a.s, o: 0, z: 40 });
            jour.style.opacity = v || moi && S.step === "role" ? 1 : 0;
          });
          noms.forEach((e, i) => {
            if (!e) return; const a = pos[i], v = S.hp === i && S.step === "joueur", moi = role && i === S.tp;
            put(e, moi ? { x: 1074, y: 452, s: 1.25, o: S.step === "fin" ? 0 : 1 } : { x: a.x, y: a.y + 560 * a.s * .5 + (v ? 14 : 2), s: v ? 1.16 : deux ? .82 : 1, o: S.step === "joueur" ? 1 : 0 }); e.classList.toggle("vise", v || moi);
          });
          const v = S.step === "joueur" && S.hp >= 0 ? pos[S.hp] : null; put(flamme, v ? { x: v.x, y: v.y + 60, s: .8, o: 1 } : { x: 800, y: 470, s: 1, o: S.step === "role" ? .8 : 0 });
          pr.forEach((c, i) => {
            const s = sr[i];
            if (S.step === "role") put(c, S.hr === i ? { ...monte(s, 1.2, 72), b: 1.12, o: 1 } : { ...s, s: 1, z: 100 + i, o: 1, b: S.hr >= 0 ? .62 : .82, d: S.hr < 0 ? 200 + i * 24 : 0 });
            else put(c, { x: S.step === "fin" ? s.x : 800, y: 1120, r: s.r, s: .95, z: 100 + i, o: 0 });
          });
          vise(pr, S.step === "role" ? S.hr : -1);
        }
      };
    },

    H(st, D) {
      const g = decor(st), pj = D.p.map(p => carteJ(st, p, 118)); el("noir", st);
      const toile = el("toile", st), ok = D.p.filter(p => p.ok), n = ok.length, genre = i => [1, 6, 0, 2, 3, 7, 4, 5][i % 8];
      const tj = D.p.map((p, i) => { if (!p.ok) return null; const e = el("chatg", toile); e.style.backgroundImage = `url(${I}chat${genre(ok.indexOf(p))}_lit.webp)`; return e; });
      const tr = D.r.map(r => { const e = el("", toile); e.style.backgroundImage = `url(${I}g_${r.k}.webp)`; return e; });
      const gros = el("gros", st), q = el("q", st);
      const grille = (k, cols, w, px, py, y0) => Array.from({ length: k }, (_, i) => { const l = Math.floor(i / cols), reste = Math.min(cols, k - l * cols); return { x: 1240 + (i % cols - (cols - 1) / 2) * px, y: y0 + l * py, w: px - 4, h: py - 4, reste }; });
      const cj = n > 9 ? [4, 142, 156, 160] : n > 4 ? [3, 186, 204, 210] : [2, 232, 256, 262], m = D.r.length, cr = m > 12 ? [4, 136, 148, 138] : m > 6 ? [3, 190, 206, 212] : [2, 212, 240, 226];
      const gj = grille(n, cj[0], cj[1], cj[2], cj[3], n > 9 ? 250 : 270), gr = grille(m, cr[0], cr[1], cr[2], cr[3], m > 12 ? 222 : 270);
      const sp = D.p.map(() => null); ok.forEach((p, k) => sp[p.i] = gj[k]);
      const vj = D.p.map((p, i) => { if (!p.ok) return null; const e = el("vig chatv", st, `<div class="vn${long(p.n)}">${p.n}</div>`); e.style.setProperty("--w", cj[1] + "px"); e.style.backgroundImage = `url(${I}chat${genre(ok.indexOf(p))}_lit.webp)`; return e; });
      const vr = D.r.map(r => { const c = r.n.split(",")[0].replace(/^(La Chasseuse).*/, "$1"), e = el("vig", st, `<div class="vn${c.length > 14 ? " long" : ""}">${c}</div>`); e.style.setProperty("--w", cr[1] + "px"); e.style.backgroundImage = `url(${I}r_${r.k}.webp)`; return e; });
      const mini = el("chat mini", st); mini.style.cssText = "position:absolute;width:560px;height:560px;margin:-280px 0 0 -280px;background-size:100% 100%;transition:transform .6s cubic-bezier(.3,.8,.25,1), opacity .4s;-webkit-mask:linear-gradient(#000 80%,transparent 97%);mask:linear-gradient(#000 80%,transparent 97%)";
      return {
        sp, sr: gr,
        paint(S) {
          const role = S.step === "role" || S.step === "fin", ir = S.step === "fin" ? S.tr : S.hr;
          g.droite.style.opacity = choix(S) ? 0 : 1; pj.forEach((c, i) => put(c, { ...table(D, i), o: choix(S) ? .1 : 1, z: 0 }));
          q.textContent = role ? Q2 : Q1; if (m > 12 && role) q.style.top = "40px"; else q.style.top = "64px";
          const ij = S.hp >= 0 ? S.hp : -1;
          tj.forEach((e, i) => e && e.classList.toggle("on", !role && i === ij)); tr.forEach((e, i) => e.classList.toggle("on", role && i === ir));
          const nom = role ? (ir >= 0 ? D.r[ir].n : "") : ij >= 0 ? D.p[ij].n : ""; gros.textContent = nom; gros.classList.toggle("long", nom.length > 15); gros.style.opacity = choix(S) && nom ? 1 : 0; gros.style.fontSize = nom.length > 21 ? "68px" : "";
          vj.forEach((e, i) => { if (!e) return; const s = sp[i], v = S.hp === i && S.step === "joueur"; put(e, { x: s.x, y: s.y, s: v ? 1.14 : 1, o: S.step === "joueur" ? 1 : 0, z: v ? 90 : 60, d: S.step === "joueur" && S.hp < 0 ? 80 + i * 26 : 0 }); e.style.filter = ""; e.classList.toggle("vise", v); });
          vr.forEach((e, i) => { const s = gr[i], v = S.hr === i && S.step === "role"; put(e, { x: s.x, y: s.y, s: v ? 1.14 : S.step === "role" ? 1 : .9, o: S.step === "role" ? 1 : 0, z: v ? 90 : 60, d: S.step === "role" && S.hr < 0 ? 80 + i * 26 : 0 }); e.style.filter = ""; e.classList.toggle("vise", v); });
          if (S.tp >= 0) mini.style.backgroundImage = `url(${I}chat${genre(ok.indexOf(D.p[S.tp]))}_lit.webp)`;
          put(mini, { x: S.step === "fin" ? 1310 : 800, y: S.step === "fin" ? 700 : 740, s: S.step === "fin" ? .9 : .5, o: role ? 1 : 0, z: 45 }); mini.style.filter = "drop-shadow(0 8px 20px #000)";
        }
      };
    }
  };

  // ---------- engine ----------
  const cadres = [];
  function monteCadre(st) {
    const D = donnees(), v = st.dataset.v; st.textContent = ""; st.className = "stage ec-s e" + v; st.dataset.uid = "u" + v + (st.dataset.n || "");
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
    for (const c of cadres) { if (!c.visible) continue; if (c.main) { if (boucle && now - c.main > 5000) { c.main = 0; c.st.classList.remove("main"); } else continue; } rend(c, etat(c.D, t)); }
    requestAnimationFrame(tour);
  }
  const touche = (slots, x, y, garde) => {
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
      else if (S.step === "joueur") S.hp = touche(c.o.sp, x, y, S.hp); else S.hr = touche(c.o.sr, x, y, S.hr);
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
