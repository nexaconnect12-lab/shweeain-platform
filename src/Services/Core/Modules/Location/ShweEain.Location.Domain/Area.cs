namespace ShweEain.Location.Domain;

/// <summary>Area levels from broad to narrow. A parent is always broader than its child.</summary>
public enum AreaType
{
    Region = 0,
    PlanningArea = 1,
    District = 2,
}

/// <summary>Master data that staff can change in the admin portal. An import must not silently undo such a change (ADR-0022).</summary>
public interface IPortalEditable
{
    DateTimeOffset? EditedAt { get; }

    void MarkEdited(DateTimeOffset at);

    void ClearEdited();
}

/// <summary>A named area in a hierarchy (region → planning area → district). Boundary polygons come later (optional).</summary>
public sealed class Area : IPortalEditable
{
    private Area()
    {
        Key = string.Empty;
        CountryCode = string.Empty;
        Name = null!;
    }

    public int Id { get; private set; }

    /// <summary>Stable key from the dataset, for example <c>SYN-CENTRAL</c>.</summary>
    public string Key { get; private set; }

    public string CountryCode { get; private set; }

    public int? ParentId { get; private set; }

    public AreaType Type { get; private set; }

    public LocalizedName Name { get; private set; }

    /// <summary>When staff last changed this record in the admin portal; <c>null</c> while it is as imported (ADR-0022).</summary>
    public DateTimeOffset? EditedAt { get; private set; }

    public void MarkEdited(DateTimeOffset at) => EditedAt = at;

    public void ClearEdited() => EditedAt = null;

    public static Area Create(string key, string countryCode, AreaType type, LocalizedName name, Area? parent)
    {
        var area = new Area { Key = LocationCodes.ExternalKey(key), CountryCode = LocationCodes.CountryCode(countryCode) };
        area.Update(type, name, parent);
        return area;
    }

    /// <summary>Applies new values. Returns <c>true</c> if anything changed.</summary>
    public bool Update(AreaType type, LocalizedName name, Area? parent)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!Enum.IsDefined(type))
        {
            throw new LocationDomainException("location.area_type_invalid", "Unknown area type.");
        }

        if (parent is not null)
        {
            if (parent.CountryCode != CountryCode)
            {
                throw new LocationDomainException("location.area_parent_invalid", "A parent area must be in the same country.");
            }

            if (parent.Type >= type || ReferenceEquals(parent, this))
            {
                throw new LocationDomainException("location.area_parent_invalid", "A parent area must be broader than its child.");
            }
        }
        else if (type != AreaType.Region)
        {
            throw new LocationDomainException("location.area_parent_required", "Only regions can be top-level areas.");
        }

        // Callers load the whole hierarchy (EF fixes up Parent), so the navigation is the source of truth; EF derives
        // ParentId from it on save.
        var sameParent = ReferenceEquals(Parent, parent);
        var changed = Type != type || !Equals(Name, name) || !sameParent;
        Type = type;
        Name = name;
        Parent = parent;
        return changed;
    }

    /// <summary>Parent navigation; EF Core sets <see cref="ParentId"/> from it on save.</summary>
    public Area? Parent { get; private set; }
}
