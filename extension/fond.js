// Extension « Fond d'écran du jour » : quand l'appli Windows ouvre l'onglet http://127.0.0.1:47613/reveil,
// on prend sa demande, on emmène CET onglet sur chatgpt.com (ton compte), on attend l'image et on la rend à l'appli.
// Rien ne part ailleurs que vers chatgpt.com et vers l'appli sur ce PC (127.0.0.1).
const APPLI = "http://127.0.0.1:47613";
let enCours = false;

chrome.tabs.onUpdated.addListener((tabId, info, tab) => {
  if (info.status === "complete" && tab.url && tab.url.startsWith(APPLI + "/reveil")) demarrer(tabId);
});

// Messages d'avancement envoyés par la page ChatGPT (ils gardent aussi l'extension éveillée)
chrome.runtime.onMessage.addListener((m) => {
  if (m && m.fdj === "etat") envoyer("etat", m.id, m.texte);
});

async function envoyer(chemin, id, corps) {
  try {
    await fetch(`${APPLI}/${chemin}?id=${encodeURIComponent(id)}`, { method: "POST", body: corps });
  } catch (e) { /* l'appli n'attend plus */ }
}

async function demarrer(tabId) {
  if (enCours) return;
  let travail;
  try {
    const r = await fetch(APPLI + "/travail", { cache: "no-store" });
    if (r.status !== 200) return;
    travail = await r.json();
  } catch (e) { return; }
  enCours = true;
  try {
    // ?q= : ChatGPT remplit et envoie la demande tout seul (la page sait aussi la taper si besoin)
    await chrome.tabs.update(tabId, { url: "https://chatgpt.com/?q=" + encodeURIComponent(travail.prompt) });
    await chargement(tabId);
    const [res] = await chrome.scripting.executeScript({ target: { tabId }, func: dessiner, args: [travail.id, travail.prompt] });
    const r = res && res.result;
    if (!r || !r.ok) {
      await envoyer("erreur", travail.id, (r && r.message) || "pas de réponse de la page ChatGPT");
      return; // on laisse l'onglet ouvert pour voir ce qui s'est passé
    }
    const blob = r.donnees ? await (await fetch(r.donnees)).blob() : await (await fetch(r.src, { credentials: "include" })).blob();
    await envoyer("image", travail.id, blob);
    setTimeout(() => chrome.tabs.remove(tabId).catch(() => {}), 1500);
  } catch (e) {
    await envoyer("erreur", travail.id, "extension : " + ((e && e.message) || e));
  } finally {
    enCours = false;
  }
}

function chargement(tabId) {
  return new Promise((resolve) => {
    const delai = setTimeout(() => { chrome.tabs.onUpdated.removeListener(suivre); resolve(); }, 45000);
    function suivre(id, info, tab) {
      if (id === tabId && info.status === "complete" && tab.url && tab.url.startsWith("https://chatgpt.com")) {
        clearTimeout(delai);
        chrome.tabs.onUpdated.removeListener(suivre);
        resolve();
      }
    }
    chrome.tabs.onUpdated.addListener(suivre);
  });
}

