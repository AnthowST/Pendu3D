using System.Drawing.Drawing2D;
using System.Numerics;

namespace Pendu3D;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new Jeu());
    }
}

record Face(Vector3[] P, Color C);

class Jeu : Form
{
    static readonly string[] Mots =
    {
        "ORDINATEUR", "PROGRAMME", "CLAVIER", "FROMAGE", "MONTAGNE", "BIBLIOTHEQUE", "CHOCOLAT",
        "ELEPHANT", "GUITARE", "VOYAGE", "PAPILLON", "SERVEUR", "RESEAU", "FENETRE", "DRAGON",
        "PYRAMIDE", "TROMPETTE", "AVENTURE", "MYSTERE", "GALAXIE", "HORLOGE", "JARDIN", "LUMIERE"
    };

    const int MaxErreurs = 6;
    readonly Random rnd = new();
    readonly HashSet<char> essais = new();
    readonly List<Face> scene = new();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };

    string mot = "";
    int erreurs;
    float angle = 0.5f, tilt = 0.25f, temps;
    bool glisse;
    Point souris;

    bool Gagne => mot.All(essais.Contains);
    bool Perdu => erreurs >= MaxErreurs;

    public Jeu()
    {
        Text = "Pendu 3D";
        ClientSize = new Size(900, 700);
        MinimumSize = new Size(600, 500);
        DoubleBuffered = true;
        BackColor = Color.FromArgb(18, 22, 34);
        KeyPreview = true;
        Nouveau();

        timer.Tick += (_, _) =>
        {
            temps += 0.016f;
            if (!glisse) angle += 0.008f;
            Invalidate();
        };
        timer.Start();

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && (Gagne || Perdu)) { Nouveau(); return; }
            if (e.KeyCode == Keys.Escape) { Close(); return; }
            if (Gagne || Perdu) return;
            if (e.KeyCode >= Keys.A && e.KeyCode <= Keys.Z)
            {
                char c = (char)('A' + (e.KeyCode - Keys.A));
                if (essais.Add(c) && !mot.Contains(c)) erreurs++;
            }
        };
        MouseDown += (_, e) => { glisse = true; souris = e.Location; };
        MouseUp += (_, _) => glisse = false;
        MouseMove += (_, e) =>
        {
            if (!glisse) return;
            angle += (e.X - souris.X) * 0.01f;
            tilt = Math.Clamp(tilt + (e.Y - souris.Y) * 0.01f, -0.3f, 1.2f);
            souris = e.Location;
        };
        Resize += (_, _) => Invalidate();
    }

    void Nouveau()
    {
        mot = Mots[rnd.Next(Mots.Length)];
        essais.Clear();
        erreurs = 0;
    }

    // ---------- Construction de la scène 3D ----------

    void Boite(Vector3 c, Vector3 t, Color col, Matrix4x4? m = null)
    {
        var h = t / 2;
        var v = new Vector3[8];
        for (int i = 0; i < 8; i++)
        {
            v[i] = c + new Vector3((i & 1) == 0 ? -h.X : h.X, (i & 2) == 0 ? -h.Y : h.Y, (i & 4) == 0 ? -h.Z : h.Z);
            if (m.HasValue) v[i] = Vector3.Transform(v[i], m.Value);
        }
        int[][] f = { [0, 1, 3, 2], [4, 6, 7, 5], [0, 4, 5, 1], [2, 3, 7, 6], [0, 2, 6, 4], [1, 5, 7, 3] };
        foreach (var q in f) scene.Add(new Face(q.Select(i => v[i]).ToArray(), col));
    }

    void Sphere(Vector3 c, float r, Color col, Matrix4x4 m)
    {
        const int La = 8, Lo = 14;
        Vector3 P(int i, int j)
        {
            float a = MathF.PI * i / La, b = 2 * MathF.PI * j / Lo;
            var p = c + r * new Vector3(MathF.Sin(a) * MathF.Cos(b), MathF.Cos(a), MathF.Sin(a) * MathF.Sin(b));
            return Vector3.Transform(p, m);
        }
        for (int i = 0; i < La; i++)
            for (int j = 0; j < Lo; j++)
                scene.Add(new Face([P(i, j), P(i, j + 1), P(i + 1, j + 1), P(i + 1, j)], col));
    }

    static Matrix4x4 Pivot(Vector3 p, float rz) =>
        Matrix4x4.CreateTranslation(-p) * Matrix4x4.CreateRotationZ(rz) * Matrix4x4.CreateTranslation(p);

    void Construire()
    {
        scene.Clear();
        var bois = Color.FromArgb(150, 100, 55);
        var boisFonce = Color.FromArgb(105, 70, 40);
        var peau = Color.FromArgb(240, 200, 160);
        var haut = Color.FromArgb(60, 110, 230);
        var bas = Color.FromArgb(50, 60, 90);

        // Sol + potence
        Boite(new(0, -2.5f, 0), new(7, 0.1f, 5), Color.FromArgb(45, 95, 65));
        Boite(new(0, -2.2f, 0), new(4, 0.3f, 2.5f), boisFonce);
        Boite(new(-1.5f, 0.3f, 0), new(0.3f, 4.8f, 0.3f), bois);
        Boite(new(-0.4f, 2.7f, 0), new(2.5f, 0.3f, 0.3f), bois);
        Boite(new(-1.0f, 2.2f, 0), new(1.1f, 0.14f, 0.14f), boisFonce, Pivot(new(-1.0f, 2.2f, 0), 0.785f));

        // Le pendu se balance autour du point d'attache de la corde
        var attache = new Vector3(0.5f, 2.6f, 0);
        float amp = Perdu ? 0.12f : 0.03f;
        var bal = Pivot(attache, MathF.Sin(temps * 2f) * amp);

        Boite(new(0.5f, 2.2f, 0), new(0.06f, 0.8f, 0.06f), Color.FromArgb(200, 180, 130), bal);

        if (erreurs >= 1) Sphere(new(0.5f, 1.45f, 0), 0.38f, peau, bal);
        if (erreurs >= 2) Boite(new(0.5f, 0.4f, 0), new(0.5f, 1.4f, 0.3f), haut, bal);
        if (erreurs >= 3) Boite(new(0.22f, 0.55f, 0), new(0.16f, 0.9f, 0.16f), peau, Pivot(new(0.22f, 1.0f, 0), -0.45f) * bal);
        if (erreurs >= 4) Boite(new(0.78f, 0.55f, 0), new(0.16f, 0.9f, 0.16f), peau, Pivot(new(0.78f, 1.0f, 0), 0.45f) * bal);
        if (erreurs >= 5) Boite(new(0.37f, -0.8f, 0), new(0.2f, 1.0f, 0.2f), bas, Pivot(new(0.37f, -0.3f, 0), -0.2f) * bal);
        if (erreurs >= 6) Boite(new(0.63f, -0.8f, 0), new(0.2f, 1.0f, 0.2f), bas, Pivot(new(0.63f, -0.3f, 0), 0.2f) * bal);
    }

    // ---------- Rendu ----------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        int w = ClientSize.Width, h = ClientSize.Height;

        using (var fond = new LinearGradientBrush(new Rectangle(0, 0, w, h + 1),
                   Color.FromArgb(28, 36, 64), Color.FromArgb(10, 12, 20), 90f))
            g.FillRectangle(fond, 0, 0, w, h);

        Construire();
        var vue = Matrix4x4.CreateRotationY(angle) * Matrix4x4.CreateRotationX(tilt) * Matrix4x4.CreateTranslation(0, 0, 10);
        float f = Math.Min(w, h) * 1.15f, cx = w / 2f, cy = h * 0.42f;
        var lum = Vector3.Normalize(new Vector3(0.4f, 0.7f, -0.6f));

        var faces = scene
            .Select(fa => (P: fa.P.Select(p => Vector3.Transform(p, vue)).ToArray(), fa.C))
            .OrderByDescending(fa => fa.P.Average(p => p.Z));

        foreach (var (P, C) in faces)
        {
            if (P.Any(p => p.Z < 0.5f)) continue;
            var n = Vector3.Cross(P[1] - P[0], P[3] - P[0]);
            if (n.LengthSquared() < 1e-9f) n = Vector3.Cross(P[2] - P[1], P[3] - P[1]);
            float i = n.LengthSquared() < 1e-9f ? 0.7f : 0.4f + 0.6f * MathF.Abs(Vector3.Dot(Vector3.Normalize(n), lum));
            var pts = P.Select(p => new PointF(cx + p.X * f / p.Z, cy - p.Y * f / p.Z)).ToArray();
            using var br = new SolidBrush(Color.FromArgb((int)(C.R * i), (int)(C.G * i), (int)(C.B * i)));
            g.FillPolygon(br, pts);
        }

        // ---------- Interface ----------
        using var titre = new Font("Segoe UI", 16, FontStyle.Bold);
        using var grand = new Font("Consolas", Math.Max(18, w / 28f), FontStyle.Bold);
        using var petit = new Font("Segoe UI", 12);
        var centre = new StringFormat { Alignment = StringAlignment.Center };

        g.DrawString("PENDU 3D", titre, Brushes.White, 16, 12);
        g.DrawString($"Erreurs : {erreurs} / {MaxErreurs}", petit, Brushes.LightGray, 18, 46);

        bool fin = Gagne || Perdu;
        string affiche = string.Join(" ", mot.Select(c => essais.Contains(c) || Perdu ? c : '_'));
        g.DrawString(affiche, grand, Perdu ? Brushes.Salmon : Gagne ? Brushes.LightGreen : Brushes.White, w / 2f, h - 150, centre);

        string rates = string.Join(" ", essais.Where(c => !mot.Contains(c)).OrderBy(c => c));
        g.DrawString(rates.Length > 0 ? "Ratées : " + rates : "Tape une lettre au clavier", petit, Brushes.Salmon, w / 2f, h - 88, centre);

        string msg = Gagne ? "Gagné ! Appuie sur Entrée pour rejouer"
                   : Perdu ? "Perdu… Appuie sur Entrée pour rejouer"
                   : "Souris : glisser pour tourner la vue  •  Échap : quitter";
        g.DrawString(msg, petit, fin ? Brushes.Gold : Brushes.Gray, w / 2f, h - 52, centre);
    }
}
