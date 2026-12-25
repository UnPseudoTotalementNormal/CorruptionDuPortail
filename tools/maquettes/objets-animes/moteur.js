// The night table of the game with its objects moving on it. The background is a real capture (objects taken off), the
// objects are Alex's models, seen by the game's own camera: 70 degrees, 15.01 units straight above the table.
// Everything is a function of the time t, so a step, the slow motion and ?at= show exactly the same thing.
import * as THREE from "three";
import { GLTFLoader } from "./trois/GLTFLoader.js";
import { clone } from "./trois/utils/SkeletonUtils.js";
export { THREE };

export const H = 15.01, UN = 2 * H * Math.tan(35 * Math.PI / 180) / 900;           // world units per pixel of the 1600 x 900 screen
export const V = (x = 0, y = 0, z = 0) => new THREE.Vector3(x, y, z);
export const P = (x, y, h = 0) => { const k = UN * (H - h) / H; return V((x - 800) * k, h, (y - 450) * k); }; // screen pixel at a height
export const clamp = (x, a = 0, b = 1) => Math.min(b, Math.max(a, x));
export const seg = (t, a, b) => clamp((t - a) / (b - a));
export const lisse = x => x * x * (3 - 2 * x);
export const s = (t, a, b) => lisse(seg(t, a, b));                                  // smooth 0 -> 1 between a and b
export const sort = x => 1 - Math.pow(1 - x, 3), entre = x => x * x * x;
export const bosse = (t, a, b) => { const x = seg(t, a, b); return Math.sin(Math.PI * x); };
export const mix = (a, b, k) => a + (b - a) * k;
export const hash = n => { const x = Math.sin(n * 127.1 + 11.7) * 43758.5453; return x - Math.floor(x); };
export const bez = (a, b, c, k) => V().copy(a).multiplyScalar((1 - k) * (1 - k)).addScaledVector(b, 2 * k * (1 - k)).addScaledVector(c, k * k);
const ICI = new URL(".", import.meta.url).href, HAUT = V(0, 1, 0);

// ---------------------------------------------------------------- loading
const charge = new GLTFLoader(), texs = {}, modeles = {};
export const tex = (n, srgb = true) => texs[n] || (texs[n] = new Promise((ok, no) => new THREE.TextureLoader().load(ICI + n, t => {
  t.flipY = !n.startsWith("tex/"); if (srgb) t.colorSpace = THREE.SRGBColorSpace; t.anisotropy = 4; ok(t); }, null, () => no(new Error(n)))));
const modele = n => modeles[n] || (modeles[n] = new Promise((ok, no) => charge.load(ICI + "modeles/" + n + ".glb", ok, null, () => no(new Error(n)))));
export const image = n => new Promise((ok, no) => { const i = new Image(); i.onload = () => ok(i); i.onerror = () => no(new Error(n)); i.src = ICI + n; });

// ---------------------------------------------------------------- one renderer for every frame of the page
let rendu;
const CARTES = 1, OBJETS = 2, LUEURS = 3, VOISINS = 4;
export const couche = { CARTES, OBJETS, LUEURS, VOISINS };
export const enCouche = (o, n) => { o.traverse(x => x.layers.set(n)); return o; };

const rond = (stops) => { const c = document.createElement("canvas"); c.width = c.height = 128; const g = c.getContext("2d"), q = g.createRadialGradient(64, 64, 0, 64, 64, 64); stops.forEach(([p, k]) => q.addColorStop(p, k)); g.fillStyle = q; g.fillRect(0, 0, 128, 128); const t = new THREE.CanvasTexture(c); t.colorSpace = THREE.SRGBColorSpace; return t; };
let ROND, OMBRE;

const NOISE = `
float h1(vec2 p){ return fract(sin(dot(p, vec2(127.1,311.7)))*43758.5453); }
float vn(vec2 p){ vec2 i=floor(p), f=fract(p); f=f*f*(3.-2.*f); return mix(mix(h1(i),h1(i+vec2(1,0)),f.x),mix(h1(i+vec2(0,1)),h1(i+vec2(1,1)),f.x),f.y); }
float fbm(vec2 p){ float a=.5,s=0.; for(int i=0;i<4;i++){ s+=a*vn(p); p=p*2.03+7.1; a*=.5; } return s; }`;

