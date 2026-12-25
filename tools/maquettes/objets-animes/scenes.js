// Every animation of the artist's asset tracker, one function per variant: scene => draw(t).
import { THREE, UN, V, P, clamp, seg, lisse, s, sort, entre, bosse, mix, hash, bez, carte, corrupteur, crane, fantome, cache, cube, totem, objet, bave, algue, tex, couche, enCouche, image } from "./moteur.js";
const PI = Math.PI, TAU = PI * 2, sin = Math.sin, cos = Math.cos;
const vers = (a, b) => V().subVectors(b, a);
const lerp = (a, b, k) => V().copy(a).lerp(b, k);
// a bite: opens slowly, snaps shut
const croque = (t, a, d = .42) => { const x = (t - a) / d; return x < 0 || x > 1 ? 0 : x < .62 ? sort(x / .62) : 1 - entre((x - .62) / .38); };

// ================================================================ the Occult Mage's two corruptors
const NID = P(695, 742, .9), CIBLE = [994, 372], K = P(...CIBLE, .1);
const sur = (h, dy = 0) => P(CIBLE[0], CIBLE[1] + dy, h);
const BAT = 10 / 6.8, ronde = (t, i, r = .74, T = 3.4) => { const f = TAU * t / T + i * PI; return { p: V(NID.x + r * cos(f), .9 + .12 * sin(t * TAU * 3 / 6.8 + i * 2), NID.z + r * .92 * sin(f)), v: V(-sin(f), 0, cos(f)) }; };
const machouille = (t, i) => .26 + .06 * sin(t * TAU * 3 / 6.8 + i) + .74 * Math.max(croque(t % 3.4, .5 + i * 1.7, .46), croque(t % 3.4, .98 + i * 1.7, .4));

const A1 = async sc => { const a = await Promise.all([corrupteur(sc), corrupteur(sc)]);
  return t => a.forEach((c, i) => { const o = ronde(t, i); c.pose(o.p, { penche: .30, vers: o.v, bouche: machouille(t, i), ailes: t * BAT + i * .5, roulis: .10 * sin(t * TAU * 2 / 6.8 + i) }); }); };
const A2 = async sc => { const a = await Promise.all([corrupteur(sc), corrupteur(sc)]);
  // the gap closes, the one behind snaps, the one in front jumps ahead; then the roles swap
  const cours = t => { const T = 4, k = Math.floor(t / T) % 2, u = t % T, pres = s(u, .4, 2.1) * (1 - s(u, 2.28, 2.9)); return { k, u, pres }; };
  return t => { const { k, u, pres } = cours(t), av = TAU * t * 3 / 8; const e = PI - 1.25 * pres; const lead = av + (k ? 0 : PI) - (k ? 0 : 0);
    a.forEach((c, i) => { const chasseur = i === k, f = av + i * PI + (chasseur ? 1 : -1) * .5 * (PI - e) * 1, r = .84 + (chasseur ? 0 : .16 * bosse(u, 2.1, 2.9)); const peur = !chasseur ? bosse(u, 2.12, 2.7) : 0;
      const p = V(NID.x + r * cos(f), .9 + .15 * sin(t * PI + i) + 1.1 * peur, NID.z + r * .92 * sin(f)), d = V(-sin(f), 0, cos(f));
      c.pose(p, { penche: .62 + .18 * pres, vers: d, bouche: chasseur ? .25 + .85 * croque(u, 1.55, .72) : .25 + .75 * peur, ailes: t * 2.25 + i * .4 + peur * .8, ech: 1 + .16 * peur + (chasseur ? .10 * croque(u, 1.55, .72) : 0) }); }); }; };
const A3 = async sc => { const a = await Promise.all([corrupteur(sc), corrupteur(sc)]);
  return t => a.forEach((c, i) => { const f = TAU * t / 3.4 + i * PI, p = V(NID.x + .62 * cos(f), 1.9 + 1.7 * sin(f), NID.z + .34 * sin(f + .5));
    c.pose(p, { penche: .16, vers: V(-sin(f), 0, .2), bouche: machouille(t, i), ailes: t * 11 / 6.8 + i * .5, roulis: -.22 * sin(f) }); }); };

// the one that stays: it comes back to the middle and waits for the second try
const reste = (c, t, t0, regarde, fini = 99) => { const k = s(t, t0, t0 + 1), o = ronde(t, 1, mix(.74, .30, k), 3.4), d = vers(o.p, K); c.pose(o.p, { penche: mix(.30, .36, k), vers: lerp(o.v, d.normalize(), k * regarde), bouche: mix(machouille(t, 1), .3 + .75 * Math.max(croque(t, fini, .5), croque(t, fini + .55, .45)), k), ailes: t * BAT + .5, ech: 1 + .12 * s(t, fini - .3, fini + .2) }); };
const vol = (t, t0, t1, de, a, haut = 3.6) => { const k = lisse(seg(t, t0, t1)), m = lerp(de, a, .45); m.y = haut; m.x -= .9; return bez(de, m, a, k); };
const poussiere = (pt, i0, n, t, t0, o, { v = 2.2, h = 1.6, d = 1.1, r = .16, k = 1 } = {}) => { for (let i = 0; i < n; i++) { const a = hash(i + 3) * TAU, q = (t - t0) / (d * (.6 + .6 * hash(i + 80))), f = q > 0 && q < 1 ? 1 : 0, l = v * (.35 + hash(i + 20)) * sort(clamp(q)); pt.set(i0 + i, V(o.x + cos(a) * l, o.y + h * hash(i + 50) * sin(PI * clamp(q)), o.z + sin(a) * l), r * (.6 + hash(i + 9)), f * k * (1 - q)); } };

