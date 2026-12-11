using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;

namespace FondDuJour
{
    // Erreur « normale » d'une IA (pas de clé, plus de crédit…) : on passe à la suivante
    public class EchecMoteur : Exception
    {
        public EchecMoteur(string message) : base(message) { }
    }

    // Ce qu'on demande à une IA
    public class Demande
    {
        public string Sujet;          // en français, tel que tapé
        public string SujetAnglais;   // traduit pour les IA gratuites
        public Style Style;
        public int Largeur, Hauteur;  // taille finale (écran)
        public Reglages Reglages;
        public Action<string> Etat = _ => { };
        public CancellationToken Annuler;
        public int Graine = new Random().Next(1, 999999);

        public double Rapport => (double)Largeur / Hauteur;

        public string PromptFrancais()
        {
            string forme = Rapport > 2.6 ? "panoramique très large (écran ultra-large " + FormatRapport() + ")"
                : Rapport > 1.2 ? "paysage (écran " + FormatRapport() + ")" : "portrait";
            var sb = new StringBuilder();
            sb.Append("Crée une image de fond d'écran d'ordinateur : ").Append(Sujet.TrimEnd('.', ' ')).Append(". ");
            sb.Append(StyleFrancais());
            sb.Append("Format ").Append(forme).Append(" : la scène remplit toute la largeur de l'image, le sujet principal est bien visible et pas coupé, ");
            sb.Append("décor riche jusqu'aux bords. Aucun texte, aucune lettre, aucun logo, aucun filigrane, aucun cadre.");
            return sb.ToString();
        }

        // ChatGPT sur le site ne fait que du 3:2 : on prévient que le haut et le bas seront coupés
        public string PromptChatGPTWeb()
        {
            var sb = new StringBuilder();
            sb.Append("Crée directement une image, sans me poser de question : ").Append(Sujet.TrimEnd('.', ' ')).Append(". ");
            sb.Append(StyleFrancais());
            sb.Append("Format paysage le plus large possible. IMPORTANT : l'image sera recadrée en bandeau très large pour un écran " + FormatRapport()
                + " (seule la bande horizontale du milieu sera gardée) : place le sujet principal en entier dans cette bande du milieu, "
                + "avec du décor qui continue jusqu'aux bords gauche et droit. Aucun texte, aucune lettre, aucun logo, aucun filigrane.");
            return sb.ToString();
        }

        public bool Minecraft => Sujet.IndexOf("minecraft", StringComparison.OrdinalIgnoreCase) >= 0 || Style.Nom.StartsWith("Minecraft");
        bool Realiste => Style.Nom == "Photo réaliste";

        string StyleFrancais()
        {
            if (!Minecraft) return string.IsNullOrEmpty(Style.Francais) ? "" : "Style : " + Style.Francais + ". ";
            // Sans ça, « Minecraft » + « photo réaliste » donne un paysage normal, sans aucun cube
            string s = "C'est le monde du jeu vidéo Minecraft : TOUT est fait de blocs cubiques bien visibles (terrain en escaliers de cubes, "
                + "arbres faits de cubes de bois et de feuilles, eau et montagnes en blocs, textures pixelisées 16x16), comme une vraie capture du jeu. ";
            if (Realiste) s += "Rendu ultra réaliste comme avec des shaders (lumière du soleil, ombres douces, reflets sur l'eau, brume), mais les cubes restent bien nets. ";
            else if (!Style.Nom.StartsWith("Minecraft") && !string.IsNullOrEmpty(Style.Francais)) s += "Ambiance : " + Style.Francais + ", mais toujours en cubes. ";
            return s;
        }

