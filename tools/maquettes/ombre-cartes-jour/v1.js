// Today / proposed pictures of the real game: a divider to drag, two tables, a magnifier. Loaded before common/mock.js.
(() => {
  const IMG = "img/v1/";
  const MOMENTS = [
    { id: "peu", name: "Tu regardes le sol", spot: [0.49, 0.7] },
    { id: "face", name: "En face", spot: [0.49, 0.7] },
    { id: "plein", name: "Table pleine", spot: [0.49, 0.7] },
  ];
  const ZOOM = 2.2;
  const params = new URLSearchParams(location.search);
  let moment = params.get("moment") || "peu";
  let magnified = params.get("loupe") !== "0"; // on a phone, the whole screen is too small to judge a shadow
  const frames = [];

  function build(el) {
    const now = el.dataset.look === "X0";
    el.innerHTML = '<div class="stage"><div class="oc-zoom"><img class="oc-neuf" alt=""><div class="oc-cache"><img class="oc-vieux" alt=""></div></div>' +
      '<div class="oc-trait"><span></span></div><b class="oc-g">Aujourd’hui</b><b class="oc-d">Proposé</b></div>';
    const f = { el, now, cut: params.has("cut") ? +params.get("cut") : (now ? 1 : 0), centre: null, dragged: false };
    frames.push(f);
    const stage = el.querySelector(".stage");
    const at = e => { const r = stage.getBoundingClientRect(); return [(e.clientX - r.left) / r.width, (e.clientY - r.top) / r.height]; };
    let start = null;
    if (now) return;
    el.addEventListener("pointerdown", e => { start = at(e); f.dragged = false; el.setPointerCapture(e.pointerId); });
    el.addEventListener("pointermove", e => {
      if (!start) return;
      const p = at(e);
      if (!f.dragged && Math.abs(p[0] - start[0]) < 0.012) return;
      f.dragged = true; f.cut = Math.max(0, Math.min(1, p[0])); place(f);
    });
    el.addEventListener("pointerup", () => {
      if (start && !f.dragged) { f.cut = f.cut > 0.5 ? 0 : 1; place(f); }
      start = null;
    });
    el.addEventListener("pointercancel", () => { start = null; });
  }

  function place(f) {
    const zoom = f.el.querySelector(".oc-zoom"), k = magnified ? ZOOM : 1;
    const [x, y] = magnified ? MOMENTS.find(m => m.id === moment).spot : [0.5, 0.5];
    const cx = Math.max(0.5 / k, Math.min(1 - 0.5 / k, x)), cy = Math.max(0.5 / k, Math.min(1 - 0.5 / k, y));
    zoom.style.transform = `translate(${800 - cx * 1600 * k}px, ${450 - cy * 900 * k}px) scale(${k})`;
    const inside = (f.cut * 1600 - (800 - cx * 1600 * k)) / k;
    f.el.querySelector(".oc-cache").style.width = Math.max(0, Math.min(1600, inside)) + "px";
    const line = f.el.querySelector(".oc-trait");
    line.style.left = f.cut * 1600 + "px";
    line.hidden = f.now;
    f.el.querySelector(".oc-d").hidden = f.now || f.cut > 0.93;
    f.el.querySelector(".oc-g").hidden = f.cut < 0.07;
  }

  function show() {
    for (const f of frames) {
      f.el.querySelector(".oc-vieux").src = `${IMG}${moment}_X0.webp`;
      f.el.querySelector(".oc-neuf").src = `${IMG}${moment}_${f.el.dataset.look}.webp`;
      place(f);
    }
    document.querySelectorAll("[data-moment]").forEach(b => b.classList.toggle("on", b.dataset.moment === moment));
    document.querySelectorAll("[data-loupe]").forEach(b => b.classList.toggle("on", magnified));
  }

  document.querySelectorAll(".oc-duel").forEach(build);
  document.querySelectorAll(".oc-barre").forEach(bar => {
    bar.innerHTML = "<div>" + MOMENTS.map(m => `<button type="button" data-moment="${m.id}">${m.name}</button>`).join("") +
      '<button type="button" data-loupe>Loupe</button></div>';
  });
  document.addEventListener("click", e => {
    const b = e.target.closest("[data-moment]"), l = e.target.closest("[data-loupe]");
    if (b) { moment = b.dataset.moment; show(); }
    if (l) { magnified = !magnified; show(); }
  });
  show();
})();