const B1 = async sc => {
  const [a, b, c] = await Promise.all([corrupteur(sc), corrupteur(sc), carte(sc, "dos4", "repenti4", ...CIBLE)]), pt = sc.points(60), lu = sc.lueur("#ff1a08"), or = sc.lueur("#ffb03a");
  return t => { const t0 = 1.25, d0 = ronde(t0, 0).p, haut = sur(2.7, 14), dir = vers(d0, K); sc.halo = Math.max(1 - s(t, t0 - .1, t0 + .3), s(t, 5.4, 6));
    if (t < t0) { const o = ronde(t, 0); a.pose(o.p, { penche: .30, vers: o.v, bouche: machouille(t, 0), ailes: t * BAT }); }
    else { const arr = s(t, 2.3, 2.85), dv = entre(seg(t, 2.85, 3.14)); const p = t < 2.35 ? vol(t, t0, 2.35, d0, haut) : lerp(lerp(haut, sur(3.7, 6), arr), sur(-1.5), dv);
      a.pose(p, { penche: mix(mix(.30, .75, s(t, t0, 1.7)), PI * .97, s(t, 2.25, 2.85)), vers: t < 2.3 ? dir : V(0, 0, -1), bouche: .35 + .75 * s(t, 2.3, 2.75), ailes: t0 * BAT + (t - t0) * 3.1, ech: mix(1, 1.22, arr) * (1 - .35 * dv), coupe: t > 2.8 ? .06 : null, vu: t < 3.2, ombre: 1 - dv }); }
    reste(b, t, t0, t < 5.6 ? 1 : 0, 5.8);
    const coup = bosse(t, 3.0, 3.3), v = s(t, 3.05, 4.0), r = s(t, 4.0, 4.6), fr = (1 - r) * v;
    c.pose({ t, trou: .30 * s(t, 2.82, 3.0) * (1 - s(t, 3.12, 3.5)), cy: 0, veine: t < 4.3 ? v : 1 - .999 * s(t, 4.7, 6.0), k: t < 4.3 ? 1 : 1 - s(t, 4.7, 6.0), tourne: r, h: 1.5 * bosse(t, 4.0, 4.6) - .02, ech: 1 - .07 * coup, rz: .022 * sin(t * 47) * fr, rx: .05 * sin(t * 39) * fr * .5, chaud: .16 * bosse(t, 3.0, 3.6) + .10 * bosse(t, 4.15, 4.8) });
    poussiere(pt, 0, 60, t, 3.05, V(K.x, .2, K.z), { v: 2.4, d: 1 }); pt.fin(); lu(V(K.x, .4, K.z), 5.5, .26 * bosse(t, 2.9, 4.4)); or(P(1040, 305, .4), 1.6 + bosse(t, 4.6, 5.4), .7 * bosse(t, 4.55, 5.6)); }; };

const B2 = async sc => {
  const [a, b, c] = await Promise.all([corrupteur(sc), corrupteur(sc), carte(sc, "dos4", "repenti4", ...CIBLE)]), pt = sc.points(90), lu = sc.lueur("#ff1a08"), or = sc.lueur("#ffb03a");
  const M = [[-.46, .10, .20], [-.22, -.10, .22], [.02, .12, .24]], TT = [2.55, 3.05, 3.55], w = m => V(K.x + m[0] * c.l, .55, K.z - m[1] * c.l);
  return t => { const t0 = 1.25, d0 = ronde(t0, 0).p, pose = V(K.x - c.l * .98, .9, K.z - .1), dir = vers(d0, K); sc.halo = Math.max(1 - s(t, t0 - .1, t0 + .3), s(t, 6.1, 6.7));
    if (t < t0) { const o = ronde(t, 0); a.pose(o.p, { penche: .30, vers: o.v, bouche: machouille(t, 0), ailes: t * BAT }); }
    else { let p = t < 2.2 ? vol(t, t0, 2.2, d0, pose, 3.2) : pose.clone(), bou = .35 + .5 * s(t, 1.8, 2.3); TT.forEach((q, i) => { const av = s(t, q - .22, q), re = s(t, q + .04, q + .26); const g = w(M[i]); g.x -= .62; g.y = .95; if (t > q - .24) p = lerp(p, g, av); if (t > q + .04 && i < 2) p = lerp(g, V(g.x - .35, 1.15, g.z), re); if (t > q - .4 && t < q + .3) bou = t < q - .02 ? mix(.45, 1.1, s(t, q - .34, q - .08)) : mix(1.1, .02, s(t, q - .02, q + .05)) + .5 * s(t, q + .14, q + .3); });
      const f = seg(t, 4.0, 4.5), g = w([-.08, .02, 0]); if (t > 3.9) { p = lerp(p, V(g.x, 1.3, g.z), s(t, 3.9, 4.1)); p = lerp(p, V(g.x + .1, -1.1, g.z), entre(f)); }
      a.pose(p, { penche: mix(mix(.30, 1.02, s(t, t0, 2.1)), 2.5, s(t, 3.9, 4.2)), vers: t < 2 ? dir : V(1, 0, 0), bouche: t > 3.85 ? .9 : bou, ailes: t0 * BAT + (t - t0) * 2.6, ech: 1.12 - .5 * f, coupe: t > 4.0 ? .06 : null, vu: t < 4.55, roulis: .06 * sin(t * 21) * s(t, 2.4, 2.6), ombre: 1 - f }); }
    reste(b, t, t0, t < 6.2 ? 1 : 0, 6.5);
    const v = s(t, 4.3, 5.1), r = s(t, 5.1, 5.7), sec = TT.reduce((x, q) => x + bosse(t, q - .02, q + .3), 0), ferme = 1 - s(t, 4.55, 5.05);
    c.pose({ t, crocs: M.map((m, i) => [m[0], m[1], t > TT[i] - .02 ? m[2] * ferme * sort(seg(t, TT[i] - .02, TT[i] + .07)) : 0]), cx: -.05, veine: t < 5.4 ? v : 1 - .999 * s(t, 5.8, 7.1), k: t < 5.4 ? 1 : 1 - s(t, 5.8, 7.1), tourne: r, h: 1.5 * bosse(t, 5.1, 5.7), dx: .10 * sec, rz: -.05 * sec + .02 * sin(t * 47) * v * (1 - r), chaud: .14 * bosse(t, 4.3, 5) + .1 * bosse(t, 5.2, 5.9) });
    TT.forEach((q, i) => poussiere(pt, i * 30, 30, t, q, w(M[i]), { v: 1.5, d: .8, r: .13 })); pt.fin(); lu(V(K.x, .4, K.z), 5.5, .26 * bosse(t, 4.2, 5.6)); or(P(1040, 305, .4), 1.6 + bosse(t, 5.7, 6.4), .7 * bosse(t, 5.65, 6.7)); }; };

