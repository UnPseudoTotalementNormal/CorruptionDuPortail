// The day's seated view as a player has it: a loop filmed in the game's engine while the head is at rest, the same room as a
// panorama as soon as the head turns (drag, or the buttons at the top), the real interface over it.
// <div class="stage jl-vue" data-look="L1" [data-clip="video/V2_L1.mp4"] [data-image="video/D1_L1.jpg"]></div>
(() => {
  const PANO = { yaw: 235, pitch: 102.8, rest: 7.34 }, FOV = 54.5, W = 1600, H = 900;
  const rad = d => d * Math.PI / 180;
  const params = new URLSearchParams(location.search);
  const LIMIT = { yaw: 75, up: -24, down: 24 };   // the game's own clamp for the yaw; the picture's reach for the pitch

  // The names over the cats: same height, same size on screen as in the game (AvatarNameplate), 6 seats on a 24 m circle.
  const NAMES = ["Alex", "WOUH2", "WOUH", "momo", "Zouzou"];
  const SEATS = NAMES.map((name, i) => {
    const a = rad(180 + 60 * (i + 1));
    return { name, x: 24 * Math.sin(a), y: 21.915 - 11.275, z: 24 * Math.cos(a) + 24 };
  });
  function project(p, yaw, pitch) {
    const a = rad(yaw), b = rad(PANO.rest + pitch);
    const x = p.x * Math.cos(a) - p.z * Math.sin(a), z = p.z * Math.cos(a) + p.x * Math.sin(a);
    const ahead = z * Math.cos(b) - p.y * Math.sin(b), up = p.y * Math.cos(b) + z * Math.sin(b);
    if (ahead < 1) return null;
    const f = H / 2 / Math.tan(rad(FOV / 2));
    return [W / 2 + f * x / ahead, H / 2 - f * up / ahead];
  }

  // ---- one WebGL canvas for the whole page: it draws a frame's view, the frame keeps a copy
  let gl = null, glCanvas = null, where = null;
  const textures = new Map();
  function initGl() {
    if (glCanvas) return !!gl;
    glCanvas = document.createElement("canvas"); glCanvas.width = W; glCanvas.height = H;
    gl = glCanvas.getContext("webgl", { preserveDrawingBuffer: true, antialias: false });
    if (!gl) return false;
    // The graphics card took the drawing back (phone asleep, busy PC): start again at the next look.
    glCanvas.addEventListener("webglcontextlost", () => { gl = null; glCanvas = null; textures.clear(); });
    const shader = (type, text) => { const s = gl.createShader(type); gl.shaderSource(s, text); gl.compileShader(s); return s; };
    const program = gl.createProgram();
    gl.attachShader(program, shader(gl.VERTEX_SHADER, "attribute vec2 p; varying vec2 q; void main(){ q = p; gl_Position = vec4(p, 0., 1.); }"));
    gl.attachShader(program, shader(gl.FRAGMENT_SHADER, `precision highp float; varying vec2 q; uniform sampler2D t; uniform vec2 look, lens; uniform vec3 span;
      void main(){
        vec3 d = normalize(vec3(q.x * lens.x, q.y * lens.y, 1.));
        float c = cos(look.y), s = sin(look.y);
        d = vec3(d.x, d.y * c - d.z * s, d.z * c + d.y * s);
        float yaw = atan(d.x, d.z) + look.x, pitch = -asin(clamp(d.y, -1., 1.));
        gl_FragColor = texture2D(t, vec2(yaw / span.x + .5, (pitch - span.z) / span.y + .5));
      }`));
    gl.linkProgram(program); gl.useProgram(program);
    gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer());
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW);
    gl.enableVertexAttribArray(0); gl.bindAttribLocation(program, 0, "p"); gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);
    where = n => gl.getUniformLocation(program, n);
    gl.uniform3f(where("span"), rad(PANO.yaw), rad(PANO.pitch), rad(PANO.rest));
    const tall = Math.tan(rad(FOV / 2));
    gl.uniform2f(where("lens"), tall * W / H, tall);
    return true;
  }
  function texture(image) {
    let t = textures.get(image);
    if (t) { textures.delete(image); textures.set(image, t); return t; }
    if (textures.size >= 3) { const [old, tex] = textures.entries().next().value; gl.deleteTexture(tex); textures.delete(old); }
    t = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, t);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGB, gl.RGB, gl.UNSIGNED_BYTE, image);
    for (const [k, v] of [[gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE], [gl.TEXTURE_MIN_FILTER, gl.LINEAR], [gl.TEXTURE_MAG_FILTER, gl.LINEAR]]) gl.texParameteri(gl.TEXTURE_2D, k, v);
    textures.set(image, t);
    return t;
  }
  const images = {};
  const load = src => images[src] || (images[src] = new Promise((ok, no) => { const i = new Image(); i.onload = () => ok(i); i.onerror = no; i.src = src; }));

  // ---- a frame
  class Vue {
    constructor(stage) {
      this.stage = stage;
      this.yaw = 0; this.pitch = 0; this.turned = false; this.visible = false;
      const bare = params.get("nu") || stage.dataset.nu;
      stage.innerHTML = '<img class="jl-poster" alt=""><video class="jl-clip" muted loop playsinline preload="none"></video><canvas class="jl-turn" width="1600" height="900" hidden></canvas>' +
        '<div class="jl-vignette"></div><div class="jl-names"></div>' + (bare ? "" : '<img class="jl-ui" alt="" src="video/hud_shadow.png"><img class="jl-ui" alt="" src="video/hud.png">');
      this.poster = stage.querySelector(".jl-poster"); this.clip = stage.querySelector(".jl-clip"); this.canvas = stage.querySelector(".jl-turn"); this.names = stage.querySelector(".jl-names");
      this.clip.addEventListener("playing", () => { if (!this.turned) this.clip.classList.add("on"); });
      this.names.innerHTML = SEATS.map(s => "<span>" + s.name + "</span>").join("");
      this.show(stage.dataset.look, stage.dataset.clip, stage.dataset.image);
      this.drag();
    }
    /** Another lighting in the same frame. */
    show(look, clip, image) {
      this.look = look;
      this.clip.classList.remove("on");
      this.poster.src = image || "video/" + look + ".jpg";
      this.film = image ? "" : clip || "video/" + look + ".mp4";
      this.pano = "video/" + (this.stage.dataset.pano || look) + "_pano.jpg";
      if (this.clip.getAttribute("src") !== this.film) { if (this.film) this.clip.src = this.film; else this.clip.removeAttribute("src"); }
      if (this.turned) this.draw(); else this.paint();
      this.play();
    }
    play() {
      if (this.visible && !this.turned && this.film) this.clip.play().catch(() => {});
      else this.clip.pause();
    }
    paint() {
      SEATS.forEach((s, i) => {
        const at = project(s, this.yaw, this.pitch), el = this.names.children[i];
        el.hidden = !at || at[0] < -120 || at[0] > W + 120 || at[1] < -30 || at[1] > H;
        if (!el.hidden) el.style.transform = "translate(-50%, -50%) translate(" + at[0].toFixed(1) + "px, " + at[1].toFixed(1) + "px)";
      });
    }
    async draw() {
      if (this.stage.dataset.fixe) return;
      const look = this.look;
      if (!initGl()) return;
      const image = await load(this.pano).catch(() => null);
      if (!image) return this.front();
      if (look !== this.look || !this.turned) return;
      gl.bindTexture(gl.TEXTURE_2D, texture(image));
      gl.uniform2f(where("look"), rad(this.yaw), rad(PANO.rest + this.pitch));
      gl.drawArrays(gl.TRIANGLES, 0, 3);
      this.canvas.getContext("2d").drawImage(glCanvas, 0, 0);
      this.canvas.hidden = false;
      this.paint();
    }
    turn(yaw, pitch) {
      this.yaw = Math.max(-LIMIT.yaw, Math.min(LIMIT.yaw, yaw));
      this.pitch = Math.max(LIMIT.up, Math.min(LIMIT.down, pitch));
      this.turned = true;
      this.clip.pause();
      if (!this.asked) { this.asked = true; requestAnimationFrame(() => { this.asked = false; this.draw(); }); }
    }
    front() {
      this.yaw = this.pitch = 0; this.turned = false;
      this.canvas.hidden = true;
      this.paint(); this.play();
    }
    /** The head goes there smoothly, as with a mouse. */
    go(yaw, pitch, ms = 650) {
      cancelAnimationFrame(this.run);
      const from = [this.yaw, this.pitch], start = performance.now();
      const step = now => {
        const t = Math.min(1, (now - start) / ms), e = t * t * (3 - 2 * t);
        if (t >= 1 && !yaw && !pitch) return this.front();
        this.turn(from[0] + (yaw - from[0]) * e, from[1] + (pitch - from[1]) * e);
        if (t < 1) this.run = requestAnimationFrame(step);
      };
      this.run = requestAnimationFrame(step);
    }
    drag() {
      if (this.stage.dataset.fixe) return;
      let at = null;
      const el = this.stage;
      el.addEventListener("pointerdown", e => { cancelAnimationFrame(this.run); at = { x: e.clientX, y: e.clientY, yaw: this.yaw, pitch: this.pitch, on: false, id: e.pointerId }; if (!images[this.pano]) load(this.pano); });
      el.addEventListener("pointermove", e => {
        if (!at) return;
        const side = el.closest(".jl-couche"), box = el.getBoundingClientRect();
        let dx = e.clientX - at.x, dy = e.clientY - at.y, width = box.width;
        if (side) { [dx, dy] = [dy, -dx]; width = box.height; }
        if (!at.on) { if (Math.abs(dx) < 6 && (e.pointerType !== "mouse" || Math.abs(dy) < 6)) return; at.on = true; el.setPointerCapture(at.id); }
        const k = 85 / width;
        this.turn(at.yaw - dx * k * 1.25, e.pointerType === "mouse" || el.closest(".jl-plein") ? at.pitch - dy * k * 1.25 : at.pitch);
      });
      const end = () => { at = null; };
      el.addEventListener("pointerup", end); el.addEventListener("pointercancel", end);
      el.addEventListener("dragstart", e => e.preventDefault());
    }
  }

  const vues = [...document.querySelectorAll(".jl-vue")].map(s => (s.vue = new Vue(s)));
  const seen = new IntersectionObserver(entries => entries.forEach(e => {
    const v = e.target.vue;
    v.visible = e.isIntersecting;
    if (v.visible && v.stale) { v.stale = false; v.draw(); }
    v.play();
  }), { rootMargin: "200px" });
  vues.forEach(v => seen.observe(v.stage));

  // ---- the head buttons: every frame at once
  const LOOKS = { face: [0, 0], gauche: [-58, 0], droite: [58, 0], haut: [0, -22] };
  let looking = "face";
  const bar = document.querySelector(".jl-barre");
  const mark = () => bar && bar.querySelectorAll("[data-tete]").forEach(b => b.classList.toggle("on", b.dataset.tete === looking));
  if (bar) bar.addEventListener("click", e => {
    const b = e.target.closest("button"); if (!b) return;
    if (b.dataset.tete) {
      looking = b.dataset.tete; mark();
      vues.filter(v => !v.stage.dataset.fixe).forEach(v => {
        if (v.visible) v.go(...LOOKS[looking]);
        else if (looking === "face") v.front();
        else { v.yaw = LOOKS[looking][0]; v.pitch = LOOKS[looking][1]; v.turned = true; v.stale = true; }
      });
    } else if (b.dataset.ui !== undefined) {
      const off = document.body.classList.toggle("jl-sans-ui");
      b.classList.toggle("on", !off);
    }
  });
  mark();

  // ---- a frame alone, as large as the screen (turned on its side on an upright phone)
  let open = null;
  function fitFull() {
    if (!open) return;
    const upright = innerHeight > innerWidth, w = upright ? innerHeight : innerWidth, h = upright ? innerWidth : innerHeight;
    const k = Math.min(w / 16, h / 9), s = open.screen;
    open.box.classList.toggle("jl-couche", upright);
    s.style.width = k * 16 + "px"; s.style.setProperty("--k", k * 16 / W);
  }
  function close() {
    if (!open) return;
    const { screen, box, mark: spot } = open;
    screen.style.width = ""; spot.replaceWith(screen); box.remove(); open = null;
    document.documentElement.style.overflow = "";
    if (document.fullscreenElement) document.exitFullscreen().catch(() => {});
    dispatchEvent(new Event("resize"));
  }
  document.addEventListener("click", e => {
    const b = e.target.closest(".jl-grand"); if (!b) return;
    const screen = b.closest(".variant").querySelector(".screen:not([hidden])");
    const spot = document.createElement("div"); spot.className = "screen"; screen.before(spot);
    const box = document.createElement("div"); box.className = "jl-plein";
    box.innerHTML = '<div class="jl-tour"></div><button type="button" class="jl-fermer">Fermer</button>';
    document.body.appendChild(box); box.querySelector(".jl-tour").appendChild(screen);
    open = { screen, box, mark: spot };
    document.documentElement.style.overflow = "hidden";
    if (box.requestFullscreen) box.requestFullscreen().then(() => fitFull()).catch(() => {});
    fitFull();
    const v = screen.querySelector(".jl-vue"); if (v) { v.vue.visible = true; v.vue.play(); }
    box.querySelector(".jl-fermer").onclick = close;
  });
  addEventListener("keydown", e => { if (e.key === "Escape") close(); });
  document.addEventListener("fullscreenchange", () => { if (!document.fullscreenElement && open) close(); });
  addEventListener("resize", () => requestAnimationFrame(fitFull));

  // captures: ?only=L1&yaw=-58&pitch=0
  if (params.get("yaw") || params.get("pitch")) vues.forEach(v => { if (!params.get("only") || v.stage.closest(".variant").dataset.id === params.get("only")) v.turn(+(params.get("yaw") || 0), +(params.get("pitch") || 0)); });
  window.jlVues = vues;
})();
