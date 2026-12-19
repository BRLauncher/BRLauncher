using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace Gta6Launcher.Services;

/// <summary>
/// Cena 3D do herói: piso em grade neon (synthwave) + sol listrado em gradiente + brilho no horizonte.
/// A cena reage ao mouse (parallax 3D suave) e a grade fica em movimento contínuo.
/// </summary>
public sealed class SynthScene
{
    private readonly Viewport3D _vp;
    private readonly AxisAngleRotation3D _yaw = new(new Vector3D(0, 1, 0), 0);
    private readonly AxisAngleRotation3D _pitch = new(new Vector3D(1, 0, 0), 0);
    private readonly TranslateTransform _gridShift = new(0, 0);
    private readonly DispatcherTimer _timer;
    private double _tx, _ty, _cx, _cy, _scroll;
    private DateTime _last = DateTime.UtcNow;

    public SynthScene(Viewport3D vp)
    {
        _vp = vp;
        Build();

        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();

        _vp.Unloaded += (_, _) => _timer.Stop();
        _vp.Loaded += (_, _) => { if (!_timer.IsEnabled) _timer.Start(); };
    }

    public void SetPointer(Point p, double width, double height)
    {
        _tx = Math.Clamp(p.X / Math.Max(1, width) * 2 - 1, -1, 1);
        _ty = Math.Clamp(p.Y / Math.Max(1, height) * 2 - 1, -1, 1);
    }

    public void ClearPointer()
    {
        _tx = 0;
        _ty = 0;
    }

    private void Tick()
    {
        var now = DateTime.UtcNow;
        var dt = Math.Min(0.1, (now - _last).TotalSeconds);
        _last = now;

        if (!_vp.IsVisible) return;
        if (Window.GetWindow(_vp)?.WindowState == WindowState.Minimized) return;

        var k = Math.Min(1, dt * 5.0);
        _cx += (_tx - _cx) * k;
        _cy += (_ty - _cy) * k;

        _yaw.Angle = -_cx * 5.5;
        _pitch.Angle = _cy * 2.4;

        _scroll = (_scroll + dt * 0.45) % 1.0;
        _gridShift.Y = _scroll;
    }

    private void Build()
    {
        var camera = new PerspectiveCamera
        {
            FieldOfView = 50,
            Position = new Point3D(0, 4.4, 13),
            LookDirection = new Vector3D(0, -0.85, -20),
            UpDirection = new Vector3D(0, 1, 0),
            NearPlaneDistance = 0.5,
            FarPlaneDistance = 500
        };
        _vp.Camera = camera;

        var world = new Model3DGroup();
        var center = new Point3D(0, 4, -30);
        var t = new Transform3DGroup();
        t.Children.Add(new RotateTransform3D(_pitch, center));
        t.Children.Add(new RotateTransform3D(_yaw, center));
        world.Transform = t;

        world.Children.Add(BuildBackdrop());
        world.Children.Add(BuildFloor());
        world.Children.Add(BuildHalo());
        world.Children.Add(BuildSun());

        _vp.Children.Add(new ModelVisual3D { Content = world });
        _vp.ClipToBounds = true;
    }

    // ---------------------------------------------------------------- piso
    private GeometryModel3D BuildFloor()
    {
        const double halfW = 90, zNear = 13, zFar = -120;
        // 1 tile = 2 unidades do mundo (grade a cada 2 unidades)
        const double tilesX = 90, tilesZ = 66;

        var mesh = new MeshGeometry3D();
        mesh.Positions.Add(new Point3D(-halfW, 0, zNear));
        mesh.Positions.Add(new Point3D(halfW, 0, zNear));
        mesh.Positions.Add(new Point3D(halfW, 0, zFar));
        mesh.Positions.Add(new Point3D(-halfW, 0, zFar));

        mesh.TextureCoordinates.Add(new Point(0, 0));
        mesh.TextureCoordinates.Add(new Point(tilesX, 0));
        mesh.TextureCoordinates.Add(new Point(tilesX, tilesZ));
        mesh.TextureCoordinates.Add(new Point(0, tilesZ));

        mesh.TriangleIndices.Add(0); mesh.TriangleIndices.Add(1); mesh.TriangleIndices.Add(2);
        mesh.TriangleIndices.Add(0); mesh.TriangleIndices.Add(2); mesh.TriangleIndices.Add(3);

        var major = new Pen(new SolidColorBrush(Color.FromArgb(0xB8, 0x00, 0xE5, 0xFF)), 0.028);
        var minor = new Pen(new SolidColorBrush(Color.FromArgb(0x50, 0x8A, 0x5C, 0xFF)), 0.010);

        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(null, major, new LineGeometry(new Point(0, 0), new Point(1, 0))));
        g.Children.Add(new GeometryDrawing(null, major, new LineGeometry(new Point(0, 0), new Point(0, 1))));
        g.Children.Add(new GeometryDrawing(null, minor, new LineGeometry(new Point(0.5, 0), new Point(0.5, 1))));
        g.Children.Add(new GeometryDrawing(null, minor, new LineGeometry(new Point(0, 0.5), new Point(1, 0.5))));