// missed: they fly away
const C1 = async sc => { const a = await Promise.all([corrupteur(sc), corrupteur(sc)]), c = await carte(sc, "dos4", "repenti4", ...CIBLE);
  return t => { const e = s(t, 1.3, 1.6), sur = bosse(t, 1.3, 1.9); sc.halo = 1 - s(t, 1.3, 1.7); c.pose({ t });
    a.forEach((x, i) => { const o = ronde(Math.min(t, 1.45), i), g = i ? 1 : -1, k = seg(t, 1.95 + i * .16, 3.75 + i * .16), kk = Math.pow(k, 1.7); const f = TAU * k * 1.15 * g + (i ? 0 : PI), r = 2.6 * sin(PI * Math.min(1, k * 1.2)) * .5;
      const p = V(mix(o.p.x + g * .25 * e, g * 5.2 - 1.5, kk) + r * cos(f), o.p.y + .7 * sur + 12.6 * kk, mix(o.p.z, i ? -3.4 : -2.2, kk) + r * sin(f) * .7);
      x.pose(p, { penche: mix(.30, .12, e) + .25 * k, vers: V(g, 0, -.6), bouche: mix(machouille(Math.min(t, 1.3), i), 1.08, e) * (1 - .35 * k), ailes: t < 1.3 ? t * BAT + i * .5 : 1.3 * BAT + i * .5 + (t - 1.3) * 4.2, ech: 1 + .14 * sur, roulis: g * .35 * sin(k * 7) + .10 * sin(t * 40) * sur, vu: k < 1, ombre: 1 - k }); }); }; };
const C2 = async sc => {
  const [a, b, c] = await Promise.all([corrupteur(sc), corrupteur(sc), carte(sc, "dos4", "repenti4", ...CIBLE)]), pt = sc.points(40, "#ffd9a0", true);
  return t => { const t0 = 1.25, d0 = ronde(t0, 0).p, haut = sur(2.7, 14), dir = vers(d0, K), hit = 3.02; sc.halo = 1 - s(t, t0 - .1, t0 + .3);
    const cho = V(K.x, .62, K.z), chute = V(K.x - 1.9, 1.0, K.z + 1.9), sort_ = P(-140, 520, 1.6);
    if (t < t0) { const o = ronde(t, 0); a.pose(o.p, { penche: .30, vers: o.v, bouche: machouille(t, 0), ailes: t * BAT }); }
    else { let p = t < 2.35 ? vol(t, t0, 2.35, d0, haut) : lerp(lerp(haut, sur(3.7, 6), s(t, 2.3, 2.8)), cho, entre(seg(t, 2.8, hit))); const r = seg(t, hit + .06, 3.75), fu = Math.pow(seg(t, 4.45, 5.9), 1.6);
      if (t > hit + .06) { p = lerp(cho, chute, sort(r)); p.y += 2.1 * sin(PI * r); } if (t > 3.75) { p.x += .10 * sin(t * 5) * (1 - fu); p.y += .15 * sin(t * 7); } if (fu) { p = lerp(p, sort_, fu); p.z += .7 * sin(t * 6) * fu; p.y += 1.4 * fu; }
      const e = bosse(t, hit - .02, hit + .22); a.pose(p, { penche: t < hit + .06 ? mix(mix(.30, .75, s(t, t0, 1.7)), PI * .97, s(t, 2.25, 2.8)) : mix(PI * .97, .30, sort(r)) + .3 * s(t, 4.3, 4.6), vers: t < 2.3 ? dir : t > 4.3 ? V(-1, 0, .1) : V(0, 0, -1), tour: r * (1 - r * .0) * TAU * 1.5 * (1 - s(t, 3.7, 3.75) * 1) + (t > 3.6 && t < 4.5 ? .28 * sin(t * 9) * (1 - s(t, 4.2, 4.5)) : 0), bouche: t < hit ? .35 + .75 * s(t, 2.3, 2.75) : mix(.0, .75, s(t, 3.4, 4.3)), ailes: t0 * BAT + (t - t0) * 3.0, ech: [1 + .30 * e, 1 + .30 * e, 1 - .45 * e], vu: fu < 1 }); }
    const k = s(t, t0, t0 + 1), o = ronde(t, 1, mix(.74, .30, k)), fb = Math.pow(seg(t, 4.7, 6.05), 1.6), q = lerp(o.p, P(-140, 610, 1.6), fb); q.y += 1.2 * fb + .5 * bosse(t, 3.1, 3.6); q.z += .6 * sin(t * 6 + 1) * fb;
    b.pose(q, { penche: .36 + .3 * s(t, 4.6, 4.9), vers: t > 4.6 ? V(-1, 0, -.1) : lerp(o.v, vers(o.p, K).normalize(), k), bouche: mix(machouille(t, 1), mix(.25, 1.05, s(t, 3.05, 3.25)), k), ailes: t * BAT + .5 + Math.max(0, t - 3.1) * 1.9, vu: fb < 1, ech: 1 + .15 * bosse(t, 3.05, 3.5) });
    const j = t > hit ? Math.exp(-(t - hit) * 5.5) : 0; c.pose({ t, dz: .05 * j, rx: .10 * sin((t - hit) * 34) * j, rz: .07 * sin((t - hit) * 29) * j, h: .12 * j });
    poussiere(pt, 0, 40, t, hit, V(K.x, .3, K.z), { v: 2.4, d: .8, r: .38, k: .13 }); pt.fin(); }; };

