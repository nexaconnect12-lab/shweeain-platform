namespace ShweEain.Wanted.Domain;

// The values a request uses to describe what it looks for. They are the search filter's values
// (SEARCH_FILTER_SPECIFICATION.md §3), which are also the Listing context's snake_case wire values; an integration test
// keeps both lists equal. Wanted has its own copy because modules do not share domain types (BOUNDED_CONTEXTS.md §4).

/// <summary>A Wanted rule was broken. <see cref="Code"/> is the stable problem code (API_DESIGN.md §5).</summary>
public sealed class WantedDomainException : Exception
{
    public WantedDomainException(string code, string message)
        : base(message) => Code = code;

    public WantedDomainException(string code, string message, Exception innerException)
        : base(message, innerException) => Code = code;

    public string Code { get; }
}

/// <summary>What an ad is for (FR-WNT-01, FR-RMT-01).</summary>
public enum WantedKind
{
    /// <summary>A person or a group looking for a room (Room Wanted).</summary>
    RoomWanted = 0,

    /// <summary>A person looking for roommates to share a home with.</summary>
    RoommateWanted = 1,

    /// <summary>An existing tenant looking for people to fill a room of their home; it points to their live listing.</summary>
    ExistingTenantSeeking = 2,

    /// <summary>A group (2 or more people) looking for a home together.</summary>
    GroupSeeking = 3,
}

/// <summary>Lifecycle of a Wanted ad (the Listing lifecycle, simplified: no drafts, "found" instead of "rented").</summary>
public enum WantedState
{
    PendingReview = 0,
    Active = 1,
    Paused = 2,
    Found = 3,
    Expired = 4,
    Archived = 5,
    Rejected = 6,
}

/// <summary>Why an ad waits for a moderator.</summary>
public enum WantedReviewReason
{
    ContactDetailsInText = 0,
    LinkInText = 1,
    UnitNumberInText = 2,

    /// <summary><c>Wanted:ReviewMode</c> is <c>All</c>.</summary>
    ReviewAll = 3,

    /// <summary>
    /// The text names a protected attribute (race, religion, nationality, sex, age…) from <c>Wanted:ReviewTerms</c>:
    /// a moderator decides whether it is a lawful description or a discriminatory preference (C-12, T-15).
    /// </summary>
    ProtectedAttributeInText = 4,

    /// <summary>The text has a word from the list of offensive ones.</summary>
    OffensiveWordInText = 5,

    /// <summary>The text seems to name a person.</summary>
    NameInText = 6,
}

/// <summary><c>Wanted:ReviewMode</c>: the same choices as listings (owner decision, Phase 15).</summary>
public enum WantedReviewMode
{
    /// <summary>Ads go live unless the content screen flags them.</summary>
    Flagged = 0,

    /// <summary>Every new or changed ad waits for a moderator.</summary>
    All = 1,

    /// <summary>Nothing waits for review.</summary>
    None = 2,
}

/// <summary>What the owner may do with an ad now (My requests shows only these).</summary>
public enum WantedCommand
{
    Edit = 0,
    Pause = 1,
    Resume = 2,
    MarkFound = 3,
    Archive = 4,
    Repost = 5,
    Resubmit = 6,
    Delete = 7,
}

public enum RoomType
{
    Master = 0,
    Common = 1,
    Junior = 2,
    Study = 3,
    Studio = 4,
    Utility = 5,
    Other = 6,
}

public enum Arrangement
{
    WholeRoom = 0,
    SharedRoom = 1,
    BedSpace = 2,
    EntireProperty = 3,
}

public enum PropertyType
{
    Hdb = 0,
    Condo = 1,
    Apartment = 2,
    Landed = 3,
    Shophouse = 4,
    Other = 5,
}

/// <summary>What a price is for. Prices are only compared on the same basis (no conversion, filter spec §3.2).</summary>
public enum PriceBasis
{
    PerPerson = 0,
    PerBed = 1,
    PerRoom = 2,
    PerProperty = 3,
}

/// <summary>Kitchen use a request asks for (filter spec §3.5).</summary>
public enum Cooking
{
    Full = 0,
    Light = 1,
    None = 2,
}

/// <summary>How the person wants to be contacted. Only the kind is stored; contact values stay in Profile.</summary>
public enum ContactChannel
{
    InAppChat = 0,
    Phone = 1,
    Whatsapp = 2,
    Telegram = 3,
    Viber = 4,
}

/// <summary>A listing's deposit terms, as matching needs them.</summary>
public enum DepositTerms
{
    Unknown = 0,
    None = 1,
    Required = 2,
}
