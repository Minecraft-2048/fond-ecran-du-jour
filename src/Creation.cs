using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace FondDuJour
{
    public class Resultat
    {
        public string Fichier, Sujet, Moteur;
        public List<string> Echecs = new List<string>();
    }

    // Essaie les IA dans l'ordre de priorité jusqu'à ce qu'une réussisse
    public static class Creation
    {
        public static Resultat Creer(Reglages r, string sujet, Action<string> etat, CancellationToken annuler, bool appliquer = true, string seulement = null)
        {
            if (string.IsNullOrWhiteSpace(sujet)) throw new Exception("Écris d'abord ce que tu veux voir sur ton fond d'écran.");
            using (var m = new Mutex(false, "FondEcranDuJour-creation"))
            {
                bool pris;
                try { pris = m.WaitOne(0); } catch (AbandonedMutexException) { pris = true; }
                if (!pris) throw new Exception("Une image est déjà en train d'être créée (par le lancement automatique ?). Attends qu'elle soit finie.");
                try { return CreerSansVerrou(r, sujet.Trim(), etat, annuler, appliquer, seulement); }
                finally { m.ReleaseMutex(); }
            }
        }

        static Resultat CreerSansVerrou(Reglages r, string sujet, Action<string> etat, CancellationToken annuler, bool appliquer, string seulement)
        {
            var ecran = Images.TailleEcran();
            var d = new Demande { Sujet = sujet, Style = Styles.Trouver(r.Style), Largeur = ecran.Width, Hauteur = ecran.Height, Reglages = r, Etat = etat, Annuler = annuler };
            var res = new Resultat { Sujet = sujet };
            var ordre = seulement != null ? new[] { Generateur.Trouver(seulement) }
                : r.Moteurs.Where(m => m.Actif).Select(m => Generateur.Trouver(m.Id)).Where(g => g != null).ToArray();
            if (ordre.Length == 0) throw new Exception("Coche au moins une IA dans la liste.");
            Journal.Ecrire($"--- Nouvelle image : « {sujet} », style {d.Style.Nom}, écran {d.Largeur}x{d.Hauteur}, ordre : {string.Join(" > ", ordre.Select(g => g.Nom))}");

            foreach (var g in ordre)
            {
                annuler.ThrowIfCancellationRequested();
                string raison = g.Indisponible(r);
                if (raison.Length > 0)
                {
                    Noter(r, g, raison, res);
                    etat($"{g.Nom} : {raison}, je passe à la suivante.");
                    continue;
                }
                try
                {
                    if (d.SujetAnglais == null && (g is Pollinations || g is Horde))
                    {
                        etat("Je traduis le sujet en anglais pour les IA gratuites…");
                        d.SujetAnglais = Traduction.EnAnglais(sujet, annuler);
                        Journal.Ecrire($"Traduction : « {d.SujetAnglais} »");
                    }
                    var chrono = Stopwatch.StartNew();
                    byte[] octets = g.Generer(d);
                    etat($"{g.Nom} a fini, je prépare l'image pour ton écran…");
                    string fichier;
                    using (var brute = Images.Decoder(octets))
                    using (var finale = Images.Ajuster(brute, d.Largeur, d.Hauteur, g.CoupeBas))
                    {
                        Directory.CreateDirectory(Reglages.Dossier);
                        fichier = Path.Combine(Reglages.Dossier, Images.NomDeFichier(sujet, g.Nom, DateTime.Now));
                        finale.Save(fichier, ImageFormat.Png);
                        Journal.Ecrire($"{g.Nom} : réussi en {chrono.Elapsed.TotalSeconds:0} s (image reçue {brute.Width}x{brute.Height}) → {Path.GetFileName(fichier)}");
                    }
                    Noter(r, g, "réussi", res);
                    res.Fichier = fichier; res.Moteur = g.Nom;
                    if (appliquer)
                    {
                        etat("Je pose le fond d'écran…");
                        FondEcran.GarderOrigine(r);
                        FondEcran.Appliquer(fichier);
                    }
                    r.DerniereImage = fichier;
                    r.DernierJour = DateTime.Today.ToString("yyyy-MM-dd");
                    r.Enregistrer();
                    return res;
                }
                catch (OperationCanceledException) { Journal.Ecrire("Annulé."); throw; }
                catch (Exception e)
                {
                    if (annuler.IsCancellationRequested) throw new OperationCanceledException();
                    string message = e is EchecMoteur ? e.Message : "problème inattendu : " + Http.Court(e.Message);
                    Noter(r, g, message, res);
                    etat($"{g.Nom} : {message}, je passe à la suivante.");
                }
            }
            try { r.Enregistrer(); } catch { }
            throw new Exception("Aucune IA n'a réussi :\n• " + string.Join("\n• ", res.Echecs));
        }

        static void Noter(Reglages r, Generateur g, string message, Resultat res)
        {
            r.DernierEssai[g.Id] = DateTime.Now.ToString("dd/MM HH:mm") + " : " + message;
            if (message != "réussi") res.Echecs.Add(g.Nom + " : " + message);
            Journal.Ecrire(g.Nom + " : " + message);
        }
    }

    // Le lancement automatique (Planificateur de tâches de Windows) et l'installation de l'appli
    public static class Planif
    {
        public const string NomTache = "Fond d'écran du jour";
        public const string NomAppli = "Fond d'écran du jour";

        [DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr jeton, out IntPtr chemin);

        static string Telechargements()
        {
            if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out IntPtr p) == 0)
            {
                try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
            }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }

        // L'appli installée : là où le lancement automatique va la chercher
        public static string DossierInstalle => Path.Combine(Telechargements(), "Application fond d'écran du jour");
        public static string ExeInstalle => Path.Combine(DossierInstalle, NomAppli + ".exe");
        public static string ExeActuel => Process.GetCurrentProcess().MainModule.FileName;

        public static bool EstInstallee => string.Equals(Path.GetFullPath(ExeActuel), Path.GetFullPath(ExeInstalle), StringComparison.OrdinalIgnoreCase);

        // Copie l'appli dans son dossier (si besoin) et met un raccourci sur le Bureau
        public static void Installer()
        {
            if (!EstInstallee)
            {
                Directory.CreateDirectory(DossierInstalle);
                var source = new FileInfo(ExeActuel);
                var cible = new FileInfo(ExeInstalle);
                if (!cible.Exists || cible.Length != source.Length || cible.LastWriteTimeUtc != source.LastWriteTimeUtc)
                {
                    if (cible.Exists)
                    {
                        // Une ancienne copie peut être ouverte : Windows laisse renommer un .exe en marche
                        try { cible.Delete(); }
                        catch { File.Move(cible.FullName, Path.Combine(DossierInstalle, $"ancien-{DateTime.Now:HHmmss}.tmp")); }
                    }
                    File.Copy(source.FullName, cible.FullName, true);
                    Journal.Ecrire("Appli installée dans " + DossierInstalle);
                }
            }
            foreach (var vieux in Directory.GetFiles(DossierInstalle, "ancien-*.tmp")) { try { File.Delete(vieux); } catch { } }
            try { Raccourci(); } catch (Exception e) { Journal.Ecrire("Raccourci du Bureau impossible : " + e.Message); }
        }

        static void Raccourci()
        {
            string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), NomAppli + ".lnk");
            if (File.Exists(lnk)) return;
            var type = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(type);
            try
            {
                dynamic r = type.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                r.TargetPath = ExeInstalle;
                r.WorkingDirectory = DossierInstalle;
                r.IconLocation = ExeInstalle + ",0";
                r.Description = "Chaque jour, une IA dessine ton fond d'écran";
                r.Save();
                Marshal.FinalReleaseComObject(r);
            }
            finally { Marshal.FinalReleaseComObject(shell); }
        }

        public static bool TacheExiste(string nom = NomTache)
        {
            return Schtasks($"/query /tn \"{nom}\"", out _) == 0;
        }

        // Tous les jours à l'heure choisie, plus à l'ouverture de session (si l'ordi était éteint à l'heure prévue)
        public static void Activer(TimeSpan heure)
        {
            Installer();
            CreerTache(NomTache, ExeInstalle, DossierInstalle, heure);
            Journal.Ecrire($"Lancement automatique activé : tous les jours à {heure:hh\\:mm} (et à l'ouverture de session si l'heure est passée).");
        }

        public static void CreerTache(string nom, string exe, string dossier, TimeSpan heure)
        {
            string utilisateur = Environment.UserDomainName + "\\" + Environment.UserName;
            string debut = DateTime.Today.Add(heure).ToString("yyyy-MM-dd'T'HH:mm:ss");
            string xml = $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo>
    <Description>Chaque jour, une IA dessine un nouveau fond d'écran (appli « {NomAppli} »).</Description>
  </RegistrationInfo>
  <Triggers>
    <CalendarTrigger>
      <StartBoundary>{debut}</StartBoundary>
      <Enabled>true</Enabled>
      <ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay>
    </CalendarTrigger>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>{Echapper(utilisateur)}</UserId>
      <Delay>PT1M</Delay>
    </LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id=""Author"">
      <UserId>{Echapper(utilisateur)}</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>LeastPrivilege</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <StartWhenAvailable>true</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT1H</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context=""Author"">
    <Exec>
      <Command>{Echapper(exe)}</Command>
      <Arguments>--auto</Arguments>
      <WorkingDirectory>{Echapper(dossier)}</WorkingDirectory>
    </Exec>
  </Actions>
</Task>";
            string tmp = Path.Combine(Path.GetTempPath(), "fond-du-jour-tache.xml");
            File.WriteAllText(tmp, xml, Encoding.Unicode);
            try
            {
                if (Schtasks($"/create /tn \"{nom}\" /xml \"{tmp}\" /f", out string sortie) != 0)
                    throw new Exception("Windows n'a pas voulu créer le lancement automatique : " + sortie.Trim());
            }
            finally { try { File.Delete(tmp); } catch { } }
        }

        public static void Desactiver(string nom = NomTache)
        {
            if (TacheExiste(nom) && Schtasks($"/delete /tn \"{nom}\" /f", out string sortie) != 0)
                throw new Exception("Windows n'a pas voulu retirer le lancement automatique : " + sortie.Trim());
            if (nom == NomTache) Journal.Ecrire("Lancement automatique désactivé.");
        }

        static string Echapper(string s) => System.Security.SecurityElement.Escape(s);

        static int Schtasks(string arguments, out string sortie)
        {
            var psi = new ProcessStartInfo("schtasks.exe", arguments)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage),
                StandardErrorEncoding = Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage),
            };
            using (var p = Process.Start(psi))
            {
                string o = p.StandardOutput.ReadToEnd(), e = p.StandardError.ReadToEnd();
                p.WaitForExit();
                sortie = o + e;
                return p.ExitCode;
            }
        }
    }
}