// ================================================================ the arcane cube
const CUBE = P(831, 745, 1), sombre = t => .17 + .06 * sin(t * 1.7);
const braises = (pt, i0, n, t, p, f = 1, r = 1.1) => { for (let i = 0; i < n; i++) { const d = 1.8 + 1.6 * hash(i + 2), q = ((t / d + hash(i)) % 1 + 1) % 1, a = hash(i + 7) * TAU + q * 1.6 * (hash(i + 4) - .5), l = r * (.35 + .75 * hash(i + 13)) + q * .7; pt.set(i0 + i, V(p.x + cos(a) * l, p.y + q * 2.4, p.z + sin(a) * l - q * .5), .07 + .10 * hash(i + 31), f * Math.min(1, q * 6) * (1 - q) * (.6 + .4 * sin(t * 13 + i))); } };
const duo = async sc => { const a = await Promise.all([corrupteur(sc), corrupteur(sc)]); a.forEach(c => enCouche(c.o, couche.VOISINS)); sc.voisins = 1; return t => a.forEach((c, i) => { const o = ronde(t, i); c.pose(o.p, { penche: .30, vers: o.v, bouche: machouille(t, i), ailes: t * BAT + i * .5 }); }); };
const D1 = async sc => { const [c, voisins] = await Promise.all([cube(sc), duo(sc)]), pt = sc.points(40);
  return t => { voisins(t); const vif = s(t, 2.3, 2.8), clic = bosse(t, 4.6, 5.2), mort = s(t, 5.15, 6.0); sc.halo = 1 - mort; const e = mix(mix(sombre(t), 1.15 + .08 * sin(t * 6), vif), 0, mort) + 1.3 * clic, o = .15 * vif * (1 - mort) + .32 * clic - .03 * mort;
    c.pose(V(CUBE.x, 1 + .22 * vif * (1 - mort) + .1 * sin(t * 2) * (1 - mort), CUBE.z), { t, eclat: e, ouvre: o, tour: .44 + .10 * sin(t * .8) * (1 - mort) + .5 * vif * (1 - mort) * sin((t - 2.3) * .9), ech: 1 + .12 * vif * (1 - mort) }); braises(pt, 0, 40, t, CUBE, .9 * vif * (1 - mort) + .15 * (1 - mort)); pt.fin(); }; };
const D2 = async sc => { const [c, a, b, k4] = await Promise.all([cube(sc), corrupteur(sc), corrupteur(sc), carte(sc, "dos4", "repenti4", ...CIBLE)]), pt = sc.points(40);
  return t => { const t0 = 2.6, dv = entre(seg(t, 3.75, 4.0)), d0 = ronde(t0, 0).p, haut = sur(2.9, 8), baisse = s(t, 4.3, 5.4), mort = s(t, 8.0, 8.8), clic = bosse(t, 7.5, 8.1); sc.halo = 1 - mort * .999;
    if (t < t0) { const o = ronde(t, 0); a.pose(o.p, { penche: .30, vers: o.v, bouche: machouille(t, 0), ailes: t * BAT }); } else a.pose(t < 3.6 ? vol(t, t0, 3.6, d0, haut) : lerp(haut, sur(-1.5), dv), { penche: mix(.5, PI * .97, s(t, 3.3, 3.75)), vers: t < 3.3 ? vers(d0, K) : V(0, 0, -1), bouche: 1, ailes: t * 3, ech: 1.1 - .3 * dv, coupe: t > 3.7 ? .06 : null, vu: t < 4.02, ombre: 1 - dv });
    reste(b, t, t0, t < 5 ? 1 : 0, 99); const v = s(t, 3.9, 4.5), r = s(t, 4.5, 5.0); k4.pose({ t, trou: .28 * s(t, 3.72, 3.86) * (1 - s(t, 3.98, 4.3)), veine: t < 4.75 ? v : 1 - .999 * s(t, 5, 6), k: t < 4.75 ? 1 : 1 - s(t, 5, 6), tourne: r, h: 1.5 * bosse(t, 4.5, 5.0) });
    const e = mix(mix(1.15 + .08 * sin(t * 5), sombre(t), baisse), 0, mort) + .7 * clic; c.pose(V(CUBE.x, 1 + .15 * (1 - baisse) + .08 * sin(t * 2) * (1 - mort), CUBE.z), { t, eclat: e, ouvre: mix(.15, 0, baisse) + .12 * clic - .03 * mort, tour: .44 + .12 * sin(t * .8) * (1 - mort) }); braises(pt, 0, 40, t, CUBE, (1 - baisse) * .9 + .12 * (1 - mort)); pt.fin(); }; };

const E1 = async sc => { const [c, k4, voisins] = await Promise.all([cube(sc), carte(sc, "dos4", "repenti4", ...CIBLE), duo(sc)]), N = 260, pt = sc.points(N + 50), lu = sc.lueur("#ff1a08"), or = sc.lueur("#ffb03a");
  return t => { voisins(t); const cl = bosse(t, 1.9, 2.7), mort = s(t, 3.5, 4.5), v = s(t, 3.0, 4.2), r = s(t, 4.3, 4.9); sc.halo = 1 - s(t, 1.9, 2.3); c.pose(V(CUBE.x, 1.05 + .3 * s(t, 1.9, 2.3) * (1 - mort) + .08 * sin(t * 2) * (1 - mort), CUBE.z), { t, eclat: mix(sombre(t) + .85 * s(t, 1.7, 2.2), 0, mort) + .7 * cl, ouvre: (.20 * s(t, 1.8, 2.2) + .15 * cl) * (1 - mort), tour: .44 + .3 * sin(t * .7) });
    braises(pt, N, 50, t, CUBE, .7 * (1 - mort));
    for (let i = 0; i < N; i++) { const t1 = 2.05 + 1.35 * Math.pow(hash(i), 1.1), q = seg(t, t1, t1 + .95 + .25 * hash(i + 6)), k = q * q * (3 - 2 * q), m = V(mix(CUBE.x, K.x, .30) - 1.6, 3.2, mix(CUBE.z, K.z, .55)), a = V(CUBE.x + (hash(i + 1) - .5) * 1.5, 1.6, CUBE.z + (hash(i + 2) - .5) * 1.4), p = bez(a, m, V(K.x + (hash(i + 3) - .5) * 1.7, .1, K.z + (hash(i + 5) - .5) * 2.6), k), la = .34 * sin(PI * q), an = hash(i + 8) * TAU + q * 9; p.x += la * cos(an); p.z += la * sin(an); pt.set(i, p, .10 + .17 * hash(i + 11), q > 0 && q < 1 ? 1.25 * Math.min(1, q * 8) * (1 - .35 * q) : 0); } pt.fin();
    const fr = v * (1 - r); k4.pose({ t, cx: -.05, veine: t < 4.6 ? v : 1 - .999 * s(t, 5, 6.3), k: t < 4.6 ? 1 : 1 - s(t, 5, 6.3), tourne: r, h: 1.5 * bosse(t, 4.3, 4.9), rz: .018 * sin(t * 45) * fr, chaud: .12 * s(t, 2.9, 3.4) * (1 - s(t, 3.8, 4.6)) }); lu(V(K.x, .4, K.z), 5.5, .26 * bosse(t, 2.8, 4.8)); or(P(1040, 305, .4), 1.6 + bosse(t, 4.9, 5.6), .7 * bosse(t, 4.85, 5.9)); }; };
