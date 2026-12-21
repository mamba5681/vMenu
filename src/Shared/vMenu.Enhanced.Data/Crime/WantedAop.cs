using System.Globalization;

namespace vMenu.Enhanced.Data.Crime;

// The area of play (AOP) wanted stars are limited to. wanted_aop.lua works out the current AOP and sends its areas
// here as text: "c,x,y,radius" circles and "b,minX,minY,maxX,maxY" boxes, separated by ';'. No areas means the
// AOP is statewide (or unknown), so stars work everywhere. A crime within Margin metres of the AOP still counts,
// so a chase or a scene that drifts just over the edge is not cut off.
public sealed class WantedAop
{
    public static readonly WantedAop Anywhere = new(string.Empty, [], 0f);

    private readonly float[][] _areas;

    private WantedAop(string name, float[][] areas, float margin)
    {
        Name = name;
        _areas = areas;
        Margin = margin;
    }

    public string Name { get; }

    public float Margin { get; }

    public bool Restricted => _areas.Length > 0;

    public static WantedAop Parse(string? name, string? areas, float margin)
    {
        var list = new List<float[]>();

        foreach (var part in (areas ?? string.Empty).Split(';'))
        {
            var fields = part.Split(',');

            if (fields.Length < 4)
            {
                continue;
            }

            var numbers = new float[fields.Length];
            numbers[0] = fields[0].Trim() == "b" ? 1f : 0f;
            var ok = true;

            for (var i = 1; i < fields.Length && ok; i++)
            {
                ok = float.TryParse(fields[i], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i]);
            }

            if (ok && (numbers[0] == 0f ? fields.Length == 4 : fields.Length == 5))
            {
                list.Add(numbers);
            }
        }

        return new WantedAop(name ?? string.Empty, list.ToArray(), Math.Max(0f, margin));
    }

    // Distance in metres from (x, y) to the nearest AOP area, 0 inside one.
    public float DistanceTo(float x, float y)
    {
        var best = float.MaxValue;

        foreach (var area in _areas)
        {
            float distance;

            if (area[0] == 0f)
            {
                var dx = x - area[1];
                var dy = y - area[2];
                distance = Math.Max(0f, (float)Math.Sqrt(dx * dx + dy * dy) - area[3]);
            }
            else
            {
                var dx = Math.Max(Math.Max(area[1] - x, 0f), x - area[3]);
                var dy = Math.Max(Math.Max(area[2] - y, 0f), y - area[4]);
                distance = (float)Math.Sqrt(dx * dx + dy * dy);
            }

            best = Math.Min(best, distance);
        }

        return best;
    }

    public bool Allows(float x, float y) => !Restricted || DistanceTo(x, y) <= Margin;
}
