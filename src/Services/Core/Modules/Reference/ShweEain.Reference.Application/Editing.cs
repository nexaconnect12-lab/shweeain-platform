namespace ShweEain.Reference.Application;

/// <summary>What staff can change about an amenity in the admin portal (ADR-0022). Its key and icon stay fixed.</summary>
public sealed record AmenityEdit(string CategoryKey, ReferenceNameDto Name, bool IsActive, int SortOrder);

public sealed record EditableAmenity(int Id, string Key, string CategoryKey, ReferenceNameDto Name, bool IsActive, int SortOrder, DateTimeOffset? EditedAt, long Revision);

public sealed record AmenityCategoryName(string Key, ReferenceNameDto Name);

public sealed record EditableAmenities(IReadOnlyList<AmenityCategoryName> Categories, IReadOnlyList<EditableAmenity> Amenities);

/// <summary>What an edit did. <c>Summary</c> lists each changed value (for the audit log) and is null when nothing changed.</summary>
public sealed record AmenityChange(int Id, string Key, string? Summary);

/// <summary>
/// Changes one amenity. Amenities are hidden, never deleted: existing ads may still name them. Failures are
/// <c>ReferenceDomainException</c>: <c>reference.not_found</c>, <c>reference.changed</c> or a rule.
/// </summary>
public interface IAmenityEditor
{
    Task<EditableAmenities> GetAsync(CancellationToken cancellationToken);

    Task<AmenityChange> CreateAsync(Guid editorId, string key, AmenityEdit edit, CancellationToken cancellationToken);

    Task<AmenityChange> UpdateAsync(Guid editorId, int id, long revision, AmenityEdit edit, CancellationToken cancellationToken);
}
