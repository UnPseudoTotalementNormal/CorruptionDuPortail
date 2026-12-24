// Round 2 of the written chat: the mixed feed (S1) and the tabs (S3) together, and the mark of a new message elsewhere.
// Real captures of the game as backgrounds; only the chat is drawn, in the game's fonts, at 1600 x 900.
(() => {
  const params = new URLSearchParams(location.search);
  const IMG = "img/";

  // ---- the scenes: the same for every frame, picked in the bar at the top ----
  const SCENES = {
    jour: { nom: "Jour", fond: "jour.webp" },
    gauche: { nom: "Jour, tête à gauche", fond: "jour_gauche.webp" },
    quatorze: { nom: "Jour à 14", fond: "jour_14.webp" },
    nuit: { nom: "Nuit, ton tour", fond: "nuit.webp", nuit: true },
    dors: { nom: "Nuit, tu dors", fond: "nuit_dors.webp", nuit: true },
    salon: { nom: "Salon", fond: "salon.webp", salon: true },
  };
  // c: g = Général, s = Serveur, e = the ink channel (the Messager's private one). The last two arrive in the loop.
  const JOUR = [
    { c: "g", n: "Nour", t: "bon, on a perdu personne" },
    { c: "e", n: "Uptn", t: "je suis la Dryade, dis rien" },
    { c: "g", n: "Wouh", t: "Kiwi t'étais corrompu ?" },
    { c: "g", n: "Kiwi", t: "oui depuis la nuit 1" },
    { c: "g", n: "Nour", t: "donc Gloubi est vivant" },
    { c: "s", t: "Kiwi a été soigné(e) pendant la nuit avec Soin Baveux" },
    { c: "g", n: "Brandon", t: "Alex parle pas beaucoup" },
  ];
  const NUIT = [
    { c: "g", n: "Brandon", t: "on vote qui du coup" },
    { c: "g", n: "Wouh", t: "Alex, il a rien dit de la journée" },
    { c: "g", n: "Kiwi", t: "ok pour Alex" },
    { c: "g", n: "Alex", t: "vous allez regretter" },
    { c: "s", t: "Quelqu'un est venu vous voir..." },
    { c: "e", n: "Uptn", t: "je suis la Dryade, dis rien" },
    { c: "s", t: "Kiwi sera lié par les chaînes de la vérité." },
  ];
  const LONG = [
    { c: "g", n: "Ziggy", t: "attendez" },
    { c: "g", n: "Lila", t: "moi je dis Basile" },
    { c: "g", n: "Wouh", t: "Kiwi t'étais corrompu ?" },
    { c: "e", n: "Uptn", t: "je suis la Dryade, dis rien" },
    { c: "g", n: "Kiwi", t: "oui depuis la nuit 1 et j'ai rien vu d'autre, Gloubi m'a soigné cette nuit" },
    { c: "s", t: "Le rôle Dr Gloubi n'est pas en jeu : vous copiez temporairement son pouvoir « Soin Baveux » (usage unique)." },
    { c: "a", n: "Tom", t: "on enchaîne Lila" },
  ];
  const SALON = [
    { c: "g", n: "Wouh", t: "on attend Kiwi" },
    { c: "g", n: "Uptn", t: "il charge" },
    { c: "g", n: "Kiwi", t: "je suis là" },
    { c: "g", n: "Wouh", t: "prêt" },
  ];
  const feedOf = s => (s === "quatorze" ? LONG : SCENES[s].salon ? SALON : SCENES[s].nuit ? NUIT : JOUR);

  const CANAUX = { g: "Général", s: "Serveur", e: "Lié par l'encre", a: "Anomalies" };
  const ONGLETS = { t: "Tout", g: "Général", s: "Serveur", e: "Encre", a: "Anomalies" };
  const CHAPEAU = '<img class="ch-ico" src="' + IMG + 'chapeau.png" alt="">';
  const ENCRE = '<img class="ch-ico" src="' + IMG + 'encre.png" alt="">';

  // ---- the moment: a loop of 17 s, or one instant of it ----
  const T1 = 1500, T2 = 4500, CALME = T2 + 8000, TOUR = 17000;
  let scene = SCENES[params.get("scene")] ? params.get("scene") : "jour";
  let moment = params.get("m") || (params.get("at") ? "at" : "boucle");
  let t0 = performance.now();
  const temps = () => moment === "boucle" ? (performance.now() - t0) % TOUR
    : moment === "calme" ? CALME + 2500 : moment === "at" ? +params.get("at") : T2 + 1200;

  // ---- one chat in one frame ----
  // mode: T1 = tabs with « Tout », T2 = one tab per channel, T3 = tabs only while writing. notif: N1 lit name, N2 dot, N3 preview.
  const cadres = [];
  const canaux = () => SCENES[scene].salon ? ["g", "s"] : scene === "quatorze" ? ["g", "s", "e", "a"] : ["g", "s", "e"];
  const onglets = c => c.mode === "T2" ? canaux() : ["t", ...canaux()];
  function monter(screen) {
    const v = screen.closest(".variant");
    const st = document.createElement("div");
    st.className = "stage ch-scene";
    st.innerHTML = '<img class="ch-fond" alt=""><div class="ch-pos"><div class="ch"><div class="ch-tetes"><div class="ch-onglets"></div></div>' +
      '<div class="ch-fil"><div class="ch-pile"></div></div>' +
      '<div class="ch-bas"><span class="ch-signe"></span><span class="ch-canal"></span><input class="ch-champ" maxlength="120" autocomplete="off" aria-label="Écrire un message"><span class="ch-lecture"></span><span class="ch-autre"></span></div>' +
      '</div></div><div class="ch-devant"></div>';
    screen.appendChild(st);
    const suit = !!v.closest("section[data-suit]");
    const c = { v, st, suit, mode: v.dataset.mode || "T1", notif: v.dataset.notif || "N1", debut: v.dataset.debut || "", ecrit: false, dernier: "g", dits: [], cle: "", vus: {}, onglet: "g" };
    c.onglet = depart(c);
    cadres.push(c);
    c.champ = st.querySelector(".ch-champ");
    st.querySelector(".ch").addEventListener("click", e => {
      const o = e.target.closest("[data-onglet]");
      if (o) { voir(c, o.dataset.onglet); if (c.ecrit) c.champ.focus({ preventScroll: true }); return; }
      if (!c.ecrit) ouvrir(c);
    });
    c.champ.addEventListener("keydown", e => {
      if (e.key === "Enter") { e.preventDefault(); envoyer(c); }
      else if (e.key === "Escape") { e.preventDefault(); fermer(c); }
      else if (e.key === "Tab") { e.preventDefault(); suivant(c); }
      e.stopPropagation();
    });
    v.querySelectorAll("[data-touche]").forEach(b => b.addEventListener("click", () => {
      if (b.dataset.touche === "entree") { c.ecrit ? envoyer(c) : ouvrir(c); }
      else if (b.dataset.touche === "echap") { if (c.ecrit) fermer(c); }
      else { if (!c.ecrit) ouvrir(c); suivant(c); c.champ.focus({ preventScroll: true }); }
    }));
  }
  // where a frame starts: on everything (T1, T3), or on Général where a message for another channel is not displayed
  function depart(c) { return c.mode === "T2" || (c.suit && c.mode === "T1") ? "g" : "t"; }
  const canalDe = c => c.onglet === "t" ? (canaux().includes(c.dernier) ? c.dernier : "g") : c.onglet;
  function voir(c, o) { c.onglet = o; c.cle = ""; dessiner(c); }
  function suivant(c) { const l = onglets(c); voir(c, l[(l.indexOf(c.onglet) + 1) % l.length]); }
  function ouvrir(c) { c.ecrit = true; c.cle = ""; dessiner(c); c.champ.focus({ preventScroll: true }); }
  function fermer(c) { c.ecrit = false; c.champ.value = ""; c.champ.blur(); if (c.mode === "T3") c.onglet = "t"; c.cle = ""; dessiner(c); }
  function envoyer(c) {
    const t = c.champ.value.trim(), k = canalDe(c);
    if (t && k !== "s") { c.dits.push({ c: k, n: "Poyo", t, moi: true }); c.dernier = k; c.reveil = performance.now(); }
    fermer(c);
  }

  const ligne = m => {
    const d = document.createElement("div");
    d.className = "ch-l ch-" + m.c + (m.apercu ? " ch-apercu" : "");
    const p = document.createElement("p");
    if (m.c === "s") p.textContent = m.t;
    else {
      if (m.c === "e") p.innerHTML = ENCRE;
      if (m.c === "a") p.innerHTML = CHAPEAU;
      const b = document.createElement("b");
      b.textContent = m.n;
      p.append(b, " " + m.t);
    }
    d.appendChild(p);
    return d;
  };

  function dessiner(c) {
    const S = SCENES[scene], t = temps(), force = moment === "ecris" && !c.ecrit;
    const ecrit = c.ecrit || force || (c.suit && c.mode === "T3");
    const base = feedOf(scene), n = base.length - 2 + (t >= T1 ? 1 : 0) + (t >= T2 ? 1 : 0);
    const reveil = c.reveil && performance.now() - c.reveil < 8000;
    const l = onglets(c);
    if (!l.includes(c.onglet)) c.onglet = depart(c);
    // T3 has nothing hidden at rest: its mark only shows while writing, on another channel
    const o = c.suit && c.mode === "T3" && !c.ecrit && c.onglet === "t" ? "g" : c.onglet;
    const ch = c.st.querySelector(".ch");
    ch.classList.toggle("pale", !ecrit && !reveil && (t < T1 || t >= CALME));

    const tout = base.slice(0, n).concat(c.dits);
    const montre = o === "t" ? tout : tout.filter(m => m.c === o);
    // N3: the message of a channel not displayed shows here for four seconds
    let apercu = null;
    if (c.notif === "N3" && o !== "t") [[T1, base.length - 2], [T2, base.length - 1]].forEach(([d, i]) => { if (t >= d && t < d + (moment === "boucle" ? 2800 : 9e9) && base[i].c !== o) apercu = i; });
    // read = what this tab has displayed; everything there at the start of the loop is read
    const cleVu = k => scene + k;
    canaux().forEach(k => { c.vus[cleVu(k)] = base.slice(0, base.length - 2).filter(m => m.c === k).length; });
    if (n < (c.nVu || 0)) c.lus = {}; // the loop starts again
    c.nVu = n;
    const lus = c.lus || (c.lus = {}), nb = k => tout.filter(m => m.c === k && !m.moi).length;
    (o === "t" ? canaux() : [o]).forEach(k => { lus[scene + k] = nb(k); });
    const neufs = k => k === "t" ? 0 : Math.max(0, nb(k) - Math.max(c.vus[cleVu(k)], lus[scene + k] || 0));
    const etat = l.map(neufs).join("");

    const cle = [scene, c.mode, n, ecrit, o, c.dits.length, apercu, etat, c.dernier].join("|");
    if (cle === c.cle) return;
    const av = c.cle.split("|"), meme = av[0] === scene && av[1] === c.mode && av[4] === o && +av[2] <= n;
    c.cle = cle;
    Object.assign(c.st.dataset, { forme: "F1", nuit: S.nuit ? "1" : "0", salon: S.salon ? "1" : "0", repos: "pale", mode: c.mode, notif: c.notif });
    c.st.classList.toggle("ch-ecrit", ecrit);
    c.st.classList.toggle("ch-tabs", c.mode !== "T3" || ecrit);
    const fond = c.st.querySelector(".ch-fond");
    if (!fond.src.endsWith(S.fond)) fond.src = IMG + S.fond;

    const tetes = c.st.querySelector(".ch-onglets");
    if (tetes.children.length !== l.length || tetes.dataset.l !== l.join("")) {
      tetes.dataset.l = l.join("");
      tetes.innerHTML = l.map(k => '<span data-onglet="' + k + '" class="on-' + k + '">' + ONGLETS[k] + "<i></i></span>").join("");
    }
    l.forEach((k, i) => {
      const e = tetes.children[i], q = neufs(k), avant = e.classList.contains("neuf");
      e.classList.toggle("on", k === o);
      e.classList.toggle("neuf", q > 0);
      if (q > 0) e.querySelector("i").textContent = c.notif === "N2" ? "" : q;
      if (q > 0 && !avant && !document.documentElement.classList.contains("ch-fige")) { e.classList.remove("bat"); e.offsetWidth; e.classList.add("bat"); }
    });

    const pile = c.st.querySelector(".ch-pile"), vieux = pile.querySelector(".ch-apercu");
    if (vieux) { if (apercu === null) { vieux.classList.add("neuf"); setTimeout(() => vieux.remove(), 320); } else vieux.remove(); }
    const reels = [...pile.children].filter(x => !x.classList.contains("ch-apercu"));
    if (!meme || reels.length > montre.length) pile.replaceChildren(...montre.map(ligne));
    else montre.slice(reels.length).forEach(m => {
      const x = ligne(m);
      x.classList.add("neuf");
      pile.appendChild(x);
      x.offsetHeight; // laid out closed first, so that the older lines glide up
      x.classList.remove("neuf");
    });
    if (apercu !== null) {
      const x = ligne({ ...base[apercu], apercu: true });
      x.classList.add("neuf");
      pile.appendChild(x);
      x.offsetHeight;
      x.classList.remove("neuf");
    }
    if (ecrit) ch.style.setProperty("--ecrit", Math.min(236, Math.max(46, pile.scrollHeight + 2)) + "px");

    const k = canalDe({ ...c, onglet: o });
    const bas = c.st.querySelector(".ch-bas");
    bas.dataset.canal = k;
    c.st.querySelector(".ch-canal").innerHTML = (k === "e" ? ENCRE : k === "a" ? CHAPEAU : "") + CANAUX[k];
    c.st.classList.toggle("ch-lit", ecrit && k === "s");
    c.st.querySelector(".ch-lecture").textContent = "on ne lui répond pas"; // slop-ok
    c.st.querySelector(".ch-autre").textContent = "Tab : " + ONGLETS[l[(l.indexOf(o) + 1) % l.length]];
    c.st.querySelector(".ch-signe").textContent = ecrit ? "" : "Entrée pour écrire";
    if (force || (ecrit && !c.ecrit)) c.champ.value = S.salon ? "on lance ?" : "c'est pas moi";
    else if (!c.ecrit && c.champ.value && document.activeElement !== c.champ) c.champ.value = "";
  }
  const tous = () => cadres.forEach(dessiner);

  document.querySelectorAll(".variant .screen").forEach(monter);
  document.addEventListener("mockforme", e => {
    cadres.filter(c => c.suit && c.v.closest("section") === e.detail.section).forEach(c => { c.mode = e.detail.forme; c.onglet = depart(c); c.cle = ""; dessiner(c); });
  });

  // ---- the bar: scenes on the left, moments on the right ----
  const barre = document.querySelector(".ch-barre div");
  if (barre) {
    barre.innerHTML = Object.entries(SCENES).map(([k, s]) => '<button data-scene="' + k + '">' + s.nom + "</button>").join("") +
      '<span></span><button data-m="boucle">▶ En boucle</button><button data-m="arrive">Un message arrive</button>' +
      '<button data-m="calme">Plus personne n\'écrit</button><button data-m="ecris">Tu écris</button><button data-pres>De près</button>';
    const peindre = () => barre.querySelectorAll("button").forEach(b => b.dataset.pres === undefined && b.classList.toggle("on", b.dataset.scene === scene || b.dataset.m === moment));
    barre.addEventListener("click", e => {
      const b = e.target.closest("button");
      if (!b) return;
      if (b.dataset.pres !== undefined) { b.classList.toggle("on", document.documentElement.classList.toggle("ch-pres")); return; }
      if (b.dataset.scene) scene = b.dataset.scene;
      else { moment = b.dataset.m; t0 = performance.now(); }
      cadres.forEach(c => { c.cle = ""; c.lus = {}; if (b.dataset.scene || c.ecrit) { c.ecrit = false; c.champ.value = ""; c.onglet = depart(c); } });
      peindre();
      tous();
    });
    peindre();
  }
  tous();
  if (params.get("fige") !== "1") setInterval(tous, 120);
  document.documentElement.classList.toggle("ch-fige", params.has("only"));
  if (params.has("pres")) document.documentElement.classList.add("ch-pres");
})();
