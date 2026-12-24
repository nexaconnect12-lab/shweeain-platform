namespace ShweEain.Listing.Domain;

/// <summary>Something that happened to an aggregate, turned into an integration event by the application.</summary>
public interface IDomainEvent
{
    DateTimeOffset OccurredAt { get; }
}

/// <summary>
/// Version and audit times of an aggregate root (DATABASE_DESIGN.md §1, optimistic concurrency). The version
/// increases by one per committed change, however many commands ran in that unit of work: the first change after
/// a commit increments it, later ones reuse it, and persistence calls <see cref="AcceptChanges"/> after commit.
/// </summary>
public abstract class AggregateRoot
{
    private readonly List<IDomainEvent> _events = [];

    public long Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Events raised since the last commit, in order.</summary>
    public IReadOnlyList<IDomainEvent> DomainEvents => _events;

    internal bool HasUncommittedChange { get; private set; }

    /// <summary>Called by persistence after a successful commit.</summary>
    public void AcceptChanges()
    {
        HasUncommittedChange = false;
        _events.Clear();
    }

    protected void Created(DateTimeOffset now)
    {
        Version = 1;
        CreatedAt = now;
        UpdatedAt = now;
        HasUncommittedChange = true;
    }

    protected void Changed(DateTimeOffset now)
    {
        if (!HasUncommittedChange)
        {
            Version++;
            HasUncommittedChange = true;
        }

        UpdatedAt = now;
    }

    protected void Raise(IDomainEvent domainEvent) => _events.Add(domainEvent);

    protected void ReplaceLastEvent(IDomainEvent domainEvent) => _events[^1] = domainEvent;
}