// Tourne DANS la page chatgpt.com : envoie la demande si besoin, attend l'image finie, la renvoie
async function dessiner(id, prompt) {
  const pause = (ms) => new Promise((r) => setTimeout(r, ms));
  const etat = (t) => { try { chrome.runtime.sendMessage({ fdj: "etat", id, texte: t }); } catch (e) {} };
  const debut = Date.now();
  // Repères de la page ChatGPT (nouveaux noms de déc. 2026, et anciens au cas où)
  const USER = '[data-user-message-bubble="true"], [data-accepted-prompt-id], [data-message-author-role="user"]';
  const REPONSE = '[data-response-body], [data-message-author-role="assistant"]';
  const nbUser = () => document.querySelectorAll(USER).length;
  const apresDernierUser = (e) => { const u = [...document.querySelectorAll(USER)].pop(); return !u || !!(u.compareDocumentPosition(e) & Node.DOCUMENT_POSITION_FOLLOWING); };
  const editeur = () => document.querySelector('#prompt-textarea, div.ProseMirror[contenteditable="true"]');
  const connexion = () => document.querySelector('[data-testid="login-button"], a[href*="/auth/login"], button[data-testid="welcome-login-button"]');

  for (let i = 0; i < 60 && !editeur(); i++) await pause(500);
  if (!editeur()) return { ok: false, message: connexion() ? "tu n'es pas connecté à ChatGPT dans ce Chrome" : "la page ChatGPT ne s'affiche pas" };

  // La demande est normalement partie toute seule grâce à ?q= ; sinon on la tape et on l'envoie
  for (let i = 0; i < 20 && nbUser() === 0; i++) await pause(500);
  if (nbUser() === 0) {
    const ed = editeur();
    ed.focus();
    document.execCommand("selectAll", false, null);
    document.execCommand("insertText", false, prompt);
    await pause(1200);
    // La touche Entrée simulée marche (vérifié le 11/12/2026) ; sinon le bouton « Envoyer »
    ed.dispatchEvent(new KeyboardEvent("keydown", { key: "Enter", code: "Enter", keyCode: 13, which: 13, bubbles: true, cancelable: true }));
    for (let i = 0; i < 8 && nbUser() === 0; i++) await pause(500);
    const bouton = document.querySelector('[data-testid="send-button"], #composer-submit-button, button[aria-label="Envoyer"], button[aria-label="Send prompt"], button[aria-label="Send"]');
    if (nbUser() === 0 && bouton && !bouton.disabled) bouton.click();
    for (let i = 0; i < 16 && nbUser() === 0; i++) await pause(500);
    if (nbUser() === 0) return { ok: false, message: connexion() ? "tu n'es pas connecté à ChatGPT dans ce Chrome" : "la demande n'a pas pu être envoyée" };
  }
  etat("demande envoyée, ChatGPT dessine…");

  const versDonnees = (blob) => new Promise((ok, ko) => { const f = new FileReader(); f.onload = () => ok(f.result); f.onerror = ko; f.readAsDataURL(blob); });
  let src = "", stable = 0, sansImage = 0, dernierEtat = Date.now();
  while (Date.now() - debut < 7.5 * 60 * 1000) {
    await pause(2000);
    const reponses = [...document.querySelectorAll(REPONSE)].filter(apresDernierUser);
    const derniere = reponses[reponses.length - 1];
    const occupe = !!document.querySelector('[data-testid="stop-button"], button[aria-label*="Arrêter"], button[aria-label*="Stop"]');
    // Les grandes images arrivées après ta demande (pas celles de tes messages)
    const zone = document.querySelector("main") || document.body;
    const images = [...zone.querySelectorAll("img")].filter((i) => i.complete && i.naturalWidth >= 512 && !i.closest(USER) && apresDernierUser(i));
    if (images.length) {
      sansImage = 0;
      const img = images[images.length - 1];
      if (img.src === src && !occupe) stable++; else { stable = 0; src = img.src; }
      const telecharger = [...zone.querySelectorAll('button[aria-label*="élécharger"], button[aria-label*="ownload"]')].some(apresDernierUser);
      // Finie quand rien ne bouge depuis 10 s (ou 4 s si le bouton « Télécharger » est là) : pas d'aperçu flou à moitié fait
      if (stable >= 5 || (telecharger && stable >= 2)) {
        try {
          const rep = await fetch(img.src, { credentials: "include" });
          if (rep.ok) { const b = await rep.blob(); if (b.size > 10000) return { ok: true, donnees: await versDonnees(b) }; }
        } catch (e) {}
        try {
          const c = document.createElement("canvas");
          c.width = img.naturalWidth; c.height = img.naturalHeight;
          c.getContext("2d").drawImage(img, 0, 0);
          return { ok: true, donnees: c.toDataURL("image/png") };
        } catch (e) {}
        return { ok: true, src: img.src };
      }
    } else if (!occupe && derniere && derniere.innerText.trim().length > 0) {
      // Réponse finie sans image depuis 60 s : limite d'images atteinte, refus…
      if (++sansImage >= 30) return { ok: false, message: "ChatGPT a répondu sans image : " + derniere.innerText.trim().replace(/\s+/g, " ").slice(0, 240) };
    } else sansImage = 0;
    if (Date.now() - dernierEtat > 10000) {
      etat(images.length ? "l'image arrive…" : "ChatGPT dessine… (" + Math.round((Date.now() - debut) / 1000) + " s)");
      dernierEtat = Date.now();
    }
  }
  return { ok: false, message: "trop long (plus de 7 minutes)" };
}
