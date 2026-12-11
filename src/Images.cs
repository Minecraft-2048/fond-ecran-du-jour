using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FondDuJour
{
    public static class Images
    {
        // PNG / JPEG par GDI+, WebP (AI Horde) par WIC, le décodeur d'images de Windows
        public static Bitmap Decoder(byte[] octets)
        {
            try
            {
                using (var m = new MemoryStream(octets))
                using (var b = new Bitmap(m)) return new Bitmap(b);
            }
            catch (ArgumentException)
            {
                using (var m = new MemoryStream(octets))
                {
                    var dec = System.Windows.Media.Imaging.BitmapDecoder.Create(m, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                    var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(dec.Frames[0]));
                    using (var png = new MemoryStream())
                    {
                        enc.Save(png);
                        png.Position = 0;
                        using (var b = new Bitmap(png)) return new Bitmap(b);
                    }
                }
            }
        }

        // Recadre au format de l'écran (sans déformer) puis met à la taille exacte de l'écran
        public static Bitmap Ajuster(Bitmap src, int largeur, int hauteur, double coupeBas)
        {
            double cible = (double)largeur / hauteur;
            double hDispo = src.Height * (1 - coupeBas);
            double l = src.Width, h = l / cible;
            if (h > hDispo) { h = hDispo; l = h * cible; }
            double x = (src.Width - l) / 2;
            double y = coupeBas > 0 ? 0 : (src.Height - h) / 2;
            var dst = new Bitmap(largeur, hauteur, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(dst))
            using (var attr = new ImageAttributes())
            {
                attr.SetWrapMode(WrapMode.TileFlipXY);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, largeur, hauteur), (float)x, (float)y, (float)l, (float)h, GraphicsUnit.Pixel, attr);
            }
            return dst;
        }

        // Taille de l'écran le plus grand, en vrais pixels
        public static Size TailleEcran()
        {
            string force = Environment.GetEnvironmentVariable("FDJ_ECRAN");
            if (!string.IsNullOrEmpty(force) && force.Split('x') is string[] p && p.Length == 2 && int.TryParse(p[0], out int fw) && int.TryParse(p[1], out int fh))
                return new Size(fw, fh);
            var e = Screen.AllScreens.OrderByDescending(s => (long)s.Bounds.Width * s.Bounds.Height).First().Bounds;
            int w = e.Width, h = e.Height;
            // Garde-fou : pas plus de 8K de large
            if (w > 7680) { h = h * 7680 / w; w = 7680; }
            return new Size(Math.Max(w, 640), Math.Max(h, 360));
        }

        public static string NomDeFichier(string sujet, string moteur, DateTime quand)
        {
            string s = new string((sujet ?? "image").Select(c => Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c).ToArray()).Trim();
            s = string.Join(" ", s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            if (s.Length > 60) s = s.Substring(0, 60).Trim();
            return $"{quand:yyyy-MM-dd HH'h'mm} - {s} ({moteur.Replace("(", "").Replace(")", "")}).png";
        }

        // Petite vignette pour l'historique, sans garder le fichier ouvert
        public static Bitmap Vignette(string fichier, int largeur, int hauteur)
        {
            using (var f = new FileStream(fichier, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var src = Image.FromStream(f, false, false))
            {
                double cible = (double)largeur / hauteur;
                double l = src.Width, h = l / cible;
                if (h > src.Height) { h = src.Height; l = h * cible; }
                var dst = new Bitmap(largeur, hauteur);
                using (var g = Graphics.FromImage(dst))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(src, new Rectangle(0, 0, largeur, hauteur), (float)((src.Width - l) / 2), (float)((src.Height - h) / 2), (float)l, (float)h, GraphicsUnit.Pixel);
                }
                return dst;
            }
        }

        public static Bitmap Ouvrir(string fichier)
        {
            using (var f = new FileStream(fichier, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var b = new Bitmap(f)) return new Bitmap(b);
        }
    }

    // Poser le fond d'écran : l'interface IDesktopWallpaper de l'Explorateur, sinon l'ancien appel Windows
    public static class FondEcran
    {
        [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDesktopWallpaper
        {
            void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorID, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
            [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorID);
            [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint monitorIndex);
            uint GetMonitorDevicePathCount();
            Rect GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorID);
            void SetBackgroundColor(uint color);
            uint GetBackgroundColor();
            void SetPosition(int position);
            int GetPosition();
            void SetSlideshow(IntPtr items);
            IntPtr GetSlideshow();
            void SetSlideshowOptions(int options, uint slideshowTick);
            void GetSlideshowOptions(out int options, out uint slideshowTick);
            void AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string monitorID, int direction);
            int GetStatus();
            void Enable([MarshalAs(UnmanagedType.Bool)] bool enable);
        }

        [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }

        [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")] class DesktopWallpaperClasse { }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SystemParametersInfo(uint action, uint param, string valeur, uint options);

        const int DWPOS_FILL = 4;

        public static void Appliquer(string fichier)
        {
            if (Environment.GetEnvironmentVariable("FDJ_PAS_DE_FOND") == "1")
            {
                Journal.Ecrire("(essai) fond d'écran NON appliqué : " + fichier);
                return;
            }
            fichier = Path.GetFullPath(fichier);
            try
            {
                var dw = (IDesktopWallpaper)new DesktopWallpaperClasse();
                try
                {
                    dw.SetPosition(DWPOS_FILL);
                    dw.SetWallpaper(null, fichier);
                }
                finally { Marshal.ReleaseComObject(dw); }
                return;
            }
            catch (Exception e) { Journal.Ecrire("IDesktopWallpaper a échoué, j'utilise l'ancien appel : " + e.Message); }
            // SPI_SETDESKWALLPAPER, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE
            if (!SystemParametersInfo(0x0014, 0, fichier, 0x01 | 0x02))
                throw new Exception("Windows refuse de changer le fond d'écran (erreur " + Marshal.GetLastWin32Error() + ")");
        }

        public static string Actuel()
        {
            var dw = (IDesktopWallpaper)new DesktopWallpaperClasse();
            try { return dw.GetWallpaper(dw.GetMonitorDevicePathAt(0)); }
            finally { Marshal.ReleaseComObject(dw); }
        }

        // Avant le tout premier changement : on garde une copie du fond d'écran de départ, pour pouvoir le remettre
        public static void GarderOrigine(Reglages r)
        {
            if (Environment.GetEnvironmentVariable("FDJ_PAS_DE_FOND") == "1") return;
            if (!string.IsNullOrEmpty(r.FondOrigine) && File.Exists(r.FondOrigine)) return;
            try
            {
                string actuel = Actuel();
                if (string.IsNullOrEmpty(actuel) || !File.Exists(actuel)) return;
                if (Path.GetFullPath(actuel).StartsWith(Path.GetFullPath(Reglages.Dossier), StringComparison.OrdinalIgnoreCase)) return;
                Directory.CreateDirectory(Reglages.Dossier);
                string copie = Path.Combine(Reglages.Dossier, "Mon fond d'origine" + Path.GetExtension(actuel));
                File.Copy(actuel, copie, true);
                r.FondOrigine = copie;
                r.Enregistrer();
                Journal.Ecrire("Fond d'écran de départ gardé : " + actuel);
            }
            catch (Exception e) { Journal.Ecrire("Fond d'origine non gardé : " + e.Message); }
        }

        // Lecture seule : quel fond est posé en ce moment (pour les essais)
        public static string Lire()
        {
            var dw = (IDesktopWallpaper)new DesktopWallpaperClasse();
            try
            {
                uint n = dw.GetMonitorDevicePathCount();
                var sb = new System.Text.StringBuilder();
                sb.Append($"écrans : {n}, position : {dw.GetPosition()}, état diaporama : {dw.GetStatus()}\n");
                for (uint i = 0; i < n; i++)
                {
                    string id = dw.GetMonitorDevicePathAt(i);
                    var r = dw.GetMonitorRECT(id);
                    sb.Append($"  écran {i} ({r.Right - r.Left}x{r.Bottom - r.Top}) : {dw.GetWallpaper(id)}\n");
                }
                return sb.ToString();
            }
            finally { Marshal.ReleaseComObject(dw); }
        }
    }
}
