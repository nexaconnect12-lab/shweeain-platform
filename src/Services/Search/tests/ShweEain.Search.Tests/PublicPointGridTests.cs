using ShweEain.Search.Application;

namespace ShweEain.Search.Tests;

/// <summary>The approximate public point (K-33/K-42): a fixed grid, stable per location, idempotent, never finer than a cell.</summary>
public sealed class PublicPointGridTests
{
    private const int Cell = 150;

    /// <summary>Equirectangular distance in metres; accurate to well under a metre at these scales.</summary>
    private static double Meters((double Lat, double Lng) a, (double Lat, double Lng) b)
    {
        var x = (b.Lng - a.Lng) * PublicPointGrid.MetersPerDegree * Math.Cos((a.Lat + b.Lat) / 2 * Math.PI / 180);
        var y = (b.Lat - a.Lat) * PublicPointGrid.MetersPerDegree;
        return Math.Sqrt((x * x) + (y * y));
    }

    [Fact]
    public void Points_in_one_cell_get_the_same_public_point_and_it_is_not_the_building_point()
    {
        var centre = PublicPointGrid.Snap(1.3001, 103.8001, Cell);
        // Two buildings about 40 m apart, both well inside the cell around the centre (half a cell is 75 m).
        var first = (centre.Latitude + 0.0002, centre.Longitude - 0.0001);
        var second = (centre.Latitude - 0.0001, centre.Longitude + 0.0002);

        var a = PublicPointGrid.Snap(first.Item1, first.Item2, Cell);
        var b = PublicPointGrid.Snap(second.Item1, second.Item2, Cell);

        Assert.Equal(centre, a);
        Assert.Equal(a, b);
        Assert.NotEqual(first, (a.Latitude, a.Longitude));
        Assert.NotEqual(second, (b.Latitude, b.Longitude));
    }

    [Theory]
    [InlineData(1.30, 103.80)]
    [InlineData(1.4419, 103.7746)]
    [InlineData(-33.8688, 151.2093)]
    [InlineData(51.5074, -0.1278)]
    [InlineData(0, 0)]
    public void The_public_point_is_stable_idempotent_and_within_half_a_cell_diagonal(double lat, double lng)
    {
        var snapped = PublicPointGrid.Snap(lat, lng, Cell);

        Assert.Equal(snapped, PublicPointGrid.Snap(lat, lng, Cell));
        Assert.Equal(snapped, PublicPointGrid.Snap(snapped.Latitude, snapped.Longitude, Cell));
        Assert.InRange(Meters((lat, lng), snapped), 0, (Cell * Math.Sqrt(2) / 2) + 1);
    }

    [Fact]
    public void A_sweep_across_one_cell_never_yields_more_than_the_cell_centre()
    {
        var centre = PublicPointGrid.Snap(1.35, 103.85, Cell);
        var step = Cell / PublicPointGrid.MetersPerDegree;
        var results = new HashSet<(double, double)>();
        for (var i = -4; i <= 4; i++)
        {
            for (var j = -4; j <= 4; j++)
            {
                // Points up to 0.4 cell from the centre in each direction.
                results.Add(PublicPointGrid.Snap(centre.Latitude + (i * step / 10), centre.Longitude + (j * step / 10), Cell));
            }
        }

        Assert.Equal([centre], results);
    }

    [Fact]
    public void Neighbouring_cells_are_about_one_cell_apart()
    {
        var centre = PublicPointGrid.Snap(1.35, 103.85, Cell);
        var north = PublicPointGrid.Snap(centre.Latitude + (Cell / PublicPointGrid.MetersPerDegree), centre.Longitude, Cell);

        Assert.NotEqual(centre, north);
        Assert.InRange(Meters(centre, north), Cell - 1, Cell + 1);
    }

    [Theory]
    [InlineData(49)]
    [InlineData(2001)]
    public void Cell_sizes_outside_the_configured_range_are_refused(int cell) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PublicPointGrid.Snap(1.3, 103.8, cell));

    [Theory]
    [InlineData(91, 0)]
    [InlineData(0, 181)]
    [InlineData(double.NaN, 0)]
    public void Invalid_coordinates_are_refused(double lat, double lng) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PublicPointGrid.Snap(lat, lng, Cell));

    [Fact]
    public void The_default_minimum_point_radius_covers_the_default_cell()
    {
        // Search.Api readiness compares the two across processes; their defaults must agree.
        Assert.Equal(Cell, new ShweEain.Search.Infrastructure.SearchIndexerOptions().PublicPointCellMeters);
        Assert.True(new SearchOptions().Location.MinPointRadiusMeters >= new ShweEain.Search.Infrastructure.SearchIndexerOptions().PublicPointCellMeters);
    }
}
