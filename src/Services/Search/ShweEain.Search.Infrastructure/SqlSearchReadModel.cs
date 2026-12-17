using System.Globalization;
using System.Text;
using Npgsql;
using NpgsqlTypes;
using ShweEain.Search.Application;

namespace ShweEain.Search.Infrastructure;

/// <summary>
/// SQL over <c>search.room_listing_index</c> implementing SEARCH_FILTER_SPECIFICATION.md §3 (non-location filters),
/// §5 (sorts) and §6 (keyset pagination). All values are parameters; only fixed fragments are concatenated.
/// Every sort ends with <c>listing_id</c> (G-10); nullable sort values sort through a 0/1 "missing" key first.
/// </summary>
internal sealed class SqlSearchReadModel(SearchDataSource dataSource, SearchOptions options) : ISearchReadModel
{
    private const string Columns = """
        r.listing_id, r.title_my, r.title_en, r.property_type, r.flat_type, r.arrangement, r.room_types,
        r.bathroom_types, r.furnishings, r.bed_types, r.price_amount, r.currency, r.price_basis, r.price_period,
        r.deposit_status, r.deposit_amount, r.deposit_amount_derived, r.agent_fee_status, r.agent_fee_amount,
        r.utilities_status, r.est_monthly_total, r.est_move_in_total, r.cost_estimate_complete, r.max_occupancy,
        r.current_occupants, r.available_spaces, r.owner_staying, r.cooking_policy, r.smoking_policy,
        r.visitor_policy, r.pet_policy, r.available_from, r.min_lease_months, r.max_lease_months, r.amenity_ids,
        r.advertiser_type, r.contact_verified, r.photo_count, r.listed_at, r.updated_at, r.availability_confirmed_at
        """;

    private const int ColumnCount = 41;

    public async Task<ReadModelPage> QueryAsync(ReadModelQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var parameters = new Parameters();
        var where = Where(query.Filter, query.AsOf, parameters);
        var keys = SortKeys(query.Sort, parameters, query.AsOf);
        var sql = new StringBuilder();
        sql.Append("SELECT * FROM (SELECT ").Append(Columns);
        for (var i = 0; i < keys.Count; i++)
        {
            sql.Append(", ").Append(keys[i].Sql).Append(" AS k").Append(i);
        }

        sql.Append(" FROM search.room_listing_index r WHERE ").Append(where).Append(") q");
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

        await using var command = dataSource.Value.CreateCommand(sql.ToString());
        command.Parameters.AddRange(parameters.ToArray());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var items = new List<SearchItem>(query.Limit + 1);
        var lastKeys = new List<string>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (items.Count == query.Limit)
            {
                return new ReadModelPage(items, lastKeys, items[^1].ListingId, HasMore: true);
            }

            decimal? score = query.Sort == SearchValues.BestMatch ? reader.GetDecimal(ColumnCount) : null;
            items.Add(Read(reader, score));
            lastKeys = [.. keys.Select((k, i) => Format(reader, ColumnCount + i, k.Type))];
        }

        return new ReadModelPage(items, null, null, HasMore: false);
    }

    public async Task<long> CountAsync(SearchFilter filter, DateTimeOffset asOf, CancellationToken cancellationToken)
    {
        var parameters = new Parameters();
        var where = Where(filter, asOf, parameters);
        await using var command = dataSource.Value.CreateCommand("SELECT count(*) FROM search.room_listing_index r WHERE " + where);
        command.Parameters.AddRange(parameters.ToArray());
        return (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
    }

    private static string Where(SearchFilter f, DateTimeOffset asOf, Parameters p)
    {
        var clauses = new List<string>
        {
            $"r.country_code = {p.Add(f.Country!, NpgsqlDbType.Char)}",
            $"r.expires_at > {p.Add(asOf, NpgsqlDbType.TimestampTz)}",
        };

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

        if (f.Keywords is { } keywords)
        {
            var text = p.Add(keywords, NpgsqlDbType.Text);
            var lower = p.Add(keywords.ToLowerInvariant(), NpgsqlDbType.Text);
            // <% (word similarity above pg_trgm.word_similarity_threshold, set per connection from
            // Search:KeywordSimilarity) can use the trigram GIN index; the function form cannot.
            clauses.Add($"(r.search_text_en @@ websearch_to_tsquery('english', {text}) OR {lower} <% r.search_text_trgm)");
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

    private List<SortKey> SortKeys(string sort, Parameters p, DateTimeOffset asOf)
    {
        const string Epoch = "'1970-01-01T00:00:00Z'::timestamptz";
        return sort switch
        {
            SearchValues.BestMatch => [new(Score(p, asOf), KeyType.Decimal, Descending: true)],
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
    /// Best match v1 (SEARCH_RANKING.md §2) at query time against the fixed <paramref name="asOf"/>. Without location
    /// input, proximity is neutral (0.5); the reserved soft-preference weight is left out by normalising the sum.
    /// </summary>
    private string Score(Parameters p, DateTimeOffset asOf)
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
        return $"round((({wf} * {freshness} + {wc} * r.completeness_score + {wt} * {trust} + {wp} * 0.5) / NULLIF({wf} + {wc} + {wt} + {wp}, 0))::numeric, 4)";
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
            score);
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
