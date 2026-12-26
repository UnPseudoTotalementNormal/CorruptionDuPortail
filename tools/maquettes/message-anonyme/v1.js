// The frames (static, before mock.js). v1-scene.js draws and plays them.
(() => {
  const FORMES = [
    ["X0", "Aujourd'hui", "Le vrai panneau du jeu. Passe sur « Feuille pleine » : une seule ligne, le début du message sort du cadre et on n'en voit que la fin."],
    ["F1", "Devant toi, elle se plie (par défaut)", "L'enveloppe vient du guéridon et s'ouvre, la feuille en sort et se déplie en grand. À l'envoi elle se replie sur ton texte, glisse dedans, et l'enveloppe part à la bougie. Le reste est flou, comme quand tu choisis un rôle."],
    ["F2", "Elle dépasse de l'enveloppe", "Pas de pli : tu écris sur ce qui dépasse, elle monte si tu écris plus, et tu la renfonces. Le plus rapide. La bougie reste visible, et la rangée du haut tant que le message est court."],
    ["F3", "Posée sur la table, ta patte la pousse", "La feuille est à plat sur le bois. Elle se plie en deux et ta patte la pousse dans l'enveloppe. La rangée du haut et la bougie restent visibles."],
  ];
  const ECRITURES = [
    ["E1", "fell", "La police du livre", "Celle des fiches et du livre des règles. Rien à ajouter au jeu, mais ça fait imprimé."],
    ["E2", "aurore", "À la plume (par défaut)", "Une vraie écriture à la main. Police libre (La Belle Aurore, licence OFL) à ajouter au jeu, tous les accents y sont."],
    ["E3", "decoupe", "Lettres découpées", "La lettre anonyme des vieux polars : chaque touche colle une lettre de journal. Avec les polices du jeu. Moins facile à lire quand c'est long."],
  ];
  const GESTES = [
    ["G1", "bouton", "Un clic sur « Envoyer » (par défaut)", "Comme aujourd'hui. L'animation se joue toute seule."],
    ["G2", "tire", "Tu la glisses toi-même", "Pas de bouton : tu attrapes la feuille et tu la tires dans l'enveloppe. Lâchée avant le bout, elle revient."],
    ["G3", "tenir", "Maintenir « Envoyer » une seconde", "Le même geste que pour valider ton vote (valider-vote v1, G2) : elle glisse tant que tu tiens. Lâché avant la fin, elle revient."],
  ];

  const frame = (id, name, text, forme, ecriture, geste, boucle) => `
    <div class="variant" data-id="${id}">
      <div class="vhead"><span class="vid">${id}</span><span class="vname">${name}</span></div>
      <p class="vdesc">${text}</p>
      <div class="screen"><div class="stage ma-stage" data-dessin="${forme}" data-ecriture="${ecriture}" data-geste="${geste}" data-boucle="${boucle}"${forme === "X0" ? ' data-x0' : ""}>
        <img class="ma-plein ma-fond" src="img/fond.webp" alt="">
        <img class="ma-plein ma-ecrit" alt="">
        <div class="ma-plein ma-ombre"></div>
        <video class="ma-plein ma-film" src="img/brule.mp4" muted playsinline preload="none"></video>
        <img class="ma-plein ma-panneau" ${forme === "X0" ? 'src="img/panneau.webp"' : ""} alt="">
        <div class="ma-champ"><span></span></div>
        <canvas class="ma-gl"></canvas>
        <div class="ma-lettre"></div>
        <textarea class="ma-saisie" spellcheck="false" autocomplete="off" aria-label="Ton message"></textarea>
        <div class="ma-retour"><svg viewBox="0 0 40 34" fill="none" stroke="currentColor" stroke-width="4" stroke-linecap="round" stroke-linejoin="round"><path d="M13 3 4 12l9 9M5 12h20a10 10 0 0 1 0 19h-9"/></svg>Clic<br>droit</div>
        <button type="button" class="ma-planche">Envoyer</button>
        <img class="ma-pousse" src="../curseur-patte/img/patte_idle.png" alt="">
        <img class="ma-patte" src="../curseur-patte/img/patte_idle.png" alt="">
      </div></div>
      <button type="button" class="ma-main">Essayer</button>
    </div>`;
  document.getElementById("ma-forme").innerHTML = FORMES.map(([id, n, t]) => frame(id, n, t, id, "aurore", "bouton", "tout")).join("");
  document.getElementById("ma-ecriture").innerHTML = ECRITURES.map(([id, e, n, t]) => frame(id, n, t, "suit", e, "bouton", "ecrit")).join("");
  document.getElementById("ma-geste").innerHTML = GESTES.map(([id, g, n, t]) => frame(id, n, t, "suit", "aurore", g, "tout")).join("");

  // mock.js says the layout before the scene is loaded: kept here for it.
  window.MA_FORME = new Map();
  document.addEventListener("mockforme", e => {
    window.MA_FORME.set(e.detail.section, e.detail.forme);
    if (window.MA_REDESSINE) window.MA_REDESSINE();
  });
})();
