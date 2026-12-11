using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace FondDuJour
{
    // Essais en ligne de commande. Toujours avec FDJ_DOSSIER (dossier d'essai) et FDJ_PAS_DE_FOND=1 (on ne touche pas au vrai fond d'écran).
    static class Essais
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);

        // Capture fidèle (zones de texte et listes comprises) même hors de l'écran
        static void Capturer(Form f, string png)
        {
            using (var b = new Bitmap(f.Width, f.Height))
            {
                using (var g = Graphics.FromImage(b))
                {
                    IntPtr hdc = g.GetHdc();
                    PrintWindow(f.Handle, hdc, 2);
                    g.ReleaseHdc(hdc);
                }
                b.Save(png, ImageFormat.Png);
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            if (Environment.GetEnvironmentVariable("FDJ_PAS_DE_FOND") != "1" || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FDJ_DOSSIER")))
            {
                Console.WriteLine("Refusé : mets FDJ_DOSSIER (dossier d'essai) et FDJ_PAS_DE_FOND=1 avant de lancer les essais.");
                return 2;
            }
            try
            {
                switch (args.Length > 0 ? args[0] : "")
                {
                    case "lire-fond":
                        Console.WriteLine(FondEcran.Lire());
                        Console.WriteLine("Taille visée : " + Images.TailleEcran());
                        return 0;

                    case "moteur":
                    {
                        var r = Reglages.Charger();
                        if (args.Length > 3) r.Style = args[3];
                        var res = Creation.Creer(r, args[2], t => Console.WriteLine("  … " + t), CancellationToken.None, appliquer: true, seulement: args[1]);
                        using (var b = Images.Ouvrir(res.Fichier)) Console.WriteLine($"OK {res.Moteur} : {res.Fichier} ({b.Width}x{b.Height})");
                        return 0;
                    }

                    case "chaine":
                    {
                        // Toute la liste de priorité, comme le bouton « Créer maintenant »
                        var r = Reglages.Charger();
                        r.Sujets = args[1];
                        var res = Creation.Creer(r, args[1], t => Console.WriteLine("  … " + t), CancellationToken.None);
                        Console.WriteLine($"OK {res.Moteur} : {res.Fichier}");
                        foreach (var e in res.Echecs) Console.WriteLine("  échec avant : " + e);
                        return 0;
                    }

                    case "ajuster":
                    {
                        // ajuster <image> <sortie> <coupeBas>
                        using (var b = Images.Decoder(File.ReadAllBytes(args[1])))
                        using (var f = Images.Ajuster(b, 5120, 1440, double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture)))
                            f.Save(args[2], ImageFormat.Png);
                        Console.WriteLine("OK " + args[2]);
                        return 0;
                    }

                    case "tache":
                    {
                        // Crée une tâche d'essai (autre nom, programme factice), vérifie qu'elle existe, puis la retire
                        string nom = "Fond d'écran du jour (essai Claude)";
                        Planif.CreerTache(nom, @"C:\Windows\System32\rundll32.exe", @"C:\Windows\System32", new TimeSpan(8, 30, 0));
                        bool existe = Planif.TacheExiste(nom);
                        Planif.Desactiver(nom);
                        Console.WriteLine($"tâche créée : {existe}, retirée : {!Planif.TacheExiste(nom)}");
                        return existe ? 0 : 1;
                    }

                    case "capture":
                    {
                        // Dessine la fenêtre dans un PNG sans l'afficher à l'écran
                        var f = new Fenetre { StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000), ShowInTaskbar = false };
                        f.Show();
                        var fin = DateTime.Now.AddSeconds(4);
                        while (DateTime.Now < fin) { Application.DoEvents(); Thread.Sleep(50); }
                        Capturer(f, args[1]);
                        if (args.Length > 2)
                        {
                            var c = new FenetreCles(Reglages.Charger()) { StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000), ShowInTaskbar = false };
                            c.Show();
                            for (int i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(50); }
                            Capturer(c, args[2]);
                            c.Close();
                        }
                        f.Close();
                        Console.WriteLine("OK " + args[1]);
                        return 0;
                    }
                }
                Console.WriteLine("Commandes : lire-fond | moteur <id> <sujet> [style] | chaine <sujet> | ajuster <img> <sortie> <coupe> | tache | capture <png> [png-cles]");
                return 2;
            }
            catch (Exception e)
            {
                Console.WriteLine("ÉCHEC : " + e.Message);
                return 1;
            }
        }
    }
}
