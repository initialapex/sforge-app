// Theme rules checked on the XAML files (wpf-theme skill, theme check).
//
// Reads every .xaml file under XamlFolders as XML (bin and obj left out) and fails on:
//   MD-T2  a toolkit theme or Defaults dictionary merged in a window, page, or control
//          (App.xaml and resource dictionary files may merge them)
//   MD-T3  a color literal (#RRGGBB, sc#, a named color) in a window, page, or control; colors are
//          defined once in App.xaml or a resource dictionary file and used by name
//   MD-T4  a theme brush (MaterialDesign.Brush.*, or a 4.x theme brush) referenced with StaticResource,
//          which keeps the old color after a light/dark switch
//   MD-C6  a MaterialDesignThemes 4.x name in a 5.x project: the 4.x brush keys, the ...Accent... styles,
//          ShadowAssist.ShadowDepth, MaterialDesignTheme.Defaults.xaml
//
// Copied into the project and owned by it. C# 7.3 and no package, so it compiles in .NET Framework test
// projects too.

// The #if keeps C# 7.3 compiling; a .NET Framework project with nullable enabled can drop it.
#if NETCOREAPP
#nullable disable
#endif

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Xunit;

namespace Sforge.App.Tests
{
    public class XamlThemeRulesTests
    {
        // Folders that hold the application's .xaml files, relative to the folder of the solution file.
        private static readonly string[] XamlFolders =
        {
            "src/Sforge.App",
        };

        // The MaterialDesignThemes major version of the project. MD-C6 applies from 5 on.
        private const int ToolkitMajorVersion = 5;

        // Violations kept on purpose, with the reason. The key is the line the test prints for it, without
        // the line numbers in brackets. An entry that no longer matches fails the test, so the list only shrinks.
        private static readonly Dictionary<string, string> Allowed = new Dictionary<string, string>
        {
            // { "src/MyApp/Views/SplashWindow.xaml: MD-T3 Background=\"#1A237E\"", "brand color of the splash screen" },
        };

