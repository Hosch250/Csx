using System.Collections.Immutable;

namespace RoutesSample;

/// <param name="Id">For the address.</param>
public sealed record Planet(string Id, string Name, string Kind, int Moons)
{
    public static readonly ImmutableList<Planet> All =
    [
        new("mercury", "Mercury", "rocky planet", 0),
        new("venus", "Venus", "rocky planet", 0),
        new("earth", "Earth", "rocky planet", 1),
        new("mars", "Mars", "rocky planet", 2),
        new("ceres", "Ceres", "dwarf planet", 0),
        new("jupiter", "Jupiter", "gas giant", 97),
        new("saturn", "Saturn", "gas giant", 274),
        new("uranus", "Uranus", "ice giant", 28),
        new("neptune", "Neptune", "ice giant", 16),
        new("pluto", "Pluto", "dwarf planet", 5),
        new("haumea", "Haumea", "dwarf planet", 2),
        new("makemake", "Makemake", "dwarf planet", 1),
        new("eris", "Eris", "dwarf planet", 1),
    ];

    public bool Matches(string search) =>
        Name.Contains(search, StringComparison.OrdinalIgnoreCase) || Kind.Contains(search, StringComparison.OrdinalIgnoreCase);
}
