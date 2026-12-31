using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Sforge.App.Tests.Fakes;

/// <summary>Reads the parts, turns and colors back from the model of a stage figure.</summary>
internal static class FigureModel
{
    public readonly record struct Turn(double X, double Y, double Z)
    {
        // Around z first, then y, then x, as every joint of a figure turns.
        public Matrix3D Matrix
        {
            get
            {
                var matrix = Matrix3D.Identity;
                matrix.Rotate(new Quaternion(new Vector3D(0, 0, 1), Z));
                matrix.Rotate(new Quaternion(new Vector3D(0, 1, 0), Y));
                matrix.Rotate(new Quaternion(new Vector3D(1, 0, 0), X));
                return matrix;
            }
        }
    }

    // The part that hangs at a joint; the joints are where the mockup has them.
    public static Model3DGroup PartAt(Model3DGroup figure, double x, double y) => Assert.Single(
        figure.Children.OfType<Model3DGroup>(),
        g => Math.Abs(g.Transform.Value.OffsetX - x) < .001 && Math.Abs(g.Transform.Value.OffsetY - y) < .001);

    public static Model3DGroup RightArm(Model3DGroup figure) => PartAt(figure, -5.6, 9.2);

    public static Model3DGroup LeftArm(Model3DGroup figure) => PartAt(figure, 5.6, 9.2);

    public static Model3DGroup Head(Model3DGroup figure) => PartAt(figure, 0, 9);

    // The greatest difference between two turns, about 0.017 for one degree.
    public static double Apart(Matrix3D a, Matrix3D b) => new[]
    {
        a.M11 - b.M11, a.M12 - b.M12, a.M13 - b.M13,
        a.M21 - b.M21, a.M22 - b.M22, a.M23 - b.M23,
        a.M31 - b.M31, a.M32 - b.M32, a.M33 - b.M33,
    }.Max(Math.Abs);

    public static void IsTurned(Turn? expected, Model3DGroup part, string what)
    {
        if (expected is { } turn)
        {
            Assert.True(Apart(turn.Matrix, part.Transform.Value) < .001, $"{what} is not at {turn}.");
        }
    }

    public static IEnumerable<GeometryModel3D> Meshes(Model3D model) => model switch
    {
        Model3DGroup group => group.Children.SelectMany(Meshes),
        GeometryModel3D mesh => [mesh],
        _ => [],
    };

    // Every corner of a model with its color, without where its joints are turned to.
    public static List<(Point3D Corner, Color Color)> Corners(Model3D model)
    {
        List<(Point3D, Color)> corners = [];
        foreach (var mesh in Meshes(model))
        {
            var geometry = (MeshGeometry3D)mesh.Geometry;
            var image = (BitmapSource)((ImageBrush)((DiffuseMaterial)mesh.Material).Brush).ImageSource;
            var pixels = new byte[image.PixelWidth * 4];
            image.CopyPixels(pixels, pixels.Length, 0);
            foreach (var (corner, at) in geometry.Positions.Zip(geometry.TextureCoordinates))
            {
                var i = (int)(at.X * image.PixelWidth) * 4;
                corners.Add((corner, Color.FromRgb(pixels[i + 2], pixels[i + 1], pixels[i])));
            }
        }

        return corners;
    }

    public static bool LooksLike(Model3D a, Model3D b) => Corners(a).SequenceEqual(Corners(b));
}
