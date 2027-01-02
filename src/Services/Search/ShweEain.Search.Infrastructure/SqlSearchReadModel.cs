using System.Globalization;
using System.Text;
using Npgsql;
using NpgsqlTypes;
using ShweEain.Search.Application;

namespace ShweEain.Search.Infrastructure;

/// <summary>
/// SQL over <c>search.room_listing_index</c> implementing SEARCH_FILTER_SPECIFICATION.md §3 (filters, including
/// location from Phase 08), §5 (sorts) and §6 (keyset pagination). All values are parameters; only fixed fragments are
/// concatenated. The nearest open station per listing comes from <c>listing_station_distance</c> (MRT_SEARCH_DESIGN.md §3).
/// Every sort ends with <c>listing_id</c> (G-10); nullable sort values sort through a 0/1 "missing" key first.
/// </summary>
internal sealed class SqlSearchReadModel(SearchDataSource dataSource, SearchOptions options, TimeProvider clock) : ISearchReadModel, IListingLookup
{
    /// <summary>
    /// The ad shows its position. Every other type may be one household's own home: its ad names only the town (ADR-0034,
    /// T-23), so search never measures anything to it: no position or distance in an answer, never found by a
    /// map area, a point or a postal code (K-228, K-229), by a station only within the one usual distance, and no order or
    /// score that depends on where it is.
    /// </summary>
    private const string ShowsPosition = "r.property_type IN ('hdb', 'condo', 'apartment')";

    private const string Columns = $"""
        r.listing_id, r.title_my, r.title_en, r.property_type, r.flat_type, r.arrangement, r.room_types,
        r.bathroom_types, r.furnishings, r.bed_types, r.price_amount, r.currency, r.price_basis, r.price_period,
        r.deposit_status, r.deposit_amount, r.deposit_amount_derived, r.agent_fee_status, r.agent_fee_amount,
        r.utilities_status, r.est_monthly_total, r.est_move_in_total, r.cost_estimate_complete, r.max_occupancy,
        r.current_occupants, r.available_spaces, r.owner_staying, r.cooking_policy, r.smoking_policy,
        r.visitor_policy, r.pet_policy, r.available_from, r.min_lease_months, r.max_lease_months, r.amenity_ids,
        r.advertiser_type, r.contact_verified, r.photo_count, r.listed_at, r.updated_at, r.availability_confirmed_at,
        r.cover_photo_id, r.photo_ids, r.for_gender,
        CASE WHEN {ShowsPosition} THEN ST_Y(r.location::geometry) END AS map_lat,
        CASE WHEN {ShowsPosition} THEN ST_X(r.location::geometry) END AS map_lng
        """;

    /// <summary><see cref="Columns"/> and the distance from the searched point, which <see cref="Read"/> expects too.</summary>
    private const int ColumnCount = 47;

    public async Task<ReadModelPage> QueryAsync(ReadModelQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var parameters = new Parameters();
        // The nearest-station join is part of the page query only when a sort key reads it (nearest_mrt, or best match
        // with a station filter). Otherwise the page is chosen first and its nearest stations looked up afterwards, so a
        // broad query does not probe the distance table for every matching row.
        var needsDistance = query.Sort == SearchValues.NearestMrt || (query.Sort == SearchValues.BestMatch && StationFiltered(query.Filter));
        // With stations as the only location input, the join on the selected stations' listings is the filter itself.
        var joinFilters = needsDistance && StationsOnly(query.Filter, query.Location);
        var where = Where(query.Filter, query.AsOf, query.Location, parameters, skipStations: joinFilters);
        var keys = SortKeys(query.Sort, parameters, query.AsOf, query.Filter, query.Location);

        var join = !needsDistance ? string.Empty
            : StationFiltered(query.Filter) ? (joinFilters ? "JOIN " : "LEFT JOIN ") + SelectedStationDistances(query.Filter, query.Location, parameters)
            : NearestLateral(query.Filter, query.Location, "r.listing_id", parameters);
        var sql = new StringBuilder();
        sql.Append("SELECT * FROM (SELECT ").Append(Columns).Append(", ").Append(PointDistance(query.Filter, parameters)).Append(" AS point_distance_m");
        for (var i = 0; i < keys.Count; i++)
        {
            sql.Append(", ").Append(keys[i].Sql).Append(" AS k").Append(i);
        }

        sql.Append(" FROM search.room_listing_index r ").Append(join).Append(" WHERE ").Append(where).Append(") q");
        if (query.After is { } after)
        {
            sql.Append(" WHERE ").Append(Keyset(keys, after, parameters));
        }

        sql.Append(" ORDER BY ");
        for (var i = 0; i < keys.Count; i++)
        {
            sql.Append('k').Append(i).Append(keys[i].Descending ? " DESC, " : ", ");
        }

        sql.Append("listing_id LIMIT ").Append(parameters.Add(query.Limit + 1, NpgsqlDbType.Integer));

        var items = new List<SearchItem>(query.Limit + 1);
        var lastKeys = new List<string>();
        var more = false;
        // Disposed exactly once, at the end of this block: a data-source command returns its connection to the pool when
        // the reader is disposed, so a second dispose later would touch a connection another request may already be using
        // (Phase 09 benchmark: protocol errors and an exhausted pool under concurrent load).
        await using (var command = dataSource.Value.CreateCommand(sql.ToString()))
        {
            command.Parameters.AddRange(parameters.ToArray());
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                if (items.Count == query.Limit)
                {
                    more = true;
                    break;
                }

                decimal? score = query.Sort == SearchValues.BestMatch ? reader.GetDecimal(ColumnCount) : null;
                items.Add(Read(reader, score));
                lastKeys = [.. keys.Select((k, i) => Format(reader, ColumnCount + i, k.Type))];
            }
        }

