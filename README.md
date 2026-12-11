# Fond d'écran du jour

**Chaque jour, une IA dessine ton fond d'écran Windows.** Tu choisis ce que tu veux voir (un paysage Minecraft, un dragon, une ville futuriste…) et un style. L'appli fait dessiner l'image par une IA, l'ajuste à la taille de ton écran et la pose en fond d'écran, tous les jours à l'heure de ton choix.

![La fenêtre de l'appli](docs/fenetre.jpg)

![Exemple : « Un paysage Minecraft », dessiné par ChatGPT](docs/exemple-minecraft-chatgpt.jpg)

## Télécharger

1. Prends `Fond-ecran-du-jour.exe` dans la dernière version, sur la page [Releases](../../releases).
2. Lance-le. Windows peut afficher « Windows a protégé votre ordinateur », parce que l'exe n'est pas signé : clique **Informations complémentaires** puis **Exécuter quand même**.

C'est un seul fichier, sans installation. Il faut Windows 10 ou 11 (.NET Framework 4.8, déjà présent sur Windows).

## Utilisation

1. **Ce que tu veux voir** : un sujet par ligne. S'il y en a plusieurs, l'appli en prend un différent chaque jour, dans l'ordre.
2. **Style** : photo réaliste, Minecraft (blocs), image 3D, anime, aquarelle, pixel art, néon…
3. **Les IA, par ordre de priorité** : la première qui marche fait l'image. Les flèches ▲▼ changent l'ordre, et décocher une IA la met de côté.
4. **Tous les jours** : coche la case et choisis l'heure. L'appli se copie dans `Téléchargements\Application fond d'écran du jour`, met un raccourci sur le Bureau et crée une tâche planifiée Windows. Si l'ordi est éteint à cette heure-là, elle fera l'image dès qu'il est allumé.

D'autres boutons :
- **Créer mon fond d'écran maintenant**, pour ne pas attendre le lendemain.
- **Mes derniers fonds** : clique sur une vignette pour remettre une ancienne image.
- **Remettre mon fond d'origine** : avant son premier changement, l'appli garde une copie de ton fond d'écran.

Les images, les réglages et le journal (`journal.txt`) sont dans `Images\Fonds d'écran du jour`.

## Les IA

| IA | Ce qu'il faut | Remarques |
|---|---|---|
| **ChatGPT (Chrome)** | ton compte ChatGPT dans Chrome + l'extension (voir plus bas) | gratuit, 2 ou 3 images par jour avec un compte gratuit, environ 1 minute |
| **ChatGPT** | une clé OpenAI avec du crédit | payant, environ 5 centimes l'image en qualité normale |
| **Gemini** | une clé Google AI Studio | |
| **AI Horde** | rien (une clé gratuite fait passer plus vite) | gratuit, réseau de bénévoles, de 3 à 20 minutes selon la file d'attente |
| **Pollinations** | rien | gratuit et rapide, mais petite image (une par 45 secondes au maximum) |

Les clés se collent dans **Clés et réglages des IA…**. L'appli les garde chiffrées avec ton compte Windows (DPAPI). Elle lit aussi les variables d'environnement `OPENAI_API_KEY` et `GEMINI_API_KEY`.

### L'extension Chrome pour ChatGPT

L'extension est rangée dans l'exe. Pour l'installer :

1. Dans l'appli : **Clés et réglages des IA…**, choisis le **profil Chrome** où tu es connecté à ChatGPT, puis **Installer l'extension…**. L'appli copie l'extension dans `Téléchargements\Application fond d'écran du jour\Extension Chrome` et ouvre `chrome://extensions`.
2. Dans Chrome : active **Mode développeur** (en haut à droite).
3. Clique **Charger l'extension non empaquetée** et choisis le dossier **Extension Chrome**.

Pour chaque image, l'appli ouvre un onglet ChatGPT dans ce profil. L'extension écrit la demande, attend l'image, la renvoie à l'appli puis ferme l'onglet. L'image et la demande ne passent que par ton PC (adresse `127.0.0.1:47613`) et par chatgpt.com.

> ⚠️ **Attention :** faire utiliser le site de ChatGPT par un programme est contraire aux conditions d'utilisation d'OpenAI. Ton compte peut être limité ou suspendu. Si tu as moins de 18 ans, demande d'abord l'accord d'un parent. Tu peux aussi simplement décocher « ChatGPT (Chrome) » : l'appli passera aux autres IA.

## Compiler soi-même

Il faut le [SDK .NET](https://dotnet.microsoft.com/download) (pour son compilateur C#) et les assemblys de référence .NET Framework 4.8 (pack de ciblage, souvent déjà installé avec Visual Studio). Ensuite, dans PowerShell :

```powershell
.\construire.ps1
```

Tu obtiens `Fond d'écran du jour.exe`. Les essais (`obj\Essais.exe`) ne touchent jamais au vrai fond d'écran : ils exigent les variables `FDJ_DOSSIER` (un dossier d'essai) et `FDJ_PAS_DE_FOND=1`.

Le code :
- `src/` : l'appli (C# WinForms) ;
- `extension/` : l'extension Chrome (Manifest V3) ;
- `tests/` : les essais.

---

## English

**Daily AI wallpaper for Windows.** Pick a subject and a style. Every day, the app asks an image AI to draw it, fits the image to your screen and sets it as your wallpaper.

AIs are tried in an order you choose:
- ChatGPT through a small Chrome extension, using your own account;
- the OpenAI API;
- Gemini;
- AI Horde;
- Pollinations.

Download the exe from [Releases](../../releases). The interface is in French. Note that automating the ChatGPT website goes against OpenAI's terms of use.

## Licence

MIT. Voir [LICENSE](LICENSE).