        [Fact]
        public void Xaml_FollowsTheThemeRules()
        {
            string solutionFolder = XamlThemeRules.FindSolutionFolder(AppContext.BaseDirectory);
            var found = new SortedDictionary<string, List<int>>(StringComparer.Ordinal);
            foreach (string folder in XamlFolders)
            {
                string path = Path.Combine(solutionFolder, folder);
                Assert.True(Directory.Exists(path), "XamlFolders entry not found: " + path);
                foreach (var violation in XamlThemeRules.Check(solutionFolder, path, ToolkitMajorVersion))
                {
                    List<int> lines;
                    if (!found.TryGetValue(violation.Key, out lines))
                    {
                        lines = new List<int>();
                        found.Add(violation.Key, lines);
                    }

                    lines.Add(violation.Line);
                }
            }

            var violations = found.Where(v => !Allowed.ContainsKey(v.Key))
                .Select(v => v.Key + " [line " + string.Join(", ", v.Value.Distinct().OrderBy(n => n)) + "]")
                .ToList();
            var stale = Allowed.Keys.Where(k => !found.ContainsKey(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();

            var report = new List<string>();
            if (violations.Count > 0)
            {
                report.Add("XAML breaks the theme rules (fix it, or add the line without [line ...] to Allowed with a reason):");
                report.AddRange(violations.Select(v => "  " + v));
                report.Add("  MD-T2: merge theme dictionaries only in App.xaml. MD-T3: use a theme brush or a named brush.");
                report.Add("  MD-T4: use DynamicResource. MD-C6: use the 5.x name (wpf-theme skill, setup.md).");
            }

            if (stale.Count > 0)
            {
                report.Add("Allowed entries that no longer occur (remove them):");
                report.AddRange(stale.Select(v => "  " + v));
            }

            Assert.True(report.Count == 0, string.Join(Environment.NewLine, report));
        }
    }

    internal sealed class XamlViolation
    {
        public XamlViolation(string key, int line)
        {
            Key = key;
            Line = line;
        }

        // "<path relative to the solution folder>: <rule> <detail>"
        public string Key { get; private set; }

        public int Line { get; private set; }
    }

    internal static class XamlThemeRules
    {
        // The toolkit's own resource dictionaries (MaterialDesignThemes.Wpf, and MaterialDesignColors in 4.x).
        private static readonly Regex ToolkitDictionary = new Regex(
            @"(MaterialDesignThemes\.Wpf|MaterialDesignColors);component/Themes/(?<file>[^/]+\.xaml)",
            RegexOptions.IgnoreCase);

        private static readonly Regex HexColor = new Regex(
            @"^(#([0-9a-fA-F]{3,4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})|sc#.+)$");

        private static readonly Regex StaticResource = new Regex(
            @"\{\s*StaticResource\s+(?:ResourceKey\s*=\s*)?(?<key>[^\s,}]+)");

        // System.Windows.Media.Colors, without Transparent (not a color choice).
        private static readonly HashSet<string> NamedColors = new HashSet<string>(
            ("AliceBlue AntiqueWhite Aqua Aquamarine Azure Beige Bisque Black BlanchedAlmond Blue BlueViolet Brown " +
             "BurlyWood CadetBlue Chartreuse Chocolate Coral CornflowerBlue Cornsilk Crimson Cyan DarkBlue DarkCyan " +
             "DarkGoldenrod DarkGray DarkGreen DarkKhaki DarkMagenta DarkOliveGreen DarkOrange DarkOrchid DarkRed " +
             "DarkSalmon DarkSeaGreen DarkSlateBlue DarkSlateGray DarkTurquoise DarkViolet DeepPink DeepSkyBlue " +
             "DimGray DodgerBlue Firebrick FloralWhite ForestGreen Fuchsia Gainsboro GhostWhite Gold Goldenrod Gray " +
             "Green GreenYellow Honeydew HotPink IndianRed Indigo Ivory Khaki Lavender LavenderBlush LawnGreen " +
             "LemonChiffon LightBlue LightCoral LightCyan LightGoldenrodYellow LightGray LightGreen LightPink " +
             "LightSalmon LightSeaGreen LightSkyBlue LightSlateGray LightSteelBlue LightYellow Lime LimeGreen Linen " +
             "Magenta Maroon MediumAquamarine MediumBlue MediumOrchid MediumPurple MediumSeaGreen MediumSlateBlue " +
             "MediumSpringGreen MediumTurquoise MediumVioletRed MidnightBlue MintCream MistyRose Moccasin NavajoWhite " +
             "Navy OldLace Olive OliveDrab Orange OrangeRed Orchid PaleGoldenrod PaleGreen PaleTurquoise " +
             "PaleVioletRed PapayaWhip PeachPuff Peru Pink Plum PowderBlue Purple Red RosyBrown RoyalBlue " +
             "SaddleBrown Salmon SandyBrown SeaGreen SeaShell Sienna Silver SkyBlue SlateBlue SlateGray Snow " +
             "SpringGreen SteelBlue Tan Teal Thistle Tomato Turquoise Violet Wheat White WhiteSmoke Yellow " +
             "YellowGreen").Split(' '),
            StringComparer.OrdinalIgnoreCase);

        // 4.x brush keys with their 5.x names; an empty value means a MaterialDesign.Brush.* key without a
        // one-to-one name (see the toolkit's MaterialDesignTheme.ObsoleteBrushes.xaml).
        private static readonly Dictionary<string, string> OldBrushes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "PrimaryHueLightBrush", "MaterialDesign.Brush.Primary.Light" },
            { "PrimaryHueLightForegroundBrush", "MaterialDesign.Brush.Primary.Light.Foreground" },
            { "PrimaryHueMidBrush", "MaterialDesign.Brush.Primary" },
            { "PrimaryHueMidForegroundBrush", "MaterialDesign.Brush.Primary.Foreground" },
            { "PrimaryHueDarkBrush", "MaterialDesign.Brush.Primary.Dark" },
            { "PrimaryHueDarkForegroundBrush", "MaterialDesign.Brush.Primary.Dark.Foreground" },
            { "SecondaryHueLightBrush", "MaterialDesign.Brush.Secondary.Light" },
            { "SecondaryHueLightForegroundBrush", "MaterialDesign.Brush.Secondary.Light.Foreground" },
            { "SecondaryHueMidBrush", "MaterialDesign.Brush.Secondary" },
            { "SecondaryHueMidForegroundBrush", "MaterialDesign.Brush.Secondary.Foreground" },
            { "SecondaryHueDarkBrush", "MaterialDesign.Brush.Secondary.Dark" },
            { "SecondaryHueDarkForegroundBrush", "MaterialDesign.Brush.Secondary.Dark.Foreground" },
            { "SecondaryAccentBrush", "MaterialDesign.Brush.Secondary" },
            { "SecondaryAccentForegroundBrush", "MaterialDesign.Brush.Secondary.Foreground" },
            { "MaterialDesignPaper", "MaterialDesign.Brush.Background" },
            { "MaterialDesignBody", "MaterialDesign.Brush.Foreground" },
            { "MaterialDesignBodyLight", "MaterialDesign.Brush.ForegroundLight" },
            { "MaterialDesignCardBackground", "MaterialDesign.Brush.Card.Background" },
            { "MaterialDesignValidationErrorBrush", "MaterialDesign.Brush.ValidationError" },
            { "MaterialDesignToolTipBackground", "MaterialDesign.Brush.ToolTip.Background" },
            { "MaterialDesignBackground", "" },
            { "MaterialDesignCheckBoxDisabled", "" },
            { "MaterialDesignCheckBoxOff", "" },
            { "MaterialDesignChipBackground", "" },
            { "MaterialDesignColumnHeader", "" },
            { "MaterialDesignDarkBackground", "" },
            { "MaterialDesignDarkForeground", "" },
            { "MaterialDesignDataGridRowHoverBackground", "" },
            { "MaterialDesignDivider", "" },
            { "MaterialDesignFlatButtonClick", "" },
            { "MaterialDesignFlatButtonRipple", "" },
            { "MaterialDesignLightBackground", "" },
            { "MaterialDesignLightForeground", "" },
            { "MaterialDesignSnackbarBackground", "" },
            { "MaterialDesignSnackbarMouseOver", "" },
            { "MaterialDesignSnackbarRipple", "" },
            { "MaterialDesignTextAreaBorder", "" },
            { "MaterialDesignTextAreaInactiveBorder", "" },
            { "MaterialDesignTextBoxBorder", "" },
            { "MaterialDesignTextFieldBoxBackground", "" },
            { "MaterialDesignTextFieldBoxDisabledBackground", "" },
            { "MaterialDesignTextFieldBoxHoverBackground", "" },
            { "MaterialDesignToolBackground", "" },
            { "MaterialDesignToolBarBackground", "" },
            { "MaterialDesignToolForeground", "" },
        };