export class Scene {
  constructor() {
    this.s = new THREE.Scene();
    const a = new THREE.HemisphereLight("#ffe2c4", "#5a3324", 1.55), lampe = new THREE.DirectionalLight("#ffe0bd", 2.1);
    lampe.position.set(-1.5, 12, -3.2); this.bougie = new THREE.PointLight("#ff9a45", 26, 12, 1.6); this.bougie.position.copy(P(1034, 660, 1.6));
    [a, lampe, this.bougie].forEach(l => { l.layers.enableAll(); this.s.add(l); });
    this.halo = 1; this.voisins = null; this.maj = []; this.ombres = [];
  }
  add(o, n = OBJETS) { enCouche(o, n); this.s.add(o); return o; }
  // soft shadow on the table: `sol` puts it under a world position, wider and paler as the object rises, away from the lamp
  ombre(r = 1) {
    const m = new THREE.Mesh(new THREE.PlaneGeometry(1, 1), new THREE.MeshBasicMaterial({ map: OMBRE, transparent: true, depthTest: false, depthWrite: false }));
    m.rotation.x = -Math.PI / 2; m.renderOrder = 20; this.add(m, CARTES);
    return (p, k = 1, e = 1) => { const h = Math.max(0, p.y), l = r * e * (3.5 + h * .34); m.position.set(p.x + .12 + h * .20, .08, p.z + .16 + h * .24); m.scale.set(l, l, 1); m.material.opacity = k * .85 / (1 + h * .30); m.visible = k > .01; };
  }
  lueur(col = "#ff2a14") {
    const m = new THREE.Sprite(new THREE.SpriteMaterial({ map: ROND, color: col, blending: THREE.AdditiveBlending, depthTest: false, depthWrite: false, transparent: true })); this.add(m, LUEURS);
    return (p, r, k = 1) => { m.position.copy(p); m.scale.set(r, r, 1); m.material.opacity = Math.max(0, k); m.visible = k > .004; };
  }
  // points placed one by one: .set(i, position, size in world units, strength)
  points(n, col = "#ff4a22", fumee = false) {
    const g = new THREE.BufferGeometry(), p = new Float32Array(n * 3), q = new Float32Array(n * 2), c = new THREE.Color(col);
    g.setAttribute("position", new THREE.BufferAttribute(p, 3)); g.setAttribute("q", new THREE.BufferAttribute(q, 2));
    const m = new THREE.ShaderMaterial({ transparent: true, depthTest: false, depthWrite: false, blending: THREE.AdditiveBlending, uniforms: { px: { value: 1 }, c: { value: c } },
      vertexShader: `attribute vec2 q; uniform float px; varying float a; void main(){ a=q.y; vec4 v=modelViewMatrix*vec4(position,1.); gl_PointSize=max(1.,q.x*px/-v.z); gl_Position=projectionMatrix*v; }`,
      fragmentShader: `uniform vec3 c; varying float a; void main(){ if(a<=0.) discard; float d=length(gl_PointCoord-.5)*2.; float k=${fumee ? "pow(max(0.,1.-d),1.4)*.55" : "pow(max(0.,1.-d),2.)*1.6"}; gl_FragColor=vec4(mix(c,vec3(1.,.86,.6),${fumee ? "0." : "pow(max(0.,1.-d*1.7),2.)"})*k*a,1.);
#include <colorspace_fragment>
}` });
    const o = new THREE.Points(g, m); o.frustumCulled = false; this.add(o, LUEURS); this.maj.push(px => m.uniforms.px.value = px);
    return { n, set(i, v, r, k) { p[i * 3] = v.x; p[i * 3 + 1] = v.y; p[i * 3 + 2] = v.z; q[i * 2] = r; q[i * 2 + 1] = k; }, fin() { g.attributes.position.needsUpdate = g.attributes.q.needsUpdate = true; } };
  }
}

// ---------------------------------------------------------------- a card of the table: its two real faces, and what eats it
const CARTE_F = `uniform sampler2D map; uniform float veine, trou, chaud, t, k; uniform vec2 centre; uniform vec3 crocs[4]; varying vec2 u; ${NOISE}
void main(){
  vec4 b=texture2D(map,u); vec2 p=(u-.5)*vec2(1.,1.39); vec3 c=b.rgb;
  float d=length(p-centre), n=fbm(p*7.+3.), r=1.-abs(2.*fbm(p*4.6+vec2(n*1.5,n))-1.), r2=1.-abs(2.*fbm(p*10.+vec2(n,5.))-1.); r=pow(r,26.)+.35*pow(r2,20.);
  float va=smoothstep(veine*1.15+.02,veine*1.15-.22,d+.22*(n-.5))*step(.001,veine);
  c=mix(c,mix(vec3(.030,.0,.004),vec3(.085,.004,.006),n),va*.80*k); c+=vec3(.95,.045,.02)*r*.95*va*k*(.72+.28*sin(t*8.-d*16.));
  float bord=smoothstep(.10,.0,abs(d-(veine*1.15-.08)))*step(.02,veine)*step(veine,.98); c+=vec3(1.,.10,.03)*bord*.30*k;
  float a=atan(p.y-centre.y,p.x-centre.x), tr=trou*(1.+.10*sin(a*5.+t*7.)+.06*sin(a*9.-t*11.));
  if(trou>.002){ float in_=smoothstep(tr,tr-.03,d); float sp=fbm(vec2(a*1.4+d*9.-t*3.,d*7.)); c=mix(c,mix(vec3(.02,0.,0.),vec3(.45,.02,.01),sp*smoothstep(0.,tr,d)),in_); c+=vec3(1.,.2,.06)*smoothstep(.05,.0,abs(d-tr))*1.2; }
  for(int i=0;i<4;i++){ vec3 q=crocs[i]; if(q.z<=.002) continue; vec2 e=p-q.xy; float an=atan(e.y,e.x), l=length(e), rr=q.z*(1.-.13*abs(sin(an*5.+float(i)))); float in_=smoothstep(rr,rr-.012,l);
    c=mix(c,mix(vec3(.03,0.,0.),vec3(.34,.012,.008),fbm(p*13.+t*.7)),in_); c+=vec3(1.,.18,.06)*smoothstep(.022,.0,abs(l-rr))*.7; }
  c+=vec3(1.,.08,.03)*chaud*.45;
  gl_FragColor=vec4(c,b.a);
  #include <colorspace_fragment>
}`;
export async function carte(sc, dos, face, x, y) {
  const [d, f] = await Promise.all([tex("img/" + dos + ".webp"), tex("img/" + face + ".webp")]);
  const l = d.image.width * UN, h = d.image.height * UN, g = new THREE.Group(), geo = new THREE.PlaneGeometry(l, h), us = [];
  const mat = map => { const u = { map: { value: map }, veine: { value: 0 }, trou: { value: 0 }, chaud: { value: 0 }, t: { value: 0 }, k: { value: 1 }, centre: { value: new THREE.Vector2() }, crocs: { value: [0, 1, 2, 3].map(() => V()) } }; us.push(u);
    return new THREE.ShaderMaterial({ uniforms: u, transparent: true, vertexShader: "varying vec2 u; void main(){ u=uv; gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.); }", fragmentShader: CARTE_F }); };
  const a = new THREE.Mesh(geo, mat(d)), b = new THREE.Mesh(geo, mat(f)); a.rotation.x = -Math.PI / 2; b.rotation.set(Math.PI / 2, 0, Math.PI); a.position.y = .012; b.position.y = -.012; g.add(a, b);
  sc.add(g, CARTES); const o = sc.ombre(1.35), base = P(x, y, .04);
  return { g, base, l, h, pose({ tourne = 0, h: mont = 0, rx = 0, rz = 0, dx = 0, dz = 0, ech = 1, veine = 0, trou = 0, chaud = 0, k = 1, crocs = [], cx = 0, cy = 0, t = 0 } = {}) {
    g.position.set(base.x + dx, base.y + mont, base.z + dz); g.rotation.set(rx, 0, rz + tourne * Math.PI); g.scale.setScalar(ech); o(V(base.x + dx, mont, base.z + dz), clamp(mont * 1.4) * .9, 1.25);
    us.forEach((u, i) => { u.veine.value = veine; u.trou.value = trou; u.chaud.value = chaud; u.k.value = k; u.t.value = t; u.centre.value.set(i ? -cx : cx, cy); u.crocs.value.forEach((v, j) => crocs[j] ? v.set(...crocs[j]) : v.set(0, 0, 0)); }); } };
}

