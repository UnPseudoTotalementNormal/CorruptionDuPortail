"""gen.py [name] : writes v1.html (its frames share one markup). Run it from this folder."""
import os, sys
FIL = [
 ("F1", "Du logo à chacun de ses rôles (par défaut)", "Ta disposition, telle quelle. Le logo du camp devient un badge accroché au liège, et un fil rouge part de lui vers chaque photo du camp. Les camps se tiennent entre eux."),
 ("F2", "Un seul fil, dans l'ordre de la nuit", "Le fil sort de sa bobine et se coud de photo en photo, dans l'ordre où les rôles se réveillent. Le matin, tout est cousu. Les logos restent au-dessus de leurs rôles."),
 ("F3", "F1, en mur d'enquête chargé", "Les mêmes fils que F1, avec des coupures de journal derrière (tes textes du livre), du ruban adhésif, les logos entourés au feutre et des fils en plus vers le bas."),
]
PHOTO = [
 ("P1", "En portrait (par défaut)", "Le dessin garde ses proportions au lieu d'être écrasé en carré, et il est une fois et demie plus grand à place égale."),
 ("P2", "Carrée, comme aujourd'hui", "Le carré de maintenant, mais recadré sur le visage au lieu d'être écrasé, et un peu plus grand."),
 ("P3", "Avec son nom écrit à la main", "Dans l'écriture des lettres anonymes. L'image rétrécit un peu, et à 14 joueurs les noms se recouvrent en partie."),
]
TOUR = [
 ("T1", "Le fil compte le temps (par défaut)", "Le bout du fil avance pendant tout le tour et arrive quand le temps est fini : une braise qui court du logo à la photo, ou l'aiguille qui va vers la photo suivante."),
 ("T2", "Un cercle au feutre rouge", "Le feutre entoure la photo pendant le tour. Le cercle est fermé quand le temps est fini."),
 ("T0", "La barre bleue, comme aujourd'hui", "Elle se vide sous la photo, à la même place que maintenant."),
]
cadre = lambda vue, fond: f'''<div class="screen br-ecran" data-vue="{vue}"><div class="stage"><img class="br-fond" src="img/{fond}.webp" alt=""><canvas></canvas></div></div>'''
def variante(i, nom, quoi, jour=True):
    return f'''
  <div class="variant" data-id="{i}" id="{i}">
    <div class="vhead"><span class="vid">{i}</span><span class="vname">{nom}</span></div>
    <p class="vdesc">{quoi}</p>
    {cadre("nuit", "nuit")}
    <div class="br-gros" data-vue="gros"><canvas></canvas></div>{cadre("jour", "jour") if jour else ""}
  </div>'''
