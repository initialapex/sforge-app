using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Sforge.App.Views.Stage;

internal enum BlockRole
{
    Lead,
    Implementer,
    Verifier,
    Designer,
    Explorer,
    ArtDesign,
    Architect,
    NormalUser,
    ProUser,
    TestLead,
}

/// <summary>What the lead of a new task builds its house of (building-scene decision); all of it is frozen.</summary>
/// <param name="Walls">The parts under the roof, in the order they are built.</param>
/// <param name="Roofs">The last parts, for every house of the round.</param>
/// <param name="Lit">The part with the windows while there is light in them.</param>
/// <param name="Dropped">The hammer on the floor.</param>
internal sealed record HouseParts(IReadOnlyList<Model3D> Walls, IReadOnlyList<IReadOnlyList<Model3D>> Roofs, Model3D Lit, Model3D Flag, Model3D Hammer, Model3D Dropped)
{
    private const int Windows = 2;

    /// <summary>The part <paramref name="at"/> of the house <paramref name="roof"/>.</summary>
    public Model3D Of(int at, int roof, bool isLit) =>
        at >= Walls.Count ? Roofs[roof][at - Walls.Count] : isLit && at == Windows ? Lit : Walls[at];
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
            BlockRole.ArtDesign => ("#f0c8a4", "#c9577f", "#4a3a4f", "#b5583a"),
            BlockRole.Architect => ("#b97f56", "#3d8fc4", "#5a4a3c", "#b4b9bf"),
            BlockRole.NormalUser => ("#e3b08a", "#a39e95", "#3f6a9a", "#a8743a"),
            BlockRole.ProUser => ("#8f5e3f", "#86b02c", "#33383f", "#1c1614"),
            BlockRole.TestLead => ("#dca27a", "#f1ebdd", "#4d5a6e", "#d9b25a"),
            _ => ("#e8b88e", "#c09a35", "#4b4433", "#6b3d20"),
        };

        Body = Part(p =>
        {
            Box(p, 8, 8.6, 4.6, 0, 9, 0, shirt);
            Spot(p, 1.2, 8.6, 0, 9, 2.3, shirt, .8);
            if (role == BlockRole.NormalUser)
            {
                // The strings and the pocket of its hoodie.
                Spot(p, .6, 2.6, -1.4, 9, 2.4, White);
                Spot(p, .6, 2.6, 1.4, 9, 2.4, White);
                Spot(p, 5, 2.4, 0, 14, 2.4, shirt, .8);
            }
            else if (role == BlockRole.TestLead)
            {
                // A vest over the shirt, and a tie.
                Box(p, 8.4, 8.6, 5, 0, 8.95, 0, "#3f4753");
                Spot(p, 2.6, 4.4, 0, 9, 2.5, shirt);
                Spot(p, 1, 3.6, 0, 9, 2.56, "#c8452f");
            }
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
                    Hammer(p);
                    break;
                case BlockRole.Verifier:
                    Box(p, 3.6, 3.6, .8, 0, 8.6, 2, "#7fc4e0");
                    break;
                case BlockRole.Explorer:
                    Box(p, 3, 3.6, 3, 0, 8.4, 1.7, "#f2c14e");
                    break;
                case BlockRole.ArtDesign:
                    // Three color cards.
                    Box(p, 1.7, .6, 4.4, -1.8, 8, 1.6, "#ff7468");
                    Box(p, 1.7, .6, 4.4, 0, 8.2, 2, "#ffe07a");
                    Box(p, 1.7, .6, 4.4, 1.8, 8, 1.6, "#62c0ff");
                    break;
                case BlockRole.Architect:
                    // A scale ruler.
                    Box(p, 1.5, .6, 9, 0, 8, 1.5, "#f2c14e");
                    break;
                case BlockRole.NormalUser:
                    // A phone.
                    Box(p, 3.6, .8, 6, 0, 8, 1.6, "#55606d");
                    Box(p, 1, .3, 1, -.9, 8.8, 3.4, "#dfe6ec");
                    break;
                case BlockRole.ProUser:
                    // A mouse.
                    Box(p, 2.6, 2.6, 1.6, 0, 7.8, 1, "#dfe6ec");
                    break;
                case BlockRole.TestLead:
                    // A card with an acceptance case.
                    Box(p, 4, 5.4, .5, 0, 7, 2, White);
                    Spot(p, 4, 1.2, 0, 11.2, 2.25, "#4d5a6e");
                    Spot(p, 2.6, .5, 0, 10, 2.25, "#8c949c");
                    Spot(p, 2.6, .5, 0, 8.9, 2.25, "#8c949c");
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
            else if (role == BlockRole.Architect)
            {
                // A beard.
                Face(p, 0, 6, 1.4, 3, hair);
                Face(p, 8.6, 6, 1.4, 3, hair);
                Face(p, 1.4, 8.2, 7.2, .8, hair);
                Face(p, 2.8, 6.5, 4.4, .7, hair);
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
                case BlockRole.ArtDesign:
                    // Hair down to the chin, at both sides and at the back.
                    Box(p, 11, 1.7, 11, 0, -9.8, 0, hair);
                    Box(p, 1.2, 7.4, 8, -5.5, -8.2, -1.4, hair);
                    Box(p, 1.2, 7.4, 8, 5.5, -8.2, -1.4, hair);
                    Box(p, 11, 7.4, 1.2, 0, -8.2, -5.2, hair);
                    break;
                case BlockRole.Architect:
                    // A pencil behind the ear.
                    Box(p, 10.5, 1.6, 10.5, 0, -9.7, 0, hair);
                    Box(p, .8, .8, 6, 5.5, -6.4, 1, "#e2703a");
                    break;
                case BlockRole.NormalUser:
                    // A knitted hat.
                    Box(p, 10.8, 2.6, 10.8, 0, -10.4, 0, "#2a9d94");
                    Box(p, 11.3, 1.4, 11.3, 0, -7.9, 0, "#1f7a73");
                    break;
                case BlockRole.ProUser:
                    // Big headphones.
                    Box(p, 10.5, 1.4, 10.5, 0, -9.5, 0, hair);
                    Box(p, 12, 1.1, 2.6, 0, -10.6, 0, "#6a7480");
                    foreach (var side in (int[])[-1, 1])
                    {
                        Box(p, 1, 4, 2.6, side * 5.6, -9.6, 0, "#6a7480");
                        Box(p, 1.8, 4.6, 5, side * 5.9, -6.6, 0, "#86b02c");
                    }

                    break;
                case BlockRole.TestLead:
                    // A high bun with a hairpin, far enough back to show over a bowed head.
                    Box(p, 10.5, 1.6, 10.5, 0, -9.7, 0, hair);
                    Box(p, 5.4, 3.6, 5, 0, -13.2, -2.8, hair);
                    Box(p, 9.6, .9, .9, 0, -11.9, -2.8, "#c8452f");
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
            BlockRole.Explorer or BlockRole.NormalUser => null,
            BlockRole.Implementer => Part(p =>
            {
                Box(p, 8, 6.4, 7, -5, 18.2, 13, "#777f87");
                Box(p, 4, 1, 3, -5, 17.2, 13, "#e2703a");
            }),
            BlockRole.ArtDesign => Part(p =>
            {
                // An easel at its right hand, with a picture.
                Box(p, 1, 17.6, 1, -16, 7, 0, "#80592f");
                Box(p, 1, 17.6, 1, -9.6, 7, 0, "#80592f");
                Box(p, 9.4, 1, 2, -12.8, 17, 1, "#a9794a");
                Box(p, 9.4, 9.4, .8, -12.8, 7.6, 1, "#f4f0e6");
                Spot(p, 7.8, 3.6, -12.8, 8.4, 1.4, "#7fc4e0");
                Spot(p, 7.8, 4.2, -12.8, 12, 1.4, "#3f7a5b");
                Spot(p, 2.4, 2.4, -14.6, 9, 1.5, "#f2c14e");
                Spot(p, 2.8, 3.8, -11, 11, 1.5, "#e2504a");
            }),
            BlockRole.Architect => Part(p =>
            {
                // A model of three storeys on a blueprint.
                Box(p, 12.6, 1.2, 8, -6, 18, 12, "#a9794a");
                Box(p, 10.6, 5.4, 6, -6, 19.2, 12, "#80592f");
                Box(p, 11.6, .4, 7, -6, 17.6, 12, "#2f6fb0");
                Box(p, 5.4, 3, 5, -9.4, 14.6, 12, "#dfe6ec");
                Box(p, 4, 2.8, 3.8, -9.4, 11.8, 12, "#7fc4e0");
                Box(p, 2.4, 2.4, 2.4, -9.4, 9.4, 12, "#e2703a");
                Spot(p, 1, 1.4, -10.7, 15.4, 14.5, "#2f6fb0");
                Spot(p, 1, 1.4, -8.1, 15.4, 14.5, "#2f6fb0");
            }),
            BlockRole.ProUser => Part(p =>
            {
                // A high desk with a laptop.
                Box(p, 15, 1.2, 9, -1, 15.6, 11.5, "#6a7480");
                Box(p, 1.4, 7.8, 6, -7.2, 16.8, 11.5, "#4c545e");
                Box(p, 1.4, 7.8, 6, 5.2, 16.8, 11.5, "#4c545e");
                Box(p, 8, .5, 5, .6, 15.1, 10.5, "#aeb6bf");
                Box(p, 8, 4.8, .7, .6, 10.6, 13.2, "#aeb6bf");
                Spot(p, 1.6, 1.6, .6, 12.1, 13.55, "#86b02c");
            }),
            BlockRole.TestLead => Part(p =>
            {
                // The orange box takes what is verified again, the blue one what is carried; the cards between them wait.
                Box(p, 17, 1.2, 8, -4.6, 18, 12, "#a9794a");
                Box(p, 14.6, 5.4, 6, -4.6, 19.2, 12, "#80592f");
                Box(p, 5, 2.4, .7, -10.3, 15.6, 14.4, "#e2703a");
                Box(p, 5, 3.6, .7, -10.3, 14.4, 8.6, "#e2703a");
                Box(p, 4, 3.4, .5, -10.3, 14.2, 13, White);
                Box(p, 3.6, 1.2, 4.6, -4.6, 16.8, 12, "#dfe6ec");
                Box(p, 5, 2.4, .7, 1.1, 15.6, 14.4, "#3f86c6");
                Box(p, 5, 3.6, .7, 1.1, 14.4, 8.6, "#3f86c6");
                Box(p, 4.2, 3.4, 2.6, 1.1, 14.6, 12.6, White);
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

    /// <summary>Made when the first house shows.</summary>
    public HouseParts House => field ??= BuildHouse();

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

    // Courses of beams with a gap for the door in front; the last one under the roof comes in two halves.
    private HouseParts BuildHouse()
    {
        const string Wood = "#a9794a", DarkWood = "#8b6a48", Stone = "#8c949c", Handle = "#7a5230", Yellow = "#f2c14e";
        Model3D Course(double top, string color, string? windows = null) => Part(p =>
        {
            Box(p, 2, 4, 13, -8, top, 0, color);
            Box(p, 2, 4, 13, 8, top, 0, color);
            Box(p, 14, 4, 2, 0, top, -5.5, color);
            foreach (var x in (double[])[-5, 5])
            {
                Box(p, 4, 4, 2, x, top, 5.5, color);
            }

            if (windows is not null)
            {
                foreach (var x in (double[])[-6, 6])
                {
                    Spot(p, 3.2, 3, x, top + .5, 6.5, windows);
                }
            }
        });
        Model3D Half(int side) => Part(p =>
        {
            Box(p, 2, 4, 13, 8 * side, 11, 0, Wood);
            Box(p, 7, 4, 2, 3.5 * side, 11, -5.5, Wood);
            Box(p, 7, 4, 2, 3.5 * side, 11, 5.5, Wood);
        });
        Model3D dropped = Part(p =>
        {
            Box(p, 8, 1, 1, 0, 23.6, 0, Handle);
            Box(p, 2.6, 2.4, 4.4, 5, 22.2, 0, Stone);
        });
        var place = new Transform3DGroup { Children = { new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 1, 0), -18)), new TranslateTransform3D(-14, 0, 5) } };
        return new(
            [
                Part(p => Box(p, 20, 1.6, 15, 0, 23, 0, Stone)),
                Course(19, Wood),
                Course(15, DarkWood, "#7fc4e0"),
                Part(p =>
                {
                    Box(p, 5.6, 8, 1, 0, 15, 5.6, "#80592f");
                    Spot(p, .9, .9, 1.8, 19, 6.1, Yellow);
                }),
                Half(-1),
                Half(1),
            ],
            [
                .. ((string[])["#2f4a68", "#a33b4a", "#3f7a5b"]).Select(roof => (Model3D[])
                [
                    Part(p => Box(p, 21, 2.6, 16, 0, 8.4, 0, roof)),
                    Part(p => Box(p, 15, 2.6, 16, 0, 5.8, 0, roof)),
                    Part(p => Box(p, 8, 2.6, 16, 0, 3.2, 0, roof)),
                ]),
            ],
            Course(15, DarkWood, Yellow),
            Part(p =>
            {
                Box(p, .9, 7, .9, 0, -3.8, 0, "#f4f4f0");
                Box(p, 5.4, 3.4, .7, 3, -3.8, 0, "#58c98b");
            }),
            Part(Hammer),
            Frozen(new Model3DGroup { Children = { dropped }, Transform = place }));
    }

    private void Hammer(List<(Color Color, Point3D[] Corners)> part)
    {
        Box(part, 1, 8, 1, 0, 8, 2, "#7a5230");
        Box(part, 4.4, 2.6, 2.6, 0, 14.6, 2, "#8c949c");
    }

    private static T Frozen<T>(T model)
        where T : Freezable
    {
        model.Freeze();
        return model;
    }

    // A part is one mesh, which is one thing to draw: each corner takes its color from a palette image, one pixel per color.
    // Only the outside is drawn, so the corners of a side go around it the same way, seen from outside.
    private static GeometryModel3D Part(Action<List<(Color Color, Point3D[] Corners)>> fill)
    {
        List<(Color Color, Point3D[] Corners)> sides = [];
        fill(sides);
        List<Color> palette = [.. sides.Select(s => s.Color).Distinct()];
        MeshGeometry3D mesh = new();
        foreach (var (color, corners) in sides)
        {
            var at = mesh.Positions.Count;
            Point pixel = new((palette.IndexOf(color) + .5) / palette.Count, .5);
            foreach (var corner in corners)
            {
                mesh.Positions.Add(corner);
                mesh.TextureCoordinates.Add(pixel);
            }

            foreach (var index in (int[])[0, 1, 2, 0, 2, 3])
            {
                mesh.TriangleIndices.Add(at + index);
            }
        }

        byte[] pixels = [.. palette.SelectMany(c => (byte[])[c.B, c.G, c.R, c.A])];
        var image = BitmapSource.Create(palette.Count, 1, 96, 96, PixelFormats.Bgra32, null, pixels, pixels.Length);
        ImageBrush brush = new(image) { ViewportUnits = BrushMappingMode.Absolute, Viewport = new(0, 0, 1, 1), Stretch = Stretch.Fill };
        return Frozen(new GeometryModel3D(mesh, new DiffuseMaterial(brush)));
    }

    private void Box(List<(Color Color, Point3D[] Corners)> part, double width, double height, double depth, double x, double top, double z, string color)
    {
        var (left, right, bottom, front, back) = (x - (width / 2), x + (width / 2), top + height, z + (depth / 2), z - (depth / 2));
        Side(part, color, 1, new(left, top, front), new(right, top, front), new(right, bottom, front), new(left, bottom, front));
        Side(part, color, .8, new(right, top, back), new(left, top, back), new(left, bottom, back), new(right, bottom, back));
        Side(part, color, .72, new(left, top, back), new(left, top, front), new(left, bottom, front), new(left, bottom, back));
        Side(part, color, .86, new(right, top, front), new(right, top, back), new(right, bottom, back), new(right, bottom, front));
        Side(part, color, 1.13, new(left, top, back), new(right, top, back), new(right, top, front), new(left, top, front));
        Side(part, color, .6, new(right, bottom, back), new(left, bottom, back), new(left, bottom, front), new(right, bottom, front));
    }

    // A flat mark just before the front of a box.
    private void Spot(List<(Color Color, Point3D[] Corners)> part, double width, double height, double x, double top, double front, string color, double shade = 1)
    {
        var (left, right, z) = (x - (width / 2), x + (width / 2), front + .06);
        Side(part, color, shade, new(left, top, z), new(right, top, z), new(right, top + height, z), new(left, top + height, z));
    }

    // The same on the face, from its upper left corner.
    private void Face(List<(Color Color, Point3D[] Corners)> part, double x, double y, double width, double height, string color, double front = 5) =>
        Spot(part, width, height, x - 5 + (width / 2), y - 9, front, color);

    private void Side(List<(Color Color, Point3D[] Corners)> part, string color, double shade, params Point3D[] corners) =>
        part.Add((Shade(color, shade), corners));

    private Color Shade(string color, double shade)
    {
        var full = (Color)ColorConverter.ConvertFromString(color);
        var gray = (.299 * full.R) + (.587 * full.G) + (.114 * full.B);
        byte Shaded(byte part) => (byte)Math.Min(255, Math.Round((_isGray ? part + ((gray - part) * .85) : part) * shade));
        return Color.FromRgb(Shaded(full.R), Shaded(full.G), Shaded(full.B));
    }
}