// ---------------------------------------------------------------- the actors
const qFace = new THREE.Quaternion().setFromAxisAngle(V(1, 0, 0), -Math.PI / 2);     // lying on its back: its face looks at the camera, its head up the screen
export function orient(o, { penche = 0, vers = V(0, 0, -1), tour = 0, roulis = 0 } = {}) { // leans its face toward `vers` (90 degrees: flies that way, 180: face down)
  const d = V(vers.x, 0, vers.z); if (d.lengthSq() < 1e-6) d.set(0, 0, -1); d.normalize();
  o.quaternion.setFromAxisAngle(V().crossVectors(HAUT, d), penche).multiply(new THREE.Quaternion().setFromAxisAngle(HAUT, tour)).multiply(qFace);
  if (roulis) o.quaternion.multiply(new THREE.Quaternion().setFromAxisAngle(V(0, 0, 1), roulis));
}

// Poyo, 25/12: « Les ailes battent beaucoup trop vite ». .48 = the tempo Alex animated them at (0.7 beat a second at rest).
const TEMPO_AILES = .48;
export async function corrupteur(sc, taille = 1.35) {
  const [g, map] = await Promise.all([modele("corrupteur"), tex("tex/corrupteur.webp")]);
  const m = clone(g.scene), o = new THREE.Group(), plan = new THREE.Plane(V(0, 1, 0), 99), morphs = []; o.add(m); m.scale.setScalar(taille / 4.3);
  const peau = new THREE.MeshStandardMaterial({ map, roughness: .55, side: THREE.DoubleSide, clippingPlanes: [plan] }), noir = new THREE.MeshStandardMaterial({ color: "#060505", roughness: .12, clippingPlanes: [plan] });
  m.traverse(x => { if (!x.isMesh) return; x.frustumCulled = false; x.material = /eye/i.test(x.name + x.material.name) ? noir : peau; if (x.morphTargetInfluences) morphs.push(x); });
  const mx = new THREE.AnimationMixer(m), clip = g.animations[0]; if (clip) mx.clipAction(clip).play();
  sc.add(o); const om = sc.ombre(taille * .62);
  return { o, m, taille, duree: clip ? clip.duration : 1, pose(p, { bouche = .5, ailes = 0, ech = 1, coupe = null, ombre = 1, vu = true, ...r } = {}) {
    o.visible = vu; o.position.copy(p); orient(o, r); if (Array.isArray(ech)) o.scale.set(...ech); else o.scale.setScalar(ech); plan.constant = coupe === null ? 99 : -coupe;
    morphs.forEach(x => x.morphTargetInfluences[0] = clamp(1 - bouche, -.15, 1)); mx.setTime((((ailes * TEMPO_AILES) % 1) + 1) % 1 * (clip ? clip.duration : 1)); om(p, vu ? ombre : 0, Array.isArray(ech) ? ech[0] : ech); } };
}

