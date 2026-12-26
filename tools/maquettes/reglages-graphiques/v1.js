// Before / after pictures of the real game: a divider to drag, moments, a magnifier. Loaded before common/mock.js.
(() => {
  const IMG = "img/v1/";
  const MOMENTS = [
    { id: "tour", name: "Ton tour", spot: [0.46, 0.42] },
    { id: "nuit", name: "Un autre joue", spot: [0.46, 0.42] },
    { id: "survol", name: "Une carte levée", spot: [0.47, 0.4] },
    { id: "jour", name: "Le vote", spot: [0.7, 0.24] },
    { id: "gauche", name: "Tête tournée", spot: [0.5, 0.35] },
  ];
  const params = new URLSearchParams(location.search);
  let moment = params.get("moment") || "tour";
  let magnified = params.get("loupe") === "1";
  const frames = [];

  // <div class="screen rg-duel" data-look="R2" data-moments="tour nuit"> : today on the left, the look on the right.
  function build(el) {
    el.innerHTML = '<div class="stage"><div class="rg-zoom"><img class="rg-neuf" alt=""><div class="rg-cache"><img class="rg-vieux" alt=""></div></div>' +
      '<div class="rg-trait"><span></span></div><b class="rg-g">Aujourd’hui</b><b class="rg-d">' + (el.dataset.droite || "Proposé") + "</b></div>";
    const f = { el, gros: el.dataset.gros !== undefined, cut: params.has("cut") ? +params.get("cut") : (el.dataset.look === "X0" ? 1 : 0.5), centre: null, dragged: false };
    frames.push(f);
    const stage = el.querySelector(".stage");
    const at = e => { const r = stage.getBoundingClientRect(); return [(e.clientX - r.left) / r.width, (e.clientY - r.top) / r.height]; };
    let start = null;
    if (el.dataset.look !== "X0") {
      el.addEventListener("pointerdown", e => { start = at(e); f.dragged = false; el.setPointerCapture(e.pointerId); });
      el.addEventListener("pointermove", e => {
        if (!start) return;
        const p = at(e);
        if (!f.dragged && Math.abs(p[0] - start[0]) < 0.012) return;
        f.dragged = true; f.cut = Math.max(0, Math.min(1, p[0])); place(f);
      });
      const stop = e => {
        if (start && !f.dragged) {
          if (magnified || f.gros) { const p = at(e); f.centre = [f.at[0] + (p[0] - 0.5) / 3, f.at[1] + (p[1] - 0.5) / 3]; } else f.cut = start[0];
          place(f);
        }
        start = null;
      };
      el.addEventListener("pointerup", stop);
      el.addEventListener("pointercancel", () => { start = null; });
    }
    return f;
  }

  function place(f) {
    const zoom = f.el.querySelector(".rg-zoom"), big = magnified || f.gros, k = big ? 3 : 1;
    const m = MOMENTS.find(x => x.id === f.moment);
    const [x, y] = big ? (f.centre || m.spot) : [0.5, 0.5];
    const cx = Math.max(0.5 / k, Math.min(1 - 0.5 / k, x)), cy = Math.max(0.5 / k, Math.min(1 - 0.5 / k, y));
    f.at = [cx, cy];
    zoom.style.transform = `translate(${800 - cx * 1600 * k}px, ${450 - cy * 900 * k}px) scale(${k})`;
    zoom.classList.toggle("gros", k > 1);
    // the divider stays where the finger is: the cut is taken back into the enlarged picture
    const inside = (f.cut * 1600 - (800 - cx * 1600 * k)) / k;
    f.el.querySelector(".rg-cache").style.width = Math.max(0, Math.min(1600, inside)) + "px";
    const line = f.el.querySelector(".rg-trait");
    line.style.left = f.cut * 1600 + "px";
    line.hidden = f.el.dataset.look === "X0";
    f.el.querySelector(".rg-d").hidden = f.el.dataset.look === "X0" || f.cut > 0.93;
    f.el.querySelector(".rg-g").hidden = f.cut < 0.07;
  }

  function show() {
    for (const f of frames) {
      const own = (f.el.dataset.moments || "").split(" ").filter(Boolean);
      const next = own.length && !own.includes(moment) ? own[0] : moment;
      if (next !== f.moment) f.centre = null;
      f.moment = next;
      const base = f.el.dataset.base || "X0", look = f.el.dataset.look;
      f.el.querySelector(".rg-vieux").src = `${IMG}${base}_${next}.webp`;
      f.el.querySelector(".rg-neuf").src = `${IMG}${look}_${next}.webp`;
      place(f);
    }
    document.querySelectorAll("[data-moment]").forEach(b => b.classList.toggle("on", b.dataset.moment === moment));
    document.querySelectorAll("[data-loupe]").forEach(b => b.classList.toggle("on", magnified));
  }

  document.querySelectorAll(".rg-duel").forEach(build);
  document.querySelectorAll(".rg-barre").forEach(bar => {
    const own = (bar.dataset.moments || "").split(" ").filter(Boolean);
    const list = own.length ? MOMENTS.filter(m => own.includes(m.id)) : MOMENTS;
    bar.innerHTML = "<div>" + list.map(m => `<button type="button" data-moment="${m.id}">${m.name}</button>`).join("") +
      (bar.dataset.sansLoupe === undefined ? '<button type="button" data-loupe>Loupe</button>' : "") + "</div>";
  });
  document.addEventListener("click", e => {
    const b = e.target.closest("[data-moment]"), l = e.target.closest("[data-loupe]");
    if (b) { moment = b.dataset.moment; show(); }
    if (l) { magnified = !magnified; frames.forEach(f => { f.centre = null; }); show(); }
  });

  // The shadows are drawn in the picture he chose above: with the floor or without.
  addEventListener("mockforme", e => {
    e.detail.section.querySelectorAll(".rg-duel[data-ombre]").forEach(el => {
      const drawn = { O1: ["O1", "O1p"], O2: ["R2", "R3"], O3: ["O3", "O3p"] }[el.dataset.ombre];
      el.dataset.look = drawn[e.detail.forme === "R3" ? 1 : 0];
    });
    show();
  });
  show();

  const quality = document.getElementById("rg-qualite"), LEVELS = ["Automatique", "Haute", "Normale", "Légère"];
  let level = 0;
  if (quality) quality.addEventListener("click", () => { level = (level + 1) % LEVELS.length; quality.textContent = `‹ ${LEVELS[level]} ›`; });
})();
