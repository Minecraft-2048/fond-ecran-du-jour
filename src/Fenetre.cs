using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FondDuJour
{
    public class Fenetre : Form
    {
        public static readonly Color Fond = Color.FromArgb(22, 24, 30), Carte = Color.FromArgb(32, 35, 44), Champ = Color.FromArgb(42, 46, 58),
            Texte = Color.FromArgb(236, 238, 244), Gris = Color.FromArgb(150, 156, 172), Accent = Color.FromArgb(255, 140, 60), Vert = Color.FromArgb(110, 210, 140);

        readonly Reglages r = Reglages.Charger();
        readonly PictureBox apercu = new PictureBox();
        readonly Label legende = new Label(), etat = new Label();
        readonly TextBox sujets = new TextBox();
        readonly ComboBox style = new ComboBox();
        readonly CheckedListBox moteurs = new CheckedListBox();
        readonly CheckBox chaqueJour = new CheckBox();
        readonly DateTimePicker heure = new DateTimePicker();
        readonly Button creer = new Button(), arreter = new Button();
        readonly FlowLayoutPanel historique = new FlowLayoutPanel();
        readonly System.Windows.Forms.Timer sauvegarde = new System.Windows.Forms.Timer { Interval = 800 };
        readonly System.Windows.Forms.Timer changementHeure = new System.Windows.Forms.Timer { Interval = 1500 };
        CancellationTokenSource annulation;
        bool chargement = true;

        class Ligne
        {
            public Generateur G; public Reglages R;
            public override string ToString()
            {
                string pb = G.Indisponible(R);
                string s = G.Nom + "  —  " + G.Court;
                if (pb.Length > 0) return s + "  ·  " + pb;
                if (R.DernierEssai.TryGetValue(G.Id, out var d))
                {
                    int i = d.IndexOf(" : ");
                    string quand = i > 0 ? d.Substring(0, Math.Min(5, i)) : "", quoi = i > 0 ? d.Substring(i + 3) : d;
                    s += quoi == "réussi" ? "  ·  a marché le " + quand : "  ·  " + quoi + " (" + quand + ")";
                }
                return s;
            }
        }

        public Fenetre()
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = Planif.NomAppli;
            try { Icon = Icon.ExtractAssociatedIcon(Planif.ExeActuel); } catch { }
            BackColor = Fond; ForeColor = Texte;
            Font = new Font("Segoe UI", 10F);
            ClientSize = new Size(980, 860);
            MinimumSize = new Size(900, 700);
            StartPosition = FormStartPosition.CenterScreen;

            var titre = Etiquette("Fond d'écran du jour", 20, 12, 600, 36, new Font("Segoe UI Semibold", 18F));
            Etiquette("Chaque jour, une IA dessine ton fond d'écran (ChatGPT d'abord, puis les autres si besoin).", 22, 50, 900, 22).ForeColor = Gris;

            apercu.SetBounds(20, 80, 940, 264);
            apercu.SizeMode = PictureBoxSizeMode.Zoom;
            apercu.BackColor = Color.FromArgb(12, 13, 17);
            apercu.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            apercu.Cursor = Cursors.Hand;
            apercu.Click += (s, e) => { if (File.Exists(r.DerniereImage)) Process.Start(r.DerniereImage); };
            Controls.Add(apercu);
            legende.SetBounds(20, 348, 940, 22);
            legende.ForeColor = Gris;
            legende.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(legende);

            // 1. Sujets
            Etiquette("1.  Ce que tu veux voir", 20, 384, 440, 24, new Font("Segoe UI Semibold", 11F));
            sujets.SetBounds(20, 410, 440, 82);
            sujets.Multiline = true; sujets.ScrollBars = ScrollBars.Vertical; sujets.AcceptsReturn = true;
            Habiller(sujets);
            Controls.Add(sujets);
            sujets.Text = (r.Sujets ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n");
            sujets.TextChanged += (s, e) => { r.Sujets = sujets.Text.Replace("\r\n", "\n"); Changement(); };
            Etiquette("Un sujet par ligne. S'il y en a plusieurs, l'appli en prend un différent chaque jour, dans l'ordre.", 20, 495, 440, 40).ForeColor = Gris;

            // 2. Style
            Etiquette("2.  Style", 20, 540, 440, 24, new Font("Segoe UI Semibold", 11F));
            style.SetBounds(20, 566, 300, 28);
            style.DropDownStyle = ComboBoxStyle.DropDownList;
            style.FlatStyle = FlatStyle.Flat;
            Habiller(style);
            Controls.Add(style);
            style.Items.AddRange(Styles.Liste.Select(x => (object)x.Nom).ToArray());
            style.SelectedItem = r.Style;
            style.SelectedIndexChanged += (s, e) => { r.Style = (string)style.SelectedItem; Changement(); };

            // 3. Les IA par priorité
            Etiquette("3.  Les IA, par ordre de priorité", 500, 384, 460, 24, new Font("Segoe UI Semibold", 11F)).Anchor = AnchorStyles.Top | AnchorStyles.Left;
            moteurs.SetBounds(500, 410, 410, 110);
            moteurs.CheckOnClick = true; moteurs.IntegralHeight = false;
            moteurs.HorizontalScrollbar = false;
            Habiller(moteurs);
            moteurs.BorderStyle = BorderStyle.None;
            Controls.Add(moteurs);
            RemplirMoteurs();
            moteurs.ItemCheck += (s, e) =>
            {
                if (chargement) return;
                r.Moteurs[e.Index].Actif = e.NewValue == CheckState.Checked;
                Changement();
            };
            var haut = Bouton("▲", 918, 410, 42, 52, (s, e) => Deplacer(-1));
            var bas = Bouton("▼", 918, 468, 42, 52, (s, e) => Deplacer(+1));
            Etiquette("La première qui marche fait l'image. ▲▼ pour changer l'ordre, décoche pour ne pas l'utiliser.", 500, 523, 460, 40).ForeColor = Gris;
            Bouton("Clés et réglages des IA…", 500, 566, 230, 30, (s, e) => OuvrirCles());

            // 4. Tous les jours
            Etiquette("4.  Tous les jours", 20, 612, 440, 24, new Font("Segoe UI Semibold", 11F));
            chaqueJour.SetBounds(20, 640, 250, 28);
            chaqueJour.Text = "Nouveau fond tous les jours à";
            chaqueJour.ForeColor = Texte;
            Controls.Add(chaqueJour);
            heure.SetBounds(272, 640, 90, 28);
            heure.Format = DateTimePickerFormat.Custom; heure.CustomFormat = "HH:mm"; heure.ShowUpDown = true;
            heure.Value = DateTime.Today.Add(r.HeureDuJour);
            Controls.Add(heure);
            Etiquette("Si l'ordi est éteint à cette heure-là, il le fera dès que tu l'allumes.", 20, 670, 440, 22).ForeColor = Gris;
            chaqueJour.Checked = r.ChaqueJour && Planif.TacheExiste();
            chaqueJour.CheckedChanged += (s, e) => ChangerChaqueJour();
            heure.ValueChanged += (s, e) => { if (chargement) return; r.Heure = heure.Value.ToString("HH:mm"); Changement(); changementHeure.Stop(); changementHeure.Start(); };
            changementHeure.Tick += (s, e) => { changementHeure.Stop(); if (chaqueJour.Checked) Activer(); };

            // Boutons principaux
            creer.SetBounds(500, 612, 380, 48);
            creer.Text = "Créer mon fond d'écran maintenant";
            creer.Font = new Font("Segoe UI Semibold", 12F);
            creer.FlatStyle = FlatStyle.Flat; creer.FlatAppearance.BorderSize = 0;
            creer.BackColor = Accent; creer.ForeColor = Color.FromArgb(30, 20, 10);
            creer.Cursor = Cursors.Hand;
            creer.Click += (s, e) => Lancer();
            Controls.Add(creer);
            arreter.SetBounds(886, 612, 74, 48);
            arreter.Text = "Arrêter";
            arreter.FlatStyle = FlatStyle.Flat; arreter.BackColor = Champ; arreter.ForeColor = Texte;
            arreter.Visible = false;
            arreter.Click += (s, e) => { annulation?.Cancel(); etat.Text = "J'arrête…"; };
            Controls.Add(arreter);
            etat.SetBounds(500, 664, 460, 46);
            etat.ForeColor = Gris;
            Controls.Add(etat);

            // Historique
            Etiquette("Mes derniers fonds  (clique pour remettre)", 20, 712, 400, 24, new Font("Segoe UI Semibold", 11F));
            Bouton("Remettre mon fond d'origine", 494, 708, 230, 30, (s, e) => RemettreOrigine());
            Bouton("Ouvrir le dossier des images", 730, 708, 230, 30, (s, e) => { Directory.CreateDirectory(Reglages.Dossier); Process.Start("explorer.exe", "\"" + Reglages.Dossier + "\""); });
            historique.SetBounds(20, 742, 940, 104);
            historique.AutoScroll = true; historique.WrapContents = false;
            historique.BackColor = Carte;
            historique.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(historique);

            sauvegarde.Tick += (s, e) => { sauvegarde.Stop(); Enregistrer(); };
            FormClosing += (s, e) => { annulation?.Cancel(); Enregistrer(); };
            Shown += (s, e) => { ChargerApercu(); ChargerHistorique(); MettreAJourInstallee(); };
            ResumeLayout(false);
            chargement = false;
            ChargerApercu();
            if (string.IsNullOrEmpty(etat.Text))
                etat.Text = ChatGPT.Cle(r).Length == 0 ? "Pas de clé OpenAI : ChatGPT sera sauté (voir « Clés et réglages des IA »)." : "Prêt.";
        }

        Label Etiquette(string texte, int x, int y, int l, int h, Font police = null)
        {
            var e = new Label { Text = texte, ForeColor = Texte, BackColor = Color.Transparent };
            e.SetBounds(x, y, l, h);
            if (police != null) e.Font = police;
            Controls.Add(e);
            return e;
        }

        Button Bouton(string texte, int x, int y, int l, int h, EventHandler clic)
        {
            var b = new Button { Text = texte, FlatStyle = FlatStyle.Flat, BackColor = Champ, ForeColor = Texte, Cursor = Cursors.Hand };
            b.FlatAppearance.BorderColor = Color.FromArgb(70, 76, 92);
            b.SetBounds(x, y, l, h);
            b.Click += clic;
            Controls.Add(b);
            return b;
        }

        static void Habiller(Control c)
        {
            c.BackColor = Champ; c.ForeColor = Texte;
            if (c is TextBox t) t.BorderStyle = BorderStyle.FixedSingle;
        }

        void Changement()
        {
            if (chargement) return;
            sauvegarde.Stop(); sauvegarde.Start();
        }

        void Enregistrer()
        {
            try { r.Enregistrer(); } catch (Exception e) { etat.Text = "Impossible d'enregistrer les réglages : " + e.Message; }
        }

        void RemplirMoteurs()
        {
            bool avant = chargement;
            chargement = true;
            int sel = moteurs.SelectedIndex;
            moteurs.Items.Clear();
            foreach (var m in r.Moteurs)
                moteurs.Items.Add(new Ligne { G = Generateur.Trouver(m.Id), R = r }, m.Actif);
            if (sel >= 0 && sel < moteurs.Items.Count) moteurs.SelectedIndex = sel;
            chargement = avant;
        }

        void Deplacer(int sens)
        {
            int i = moteurs.SelectedIndex, j = i + sens;
            if (i < 0 || j < 0 || j >= r.Moteurs.Count) return;
            var m = r.Moteurs[i]; r.Moteurs[i] = r.Moteurs[j]; r.Moteurs[j] = m;
            RemplirMoteurs();
            moteurs.SelectedIndex = j;
            Changement();
        }

        void OuvrirCles()
        {
            using (var f = new FenetreCles(r))
                if (f.ShowDialog(this) == DialogResult.OK) { Enregistrer(); RemplirMoteurs(); }
        }

        void ChangerChaqueJour()
        {
            if (chargement) return;
            if (chaqueJour.Checked) Activer();
            else
            {
                try { Planif.Desactiver(); r.ChaqueJour = false; Enregistrer(); etat.Text = "Lancement automatique arrêté."; }
                catch (Exception e) { Erreur(e.Message); }
            }
        }

        void Activer()
        {
            try
            {
                r.Heure = heure.Value.ToString("HH:mm");
                Planif.Activer(r.HeureDuJour);
                r.ChaqueJour = true;
                Enregistrer();
                etat.Text = $"C'est réglé : un nouveau fond chaque jour à {r.Heure}. L'appli est rangée dans Téléchargements\\Application fond d'écran du jour, avec un raccourci sur le Bureau.";
                etat.ForeColor = Vert;
            }
            catch (Exception e)
            {
                chargement = true; chaqueJour.Checked = false; chargement = false;
                Erreur(e.Message);
            }
        }

        // Une version plus récente de l'appli lancée d'ailleurs remplace la copie installée
        void MettreAJourInstallee()
        {
            try
            {
                if (!Planif.EstInstallee && File.Exists(Planif.ExeInstalle) && File.GetLastWriteTimeUtc(Planif.ExeActuel) > File.GetLastWriteTimeUtc(Planif.ExeInstalle))
                    Planif.Installer();
            }
            catch (Exception e) { Journal.Ecrire("Mise à jour de la copie installée impossible : " + e.Message); }
        }

        void Erreur(string message)
        {
            etat.ForeColor = Color.FromArgb(255, 120, 120);
            etat.Text = message;
        }

        async void Lancer()
        {
            Enregistrer();
            string sujet = r.SujetDuJour(DateTime.Today);
            if (sujet == null) { Erreur("Écris d'abord ce que tu veux voir (case 1)."); sujets.Focus(); return; }
            annulation = new CancellationTokenSource();
            var jeton = annulation.Token;
            creer.Enabled = false; creer.Text = "Création en cours…"; creer.BackColor = Color.FromArgb(150, 100, 60);
            arreter.Visible = true;
            etat.ForeColor = Gris;
            Action<string> montrer = t => { if (IsHandleCreated) BeginInvoke((Action)(() => etat.Text = t)); };
            try
            {
                var res = await Task.Run(() => Creation.Creer(r, sujet, montrer, jeton));
                etat.ForeColor = Vert;
                etat.Text = $"C'est fait ! « {res.Sujet} », dessiné par {res.Moteur}." + (res.Echecs.Count > 0 ? "  (avant : " + string.Join(" ; ", res.Echecs) + ")" : "");
                ChargerApercu();
                ChargerHistorique();
            }
            catch (OperationCanceledException) { etat.ForeColor = Gris; etat.Text = "Arrêté. Ton fond d'écran n'a pas changé."; }
            catch (Exception e) { Erreur(e.Message); }
            finally
            {
                RemplirMoteurs();
                creer.Enabled = true; creer.Text = "Créer mon fond d'écran maintenant"; creer.BackColor = Accent;
                arreter.Visible = false;
                annulation = null;
            }
        }

        void ChargerApercu()
        {
            string f = r.DerniereImage;
            if (string.IsNullOrEmpty(f) || !File.Exists(f))
            {
                f = DernieresImages().FirstOrDefault();
            }
            var ancien = apercu.Image;
            if (f == null)
            {
                apercu.Image = null;
                legende.Text = "Pas encore d'image : choisis ton sujet puis clique sur « Créer mon fond d'écran maintenant ».";
            }
            else
            {
                try
                {
                    apercu.Image = Images.Vignette(f, 1880, (int)(1880.0 * Images.TailleEcran().Height / Images.TailleEcran().Width));
                    legende.Text = "Dernière image : " + Path.GetFileNameWithoutExtension(f) + "   (clique dessus pour l'ouvrir en grand)";
                }
                catch (Exception e) { legende.Text = "Image illisible : " + e.Message; }
            }
            // Ne jamais effacer l'image encore affichée (sinon : « Le paramètre n'est pas valide » au prochain dessin)
            if (ancien != null && !ReferenceEquals(apercu.Image, ancien)) ancien.Dispose();
        }

        // Après une erreur de dessin : retire les images abîmées pour que la fenêtre reste utilisable
        public void ReparerImages()
        {
            foreach (var pb in new[] { apercu }.Concat(historique.Controls.OfType<PictureBox>()))
            {
                try { var _ = pb.Image?.Width; }
                catch { pb.Image = null; }
            }
        }

        static string[] DernieresImages()
        {
            if (!Directory.Exists(Reglages.Dossier)) return new string[0];
            return new DirectoryInfo(Reglages.Dossier).GetFiles("*.png").Where(f => !f.Name.StartsWith("Mon fond d'origine")).OrderByDescending(f => f.LastWriteTimeUtc).Take(20).Select(f => f.FullName).ToArray();
        }

        void ChargerHistorique()
        {
            // On retire d'abord les vignettes, puis on libère leurs images
            var anciennes = historique.Controls.OfType<PictureBox>().Select(p => p.Image).Where(i => i != null).ToList();
            var controles = historique.Controls.Cast<Control>().ToList();
            historique.Controls.Clear();
            foreach (var c in controles) c.Dispose();
            foreach (var i in anciennes) i.Dispose();
            var fichiers = DernieresImages();
            if (fichiers.Length == 0)
            {
                historique.Controls.Add(new Label { Text = "Tes images apparaîtront ici.", ForeColor = Gris, AutoSize = true, Margin = new Padding(10) });
                return;
            }
            var ecran = Images.TailleEcran();
            int h = 70, l = Math.Min(260, (int)(h * (double)ecran.Width / ecran.Height));
            var bulle = new ToolTip();
            Task.Run(() => fichiers.Select(f => { try { return (f, Images.Vignette(f, l, h)); } catch { return (f, (Bitmap)null); } }).ToList())
                .ContinueWith(t =>
                {
                    if (IsDisposed) return;
                    foreach (var (f, b) in t.Result)
                    {
                        if (b == null) continue;
                        var p = new PictureBox { Image = b, Size = new Size(l, h), SizeMode = PictureBoxSizeMode.StretchImage, Cursor = Cursors.Hand, Margin = new Padding(6, 6, 0, 6) };
                        bulle.SetToolTip(p, Path.GetFileNameWithoutExtension(f) + "\nClique pour la remettre en fond d'écran");
                        string fichier = f;
                        p.Click += (s, e) => Remettre(fichier);
                        historique.Controls.Add(p);
                    }
                }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void RemettreOrigine()
        {
            if (string.IsNullOrEmpty(r.FondOrigine) || !File.Exists(r.FondOrigine))
            {
                etat.ForeColor = Gris;
                etat.Text = "L'appli n'a pas encore changé ton fond d'écran : c'est toujours celui de départ.";
                return;
            }
            try
            {
                FondEcran.Appliquer(r.FondOrigine);
                etat.ForeColor = Vert;
                etat.Text = "Ton fond d'écran de départ est remis." + (r.ChaqueJour ? " (Le lancement automatique en remettra un nouveau demain : décoche « tous les jours » pour le garder.)" : "");
            }
            catch (Exception e) { Erreur(e.Message); }
        }

        void Remettre(string fichier)
        {
            try
            {
                FondEcran.GarderOrigine(r);
                FondEcran.Appliquer(fichier);
                r.DerniereImage = fichier;
                Enregistrer();
                ChargerApercu();
                etat.ForeColor = Vert;
                etat.Text = "Fond d'écran remis : " + Path.GetFileNameWithoutExtension(fichier);
            }
            catch (Exception e) { Erreur(e.Message); }
        }
    }

    // Les clés et réglages des IA
    public class FenetreCles : Form
    {
        readonly Reglages r;
        readonly TextBox openai = new TextBox(), gemini = new TextBox(), horde = new TextBox();
        readonly ComboBox modele = new ComboBox(), qualite = new ComboBox(), profil = new ComboBox();

        class ProfilChoix
        {
            public string Dossier, Nom;
            public override string ToString() => Nom == Dossier ? Nom : Nom + "  (" + Dossier + ")";
        }

        void InstallerExtension()
        {
            try
            {
                string dossierProfil = (profil.SelectedItem as ProfilChoix)?.Dossier;
                Planif.Installer();
                string dossier = Chrome.ExtraireExtension();
                Process.Start("explorer.exe", "\"" + dossier + "\"");
                Chrome.Ouvrir(dossierProfil, "chrome://extensions/");
                MessageBox.Show(this,
                    "Dans l'onglet « Extensions » qui vient de s'ouvrir dans Chrome :\n\n"
                    + "1. Active « Mode développeur » (l'interrupteur en haut à droite).\n"
                    + "2. Clique sur « Charger l'extension non empaquetée ».\n"
                    + "3. Choisis le dossier « Extension Chrome » (il vient de s'ouvrir dans l'Explorateur, dans Téléchargements\\Application fond d'écran du jour).\n\n"
                    + "Ensuite, clique sur « Créer mon fond d'écran maintenant » pour essayer : un onglet ChatGPT va s'ouvrir, dessiner, puis se fermer tout seul.",
                    "Installer l'extension Chrome", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception e) { MessageBox.Show(this, e.Message, "Installer l'extension Chrome", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
        bool oublierOpenai, oublierGemini, oublierHorde;
        static readonly string[] qualites = { "low", "medium", "high" };
        static readonly string[] nomsQualites = { "Économique (≈ 1 centime)", "Normale (≈ 5 centimes)", "Très belle (≈ 20 centimes)" };

        public FenetreCles(Reglages reglages)
        {
            r = reglages;
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Clés et réglages des IA";
            BackColor = Fenetre.Fond; ForeColor = Fenetre.Texte; Font = new Font("Segoe UI", 10F);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(640, 534);
            int y = 14;

            // ChatGPT dans Chrome, avec son compte, par l'extension
            Lbl("ChatGPT dans Chrome  —  ton compte, gratuit (2 ou 3 images par jour)", 20, y, 600, 24).Font = new Font("Segoe UI Semibold", 10.5F);
            y += 28;
            Lbl("Profil Chrome", 20, y + 4, 100);
            profil.SetBounds(122, y, 240, 28);
            profil.DropDownStyle = ComboBoxStyle.DropDownList;
            Habiller(profil);
            Controls.Add(profil);
            var profils = Chrome.Profils();
            string choisi = string.IsNullOrEmpty(r.ProfilChrome) ? Chrome.DernierProfil() : r.ProfilChrome;
            foreach (var p in profils) profil.Items.Add(new ProfilChoix { Dossier = p.Key, Nom = p.Value });
            profil.SelectedItem = profil.Items.Cast<ProfilChoix>().FirstOrDefault(p => p.Dossier == choisi) ?? (profil.Items.Count > 0 ? profil.Items[0] : null);
            var installer = new Button { Text = "Installer l'extension…", FlatStyle = FlatStyle.Flat, BackColor = Fenetre.Champ, ForeColor = Fenetre.Texte };
            installer.SetBounds(372, y - 1, 248, 30);
            installer.Click += (s, e) => InstallerExtension();
            Controls.Add(installer);
            y += 36;
            Lbl("Choisis le profil où tu es connecté à ChatGPT, puis installe l'extension dans ce profil.", 20, y, 600, 22).ForeColor = Fenetre.Gris;
            y += 34;

            y = Bloc("ChatGPT  —  clé OpenAI", ChatGPT.Variable, r.CleOpenAI, openai, () => oublierOpenai = true,
                "Ajouter du crédit", "https://platform.openai.com/settings/organization/billing/overview", y);
            Lbl("Modèle", 20, y + 4, 70);
            modele.SetBounds(92, y, 180, 28);
            modele.Items.AddRange(new object[] { "gpt-image-2", "gpt-image-1.5", "gpt-image-1-mini" });
            modele.Text = r.ModeleChatGPT;
            Habiller(modele);
            Controls.Add(modele);
            Lbl("Qualité", 290, y + 4, 60);
            qualite.SetBounds(352, y, 268, 28);
            qualite.DropDownStyle = ComboBoxStyle.DropDownList;
            qualite.Items.AddRange(nomsQualites);
            qualite.SelectedIndex = Math.Max(0, Array.IndexOf(qualites, r.QualiteChatGPT));
            Habiller(qualite);
            Controls.Add(qualite);
            y += 48;

            y = Bloc("Gemini  —  clé Google AI Studio", Gemini.Variable, r.CleGemini, gemini, () => oublierGemini = true,
                "Créer une clé", "https://aistudio.google.com/apikey", y);
            y = Bloc("AI Horde  —  clé facultative (passe plus vite dans la file)", null, r.CleHorde, horde, () => oublierHorde = true,
                "Créer un compte", "https://aihorde.net/register", y);
            Lbl("Pollinations n'a besoin de rien.\nLes clés sont gardées chiffrées, lisibles seulement par ton compte Windows.", 20, y, 600, 44).ForeColor = Fenetre.Gris;

            var ok = new Button { Text = "Enregistrer", DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat, BackColor = Fenetre.Accent, ForeColor = Color.FromArgb(30, 20, 10) };
            ok.SetBounds(400, 486, 110, 34);
            ok.Click += (s, e) => Valider();
            var annuler = new Button { Text = "Annuler", DialogResult = DialogResult.Cancel, FlatStyle = FlatStyle.Flat, BackColor = Fenetre.Champ, ForeColor = Fenetre.Texte };
            annuler.SetBounds(518, 486, 102, 34);
            Controls.Add(ok); Controls.Add(annuler);
            AcceptButton = ok; CancelButton = annuler;
            ResumeLayout(false);
        }

        int Bloc(string titre, string variable, string enregistree, TextBox champ, Action oublier, string texteLien, string url, int y)
        {
            Lbl(titre, 20, y, 600, 24).Font = new Font("Segoe UI Semibold", 10.5F);
            y += 26;
            string info = Reglages.Dechiffrer(enregistree).Length > 0 ? "Une clé est enregistrée dans l'appli. Colle une clé ici pour la changer."
                : variable != null ? $"Ta clé de Windows ({variable}) est utilisée. Colle une clé ici seulement pour la changer."
                : "Pas de clé pour l'instant. Colle-la ici.";
            var i = Lbl(info, 20, y, 600, 22);
            i.ForeColor = Fenetre.Gris;
            y += 24;
            champ.SetBounds(20, y, 380, 28);
            champ.UseSystemPasswordChar = true;
            Habiller(champ);
            Controls.Add(champ);
            if (Reglages.Dechiffrer(enregistree).Length > 0)
            {
                var b = new Button { Text = "Oublier", FlatStyle = FlatStyle.Flat, BackColor = Fenetre.Champ, ForeColor = Fenetre.Texte };
                b.SetBounds(406, y - 1, 80, 30);
                b.Click += (s, e) => { oublier(); i.Text = "La clé sera oubliée quand tu cliqueras sur Enregistrer."; };
                Controls.Add(b);
            }
            var lien = new LinkLabel { Text = texteLien, LinkColor = Color.FromArgb(120, 180, 255), ActiveLinkColor = Fenetre.Accent, AutoSize = false, TextAlign = ContentAlignment.MiddleRight };
            lien.SetBounds(490, y + 2, 130, 24);
            lien.LinkClicked += (s, e) => { try { Process.Start(url); } catch { } };
            Controls.Add(lien);
            return y + 42;
        }

        Label Lbl(string t, int x, int y, int l, int h = 24)
        {
            var e = new Label { Text = t, ForeColor = Fenetre.Texte };
            e.SetBounds(x, y, l, h);
            Controls.Add(e);
            return e;
        }

        static void Habiller(Control c)
        {
            c.BackColor = Fenetre.Champ; c.ForeColor = Fenetre.Texte;
            if (c is TextBox t) t.BorderStyle = BorderStyle.FixedSingle;
            if (c is ComboBox b) b.FlatStyle = FlatStyle.Flat;
        }

        void Valider()
        {
            if (oublierOpenai) r.CleOpenAI = "";
            if (oublierGemini) r.CleGemini = "";
            if (oublierHorde) r.CleHorde = "";
            if (openai.Text.Trim().Length > 0) r.CleOpenAI = Reglages.Chiffrer(openai.Text);
            if (gemini.Text.Trim().Length > 0) r.CleGemini = Reglages.Chiffrer(gemini.Text);
            if (horde.Text.Trim().Length > 0) r.CleHorde = Reglages.Chiffrer(horde.Text);
            r.ModeleChatGPT = string.IsNullOrWhiteSpace(modele.Text) ? "gpt-image-2" : modele.Text.Trim();
            r.QualiteChatGPT = qualites[Math.Max(0, qualite.SelectedIndex)];
            if (profil.SelectedItem is ProfilChoix p) r.ProfilChrome = p.Dossier;
        }
    }
}
