using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace FondDuJour
{
    // Une IA de la liste de priorité, et si elle est cochée
    public class MoteurChoisi
    {
        public string Id { get; set; }
        public bool Actif { get; set; }
    }

    // Tout ce que l'appli retient, dans « Images\Fonds d'écran du jour\reglages.json »
    public class Reglages
    {
        public string Sujets { get; set; } = "un paysage de montagne enneigé au lever du soleil";
        public string Style { get; set; } = Styles.Liste[0].Nom;
        public List<MoteurChoisi> Moteurs { get; set; } = new List<MoteurChoisi>();
        public bool ChaqueJour { get; set; }
        public string Heure { get; set; } = "08:00";
        public string QualiteChatGPT { get; set; } = "medium";
        public string ModeleChatGPT { get; set; } = "gpt-image-2";
        public string CleOpenAI { get; set; } = "";
        public string CleGemini { get; set; } = "";
        public string CleHorde { get; set; } = "";
        public string DernierJour { get; set; } = "";
        public string ProfilChrome { get; set; } = "";
        public string FondOrigine { get; set; } = "";
        public int Version { get; set; }
        public string DerniereImage { get; set; } = "";
        public Dictionary<string, string> DernierEssai { get; set; } = new Dictionary<string, string>();

        static readonly object verrou = new object();

        public static string Dossier
        {
            get
            {
                string force = Environment.GetEnvironmentVariable("FDJ_DOSSIER");
                if (!string.IsNullOrWhiteSpace(force)) return force;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Fonds d'écran du jour");
            }
        }

        static string Fichier => Path.Combine(Dossier, "reglages.json");

        public static Reglages Charger()
        {
            Reglages r = null;
            try
            {
                if (File.Exists(Fichier))
                    r = new JavaScriptSerializer().Deserialize<Reglages>(File.ReadAllText(Fichier, Encoding.UTF8));
            }
            catch (Exception e) { Journal.Ecrire("Réglages illisibles, je repars des réglages de départ : " + e.Message); }
            r = r ?? new Reglages();
            r.Completer();
            return r;
        }

        // Ajoute les IA manquantes (nouvelle version de l'appli) et retire les inconnues
        void Completer()
        {
            if (Moteurs == null) Moteurs = new List<MoteurChoisi>();
            if (DernierEssai == null) DernierEssai = new Dictionary<string, string>();
            Moteurs = Moteurs.Where(m => m != null && Generateur.Tous.Any(g => g.Id == m.Id)).GroupBy(m => m.Id).Select(g => g.First()).ToList();
            // Une IA ajoutée par une nouvelle version prend sa place de départ dans la liste
            for (int i = 0; i < Generateur.Tous.Length; i++)
            {
                var g = Generateur.Tous[i];
                if (!Moteurs.Any(m => m.Id == g.Id)) Moteurs.Insert(Math.Min(i, Moteurs.Count), new MoteurChoisi { Id = g.Id, Actif = g.ActifAuDepart });
            }
            if (Version < 2)
            {
                // Version 2 : AI Horde (lent mais beau) passe devant Pollinations (rapide mais flou)
                int h = Moteurs.FindIndex(m => m.Id == "horde"), p = Moteurs.FindIndex(m => m.Id == "pollinations");
                if (h > p && p >= 0) { var x = Moteurs[h]; Moteurs.RemoveAt(h); Moteurs.Insert(p, x); }
                Version = 2;
            }
            if (!Styles.Liste.Any(s => s.Nom == Style)) Style = Styles.Liste[0].Nom;
            if (!TimeSpan.TryParse(Heure, out _)) Heure = "08:00";
        }

        public void Enregistrer()
        {
            lock (verrou)
            {
                Directory.CreateDirectory(Dossier);
                string tmp = Fichier + ".tmp";
                File.WriteAllText(tmp, Json.Joli(new JavaScriptSerializer().Serialize(this)), new UTF8Encoding(false));
                if (File.Exists(Fichier)) File.Replace(tmp, Fichier, null);
                else File.Move(tmp, Fichier);
            }
        }

        [ScriptIgnore] public TimeSpan HeureDuJour => TimeSpan.TryParse(Heure, out var t) ? t : new TimeSpan(8, 0, 0);

        [ScriptIgnore] public string[] ListeSujets => (Sujets ?? "").Split('\n').Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();

        // Un sujet différent chaque jour, dans l'ordre de la liste
        public string SujetDuJour(DateTime jour)
        {
            var l = ListeSujets;
            if (l.Length == 0) return null;
            int n = (int)((jour.Date - new DateTime(2026, 1, 1)).TotalDays % l.Length);
            if (n < 0) n += l.Length;
            return l[n];
        }

        // --- clés : chiffrées pour ce compte Windows (DPAPI), jamais en clair dans le fichier
        public static string Chiffrer(string cle)
        {
            if (string.IsNullOrWhiteSpace(cle)) return "";
            return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(cle.Trim()), null, DataProtectionScope.CurrentUser));
        }

        public static string Dechiffrer(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(s), null, DataProtectionScope.CurrentUser)); }
            catch { return ""; }
        }

        // La clé collée dans l'appli, sinon celle des variables d'environnement de Windows
        public static string Cle(string chiffree, params string[] variables)
        {
            string c = Dechiffrer(chiffree);
            if (c.Length > 0) return c;
            foreach (var v in variables)
            {
                string e = Environment.GetEnvironmentVariable(v) ?? Environment.GetEnvironmentVariable(v, EnvironmentVariableTarget.User);
                if (!string.IsNullOrWhiteSpace(e)) return e.Trim();
            }
            return "";
        }

        public static string VariableTrouvee(params string[] variables)
        {
            foreach (var v in variables)
                if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(v) ?? Environment.GetEnvironmentVariable(v, EnvironmentVariableTarget.User))) return v;
            return null;
        }
    }

    // Les styles proposés : une phrase pour ChatGPT/Gemini (français) et une pour les IA gratuites (anglais)
    public class Style
    {
        public string Nom, Francais, Anglais;
        public string[] ModelesHorde;
    }

    public static class Styles
    {
        static readonly string[] realiste = { "Juggernaut XL", "AlbedoBase XL (SDXL)", "Realistic Vision", "AbsoluteReality" };
        static readonly string[] general = { "AlbedoBase XL (SDXL)", "Juggernaut XL", "Dreamshaper", "Deliberate" };
        static readonly string[] anime = { "Nova Anime XL", "Anything Diffusion", "AlbedoBase XL (SDXL)" };

        public static readonly Style[] Liste =
        {
            new Style { Nom = "Photo réaliste", Francais = "une vraie photo réaliste, très détaillée, avec une belle lumière", Anglais = "photorealistic photograph, highly detailed, beautiful lighting, sharp focus", ModelesHorde = realiste },
            new Style { Nom = "Minecraft (blocs)", Francais = "le monde du jeu Minecraft, tout en blocs cubiques", Anglais = "", ModelesHorde = general },
            new Style { Nom = "Fantastique épique", Francais = "un art fantastique épique, grandiose et lumineux", Anglais = "epic fantasy concept art, dramatic lighting, highly detailed, majestic", ModelesHorde = general },
            new Style { Nom = "Image 3D (film d'animation)", Francais = "une image 3D façon film d'animation, couleurs vives", Anglais = "3D render, animated movie style, vibrant colors, soft lighting", ModelesHorde = general },
            new Style { Nom = "Anime / manga", Francais = "le style d'un décor d'anime japonais, très détaillé", Anglais = "anime style background art, highly detailed, vibrant", ModelesHorde = anime },
            new Style { Nom = "Dessin animé", Francais = "un dessin animé coloré et joyeux", Anglais = "colorful cartoon illustration, clean lines, cheerful", ModelesHorde = general },
            new Style { Nom = "Peinture", Francais = "une peinture à l'huile pleine de couleurs", Anglais = "oil painting, painterly brush strokes, rich colors", ModelesHorde = general },
            new Style { Nom = "Aquarelle", Francais = "une aquarelle douce et lumineuse", Anglais = "soft watercolor painting, delicate colors", ModelesHorde = general },
            new Style { Nom = "Pixel art", Francais = "du pixel art rétro très soigné", Anglais = "detailed pixel art, retro 16-bit video game style", ModelesHorde = general },
            new Style { Nom = "Néon / futuriste", Francais = "un univers futuriste aux néons, ambiance de nuit", Anglais = "futuristic neon cyberpunk scene, night, glowing lights, highly detailed", ModelesHorde = general },
            new Style { Nom = "Juste mon texte", Francais = "", Anglais = "", ModelesHorde = general },
        };

        public static Style Trouver(string nom) => Liste.FirstOrDefault(s => s.Nom == nom) ?? Liste[0];
    }

    // Petit journal des essais, à côté des images
    public static class Journal
    {
        static readonly object verrou = new object();

        public static string Fichier => Path.Combine(Reglages.Dossier, "journal.txt");

        public static void Ecrire(string texte)
        {
            try
            {
                lock (verrou)
                {
                    Directory.CreateDirectory(Reglages.Dossier);
                    var fi = new FileInfo(Fichier);
                    if (fi.Exists && fi.Length > 512 * 1024)
                    {
                        var lignes = File.ReadAllLines(Fichier, Encoding.UTF8);
                        File.WriteAllLines(Fichier, lignes.Skip(lignes.Length / 2), new UTF8Encoding(false));
                    }
                    File.AppendAllText(Fichier, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + texte + Environment.NewLine, new UTF8Encoding(false));
                }
            }
            catch { }
        }
    }

    public static class Json
    {
        // Met en forme le JSON pour qu'il reste lisible si on ouvre le fichier
        public static string Joli(string json)
        {
            var sb = new StringBuilder();
            int niveau = 0; bool chaine = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (chaine)
                {
                    sb.Append(c);
                    if (c == '\\' && i + 1 < json.Length) { sb.Append(json[++i]); continue; }
                    if (c == '"') chaine = false;
                    continue;
                }
                switch (c)
                {
                    case '"': chaine = true; sb.Append(c); break;
                    case '{': case '[': sb.Append(c).Append('\n').Append(' ', ++niveau * 2); break;
                    case '}': case ']': sb.Append('\n').Append(' ', --niveau * 2).Append(c); break;
                    case ',': sb.Append(c).Append('\n').Append(' ', niveau * 2); break;
                    case ':': sb.Append(": "); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        public static object Lire(string json)
        {
            return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 }.DeserializeObject(json);
        }

        public static string Ecrire(object o)
        {
            return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(o);
        }

        // Accès pratique : Json.Chemin(obj, "data", 0, "b64_json")
        public static object Chemin(object o, params object[] etapes)
        {
            foreach (var e in etapes)
            {
                if (o == null) return null;
                if (e is string k) o = (o as IDictionary<string, object>) is IDictionary<string, object> d && d.TryGetValue(k, out var v) ? v : null;
                else if (e is int i) o = (o as object[]) is object[] a && i < a.Length ? a[i] : (o as System.Collections.ArrayList) is System.Collections.ArrayList al && i < al.Count ? al[i] : null;
            }
            return o;
        }
    }
}
