// The films stay on the same instant; the side table is dragged on the plan, the picture follows (rendered by the game's
// engine for each place of the grid: video/table/<view>_<x>_<ahead>_<height>.jpg).
(() => {
  // ---- the films
  const films = [...document.querySelectorAll("video.jn-film")];
  const moments = [...document.querySelectorAll(".jn-barre [data-moment]")];
  const slow = document.querySelector("[data-lent]");
  const at = new URLSearchParams(location.search).get("at");
  let frozen = at !== null ? +at / 1000 : null;

  function follow() {
    films.forEach(f => {
      f.playbackRate = slow.classList.contains("on") ? 0.35 : 1;
      if (frozen === null) { f.play().catch(() => {}); return; }
      f.pause();
      const put = () => { f.currentTime = frozen; };
      if (f.readyState >= 1) put(); else f.addEventListener("loadedmetadata", put, { once: true });
    });
    moments.forEach(b => b.classList.toggle("on", b.dataset.moment === "" ? frozen === null : frozen === +b.dataset.moment));
  }
  moments.forEach(b => b.addEventListener("click", () => { frozen = b.dataset.moment === "" ? null : +b.dataset.moment; follow(); }));
  slow.addEventListener("click", () => { slow.classList.toggle("on"); follow(); });
  // one clock for all: the first film leads
  setInterval(() => {
    if (frozen !== null) return;
    const lead = films.find(f => !f.paused);
    if (lead) films.forEach(f => { if (f !== lead && f.readyState >= 2 && Math.abs(f.currentTime - lead.currentTime) > 0.12) f.currentTime = lead.currentTime; });
  }, 700);
  // a film out of sight does not play
  new IntersectionObserver(list => list.forEach(e => { if (frozen === null) e.isIntersecting ? e.target.play().catch(() => {}) : e.target.pause(); }), { rootMargin: "200px" })
    .observe(films[0]);
  follow();

  // ---- the side table
  const XS = [-15, -12, -9, 9, 12], AHEAD = [4, 7.5, 11, 15, 20], TOPS = ["basse", "mi-hauteur", "haute"];
  const START = { x: -9, ahead: 11, top: 2 };
  const plan = document.querySelector(".jn-plan"), picture = document.getElementById("jn-table"), back = document.getElementById("jn-retour");
  const height = document.querySelector(".jn-reglage input");
  const views = [...document.querySelectorAll("[data-vue]")];
  const KEY = "jolie-lumiere-v2-table";
  let place = { ...START, ...JSON.parse(localStorage.getItem(KEY) || "{}") }, view = "repos";
  const NS = "http://www.w3.org/2000/svg";
  const draw = (tag, attributes, parent = plan) => {
    const el = document.createElementNS(NS, tag);
    Object.entries(attributes).forEach(([k, v]) => el.setAttribute(k, v));
    parent.appendChild(el);
    return el;
  };
  // the player's chair at the origin, ahead is up; the circle's middle 24 metres ahead
  draw("circle", { cx: 0, cy: -24, r: 24, fill: "none", stroke: "#3a2c22", "stroke-width": .25 });
  draw("circle", { cx: 0, cy: -24, r: 3.6, fill: "#3b2a1f" });
  for (let i = 0; i < 6; i++) {
    const a = i * Math.PI / 3, x = -24 * Math.sin(a), y = -24 + 24 * Math.cos(a);
    const chair = draw("g", { transform: `translate(${x} ${y}) rotate(${-i * 60})` });
    draw("rect", { x: -5, y: -5, width: 10, height: 10, rx: .6, fill: i ? "#2b2019" : "#5a3f2a" }, chair);
    draw("circle", { cx: 0, cy: 0, r: 3.6, fill: i ? "#4a3a2f" : "#c98a4b" }, chair);
  }
  const label = draw("text", { x: 0, y: 8, "text-anchor": "middle", fill: "#cbb9a4", "font-size": 2.6 });
  label.textContent = "Ta chaise";
  const spots = draw("g", {});
  XS.forEach(x => AHEAD.forEach(z => draw("circle", { cx: x, cy: -z, r: .45, fill: "#6d5743" }, spots)));
  const table = draw("g", { style: "cursor:grab" });
  draw("circle", { cx: 0, cy: 0, r: 4.6, fill: "transparent" }, table);
  draw("circle", { cx: 0, cy: 0, r: 2.8, fill: "#e2a45c", stroke: "#fff3da", "stroke-width": .35 }, table);

  const near = (list, v) => list.reduce((a, b) => (Math.abs(b - v) < Math.abs(a - v) ? b : a));
  function show() {
    table.setAttribute("transform", `translate(${place.x} ${-place.ahead})`);
    height.value = place.top;
    picture.src = `video/table/${view}_${place.x}_${place.ahead}_${place.top}.jpg`;
    views.forEach(b => b.classList.toggle("on", b.dataset.vue === view));
    const moved = place.x !== START.x || place.ahead !== START.ahead || place.top !== START.top;
    back.dataset.retour = moved ? `table posée : ${Math.abs(place.x)} à ${place.x < 0 ? "gauche" : "droite"} de la chaise, ${place.ahead} devant, ${TOPS[place.top]}` : "";
    localStorage.setItem(KEY, JSON.stringify(place));
  }
  function drag(e) {
    const m = plan.getScreenCTM().inverse(), p = new DOMPoint(e.clientX, e.clientY).matrixTransform(m);
    place.x = near(XS, p.x); place.ahead = near(AHEAD, -p.y);
    show();
  }
  plan.addEventListener("pointerdown", e => { plan.setPointerCapture(e.pointerId); drag(e); });
  plan.addEventListener("pointermove", e => { if (plan.hasPointerCapture(e.pointerId)) drag(e); });
  height.addEventListener("input", () => { place.top = +height.value; show(); });
  views.forEach(b => b.addEventListener("click", () => { view = b.dataset.vue; show(); }));
  document.querySelector("[data-remettre]").addEventListener("click", () => { place = { ...START }; show(); });
  show();
})();