        public string PromptAnglais()
        {
            var sb = new StringBuilder();
            if (Minecraft)
            {
                sb.Append("Minecraft game screenshot, blocky voxel world made entirely of cubes, cubic blocks, pixelated 16x16 block textures, ");
                sb.Append(SujetAnglais.TrimEnd('.', ' '));
                if (Realiste) sb.Append(", realistic shaders, ray tracing, cinematic sunlight, soft shadows, reflections, volumetric fog");
                else if (!Style.Nom.StartsWith("Minecraft") && !string.IsNullOrEmpty(Style.Anglais)) sb.Append(", ").Append(Style.Anglais);
            }
            else
            {
                sb.Append(SujetAnglais.TrimEnd('.', ' '));
                if (!string.IsNullOrEmpty(Style.Anglais)) sb.Append(", ").Append(Style.Anglais);
            }
            sb.Append(Rapport > 2.6 ? ", ultra wide panoramic desktop wallpaper" : ", desktop wallpaper");
            sb.Append(", wide composition filling the whole frame, no text");
            return sb.ToString();
        }

        public string NegatifSelonSujet => Minecraft ? Negatif + ", smooth terrain, round shapes, realistic trees, photograph" : Negatif;

        public const string Negatif = "text, letters, words, watermark, signature, logo, frame, border, blurry, lowres, jpeg artifacts, deformed, ugly";