export async function crane(sc) {
  const [g, map, n] = await Promise.all([modele("crane"), tex("tex/crane.webp"), tex("tex/crane_n.webp", false)]);
  const m = clone(g.scene), o = new THREE.Group(); o.add(m); m.scale.setScalar(2.1 / 2.173);
  const mat = new THREE.MeshStandardMaterial({ map, normalMap: n, roughness: .42 }); m.traverse(x => { if (x.isMesh) x.material = mat; }); sc.add(o);
  const nuit = new THREE.Mesh(new THREE.SphereGeometry(.62, 20, 16), new THREE.MeshBasicMaterial({ color: "#120302" })); nuit.scale.set(1, .95, 1.05); nuit.position.set(0, -.12, .05); o.add(nuit); enCouche(o, OBJETS);
  const om = sc.ombre(.95), y1 = sc.lueur("#ff1a0c"), y2 = sc.lueur("#ff1a0c"), c1 = sc.lueur("#ffb27a"), c2 = sc.lueur("#ffb27a"), l = new THREE.PointLight("#ff2010", 0, 5, 1.6); l.layers.enableAll(); sc.s.add(l);
  return { o, mat, pose(p, { yeux = 1, terne = 0, ech = 1, ombre = 1, ...r } = {}) {
    o.position.copy(p); orient(o, r); if (Array.isArray(ech)) o.scale.set(...ech); else o.scale.setScalar(ech); o.updateMatrixWorld(true); mat.color.setScalar(.72 * (1 - terne * .55));
    const f = clamp(V(0, 0, 1).applyQuaternion(o.quaternion).dot(V(0, H, 0).sub(p).normalize()) * 1.6 - .15);
    [[-.37, y1, c1], [.37, y2, c2]].forEach(([x, a, b]) => { const e = o.localToWorld(V(x, .05, .78)); a(e, 1.0 * (.7 + .45 * yeux), .85 * yeux * f); b(e, .34 + .16 * yeux, clamp(yeux * 1.4, 0, 1.6) * f); });
    l.position.copy(o.localToWorld(V(0, .05, 1.5))); l.intensity = 2.2 * yeux * f; om(p, ombre, Array.isArray(ech) ? ech[0] : ech); } };
}

export async function fantome(sc) {
  const g = await modele("crane"), m = clone(g.scene), o = new THREE.Group(), plan = new THREE.Plane(V(0, 1, 0), 99); o.add(m); m.scale.setScalar(2.1 / 2.173);
  const u = { a: { value: 0 }, t: { value: 0 }, fond: { value: 0 }, mm: { value: new THREE.Matrix4() } };
  const mat = new THREE.ShaderMaterial({ uniforms: u, transparent: true, depthWrite: false, clipping: true, clippingPlanes: [plan],
    vertexShader: `#include <clipping_planes_pars_vertex>
varying vec3 n,v,l; uniform float t; uniform mat4 mm; void main(){ l=(mm*vec4(position,1.)).xyz; vec3 q=position; q.x+=.035*sin(q.y*6.+t*7.); vec4 mvPosition=modelViewMatrix*vec4(q,1.); n=normalize(normalMatrix*normal); v=normalize(-mvPosition.xyz); gl_Position=projectionMatrix*mvPosition;
#include <clipping_planes_vertex>
}`,
    fragmentShader: `#include <clipping_planes_pars_fragment>
varying vec3 n,v,l; uniform float a,t,fond; ${NOISE}
void main(){
#include <clipping_planes_fragment>
  float f=pow(1.-abs(dot(normalize(n),v)),1.5), w=fbm(l.xy*3.+vec2(0.,-t*1.3)); float k=(.16+f*1.15)*(.55+.75*w)*smoothstep(fond-.05,fond+.35,w+.35);
  vec2 e=vec2(abs(l.x)-.38,l.y-.05); float oeil=smoothstep(.27,.12,length(e*vec2(1.,1.25)))*step(.2,l.z); float nez=smoothstep(.17,.07,length(vec2(l.x,l.y+.42)*vec2(1.,.85)))*step(.3,l.z);
  vec3 c=mix(vec3(.75,.03,.02),vec3(1.,.42,.26),f)*k; c*=1.-.85*max(oeil,nez); gl_FragColor=vec4(c*a,1.);
  #include <colorspace_fragment>
}`, blending: THREE.AdditiveBlending });
  const plein = mat.clone(); plein.uniforms = u; plein.clippingPlanes = [plan]; plein.colorWrite = false; plein.depthWrite = true; plein.blending = THREE.NoBlending; const ms = []; m.traverse(x => { if (x.isMesh) ms.push(x); });
  ms.forEach(x => { x.updateMatrix(); u.mm.value.copy(x.matrix); x.material = mat; x.renderOrder = 2; const d = new THREE.Mesh(x.geometry, plein); d.renderOrder = 1; d.position.copy(x.position); d.quaternion.copy(x.quaternion); d.scale.copy(x.scale); x.parent.add(d); }); sc.add(o, LUEURS);
  const yx = [-.37, .37].map(x => [x, sc.lueur("#ff3a18"), sc.lueur("#ffe2b0")]);
  return { o, pose(p, { yeux = 1, a = 1, t = 0, fond = 0, ech = 1, coupe = null, ...r } = {}) { o.visible = a > .005; o.position.copy(p); orient(o, r); if (Array.isArray(ech)) o.scale.set(...ech); else o.scale.setScalar(ech); u.a.value = a; u.t.value = t; u.fond.value = fond; o.updateMatrixWorld(true); yx.forEach(([x, g, b]) => { const e = o.localToWorld(V(x, .03, .72)), k = yeux * a * (1 - fond) * (coupe !== null && e.y < coupe ? 0 : 1) * o.scale.x; g(e, .95 * o.scale.x, .75 * k); b(e, .32 * o.scale.x, .9 * k); }); plan.constant = coupe === null ? 99 : -coupe; } };
}
// an invisible card that hides the lights passing under it
export function cache(sc, c) { const m = new THREE.Mesh(new THREE.PlaneGeometry(c.l, c.h), new THREE.MeshBasicMaterial({ colorWrite: false, side: THREE.DoubleSide })); m.rotation.x = -Math.PI / 2; m.renderOrder = -5; const g = new THREE.Group(); g.add(m); sc.add(g, LUEURS); return () => { g.position.copy(c.g.position); g.rotation.copy(c.g.rotation); }; }

