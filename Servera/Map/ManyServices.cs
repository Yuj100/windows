#if DEBUG || MEASURE
using Servera.Core.Map;
using Servera.Core.Model;

namespace Servera.Map;

/// <summary>A project as large as is asked for, made of the demo's own services: groups of them, each using the next.</summary>
internal static class ManyServices
{
    private const double Across = 900, Down = 680;

    public static MapScene Scene(Canvas demo, IReadOnlyDictionary<Guid, IReadOnlyList<double>> pulses, int count)
    {
        var services = new List<CanvasService>();
        var lines = new List<Connection>();
        var requests = new Dictionary<Guid, IReadOnlyList<double>>();
        var columns = (int)Math.Ceiling(Math.Sqrt(count / (double)demo.Services.Count));
        for (var i = 0; i < count; i++)
        {
            int group = i / demo.Services.Count, of = i % demo.Services.Count;
            var item = demo.Services[of];
            var id = Id(group, of);
            var service = item.Service with
            {
                Id = id,
                Name = group == 0 ? item.Service.Name : $"{item.Service.Name}-{group + 1}",
                CanvasX = item.Service.CanvasX + group % columns * Across,
                CanvasY = item.Service.CanvasY + group / columns * Down,
            };
            // Not all of them are fine, as in any project of that size.
            services.Add((i % 17) switch
            {
                7 => item with { Service = service, State = new("online", "building", null, null) },
                11 => item with { Service = service, State = new("down", null, null, null) },
                13 => item with { Service = service, SettingsChanged = true, Changes = 3 },
                _ => item with { Service = service },
            });
            if (pulses.TryGetValue(item.Service.Id, out var pulse)) requests[id] = pulse;
        }
        for (var group = 0; group * demo.Services.Count < count; group++)
        {
            foreach (var line in demo.Connections ?? []) lines.Add(new(Id(group, Place(line.From)), Id(group, Place(line.To))));
            if (group > 0 && demo.Connections is [var first, ..]) lines.Add(new(Id(group - 1, Place(first.From)), Id(group, Place(first.From))));
        }
        return new MapScene(new Canvas(services, lines), requests);

        int Place(Guid service) => demo.Services.ToList().FindIndex(item => item.Service.Id == service);
        static Guid Id(int group, int of) => new(group + 1, (short)of, 0, new byte[8]);
    }
}
#endif