        string FormatRapport()
        {
            double r = Rapport;
            if (Math.Abs(r - 32.0 / 9) < 0.05) return "32:9";
            if (Math.Abs(r - 21.0 / 9) < 0.08) return "21:9";
            if (Math.Abs(r - 16.0 / 9) < 0.05) return "16:9";
            if (Math.Abs(r - 16.0 / 10) < 0.05) return "16:10";
            return r.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture) + ":1";
        }
    }

    // Une IA d'images
    public abstract class Generateur
    {
        public abstract string Id { get; }
        public abstract string Nom { get; }
        public abstract string Description { get; }
        public abstract string Court { get; }
        public virtual bool ActifAuDepart => true;
        // Part du bas de l'image à couper (logo de Pollinations)
        public virtual double CoupeBas => 0;

        // Vide si l'IA peut servir, sinon la raison (ex. « pas de clé »)
        public virtual string Indisponible(Reglages r) => "";

        public abstract byte[] Generer(Demande d);

        // Dans l'ordre de départ : la priorité qu'il a demandée (ChatGPT d'abord)
        public static readonly Generateur[] Tous = { new ChatGPTChrome(), new ChatGPT(), new Gemini(), new Horde(), new Pollinations() };

        public static Generateur Trouver(string id) => Tous.FirstOrDefault(g => g.Id == id);
    }

    // --- ChatGPT : l'API Images d'OpenAI (les modèles gpt-image de ChatGPT), avec sa clé
    public class ChatGPT : Generateur
    {
        public override string Id => "chatgpt";
        public override string Nom => "ChatGPT";
        public override string Description => "images de ChatGPT, avec ta clé OpenAI (quelques centimes par image)";
        public override string Court => "payant";
        static readonly string[] variables = { "OPENAI_API_KEY" };

        public static string Cle(Reglages r) => Reglages.Cle(r.CleOpenAI, variables);
        public static string Variable => Reglages.VariableTrouvee(variables);

        public override string Indisponible(Reglages r) => Cle(r).Length == 0 ? "pas de clé OpenAI" : "";

        public override byte[] Generer(Demande d)
        {
            string cle = Cle(d.Reglages);
            if (cle.Length == 0) throw new EchecMoteur("pas de clé OpenAI");
            string modele = string.IsNullOrWhiteSpace(d.Reglages.ModeleChatGPT) ? "gpt-image-2" : d.Reglages.ModeleChatGPT.Trim();
            string qualite = new[] { "low", "medium", "high" }.Contains(d.Reglages.QualiteChatGPT) ? d.Reglages.QualiteChatGPT : "medium";
            string derniere = null;
            foreach (string taille in Tailles(d))
            {
                var corps = new Dictionary<string, object>
                {
                    ["model"] = modele, ["prompt"] = d.PromptFrancais(), ["size"] = taille, ["quality"] = qualite, ["n"] = 1, ["output_format"] = "png",
                };
                d.Etat($"ChatGPT dessine ({modele}, {taille})…");
                var rep = Http.Envoyer("POST", "https://api.openai.com/v1/images/generations", Json.Ecrire(corps), d.Annuler, 360,
                    new Dictionary<string, string> { ["Authorization"] = "Bearer " + cle });
                if (rep.Code == 200)
                {
                    string b64 = Json.Chemin(Json.Lire(rep.Texte), "data", 0, "b64_json") as string;
                    if (string.IsNullOrEmpty(b64)) throw new EchecMoteur("réponse sans image");
                    return Convert.FromBase64String(b64);
                }
                string message = Json.Chemin(Http.LireJson(rep.Texte), "error", "message") as string ?? rep.Texte;
                string code = Json.Chemin(Http.LireJson(rep.Texte), "error", "code") as string ?? "";
                // Taille refusée par ce modèle : on essaie la suivante (ces refus ne coûtent rien)
                if (rep.Code == 400 && (message.IndexOf("size", StringComparison.OrdinalIgnoreCase) >= 0 || message.IndexOf("resolution", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    derniere = message;
                    Journal.Ecrire($"ChatGPT refuse la taille {taille} : {message}");
                    continue;
                }
                throw new EchecMoteur(Expliquer(rep.Code, code, message));
            }
            throw new EchecMoteur("aucune taille acceptée (" + derniere + ")");
        }

        static string Expliquer(int http, string code, string message)
        {
            if (code == "credit_balance_exhausted" || code == "insufficient_quota" || message.IndexOf("credit", StringComparison.OrdinalIgnoreCase) >= 0)
                return "plus de crédit OpenAI";
            if (http == 401) return "clé OpenAI refusée";
            if (http == 403) return "accès refusé (vérification de l'organisation OpenAI ?)";
            if (http == 429) return "trop de demandes, réessaie plus tard";
            if (code == "moderation_blocked" || message.IndexOf("safety", StringComparison.OrdinalIgnoreCase) >= 0) return "sujet refusé par ChatGPT";
            if (http == 404) return "modèle introuvable";
            return $"erreur {http} : {Http.Court(message)}";
        }

        // Le plus large possible d'abord (écran ultra-large), puis les tailles classiques
        static IEnumerable<string> Tailles(Demande d)
        {
            double r = Math.Min(3.0, Math.Max(1.0, d.Rapport));
            var l = new List<string>();
            if (d.Rapport > 1.6)
            {
                int h = 1024;
                int w = (int)Math.Round(h * r / 16) * 16;
                if (w > 3840) { w = 3840; h = (int)Math.Round(w / r / 16) * 16; }
                l.Add($"{w}x{h}");
                if (r > 1.9) l.Add($"{(int)Math.Round(864 * 16.0 / 9 / 16) * 16}x864");
            }
            l.Add(d.Rapport >= 1 ? "1536x1024" : "1024x1536");
            return l.Distinct();
        }
    }

    // --- Gemini (Google), avec une clé Google AI Studio
    public class Gemini : Generateur
    {
        public override string Id => "gemini";
        public override string Nom => "Gemini";
        public override string Description => "images de Google Gemini, avec une clé Google AI Studio";
        public override string Court => "avec une clé Google";
        static readonly string[] variables = { "GEMINI_API_KEY", "GOOGLE_API_KEY" };

        public static string Cle(Reglages r) => Reglages.Cle(r.CleGemini, variables);
        public static string Variable => Reglages.VariableTrouvee(variables);

        public override string Indisponible(Reglages r) => Cle(r).Length == 0 ? "pas encore de clé" : "";

        public override byte[] Generer(Demande d)
        {
            string cle = Cle(d.Reglages);
            if (cle.Length == 0) throw new EchecMoteur("pas de clé Google");
            var entetes = new Dictionary<string, string> { ["x-goog-api-key"] = cle };
            string modele = ChoisirModele(entetes, d.Annuler);
            string format = new[] { ("21:9", 21.0 / 9), ("16:9", 16.0 / 9), ("3:2", 1.5), ("4:3", 4.0 / 3), ("1:1", 1.0), ("3:4", 0.75), ("9:16", 9.0 / 16) }
                .OrderBy(f => Math.Abs(Math.Log(f.Item2 / d.Rapport))).First().Item1;
            var corps = new Dictionary<string, object>
            {
                ["contents"] = new[] { new Dictionary<string, object> { ["parts"] = new[] { new Dictionary<string, object> { ["text"] = d.PromptFrancais() } } } },
                ["generationConfig"] = new Dictionary<string, object>
                {
                    ["responseModalities"] = new[] { "IMAGE" },
                    ["imageConfig"] = new Dictionary<string, object> { ["aspectRatio"] = format },
                },
            };
            d.Etat($"Gemini dessine ({modele}, {format})…");
            var rep = Http.Envoyer("POST", $"https://generativelanguage.googleapis.com/v1beta/models/{modele}:generateContent", Json.Ecrire(corps), d.Annuler, 300, entetes);
            var json = Http.LireJson(rep.Texte);
            if (rep.Code != 200)
            {
                string message = Json.Chemin(json, "error", "message") as string ?? rep.Texte;
                if (rep.Code == 429) throw new EchecMoteur("limite du jour atteinte chez Gemini");
                if (rep.Code == 400 && message.IndexOf("API key", StringComparison.OrdinalIgnoreCase) >= 0) throw new EchecMoteur("clé Google refusée");
                if (rep.Code == 403) throw new EchecMoteur("clé Google refusée");
                throw new EchecMoteur($"erreur {rep.Code} : {Http.Court(message)}");
            }
            if (Json.Chemin(json, "candidates", 0, "content", "parts") is object[] parts)
                foreach (var p in parts)
                    if (Json.Chemin(p, "inlineData", "data") is string b64 && b64.Length > 0) return Convert.FromBase64String(b64);
            string raison = Json.Chemin(json, "candidates", 0, "finishReason") as string ?? Json.Chemin(json, "promptFeedback", "blockReason") as string;
            throw new EchecMoteur("pas d'image dans la réponse" + (raison != null ? " (" + raison + ")" : ""));
        }

        static string modeleTrouve;

        // Le meilleur modèle d'images que la clé peut utiliser
        static string ChoisirModele(Dictionary<string, string> entetes, CancellationToken annuler)
        {
            if (modeleTrouve != null) return modeleTrouve;
            try
            {
                var rep = Http.Envoyer("GET", "https://generativelanguage.googleapis.com/v1beta/models?pageSize=1000", null, annuler, 30, entetes);
                if (rep.Code == 200 && Json.Chemin(Json.Lire(rep.Texte), "models") is object[] modeles)
                {
                    var noms = modeles.Select(m => new
                    {
                        Nom = (Json.Chemin(m, "name") as string ?? "").Replace("models/", ""),
                        Methodes = (Json.Chemin(m, "supportedGenerationMethods") as object[] ?? new object[0]).OfType<string>().ToArray(),
                    })
                    .Where(m => m.Nom.StartsWith("gemini") && m.Nom.Contains("image") && m.Methodes.Contains("generateContent")).Select(m => m.Nom).ToList();
                    string choix = noms.Where(n => !n.Contains("preview")).OrderByDescending(n => n).FirstOrDefault() ?? noms.OrderByDescending(n => n).FirstOrDefault();
                    if (choix != null) return modeleTrouve = choix;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
            return "gemini-2.5-flash-image";
        }
    }

    // --- Pollinations : gratuit, sans compte (petite image, logo en bas à droite qu'on coupe)
    public class Pollinations : Generateur
    {
        public override string Id => "pollinations";
        public override string Nom => "Pollinations";
        public override string Description => "gratuit, sans compte, rapide (image moins grande)";
        public override string Court => "gratuit, rapide";
        public override double CoupeBas => 0.075;

        public override byte[] Generer(Demande d)
        {
            // On demande un peu plus haut que l'écran : le bas (avec le logo) sera coupé
            double r = d.Rapport * (1 - CoupeBas);
            int w = r >= 1 ? 2048 : (int)Math.Round(2048 * r);
            int h = r >= 1 ? (int)Math.Round(2048 / r) : 2048;
            string url = "https://image.pollinations.ai/prompt/" + Uri.EscapeDataString(d.PromptAnglais())
                + $"?width={w}&height={h}&seed={d.Graine}&nologo=true&negative_prompt=" + Uri.EscapeDataString(d.NegatifSelonSujet);
            d.Etat("Pollinations dessine…");
            for (int essai = 1; ; essai++)
            {
                var rep = Http.Telecharger(url, d.Annuler, 240);
                if (rep.Code == 200 && rep.Octets.Length > 2000 && (rep.Type ?? "").StartsWith("image")) return rep.Octets;
                string texte = rep.Octets.Length < 20000 ? Encoding.UTF8.GetString(rep.Octets) : "";
                string message = Json.Chemin(Http.LireJson(texte), "error", "message") as string ?? texte;
                if (rep.Code != 0) Journal.Ecrire($"Pollinations répond {rep.Code} : {Http.Court(message)}");
                // Gratuit = une image toutes les 45 s par connexion : on attend le temps demandé puis on réessaie
                // Serveur saturé (503 « Retry after 10s ») : pareil, on patiente un peu
                if ((rep.Code == 402 || rep.Code == 429 || rep.Code >= 500) && essai < 7)
                {
                    var m = System.Text.RegularExpressions.Regex.Match(message, @"[Rr]etry after (\d+)\s*s");
                    int attente = m.Success ? Math.Min(120, int.Parse(m.Groups[1].Value) + 3) : rep.Code >= 500 ? 15 : 50;
                    d.Etat(rep.Code >= 500 ? $"Pollinations est saturé, je réessaie dans {attente} s…" : $"Pollinations (gratuit) : une image toutes les 45 s, j'attends {attente} s…");
                    Attendre(d.Annuler, attente);
                    continue;
                }
                if (rep.Code == 402) throw new EchecMoteur("limite gratuite atteinte");
                throw new EchecMoteur(rep.Code == 0 ? "pas de connexion" : $"erreur {rep.Code} ({Http.Court(message)})");
            }
        }

        internal static void Attendre(CancellationToken annuler, int secondes)
        {
            if (annuler.WaitHandle.WaitOne(secondes * 1000)) throw new OperationCanceledException();
        }
    }

    // --- AI Horde : gratuit, des bénévoles font tourner les modèles (file d'attente, parfois plusieurs minutes)
    public class Horde : Generateur
    {
        public override string Id => "horde";
        public override string Nom => "AI Horde";
        public override string Description => "gratuit, sans compte, plus lent (file d'attente de bénévoles)";
        public override string Court => "gratuit, lent";
        const string Agent = "FondEcranDuJour:1.0:anonymous";

        public override byte[] Generer(Demande d)
        {
            string cle = Reglages.Dechiffrer(d.Reglages.CleHorde);
            if (cle.Length == 0) cle = "0000000000";
            // Environ 0,9 mégapixel en multiples de 64, puis agrandi x4 par Real-ESRGAN chez eux
            double r = Math.Max(0.28, Math.Min(3.6, d.Rapport));
            int h = (int)Math.Round(Math.Sqrt(900000 / r) / 64) * 64;
            int w = (int)Math.Round(h * r / 64) * 64;
            if (w > 2048) { w = 2048; h = (int)Math.Round(w / r / 64) * 64; }
            var corps = new Dictionary<string, object>
            {
                ["prompt"] = d.PromptAnglais() + " ### " + d.NegatifSelonSujet,
                ["nsfw"] = false, ["censor_nsfw"] = true, ["r2"] = true, ["shared"] = false, ["trusted_workers"] = false,
                ["models"] = d.Style.ModelesHorde,
                ["params"] = new Dictionary<string, object>
                {
                    ["width"] = w, ["height"] = h, ["steps"] = 28, ["cfg_scale"] = 6.0, ["sampler_name"] = "k_euler_a", ["n"] = 1,
                    ["seed"] = d.Graine.ToString(), ["karras"] = true, ["post_processing"] = new[] { "RealESRGAN_x4plus" },
                },
            };
            var entetes = new Dictionary<string, string> { ["apikey"] = cle, ["Client-Agent"] = Agent };
            d.Etat("AI Horde : je mets la demande dans la file…");
            var rep = Http.Envoyer("POST", "https://aihorde.net/api/v2/generate/async", Json.Ecrire(corps), d.Annuler, 60, entetes);
            if (rep.Code != 202 && rep.Code != 200)
                throw new EchecMoteur(rep.Code == 0 ? "pas de connexion" : $"demande refusée ({rep.Code} : {Http.Court(Json.Chemin(Http.LireJson(rep.Texte), "message") as string ?? rep.Texte)})");
            string id = Json.Chemin(Json.Lire(rep.Texte), "id") as string;
            if (string.IsNullOrEmpty(id)) throw new EchecMoteur("demande sans numéro");
            var debut = DateTime.Now;
            try
            {
                while (true)
                {
                    Pollinations.Attendre(d.Annuler, 6);
                    var c = Http.Envoyer("GET", "https://aihorde.net/api/v2/generate/check/" + id, null, d.Annuler, 30, entetes);
                    if (c.Code != 200) continue;
                    var j = Json.Lire(c.Texte);
                    if (Equals(Json.Chemin(j, "faulted"), true)) throw new EchecMoteur("la génération a planté chez eux");
                    if (Equals(Json.Chemin(j, "is_possible"), false)) throw new EchecMoteur("aucun bénévole n'a ce modèle en ce moment");
                    if (Equals(Json.Chemin(j, "done"), true)) break;
                    int place = Convert.ToInt32(Json.Chemin(j, "queue_position") ?? 0);
                    int attente = Convert.ToInt32(Json.Chemin(j, "wait_time") ?? 0);
                    bool enCours = Convert.ToInt32(Json.Chemin(j, "processing") ?? 0) > 0;
                    d.Etat(enCours ? "AI Horde dessine…" : $"AI Horde : place {place} dans la file (encore ~{Math.Max(attente, 1)} s)…");
                    if ((DateTime.Now - debut).TotalMinutes > 20) throw new EchecMoteur("trop d'attente (plus de 20 min)");
                }
                var s = Http.Envoyer("GET", "https://aihorde.net/api/v2/generate/status/" + id, null, d.Annuler, 30, entetes);
                var g = Json.Chemin(Json.Lire(s.Texte), "generations", 0);
                if (Equals(Json.Chemin(g, "censored"), true)) throw new EchecMoteur("image bloquée par leur filtre");
                string img = Json.Chemin(g, "img") as string;
                if (string.IsNullOrEmpty(img)) throw new EchecMoteur("image introuvable");
                if (img.StartsWith("http")) return Http.Telecharger(img, d.Annuler, 120).Octets;
                return Convert.FromBase64String(img);
            }
            catch
            {
                // On retire la demande de la file pour ne pas la laisser tourner pour rien
                try { Http.Envoyer("DELETE", "https://aihorde.net/api/v2/generate/status/" + id, null, CancellationToken.None, 15, entetes); } catch { }
                throw;
            }
        }
    }

    // Traduction du sujet pour les IA gratuites (qui comprennent mal le français) : MyMemory, sans clé
    public static class Traduction
    {
        public static string EnAnglais(string texte, CancellationToken annuler)
        {
            if (string.IsNullOrWhiteSpace(texte)) return texte;
            try
            {
                var rep = Http.Envoyer("GET", "https://api.mymemory.translated.net/get?langpair=fr|en&q=" + Uri.EscapeDataString(texte), null, annuler, 20, null);
                if (rep.Code == 200)
                {
                    var j = Json.Lire(rep.Texte);
                    string t = Json.Chemin(j, "responseData", "translatedText") as string;
                    if (!string.IsNullOrWhiteSpace(t) && t.IndexOf("MYMEMORY", StringComparison.OrdinalIgnoreCase) < 0 && t.IndexOf("QUERY LENGTH", StringComparison.OrdinalIgnoreCase) < 0)
                        return WebUtility.HtmlDecode(t);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
            return texte;
        }
    }

    public class Reponse
    {
        public int Code;
        public string Texte = "";
        public byte[] Octets = new byte[0];
        public string Type;
    }

    public static class Http
    {
        static Http()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
        }

        public static Reponse Envoyer(string methode, string url, string corpsJson, CancellationToken annuler, int secondes, Dictionary<string, string> entetes)
        {
            var r = Telecharger(url, annuler, secondes, methode, corpsJson, entetes);
            r.Texte = Encoding.UTF8.GetString(r.Octets);
            return r;
        }

        public static Reponse Telecharger(string url, CancellationToken annuler, int secondes, string methode = "GET", string corpsJson = null, Dictionary<string, string> entetes = null)
        {
            annuler.ThrowIfCancellationRequested();
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = methode;
            req.Timeout = secondes * 1000;
            req.ReadWriteTimeout = secondes * 1000;
            req.UserAgent = "FondEcranDuJour/1.0";
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            if (entetes != null) foreach (var e in entetes) req.Headers[e.Key] = e.Value;
            using (annuler.Register(() => { try { req.Abort(); } catch { } }))
            {
                try
                {
                    if (corpsJson != null)
                    {
                        byte[] b = Encoding.UTF8.GetBytes(corpsJson);
                        req.ContentType = "application/json; charset=utf-8";
                        req.ContentLength = b.Length;
                        using (var s = req.GetRequestStream()) s.Write(b, 0, b.Length);
                    }
                    using (var rep = (HttpWebResponse)req.GetResponse()) return Lire(rep);
                }
                catch (WebException e) when (e.Response is HttpWebResponse rep)
                {
                    using (rep) return Lire(rep);
                }
                catch (WebException e)
                {
                    annuler.ThrowIfCancellationRequested();
                    if (e.Status == WebExceptionStatus.Timeout) throw new EchecMoteur("pas de réponse à temps");
                    return new Reponse { Code = 0, Texte = e.Message };
                }
            }
        }

        static Reponse Lire(HttpWebResponse rep)
        {
            using (var s = rep.GetResponseStream())
            using (var m = new MemoryStream())
            {
                s.CopyTo(m);
                return new Reponse { Code = (int)rep.StatusCode, Octets = m.ToArray(), Type = rep.ContentType };
            }
        }

        public static object LireJson(string texte)
        {
            try { return Json.Lire(texte); } catch { return null; }
        }

        public static string Court(string s)
        {
            s = (s ?? "").Replace('\n', ' ').Replace('\r', ' ').Trim();
            return s.Length > 140 ? s.Substring(0, 140) + "…" : s;
        }

        // Internet est-il là ? (au démarrage du PC, le réseau arrive parfois après l'appli)
        public static bool Connecte()
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("https://www.msftconnecttest.com/connecttest.txt");
                req.Timeout = 8000;
                using (var r = (HttpWebResponse)req.GetResponse()) return r.StatusCode == HttpStatusCode.OK;
            }
            catch { return false; }
        }
    }
}
