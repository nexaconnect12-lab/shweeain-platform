using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Reference.Application;
using ShweEain.Reference.Domain;
using ShweEain.Reference.Infrastructure.Persistence;

namespace ShweEain.Reference.Infrastructure;

/// <summary>
/// Applies a <see cref="ReferenceDataset"/> in one transaction, matching records by key. Same rules as the location
/// import: same version and checksum = no-op; same version with other content, or an older version, is rejected; any
/// error aborts the whole import; records absent from the file are kept. Approved rules with the same scope must not
/// overlap in time, so the rule in force is never ambiguous.
/// </summary>
internal sealed class ReferenceDatasetImporter(ReferenceDbContext db, ReferenceCache cache, TimeProvider clock) : IReferenceDatasetImporter
{
    internal const long AdvisoryLockKey = 0x5348_5745_5245_4631; // "SHWEREF1"

    /// <summary>Import-run name of single changes made in the admin portal; no file may use it.</summary>
    internal const string PortalDataset = "admin-portal";

    public async Task<ReferenceImportResult> ImportAsync(ReferenceDataset dataset, string checksum, bool overwriteEdits, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        ValidateHeader(dataset, checksum);

        var strategy = db.Database.CreateExecutionStrategy();
        var result = await strategy.ExecuteAsync(async ct =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({AdvisoryLockKey})", ct).ConfigureAwait(false);

            var previous = await db.ImportRuns.AsNoTracking()
                .Where(r => r.Dataset == dataset.Dataset)
                .OrderByDescending(r => r.Version)
                .ToListAsync(ct).ConfigureAwait(false);

            if (previous.FirstOrDefault(r => r.Version == dataset.Version) is { } same)
            {
                return same.Checksum == checksum
                    ? new ReferenceImportResult(ReferenceImportStatus.AlreadyApplied, dataset.Dataset, dataset.Version, checksum,
                        ReferenceImportCounts.None, ReferenceImportCounts.None, ReferenceImportCounts.None, ReferenceImportCounts.None)
                    : throw new ReferenceDatasetValidationException([$"Version {dataset.Version} of '{dataset.Dataset}' was already applied with different content. Increase the version."]);
            }

            if (previous.Count > 0 && previous[0].Version > dataset.Version)
            {
                throw new ReferenceDatasetValidationException([$"Version {previous[0].Version} of '{dataset.Dataset}' is already applied; version {dataset.Version} is older."]);
            }

            var run = new Run(db, overwriteEdits);
            await run.LoadAsync(ct).ConfigureAwait(false);
            var applied = run.Apply(dataset, checksum);

            db.ImportRuns.Add(new ReferenceImportRun
            {
                Dataset = dataset.Dataset,
                Version = dataset.Version,
                Checksum = checksum,
                Synthetic = dataset.Synthetic,
                Source = dataset.Source,
                Summary = JsonSerializer.Serialize(new { applied.AmenityCategories, applied.Amenities, applied.RegulatoryRules, applied.LifestyleOptions }),
                AppliedAt = clock.GetUtcNow(),
            });

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return applied;
        }, cancellationToken).ConfigureAwait(false);

