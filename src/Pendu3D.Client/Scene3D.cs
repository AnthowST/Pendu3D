using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Pendu3D.Shared;

namespace Pendu3D.Client;

/// <summary>Potence et pendu en vraie 3D WPF (accélérée par la carte graphique, avec tampon de profondeur).</summary>
sealed class Scene3D
{
    static readonly Point3D Target = new(0, 0.3, 0);
    static readonly Point3D Anchor = new(0.6, 2.6, 0);
    static readonly Color BaseAmbient = Color.FromRgb(88, 90, 108);

    static readonly Color Wood = Color.FromRgb(139, 94, 60);
    static readonly Color DarkWood = Color.FromRgb(92, 62, 42);
    static readonly Color Rope = Color.FromRgb(206, 180, 122);
    static readonly Color Skin = Color.FromRgb(241, 198, 162);
    static readonly Color Shirt = Color.FromRgb(79, 123, 255);
    static readonly Color Pants = Color.FromRgb(46, 54, 84);
    static readonly Color Dark = Color.FromRgb(28, 28, 34);

    readonly PerspectiveCamera camera = new() { FieldOfView = 40, NearPlaneDistance = 0.1, FarPlaneDistance = 100 };
    readonly AmbientLight ambient = new(BaseAmbient);
    readonly AxisAngleRotation3D swing = new(new Vector3D(0, 0, 1), 0);
    readonly Model3DGroup hangman = new();
    readonly List<(Model3DGroup Group, ScaleTransform3D Scale)> parts = [];
    readonly bool[] shown = new bool[GameServer.MaxErrors];
    readonly double[] appearAt = new double[GameServer.MaxErrors];
    double lastTime;
    string status = GameStatus.Playing;
    Color ambientTarget = BaseAmbient;

    public double Yaw { get; set; } = 0.55;
    public double Pitch { get; set; } = 0.2;
    public double Distance { get; set; } = 11;

    /// <summary>Largeur / hauteur de la vue : on garde un angle vertical constant pour que tout rentre.</summary>
    public double Aspect { get; set; } = 1.6;
    const double VerticalFov = 36;

    public Scene3D(Viewport3D viewport)
    {
        viewport.Camera = camera;
        var world = new Model3DGroup();
        world.Children.Add(ambient);
        world.Children.Add(new DirectionalLight(Color.FromRgb(235, 228, 215), new Vector3D(-0.5, -1, -0.7)));
        world.Children.Add(new DirectionalLight(Color.FromRgb(45, 65, 140), new Vector3D(0.8, -0.2, 0.9)));

        // Sol, estrade, potence
        world.Children.Add(Mesh.Cylinder(new(0, -2.5, 0), new(0, -2.45, 0), 5, Color.FromRgb(26, 48, 44), 64, shiny: false));
        world.Children.Add(Mesh.Box(new(0, -2.2, 0), new(4.4, 0.5, 2.8), DarkWood));
        world.Children.Add(Mesh.Box(new(-1.6, 0.475, 0), new(0.34, 4.85, 0.34), Wood));
        world.Children.Add(Mesh.Box(new(-0.46, 2.75, 0), new(2.62, 0.32, 0.34), Wood));
        world.Children.Add(Mesh.Cylinder(new(-1.6, 1.75, 0), new(-0.75, 2.6, 0), 0.09, DarkWood, 8));

        // Corde et nœud coulant (toujours visibles)
        hangman.Children.Add(Mesh.Cylinder(Anchor, new(0.6, 1.18, 0), 0.035, Rope, 10));
        hangman.Children.Add(Mesh.Cylinder(new(0.6, 1.1, 0), new(0.6, 1.2, 0), 0.17, Rope, 20));
        hangman.Transform = new RotateTransform3D(swing, Anchor);
        world.Children.Add(hangman);

        // Les 6 morceaux du pendu, dans l'ordre d'apparition
        static Point3D R(double x, double y, double z = 0) => new(1.2 - x, y, z); // symétrie par rapport au corps
        AddPart(new(0.6, 1.1, 0),
            Mesh.Sphere(new(0.6, 1.45, 0), 0.36, Skin),
            Mesh.Sphere(new(0.47, 1.52, 0.31), 0.05, Dark),
            Mesh.Sphere(new(0.73, 1.52, 0.31), 0.05, Dark));
        AddPart(new(0.6, 1.05, 0),
            Mesh.Cylinder(new(0.6, 0.95, 0), new(0.6, -0.1, 0), 0.27, Shirt, 28),
            Mesh.Sphere(new(0.6, 0.92, 0), 0.27, Shirt),
            Mesh.Cylinder(new(0.6, -0.04, 0), new(0.6, -0.2, 0), 0.28, Dark, 28));
        AddPart(new(0.38, 0.9, 0),
            Mesh.Cylinder(new(0.38, 0.9, 0), new(0.25, 0.55, 0), 0.095, Shirt),
            Mesh.Cylinder(new(0.25, 0.55, 0), new(0.1, 0.12, 0), 0.075, Skin),
            Mesh.Sphere(new(0.08, 0.07, 0), 0.1, Skin));
        AddPart(R(0.38, 0.9),
            Mesh.Cylinder(R(0.38, 0.9), R(0.25, 0.55), 0.095, Shirt),
            Mesh.Cylinder(R(0.25, 0.55), R(0.1, 0.12), 0.075, Skin),
            Mesh.Sphere(R(0.08, 0.07), 0.1, Skin));
        AddPart(new(0.48, -0.15, 0),
            Mesh.Cylinder(new(0.48, -0.15, 0), new(0.38, -1.35, 0), 0.11, Pants),
            Mesh.Box(new(0.37, -1.42, 0.08), new(0.22, 0.14, 0.36), Dark));
        AddPart(R(0.48, -0.15),
            Mesh.Cylinder(R(0.48, -0.15), R(0.38, -1.35), 0.11, Pants),
            Mesh.Box(R(0.37, -1.42, 0.08), new(0.22, 0.14, 0.36), Dark));

        viewport.Children.Add(new ModelVisual3D { Content = world });
        UpdateCamera();
    }