        var brush = new DrawingBrush(g)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 1, 1),
            ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, 1, 1),
            ViewboxUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.None,
            RelativeTransform = _gridShift
        };

        var mat = new EmissiveMaterial(brush);
        return new GeometryModel3D(mesh, mat) { BackMaterial = mat };
    }

    // ---------------------------------------------------------------- sol
    private GeometryModel3D BuildSun()
    {
        var mesh = FanMesh(new Point3D(16, 5.2, -66), 4.8, 72);

        var radial = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.RelativeToBoundingBox,
            Center = new Point(0.5, 0.42),
            GradientOrigin = new Point(0.5, 0.42),
            RadiusX = 0.55,
            RadiusY = 0.62
        };
        radial.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xEE, 0xB0), 0.00));
        radial.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xC2, 0x4B), 0.35));
        radial.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0x7A, 0x3D), 0.68));
        radial.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0x2E, 0x9A), 1.00));

        // listras horizontais recortadas (estilo synthwave)
        Geometry geo = new EllipseGeometry(new Point(0.5, 0.5), 0.5, 0.5);
        double[] ys = { 0.56, 0.65, 0.73, 0.80, 0.86, 0.915 };
        double[] hs = { 0.020, 0.032, 0.046, 0.060, 0.075, 0.090 };
        for (int i = 0; i < ys.Length; i++)
            geo = new CombinedGeometry(GeometryCombineMode.Exclude, geo, new RectangleGeometry(new Rect(0, ys[i], 1, hs[i])));

        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(radial, null, geo));

        var brush = new DrawingBrush(drawing)
        {
            Viewbox = new Rect(0, 0, 1, 1),
            ViewboxUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.Fill
        };

        var mat = new EmissiveMaterial(brush);
        return new GeometryModel3D(mesh, mat) { BackMaterial = mat };
    }

    private GeometryModel3D BuildHalo()
    {
        var mesh = FanMesh(new Point3D(16, 5.2, -66.4), 13, 48);

        var radial = new RadialGradientBrush { MappingMode = BrushMappingMode.RelativeToBoundingBox };
        radial.GradientStops.Add(new GradientStop(Color.FromArgb(0x40, 0xFF, 0x2E, 0x9A), 0.0));
        radial.GradientStops.Add(new GradientStop(Color.FromArgb(0x1C, 0xFF, 0x8A, 0x3D), 0.5));
        radial.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0x2E, 0x9A), 1.0));

        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(radial, null, new EllipseGeometry(new Point(0.5, 0.5), 0.5, 0.5)));

        var brush = new DrawingBrush(drawing)
        {
            Viewbox = new Rect(0, 0, 1, 1),
            ViewboxUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.Fill
        };

        var mat = new EmissiveMaterial(brush);
        return new GeometryModel3D(mesh, mat) { BackMaterial = mat };
    }

    // ---------------------------------------------------------------- horizonte
    private GeometryModel3D BuildBackdrop()
    {
        const double z = -72, y0 = 0, y1 = 30, x0 = -110, x1 = 110;

        var mesh = new MeshGeometry3D();
        mesh.Positions.Add(new Point3D(x0, y1, z));
        mesh.Positions.Add(new Point3D(x1, y1, z));
        mesh.Positions.Add(new Point3D(x1, y0, z));
        mesh.Positions.Add(new Point3D(x0, y0, z));
        mesh.TextureCoordinates.Add(new Point(0, 0));
        mesh.TextureCoordinates.Add(new Point(1, 0));
        mesh.TextureCoordinates.Add(new Point(1, 1));
        mesh.TextureCoordinates.Add(new Point(0, 1));
        mesh.TriangleIndices.Add(0); mesh.TriangleIndices.Add(1); mesh.TriangleIndices.Add(2);
        mesh.TriangleIndices.Add(0); mesh.TriangleIndices.Add(2); mesh.TriangleIndices.Add(3);

        var grad = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
        grad.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0x2E, 0x9A), 0.0));
        grad.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0x2E, 0x9A), 0.42));
        grad.GradientStops.Add(new GradientStop(Color.FromArgb(0x4D, 0xFF, 0x2E, 0x9A), 0.80));
        grad.GradientStops.Add(new GradientStop(Color.FromArgb(0x80, 0xFF, 0x8A, 0x3D), 1.0));

        var mat = new EmissiveMaterial(grad);
        return new GeometryModel3D(mesh, mat) { BackMaterial = mat };
    }

    private static MeshGeometry3D FanMesh(Point3D center, double radius, int segments)
    {
        var mesh = new MeshGeometry3D();
        mesh.Positions.Add(center);
        mesh.TextureCoordinates.Add(new Point(0.5, 0.5));

        for (int i = 0; i <= segments; i++)
        {
            var a = 2 * Math.PI * i / segments;
            double c = Math.Cos(a), s = Math.Sin(a);
            mesh.Positions.Add(new Point3D(center.X + radius * c, center.Y + radius * s, center.Z));
            mesh.TextureCoordinates.Add(new Point(0.5 + 0.5 * c, 0.5 - 0.5 * s));
        }

        for (int i = 0; i < segments; i++)
        {
            mesh.TriangleIndices.Add(0);
            mesh.TriangleIndices.Add(i + 1);
            mesh.TriangleIndices.Add(i + 2);
        }
        return mesh;
    }
}