const E2 = async sc => { const [c, k4, voisins] = await Promise.all([cube(sc), carte(sc, "dos4", "repenti4", ...CIBLE), duo(sc)]), pt = sc.points(170), lu = sc.lueur("#ff1a08"), or = sc.lueur("#ffb03a"), N = 6, im = [[-.26, .34], [.22, .18], [-.10, -.02], [.27, -.30], [-.27, -.38], [.03, .46]];
  const w = i => V(K.x + im[i][0] * k4.l, .15, K.z - im[i][1] * k4.l), T1 = i => 2.35 + i * .17, D = .62;
  return t => { voisins(t); const cl = s(t, 1.8, 2.3), mort = s(t, 4.6, 5.5), retour = s(t, 4.05, 4.75), v = s(t, 3.2, 4.1), r = s(t, 4.2, 4.8); sc.halo = 1 - s(t, 1.8, 2.2);
    c.pose(V(CUBE.x, 1.05 + .5 * cl * (1 - mort), CUBE.z), { t, eclat: mix(sombre(t) + 1.1 * cl, 0, mort), ouvre: .30 * cl * (1 - retour), tour: .44 + .4 * sin(t * .7) * (1 - mort), libre: (x, i, o) => { if (i >= N) return; const t1 = T1(i), q = seg(t, t1, t1 + D); if (q <= 0) { x.x.position.addScaledVector(x.d, .35 * s(t, t1 - .5, t1)); return; } o.updateMatrixWorld(true); const par = x.x.parent, a = par.localToWorld(x.p.clone().addScaledVector(x.d, .6)), b = w(i), m = lerp(a, b, .45); m.y = 4.2; m.x += (i % 2 ? 1.2 : -1.2); const p = bez(a, m, b, q * q * (2 - q)); x.x.position.copy(par.worldToLocal(p)); x.x.rotateX(q * 9 + i); x.x.rotateY(q * 7); x.x.scale.setScalar(q >= 1 ? .001 : 1);
      if (retour > 0) { x.x.position.copy(x.p); x.x.quaternion.copy(x.q); x.x.scale.setScalar(Math.max(.001, sort(seg(t, 4.1 + i * .07, 4.6 + i * .07)))); } } });
    let sec = 0; for (let i = 0; i < N; i++) { const q = T1(i) + D; sec += t > q ? Math.exp(-(t - q) * 9) : 0; poussiere(pt, i * 20, 20, t, q, w(i), { v: 1.6, d: .7, r: .13 }); } braises(pt, 120, 50, t, CUBE, .7 * (1 - mort)); pt.fin();
    k4.pose({ t, crocs: [0, 1, 2, 3].map(i => [im[i][0], im[i][1], t > T1(i) + D ? .075 * (1 - s(t, 3.9, 4.25)) : 0]), cx: -.02, veine: t < 4.5 ? v : 1 - .999 * s(t, 5, 6.3), k: t < 4.5 ? 1 : 1 - s(t, 5, 6.3), tourne: r, h: 1.5 * bosse(t, 4.2, 4.8), rz: .05 * sin(t * 60) * Math.min(1, sec), dz: .05 * sec, chaud: .10 * Math.min(1, sec) }); lu(V(K.x, .4, K.z), 5.5, .26 * bosse(t, 2.9, 4.7)); or(P(1040, 305, .4), 1.6 + bosse(t, 4.8, 5.5), .7 * bosse(t, 4.75, 5.8)); }; };

// ================================================================ the Repentant's skull
const CR = P(761, 742, .95), CO = V(0, 0, -1);
const saut = (t, a, d, h = 1.1) => { const x = seg(t, a, a + d); return { h: h * 4 * x * (1 - x), x, e: t > a + d ? Math.exp(-(t - a - d) * 14) * .16 : t < a && t > a - .16 ? .14 * s(t, a - .16, a - .02) : 0 }; };
const ecr = e => [1 + e * .7, 1 + e * .7, 1 - e];
const F1 = async sc => { const c = await crane(sc), S = [[.95, .42, .9], [1.5, .40, 1.1], [3.05, .36, .8], [3.5, .36, .8], [3.95, .52, 2.0]];
  return t => { let h = 0, e = 0; S.forEach(([a, d, k]) => { const q = saut(t, a, d, k); h += q.h; e += q.e; }); const vib = (bosse(t, .1, .9) + bosse(t, 2.1, 3.0) + bosse(t, 4.7, 5.6)) * .035, reg = -.55 * bosse(t, 1.9, 3.0) + .55 * bosse(t, 1.0, 1.95) * 0, x = -.45 * s(t, .95, 1.37) + .75 * s(t, 1.5, 1.9) - .30 * s(t, 3.05, 3.4);
    const q0 = P(761, 742, .95 + h); c.pose(V(q0.x + x + vib * sin(t * 88), .95 + h, q0.z + vib * cos(t * 71)), { penche: .32 + .11 * sin(t * TAU * 2 / 5.8) + .12 * h, vers: V(-reg * 1.2, 0, -1), tour: .16 * sin(t * TAU * 2 / 5.8) + vib * 3 * sin(t * 64) + reg * .6, yeux: .85 + .25 * sin(t * TAU * 5 / 5.8) + .7 * bosse(t, 3.95, 4.8), ech: ecr(e) }); }; };