export async function cube(sc) {
  const [g, map, e, n] = await Promise.all([modele("cube"), tex("tex/cube.webp"), tex("tex/cube_e.webp"), tex("tex/cube_n.webp", false)]);
  const o = new THREE.Group(), m = clone(g.scene); o.add(m); m.scale.setScalar(2.2 / 3.23);
  const mat = new THREE.MeshStandardMaterial({ map, normalMap: n, roughness: .7, emissive: "#ff0d06", emissiveMap: e, emissiveIntensity: 1 }), ps = [];
  mat.onBeforeCompile = c => { c.fragmentShader = c.fragmentShader.replace("#include <map_fragment>", `#include <map_fragment>
    float fend=max(texture2D(emissiveMap,vMapUv).r,smoothstep(.42,.62,dot(diffuseColor.rgb,vec3(.4,.3,.3)))); diffuseColor.rgb*=mix(vec3(.85),vec3(.05,.012,.012),fend);`); };
  m.traverse(x => { if (x.isMesh) { x.material = mat; x.geometry.computeBoundingBox(); const c = x.geometry.boundingBox.getCenter(V()); ps.push({ x, p: x.position.clone(), q: x.quaternion.clone(), d: x.position.clone().add(c).normalize(), n: x.geometry.attributes.position.count, i: ps.length }); } });
  ps.sort((a, b) => b.n - a.n); const pierres = ps.filter((x, i) => i > 0);
  sc.add(o); const om = sc.ombre(1.05), aura = sc.lueur("#ff1408"), coeur = sc.lueur("#ff8a5a"), sol = sc.lueur("#ff1a08"), l = new THREE.PointLight("#ff1a0a", 0, 7, 1.5); l.layers.enableAll(); sc.s.add(l);
  return { o, mat, pierres, pose(p, { eclat = .4, ouvre = 0, t = 0, tour = .44, bascule = 0, ech = 1, libre = null, ombre = 1 } = {}) {
    o.position.copy(p); o.rotation.set(bascule, tour, 0); o.scale.setScalar(ech); mat.emissive.setRGB(1, .012 + .05 * clamp(eclat - 1.3), .008 + .03 * clamp(eclat - 1.3)); mat.emissiveIntensity = eclat * 3.4;
    pierres.forEach((r, i) => { const k = .55 + hash(i) * .9, w = Math.sin(t * (1.1 + hash(i + 40)) + i * 2.1); r.x.position.copy(r.p).addScaledVector(r.d, ouvre * k * (.85 + .15 * w) + .012 * w * eclat); r.x.quaternion.copy(r.q).multiply(new THREE.Quaternion().setFromAxisAngle(V(hash(i) - .5, hash(i + 9) - .5, hash(i + 5) - .5).normalize(), ouvre * w * .35)); r.x.scale.setScalar(1); if (libre) libre(r, i, o); });
    aura(p, 4.2 + eclat * 1.4, .30 * eclat); coeur(p, 1.5 + ouvre * .9, .5 * clamp(eclat - .8, 0, 1.4)); sol(V(p.x, .05, p.z), 8, .13 * eclat); l.position.set(p.x, p.y + 1.6, p.z); l.intensity = 6 * eclat; om(p, ombre, ech); } };
}

// the glitch lives in the object's own texture: blocks jump, bands slip, some tiles show the « missing » pattern
export async function totem(sc) {
  const [g, map, e] = await Promise.all([modele("totem"), tex("tex/totem.webp"), tex("tex/totem_e.webp")]);
  const o = new THREE.Group(), m = clone(g.scene); o.add(m); m.scale.setScalar(2.4 / 12.923); map.wrapS = map.wrapT = e.wrapS = e.wrapT = THREE.RepeatWrapping;
  const u = { fort: { value: 0 }, graine: { value: 0 }, tuiles: { value: 0 }, vide: { value: 0 } };
  const mat = new THREE.MeshStandardMaterial({ map, roughness: .6, emissive: "#ffffff", emissiveMap: e, emissiveIntensity: 2.2, side: THREE.DoubleSide });
  mat.onBeforeCompile = c => { Object.assign(c.uniforms, u);
    c.vertexShader = c.vertexShader.replace("#include <common>", "#include <common>\nuniform float fort,graine; varying vec3 vL; float hh(float n){ return fract(sin(n*91.7+3.1)*4758.5453); }")
      .replace("#include <begin_vertex>", "#include <begin_vertex>\nvL=position; float bd=floor(position.y*1.1); float hb=hh(bd+graine*7.); transformed.x+=(hb>.45?(hh(bd*3.+graine)-.5)*5.5*fort:0.); transformed.z+=(hb>.7?(hh(bd*5.+graine)-.5)*4.*fort:0.);");
    c.fragmentShader = c.fragmentShader.replace("#include <common>", `#include <common>\nuniform float fort,graine,tuiles,vide; varying vec3 vL; float h2(vec2 p){ return fract(sin(dot(p,vec2(127.1,311.7))+graine*17.3)*43758.5453); }`)
      .replace("#include <map_fragment>", `vec2 gu=vMapUv; vec2 bl=floor(vL.xy*vec2(1.25,1.25)+vL.z*.6); float hbk=h2(bl); bool gl=hbk<tuiles; if(gl) gu=fract(gu+vec2(h2(bl+3.1),h2(bl+7.7))); vec4 tx=texture2D(map,gu); if(gl){ tx.r=texture2D(map,gu+.03*fort).r; tx.b=texture2D(map,gu-.03*fort).b; }
        diffuseColor*=tx;`)
      .replace("#include <emissivemap_fragment>", `vec4 em=texture2D(emissiveMap,gu); totalEmissiveRadiance*=em.rgb; float hv=h2(bl+21.); if(hv<vide){ vec2 pc=floor(vL.xy*5.+vL.z*5.); float ck=mod(pc.x+pc.y,2.); vec3 k=hv<vide*.4?mix(vec3(.02),vec3(.95,.0,.75),ck):(hv<vide*.7?mix(vec3(.55,.42,.85),vec3(.95,.93,1.),step(.5,h2(pc))):mix(vec3(.02),vec3(1.,.42,.02),step(.55,h2(pc+2.)))); diffuseColor.rgb=k*.5; totalEmissiveRadiance=k*.75; }`); };
  m.traverse(x => { if (x.isMesh) x.material = mat; }); sc.add(o); const om = sc.ombre(.8), au = sc.lueur("#ff7a1c");
  return { o, u, pose(p, { fort = 0, graine = 0, tuiles = 0, vide = 0, lum = 1, tour = 0, ech = 1, ...r } = {}) { o.position.copy(p); o.rotation.set(r.rx || 0, tour, r.rz || 0); o.scale.setScalar(ech); u.fort.value = fort; u.graine.value = graine; u.tuiles.value = tuiles; u.vide.value = vide; mat.emissiveIntensity = 2.2 * lum; om(V(p.x, .3, p.z), 1); au(p, 3.6, .16 * lum); } };
}