    void AddPart(Point3D pivot, params Model3D[] models)
    {
        var group = new Model3DGroup();
        foreach (var m in models) group.Children.Add(m);
        var scale = new ScaleTransform3D(1, 1, 1, pivot.X, pivot.Y, pivot.Z);
        group.Transform = scale;
        parts.Add((group, scale));
    }

    /// <summary>Affiche autant de morceaux que d'erreurs ; les nouveaux apparaissent avec une petite animation.</summary>
    public void SetState(int errors, string status)
    {
        this.status = status;
        ambientTarget = status switch
        {
            GameStatus.Won => Color.FromRgb(60, 120, 85),
            GameStatus.Lost => Color.FromRgb(125, 50, 58),
            _ => BaseAmbient,
        };
        for (int i = 0; i < parts.Count; i++)
        {
            bool want = i < errors;
            if (want && !shown[i])
            {
                SetScale(parts[i].Scale, 0.001);
                hangman.Children.Add(parts[i].Group);
                appearAt[i] = lastTime;
                shown[i] = true;
            }
            else if (!want && shown[i])
            {
                hangman.Children.Remove(parts[i].Group);
                shown[i] = false;
            }
        }
    }

    public void Update(double t, bool dragging)
    {
        double dt = lastTime == 0 ? 0 : Math.Clamp(t - lastTime, 0, 0.1);
        lastTime = t;

        if (!dragging) Yaw += dt * (status == GameStatus.Won ? 0.9 : 0.12);
        swing.Angle = Math.Sin(t * 2.1) * (status == GameStatus.Lost ? 10 : 2.5);

        for (int i = 0; i < parts.Count; i++)
            if (shown[i])
                SetScale(parts[i].Scale, Math.Max(0.001, EaseOutBack(Math.Clamp((t - appearAt[i]) / 0.45, 0, 1))));

        ambient.Color = Lerp(ambient.Color, ambientTarget, dt * 3);
        UpdateCamera();
    }

    void UpdateCamera()
    {
        double cp = Math.Cos(Pitch);
        var pos = new Point3D(
            Target.X + Distance * Math.Sin(Yaw) * cp,
            Target.Y + Distance * Math.Sin(Pitch),
            Target.Z + Distance * Math.Cos(Yaw) * cp);
        camera.Position = pos;
        camera.LookDirection = Target - pos;
        // WPF prend un angle horizontal : on le déduit de l'angle vertical voulu.
        double v = VerticalFov * Math.PI / 360;
        camera.FieldOfView = 2 * Math.Atan(Math.Tan(v) * Math.Max(0.3, Aspect)) * 180 / Math.PI;
    }

    static void SetScale(ScaleTransform3D s, double v) => s.ScaleX = s.ScaleY = s.ScaleZ = v;

    static double EaseOutBack(double k)
    {
        const double c1 = 1.70158, c3 = c1 + 1;
        return 1 + c3 * Math.Pow(k - 1, 3) + c1 * Math.Pow(k - 1, 2);
    }

    static Color Lerp(Color a, Color b, double k)
    {
        k = Math.Clamp(k, 0, 1);
        byte L(byte x, byte y) => (byte)Math.Round(x + (y - x) * k);
        return Color.FromRgb(L(a.R, b.R), L(a.G, b.G), L(a.B, b.B));
    }
}