const F2 = async sc => { const c = await crane(sc); // one hop per point, all on free wood; the big one goes over the second row
  const ch = [[761, 742], [672, 752], [585, 700], [560, 610], [598, 520], [660, 488], [790, 487], [930, 487], [1035, 520], [1130, 560], [1140, 660], [1085, 725], [960, 748], [860, 746], [761, 742]], d = .46;
  return t => { const u = clamp((t - .7) / d, 0, ch.length - 1 - 1e-4), i = Math.floor(u), x = (u - i), a = P(...ch[i], .95), b = P(...ch[i + 1], .95), q = seg(x, .12, .88), p = lerp(a, b, lisse(q)), g = i === 6 ? 1.7 : 1, dir = vers(a, b).normalize(); p.y = .95 + 1.25 * g * 4 * q * (1 - q); const mv = s(t, .6, .8) * (1 - s(t, .7 + d * 14 - .1, .7 + d * 14 + .1)), vib = .03 * (1 - mv), e = x < .12 ? .16 * (1 - x / .12) : x > .88 ? .14 * (x - .88) / .12 : 0;
    p.x += vib * sin(t * 88); p.z += vib * cos(t * 71); c.pose(p, { penche: mix(.32, .42, mv), vers: lerp(CO, dir, .65 * mv), tour: mv * .28 * (i % 2 ? 1 : -1) * sin(PI * q) + vib * 3 * sin(t * 64), yeux: .9 + .25 * sin(t * TAU * 6 / 8), ech: ecr(e * mv) }); }; };

const CG = [865, 372], KG = P(...CG, .1);
const spectre = passe => async sc => {
  const [c, f, k] = await Promise.all([crane(sc), fantome(sc), carte(sc, "dos3r", "dos3r_vu", ...CG)]), ca = cache(sc, k), pt = sc.points(110, "#ff3a20", true), lu = sc.lueur("#ff1a08"), f2 = await fantome(sc), et = sc.points(40), marque = await pastille(sc, "lotus_marque", P(824, 419, .2)), pourri = await pastille(sc, "logos_corrompu", P(900.5, 302.5, .2));
  return t => { const cl = s(t, 1.0, 1.25), fin = s(t, 4.6, 5.4), h1 = saut(t, .25, .4, .8), vib = .04 * (1 - fin) * (.4 + cl); sc.halo = 1 - s(t, 1, 1.4);
    c.pose(V(CR.x + vib * sin(t * 88), .95 + h1.h + .35 * cl * (1 - fin), CR.z + vib * cos(t * 71)), { penche: mix(.34, .20, fin), vers: lerp(CO, vers(CR, KG).normalize(), cl * (1 - fin) * .8), tour: vib * 3 * sin(t * 64) + .30 * fin, yeux: (.9 + .3 * sin(t * 5) + 1.0 * cl) * (1 - fin), terne: fin, ech: ecr(h1.e) });
    let p, o; const a = Math.min(s(t, 1.55, 2.1), 1 - s(t, 3.7, 4.5)), rire = bosse(t, 2.75, 3.75), mo = s(t, 3.6, 4.6);
    if (!passe) { const q = s(t, 1.6, 2.75); p = lerp(V(KG.x, -.7, KG.z - .1), V(KG.x - .1, 2.6, KG.z + 2.9), q); p.y = mix(-.7, 3.0, s(t, 2.05, 2.8)) + 3 * mo; o = { penche: mix(1.15, .28, s(t, 1.9, 2.7)), vers: V(0, 0, t < 2.3 ? 1 : 1), tour: .10 * sin(t * 24) * rire, ech: mix(.72, 1.45, s(t, 1.8, 2.8)) * (1 + .4 * mo) }; if (t > 2) o.vers = lerp(V(0, 0, 1), V(0, 0, -1), s(t, 2.1, 2.7)).add(V(.01, 0, 0)); }
    else { const q = s(t, 1.6, 2.9); p = V(KG.x, mix(-1.5, 2.4, q) + 3 * mo, KG.z); o = { penche: .22, vers: CO, tour: .10 * sin(t * 24) * rire, ech: 1.28 * (1 + .5 * mo), coupe: .06 }; }
    f.pose(p, { yeux: passe ? 1 : s(t, 2.15, 2.45), a: a * 1.25, t, fond: mo * .95, ...o }); const p2 = p.clone(); p2.y -= .35; p2.z += passe ? 0 : -.28; f2.pose(p2, { yeux: 0, a: a * .16, t: t - .15, fond: mo * .95, ...o, ech: o.ech * 1.07 });
    const sou = bosse(t, 1.5, 2.6), v = passe ? s(t, 1.7, 2.9) : s(t, 2.3, 3.6), vk = 1 - s(t, 3.9, 5.1);
    k.pose({ t, h: (passe ? .10 : .55) * sou, rx: (passe ? .03 * sin(t * 40) : -.30) * sou, rz: .02 * sin(t * 44) * sou, veine: t < 4.6 ? v * .98 : 0, k: vk, chaud: .10 * sou, tourne: s(t, 4.55, 4.56) ? 0 : 0, trou: passe ? .36 * s(t, 1.55, 1.85) * (1 - s(t, 2.15, 2.6)) : 0 }); ca();
    for (let i = 0; i < 110; i++) { const t1 = 1.6 + 2.2 * hash(i), q = seg(t, t1, t1 + .9 + .5 * hash(i + 3)), an = hash(i + 1) * TAU, b = passe ? V(KG.x, .3, KG.z) : V(p.x, Math.max(.2, p.y - .8), p.z); pt.set(i, V(b.x + cos(an) * (.7 + q * 1.1), b.y + q * 1.6, b.z + sin(an) * (.7 + q * 1.1)), .9 + 1.3 * q, q > 0 && q < 1 ? .055 * sin(PI * q) : 0); } pt.fin();
    lu(V(KG.x, .1, KG.z), 6.5, .22 * bosse(t, 1.45, 3.6)); marque(s(t, 4.7, 5.05), 1 + .5 * bosse(t, 4.7, 5.2)); pourri(s(t, 4.9, 5.2), 1); poussiere(et, 0, 40, t, 4.72, P(824, 419, .3), { v: .9, d: .7, r: .10 }); et.fin(); }; };
async function pastille(sc, n, p) { const m = await tex("img/" + n + ".webp"), l = m.image.width * UN, o = new THREE.Mesh(new THREE.PlaneGeometry(l, l * m.image.height / m.image.width), new THREE.MeshBasicMaterial({ map: m, transparent: true, depthTest: false })); o.rotation.x = -PI / 2; o.renderOrder = 30; o.position.copy(p); sc.add(o, 1); return (a, e) => { o.visible = a > .01; o.material.opacity = a; o.scale.set(e * mix(.4, 1, a), e * mix(.4, 1, a), 1); }; }