        cache.Invalidate();
        return result;
    }

    private static void ValidateHeader(ReferenceDataset dataset, string checksum)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(dataset.Dataset) || dataset.Dataset.Length > 80)
        {
            errors.Add("dataset: a name of up to 80 characters is required.");
        }

        if (dataset.Dataset == PortalDataset)
        {
            errors.Add($"dataset: '{PortalDataset}' is reserved.");
        }

        if (dataset.Version < 1)
        {
            errors.Add("version: must be 1 or more.");
        }

        if (!dataset.Synthetic && string.IsNullOrWhiteSpace(dataset.Source))
        {
            errors.Add("source: non-synthetic data must name its source.");
        }

        if (checksum is not { Length: 64 } || !checksum.All(c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f'))
        {
            errors.Add("checksum: expected a lower-case SHA-256 hex string.");
        }

        if (errors.Count > 0)
        {
            throw new ReferenceDatasetValidationException(errors);
        }
    }

    private sealed class Run(ReferenceDbContext db, bool overwriteEdits)
    {
        private readonly List<string> _errors = [];
        private Dictionary<string, AmenityCategory> _categories = [];
        private Dictionary<string, Amenity> _amenities = [];
        private Dictionary<string, RegulatoryRule> _rules = [];
        private Dictionary<string, LifestyleOption> _lifestyle = [];

        public async Task LoadAsync(CancellationToken ct)
        {
            _categories = await db.AmenityCategories.ToDictionaryAsync(c => c.Key, ct).ConfigureAwait(false);
            _amenities = await db.Amenities.ToDictionaryAsync(a => a.Key, ct).ConfigureAwait(false);
            _rules = await db.RegulatoryRules.ToDictionaryAsync(r => r.Key, ct).ConfigureAwait(false);
            _lifestyle = await db.LifestyleOptions.ToDictionaryAsync(o => o.Key, ct).ConfigureAwait(false);
        }

        public ReferenceImportResult Apply(ReferenceDataset dataset, string checksum)
        {
            var categories = ApplyAll(dataset.AmenityCategories, "amenityCategories", ApplyCategory);
            var amenities = ApplyAll(dataset.Amenities, "amenities", ApplyAmenity);
            var rules = ApplyAll(dataset.RegulatoryRules, "regulatoryRules", ApplyRule);
            var lifestyle = ApplyAll(dataset.LifestyleOptions, "lifestyleOptions", ApplyLifestyle);

            Duplicates("amenityCategories", dataset.AmenityCategories.Select(c => c.Key?.Trim()));
            Duplicates("amenities", dataset.Amenities.Select(a => a.Key?.Trim()));
            Duplicates("regulatoryRules", dataset.RegulatoryRules.Select(r => r.Key?.Trim().ToUpperInvariant()));
            Duplicates("lifestyleOptions", dataset.LifestyleOptions.Select(o => o.Key?.Trim()));
            CheckApprovedRulesDoNotOverlap();

            if (_errors.Count > 0)
            {
                throw new ReferenceDatasetValidationException(_errors);
            }

            return new ReferenceImportResult(ReferenceImportStatus.Applied, dataset.Dataset, dataset.Version, checksum, categories, amenities, rules, lifestyle);
        }

        private ReferenceImportCounts ApplyAll<T>(IReadOnlyList<T> records, string path, Func<T, Change> apply)
        {
            int added = 0, updated = 0, unchanged = 0;
            for (var i = 0; i < records.Count; i++)
            {
                try
                {
                    switch (apply(records[i]))
                    {
                        case Change.Added: added++; break;
                        case Change.Updated: updated++; break;
                        default: unchanged++; break;
                    }
                }
                catch (ReferenceDomainException ex)
                {
                    _errors.Add($"{path}[{i}]: {ex.Code}: {ex.Message}");
                }
                catch (RecordException ex)
                {
                    _errors.Add($"{path}[{i}]: {ex.Message}");
                }
            }

            return new ReferenceImportCounts(added, updated, unchanged);
        }

        private Change ApplyCategory(AmenityCategoryRecord r)
        {
            var key = ReferenceCodes.Key(r.Key);
            var name = ReferenceName.Create(r.Name?.En, r.Name?.My);
            if (_categories.TryGetValue(key, out var existing))
            {
                return existing.Update(name, r.SortOrder) ? Change.Updated : Change.Unchanged;
            }

            var category = AmenityCategory.Create(key, name, r.SortOrder);
            _categories[key] = category;
            db.AmenityCategories.Add(category);
            return Change.Added;
        }

        private Change ApplyAmenity(AmenityRecord r)
        {
            var key = ReferenceCodes.Key(r.Key);
            var categoryKey = ReferenceCodes.Key(r.CategoryKey);
            if (!_categories.TryGetValue(categoryKey, out var category))
            {
                throw new RecordException($"category '{categoryKey}' not found.");
            }

            var name = ReferenceName.Create(r.Name?.En, r.Name?.My);
            if (_amenities.TryGetValue(key, out var existing))
            {
                var change = existing.Update(category, name, r.IconKey, r.IsActive, r.SortOrder) ? Change.Updated : Change.Unchanged;
                CheckEdited(existing, change);
                return change;
            }

            var amenity = Amenity.Create(key, category, name, r.IconKey, r.IsActive, r.SortOrder);
            _amenities[key] = amenity;
            db.Amenities.Add(amenity);
            return Change.Added;
        }

        /// <summary>A record changed in the portal is only overwritten on request; when the file now says the same, it counts as imported again.</summary>
        private void CheckEdited(Amenity record, Change change)
        {
            if (record.EditedAt is not { } at)
            {
                return;
            }

            if (change == Change.Updated && !overwriteEdits)
            {
                _errors.Add($"amenities: '{record.Key}' was changed in the admin portal on {at:yyyy-MM-dd} and this file would undo that. Update the file, or import with --overwrite-edits.");
                return;
            }

            record.ClearEdited();
        }

        private Change ApplyLifestyle(LifestyleOptionRecord r)
        {
            var key = ReferenceCodes.Key(r.Key);
            var name = ReferenceName.Create(r.Name?.En, r.Name?.My);
            if (_lifestyle.TryGetValue(key, out var existing))
            {
                return existing.Update(name, r.IsActive, r.SortOrder) ? Change.Updated : Change.Unchanged;
            }

            var option = LifestyleOption.Create(key, name, r.IsActive, r.SortOrder);
            _lifestyle[key] = option;
            db.LifestyleOptions.Add(option);
            return Change.Added;
        }

        private Change ApplyRule(RegulatoryRuleRecord r)
        {
            var key = ReferenceCodes.RuleKey(r.Key);
            if (!EnumText.TryParse<RuleKind>(r.Kind, out var kind))
            {
                throw new RecordException($"kind '{r.Kind}' is not one of max_occupancy, min_lease_months.");
            }

            if (!EnumText.TryParse<LegalReviewStatus>(r.ReviewStatus, out var status))
            {
                throw new RecordException($"reviewStatus '{r.ReviewStatus}' is not one of pending, approved, rejected.");
            }

            var definition = new RuleDefinition(kind, r.PropertyType, r.FlatType, r.MinFloorAreaSqm, r.Value, r.EffectiveFrom, r.EffectiveTo, r.SourceUrl, r.ReviewedOn, status);
            if (_rules.TryGetValue(key, out var existing))
            {
                if (existing.CountryCode != ReferenceCodes.CountryCode(r.CountryCode))
                {
                    throw new RecordException("a rule's country cannot change; retire it and add a new key.");
                }

                return existing.Update(definition) ? Change.Updated : Change.Unchanged;
            }

            var rule = RegulatoryRule.Create(key, r.CountryCode, definition);
            _rules[key] = rule;
            db.RegulatoryRules.Add(rule);
            return Change.Added;
        }

        private void CheckApprovedRulesDoNotOverlap()
        {
            var approved = _rules.Values.Where(r => r.ReviewStatus == LegalReviewStatus.Approved).OrderBy(r => r.Key, StringComparer.Ordinal).ToList();
            for (var i = 0; i < approved.Count; i++)
            {
                for (var j = i + 1; j < approved.Count; j++)
                {
                    if (approved[i].HasSameScope(approved[j]) && approved[i].OverlapsInTime(approved[j]))
                    {
                        _errors.Add($"regulatoryRules: approved rules {approved[i].Key} and {approved[j].Key} have the same scope and overlap in time.");
                    }
                }
            }
        }

        private void Duplicates(string path, IEnumerable<string?> keys)
        {
            foreach (var key in keys.GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key))
            {
                _errors.Add($"{path}: '{key}' appears more than once.");
            }
        }
    }

    private enum Change
    {
        Added,
        Updated,
        Unchanged,
    }

    private sealed class RecordException(string message) : Exception(message);
}

