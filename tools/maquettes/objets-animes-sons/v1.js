// One film per section; each variant plays it from its first picture with its own sounds, set by Web Audio at their moment
// (v1.data.json, seconds of the film). A section uses what is voted in the others: the wings, the volume.
(() => {
  const SECTIONS = [
    { titre: "1. Les ailes", film: "ailes", texte: "D'abord au repos, puis en vol.", choix: [
      ["A0", "Aucun bruit (actuel)", "On n'entend que la nappe du jeu, à l'impact."],
      ["A1", "Du cuir (par défaut)", "Un battement souple et ample, comme une chauve-souris."],
      ["A2", "Une voile", "Plus rond et plus gros : on entend l'air qu'elles poussent."],
      ["A3", "Sèches et nerveuses", "Plus petit, plus pointu : on dirait une bestiole."],
    ] },
    { titre: "2. Pendant que tu réfléchis", film: "ailes", texte: "Ils tournent en rond tout ton tour. Avec les ailes que tu as choisies au-dessus.", choix: [
      ["R1", "Tout bas (par défaut)", "On les entend tourner tant qu'ils sont là, bien plus bas qu'en vol."],
      ["R2", "Muettes au repos", "Rien pendant que tu choisis : le premier battement, c'est quand il part vers la carte."],
    ] },
    { titre: "3. Réussi : il traverse la carte", film: "reussi", choix: [
      ["B0", "Rien de plus (actuel)", "La nappe du jeu, seule."],
      ["B1", "Il la déchire (par défaut)", "Le souffle du plongeon, la chair qui cède, puis la pourriture qui bouillonne jusqu'à ce que la carte se retourne."],
      ["B2", "Il la croque", "Un coup de dents : ça craque comme un os, puis des miettes."],
      ["B3", "Elle brûle du dedans", "Un grondement monte avant l'impact, puis un jet de vapeur acide."],
      ["B4", "À peine", "Un souffle court et un petit bruit mouillé."],
    ] },
    { titre: "4. Raté : il se cogne, ils s'enfuient", film: "rate", choix: [
      ["C0", "Rien de plus (actuel)", "La nappe du jeu, seule."],
      ["C1", "Un choc et un petit cri (par défaut)", "Il tape, il geint, il retombe, puis il file en couinant."],
      ["C2", "Dessin animé", "Un « bonk », puis un jouet qui couine. Il fait rire."],
      ["C3", "Du bois et des rats", "Un coup sec sur du bois, puis deux couinements de rat à la fuite."],
      ["C4", "À peine", "Un choc mou et la retombée."],
    ] },
    { titre: "5. Les braises du cube", film: "cube", choix: [
      ["D0", "Rien de plus (actuel)", "La nappe du jeu, seule."],
      ["D1", "On remue des braises (par défaut)", "Le charbon qu'on tisonne, un passage de flamme, puis la carte qui crépite."],
      ["D2", "Un souffle de feu", "Plus large et plus chaud : une flamme qui s'étale."],
      ["D3", "Un sort", "Une montée magique qui éclate quand les braises arrivent sur la carte."],
      ["D4", "À peine", "Seulement un crépitement."],
    ] },
    { titre: "6. Le fantôme du Repenti", film: "fantome", choix: [
      ["E0", "Aucun bruit (actuel)", "« Vision Maudite » est muette."],
      ["E1", "Il aspire l'air et chuchote (par défaut)", "L'air est aspiré par le trou de la carte, des voix passent, puis tout s'évapore."],
      ["E2", "Il rit", "Un souffle, un rire lointain quand sa bouche bouge, puis il s'évapore."],
      ["E3", "Un long râle", "Un seul souffle rauque, du début à la fin."],
      ["E4", "À peine", "Un souffle à l'entrée, un autre à la sortie."],
    ] },
    { titre: "7. Le volume", film: "reussi", texte: "Seulement les nouveaux sons. Ton choix vaut pour toute la page.", choix: [
      ["V1", "Plus discret", ""],
      ["V2", "Comme ça (par défaut)", ""],
      ["V3", "Plus présent", ""],
    ] },
  ];
  const VOLUME = { V1: -5, V2: 0, V3: 4 };
  const page = document.getElementById("os-page");
  page.innerHTML = SECTIONS.map((s, i) => `
    <section data-film="${s.film}" data-n="${i}">
      <h2>${s.titre}</h2>${s.texte ? `<p>${s.texte}</p>` : ""}
      <div class="os-film"><video src="video/${s.film}.mp4" poster="video/${s.film}.jpg" muted playsinline preload="none"></video></div>
      ${s.choix.map(([id, nom, texte]) => `
      <div class="variant" data-id="${id}">
        <div class="vhead"><span class="vid">${id}</span><span class="vname">${nom}</span></div>
        ${texte ? `<p class="vdesc">${texte}</p>` : ""}
        <div class="os-ligne"><button class="os-jouer" type="button">Écouter</button>
          <div class="os-onde"><img alt="" src="audio/v1_${id}.png"><i></i></div></div>
        <p class="os-prises" hidden></p>
      </div>`).join("")}
    </section>`).join("");

  const json = name => fetch(name).then(r => r.json());
  const ready = json("v1.data.json");
  json("v1.sources.json").then(all => Object.entries(all).forEach(([id, list]) => {
    const p = document.querySelector(`.variant[data-id="${id}"] .os-prises`);
    if (!p) return;
    p.hidden = false;
    p.innerHTML = "Prises libres : " + list.map(([title, url, author, license]) =>
      `<a href="${url}" target="_blank" rel="noopener">${title}</a>, ${author} (${license})`).join(" ; ");
  }));

  // What he voted in a section, else what is marked « (par défaut) ».
  const voted = (letter, byDefault) => {
    const liked = [...document.querySelectorAll(`.variant[data-id^="${letter}"]`)].filter(v => v.querySelector(".vote .like.on"));
    return liked.length ? liked[liked.length - 1].dataset.id : byDefault;
  };

  let audio = null, playing = null, music = null, asked = 0;
  const buffers = {};
  const musicBox = document.getElementById("os-musique");
  const load = src => buffers[src] || (buffers[src] = fetch(src).then(r => r.arrayBuffer()).then(b => audio.decodeAudioData(b)));
  const gain = db => Math.pow(10, db / 20);

  function hush() {
    asked++;
    if (music) { try { music.stop(); } catch { /* over */ } music = null; }
    if (!playing) return;
    const p = playing; playing = null;
    p.nodes.forEach(n => { try { n.stop(); } catch { /* over */ } });
    p.film.pause();
    p.film.onended = null;
    p.button.classList.remove("on"); p.button.textContent = "Écouter";
    p.cursor.classList.remove("on");
  }

  // [file, moment in the film, dB, pitch in semitones] for one variant.
  function parts(data, film, id) {
    const F = data.films[film], letter = id[0], list = F.jeu.map(([name, t]) => ["jeu_" + name, t, 0, 0]);
    const volume = letter === "V" ? VOLUME[id] : VOLUME[voted("V", "V2")];
    const wings = data.ailes[letter === "A" ? id : voted("A", "A1")];
    const rest = letter === "R" ? id === "R1" : letter === "A" || voted("R", "R1") === "R1";
    const nudge = [0, 0.8, -0.7, 0.4, -1, 0.6];
    if (wings && id[1] !== "0") {
      const beat = (t, take, db, k) => {
        const pitch = nudge[k % nudge.length];
        list.push([wings.son + "_" + take, t - wings.avance[take - 1] / Math.pow(2, pitch / 12), db + volume, pitch]);
      };
      F.vol.forEach(([t, take, db], k) => beat(t, take, data.niveau_vol + db, k));
      if (rest) F.repos.forEach(([t, take], k) => beat(t, take, data.niveau_repos, k + 2));
    }
    const scene = letter === "V" ? voted("B", "B1") : id;
    if ("BCDE".includes(scene[0]) && scene[1] !== "0") list.push([scene, data.depart, volume, 0]);
    return list;
  }

  async function listen(button) {
    const same = playing && playing.button === button;
    hush();
    if (same) return;
    const mine = asked;
    audio = audio || new (window.AudioContext || window.webkitAudioContext)();
    audio.resume();
    const variant = button.closest(".variant"), section = button.closest("section");
    const film = section.querySelector("video"), cursor = variant.querySelector(".os-onde i");
    playing = { button, film, cursor, nodes: [] };
    button.classList.add("on"); button.textContent = "Arrêter";
    film.preload = "auto";
    const data = await ready;
    const list = parts(data, section.dataset.film, variant.dataset.id);
    const sounds = await Promise.all(list.map(([name]) => load(`audio/v1_${name}.ogg`)));
    const under = musicBox.checked ? await load("../t19-sons/audio/musique.ogg") : null;
    if (mine !== asked) return;
    film.currentTime = 0;
    await film.play().catch(() => {});
    if (mine !== asked) return;
    const zero = audio.currentTime - film.currentTime;
    list.forEach(([, t, db, pitch], i) => {
      const node = audio.createBufferSource(), level = audio.createGain();
      node.buffer = sounds[i]; node.playbackRate.value = Math.pow(2, pitch / 12); level.gain.value = gain(db);
      node.connect(level).connect(audio.destination);
      const late = audio.currentTime - (zero + t);
      if (late > 0) node.start(0, late); else node.start(zero + t);
      playing.nodes.push(node);
    });
    if (under) {
      music = audio.createBufferSource(); music.buffer = under; music.loop = true;
      music.connect(audio.destination); music.start();
    }
    const length = data.films[section.dataset.film].duree;
    cursor.classList.add("on");
    const move = () => {
      if (mine !== asked) return;
      cursor.style.left = Math.min(100, film.currentTime / length * 100) + "%";
      requestAnimationFrame(move);
    };
    move();
    film.onended = () => setTimeout(() => { if (mine === asked) hush(); }, 900);
  }
  document.querySelectorAll(".os-jouer").forEach(b => b.addEventListener("click", () => listen(b)));
  musicBox.addEventListener("change", () => { if (!musicBox.checked && music) { music.stop(); music = null; } });
  window.OS = { parts, ready }; // read by the page's own check
})();