// ================================================================ Ugès: slime and seaweed on the copied powers
const trois = async sc => { const m = await objet(sc, "main", { map: "main", taille: 2.3, dim: 2.349, rot: [-PI / 2, 0, 0], mat: { roughness: .6 } }), o = await objet(sc, "ours", { map: "ours", taille: 2.1, dim: 1.932, rot: [0, PI, 0], mat: { par: (x, d) => /eye/i.test(x.name) ? new THREE.MeshStandardMaterial({ color: "#0c0a0a", roughness: .3 }) : d } }), b = await objet(sc, "boule", { map: "boule", taille: 2.2, dim: 2.171, rot: [0, PI, 0], mat: { roughness: .12 } });
  const pied = new THREE.MeshStandardMaterial({ map: await tex("tex/boule_pied.webp"), metalness: .25, roughness: .4 }), verre = new THREE.MeshStandardMaterial({ map: await tex("tex/boule.webp"), roughness: .07, emissive: "#1b3fa8", emissiveIntensity: .35 }); b.m.traverse(x => { if (x.isMesh) x.material = /base/i.test(x.name) ? pied : verre; });
  return [[m, P(634, 742, .5)], [o, P(761, 742, .9)], [b, P(890, 742, 1)]]; };
const goutte = (sc, n = 14) => { const g = []; const m = new THREE.MeshStandardMaterial({ color: "#8db52a", roughness: .1, transparent: true, opacity: .8 }); for (let i = 0; i < n; i++) { const o = new THREE.Mesh(new THREE.SphereGeometry(.07, 10, 8), m); sc.add(o); g.push(o); } return (t, ps) => g.forEach((o, i) => { const c = ps[i % ps.length][1], d = 2.1 + hash(i) * 1.4, q = ((t / d + hash(i + 3)) % 1), a = hash(i + 6) * TAU, r = .55 + .35 * hash(i + 2); o.position.set(c.x + cos(a) * r, Math.max(.06, 1.2 - entre(clamp(q * 1.7)) * 1.2), c.z + sin(a) * r + q * .25); const e = q > .58 ? 1 + (q - .58) * 3 : .6 + q; o.scale.set(e, q > .58 ? .35 * (1 - q) * 2.4 : 1.2, e); }); };
const plants = [{ x: 634, y: 742, haut: .55, rayon: .95 }, { x: 761, y: 742, haut: 1.75, rayon: .85 }, { x: 890, y: 742, haut: 2.05, rayon: .75 }];
const semer = (sc, L, o) => { const r = []; plants.forEach((p, j) => L[j].forEach(([angle, decal, l, larg], i) => r.push(algue(sc, { sur: P(p.x, p.y, 0), angle, decal, l, larg, haut: p.haut, rayon: p.rayon, graine: hash(j * 9 + i) * 6, ...o })))); return t => r.forEach(f => f(t)); };
const PEU = [[[1.15, .10, 2.5, .42], [2.5, -.30, 1.9, .30]], [[.55, .18, 2.5, .46], [2.2, -.22, 2.2, .34]], [[2.05, .05, 2.4, .42], [.5, .34, 1.8, .30]]];
const BEAUCOUP = [[[1.15, .12, 2.7, .50], [2.4, -.12, 2.3, .44], [.25, .30, 2.0, .38], [1.75, -.42, 2.2, .34]], [[.55, .16, 2.7, .52], [2.2, -.16, 2.5, .46], [1.45, .36, 2.2, .38], [2.95, .30, 2.1, .36]], [[2.05, .05, 2.6, .50], [.5, .26, 2.2, .42], [1.3, -.34, 2.2, .38], [2.75, -.22, 2.0, .36]]];
const H0 = async sc => { sc.bande = { img: await image("img/bave_jeu.webp"), n: 20, zone: [585, 676, 420, 154], ips: 30 }; return () => {}; };
const H1 = async sc => { const ps = await trois(sc), b = ps.map(([o]) => bave(sc, o)), al = semer(sc, PEU), g = goutte(sc); return t => { ps.forEach(([o, p]) => o.pose(p)); b.forEach(f => f(t)); al(t); g(t, ps); }; };
const H2 = async sc => { const ps = await trois(sc), b = ps.map(([o]) => bave(sc, o, { couvre: .40, col: "#76802a", ep: .02 })), al = semer(sc, BEAUCOUP, { col: ["#11170a", "#5a5a1c"] }); return t => { ps.forEach(([o, p]) => o.pose(p)); b.forEach(f => f(t * .5)); al(t); }; };

// ================================================================ the Robot's totem
const TO = P(761, 748, .9);
const J1 = async sc => { const c = await totem(sc); return t => { const u = t % 3, b = (a, d) => u > a && u < a + d ? 1 : 0, g = b(1.2, .12) + b(1.44, .34) + b(1.95, .08), q = Math.floor(t * 15); c.pose(TO, { tour: PI, fort: g * .55, graine: hash(q) * 9, tuiles: g * .5, vide: g * .26, lum: g ? .7 + .9 * hash(q + 3) : 1 + .08 * sin(t * TAU * 2 / 3) }); }; };
const J2 = async sc => { const c = await totem(sc); return t => { const q = Math.floor(t * 6), v = Math.floor(t * 15), g = hash(q + 50) > .72 ? 1 : 0; c.pose(TO, { tour: PI, fort: .10 + .45 * g * hash(v), graine: hash(q) * 9, tuiles: .46, vide: .30 + .12 * g, lum: 1 + .25 * (hash(v + 9) - .5) }); }; };

