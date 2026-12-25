// Each variant plays the film of its section with its own sound, set by Web Audio at its moment (v1.data.json, seconds of the
// film), and with what is voted in the other sections.
(() => {
  const SECTIONS = [
    { titre: "1. La sonnerie", film: "sonne", choix: [
      ["S0", "Aucun bruit (actuel)", "Le téléphone tremble en silence."],
      ["S1", "La vieille cloche (par défaut)", "Un vrai téléphone allemand des années 50 : clair, métallique, on ne peut pas le rater."],
      ["S2", "Le téléphone à cadran", "Plus rond et plus chaud, un peu moins pressant."],
      ["S3", "La double sonnerie", "Deux coups rapprochés à chaque fois, « dring dring »."],
      ["S4", "Étouffée et grave", "La cloche de S1 descendue, comme derrière une porte. Plus inquiétante."],
    ] },
    { titre: "2. Tu décroches", film: "decroche", choix: [
      ["D0", "Aucun bruit (actuel)", "La sonnerie s'arrête, c'est tout."],
      ["D1", "Un déclic sec", "Court et léger."],
      ["D2", "Un combiné lourd (par défaut)", "On sent le poids du téléphone et la fourche qui remonte."],
      ["D3", "Le combiné qu'on attrape", "Plus de main, moins de mécanique."],
    ] },
    { titre: "3. L'appel se termine", film: "raccroche", choix: [
      ["R0", "Aucun bruit (actuel)", ""],
      ["R1", "Un déclic sec", "Le retour de D1."],
      ["R2", "Un combiné lourd (par défaut)", "Le retour de D2."],
      ["R3", "Posé en deux temps", "Le combiné cherche sa place, puis tombe dedans."],
    ] },
    { titre: "4. La petite table", film: "tout", texte: "À la sortie, puis au retour à la fin.", choix: [
      ["T0", "Aucun bruit (actuel)", ""],
      ["T1", "Elle glisse et se cale (par défaut)", "Du bois qui coulisse, puis un choc sourd quand elle arrive."],
      ["T2", "Elle grince", "Un vieux meuble : ça craque tout du long, puis ça claque."],
      ["T3", "Le choc seul", "Rien pendant qu'elle tourne, on l'entend seulement se caler."],
    ] },
    { titre: "5. Le volume", film: "tout", texte: "Tout l'appel avec tes choix du dessus.", choix: [
      ["V1", "Plus discret", ""],
      ["V2", "Comme ça (par défaut)", ""],
      ["V3", "Plus présent", ""],
    ] },
  ];
  const PAR_DEFAUT = { S: "S1", D: "D2", R: "R2", T: "T1", V: "V2" };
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

  // [file, moment in the film, dB, moment it is cut] for one variant.
  function parts(data, film, id) {
    const F = data.films[film], list = [];
    const pick = letter => id[0] === letter ? id : voted(letter, PAR_DEFAUT[letter]);
    const volume = VOLUME[pick("V")];
    const put = (name, t, until) => { if (t !== undefined && name[1] !== "0") list.push([name, t, volume, until]); };
    if (F.sonne !== undefined) for (let t = F.sonne; t < F.decroche - 0.01; t += data.tour) put(pick("S"), t, F.decroche);
    put(pick("D"), F.decroche);
    put(pick("R"), F.raccroche);
    put(pick("T"), F.table);
    put(pick("T").replace("T", "U"), F.repli);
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
    list.forEach(([, t, db, until], i) => {
      const node = audio.createBufferSource(), level = audio.createGain();
      node.buffer = sounds[i]; level.gain.value = gain(db);
      node.connect(level).connect(audio.destination);
      const late = audio.currentTime - (zero + t);
      if (late > 0) node.start(0, late); else node.start(zero + t);
      if (until !== undefined) node.stop(zero + until);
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
