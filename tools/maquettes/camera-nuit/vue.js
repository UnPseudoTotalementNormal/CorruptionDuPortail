// The game's night table seen from a leaned camera: real pictures of the same instant, one per degree (90 = straight down)
// and, for the camera that follows the pointer, a 9 x 5 grid of small turns around the table.
// <div class="screen cn-vue" data-scene="turn" data-lean="80" data-mode="lean|slider|follow|turn" data-reach="1"></div>
// lean: goes from today's 90 to its own lean and stays; slider: the reader sets it; follow: turns with the pointer;
// turn: straight down while the others play, leans when it is the player's turn. Pictures: img/<scene>/<lean>.webp, img/<scene>/g<lean>/<row>-<column>.webp
(() => {
  const W = 1600, H = 900, SIDES = [-4, -2.5, -1.5, -.75, 0, .75, 1.5, 2.5, 4], OVERS = [-2.5, -1, 0, 1, 2.5], COLS = SIDES.length, ROWS = OVERS.length;
  const params = new URLSearchParams(location.search);
  const FROZEN = params.has("only");
  const cache = new Map();
  const load = src => {
    let p = cache.get(src);
    if (!p) cache.set(src, p = new Promise(ok => { const i = new Image(); i.onload = () => ok(i); i.onerror = () => ok(null); i.src = src; })), p.then(i => { p.done = i; });
    return p;
  };
  const smooth = k => k * k * (3 - 2 * k);
  const clamp = (v, a, b) => Math.min(b, Math.max(a, v));
  // Where a turn (degrees) falls between two pictures of the grid: [the first one, how far towards the next].
  const between = (turns, d) => { let i = 0; while (i < turns.length - 2 && turns[i + 1] <= d) i++; return [i, clamp((d - turns[i]) / (turns[i + 1] - turns[i]), 0, 1)]; };

  class Vue {
    constructor(el) {
      this.el = el;
      this.scene = el.dataset.scene || "turn";
      this.mode = el.dataset.mode || "lean";
      this.lean = +(el.dataset.lean || 80);
      this.reach = +(el.dataset.reach || 1);
      this.pas = +(el.dataset.pas || 1);               // the slider's pictures: one every so many degrees
      this.still = "seul" in el.dataset;               // one picture, no way back to today
      this.at = FROZEN || this.still || this.mode === "slider" ? this.lean : 90;
      this.u = 0; this.v = 0; this.tu = 0; this.tv = 0;
      this.visible = false; this.held = false; this.touched = 0;
      const stage = document.createElement("div"); stage.className = "stage";
      this.canvas = document.createElement("canvas"); this.canvas.width = W; this.canvas.height = H; this.canvas.className = "cn-toile";
      stage.append(this.canvas); el.append(stage);
      this.ctx = this.canvas.getContext("2d");
      this.label = document.createElement("b"); this.label.className = "cn-angle"; stage.append(this.label);
      if (this.mode === "follow") this.pointer();
      if (this.mode === "lean" && this.lean !== 90 && (!this.still || this.scene !== "turn")) this.compare();
      el.vue = this;
    }
    src(lean) { return `img/${this.scene}/${Math.round(lean)}.webp`; }
    grid(r, c) { return `img/${this.scene}/g${this.lean}/${r}-${c}.webp`; }

    async preload() {
      if (this.ready) return this.ready;
      const list = [];
      if (this.mode === "follow") for (let r = 0; r < ROWS; r++) for (let c = 0; c < COLS; c++) list.push(this.grid(r, c));
      else if (this.mode === "slider") for (let a = 90; a >= 66; a -= this.pas) list.push(this.src(a));
      else if (this.still) list.push(this.src(this.lean), ...(this.scene === "turn" ? [] : [this.src(90)]));
      else for (let a = 90; a >= this.lean; a--) list.push(this.src(a));
      if (this.mode === "turn") list.push(`img/asleep/90.webp`);
      await load(this.mode === "follow" ? this.grid(2, 4) : this.src(Math.round(this.at)));
      this.draw();
      // The grids of the moving camera (not chosen) are out of git: the still picture stands in for them.
      this.ready = Promise.all(list.map(load)).then(all => {
        this.missing = this.mode === "follow" && all.some(i => !i);
        return this.missing ? load(this.src(this.lean)) : null;
      }).then(() => this.draw());
      return this.ready;
    }

    // The real picture kept under the finger: today's view while the button is held.
    compare() {
      const row = document.createElement("div"); row.className = "cn-boutons";
      const today = document.createElement("button"); today.type = "button"; today.textContent = "Maintenir : aujourd’hui";
      const hold = on => { if (this.still) { this.at = on ? 90 : this.lean; this.draw(); } else this.goal = on ? 90 : this.lean; today.classList.toggle("on", on); wake(); };
      today.addEventListener("pointerdown", e => { today.setPointerCapture(e.pointerId); hold(true); });
      for (const n of ["pointerup", "pointercancel", "lostpointercapture"]) today.addEventListener(n, () => hold(false));
      today.addEventListener("contextmenu", e => e.preventDefault());
      row.append(today); this.el.after(row);
    }

    pointer() {
      const move = e => {
        const r = this.el.getBoundingClientRect();
        this.tu = clamp((e.clientX - r.left) / r.width * 2 - 1, -1, 1);
        this.tv = clamp((e.clientY - r.top) / r.height * 2 - 1, -1, 1);
        this.touched = performance.now(); wake();
      };
      this.el.addEventListener("pointermove", move);
      this.el.addEventListener("pointerdown", move);
    }

    draw() {
      const g = this.ctx;
      const put = (src, alpha) => { const e = this.now(src); if (!e) return false; g.globalAlpha = alpha; g.drawImage(e, 0, 0, W, H); return true; };
      if (this.mode === "follow") {
        const [c, fx] = between(SIDES, this.u * this.reach * 4), [r, fy] = between(OVERS, this.v * this.reach * 2.5);
        // Four neighbours laid one over the other: each one's share of what is already there.
        const four = [[r, c, (1 - fx) * (1 - fy)], [r, c + 1, fx * (1 - fy)], [r + 1, c, (1 - fx) * fy], [r + 1, c + 1, fx * fy]].filter(k => k[2] > .001);
        let sum = 0;
        for (const [a, b, w] of four) { sum += w; put(this.grid(a, b), w / sum) || (this.missing && put(this.src(this.lean), 1)); }
      } else {
        const a = Math.floor((this.at + 1e-4) / this.pas) * this.pas, f = (this.at - a) / this.pas;
        put(this.src(a), 1);
        if (f > .001 && a < 90) put(this.src(a + this.pas), f);
        if (this.mode === "turn" && this.night > 0) put(`img/asleep/90.webp`, this.night);
      }
      g.globalAlpha = 1;
      const shown = this.mode === "follow" ? "" : Math.round(this.at) + "°";
      if (this.label.textContent !== shown) this.label.textContent = shown;
    }
    now(src) {
      const p = cache.get(src);
      if (!p) { load(src).then(() => this.draw()); return null; }
      if (!p.done) p.then(i => { if (i) this.draw(); });
      return p.done;
    }

    step(t, dt) {
      if (FROZEN) return false;
      if (this.mode === "follow") {
        // Nobody touches it: the pointer wanders slowly by itself.
        if (t - this.touched > 2500) { this.tu = Math.sin(t / 1900) * .9; this.tv = Math.sin(t / 2700 + 1) * .7; }
        const k = 1 - Math.exp(-dt * 5);
        this.u += (this.tu - this.u) * k; this.v += (this.tv - this.v) * k;
        this.draw(); return true;
      }
      if (this.mode === "turn") {
        const s = (t / 1000) % 9;                       // 3 s asleep, 1.4 s to lean, 3.6 s of turn, 1 s back
        const k = s < 3 ? 0 : s < 4.4 ? smooth((s - 3) / 1.4) : s < 8 ? 1 : 1 - smooth(s - 8);
        this.at = 90 - (90 - this.lean) * k; this.night = clamp(1 - k * 2, 0, 1);
        this.draw(); return true;
      }
      if (this.mode === "lean") {
        const goal = this.goal ?? this.lean;
        const gap = goal - this.at;
        if (Math.abs(gap) < .01) { if (gap) { this.at = goal; this.draw(); } return false; }
        this.at += gap * (1 - Math.exp(-dt * 6)); this.draw(); return true;
      }
      return false;
    }
    set(lean) { this.at = clamp(lean, 66, 90); this.draw(); }
  }

  const vues = [...document.querySelectorAll(".cn-vue")].map(el => new Vue(el));
  let last = 0, running = false;
  function frame(t) {
    const dt = Math.min(.05, (t - last) / 1000); last = t;
    let more = false;
    for (const v of vues) if (v.visible && v.step(t, dt)) more = true;
    running = more;
    if (more) requestAnimationFrame(frame);
  }
  function wake() { if (!running) { running = true; last = performance.now(); requestAnimationFrame(frame); } }
  const eye = new IntersectionObserver(list => {
    for (const e of list) {
      const v = e.target.vue; v.visible = e.isIntersecting;
      if (e.isIntersecting) v.preload().then(wake);
    }
    wake();
  }, { rootMargin: "200px" });
  vues.forEach(v => eye.observe(v.el));

  // The reader's own lean: goes with his votes once he has moved it.
  document.querySelectorAll("[data-regle]").forEach(box => {
    const range = box.querySelector("input"), out = box.querySelector("output");
    const linked = [box.previousElementSibling.vue], inVariant = !!box.closest(".variant");
    const show = () => { out.textContent = range.value + "°"; linked.forEach(v => v.set(+range.value)); };
    range.addEventListener("input", () => { show(); if (inVariant) box.dataset.retour = `inclinaison réglée : ${range.value}°`; });
    box.querySelectorAll("button[data-a]").forEach(b => b.addEventListener("click", () => { range.value = b.dataset.a; show(); if (inVariant) box.dataset.retour = `inclinaison réglée : ${range.value}°`; }));
    show();
  });
})();
