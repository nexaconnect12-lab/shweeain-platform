using ShweEain.Search.Application;

namespace ShweEain.Search.Bench;

/// <summary>
/// A reproducible synthetic city (same seed, same data): areas on a grid, MRT lines with interchanges where lines meet,
/// postal points near stations and listings clustered around stations with 10–30 % unknown values per attribute.
/// Every name and value is invented (CLAUDE.md §4: no real listings or personal data).
/// </summary>
internal sealed class BenchDataset
{
    public const string Country = "SG";
    private const double MinLat = 1.24, MaxLat = 1.46, MinLon = 103.62, MaxLon = 104.00;
    private const double MetersPerDegree = 111_320;
    private static readonly string[] Colours = ["#D42E12", "#009645", "#9900AA", "#FA9E0D", "#005EC4", "#9D5B25", "#748477", "#E4007C"];
    private static readonly string[] Adjectives = ["Bright", "Cosy", "Quiet", "Spacious", "Clean", "Modern", "Airy", "Friendly"];
    private static readonly string[] Rooms = ["common room", "master room", "studio", "room", "bed space", "shared room"];

    public List<AreaContract> Areas { get; } = [];
    public List<TransitLineContract> Lines { get; } = [];
    public List<TransitStationContract> Stations { get; } = [];
    public List<PostalPointContract> PostalPoints { get; } = [];

    public static BenchDataset CreateLocation(int seed, int lineCount = 8, int stationsPerLine = 24, int postalPoints = 4000)
    {
        var random = new Random(seed);
        var data = new BenchDataset();
        for (var r = 0; r < 5; r++)
        {
            data.Areas.Add(new AreaContract(r + 1, $"BENCH-REGION-{r + 1}", "region", null, new NameContract($"Bench Region {r + 1}", null)));
        }

        for (var i = 0; i < 25; i++)
        {
            data.Areas.Add(new AreaContract(101 + i, $"BENCH-PA-{i + 1}", "planning_area", 1 + (i % 5), new NameContract($"Bench Planning Area {i + 1}", null)));
        }

        var stations = new List<(int Id, double Lat, double Lon, List<StationLineContract> Lines)>();
        for (var l = 0; l < lineCount; l++)
        {
            var code = $"B{(char)('A' + l)}L"; // letters only (2–4), like real line codes
            data.Lines.Add(new TransitLineContract(l + 1, code, l < 6 ? "mrt" : "lrt", Colours[l % Colours.Length], new NameContract($"Bench Line {l + 1}", null), l + 1));
            var (lat0, lon0) = (Lerp(random, MinLat, MaxLat), Lerp(random, MinLon, MaxLon));
            var (lat1, lon1) = (Lerp(random, MinLat, MaxLat), Lerp(random, MinLon, MaxLon));
            for (var s = 0; s < stationsPerLine; s++)
            {
                var t = s / (double)(stationsPerLine - 1);
                var lat = lat0 + ((lat1 - lat0) * t) + ((random.NextDouble() - 0.5) * 0.004);
                var lon = lon0 + ((lon1 - lon0) * t) + ((random.NextDouble() - 0.5) * 0.004);
                var membership = new StationLineContract(code, $"{code[..2]}{s + 1}", s + 1);
                var near = stations.FirstOrDefault(x => Meters(x.Lat, x.Lon, lat, lon) < 400 && x.Lines.All(m => m.LineCode != code));
                if (near.Lines is not null)
                {
                    near.Lines.Add(membership); // interchange
                    continue;
                }

                stations.Add((stations.Count + 1, lat, lon, [membership]));
            }
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (id, lat, lon, lines) in stations)
        {
            var opened = random.NextDouble() < 0.03 ? new DateOnly(2031, 1, 1) : new DateOnly(2000, 1, 1);
            data.Stations.Add(new TransitStationContract(id, $"BENCH-STN-{id}", new NameContract(StationName(random, names), null), new GeoContract(lat, lon), opened, null, lines));
        }

        for (var p = 0; p < postalPoints; p++)
        {
            var station = data.Stations[random.Next(data.Stations.Count)];
            var (lat, lon) = Offset(random, station.Point.Latitude, station.Point.Longitude, 1200);
            data.PostalPoints.Add(new PostalPointContract((800000 + p).ToString(System.Globalization.CultureInfo.InvariantCulture), new GeoContract(lat, lon), AreaOf(lat, lon)));
        }

        return data;
    }

