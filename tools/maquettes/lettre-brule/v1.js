// The films stay on the same instant of the same send; only those on screen play. A sound restarts its film from its first picture.
(() => {
  const LETTER_STARTS = window.LB_START ?? 0.6; // seconds into the film when the letter leaves the table
  const PLACES = [
    ["A1", "candle", "Elle s'allume à la bougie (par défaut)", "Elle file vers la bougie, un coin prend feu à la flamme, puis elle remonte vers toi en brûlant. Le feu vient de quelque part, et elle finit en grand."],
    ["A2", "front", "Elle vient devant toi", "Elle quitte la petite table, arrive en grand et s'enflamme toute seule. Plus direct : une demi-seconde de moins."],
    ["A3", "table", "Elle brûle sur place", "Elle reste où elle est. Discret, rien ne passe devant les cartes, mais à l'écran elle est toute petite."],
  ];
  const SOUNDS = [
    ["S1", "Le papier qui craque (par défaut)", "Le froissement du départ, le souffle quand elle prend, puis un vrai papier qui crépite."],
    ["S2", "Le souffle du feu", "Plus grave et plus rond : on entend surtout la flamme."],
    ["S3", "À peine", "Un crépitement léger, 5 décibels plus bas."],
  ];
  const film = (name, id) => `<video class="lb-film"${name === "table" ? ` style="--pres: 3.4; --ou: 3% 82%"` : name === "front" ? ` style="--ou: 30% 56%"` : ""} src="video/v1_${name}.mp4" poster="captures/v1/${id}.jpg" muted loop playsinline preload="none"></video>`;
  const frame = (id, name, text, inside, more = "") => `
    <div class="variant" data-id="${id}">
      <div class="vhead"><span class="vid">${id}</span><span class="vname">${name}</span></div>
      <p class="vdesc">${text}</p>
      <div class="screen"><div class="stage">${inside}</div></div>${more}
    </div>`;
  document.getElementById("lb-pile").innerHTML = PLACES.map(([id, file, name, text]) => frame(id, name, text, film(file, id))).join("");
  document.getElementById("lb-dort").innerHTML = `<div class="screen"><div class="stage">${film("candle-asleep", "dort")}</div></div>`;
  document.getElementById("lb-sons").innerHTML = SOUNDS.map(([id, name, text]) =>
    frame(id, name, text, film("candle", "A1"), `<button class="lb-ecouter" type="button" data-son="${id}">Écouter</button>`)).join("");

  const films = [...document.querySelectorAll("video.lb-film")];
  const moments = [...document.querySelectorAll(".lb-barre [data-moment]")];
  const slow = document.querySelector("[data-lent]");
  const close = document.querySelector("[data-pres]");
  const asked = new URLSearchParams(location.search), at = asked.get("at");
  const seen = new Set();
  let frozen = at !== null ? +at / 1000 : null;

  function follow(f) {
    f.playbackRate = slow.classList.contains("on") ? 0.25 : 1;
    if (!seen.has(f)) { f.pause(); return; }
    if (f.preload === "none") f.preload = "auto";
    if (frozen === null) { f.play().catch(() => {}); return; }
    f.pause();
    const put = () => { f.currentTime = frozen; };
    if (f.readyState >= 1) put(); else { f.addEventListener("loadedmetadata", put, { once: true }); f.load(); }
  }
  function all() {
    films.forEach(follow);
    moments.forEach(b => b.classList.toggle("on", b.dataset.moment === "" ? frozen === null : frozen === +b.dataset.moment));
  }
  moments.forEach(b => b.addEventListener("click", () => { hush(); frozen = b.dataset.moment === "" ? null : +b.dataset.moment; all(); }));
  slow.addEventListener("click", () => { hush(); slow.classList.toggle("on"); all(); });

  const nearer = on => { close.classList.toggle("on", on); document.body.classList.toggle("lb-pres", on); };
  close.addEventListener("click", () => nearer(!close.classList.contains("on")));
  if (asked.has("pres")) nearer(true);

  // The sounds: Web Audio, at the level the game would play them.
  let audio = null, playing = null;
  const buffers = {};
  function hush() {
    if (!playing) return;
    const p = playing; playing = null;
    p.film.removeEventListener("seeked", p.again); p.film.removeEventListener("timeupdate", p.loop);
    if (p.source) try { p.source.stop(); } catch { /* already over */ }
    p.button.classList.remove("on"); p.button.textContent = "Écouter";
  }
  async function listen(button) {
    const same = playing && playing.button === button;
    hush();
    if (same) return;
    slow.classList.remove("on"); frozen = null; all();
    audio = audio || new AudioContext();
    await audio.resume();
    const id = button.dataset.son;
    buffers[id] = buffers[id] || await audio.decodeAudioData(await (await fetch(`audio/v1_${id}.ogg`)).arrayBuffer());
    const f = button.closest(".variant").querySelector("video");
    const start = () => {
      if (!playing) return;
      if (playing.source) try { playing.source.stop(); } catch { /* already over */ }
      const s = audio.createBufferSource(); s.buffer = buffers[id]; s.connect(audio.destination);
      s.start(audio.currentTime + Math.max(0, LETTER_STARTS - f.currentTime));
      playing.source = s;
    };
    let last = 0;
    const loop = () => { if (f.currentTime < last - 1) start(); last = f.currentTime; };
    playing = { button, film: f, source: null, loop, again: null };
    button.classList.add("on"); button.textContent = "Arrêter";
    f.currentTime = 0;
    await f.play().catch(() => {});
    start();
    f.addEventListener("timeupdate", loop);
  }
  document.querySelectorAll(".lb-ecouter").forEach(b => b.addEventListener("click", () => listen(b)));

  const eye = new IntersectionObserver(list => list.forEach(e => {
    e.isIntersecting ? seen.add(e.target) : seen.delete(e.target);
    if (!e.isIntersecting && playing && playing.film === e.target) hush();
    follow(e.target);
  }), { rootMargin: "120px" });
  films.forEach(f => eye.observe(f));
  // One clock for those on screen: the first one leads (never the one that is listened to).
  setInterval(() => {
    if (frozen !== null || playing) return;
    const on = films.filter(f => seen.has(f) && !f.paused && f.readyState >= 2);
    on.slice(1).forEach(f => { if (Math.abs(f.currentTime - on[0].currentTime) > 0.12) f.currentTime = on[0].currentTime; });
  }, 500);
  all();
})();