        items = await WithStationsAsync(items, query.Filter, query.Location, cancellationToken).ConfigureAwait(false);
        return more
            ? new ReadModelPage(items, lastKeys, items[^1].ListingId, HasMore: true)
            : new ReadModelPage(items, null, null, HasMore: false);
    }

    public async Task<long> CountAsync(SearchFilter filter, DateTimeOffset asOf, ResolvedLocation location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(location);
        var parameters = new Parameters();
        var where = Where(filter, asOf, location, parameters);
        await using var command = dataSource.Value.CreateCommand("SELECT count(*) FROM search.room_listing_index r WHERE " + where);
        command.Parameters.AddRange(parameters.ToArray());
        return (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
    }

    public async Task<LocationResolution> ResolveLocationAsync(string countryCode, LocationFilter location, DateOnly today, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(location);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        await using var connection = await dataSource.Value.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        if (location.Stations is { Count: > 0 } stations)
        {
            var found = await CountWhereAsync(connection, """
                SELECT count(*) FROM search.transit_station
                WHERE country_code = @c AND station_id = ANY(@ids) AND opened_on <= @today AND (closed_on IS NULL OR closed_on > @today)
                """, countryCode, stations.ToArray(), today, cancellationToken).ConfigureAwait(false);
            if (found != stations.Count)
            {
                errors["location.stations"] = ["Contains a station that does not exist or is not open."];
            }
        }

        if (location.Lines is { Count: > 0 } lines)
        {
            var found = await CountWhereAsync(connection, "SELECT count(*) FROM search.transit_line WHERE country_code = @c AND code = ANY(@ids)", countryCode, lines.ToArray(), today, cancellationToken).ConfigureAwait(false);
            if (found != lines.Count)
            {
                errors["location.lines"] = ["Contains an unknown line."];
            }
        }

        if (location.Areas is { Count: > 0 } areas)
        {
            var found = await CountWhereAsync(connection, "SELECT count(*) FROM search.area WHERE country_code = @c AND area_id = ANY(@ids)", countryCode, areas.ToArray(), today, cancellationToken).ConfigureAwait(false);
            if (found != areas.Count)
            {
                errors["location.areas"] = ["Contains an unknown area."];
            }
        }

        double? latitude = null, longitude = null;
        if (location.PostalCode is { } postalCode)
        {
            await using var command = new NpgsqlCommand("SELECT ST_Y(location::geometry), ST_X(location::geometry) FROM search.postal_point WHERE country_code = @c AND postal_code = @p", connection);
            command.Parameters.Add(new NpgsqlParameter("c", NpgsqlDbType.Char) { Value = countryCode });
            command.Parameters.Add(new NpgsqlParameter("p", NpgsqlDbType.Text) { Value = postalCode });
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                (latitude, longitude) = (reader.GetDouble(0), reader.GetDouble(1));
            }
            else
            {
                errors["location.postalCode"] = ["Unknown postal code."];
            }
        }

        return new LocationResolution(errors, latitude, longitude);
    }

    private static async Task<long> CountWhereAsync<T>(NpgsqlConnection connection, string sql, string country, T[] ids, DateOnly today, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.Add(new NpgsqlParameter("c", NpgsqlDbType.Char) { Value = country });
        command.Parameters.Add(new NpgsqlParameter("ids", typeof(T) == typeof(int) ? NpgsqlDbType.Array | NpgsqlDbType.Integer : NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = ids });
        if (sql.Contains("@today", StringComparison.Ordinal))
        {
            command.Parameters.Add(new NpgsqlParameter("today", NpgsqlDbType.Date) { Value = today });
        }

        return (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
    }

    /// <summary>
    /// Looks up the nearest station of each page row (at most one page of LATERAL probes) with its names, codes and line
    /// colours, and rounds the shown distance (T-31). With a station filter that is the nearest selected station; a listing
    /// that matched another way (an area, a postal code or a point) shows its nearest station overall, as without a filter.
    /// An ad that shows no position always gets its nearest station overall, without the distance: which of several chosen
    /// stations is nearer would narrow it down too (K-229).
    /// </summary>
    private async Task<List<SearchItem>> WithStationsAsync(List<SearchItem> items, SearchFilter f, ResolvedLocation location, CancellationToken cancellationToken)
    {
        if (items.Count == 0)
        {
            return items;
        }

        var p = new Parameters();
        var ids = p.Add(items.Where(i => !StationFiltered(f) || i.ApproximateLocation is not null).Select(i => i.ListingId).ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Uuid);
        var lateral = NearestLateral(f, location, "x.id", p);
        var sql = $"""
            SELECT x.id, ns.station_id, ns.distance_m, s.name_en, s.name_my,
              ARRAY(SELECT sl.station_code FROM search.transit_station_line sl
                    LEFT JOIN search.transit_line tl ON tl.country_code = s.country_code AND tl.code = sl.line_code
                    WHERE sl.station_id = s.station_id ORDER BY tl.sort_order NULLS LAST, sl.line_code),
              ARRAY(SELECT tl.colour::text FROM search.transit_station_line sl
                    LEFT JOIN search.transit_line tl ON tl.country_code = s.country_code AND tl.code = sl.line_code
                    WHERE sl.station_id = s.station_id ORDER BY tl.sort_order NULLS LAST, sl.line_code),
              ST_Y(s.location::geometry), ST_X(s.location::geometry)
            FROM unnest({ids}) AS x(id)
            {lateral}
            JOIN search.transit_station s ON s.station_id = ns.station_id
            """;
        var step = options.Location.DistanceDisplayStepMeters;
        var stations = new Dictionary<Guid, NearestStation>();
        await using (var command = dataSource.Value.CreateCommand(sql))
        {
            command.Parameters.AddRange(p.ToArray());
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var distance = (int)(Math.Round(reader.GetInt32(2) / (double)step, MidpointRounding.AwayFromZero) * step);
                stations[reader.GetGuid(0)] = new NearestStation(
                    reader.GetInt32(1), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4),
                    reader.GetFieldValue<string[]>(5), reader.GetFieldValue<string?[]>(6), distance,
                    new MapPoint(reader.GetDouble(7), reader.GetDouble(8)));
            }
        }

        if (StationFiltered(f) && items.Where(i => !stations.ContainsKey(i.ListingId)).ToList() is { Count: > 0 } others)
        {
            foreach (var other in await WithStationsAsync(others, new SearchFilter(), location, cancellationToken).ConfigureAwait(false))
            {
                if (other.NearestStation is { } nearest)
                {
                    stations[other.ListingId] = nearest;
                }
            }
        }

        return [.. items.Select(item => stations.TryGetValue(item.ListingId, out var s) ? item with { NearestStation = item.ApproximateLocation is null ? s with { DistanceM = null } : s } : item)];
    }

    private static bool StationFiltered(SearchFilter f) => f.Location is { Stations.Count: > 0 } or { Lines.Count: > 0 };

    /// <summary>The station distance limit: <c>maxDistanceM</c> with a station filter, otherwise the configured maximum.</summary>
    private int MaxDistance(SearchFilter f) => StationFiltered(f)
        ? f.Location!.MaxDistanceM ?? options.Location.DefaultStationDistanceMeters
        : options.Location.MaxStationDistanceMeters;

    /// <summary>SQL set of the selected station IDs: the given stations and every station of the given lines.</summary>
    private static string SelectedStations(SearchFilter f, Parameters p)
    {
        var parts = new List<string>();
        if (f.Location?.Stations is { Count: > 0 } stations)
        {
            parts.Add($"SELECT unnest({p.Add(stations.ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Integer)})");
        }

        if (f.Location?.Lines is { Count: > 0 } lines)
        {
            parts.Add($"SELECT sl.station_id FROM search.transit_station_line sl WHERE sl.line_code = ANY({p.Add(lines.ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Text)})");
        }

        return string.Join(" UNION ", parts);
    }

    /// <summary>Open on the local date: <c>opened_on &lt;= today &lt; closed_on</c> (MRT_SEARCH_DESIGN.md §1).</summary>
    private static string OpenOn(string alias, DateOnly today, Parameters p)
    {
        var day = p.Add(today, NpgsqlDbType.Date);
        return $"{alias}.opened_on <= {day} AND ({alias}.closed_on IS NULL OR {alias}.closed_on > {day})";
    }

    /// <summary>
    /// LEFT JOIN LATERAL <c>ns</c> picking the nearest open station of the listing in <paramref name="listingColumn"/>:
    /// among the selected stations (and lines) within <c>maxDistanceM</c>, otherwise among all stations up to the
    /// configured maximum. Reads the index <c>(listing_id, distance_m, station_id)</c> in order.
    /// </summary>
    private string NearestLateral(SearchFilter f, ResolvedLocation location, string listingColumn, Parameters p)
    {
        var selection = StationFiltered(f) ? $" AND d.station_id IN ({SelectedStations(f, p)})" : string.Empty;
        return $"""
            LEFT JOIN LATERAL (
              SELECT d.station_id, d.distance_m FROM search.listing_station_distance d
              JOIN search.transit_station s ON s.station_id = d.station_id
              WHERE d.listing_id = {listingColumn} AND d.distance_m <= {p.Add(MaxDistance(f), NpgsqlDbType.Integer)}
                AND {OpenOn("s", location.Today, p)}{selection}
              ORDER BY d.distance_m, d.station_id LIMIT 1) ns ON TRUE
            """;
    }

    /// <summary>
    /// Derived table <c>ns</c> with the join condition: every listing within <c>maxDistanceM</c> of a selected open
    /// station and its shortest such distance. One range scan per station of the distance table's primary key, instead of
    /// one index probe per matching listing (K-48).
    /// </summary>
    private string SelectedStationDistances(SearchFilter f, ResolvedLocation location, Parameters p) => $"""
        (SELECT d.listing_id, min(d.distance_m) AS distance_m FROM search.listing_station_distance d
         JOIN search.transit_station s ON s.station_id = d.station_id
         WHERE d.station_id IN ({SelectedStations(f, p)}) AND d.distance_m <= {p.Add(MaxDistance(f), NpgsqlDbType.Integer)}
           AND {OpenOn("s", location.Today, p)}
         GROUP BY d.listing_id) ns ON ns.listing_id = r.listing_id
        """;

    /// <summary>Stations or lines are the only input of the location union (§3.1), so no other arm can add listings.</summary>
    private bool StationsOnly(SearchFilter f, ResolvedLocation location) =>
        StationFiltered(f) && f.Location!.Areas is not { Count: > 0 } && !Circles(f, location).Any();

    /// <summary>
    /// Stations find an ad that shows no position within <c>DefaultStationDistanceMeters</c> or not at all, whatever
    /// distance is chosen, so trying the distances gives no ring around a station (K-229). Empty when that distance is the
    /// chosen one. Expects the listing as <c>r</c>.
    /// </summary>
    private string? OneStationDistance(SearchFilter f, string distanceColumn, Parameters p)
    {
        var usual = options.Location.DefaultStationDistanceMeters;
        var chosen = MaxDistance(f);
        return chosen == usual ? null
            : chosen < usual ? ShowsPosition
            : $"({ShowsPosition} OR {distanceColumn} <= {p.Add(usual, NpgsqlDbType.Integer)})";
    }

    /// <summary>
    /// Metres from the searched point to the centre of the listing's grid cell, in coarse steps (T-31) and never 0;
    /// null without a point and for an ad that shows no position.
    /// </summary>
    private string PointDistance(SearchFilter f, Parameters p)
    {
        if (f.Location?.Point is not { Lat: { } lat, Lng: { } lng })
        {
            return "NULL::int";
        }

        var step = p.Add(options.Location.PointDistanceStepMeters, NpgsqlDbType.Integer);
        return $"(CASE WHEN {ShowsPosition} THEN GREATEST(1, round(ST_Distance(r.location, {PointSql(lat, lng, p)}) / {step})) * {step} END)::int";
    }

    private static string PointSql(double latitude, double longitude, Parameters p) =>
        $"ST_SetSRID(ST_MakePoint({p.Add(longitude, NpgsqlDbType.Double)}, {p.Add(latitude, NpgsqlDbType.Double)}), 4326)::geography";

    /// <summary>The postal-code and point circles of the filter (centre and radius), in that order.</summary>
    private IEnumerable<(double Latitude, double Longitude, int Radius)> Circles(SearchFilter f, ResolvedLocation location)
    {
        if (location.PostalLatitude is { } lat && location.PostalLongitude is { } lng)
        {
            yield return (lat, lng, options.Location.PostalCodeRadiusMeters);
        }

        if (f.Location?.Point is { Lat: { } pointLat, Lng: { } pointLng, RadiusM: { } radius })
        {
            yield return (pointLat, pointLng, radius);
        }
    }

    private string Where(SearchFilter f, DateTimeOffset asOf, ResolvedLocation location, Parameters p, bool skipStations = false)
    {
        var clauses = new List<string>
        {
            $"r.country_code = {p.Add(f.Country!, NpgsqlDbType.Char)}",
            $"r.expires_at > {p.Add(asOf, NpgsqlDbType.TimestampTz)}",
        };

        // §3.1: stations/lines, areas, postal code and point combine with OR; the viewport always narrows (AND). The OR is
        // a union of candidate listing IDs so each input uses its own index: the distance table's primary key per station
        // (MRT_SEARCH_DESIGN.md §3), ix_rli_area_id, and the GiST index for circles.
        var arms = new List<string>();
        if (StationFiltered(f) && skipStations)
        {
            if (OneStationDistance(f, "ns.distance_m", p) is { } joined)
            {
                clauses.Add(joined);
            }
        }
        else if (StationFiltered(f))
        {
            var one = OneStationDistance(f, "d.distance_m", p);
            arms.Add($"""
                SELECT d.listing_id FROM search.listing_station_distance d{(one is null ? string.Empty : " JOIN search.room_listing_index r ON r.listing_id = d.listing_id")}
                JOIN search.transit_station s ON s.station_id = d.station_id
                WHERE d.station_id IN ({SelectedStations(f, p)}) AND d.distance_m <= {p.Add(MaxDistance(f), NpgsqlDbType.Integer)}
                  AND {OpenOn("s", location.Today, p)}{(one is null ? string.Empty : " AND " + one)}
                """);
        }

        if (f.Location?.Areas is { Count: > 0 } areas)
        {
            var inside = $"""
                area_id IN (WITH RECURSIVE tree AS (
                  SELECT t.area_id FROM search.area t WHERE t.area_id = ANY({p.Add(areas.ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Integer)})
                  UNION SELECT c.area_id FROM search.area c JOIN tree ON c.parent_id = tree.area_id)
                  SELECT area_id FROM tree)
                """;
            if (StationFiltered(f) || Circles(f, location).Any())
            {
                arms.Add("SELECT a.listing_id FROM search.room_listing_index a WHERE a." + inside);
            }
            else
            {
                // Areas alone need no union: the condition stands on the listing itself, which is then read only once (K-184).
                clauses.Add("r." + inside);
            }
        }

        foreach (var (lat, lng, radius) in Circles(f, location))
        {
            arms.Add($"SELECT r.listing_id FROM search.room_listing_index r WHERE {ShowsPosition} AND ST_DWithin(r.location, {PointSql(lat, lng, p)}, {p.Add((double)radius, NpgsqlDbType.Double)})");
        }

        if (arms.Count > 0)
        {
            clauses.Add("r.listing_id IN (" + string.Join(" UNION ", arms) + ")");
        }
        if (f.Location?.Viewport is { South: { } south, West: { } west, North: { } north, East: { } east })
        {
            clauses.Add(ShowsPosition);
            clauses.Add($"r.location && ST_MakeEnvelope({p.Add(west, NpgsqlDbType.Double)}, {p.Add(south, NpgsqlDbType.Double)}, {p.Add(east, NpgsqlDbType.Double)}, {p.Add(north, NpgsqlDbType.Double)}, 4326)::geography");
        }

        if (f.Price is { Basis: { } basis } price)
        {
            clauses.Add($"r.price_basis = {p.Add(basis, NpgsqlDbType.Text)}");
            if (price.Min is { } min)
            {
                clauses.Add($"r.price_amount >= {p.Add(min, NpgsqlDbType.Numeric)}");
            }

            if (price.Max is { } max)
            {
                clauses.Add($"r.price_amount <= {p.Add(max, NpgsqlDbType.Numeric)}");
            }
        }

        if (f.MaxDeposit is { } maxDeposit)
        {
            clauses.Add($"(r.deposit_status = 'none' OR (r.deposit_status = 'required' AND r.deposit_amount <= {p.Add(maxDeposit, NpgsqlDbType.Numeric)}))");
        }

        if (f.NoDeposit == true)
        {
            clauses.Add("r.deposit_status = 'none'");
        }

        if (f.NoAgentFee == true)
        {
            clauses.Add("r.agent_fee_status = 'none'");
        }

        if (f.UtilitiesIncluded == true)
        {
            clauses.Add("r.utilities_status = 'included'");
        }

        if (f.MaxMoveInTotal is { } maxMoveIn)
        {
            clauses.Add($"r.cost_estimate_complete AND r.est_move_in_total <= {p.Add(maxMoveIn, NpgsqlDbType.Numeric)}");
        }

        Overlaps("r.room_types", f.RoomTypes);
        Any("r.arrangement", f.Arrangements);
        Any("r.property_type", f.PropertyTypes);
        Overlaps("r.bathroom_types", f.BathroomTypes);
        Overlaps("r.furnishings", f.Furnishing);
        Overlaps("r.bed_types", f.BedTypes);
        if (f.GroupSize is { } group)
        {
            clauses.Add($"r.available_spaces >= {p.Add(group, NpgsqlDbType.Integer)}");
        }

        if (f.MaxSharing is { } sharing)
        {
            clauses.Add($"r.max_occupancy <= {p.Add(sharing, NpgsqlDbType.Integer)}");
        }

        Any("r.cooking_policy", f.Cooking);
        Any("r.smoking_policy", f.Smoking);
        Any("r.visitor_policy", f.Visitors);
        Any("r.pet_policy", f.Pets);
        if (f.OwnerStaying is { } staying)
        {
            clauses.Add($"r.owner_staying = {p.Add(staying, NpgsqlDbType.Text)}");
        }

        if (f.ForGender is { } gender)
        {
            Any("r.for_gender", [gender, SearchValues.ForBoth]);
        }

        if (f.CouplesWelcome == true)
        {
            clauses.Add("r.couples = 'yes'");
        }

        if (f.Availability is { } availability)
        {
            if (availability.MoveIn is { } moveIn)
            {
                clauses.Add($"r.available_from <= {p.Add(moveIn.AddDays(availability.FlexibleDays ?? 0), NpgsqlDbType.Date)}");
            }

            if (availability.LeaseMonths is { } lease)
            {
                // Exception to G-5 (§3.6): an unstated minimum or maximum lease is no constraint.
                var months = p.Add(lease, NpgsqlDbType.Integer);
                clauses.Add($"(r.min_lease_months IS NULL OR r.min_lease_months <= {months}) AND (r.max_lease_months IS NULL OR r.max_lease_months >= {months})");
            }
        }

        if (f.RecentlyConfirmedDays is { } days)
        {
            clauses.Add($"r.availability_confirmed_at >= {p.Add(asOf.AddDays(-days), NpgsqlDbType.TimestampTz)}");
        }

        if (f.RequiredAmenities is { Count: > 0 } amenities)
        {
            clauses.Add($"r.amenity_ids @> {p.Add(amenities.ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Integer)}");
        }

        Any("r.advertiser_type", f.AdvertiserTypes);
        if (f.ContactVerified == true)
        {
            clauses.Add("r.contact_verified");
        }

        if (f.HasPhotos == true)
        {
            clauses.Add("r.photo_count > 0");
        }

        if (f.ViewerId is { } viewer)
        {
            clauses.Add($"NOT EXISTS (SELECT 1 FROM search.user_block b WHERE b.user_id = {p.Add(viewer, NpgsqlDbType.Uuid)} AND b.blocked_advertiser_id = r.advertiser_id)");
        }

        if (f.Keywords is { } keywords)
        {
            foreach (var word in KeywordWords.Split(keywords))
            {
                clauses.Add(Word(word, location.Today, p));
            }
        }

        return string.Join(" AND ", clauses);

        void Any(string column, IReadOnlyList<string>? values)
        {
            if (values is { Count: > 0 })
            {
                clauses.Add($"{column} = ANY({p.Add(values.ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Text)})");
            }
        }

        void Overlaps(string column, IReadOnlyList<string>? values)
        {
            if (values is { Count: > 0 })
            {
                clauses.Add($"{column} && {p.Add(values.ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Text)}");
            }
        }
    }

    /// <summary>
    /// One word of a keyword search: in the title, the name of the town, or the name of an open station within the usual
    /// distance (§3.9). The few towns and stations with that name are read first.
    /// </summary>
    private string Word(string word, DateOnly today, Parameters p)
    {
        string Places(string fits) =>
            $" OR r.area_id = ANY(ARRAY(SELECT n.area_id FROM search.area n WHERE {fits}))"
            + " OR r.listing_id IN (SELECT d.listing_id FROM search.listing_station_distance d"
            + $" WHERE d.station_id = ANY(ARRAY(SELECT n.station_id FROM search.transit_station n WHERE {OpenOn("n", today, p)} AND ({fits})))"
            + $" AND d.distance_m <= {p.Add(options.Location.DefaultStationDistanceMeters, NpgsqlDbType.Integer)})";

        if (!KeywordWords.IsLatin(word))
        {
            var pattern = p.Add("%" + word.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%", NpgsqlDbType.Text);
            return $"(r.search_text_trgm LIKE {pattern}{Places($"n.name_my LIKE {pattern}")})";
        }

        // plainto_tsquery knows no operators, so "-room" is not "without room". A word without a meaning of its own
        // ("the", "for") gives an empty query and narrows nothing.
        var text = p.Add(word, NpgsqlDbType.Text);
        var query = $"plainto_tsquery('english', {text})";
        // <<% (similarity to whole words above pg_trgm.strict_word_similarity_threshold, set per connection from
        // Search:KeywordSimilarity) can use the trigram GIN index; the function form cannot. The looser <% compares with
        // parts of words: "common" would find Commonwealth.
        var typos = word.Length >= KeywordWords.MinLengthForTypos;
        return $"(numnode({query}) = 0 OR r.search_text_en @@ {query}"
            + (typos ? $" OR {text} <<% r.search_text_trgm" : string.Empty)
            + Places($"to_tsvector('english', coalesce(n.name_en, '')) @@ {query}" + (typos ? $" OR {text} <<% lower(n.name_en)" : string.Empty))
            + ")";
    }

    private List<SortKey> SortKeys(string sort, Parameters p, DateTimeOffset asOf, SearchFilter f, ResolvedLocation location)
    {
        const string Epoch = "'1970-01-01T00:00:00Z'::timestamptz";
        return sort switch
        {
            SearchValues.BestMatch => [new(Score(p, asOf, Proximity(f, location, p)), KeyType.Decimal, Descending: true)],
            SearchValues.NearestMrt => [new($"CASE WHEN ns.distance_m IS NOT NULL AND {ShowsPosition} THEN 0 ELSE 1 END", KeyType.Int, false), new($"CASE WHEN {ShowsPosition} THEN COALESCE(ns.distance_m, 0) ELSE 0 END", KeyType.Int, false)],
            SearchValues.NearestPoint => [new($"COALESCE({PointDistance(f, p)}, {int.MaxValue.ToString(CultureInfo.InvariantCulture)})", KeyType.Int, false)],
            SearchValues.PriceAsc => [new("r.price_amount", KeyType.Decimal, false)],
            SearchValues.PriceDesc => [new("r.price_amount", KeyType.Decimal, true)],
            SearchValues.LowestMoveIn => [new("CASE WHEN r.cost_estimate_complete THEN 0 ELSE 1 END", KeyType.Int, false), new("COALESCE(r.est_move_in_total, 0)", KeyType.Decimal, false)],
            SearchValues.Latest => [new("r.listed_at", KeyType.Timestamp, true)],
            SearchValues.RecentlyUpdated => [new("r.updated_at", KeyType.Timestamp, true)],
            SearchValues.EarliestAvailable => [new("r.available_from", KeyType.Date, false)],
            SearchValues.FewestOccupants => [new("CASE WHEN r.current_occupants IS NULL THEN 1 ELSE 0 END", KeyType.Int, false), new("COALESCE(r.current_occupants, 0)::int", KeyType.Int, false)],
            SearchValues.RecentlyConfirmed => [new("CASE WHEN r.availability_confirmed_at IS NULL THEN 1 ELSE 0 END", KeyType.Int, false), new($"COALESCE(r.availability_confirmed_at, {Epoch})", KeyType.Timestamp, true)],
            _ => throw new ArgumentOutOfRangeException(nameof(sort), sort, "Sort not supported by the read model."),
        };
    }

    /// <summary>
    /// Proximity P (SEARCH_RANKING.md §2): <c>1 − distance / maxDistance</c> to the nearest selected station or to a
    /// point/postal-code centre, the best of these, rounded to <c>Search:Location:ProximityStep</c>; a listing matched
    /// only by area scores 0; without station, point or postal input, 0.5. An ad that shows no position always scores 0.5:
    /// the answer contains the score (K-229).
    /// </summary>
    private string Proximity(SearchFilter f, ResolvedLocation location, Parameters p)
    {
        var terms = new List<string>();
        if (f.Location is { } l && (l.Stations is { Count: > 0 } || l.Lines is { Count: > 0 }))
        {
            var max = p.Add((double)(l.MaxDistanceM ?? options.Location.DefaultStationDistanceMeters), NpgsqlDbType.Double);
            terms.Add($"COALESCE(1 - ns.distance_m::double precision / {max}, 0)");
        }

        foreach (var (lat, lng, radius) in Circles(f, location))
        {
            terms.Add($"GREATEST(0, 1 - ST_Distance(r.location, {PointSql(lat, lng, p)}) / {p.Add((double)radius, NpgsqlDbType.Double)})");
        }

        if (terms.Count == 0)
        {
            return "0.5";
        }

        // Rounded to a coarse step: a 4-decimal score would otherwise reveal exact distances (T-31).
        var best = terms.Count == 1 ? terms[0] : "GREATEST(" + string.Join(", ", terms) + ")";
        var step = p.Add(options.Location.ProximityStep, NpgsqlDbType.Double);
        return $"(CASE WHEN {ShowsPosition} THEN round(({best})::numeric / {step}::numeric) * {step}::numeric ELSE 0.5 END)::double precision";
    }

    /// <summary>
    /// Best match v1 (SEARCH_RANKING.md §2) at query time against the fixed <paramref name="asOf"/>. The reserved
    /// soft-preference weight is left out by normalising the sum.
    /// </summary>
    private string Score(Parameters p, DateTimeOffset asOf, string proximity)
    {
        var w = options.Ranking;
        var at = p.Add(asOf, NpgsqlDbType.TimestampTz);
        var half = p.Add(w.FreshnessHalfLifeDays, NpgsqlDbType.Double);
        var stale = p.Add(w.StaleDays, NpgsqlDbType.Double);
        var cap = p.Add(w.StaleFreshnessCap, NpgsqlDbType.Double);
        var wf = p.Add(w.FreshnessWeight, NpgsqlDbType.Double);
        var wc = p.Add(w.CompletenessWeight, NpgsqlDbType.Double);
        var wt = p.Add(w.TrustWeight, NpgsqlDbType.Double);
        var wp = p.Add(w.ProximityWeight, NpgsqlDbType.Double);
        var age = $"GREATEST(0, EXTRACT(EPOCH FROM ({at} - GREATEST(r.listed_at, COALESCE(r.availability_confirmed_at, r.listed_at))))::double precision / 86400.0)";
        var fresh = $"exp(-ln(2) * {age} / {half})";
        var freshness = $"(CASE WHEN {age} > {stale} THEN LEAST({fresh}, {cap}) ELSE {fresh} END)";
        var trust = "((CASE WHEN r.contact_verified THEN 0.5 ELSE 0 END) + (CASE WHEN r.identity_verified THEN 0.5 ELSE 0 END))";
        return $"round((({wf} * {freshness} + {wc} * r.completeness_score + {wt} * {trust} + {wp} * ({proximity})) / NULLIF({wf} + {wc} + {wt} + {wp}, 0))::numeric, 4)";
    }

    /// <summary>Rows strictly after the cursor in (k0, …, kn, listing_id) order, honouring each key's direction.</summary>
    private static string Keyset(List<SortKey> keys, SearchCursor after, Parameters p)
    {
        if (after.Keys.Count != keys.Count)
        {
            throw new FormatException("The cursor does not fit the sort.");
        }

        var values = keys.Select((k, i) => p.Add(Parse(after.Keys[i], k.Type), DbType(k.Type))).ToList();
        var id = p.Add(after.LastId, NpgsqlDbType.Uuid);
        var terms = new List<string>();
        for (var i = 0; i <= keys.Count; i++)
        {
            var equal = Enumerable.Range(0, i).Select(j => $"k{j} = {values[j]}");
            var beyond = i < keys.Count ? $"k{i} {(keys[i].Descending ? "<" : ">")} {values[i]}" : $"listing_id > {id}";
            terms.Add("(" + string.Join(" AND ", equal.Append(beyond)) + ")");
        }

        return "(" + string.Join(" OR ", terms) + ")";
    }

    private static NpgsqlDbType DbType(KeyType type) => type switch
    {
        KeyType.Decimal => NpgsqlDbType.Numeric,
        KeyType.Int => NpgsqlDbType.Integer,
        KeyType.Date => NpgsqlDbType.Date,
        _ => NpgsqlDbType.TimestampTz,
    };

    private static object Parse(string value, KeyType type) => type switch
    {
        KeyType.Decimal => decimal.Parse(value, NumberStyles.Number, CultureInfo.InvariantCulture),
        KeyType.Int => int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture),
        KeyType.Date => DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture),
        KeyType.Timestamp => DateTimeOffset.ParseExact(value, "O", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).ToUniversalTime(),
        _ => throw new FormatException("Unknown key type."),
    };

    private static string Format(NpgsqlDataReader reader, int ordinal, KeyType type) => type switch
    {
        KeyType.Decimal => reader.GetDecimal(ordinal).ToString(CultureInfo.InvariantCulture),
        KeyType.Int => reader.GetInt32(ordinal).ToString(CultureInfo.InvariantCulture),
        KeyType.Date => reader.GetFieldValue<DateOnly>(ordinal).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        KeyType.Timestamp => reader.GetFieldValue<DateTimeOffset>(ordinal).ToString("O", CultureInfo.InvariantCulture),
        _ => throw new InvalidOperationException("Unknown key type."),
    };

    private static SearchItem Read(NpgsqlDataReader r, decimal? score)
    {
        var i = 0;
        return new SearchItem(
            r.GetGuid(i++),
            NullableString(r, i++),
            NullableString(r, i++),
            r.GetString(i++),
            r.GetString(i++),
            r.GetString(i++),
            r.GetFieldValue<string[]>(i++),
            r.GetFieldValue<string[]>(i++),
            r.GetFieldValue<string[]>(i++),
            r.GetFieldValue<string[]>(i++),
            r.GetDecimal(i++),
            r.GetString(i++).Trim(),
            r.GetString(i++),
            r.GetString(i++),
            r.GetString(i++),
            NullableDecimal(r, i++),
            r.GetBoolean(i++),
            r.GetString(i++),
            NullableDecimal(r, i++),
            r.GetString(i++),
            NullableDecimal(r, i++),
            NullableDecimal(r, i++),
            r.GetBoolean(i++),
            NullableShort(r, i++),
            NullableShort(r, i++),
            NullableShort(r, i++),
            r.GetString(i++),
            r.GetString(i++),
            r.GetString(i++),
            r.GetString(i++),
            r.GetString(i++),
            r.GetFieldValue<DateOnly>(i++),
            NullableShort(r, i++),
            NullableShort(r, i++),
            r.GetFieldValue<int[]>(i++),
            r.GetString(i++),
            r.GetBoolean(i++),
            r.GetInt16(i++),
            r.GetFieldValue<DateTimeOffset>(i++),
            r.GetFieldValue<DateTimeOffset>(i++),
            r.IsDBNull(i) ? null : r.GetFieldValue<DateTimeOffset>(i),
            score,
            CoverPhotoId: r.IsDBNull(i + 1) ? null : r.GetGuid(i + 1),
            PhotoIds: r.GetFieldValue<Guid[]>(i + 2),
            DistanceFromPointM: r.IsDBNull(i + 6) ? null : r.GetInt32(i + 6),
            ForGender: r.GetString(i + 3),
            ApproximateLocation: r.IsDBNull(i + 4) ? null : new MapPoint(r.GetDouble(i + 4), r.GetDouble(i + 5)));
    }

    private static string? NullableString(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    private static decimal? NullableDecimal(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDecimal(i);

    private static int? NullableShort(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt16(i);

    private enum KeyType
    {
        Decimal,
        Int,
        Date,
        Timestamp,
    }

    private sealed record SortKey(string Sql, KeyType Type, bool Descending);

    /// <summary>
    /// Alert matching (ADR-0016): for each filter, which of <paramref name="listingIds"/> it returns, in one statement.
    /// The filters are normalised SearchFilters; each runs through the same WHERE builder as search.
    /// </summary>
    internal async Task<IReadOnlyList<(int Index, Guid ListingId)>> MatchAsync(
        IReadOnlyList<(SearchFilter Filter, ResolvedLocation Location)> filters, IReadOnlyCollection<Guid> listingIds, DateTimeOffset asOf, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filters);
        ArgumentNullException.ThrowIfNull(listingIds);
        if (filters.Count == 0 || listingIds.Count == 0)
        {
            return [];
        }

        var p = new Parameters();
        var ids = p.Add(listingIds.ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Uuid);
        var sql = new StringBuilder();
        for (var i = 0; i < filters.Count; i++)
        {
            if (i > 0)
            {
                sql.Append(" UNION ALL ");
            }

            sql.Append("SELECT ").Append(i.ToString(CultureInfo.InvariantCulture))
                .Append(" AS i, r.listing_id FROM search.room_listing_index r WHERE r.listing_id = ANY(").Append(ids).Append(") AND ")
                .Append(Where(filters[i].Filter, asOf, filters[i].Location, p));
            if (filters[i].Filter.ViewerId is { } viewer)
            {
                // An alert is a push to the viewer: an advertiser who blocked them is never announced to them either.
                sql.Append(" AND NOT EXISTS (SELECT 1 FROM search.user_block ab WHERE ab.user_id = r.advertiser_id AND ab.blocked_advertiser_id = ")
                    .Append(p.Add(viewer, NpgsqlDbType.Uuid)).Append(')');
            }
        }

        var matches = new List<(int, Guid)>();
        await using var command = dataSource.Value.CreateCommand(sql.ToString());
        command.Parameters.AddRange(p.ToArray());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            matches.Add((reader.GetInt32(0), reader.GetGuid(1)));
        }

        return matches;
    }

    /// <summary>
    /// Live listings a Room Wanted request's filter returns, newest first (ADR-0016). Leaves out the requester's own
    /// listings and those of advertisers who blocked the requester; the filter's viewer leaves out advertisers the
    /// requester blocked.
    /// </summary>
    internal async Task<IReadOnlyList<(Guid ListingId, Guid AdvertiserId)>> FittingListingsAsync(
        SearchFilter filter, ResolvedLocation location, DateTimeOffset asOf, Guid requester, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var p = new Parameters();
        var where = Where(filter with { ViewerId = requester }, asOf, location, p);
        var owner = p.Add(requester, NpgsqlDbType.Uuid);
        // One row per advertiser (their newest fitting listing) before the limit, so the limit counts advertisers.
        var sql = $"""
            SELECT listing_id, advertiser_id FROM (
                SELECT DISTINCT ON (r.advertiser_id) r.listing_id, r.advertiser_id, r.listed_at FROM search.room_listing_index r
                WHERE {where} AND r.advertiser_id <> {owner}
                  AND NOT EXISTS (SELECT 1 FROM search.user_block ab WHERE ab.user_id = r.advertiser_id AND ab.blocked_advertiser_id = {owner})
                ORDER BY r.advertiser_id, r.listed_at DESC, r.listing_id) a
            ORDER BY listed_at DESC, listing_id LIMIT {p.Add(limit, NpgsqlDbType.Integer)}
            """;
        var listings = new List<(Guid, Guid)>();
        await using var command = dataSource.Value.CreateCommand(sql);
        command.Parameters.AddRange(p.ToArray());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            listings.Add((reader.GetGuid(0), reader.GetGuid(1)));
        }

        return listings;
    }

    /// <summary>Result cards of those of <paramref name="ids"/> that are live (saved rooms), with their nearest station.</summary>
    internal async Task<IReadOnlyDictionary<Guid, SearchItem>> ItemsAsync(IReadOnlyCollection<Guid> ids, DateTimeOffset asOf, DateOnly today, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, SearchItem>();
        }

        var p = new Parameters();
        var sql = $"SELECT {Columns}, NULL::int FROM search.room_listing_index r WHERE r.listing_id = ANY({p.Add(ids.ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Uuid)}) AND r.expires_at > {p.Add(asOf, NpgsqlDbType.TimestampTz)}";
        var items = new List<SearchItem>(ids.Count);
        await using (var command = dataSource.Value.CreateCommand(sql))
        {
            command.Parameters.AddRange(p.ToArray());
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                items.Add(Read(reader, null));
            }
        }

        items = await WithStationsAsync(items, new SearchFilter(), new ResolvedLocation(today), cancellationToken).ConfigureAwait(false);
        return items.ToDictionary(i => i.ListingId);
    }

    public async Task<SearchItem?> FindAsync(Guid listingId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(options.Location.TimeZoneId)).DateTime);
        return (await ItemsAsync([listingId], now, today, cancellationToken).ConfigureAwait(false)).GetValueOrDefault(listingId);
    }

    private sealed class Parameters
    {
        private readonly List<NpgsqlParameter> _list = [];

        public string Add(object value, NpgsqlDbType type)
        {
            var name = "p" + _list.Count.ToString(CultureInfo.InvariantCulture);
            _list.Add(new NpgsqlParameter(name, type) { Value = value });
            return "@" + name;
        }

        public NpgsqlParameter[] ToArray() => [.. _list];
    }
}