// ---------------------------------------------------------------- slime and seaweed (Ugès)
export async function objet(sc, nom, { map, taille, dim, mat = {}, rot = [0, 0, 0] }) {
  const g = await modele(nom), o = new THREE.Group(), m = clone(g.scene), h = new THREE.Group(); h.add(m); h.rotation.set(...rot); o.add(h); m.scale.setScalar(taille / dim);
  const t = map ? await tex("tex/" + map + ".webp") : null, mt = new THREE.MeshStandardMaterial({ map: t, roughness: .6, ...mat });
  m.traverse(x => { if (x.isMesh) x.material = typeof mat.par === "function" ? mat.par(x, mt) || mt : mt; }); sc.add(o); const om = sc.ombre(taille * .42);
  return { o, m, mt, pose(p, k = 1) { o.position.copy(p); om(p, k); } };
}
export function bave(sc, ob, { col = "#8db52a", couvre = .50, ep = .03 } = {}) {
  const u = { t: { value: 0 }, couvre: { value: couvre }, ep: { value: ep }, col: { value: new THREE.Color(col) } };
  const mat = new THREE.ShaderMaterial({ uniforms: u, transparent: true, depthWrite: false,
    vertexShader: `uniform float t,ep; varying vec3 n,w,v; ${NOISE} void main(){ vec3 q=(modelMatrix*vec4(position,1.)).xyz; vec3 nn=normalize(mat3(modelMatrix)*normal); q+=nn*ep*(1.+.8*vn(q.xz*3.+vec2(0.,-t*.35))); w=q; n=nn; vec4 mv=viewMatrix*vec4(q,1.); v=normalize(cameraPosition-q); gl_Position=projectionMatrix*mv; }`,
    fragmentShader: `uniform float t,couvre; uniform vec3 col; varying vec3 n,w,v; ${NOISE} void main(){ vec2 p=w.xz*1.7; float c=fbm(vec2(p.x*1.6,p.y*.8-t*.10)+w.y*.6); float f=fbm(vec2(p.x*4.,p.y*1.5-t*.35)); float a=smoothstep(1.-couvre-.06,1.-couvre+.10,c+.22*f+.12);
      vec3 N=normalize(n+.55*vec3(vn(w.xz*5.+vec2(0.,-t*.5))-.5,0.,vn(w.xz*5.+9.+vec2(0.,-t*.5))-.5)); float di=.35+.75*max(0.,dot(N,normalize(vec3(-.12,1.,-.28)))); float sp=pow(max(0.,dot(reflect(-normalize(vec3(-.12,1.,-.28)),N),v)),46.)+.6*pow(max(0.,dot(reflect(-normalize(vec3(.75,.45,-.2)),N),v)),60.); float fr=pow(1.-max(0.,dot(N,v)),2.);
      vec3 k=col*di*(.75+.5*f); k=mix(k,col*.28,smoothstep(.10,.0,abs(c+.22*f+.12-(1.-couvre)))*.6); gl_FragColor=vec4(k+vec3(1.,.97,.8)*sp*.95+col*fr*.25,a*(.50+.42*fr));
      #include <colorspace_fragment>
}` });
  const c = clone(ob.m); c.traverse(x => { if (x.isMesh) { x.material = mat; x.renderOrder = 3; } }); ob.m.parent.add(c); enCouche(c, OBJETS); return t => u.t.value = t;
}
// seaweed: a limp wet ribbon laid across the object ; its ends lie flat on the table, the slime makes it glisten
export function algue(sc, { sur, angle = 0, decal = 0, larg = .34, l = 2.6, haut = 1.4, rayon = .8, graine = 0, col = ["#141d08", "#5f6f1a"] }) {
  const N = 40, g = new THREE.PlaneGeometry(1, 1, 6, N), m = new THREE.ShaderMaterial({ side: THREE.DoubleSide, transparent: true, uniforms: { a: { value: new THREE.Color(col[0]) }, b: { value: new THREE.Color(col[1]) }, gr: { value: graine } },
    vertexShader: "varying vec2 u; varying vec3 n,w; void main(){ u=uv; w=(modelMatrix*vec4(position,1.)).xyz; n=normalize(mat3(modelMatrix)*normal); gl_Position=projectionMatrix*viewMatrix*vec4(w,1.); }",
    fragmentShader: `uniform vec3 a,b; uniform float gr; varying vec2 u; varying vec3 n,w; ${NOISE} void main(){ float x=(u.x-.5)*2., ax=abs(x), cote=x>0.?3.7:0.; float bout=smoothstep(0.,.06,u.y)*smoothstep(1.,.94,u.y); float dent=.80-.42*pow(fbm(vec2(u.y*11.+gr*3.,cote+gr)),1.3); float troue=step(.80,vn(vec2(u.x*5.+gr,u.y*22.)))*step(.25,ax); if(ax>dent*(.35+.65*bout)||troue>.5) discard;
      vec3 N=normalize(n); if(N.y<0.) N=-N; float f=fbm(vec2(u.x*5.+gr,u.y*17.)), ner=smoothstep(.09,.0,ax); N=normalize(N+.9*vec3(f-.5,0.,vn(u*vec2(6.,30.)+gr)-.5)); vec3 c=mix(a,b,smoothstep(.15,.95,f*.9+ax*.25)); c=mix(c,a*.7,ner*.7); c=mix(c,b*1.5,smoothstep(dent-.13,dent,ax)*.55); vec3 L=normalize(vec3(-.12,1.,-.28)), v=normalize(cameraPosition-w); float di=.30+.80*max(0.,dot(N,L)); float sp=pow(max(0.,dot(reflect(-L,N),v)),34.); gl_FragColor=vec4(c*di+vec3(1.,.97,.78)*sp*.42,.96);
      #include <colorspace_fragment>
}` });
  const o = new THREE.Mesh(g, m); o.frustumCulled = false; sc.add(o); const pos = g.attributes.position, d = V(Math.cos(angle), 0, Math.sin(angle)), c = V(-d.z, 0, d.x);
  return t => { for (let j = 0; j <= N; j++) { const k = j / N, q = k - .5, x = q * l, bout = Math.pow(Math.abs(q) * 2, 2), dist = Math.hypot(x, decal), creux = Math.max(0, 1 - Math.pow(dist / rayon, 2.4)), y0 = .10 + haut * Math.pow(creux, .55);
      const w = larg * (.75 + .30 * Math.sin(k * 9 + graine * 7)), on = decal + .11 * Math.sin(k * 8 + graine * 9) * (.4 + bout) + (.02 + .10 * bout) * Math.sin(t * .5 * 3 + graine * 5 - k * 4);
      for (let i = 0; i <= 6; i++) { const e = i / 6 - .5, id = j * 7 + i, fr = .07 * Math.sin(k * 34 + i * 2.1 + t * .5 + graine * 3) * Math.abs(e) * 2; pos.setXYZ(id, sur.x + d.x * x + c.x * (on + e * w), y0 + fr + .03 * (1 - 4 * e * e) + .04, sur.z + d.z * x + c.z * (on + e * w)); } }
    pos.needsUpdate = true; g.computeVertexNormals(); };
}

