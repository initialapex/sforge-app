using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Sforge.App.Views.Stage;

internal enum BlockRole
{
    Lead,
    Implementer,
    Verifier,
    Designer,
    Explorer,
}

/// <summary>
/// The frozen parts of one role's figure, each around its own joint: the arms and legs hang from it, the head stands on it.
/// The light is even, and each side of a box has a shade of its own color.
/// </summary>
internal sealed class BlockParts
{
    private const string White = "#ffffff";
    private const string Dark = "#222222";

    private static readonly Dictionary<(BlockRole, bool), BlockParts> All = [];

    private readonly bool _isGray;
    private readonly Dictionary<(string, double), Material> _materials = [];

    private BlockParts(BlockRole role, bool isGray)
    {
        _isGray = isGray;
        Role = role;
        var (skin, shirt, trousers, hair) = role switch
        {
            BlockRole.Lead => ("#e0ac80", "#2f4a68", "#26303a", "#4a3222"),
            BlockRole.Implementer => ("#c98d62", "#b5542f", "#3f4650", "#2a1d15"),
            BlockRole.Verifier => ("#efc39c", "#3f7a5b", "#33403a", "#8a5a2b"),
            BlockRole.Designer => ("#d79f78", "#7c4f93", "#3b3346", "#1f1a1a"),
            _ => ("#e8b88e", "#c09a35", "#4b4433", "#6b3d20"),
        };

        Body = Part(p =>
        {
            Box(p, 8, 8.6, 4.6, 0, 9, 0, shirt);
            Spot(p, 1.2, 8.6, 0, 9, 2.3, shirt, .8);
        });
        Leg = Part(p =>
        {
            Box(p, 3.8, 7, 4.2, 0, 0, 0, trousers);
            Spot(p, 3.8, 1.6, 0, 5.4, 2.1, Dark);
        });
        Arm = Part(p =>
        {
            Box(p, 3, 8, 3.4, 0, 0, 0, shirt);
            Spot(p, 3, 2, 0, 6, 1.7, skin);
        });
        Tool = Part(p =>
        {
            switch (role)
            {
                case BlockRole.Implementer:
                    Box(p, 1, 8, 1, 0, 8, 2, "#7a5230");
                    Box(p, 4.4, 2.6, 2.6, 0, 14.6, 2, "#8c949c");
                    break;
                case BlockRole.Verifier:
                    Box(p, 3.6, 3.6, .8, 0, 8.6, 2, "#7fc4e0");
                    break;
                case BlockRole.Explorer:
                    Box(p, 3, 3.6, 3, 0, 8.4, 1.7, "#f2c14e");
                    break;
                default:
                    Box(p, .9, 7, .9, 0, 7, 2, "#e0b050");
                    break;
            }
        });
        Cup = Part(p => Box(p, 3.4, 3.6, 3.4, 0, 7, 2, "#f4f4f0"));
        Head = Part(p =>
        {
            Box(p, 10, 9, 10, 0, -9, 0, skin);
            Face(p, 0, 0, 10, 2.4, hair);
            Face(p, 0, 2.4, 1.2, 2, hair);
            Face(p, 8.8, 2.4, 1.2, 2, hair);
            if (role == BlockRole.Verifier)
            {
                foreach (var (x, y, width) in ((double, double, double)[])[(1.4, 3.7, 3.2), (5.4, 3.7, 3.2), (1.4, 6.2, 3.2), (5.4, 6.2, 3.2), (4.4, 4.6, 1.2)])
                {
                    Face(p, x, y, width, .6, Dark);
                }
            }
            else if (role == BlockRole.Explorer)
            {
                Face(p, 0, 2, 10, 1.1, "#c0392b", 5.05);
            }
        });
        Hat = Part(p =>
        {
            switch (role)
            {
                case BlockRole.Lead:
                    Box(p, 10.8, 2.6, 10.8, 0, -10.2, 0, "#2f4a68");
                    Box(p, 8, .8, 4, 0, -8, 6.6, "#223750");
                    break;
                case BlockRole.Implementer:
                    Box(p, 11, 3, 11, 0, -10.6, 0, "#eab526");
                    Box(p, 11.4, .9, 14, 0, -7.8, 1.2, "#d79f17");
                    break;
                case BlockRole.Designer:
                    Box(p, 11.4, 1.9, 11.4, .5, -10.5, 0, "#a33b4a");
                    break;
                default:
                    Box(p, 10.5, 1.6, 10.5, 0, -9.7, 0, hair);
                    break;
            }
        });
        Eyes = Part(p =>
        {
            Face(p, 2, 4.4, 1, 1.7, White);
            Face(p, 3, 4.4, 1, 1.7, Dark);
            Face(p, 6, 4.4, 1, 1.7, Dark);
            Face(p, 7, 4.4, 1, 1.7, White);
        });
        EyesShut = Part(p =>
        {
            Face(p, 2, 5.4, 2, .67, Dark);
            Face(p, 6, 5.4, 2, .67, Dark);
        });
        Mouth = Part(p => Face(p, 3.6, 7.4, 2.8, .67, "#6b2f24"));
        MouthOpen = Part(p => Face(p, 3.6, 7.2, 2.8, 1.6, "#6b2f24"));
        Desk = role switch
        {
            BlockRole.Explorer => null,
            BlockRole.Implementer => Part(p =>
            {
                Box(p, 8, 6.4, 7, -5, 18.2, 13, "#777f87");
                Box(p, 4, 1, 3, -5, 17.2, 13, "#e2703a");
            }),
            _ => Part(p =>
            {
                Box(p, 11, 1.2, 8, -4, 18, 12, "#a9794a");
                Box(p, 9, 5.4, 6, -4, 19.2, 12, "#80592f");
                Box(p, 6, .4, 5, -5, 17.6, 12, role == BlockRole.Verifier ? "#cfe6dc" : White);
            }),
        };
        Stool = Part(p => Box(p, 8, 4, 7, 0, 17.8, -2, "#8b6a48"));
        Terminal = Part(p =>
        {
            Box(p, 11, 9, 5, 15, 12.6, 2, "#3d444b");
            Spot(p, 9, 7, 15, 13.6, 4.5, "#0d1512");
        });
        TerminalLines = [.. new[] { 1, 3, 5 }.Select(y => (11.5, (Model3D)Part(p => Spot(p, 9, 1, 16, 13.6 + y, 4.6, "#58c98b"))))];
    }