    private static readonly string[] Syllables = ["ta", "ma", "ka", "lo", "ren", "bu", "ki", "sem", "pa", "ng", "jo", "wa", "li", "dan", "har", "tem", "bo", "su", "rin", "gu"];
    private static readonly string[] Suffixes = ["", "", " Park", " Central", " Hill", " East", " West", " Point"];

    /// <summary>A distinct, pronounceable station name, so autocomplete prefixes match a few stations rather than all.</summary>
    private static string StationName(Random random, HashSet<string> taken)
    {
        while (true)
        {
            var word = string.Concat(Enumerable.Range(0, random.Next(2, 4)).Select(_ => Syllables[random.Next(Syllables.Length)]));
            var name = char.ToUpperInvariant(word[0]) + word[1..] + Suffixes[random.Next(Suffixes.Length)];
            if (taken.Add(name))
            {
                return name;
            }
        }
    }

    /// <summary>
    /// Fields owned by Profile and Media, which the projection leaves unknown / false / 0 until those contexts exist: the
    /// benchmark sets realistic mixes so ranking and their filters see real selectivity (search review H7).
    /// </summary>
    public static ListingIndexDocument WithProfile(ListingSnapshotContract snapshot, ListingIndexDocument document, int seed, int index)
    {
        ArgumentNullException.ThrowIfNull(document);
        var random = new Random(HashCode.Combine(seed, index, 7));
        var photos = random.NextDouble() < 0.15 ? 0 : random.Next(1, 13);
        var roll = random.NextDouble();
        // Their own stream, so the other fields of a seed stay as they were before these two existed.
        var details = new Random(HashCode.Combine(seed, index, 11));
        var (gender, couples) = (details.NextDouble(), details.NextDouble());
        return document with
        {
            ForGender = gender < 0.4 ? "unknown" : gender < 0.6 ? "male" : gender < 0.8 ? "female" : "both",
            Couples = couples < 0.6 ? "unknown" : couples < 0.8 ? "yes" : "no",
            AdvertiserType = roll < 0.45 ? "owner" : roll < 0.75 ? "authorised_tenant" : roll < 0.95 ? "agent" : "unknown",
            ContactVerified = random.NextDouble() < 0.6,
            IdentityVerified = random.NextDouble() < 0.25,
            PhotoCount = photos,
            CompletenessScore = ListingIndexProjection.Completeness(snapshot, photos),
        };
    }