/// <summary>Reads a reference dataset JSON file. Unknown and missing fields are rejected.</summary>
public static class ReferenceDatasetFile
{
    public const int MaxFileBytes = 5 * 1024 * 1024;

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        AllowTrailingCommas = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
    };

    public static async Task<(ReferenceDataset Dataset, string Checksum)> ReadAsync(string path, CancellationToken cancellationToken)
    {
        if (new FileInfo(path).Length > MaxFileBytes)
        {
            throw new ReferenceDatasetValidationException([$"The file is larger than {MaxFileBytes / (1024 * 1024)} MiB."]);
        }

        var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        return Parse(bytes);
    }

    public static (ReferenceDataset Dataset, string Checksum) Parse(byte[] utf8Json)
    {
        ArgumentNullException.ThrowIfNull(utf8Json);
        ReferenceDataset? dataset;
        try
        {
            dataset = JsonSerializer.Deserialize<ReferenceDataset>(utf8Json, Options);
        }
        catch (JsonException ex)
        {
            throw new ReferenceDatasetValidationException([$"Invalid JSON at {ex.Path ?? "$"}: {ex.Message}"]);
        }

        return dataset is null
            ? throw new ReferenceDatasetValidationException(["The file is empty."])
            : (dataset, Convert.ToHexStringLower(SHA256.HashData(utf8Json)));
    }
}