// ---------------------------------------------------------------- one frame of the page
const vues = [], Q = new URLSearchParams(location.search), FIGE = Q.get("at") !== null ? +Q.get("at") / 1000 : null;
export const etat = { vitesse: 1, pres: Q.get("vue") !== "entier" };
export class Vue {
  // def: { fond, duree, pres: [x, y, width] in screen pixels, etapes: [[t, label]], fait: async scene => draw(t) }
  constructor(el, def) {
    this.el = el; this.def = def; this.t = def.debut || 0; this.lit = true; this.z = etat.pres ? 1 : 0; this.vis = false;
    this.c = document.createElement("canvas"); el.append(this.c); this.g = this.c.getContext("2d"); vues.push(this);
    if (def.etapes) { this.b = document.createElement("div"); this.b.className = "oa-etapes"; const joue = document.createElement("button"); joue.type = "button"; joue.dataset.joue = ""; this.b.append(joue);
      def.etapes.forEach(([t, n]) => { const b = document.createElement("button"); b.type = "button"; b.textContent = n; b.onclick = () => { this.t = t; this.lit = false; this.dessine = true; this.marque(); reveille(); }; b.dataset.t = t; this.b.append(b); });
      joue.onclick = () => { this.lit = !this.lit; this.marque(); reveille(); }; el.after(this.b); this.marque(); }
    voit.observe(el);
  }
  marque() { if (!this.b) return; const j = this.b.querySelector("[data-joue]"); j.textContent = this.lit ? "Pause" : "Lecture"; const bs = [...this.b.querySelectorAll("[data-t]")]; let on = null; bs.forEach(b => { if (this.t >= +b.dataset.t - .02) on = b; }); if (on !== this.on) { bs.forEach(b => b.classList.toggle("on", b === on)); this.on = on; } }
  async prepare() { if (this.prete) return; this.prete = 1; try { const sc = new Scene(); this.sc = sc; [this.fond, this.fait] = await Promise.all([image("img/" + this.def.fond + ".webp"), this.def.fait(sc)]); this.prete = 2; this.dessine = true; reveille(); } catch (e) { this.g.fillStyle = "#efe3d0"; this.g.fillText("N'a pas pu s'ouvrir : " + e.message, 10, 20); this.erreur = e; console.error(e); } }
  image(t) {
    const lw = this.el.clientWidth, W = Math.round(Math.min(1600, lw * Math.min(2, devicePixelRatio || 1))), Hh = Math.round(W * 9 / 16); if (!W) return; if (this.c.width !== W) { this.c.width = W; this.c.height = Hh; }
    const [px, py, pw] = cadre(this.def.pres, t), z = lisse(this.z), vw = mix(1600, pw, z), vh = vw * 9 / 16, vx = mix(0, px, z), vy = mix(0, py, z), g = this.g, sc = this.sc;
    const r = moteur(W, Hh); cam.setViewOffset(1600, 900, vx, vy, vw, vh); this.fait(t, sc); const ptx = W / vw / UN * H; sc.maj.forEach(f => f(ptx));
    sc.bougie.intensity = 26 * (1 + .07 * Math.sin(t * 11) + .06 * Math.sin(t * 23 + 1));
    g.globalCompositeOperation = "source-over"; g.globalAlpha = 1; g.imageSmoothingQuality = "high"; g.drawImage(this.fond, vx, vy, vw, vh, 0, 0, W, Hh);
    if (sc.bande) { const { img, n, zone: [zx, zy, zw, zh], ips } = sc.bande, f = Math.floor(t * ips) % (2 * n - 2), i = f < n ? f : 2 * n - 2 - f, e = W / vw; g.drawImage(img, 1, i * zh + 1, zw - 2, zh - 2, (zx + 1 - vx) * e, (zy + 1 - vy) * e, (zw - 2) * e, (zh - 2) * e); }
    r.setClearColor(0, 0); passe(r, sc, CARTES); g.drawImage(r.domElement, 0, 0);
    for (const [n, halo] of sc.voisins === null ? [[OBJETS, sc.halo]] : [[VOISINS, sc.voisins], [OBJETS, sc.halo]]) { passe(r, sc, n); if (halo > .01) { g.save(); g.shadowColor = "rgba(255,226,150," + (.95 * halo) + ")"; g.shadowBlur = 11 * W / vw; g.drawImage(r.domElement, 0, 0); g.shadowBlur = 5 * W / vw; g.drawImage(r.domElement, 0, 0); g.restore(); } else g.drawImage(r.domElement, 0, 0); }
    r.setClearColor(0, 1); passe(r, sc, LUEURS); g.globalCompositeOperation = "lighter"; g.drawImage(r.domElement, 0, 0); g.globalCompositeOperation = "source-over";
    if (sc.voile) { g.fillStyle = `rgba(0,0,0,${sc.voile})`; g.fillRect(0, 0, W, Hh); }
    const d = this.def.duree, n = FIGE !== null || !this.lit ? 0 : 1 - Math.min(s(t, 0, .22), 1 - s(t, d - .28, d)); if (!this.def.boucle && n > .01) { g.fillStyle = `rgba(8,4,3,${n})`; g.fillRect(0, 0, W, Hh); }
  }
}
function cadre(p, t) { if (!p) return [0, 0, 1600]; if (!Array.isArray(p[0])) return p; let i = 0; while (i < p.length - 1 && p[i + 1][0] <= t) i++; const a = p[i], b = p[i + 1] || a, k = b === a ? 0 : lisse(seg(t, a[0], b[0])); return [1, 2, 3].map(j => mix(a[j], b[j], k)); }
const cam = new THREE.PerspectiveCamera(70, 16 / 9, .3, 40); cam.position.set(0, H, 0); cam.up.set(0, 0, -1); cam.lookAt(0, 0, 0);
function moteur(w, h) { if (!rendu) { rendu = new THREE.WebGLRenderer({ alpha: true, antialias: true, powerPreference: "high-performance" }); rendu.localClippingEnabled = true; } const c = rendu.domElement; if (c.width !== w || c.height !== h) rendu.setSize(w, h, false); return rendu; }
function passe(r, sc, n) { cam.layers.set(n); r.render(sc.s, cam); }
ROND = rond([[0, "rgba(255,255,255,1)"], [.18, "rgba(255,255,255,.62)"], [.45, "rgba(255,255,255,.17)"], [1, "rgba(255,255,255,0)"]]);
OMBRE = rond([[0, "rgba(8,3,1,1)"], [.45, "rgba(8,3,1,.80)"], [.7, "rgba(8,3,1,.30)"], [1, "rgba(8,3,1,0)"]]);