    public static Model3D Light { get; } = Frozen(new AmbientLight(Colors.White));

    public BlockRole Role { get; }

    public Model3D Body { get; }

    public Model3D Leg { get; }

    public Model3D Arm { get; }

    /// <summary>What it works with, in its right hand.</summary>
    public Model3D Tool { get; }

    public Model3D Cup { get; }

    public Model3D Head { get; }

    public Model3D Hat { get; }

    public Model3D Eyes { get; }

    public Model3D EyesShut { get; }

    public Model3D Mouth { get; }

    public Model3D MouthOpen { get; }

    /// <summary>What it works at; null for one that walks around.</summary>
    public Model3D? Desk { get; }

    public Model3D Stool { get; }

    public Model3D Terminal { get; }

    /// <summary>The full lines on the terminal, each with its left end.</summary>
    public IReadOnlyList<(double Left, Model3D Model)> TerminalLines { get; }

    public static BlockParts Of(BlockRole role, bool isGray)
    {
        if (!All.TryGetValue((role, isGray), out var parts))
        {
            All[(role, isGray)] = parts = new(role, isGray);
        }

        return parts;
    }

    private static T Frozen<T>(T model)
        where T : System.Windows.Freezable
    {
        model.Freeze();
        return model;
    }

    // The sides of one shade are one mesh, which is one thing to draw.
    private Model3DGroup Part(Action<Dictionary<Material, MeshGeometry3D>> fill)
    {
        Dictionary<Material, MeshGeometry3D> meshes = [];
        fill(meshes);
        return Frozen(new Model3DGroup { Children = [.. meshes.Select(m => new GeometryModel3D(m.Value, m.Key) { BackMaterial = m.Key })] });
    }

    private void Box(Dictionary<Material, MeshGeometry3D> part, double width, double height, double depth, double x, double top, double z, string color)
    {
        var (left, right, bottom, front, back) = (x - (width / 2), x + (width / 2), top + height, z + (depth / 2), z - (depth / 2));
        Side(part, color, 1, new(left, top, front), new(right, top, front), new(right, bottom, front), new(left, bottom, front));
        Side(part, color, .8, new(left, top, back), new(right, top, back), new(right, bottom, back), new(left, bottom, back));
        Side(part, color, .72, new(left, top, back), new(left, top, front), new(left, bottom, front), new(left, bottom, back));
        Side(part, color, .86, new(right, top, back), new(right, top, front), new(right, bottom, front), new(right, bottom, back));
        Side(part, color, 1.13, new(left, top, back), new(right, top, back), new(right, top, front), new(left, top, front));
        Side(part, color, .6, new(left, bottom, back), new(right, bottom, back), new(right, bottom, front), new(left, bottom, front));
    }

    // A flat mark just before the front of a box.
    private void Spot(Dictionary<Material, MeshGeometry3D> part, double width, double height, double x, double top, double front, string color, double shade = 1)
    {
        var (left, right, z) = (x - (width / 2), x + (width / 2), front + .06);
        Side(part, color, shade, new(left, top, z), new(right, top, z), new(right, top + height, z), new(left, top + height, z));
    }

    // The same on the face, from its upper left corner.
    private void Face(Dictionary<Material, MeshGeometry3D> part, double x, double y, double width, double height, string color, double front = 5) =>
        Spot(part, width, height, x - 5 + (width / 2), y - 9, front, color);

    private void Side(Dictionary<Material, MeshGeometry3D> part, string color, double shade, params Point3D[] corners)
    {
        var material = MaterialOf(color, shade);
        if (!part.TryGetValue(material, out var mesh))
        {
            part[material] = mesh = new MeshGeometry3D();
        }

        var at = mesh.Positions.Count;
        foreach (var corner in corners)
        {
            mesh.Positions.Add(corner);
        }

        foreach (var index in (int[])[0, 1, 2, 0, 2, 3])
        {
            mesh.TriangleIndices.Add(at + index);
        }
    }

    private Material MaterialOf(string color, double shade)
    {
        if (!_materials.TryGetValue((color, shade), out var material))
        {
            var full = (Color)ColorConverter.ConvertFromString(color);
            var gray = (.299 * full.R) + (.587 * full.G) + (.114 * full.B);
            byte Shaded(byte part) => (byte)Math.Min(255, Math.Round((_isGray ? part + ((gray - part) * .85) : part) * shade));
            material = Frozen(new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(Shaded(full.R), Shaded(full.G), Shaded(full.B)))));
            _materials[(color, shade)] = material;
        }

        return material;
    }
}