        // 4.x style names whose 5.x name is not the old one with Accent replaced by Secondary.
        private static readonly Dictionary<string, string> OldStyleExceptions = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "MaterialDesignFlatAccentBgButton", "MaterialDesignFlatSecondaryMidBgButton" },
            { "MaterialDesignMultiFloatingActionAccentPopupBox", "" },
        };

        private static readonly Regex OldName = new Regex(
            @"(?<![\w.])(?<name>" + string.Join("|", OldBrushes.Keys.OrderByDescending(k => k.Length).ToArray()) +
            @"|MaterialDesign\w*Accent\w*)(?![\w.])");

        public static string FindSolutionFolder(string start)
        {
            for (var folder = new DirectoryInfo(start); folder != null; folder = folder.Parent)
            {
                if (folder.GetFiles("*.sln").Length > 0 || folder.GetFiles("*.slnx").Length > 0)
                {
                    return folder.FullName;
                }
            }

            throw new InvalidOperationException("No .sln or .slnx file above " + start + "; the theme check needs the solution folder.");
        }

        public static IEnumerable<XamlViolation> Check(string solutionFolder, string folder, int toolkitMajorVersion)
        {
            var files = Directory.GetFiles(folder, "*.xaml", SearchOption.AllDirectories)
                .Where(f => !IsBuildOutput(folder, f))
                .OrderBy(f => f, StringComparer.Ordinal);
            foreach (string file in files)
            {
                string relative = Relative(solutionFolder, file);
                XDocument document;
                try
                {
                    document = XDocument.Load(file, LoadOptions.SetLineInfo);
                }
                catch (XmlException e)
                {
                    throw new InvalidOperationException(relative + " is not valid XML: " + e.Message, e);
                }

                foreach (var violation in CheckDocument(relative, document, toolkitMajorVersion))
                {
                    yield return violation;
                }
            }
        }

        public static IEnumerable<XamlViolation> CheckDocument(string relative, XDocument document, int toolkitMajorVersion)
        {
            string rootName = document.Root.Name.LocalName;
            bool isView = rootName != "Application" && rootName != "ResourceDictionary";
            foreach (XElement element in document.Root.DescendantsAndSelf())
            {
                string elementName = element.Name.LocalName;
                int elementLine = Line(element);

                if (isView && (elementName == "BundledTheme" || elementName == "CustomColorTheme"))
                {
                    yield return new XamlViolation(relative + ": MD-T2 merges " + elementName, elementLine);
                }

                if (isView && (elementName == "Color" || elementName == "SolidColorBrush") && !element.HasElements
                    && IsColorLiteral(element.Value.Trim()))
                {
                    yield return new XamlViolation(relative + ": MD-T3 <" + elementName + ">" + element.Value.Trim(), elementLine);
                }

                if (elementName == "StaticResource")
                {
                    XAttribute keyAttribute = element.Attributes().FirstOrDefault(a => a.Name.LocalName == "ResourceKey");
                    if (keyAttribute != null && IsThemeBrush(keyAttribute.Value))
                    {
                        yield return new XamlViolation(relative + ": MD-T4 StaticResource " + keyAttribute.Value, elementLine);
                    }
                }

                foreach (XAttribute attribute in element.Attributes())
                {
                    string name = attribute.Name.LocalName;
                    string value = attribute.Value.Trim();
                    int line = Line(attribute);

                    Match dictionary = ToolkitDictionary.Match(value);
                    if (name == "Source" && dictionary.Success)
                    {
                        string file = dictionary.Groups["file"].Value;
                        if (isView)
                        {
                            yield return new XamlViolation(relative + ": MD-T2 merges " + file, line);
                        }

                        if (toolkitMajorVersion >= 5 && file.Equals("MaterialDesignTheme.Defaults.xaml", StringComparison.OrdinalIgnoreCase))
                        {
                            yield return new XamlViolation(relative + ": MD-C6 MaterialDesignTheme.Defaults.xaml (5.x: MaterialDesign2.Defaults.xaml)", line);
                        }
                    }

                    if (isView && elementName != "BundledTheme" && elementName != "CustomColorTheme"
                        && IsColorTarget(element, name) && IsColorLiteral(value))
                    {
                        yield return new XamlViolation(relative + ": MD-T3 " + Describe(element, attribute), line);
                    }

                    foreach (Match reference in StaticResource.Matches(value))
                    {
                        string key = reference.Groups["key"].Value;
                        if (IsThemeBrush(key))
                        {
                            yield return new XamlViolation(relative + ": MD-T4 StaticResource " + key, line);
                        }
                    }

                    if (toolkitMajorVersion >= 5)
                    {
                        if (name == "ShadowAssist.ShadowDepth" || (elementName == "Setter" && name == "Property" && value.EndsWith("ShadowAssist.ShadowDepth", StringComparison.Ordinal)))
                        {
                            yield return new XamlViolation(relative + ": MD-C6 ShadowAssist.ShadowDepth (5.x: ElevationAssist.Elevation)", line);
                        }

                        foreach (Match old in OldName.Matches(value))
                        {
                            yield return new XamlViolation(relative + ": MD-C6 " + old.Groups["name"].Value + NewName(old.Groups["name"].Value), line);
                        }
                    }
                }
            }
        }

        private static bool IsThemeBrush(string key)
        {
            return key.StartsWith("MaterialDesign.Brush.", StringComparison.Ordinal) || OldBrushes.ContainsKey(key);
        }

        private static string NewName(string oldName)
        {
            string newName;
            if (!OldBrushes.TryGetValue(oldName, out newName) && !OldStyleExceptions.TryGetValue(oldName, out newName))
            {
                newName = oldName.Replace("Accent", "Secondary");
            }

            return newName.Length == 0 ? " (5.x: no one-to-one name)" : " (5.x: " + newName + ")";
        }

        // A property that takes a brush or a color: Background, Foreground, Fill, Stroke, Color, *Brush,
        // attached ones such as HintAssist.Foreground, and a Setter whose Property is one of them.
        private static bool IsColorTarget(XElement element, string attributeName)
        {
            if (element.Name.LocalName == "Setter" && attributeName == "Value")
            {
                XAttribute property = element.Attributes().FirstOrDefault(a => a.Name.LocalName == "Property");
                return property != null && IsColorProperty(property.Value);
            }

            return IsColorProperty(attributeName);
        }

        private static bool IsColorProperty(string name)
        {
            string last = name.Substring(name.LastIndexOf('.') + 1);
            return last == "Fill" || last == "Stroke"
                || last.EndsWith("Brush", StringComparison.Ordinal)
                || last.EndsWith("Color", StringComparison.Ordinal)
                || last.EndsWith("Background", StringComparison.Ordinal)
                || last.EndsWith("Foreground", StringComparison.Ordinal);
        }

        private static bool IsColorLiteral(string value)
        {
            return value.Length > 0 && !value.StartsWith("{", StringComparison.Ordinal)
                && (HexColor.IsMatch(value) || NamedColors.Contains(value));
        }

        private static string Describe(XElement element, XAttribute attribute)
        {
            if (element.Name.LocalName == "Setter" && attribute.Name.LocalName == "Value")
            {
                XAttribute property = element.Attributes().First(a => a.Name.LocalName == "Property");
                return "Setter " + property.Value + "=\"" + attribute.Value.Trim() + "\"";
            }

            return attribute.Name.LocalName + "=\"" + attribute.Value.Trim() + "\"";
        }

        private static bool IsBuildOutput(string folder, string file)
        {
            string[] parts = file.Substring(folder.Length).Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
            return parts.Any(p => p.Equals("bin", StringComparison.OrdinalIgnoreCase) || p.Equals("obj", StringComparison.OrdinalIgnoreCase));
        }

        private static string Relative(string solutionFolder, string file)
        {
            string root = solutionFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string relative = file.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? file.Substring(root.Length) : file;
            return relative.Replace('\\', '/');
        }

        private static int Line(IXmlLineInfo node)
        {
            return node.HasLineInfo() ? node.LineNumber : 0;
        }
    }
}