const voit = new IntersectionObserver(es => es.forEach(e => { const v = vues.find(v => v.el === e.target); v.vis = e.isIntersecting; if (v.vis) { v.prepare(); v.dessine = true; reveille(); } }), { rootMargin: "120px" });
let raf = 0, avant = 0;
export function reveille() { if (!raf) raf = requestAnimationFrame(tour); }
function tour(n) {
  raf = 0; const dt = Math.min(.05, (n - (avant || n)) / 1000); avant = n; let suite = false;
  for (const v of vues) { if (!v.vis || v.prete !== 2) { if (v.vis && !v.erreur) suite = true; continue; }
    const but = etat.pres ? 1 : 0; if (v.z !== but) { v.z = but > v.z ? Math.min(but, v.z + dt * 3) : Math.max(but, v.z - dt * 3); v.dessine = true; }
    if (FIGE !== null) v.t = FIGE; else if (v.lit) { v.t += dt * etat.vitesse; if (v.t >= v.def.duree) v.t %= v.def.duree; v.dessine = true; }
    if (v.dessine) { v.dessine = false; try { v.image(v.t); v.marque(); } catch (e) { v.erreur = e; v.prete = 3; console.error(e); } }
    if ((v.lit && FIGE === null) || v.z !== but) suite = true; }
  if (suite && !document.hidden) reveille(); else avant = 0;
  document.documentElement.dataset.pret = vues.filter(v => v.vis).every(v => v.prete >= 2) ? "1" : "";
}
document.addEventListener("visibilitychange", reveille); addEventListener("resize", () => { vues.forEach(v => v.dessine = true); reveille(); });
