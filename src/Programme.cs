using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Fond d'écran du jour")]
[assembly: AssemblyProduct("Fond d'écran du jour")]
[assembly: AssemblyDescription("Chaque jour, une IA dessine ton fond d'écran")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace FondDuJour
{
    static class Programme
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            // Une erreur imprévue est notée en entier dans journal.txt, sans la grande fenêtre d'erreur de .NET
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Journal.Ecrire("ERREUR GRAVE : " + e.ExceptionObject);
            if (args.Contains("--auto")) return Automatique.Lancer();
            var fenetre = new Fenetre();
            DateTime derniereBulle = DateTime.MinValue;
            Application.ThreadException += (s, e) =>
            {
                Journal.Ecrire("ERREUR dans la fenêtre : " + e.Exception);
                try { fenetre.ReparerImages(); } catch { }
                if ((DateTime.Now - derniereBulle).TotalSeconds > 30)
                {
                    derniereBulle = DateTime.Now;
                    MessageBox.Show(fenetre, "Petit souci d'affichage, l'appli continue.\nLe détail est noté dans journal.txt (dossier des images).\n\n" + e.Exception.Message,
                        Planif.NomAppli, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
            Application.Run(fenetre);
            return 0;
        }
    }

    // Lancé chaque jour par le Planificateur de tâches : crée l'image du jour sans ouvrir de fenêtre
    static class Automatique
    {
        public static int Lancer()
        {
            var r = Reglages.Charger();
            string aujourdhui = DateTime.Today.ToString("yyyy-MM-dd");
            if (!r.ChaqueJour) { Journal.Ecrire("Lancement automatique : désactivé dans l'appli, rien à faire."); return 0; }
            if (r.DernierJour == aujourdhui) { Journal.Ecrire("Lancement automatique : l'image du jour est déjà faite."); return 0; }
            if (DateTime.Now.TimeOfDay < r.HeureDuJour) { Journal.Ecrire($"Lancement automatique : trop tôt (avant {r.Heure}), j'attends l'heure prévue."); return 0; }
            string sujet = r.SujetDuJour(DateTime.Today);
            if (sujet == null) { Journal.Ecrire("Lancement automatique : aucun sujet."); return 0; }

            Journal.Ecrire("Lancement automatique : c'est parti.");
            Exception derniere = null;
            for (int essai = 1; essai <= 3; essai++)
            {
                // Au démarrage du PC, internet peut arriver un peu après
                for (int i = 0; i < 20 && !Http.Connecte(); i++) Thread.Sleep(15000);
                try
                {
                    r = Reglages.Charger();
                    if (r.DernierJour == aujourdhui) return 0;
                    var res = Creation.Creer(r, sujet, _ => { }, CancellationToken.None);
                    Notifier("Nouveau fond d'écran !", $"« {res.Sujet} », dessiné par {res.Moteur}.");
                    return 0;
                }
                catch (Exception e)
                {
                    derniere = e;
                    Journal.Ecrire($"Lancement automatique, essai {essai} raté : {e.Message}");
                    if (e.Message.StartsWith("Une image est déjà")) return 0;
                    if (essai < 3) Thread.Sleep(TimeSpan.FromMinutes(8));
                }
            }
            Notifier("Pas de nouveau fond aujourd'hui", "Aucune IA n'a répondu. Je réessaierai à ta prochaine ouverture de session.\n" + Http.Court(derniere?.Message));
            return 1;
        }

        // Petite bulle Windows en bas à droite ; un clic dessus ouvre l'appli
        static void Notifier(string titre, string texte)
        {
            if (Environment.GetEnvironmentVariable("FDJ_PAS_DE_FOND") == "1") return;
            using (var icone = new NotifyIcon())
            {
                try { icone.Icon = Icon.ExtractAssociatedIcon(Planif.ExeActuel); } catch { icone.Icon = SystemIcons.Application; }
                icone.Text = Planif.NomAppli;
                icone.Visible = true;
                icone.BalloonTipClicked += (s, e) => { try { Process.Start(Planif.ExeActuel); } catch { } Application.ExitThread(); };
                icone.ShowBalloonTip(10000, titre, texte.Length > 250 ? texte.Substring(0, 250) : texte, ToolTipIcon.Info);
                var minuteur = new System.Windows.Forms.Timer { Interval = 15000 };
                minuteur.Tick += (s, e) => Application.ExitThread();
                minuteur.Start();
                Application.Run();
                icone.Visible = false;
            }
        }
    }
}
