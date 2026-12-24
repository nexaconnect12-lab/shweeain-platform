namespace ShweEain.Search.Application;

/// <summary>
/// The approximate public point of a listing (owner decision 2026-12-21, K-33/K-42, THREAT_MODEL T-23/T-31). The
/// indexer replaces the building point with the centre of a fixed grid cell of about <c>cellMeters</c> × <c>cellMeters</c>
/// before it stores anything, so no listing row holds the exact point and every distance, proximity score,
/// <c>nearest_mrt</c> order, point circle and viewport is measured from the cell centre. Two listings in one cell are
/// indistinguishable by point and distance; nothing finer than the cell can be inferred through search.
/// <para>
/// Cells: latitude rows of <c>cellMeters / 111 320</c> degrees; within a row, longitude columns of
/// <c>cellMeters / (111 320 · cos(row centre latitude))</c> degrees, so a cell is roughly square everywhere. The grid is
/// anchored at 0°/0° and depends only on the cell size: the result is stable per location (the same point always gives
/// the same centre) and snapping a centre again gives the same centre (idempotent). The largest error is half the cell
/// diagonal (about 106 m for 150 m cells).
/// </para>
/// <para>
/// The migration <c>PublicPointGrid</c> applies the same arithmetic in SQL to rows indexed before this rule (default
/// 150 m cells); keep the two in step.
/// </para>
/// </summary>
public static class PublicPointGrid
{
    /// <summary>Metres per degree of latitude (and of longitude at the equator) used for the cell size.</summary>
    public const double MetersPerDegree = 111_320.0;

    /// <summary>Allowed cell sizes (SearchIndexer:PublicPointCellMeters).</summary>
    public const int MinCellMeters = 50;

    public const int MaxCellMeters = 2000;

    /// <summary>Returns the centre of the grid cell that contains the point.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The point is not a valid coordinate or the cell size is outside the allowed range.</exception>
    public static (double Latitude, double Longitude) Snap(double latitude, double longitude, int cellMeters)
    {
        if (!double.IsFinite(latitude) || latitude is < -90 or > 90)
        {
            throw new ArgumentOutOfRangeException(nameof(latitude));
        }

        if (!double.IsFinite(longitude) || longitude is < -180 or > 180)
        {
            throw new ArgumentOutOfRangeException(nameof(longitude));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(cellMeters, MinCellMeters);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cellMeters, MaxCellMeters);

        var latitudeStep = cellMeters / MetersPerDegree;
        var snappedLatitude = Math.Clamp((Math.Floor(latitude / latitudeStep) + 0.5) * latitudeStep, -90.0, 90.0);

        // Near the poles the column width would grow without bound; one column then spans the whole circle.
        var cosine = Math.Cos(snappedLatitude * (Math.PI / 180.0));
        var longitudeStep = cosine > cellMeters / (MetersPerDegree * 360.0) ? cellMeters / (MetersPerDegree * cosine) : 360.0;
        var snappedLongitude = Math.Clamp((Math.Floor(longitude / longitudeStep) + 0.5) * longitudeStep, -180.0, 180.0);
        return (snappedLatitude, snappedLongitude);
    }
}