/// <summary>Fabrique de maillages simples (boîte, sphère, cylindre) avec normales pour l'éclairage.</summary>
static class Mesh
{
    static Material Mat(Color c, bool shiny)
    {
        var g = new MaterialGroup();
        g.Children.Add(new DiffuseMaterial(new SolidColorBrush(c)));
        if (shiny) g.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), 25));
        g.Freeze();
        return g;
    }

    static GeometryModel3D Model(MeshGeometry3D mesh, Color c, bool shiny = true)
    {
        mesh.Freeze();
        var mat = Mat(c, shiny);
        return new GeometryModel3D(mesh, mat) { BackMaterial = mat };
    }

    public static GeometryModel3D Box(Point3D c, Vector3D size, Color col)
    {
        var m = new MeshGeometry3D();
        var h = size / 2;
        double Half(Vector3D w) => Math.Abs(w.X) * h.X + Math.Abs(w.Y) * h.Y + Math.Abs(w.Z) * h.Z;
        // (normale, u, v) avec u × v = normale → triangles dans le sens direct vus de l'extérieur
        (Vector3D n, Vector3D u, Vector3D v)[] faces =
        [
            (new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)),
            (new(-1, 0, 0), new(0, 0, 1), new(0, 1, 0)),
            (new(0, 1, 0), new(0, 0, 1), new(1, 0, 0)),
            (new(0, -1, 0), new(1, 0, 0), new(0, 0, 1)),
            (new(0, 0, 1), new(1, 0, 0), new(0, 1, 0)),
            (new(0, 0, -1), new(0, 1, 0), new(1, 0, 0)),
        ];
        foreach (var (n, u, v) in faces)
        {
            var center = c + n * Half(n);
            var du = u * Half(u);
            var dv = v * Half(v);
            int i = m.Positions.Count;
            foreach (var p in new[] { center - du - dv, center + du - dv, center + du + dv, center - du + dv })
            {
                m.Positions.Add(p);
                m.Normals.Add(n);
            }
            foreach (var k in new[] { 0, 1, 2, 0, 2, 3 }) m.TriangleIndices.Add(i + k);
        }
        return Model(m, col);
    }

    public static GeometryModel3D Sphere(Point3D c, double r, Color col, int seg = 28, int rings = 18)
    {
        var m = new MeshGeometry3D();
        for (int i = 0; i <= rings; i++)
        {
            double phi = Math.PI * i / rings;
            for (int j = 0; j <= seg; j++)
            {
                double th = 2 * Math.PI * j / seg;
                var n = new Vector3D(Math.Sin(phi) * Math.Cos(th), Math.Cos(phi), Math.Sin(phi) * Math.Sin(th));
                m.Positions.Add(c + n * r);
                m.Normals.Add(n);
            }
        }
        for (int i = 0; i < rings; i++)
            for (int j = 0; j < seg; j++)
            {
                int a = i * (seg + 1) + j, b = a + seg + 1;
                foreach (var k in new[] { a, a + 1, b, a + 1, b + 1, b }) m.TriangleIndices.Add(k);
            }
        return Model(m, col);
    }

    public static GeometryModel3D Cylinder(Point3D a, Point3D b, double r, Color col, int seg = 16, bool shiny = true)
    {
        var m = new MeshGeometry3D();
        var w = b - a;
        w.Normalize();
        var helper = Math.Abs(w.Y) < 0.9 ? new Vector3D(0, 1, 0) : new Vector3D(1, 0, 0);
        var u = Vector3D.CrossProduct(w, helper);
        u.Normalize();
        var v = Vector3D.CrossProduct(w, u);
        Vector3D Ring(int j) => u * Math.Cos(2 * Math.PI * j / seg) + v * Math.Sin(2 * Math.PI * j / seg);

        // Côté
        for (int j = 0; j <= seg; j++)
        {
            var p = Ring(j);
            m.Positions.Add(a + p * r); m.Normals.Add(p);
            m.Positions.Add(b + p * r); m.Normals.Add(p);
        }
        for (int j = 0; j < seg; j++)
        {
            int b0 = 2 * j, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
            foreach (var k in new[] { b0, b1, t0, b1, t1, t0 }) m.TriangleIndices.Add(k);
        }

        // Couvercles
        foreach (var (center, n, top) in new[] { (b, w, true), (a, -w, false) })
        {
            int ci = m.Positions.Count;
            m.Positions.Add(center); m.Normals.Add(n);
            for (int j = 0; j <= seg; j++) { m.Positions.Add(center + Ring(j) * r); m.Normals.Add(n); }
            for (int j = 0; j < seg; j++)
            {
                int p0 = ci + 1 + j, p1 = p0 + 1;
                if (top) { m.TriangleIndices.Add(ci); m.TriangleIndices.Add(p0); m.TriangleIndices.Add(p1); }
                else { m.TriangleIndices.Add(ci); m.TriangleIndices.Add(p1); m.TriangleIndices.Add(p0); }
            }
        }
        return Model(m, col, shiny);
    }
}
