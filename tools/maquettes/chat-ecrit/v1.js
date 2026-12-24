// Mockups of the written chat always on screen (task « Mettre le chat écrit à gauche en permanence »).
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
    { c: "g", n: "Basile", t: "Lila t'es sérieuse là" },
  ];
  const SALON = [
    { c: "g", n: "Wouh", t: "on attend Kiwi" },
    { c: "g", n: "Uptn", t: "il charge" },
    { c: "g", n: "Kiwi", t: "je suis là" },
    { c: "g", n: "Wouh", t: "prêt" },
  ];
  const SANS_SECRET = l => l.filter(m => m.c !== "e");
  const feedOf = s => (s === "quatorze" ? LONG : SCENES[s].salon ? SALON : SCENES[s].nuit ? NUIT : JOUR);

  const CANAUX = { g: "Général", s: "Serveur", e: "Lié par l'encre" };
  const ENCRE = '<img class="ch-ico" src="' + IMG + 'encre.png" alt="">';

  // ---- the moment: a loop of 17 s, or one instant of it ----
  const T1 = 1500, T2 = 4500, CALME = T2 + 8000, TOUR = 17000;
  let scene = SCENES[params.get("scene")] ? params.get("scene") : "jour";
  let moment = params.get("m") || (params.get("at") ? "at" : "boucle");
  let t0 = performance.now();
  const temps = () => moment === "boucle" ? (performance.now() - t0) % TOUR
    : moment === "calme" ? CALME + 2500 : moment === "at" ? +params.get("at") : T2 + 1200;

  // ---- one chat in one frame ----
  const cadres = [];
  function monter(screen) {
    const v = screen.closest(".variant");
    const st = document.createElement("div");
    st.className = "stage ch-scene";
    st.innerHTML = '<img class="ch-fond" alt=""><div class="ch-col"></div><div class="ch-pos"><div class="ch">' +
      '<div class="ch-onglets"></div><div class="ch-haut"></div><div class="ch-fil"><div class="ch-pile"></div></div>' +
      '<div class="ch-bas"><span class="ch-signe"></span><span class="ch-canal"></span><input class="ch-champ" maxlength="120" autocomplete="off" aria-label="Écrire un message"><span class="ch-autre"></span></div>' +
      '</div></div><div class="ch-devant"></div>';
    screen.appendChild(st);
    const libre = v.hasAttribute("data-place"); // the first section: the chat is dragged and sized there, not typed in
    if (libre) {
      const pos = st.querySelector(".ch-pos"), ard = v.dataset.f === "F2";
      pos.classList.add("place");
      Object.assign(pos.dataset, { name: "chat", x: ard ? 14 : 16, y: ard ? 878 : 892, scale: 1, scaleMin: .7, scaleMax: 1.5, info: "coin bas gauche, écran 1600 x 900" });
    }
    const c = {
      v, st, forme: v.dataset.f || "F1", srv: v.dataset.srv || "meles", repos: v.dataset.repos || "pale",
      ecrire: v.dataset.ecrire || "tab", signe: v.dataset.signe || "chat", suit: !!v.closest("section[data-suit]"),
      ecrit: false, canal: "g", dernier: "g", onglet: "g", dits: [], n: -1, cle: "",
    };
    cadres.push(c);
    const champ = st.querySelector(".ch-champ"), ch = st.querySelector(".ch");
    c.champ = champ;
    ch.addEventListener("click", e => {
      const o = e.target.closest("[data-onglet]");
      if (o) { c.onglet = o.dataset.onglet; if (c.onglet !== "s") c.canal = c.onglet; c.cle = ""; dessiner(c); return; }
      if (e.target.closest(".ch-canal") && c.ecrit) { changer(c); champ.focus(); return; }
      if (!c.ecrit && !libre) ouvrir(c, "g");
    });
    champ.addEventListener("keydown", e => {
      if (e.key === "Enter") { e.preventDefault(); envoyer(c); }
      else if (e.key === "Escape") { e.preventDefault(); fermer(c); }
      else if (e.key === "Tab" && c.ecrire === "tab") { e.preventDefault(); changer(c); }
      e.stopPropagation();
    });
    v.querySelectorAll("[data-touche]").forEach(b => b.addEventListener("click", () => {
      const k = b.dataset.touche;
      if (k === "tab") { if (c.ecrit) changer(c); else ouvrir(c, "g"); return; }
      if (c.ecrit) envoyer(c); else ouvrir(c, k === "maj" ? "e" : "g");
    }));
    return c;
  }
  const secret = () => !SCENES[scene].salon;
  function ouvrir(c, canal) {
    c.ecrit = true;
    c.canal = c.ecrire === "touches" ? (secret() ? canal : "g") : (secret() ? c.dernier : "g");
    if (c.srv === "onglets" && c.onglet !== "s") c.canal = c.onglet;
    c.cle = "";
    dessiner(c);
    c.champ.focus({ preventScroll: true });
  }
  function fermer(c) { c.ecrit = false; c.champ.value = ""; c.champ.blur(); c.cle = ""; dessiner(c); }
  function changer(c) { if (!secret()) return; c.canal = c.canal === "g" ? "e" : "g"; if (c.srv === "onglets") c.onglet = c.canal; c.cle = ""; dessiner(c); }
  function envoyer(c) {
    const t = c.champ.value.trim();
    if (t) { c.dits.push({ c: c.canal, n: "Poyo", t, moi: true }); c.dernier = c.canal; c.reveil = performance.now(); }
    fermer(c);
  }

  const ligne = (m, forme) => {
    const d = document.createElement("div");
    d.className = "ch-l ch-" + m.c;
    const p = document.createElement("p");
    if (m.c === "s") p.textContent = m.t;
    else {
      if (m.c === "e") p.innerHTML = ENCRE;
      const b = document.createElement("b");
      b.textContent = m.n;
      p.append(b, " " + m.t);
    }
    d.appendChild(p);
    return d;
  };

  function dessiner(c) {
    const S = SCENES[scene], t = temps(), force = moment === "ecris" && !c.ecrit;
    const ecrit = c.ecrit || force;
    const base = feedOf(scene), n = base.length - 2 + (t >= T1 ? 1 : 0) + (t >= T2 ? 1 : 0);
    const reveil = c.reveil && performance.now() - c.reveil < 8000;
    if (force) c.canal = c.ecrire === "touches" && secret() ? "e" : "g";
    const pale = !ecrit && !reveil && (t < T1 || t >= CALME);
    const ch = c.st.querySelector(".ch");
    ch.classList.toggle("pale", pale);
    if (ecrit) { c.st.querySelector(".ch-canal").innerHTML = (c.canal === "e" ? ENCRE : "") + CANAUX[c.canal]; c.st.querySelector(".ch-bas").dataset.canal = c.canal; }
    c.st.querySelector(".ch-autre").textContent = ecrit && c.ecrire === "tab" && secret() ? "Tab : " + (c.canal === "e" ? "Général" : "l'encre") : "";

    const cle = [scene, c.forme, n, ecrit, c.canal, c.onglet, c.dits.length].join("|");
    if (cle === c.cle) return;
    const memeScene = c.cle.split("|").slice(0, 2).join() === cle.split("|").slice(0, 2).join() && !(c.n > n);
    c.cle = cle;
    c.st.dataset.forme = c.forme;
    c.st.dataset.nuit = S.nuit ? "1" : "0";
    c.st.dataset.salon = S.salon ? "1" : "0";
    c.st.dataset.srv = c.srv;
    c.st.dataset.repos = c.repos;
    c.st.dataset.signe = c.signe;
    c.st.classList.toggle("ch-ecrit", ecrit);
    const fond = c.st.querySelector(".ch-fond");
    if (!fond.src.endsWith(S.fond)) fond.src = IMG + S.fond;

    // what is read, in this frame's way of showing the server
    let tout = base.slice(0, n).concat(c.dits);
    const haut = c.st.querySelector(".ch-haut"), onglets = c.st.querySelector(".ch-onglets");
    if (c.srv === "haut") {
      const s = tout.filter(m => m.c === "s").slice(-1);
      if (haut.dataset.t !== (s[0] || {}).t) { haut.replaceChildren(...s.map(m => ligne(m))); haut.dataset.t = (s[0] || {}).t || ""; }
      tout = tout.filter(m => m.c !== "s");
      // what is left of the corner, in whole lines (F4's column at night has room for ten)
      const lh = parseFloat(getComputedStyle(ch).lineHeight) || 23, place = c.forme === "F4" && S.nuit ? 360 : c.forme === "F2" ? 92 : 117;
      const l = c.forme === "F5" ? 1 : Math.max(1, Math.floor((place - (s[0] ? haut.offsetHeight : 0)) / lh));
      ch.style.setProperty("--lignes", l);
    } else { haut.replaceChildren(); haut.dataset.t = ""; }
    if (c.srv === "onglets") {
      const vus = c.vus || (c.vus = {});
      const noms = S.salon ? ["g", "s"] : ["g", "s", "e"];
      if (!noms.includes(c.onglet)) c.onglet = "g";
      vus[scene + c.onglet] = tout.filter(m => m.c === c.onglet).length;
      onglets.innerHTML = noms.map(k => {
        const reste = tout.filter(m => m.c === k).length - (vus[scene + k] || 0);
        return '<span data-onglet="' + k + '"' + (k === c.onglet ? ' class="on"' : "") + ">" + (k === "e" ? "Encre" : CANAUX[k]) + (k !== c.onglet && reste > 0 ? " <i>" + reste + "</i>" : "") + "</span>";
      }).join("");
      tout = tout.filter(m => m.c === c.onglet);
    } else onglets.replaceChildren();

    const pile = c.st.querySelector(".ch-pile");
    const deja = memeScene ? pile.children.length : 0;
    if (!memeScene || deja > tout.length) pile.replaceChildren(...tout.map(m => ligne(m)));
    else tout.slice(deja).forEach(m => {
      const l = ligne(m);
      l.classList.add("neuf");
      pile.appendChild(l);
      l.offsetHeight; // laid out closed first, so that the older lines glide up
      l.classList.remove("neuf");
    });
    c.n = n;
    // writing: ten lines at most, no taller than what there is to read
    if (ecrit) ch.style.setProperty("--ecrit", Math.min(236, Math.max(46, pile.scrollHeight + 2)) + "px");

    const signe = c.st.querySelector(".ch-signe");
    signe.textContent = c.signe === "chat" && !ecrit ? "Entrée pour écrire" + (c.ecrire === "touches" && secret() ? ", Maj + Entrée en secret" : "") : "";
    c.st.querySelector(".ch-col").innerHTML = c.signe === "colonne" && !S.salon
      ? '<div class="ch-touche" style="top:' + (S.nuit ? 344 : 570) + 'px"><svg viewBox="0 0 46 38"><path d="M7 6 h32 v19 h-18 l-8 7 v-7 h-6 z" fill="none" stroke="#eadcbf" stroke-width="2.6" stroke-linejoin="round"/><path d="M13 12.5 h20 M13 18.5 h13" stroke="#eadcbf" stroke-width="2.2"/></svg><span>Entrée</span></div>' : "";
    if (force) c.champ.value = c.canal === "e" ? "t'as soigné qui ?" : S.salon ? "on lance ?" : "c'est pas moi";
    else if (!c.ecrit && c.champ.value && document.activeElement !== c.champ) c.champ.value = "";
  }
  const tous = () => cadres.forEach(dessiner);

  document.querySelectorAll(".variant .screen").forEach(monter);
  document.addEventListener("mockforme", e => {
    cadres.filter(c => c.suit && c.v.closest("section") === e.detail.section).forEach(c => { c.forme = e.detail.forme; c.cle = ""; dessiner(c); });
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
      cadres.forEach(c => { c.cle = ""; if (c.ecrit) { c.ecrit = false; c.champ.value = ""; } });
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
