using System.Globalization;
using System.Text;

namespace ChainTrace.Services.Reports.Pdf;

/// <summary>
/// Draws a trace as SVG for the PDF: the same concentric layout as the web view, computed here so
/// the picture is deterministic (sorted addresses, fixed angles) and needs no browser.
/// Shapes only, no text: the table next to it carries every address and amount.
/// </summary>
internal static class GraphSvg
{
    private const double Size = 600;
    private const double Centre = Size / 2;

    public static string Draw(TraceContent trace)
    {
        var maxDepth = Math.Max(1, trace.Nodes.Count == 0 ? 1 : trace.Nodes.Max(n => n.Depth));
        var ringStep = (Centre - 30) / maxDepth;
        var positions = new Dictionary<string, (double X, double Y)>(StringComparer.Ordinal);
        foreach (var ring in trace.Nodes.GroupBy(n => n.Depth).OrderBy(g => g.Key))
        {
            var members = ring.OrderBy(n => n.Address, StringComparer.Ordinal).ToList();
            for (var i = 0; i < members.Count; i++)
            {
                var radius = ring.Key * ringStep;
                var angle = (2 * Math.PI * i / members.Count) - (Math.PI / 2) + (ring.Key * 0.37);
                positions[members[i].Address] = (Centre + (radius * Math.Cos(angle)), Centre + (radius * Math.Sin(angle)));
            }
        }

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var edge in trace.Edges)
        {
            counts[edge.From] = counts.GetValueOrDefault(edge.From) + 1;
            if (edge.To != edge.From)
            {
                counts[edge.To] = counts.GetValueOrDefault(edge.To) + 1;
            }
        }

        var svg = new StringBuilder();
        svg.Append(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {Size} {Size}\" width=\"{Size}\" height=\"{Size}\">");
        for (var depth = 1; depth <= maxDepth; depth++)
        {
            svg.Append(CultureInfo.InvariantCulture, $"<circle cx=\"{Centre}\" cy=\"{Centre}\" r=\"{N(depth * ringStep)}\" fill=\"none\" stroke=\"#e2e5eb\" stroke-width=\"1\"/>");
        }

        foreach (var edge in trace.Edges)
        {
            if (positions.TryGetValue(edge.From, out var a) && positions.TryGetValue(edge.To, out var b))
            {
                svg.Append(CultureInfo.InvariantCulture, $"<line x1=\"{N(a.X)}\" y1=\"{N(a.Y)}\" x2=\"{N(b.X)}\" y2=\"{N(b.Y)}\" stroke=\"#8a93a3\" stroke-width=\"0.8\" stroke-opacity=\"0.6\"/>");
            }
        }

        foreach (var node in trace.Nodes.OrderBy(n => n.Address, StringComparer.Ordinal))
        {
            var (x, y) = positions[node.Address];
            var r = (6 + (3 * Math.Log2(1 + counts.GetValueOrDefault(node.Address)))) / 2;
            var stroke = node.Depth == 0 ? "#1d4ed8" : "#545b69";
            var width = node.Depth == 0 ? 3 : 1.2;
            if (node.IsContract == true)
            {
                svg.Append(CultureInfo.InvariantCulture, $"<rect x=\"{N(x - r)}\" y=\"{N(y - r)}\" width=\"{N(2 * r)}\" height=\"{N(2 * r)}\" fill=\"#ffffff\" stroke=\"{stroke}\" stroke-width=\"{N(width)}\"/>");
            }
            else
            {
                svg.Append(CultureInfo.InvariantCulture, $"<circle cx=\"{N(x)}\" cy=\"{N(y)}\" r=\"{N(r)}\" fill=\"#ffffff\" stroke=\"{stroke}\" stroke-width=\"{N(width)}\"/>");
            }
        }

        svg.Append("</svg>");
        return svg.ToString();
    }

    private static string N(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