html = f'''<!doctype html>
<html lang="fr">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="clawd-session" content="{os.environ.get('CLAWD_SESSION', '')}">
<meta name="choix" content="v1 : F1 sans les fils des coins + P2 + T0, 2026-12-26">
<title>La barre de rôle, en vrai tableau d'enquête</title>
<link rel="stylesheet" href="../common/mock.css">
<script type="importmap">{{"imports":{{"three":"./trois/three.module.min.js"}}}}</script>
<style>
  @font-face {{ font-family: "Aurore"; src: url("../fonts/LaBelleAurore-Regular.ttf"); }}
  @font-face {{ font-family: "Garamond"; src: url("../fonts/EBGaramond-Regular.ttf"); }}
  .variant, section {{ scroll-margin-top: 104px; }}
  .br-ecran .stage {{ background: #0b0706; }}
  .br-fond {{ position: absolute; inset: 0; width: 1600px; height: 900px; }}
  .br-ecran canvas {{ position: absolute; touch-action: pan-y; }}
  .br-ecran + .br-ecran {{ margin-top: 10px; }}
  .br-gros {{ margin: 10px 0; aspect-ratio: 345 / 150; background: #160d07; }}
  .br-gros canvas {{ width: 100%; height: 100%; display: block; touch-action: pan-y; }}
  .br-barre {{ position: sticky; top: 0; z-index: 9; background: var(--bg); border-bottom: 1px solid var(--line); }}
  .br-barre > div {{ max-width: 1100px; margin: 0 auto; padding: 8px 16px; display: flex; flex-wrap: wrap; gap: 6px; }}
  .br-barre button {{ background: #2c221b; color: var(--fg); border: 1px solid var(--line); padding: 7px 11px; font: 14px/1.2 system-ui, sans-serif; cursor: pointer; }}
  .br-barre button.on {{ border-color: var(--accent); color: var(--accent); }}
  .br-barre i {{ width: 12px; }}
  @media (max-width: 700px) {{ .br-barre > div {{ flex-wrap: nowrap; overflow-x: auto; scrollbar-width: none; }} .br-barre button {{ flex: none; }} }}
  .br-refs {{ display: grid; grid-template-columns: repeat(auto-fit, minmax(104px, 1fr)); gap: 8px; margin: 8px 0; }}
  .br-refs a {{ display: block; }} .br-refs img {{ width: 100%; aspect-ratio: 16 / 9; object-fit: cover; display: block; border: 1px solid var(--line); }}
  header.page .br-refs span {{ display: block; color: var(--soft); font-size: 13px; margin-top: 3px; }}
</style>
</head>
<body data-subject="barre-roles">

<header class="page">
  <h1>La barre de rôle, en vrai tableau d'enquête</h1>
  <p><b>Voté (26/12).</b> F1, sans les fils qui allaient aux coins du tableau (« Enlève ça »), P2 (photos carrées) et T0 (la barre bleue, « faudra la changer plus tard »).</p>
  <p><b>Codé (27/12).</b> Captures du jeu, avant en haut, maintenant en bas.</p>
  <p><img src="captures/jeu/nuit_avant_apres.jpg" alt="La nuit" style="width:100%;border:1px solid var(--line)"></p>
  <p><img src="captures/jeu/jour_avant_apres.jpg" alt="Le jour" style="width:100%;border:1px solid var(--line)"></p>
  <p><b>Ta demande.</b> « C'est pas du tout polished », « je veux des fils rouge et tout », et « je veux que ça améliore ma barre de rôle, pas partir sur un autre concept ».</p>
  <p><b>Ce qui ne bouge pas.</b> Le liège de la table la nuit, le même dans son cadre de bois le jour (tes choix L0 et F5, rangees-jour, 28 octobre), à la même place et à la même taille.
     Le logo du camp au-dessus, ses rôles dessous, dans l'ordre de la nuit. Le lotus corrompu, le rôle factice en noir et blanc, le clic qui ouvre le livre.</p>
  <p><b>Aujourd'hui.</b> Des portraits de 39 pixels, écrasés en carré et posés à plat, des logos dans une case grise, aucun relief, et une petite barre bleue sous le rôle qui joue.</p>
  <p><b>Référence.</b> Le liège du salon que tu as déjà choisi (fiches punaisées un peu de travers, papier clair), et trois jeux où le mur d'enquête tient par ses photos et son fil rouge.</p>
  <div class="br-refs">
    <a href="https://store.steampowered.com/app/1229030" target="_blank"><img src="img/ref_hand.webp" alt=""><span>A Hand With Many Fingers</span></a>
    <a href="https://store.steampowered.com/app/986130" target="_blank"><img src="img/ref_doubt.webp" alt=""><span>Shadows of Doubt</span></a>
    <a href="https://store.steampowered.com/app/2754380" target="_blank"><img src="img/ref_roottrees.webp" alt=""><span>The Roottrees are Dead</span></a>
  </div>
  <p><b>La scène.</b> Une vraie partie à 8, prise ce soir : ta table la nuit, puis le vote. La caméra, la lampe et le liège sont ceux du jeu. Elle date d'avant les six dessins de Fishiibo : les cartes ont encore les anciens, les photos du tableau ont déjà les nouveaux.
     Passe la souris ou le doigt sur une photo : elle se décroche et vient vers toi.</p>
  <p><b>Sans question.</b> Le rôle qui joue est éclairé et les autres s'assombrissent un peu. Tout a une épaisseur, une ombre, et prend la lumière de la pièce.</p>
</header>

<nav class="br-barre"><div><button data-t="auto" class="on">La nuit avance</button><button data-t="0.05">Début</button><button data-t="6.55">Tour de Va'ahl</button><button data-t="99">Fin de la nuit</button><i></i><button data-n="8" class="on">8 joueurs</button><button data-n="14">14 joueurs</button><i></i><button data-f="1">Rôle factice</button></div></nav>

<section data-forme="F1 F2 F3">
  <h2>Le fil</h2>
  <div class="stack">
  <div class="variant" data-id="X0" id="X0">
    <div class="vhead"><span class="vid">X0</span><span class="vname">Aujourd'hui</span></div>
    <div class="screen"><div class="stage"><img class="br-fond" src="img/nuit_actuel.webp" alt=""></div></div>
    <p></p>
    <div class="screen"><div class="stage"><img class="br-fond" data-x0 src="img/jour_actuel.webp" alt=""></div></div>
  </div>{"".join(variante(*v) for v in FIL)}
  </div>
</section>

<section data-suit>
  <h2>Les photos</h2>
  <div class="stack">{"".join(variante(*v) for v in PHOTO)}
  </div>
</section>

<section data-suit>
  <h2>La nuit, le temps qui reste au rôle réveillé</h2>
  <div class="stack">{"".join(variante(*v, jour=False) for v in TOUR)}
  </div>
</section>

<footer class="send">
  <label for="global">Une remarque générale ?</label>
  <textarea id="global"></textarea>
  <button id="send">Envoyer mes retours à Claude</button>
</footer>

<script>
  // ?vue=jour or gros with ?only=F1 : that frame of the variant (the kit keeps the first .screen it finds)
  (() => {{ const p = new URLSearchParams(location.search), v = p.get("vue"); document.addEventListener("mockforme", e => {{ window.brForme = e.detail.forme; }});
    if (p.get("only") && v) document.querySelectorAll('.variant[data-id="' + p.get("only") + '"] [data-vue]').forEach(e => {{ if (e.dataset.vue !== v) e.remove(); }}); }})();
</script>
<script src="../common/mock.js"></script>
<script type="module" src="page.js"></script>
</body>
</html>
'''
open(sys.argv[1] if len(sys.argv) > 1 else 'v1.html', 'w', encoding='utf-8').write(html)
