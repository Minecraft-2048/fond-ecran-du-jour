using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace FondDuJour
{
    // --- ChatGPT dans Chrome : l'extension « Fond d'écran du jour » fait dessiner l'image avec SON compte ChatGPT
    // L'appli ouvre un onglet http://127.0.0.1:47613/reveil dans le bon profil Chrome ; l'extension y prend la demande,
    // emmène l'onglet sur chatgpt.com, attend l'image et la renvoie ici. Tout reste sur ce PC (127.0.0.1).
    public class ChatGPTChrome : Generateur
    {
        public override string Id => "chatgpt-chrome";
        public override string Nom => "ChatGPT (Chrome)";
        public override string Description => "ton compte ChatGPT dans Chrome, par l'extension (gratuit, 2 ou 3 images par jour)";
        public override string Court => "ton compte";
        public const int Port = 47613;

        public override string Indisponible(Reglages r) => Chrome.Exe == null ? "Chrome introuvable" : "";

        public override byte[] Generer(Demande d)
        {
            string exe = Chrome.Exe ?? throw new EchecMoteur("Chrome introuvable");
            string id = DateTime.Now.ToString("yyyyMMddHHmmss");
            string prompt = d.PromptChatGPTWeb();
            var ecoute = new TcpListener(IPAddress.Loopback, Port);
            try { ecoute.Start(); }
            catch (SocketException) { throw new EchecMoteur($"le port {Port} est déjà pris"); }

            var etatServeur = new EtatServeur { Id = id, Prompt = prompt, Etat = d.Etat };
            var fil = new Thread(() =>
            {
                while (true)
                {
                    TcpClient c;
                    try { c = ecoute.AcceptTcpClient(); } catch { return; }
                    try { using (c) Traiter(c, etatServeur); } catch (Exception e) { Journal.Ecrire("Serveur local : " + e.Message); }
                }
            }) { IsBackground = true };
            fil.Start();
            try
            {
                string profil = string.IsNullOrEmpty(d.Reglages.ProfilChrome) ? Chrome.DernierProfil() : d.Reglages.ProfilChrome;
                d.Etat("J'ouvre un onglet ChatGPT dans Chrome…");
                if (Environment.GetEnvironmentVariable("FDJ_PAS_DE_CHROME") != "1")
                    Process.Start(new ProcessStartInfo(exe, (profil != null ? $"--profile-directory=\"{profil}\" " : "") + $"http://127.0.0.1:{Port}/reveil?id={id}") { UseShellExecute = false });

                // L'extension doit prendre la demande vite, sinon elle n'est pas installée dans ce profil
                var limite = DateTime.Now.AddSeconds(75);
                while (!etatServeur.Pris)
                {
                    if (WaitHandle.WaitAny(new[] { etatServeur.Fini.WaitHandle, d.Annuler.WaitHandle }, 500) == 1) throw new OperationCanceledException();
                    if (DateTime.Now > limite) throw new EchecMoteur("l'extension Chrome n'a pas répondu (pas installée dans ce profil Chrome ?)");
                }
                d.Etat("ChatGPT (Chrome) a la demande…");
                int r = WaitHandle.WaitAny(new[] { etatServeur.Fini.WaitHandle, d.Annuler.WaitHandle }, TimeSpan.FromMinutes(8));
                if (r == 1) throw new OperationCanceledException();
                if (r == WaitHandle.WaitTimeout) throw new EchecMoteur("pas d'image au bout de 8 minutes");
                if (etatServeur.Erreur != null) throw new EchecMoteur(Http.Court(etatServeur.Erreur));
                if (etatServeur.Image == null || etatServeur.Image.Length < 5000) throw new EchecMoteur("image vide");
                return etatServeur.Image;
            }
            finally { try { ecoute.Stop(); } catch { } }
        }

        class EtatServeur
        {
            public string Id, Prompt, Erreur;
            public volatile bool Pris;
            public byte[] Image;
            public Action<string> Etat;
            public readonly ManualResetEventSlim Fini = new ManualResetEventSlim();
        }

        // Un tout petit serveur HTTP : /reveil (page), /travail (la demande), /etat, /image, /erreur
        static void Traiter(TcpClient c, EtatServeur s)
        {
            c.ReceiveTimeout = 30000; c.SendTimeout = 30000;
            var flux = c.GetStream();
            var entete = new MemoryStream();
            int fin = 0;
            while (fin < 4)
            {
                int b = flux.ReadByte();
                if (b < 0) return;
                entete.WriteByte((byte)b);
                fin = (b == '\r' || b == '\n') ? (fin + 1) : 0;
                if (entete.Length > 16384) return;
            }
            var lignes = Encoding.ASCII.GetString(entete.ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.None);
            var premiere = lignes[0].Split(' ');
            if (premiere.Length < 2) return;
            string methode = premiere[0], chemin = premiere[1].Split('?')[0];
            long longueur = 0;
            foreach (var l in lignes)
                if (l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) long.TryParse(l.Substring(15).Trim(), out longueur);
            if (longueur > 64L * 1024 * 1024) { Repondre(flux, 413, "text/plain", "trop gros"); return; }
            var corps = new byte[longueur];
            int lu = 0;
            while (lu < longueur) { int n = flux.Read(corps, lu, (int)longueur - lu); if (n <= 0) break; lu += n; }

            string idDemande = premiere[1].Contains("id=") ? Uri.UnescapeDataString(premiere[1].Substring(premiere[1].IndexOf("id=") + 3).Split('&')[0]) : null;
            bool bonId = idDemande == s.Id;

            if (methode == "OPTIONS") { Repondre(flux, 204, "text/plain", ""); return; }
            if (methode == "GET" && chemin == "/reveil")
            {
                Repondre(flux, 200, "text/html; charset=utf-8",
                    "<!DOCTYPE html><meta charset=utf-8><title>Fond d'écran du jour</title><body style=\"font:18px Segoe UI;background:#16181e;color:#eee;padding:40px\">"
                    + "<h2>Fond d'écran du jour</h2><p>ChatGPT va dessiner ton fond d'écran dans cet onglet…</p>"
                    + "<p style=color:#999>Si rien ne se passe, l'extension « Fond d'écran du jour » n'est pas installée dans ce profil Chrome.</p>");
                return;
            }
            if (methode == "GET" && chemin == "/travail")
            {
                if (s.Pris || s.Fini.IsSet) { Repondre(flux, 204, "text/plain", ""); return; }
                s.Pris = true;
                Repondre(flux, 200, "application/json; charset=utf-8", Json.Ecrire(new Dictionary<string, object> { ["id"] = s.Id, ["prompt"] = s.Prompt }));
                return;
            }
            if (methode == "POST" && bonId && chemin == "/etat")
            {
                s.Etat("ChatGPT (Chrome) : " + Http.Court(Encoding.UTF8.GetString(corps)));
                Repondre(flux, 200, "text/plain", "ok");
                return;
            }
            if (methode == "POST" && bonId && chemin == "/image")
            {
                s.Image = corps; s.Fini.Set();
                Repondre(flux, 200, "text/plain", "ok");
                return;
            }
            if (methode == "POST" && bonId && chemin == "/erreur")
            {
                s.Erreur = Encoding.UTF8.GetString(corps); s.Fini.Set();
                Journal.Ecrire("Extension Chrome : " + s.Erreur);
                Repondre(flux, 200, "text/plain", "ok");
                return;
            }
            Repondre(flux, 404, "text/plain", "inconnu");
        }

        static void Repondre(NetworkStream flux, int code, string type, string texte)
        {
            byte[] corps = Encoding.UTF8.GetBytes(texte);
            string statut = code == 200 ? "OK" : code == 204 ? "No Content" : code == 404 ? "Not Found" : "Error";
            string e = $"HTTP/1.1 {code} {statut}\r\nContent-Type: {type}\r\nContent-Length: {corps.Length}\r\nAccess-Control-Allow-Origin: *\r\n"
                + "Access-Control-Allow-Methods: GET, POST, OPTIONS\r\nAccess-Control-Allow-Headers: *\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
            byte[] b = Encoding.ASCII.GetBytes(e);
            flux.Write(b, 0, b.Length);
            flux.Write(corps, 0, corps.Length);
        }
    }

    // Où est Chrome, et quels profils il a
    public static class Chrome
    {
        public static string Exe
        {
            get
            {
                var candidats = new List<string>();
                try
                {
                    using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe"))
                        if (k?.GetValue(null) is string p) candidats.Add(p.Trim('"'));
                    using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe"))
                        if (k?.GetValue(null) is string p) candidats.Add(p.Trim('"'));
                }
                catch { }
                foreach (var racine in new[] { Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("ProgramFiles(x86)"), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) })
                    if (!string.IsNullOrEmpty(racine)) candidats.Add(Path.Combine(racine, @"Google\Chrome\Application\chrome.exe"));
                return candidats.FirstOrDefault(File.Exists);
            }
        }

        static string LocalState => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Google\Chrome\User Data\Local State");

        static object LireLocalState()
        {
            try
            {
                using (var f = new FileStream(LocalState, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(f, Encoding.UTF8)) return Json.Lire(r.ReadToEnd());
            }
            catch { return null; }
        }

        // (dossier du profil, nom affiché dans Chrome)
        public static List<KeyValuePair<string, string>> Profils()
        {
            var l = new List<KeyValuePair<string, string>>();
            if (Json.Chemin(LireLocalState(), "profile", "info_cache") is IDictionary<string, object> cache)
                foreach (var p in cache)
                    l.Add(new KeyValuePair<string, string>(p.Key, Json.Chemin(p.Value, "name") as string ?? p.Key));
            return l.OrderBy(p => p.Key == "Default" ? "" : p.Key).ToList();
        }

        public static string DernierProfil() => Json.Chemin(LireLocalState(), "profile", "last_used") as string;

        public static void Ouvrir(string profil, string url)
        {
            string exe = Exe ?? throw new Exception("Chrome est introuvable sur ce PC.");
            Process.Start(new ProcessStartInfo(exe, (string.IsNullOrEmpty(profil) ? "" : $"--profile-directory=\"{profil}\" ") + url) { UseShellExecute = false });
        }

        // L'extension est rangée dans l'appli : on la recopie à côté de l'appli installée
        public static string ExtraireExtension()
        {
            string dossier = Path.Combine(Planif.DossierInstalle, "Extension Chrome");
            Directory.CreateDirectory(dossier);
            var asm = typeof(Chrome).Assembly;
            foreach (var nom in asm.GetManifestResourceNames().Where(n => n.StartsWith("extension/")))
                using (var s = asm.GetManifestResourceStream(nom))
                using (var f = File.Create(Path.Combine(dossier, nom.Substring("extension/".Length))))
                    s.CopyTo(f);
            return dossier;
        }
    }
}
