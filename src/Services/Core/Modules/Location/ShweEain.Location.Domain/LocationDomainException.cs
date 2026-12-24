namespace ShweEain.Location.Domain;

/// <summary>
/// A Location & Transit domain rule was violated. <see cref="Code"/> is stable and machine-readable
/// (for example <c>location.station_code_invalid</c>); the message is for developers and logs.
/// </summary>
public sealed class LocationDomainException : Exception
{
    public LocationDomainException(string code, string message)
        : base(message) => Code = code;

    public string Code { get; }
}
