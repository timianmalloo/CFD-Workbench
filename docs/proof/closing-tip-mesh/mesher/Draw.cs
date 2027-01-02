using System.Globalization;
using System.Text;

/// <summary>Small line pictures (SVG), one panel each.</summary>
sealed class Draw(string title, double x0, double x1, double y0, double y1, double width = 900)
{
    readonly StringBuilder body = new();
    double K => width / (x1 - x0);
    double Height => K * (y1 - y0);

    public void Line(IEnumerable<(double X, double Y)> points, string colour = "#246", double stroke = 0.5)
    {
        var run = new List<(double X, double Y)>();
        void Flush()
        {
            if (run.Count > 1)
                body.Append(CultureInfo.InvariantCulture, $"<polyline fill='none' stroke='{colour}' stroke-width='{stroke}' points='")
                    .AppendJoin(' ', run.Select(p => string.Create(CultureInfo.InvariantCulture, $"{K * (p.X - x0):0.#},{Height - K * (p.Y - y0):0.#}"))).Append("'/>\n");
            run.Clear();
        }
        double mx = 0.02 * (x1 - x0), my = 0.02 * (y1 - y0);
        foreach (var p in points)
        {
            if (p.X < x0 - mx || p.X > x1 + mx || p.Y < y0 - my || p.Y > y1 + my) { Flush(); continue; }
            run.Add(p);
        }
        Flush();
    }

    public void Save(string path) => File.WriteAllText(path, string.Create(CultureInfo.InvariantCulture,
        $"<svg xmlns='http://www.w3.org/2000/svg' width='{width:0}' height='{Height + 24:0}' font-family='sans-serif' font-size='13'><rect width='100%' height='100%' fill='white'/><text x='6' y='16'>{title}</text><svg y='24' width='{width:0}' height='{Height:0}'>\n{body}</svg></svg>\n"));
}