    /// <summary>Listing <paramref name="index"/> of the dataset; each listing has its own random stream, so batches can run in any order.</summary>
    public ListingSnapshotContract Listing(int seed, int index, DateTimeOffset now)
    {
        var random = new Random(HashCode.Combine(seed, index));
        double lat, lon;
        string postal;
        if (random.NextDouble() < 0.08)
        {
            (lat, lon) = (Lerp(random, MinLat, MaxLat), Lerp(random, MinLon, MaxLon));
            postal = PostalPoints[random.Next(PostalPoints.Count)].PostalCode;
        }
        else
        {
            var point = PostalPoints[random.Next(PostalPoints.Count)];
            (lat, lon) = Offset(random, point.Point.Latitude, point.Point.Longitude, 150);
            postal = point.PostalCode;
        }

        T Pick<T>(params T[] values) => values[random.Next(values.Length)];
        bool Unknown(double rate) => random.NextDouble() < rate;
        var propertyType = Pick("hdb", "hdb", "hdb", "condo", "condo", "apartment", "landed", "other");
        var arrangement = Pick("whole_room", "whole_room", "whole_room", "shared_room", "bed_space", "entire_property");
        var roomCount = arrangement == "entire_property" ? random.Next(2, 5) : 1;
        var rooms = Enumerable.Range(0, roomCount).Select(_ => new RoomContract(
            Id(random), Pick("master", "common", "common", "junior", "studio"), Pick("attached", "shared", "unknown"),
            Pick("single", "super_single", "queen", "king", "bunk", "unknown"), Pick("full", "partial", "none", "unknown"),
            Unknown(0.2) ? null : random.Next(1, 4))).ToList();
        var basis = arrangement switch { "entire_property" => "per_property", "bed_space" => "per_bed", "shared_room" => Pick("per_person", "per_room"), _ => "per_room" };
        var typeFactor = propertyType switch { "condo" => 1.4, "landed" => 1.3, "apartment" => 1.2, _ => 1.0 };
        var price = Math.Round((decimal)((basis == "per_property" ? random.Next(2500, 7000) : random.Next(350, 2000)) * typeFactor) / 10m) * 10m;
        var deposit = Unknown(0.2) ? "unknown" : Pick("required", "required", "none");
        var agentFee = Unknown(0.25) ? "unknown" : Pick("none", "none", "required");
        var utilities = Unknown(0.2) ? "unknown" : Pick("included", "separate");
        var published = now.AddHours(-random.Next(1, 28 * 24)); // up to the 30-day lifetime, so freshness and stale ages vary
        var maxOccupancy = Unknown(0.15) ? (int?)null : random.Next(1, 7);
        var current = Unknown(0.25) ? (int?)null : random.Next(0, 6);
        var station = Stations[random.Next(Stations.Count)];
        var title = $"{Pick(Adjectives)} {Pick(Rooms)} near {station.Name.En}";
        var amenities = Enumerable.Range(1, 20).Where(_ => random.NextDouble() < 0.3).ToArray();
        return new ListingSnapshotContract(
            Id(random), Id(random), Id(random), Country, "active", new PointContract(lat, lon), postal,
            propertyType, propertyType == "hdb" ? Pick("3_room", "4_room", "5_room") : "not_applicable", Unknown(0.3) ? null : random.Next(25, 140),
            Unknown(0.15) ? "unknown" : Pick("yes", "no"), Unknown(0.25) ? null : random.Next(0, 5), arrangement, rooms,
            new PriceContract(price, "SGD", basis, "monthly"),
            deposit, deposit == "required" ? price : null, null, agentFee, agentFee == "required" ? Math.Round(price / 2) : null,
            utilities, utilities == "separate" ? random.Next(40, 150) : null,
            maxOccupancy, current, Unknown(0.2) ? null : random.Next(1, 3), DateOnly.FromDateTime(now.AddDays(random.Next(-10, 60)).UtcDateTime),
            Unknown(0.2) ? null : Pick(1, 3, 6, 12), null,
            Unknown(0.2) ? "unknown" : Pick("full", "light", "none"), Unknown(0.15) ? "unknown" : Pick("allowed", "restricted", "not_allowed"),
            Unknown(0.2) ? "unknown" : Pick("allowed", "restricted", "not_allowed"), Unknown(0.3) ? "unknown" : Pick("allowed", "not_allowed"),
            amenities, null, title, published, published.AddDays(30), null, 0,
            Unknown(0.3) ? null : published.AddDays(random.Next(0, 5)), published);
    }

    /// <summary>A random (version 4 layout) ID from the seeded stream, so the same seed gives the same IDs.</summary>
    private static Guid Id(Random random)
    {
        Span<byte> bytes = stackalloc byte[16];
        random.NextBytes(bytes);
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }

    private static int AreaOf(double lat, double lon)
    {
        var row = Math.Clamp((int)((lat - MinLat) / (MaxLat - MinLat) * 5), 0, 4);
        var col = Math.Clamp((int)((lon - MinLon) / (MaxLon - MinLon) * 5), 0, 4);
        return 101 + (row * 5) + col;
    }

    private static double Lerp(Random random, double min, double max) => min + (random.NextDouble() * (max - min));

    /// <summary>A point at an exponentially distributed distance (mean <paramref name="meanMeters"/>) in a random direction.</summary>
    private static (double Lat, double Lon) Offset(Random random, double lat, double lon, double meanMeters)
    {
        var distance = Math.Min(-Math.Log(1 - random.NextDouble()) * meanMeters, meanMeters * 4);
        var bearing = random.NextDouble() * 2 * Math.PI;
        var dLat = distance * Math.Cos(bearing) / MetersPerDegree;
        var dLon = distance * Math.Sin(bearing) / (MetersPerDegree * Math.Cos(lat * Math.PI / 180));
        return (Math.Clamp(lat + dLat, MinLat, MaxLat), Math.Clamp(lon + dLon, MinLon, MaxLon));
    }

    private static double Meters(double lat0, double lon0, double lat1, double lon1)
    {
        var dLat = (lat1 - lat0) * MetersPerDegree;
        var dLon = (lon1 - lon0) * MetersPerDegree * Math.Cos(lat0 * Math.PI / 180);
        return Math.Sqrt((dLat * dLat) + (dLon * dLon));
    }
}
