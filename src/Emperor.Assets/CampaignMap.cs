using System.Numerics;
using System.Text.RegularExpressions;

namespace Emperor.Assets;

/// <summary>The shape of a territory, seen from above with Y down.</summary>
/// <param name="Triangles">Three corners each.</param>
/// <param name="Border">Two ends each.</param>
public sealed record TerritoryShape(IReadOnlyList<Vector2> Triangles, IReadOnlyList<Vector2> Border, Vector2 Middle)
{
    public bool Contains(Vector2 p)
    {
        for (int i = 0; i + 2 < Triangles.Count; i += 3)
        {
            float a = Side(Triangles[i], Triangles[i + 1]), b = Side(Triangles[i + 1], Triangles[i + 2]), c = Side(Triangles[i + 2], Triangles[i]);
            if ((a >= 0 && b >= 0 && c >= 0) || (a <= 0 && b <= 0 && c <= 0)) return true;
        }
        return false;
        float Side(Vector2 from, Vector2 to) => (to.X - from.X) * (p.Y - from.Y) - (to.Y - from.Y) * (p.X - from.X);
    }
}

/// <summary>The flat map of all territories in the original's campaign screen.</summary>
public static partial class CampaignMap
{
    /// <returns>Null if the model or a territory is missing.</returns>
    public static IReadOnlyList<TerritoryShape>? Load(string data)
    {
        string file = Path.Combine(data, "UI0001", "FRONTEND", "CAMPAIGN.XBF");
        return File.Exists(file) ? From(XbfModel.Parse(File.ReadAllBytes(file))) : null;
    }

    public static IReadOnlyList<TerritoryShape>? From(XbfModel model)
    {
        var shapes = new TerritoryShape?[CampaignRules.Territories];
        void Visit(XbfNode node, Matrix4x4 parent)
        {
            Matrix4x4 to = node.Transform * parent;
            if (Named().Match(node.Name) is { Success: true } match && int.Parse(match.Groups[1].ValueSpan) is >= 1 and <= CampaignRules.Territories and var number)
                shapes[number - 1] = Shape(node, to);
            foreach (XbfNode child in node.Children) Visit(child, to);
        }
        foreach (XbfNode node in model.Nodes) Visit(node, Matrix4x4.Identity);
        return shapes.Any(s => s == null) ? null : shapes.Select(s => s!).ToList();
    }

    [GeneratedRegex(@"^F(\d\d)$")]
    private static partial Regex Named();

    private static TerritoryShape? Shape(XbfNode node, Matrix4x4 to)
    {
        Vector2[] corners = node.Vertices.Select(v => Vector3.Transform(v.Position, to)).Select(p => new Vector2(p.X, -p.Y)).ToArray();
        var triangles = new List<Vector2>();
        var edges = new Dictionary<(int, int, int, int), (Vector2, Vector2, int)>();
        float weight = 0;
        Vector2 middle = Vector2.Zero;
        foreach (XbfFace f in node.Faces)
        {
            Vector2 a = corners[f.A], b = corners[f.B], c = corners[f.C];
            float area = Math.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X));
            if (area < 0.01f) continue;
            triangles.AddRange([a, b, c]);
            (middle, weight) = (middle + area * (a + b + c) / 3, weight + area);
            foreach (var (from, end) in new[] { (a, b), (b, c), (c, a) })
            {
                (int, int) p = ((int)MathF.Round(from.X * 10), (int)MathF.Round(from.Y * 10)), q = ((int)MathF.Round(end.X * 10), (int)MathF.Round(end.Y * 10));
                var key = p.CompareTo(q) < 0 ? (p.Item1, p.Item2, q.Item1, q.Item2) : (q.Item1, q.Item2, p.Item1, p.Item2);
                edges[key] = (from, end, edges.TryGetValue(key, out var known) ? known.Item3 + 1 : 1);
            }
        }
        return weight == 0 ? null : new TerritoryShape(triangles, edges.Values.Where(e => e.Item3 == 1).SelectMany(e => new[] { e.Item1, e.Item2 }).ToList(), middle / weight);
    }
}