// ================================================================ the clock (its hands turn in Alex's file)
const HO = P(1128, 560, 1);
const L1 = async sc => { const c = await objet(sc, "horloge", { map: "horloge", taille: 2.9, dim: 1.198, rot: [-1.12, 0, 0], mat: { roughness: .45, par: (x, d) => /glass/i.test(x.name + x.material.name) ? new THREE.MeshStandardMaterial({ color: "#ffffff", transparent: true, opacity: .06, roughness: .05, depthWrite: false }) : d } }), g = [], pe = []; c.m.traverse(x => { if (/Large_Hand/i.test(x.name)) g.push(x); if (/Small_Hand/i.test(x.name)) pe.push(x); }); const q0 = [...g, ...pe].map(x => x.quaternion.clone()), ax = V(0, 0, 1);
  sc.halo = 0; return t => { const tic = Math.floor(t * 2), k = sort(clamp((t * 2 - tic) * 3.2)), m = (tic + k) * TAU / 16; g.forEach((x, i) => x.quaternion.copy(new THREE.Quaternion().setFromAxisAngle(ax, -m)).multiply(q0[i])); pe.forEach((x, i) => x.quaternion.copy(new THREE.Quaternion().setFromAxisAngle(ax, -m / 12)).multiply(q0[g.length + i])); const j = Math.exp(-(t * 2 - tic) * 7) * (tic % 2 ? 1 : -1); c.pose(HO); c.o.rotation.set(0, .02 * j, .035 * j); }; };

export const VARIANTES = {
  A1: { fond: "mage_cube", duree: 6.8, boucle: 1, pres: [505, 632, 380], fait: A1 }, A2: { fond: "mage_cube", duree: 8, boucle: 1, pres: [505, 632, 380], fait: A2 }, A3: { fond: "mage_cube", duree: 6.8, boucle: 1, pres: [505, 632, 380], fait: A3 },
  B1: { fond: "mage_cube", duree: 8.4, pres: [[0, 470, 500, 560], [1.35, 470, 500, 560], [2.3, 690, 258, 640], [6.2, 690, 258, 640], [6.9, 470, 500, 560]], fait: B2, etapes: [[0, "Il attend"], [1.4, "Il part"], [2.55, "Il croque"], [4.2, "Il entre"], [6.2, "Rôle connu"], [7.1, "Le 2ᵉ essai"]] },
  B2: { fond: "mage_cube", duree: 7.6, pres: [[0, 470, 500, 560], [1.35, 470, 500, 560], [2.4, 690, 258, 640], [5.3, 690, 258, 640], [6.1, 470, 500, 560]], fait: B1, etapes: [[0, "Il attend"], [1.4, "Il part"], [2.8, "Il plonge"], [3.6, "La carte pourrit"], [5.2, "Rôle connu"], [6.3, "Le 2ᵉ essai"]] },
  C1: { fond: "mage_cube", duree: 5.4, pres: [[0, 470, 500, 560], [1.6, 470, 500, 560], [2.6, 330, 250, 1000]], fait: C1, etapes: [[0, "Ils attendent"], [1.5, "Raté"], [2.7, "Ils s'envolent"], [4.4, "Plus rien"]] },
  C2: { fond: "mage_cube", duree: 7, pres: [[0, 470, 500, 560], [1.35, 470, 500, 560], [2.4, 690, 258, 640], [4.2, 690, 258, 640], [4.8, 330, 330, 860]], fait: C2, etapes: [[0, "Ils attendent"], [1.5, "Il part"], [3.05, "Il se cogne"], [3.9, "Sonné"], [5.2, "Ils s'enfuient"], [6.3, "Plus rien"]] },
  D1: { fond: "mage", duree: 10, pres: [[0, 470, 500, 560], [2.7, 470, 500, 560], [3.6, 390, 258, 980], [4.6, 390, 258, 980], [5.4, 470, 500, 560]], fait: D2, etapes: [[0, "Tu apprendras son rôle"], [3.4, "Étreintes utilisées"], [6, "Tu corromps, sans le rôle"], [9, "Utilisé"]] },
  D2: { fond: "mage", duree: 7.6, pres: [560, 618, 430], fait: D1, etapes: [[0, "Au repos"], [3.2, "Survolé"], [4.9, "Cliqué"], [6.4, "Utilisé"]] },
  E1: { fond: "mage", duree: 7.2, pres: [[0, 470, 500, 560], [1.9, 470, 500, 560], [2.9, 640, 258, 860], [4, 690, 258, 640]], fait: E1, etapes: [[0, "Au repos"], [2.6, "Ça part"], [3.6, "La carte pourrit"], [5.6, "Corrompu"]] },
  E2: { fond: "mage", duree: 7.2, pres: [[0, 470, 500, 560], [1.9, 470, 500, 560], [2.7, 640, 258, 860], [3.7, 690, 258, 640]], fait: E2, etapes: [[0, "Au repos"], [2.6, "Les éclats partent"], [3.5, "La carte pourrit"], [5.6, "Corrompu"]] },
  F1: { fond: "repenti", duree: 5.8, boucle: 1, pres: [561, 604, 400], fait: F1 }, F2: { fond: "repenti", duree: 8, boucle: 1, pres: [430, 400, 780], fait: F2 },
  G1: { fond: "repenti", duree: 7.4, pres: [[0, 561, 604, 400], [1.1, 561, 604, 400], [1.8, 570, 252, 640], [4.9, 570, 252, 640], [5.7, 561, 604, 400]], fait: spectre(false), etapes: [[0, "Il supplie"], [1.3, "Utilisé"], [2.1, "Le fantôme sort"], [3.2, "Il rit"], [4.3, "Il s'efface"], [6, "Yeux vides"]] },
  G2: { fond: "repenti", duree: 7.4, pres: [[0, 561, 604, 400], [1.1, 561, 604, 400], [1.8, 570, 252, 640], [4.9, 570, 252, 640], [5.7, 561, 604, 400]], fait: spectre(true), etapes: [[0, "Il supplie"], [1.3, "Utilisé"], [2.1, "Le fantôme sort"], [3.2, "Il rit"], [4.3, "Il s'efface"], [6, "Yeux vides"]] },
  H0: { fond: "uges_jeu", duree: 38 / 30, boucle: 1, pres: [516, 595, 500], fait: H0 },
  H1: { fond: "uges", duree: 20 * PI, boucle: 1, pres: [516, 595, 500], fait: H1 }, H2: { fond: "uges", duree: 20 * PI, boucle: 1, pres: [516, 595, 500], fait: H2 },
  J1: { fond: "robot", duree: 6, boucle: 1, pres: [571, 622, 380], fait: J1 }, J2: { fond: "robot", duree: 6, boucle: 1, pres: [571, 622, 380], fait: J2 },
  L1: { fond: "mage", duree: 96, boucle: 1, pres: [900, 442, 480], fait: L1 },
};
