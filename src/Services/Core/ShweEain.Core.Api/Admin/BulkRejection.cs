using System.Text.Json.Serialization;
using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Core.Api.Listings;
using ShweEain.Listing.Domain;
using ShweEain.Wanted.Domain;

namespace ShweEain.Core.Api.Admin;

/// <summary>
/// Rejects several ads of a review queue with one reason (ADR-0026). Every ad is decided on its own, exactly like a
/// single rejection: own state check, own audit entry, own notice. One that cannot be rejected does not stop the others.
/// </summary>
internal sealed partial class BulkRejection(IServiceScopeFactory scopes, AdminOptions options, ILogger<BulkRejection> logger)
{
    /// <summary>The ad was not decided, or a step after the decision failed: staff look at the ad again.</summary>
    public const string NotCompleted = "admin.not_completed";

    public Task<IResult> RunAsync(
        BulkRejectRequest body, ICurrentUser user, HttpContext http,
        Func<IServiceProvider, Guid, AdminActor, ModerationReason, string?, CancellationToken, Task> reject, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        Guid[] ids = [.. (body.Ids ?? []).Distinct()];
        if (ids.Length == 0 || ids.Length > options.BulkLimit)
        {
            return Task.FromResult<IResult>(AdminEndpoints.Invalid("ids", $"ids has 1 to {options.BulkLimit} ads."));
        }

        return ModerationEndpoints.WithReasonAsync(new ModerationDecisionRequest(body.Reason, body.Note), async (reason, note) =>
        {
            var actor = AdminEndpoints.Actor(user, http);
            var results = new List<BulkResult>(ids.Length);
            var stopped = false;
            foreach (var id in ids)
            {
                // After an unexpected failure (a database that does not answer) the rest is left alone.
                var code = stopped || cancellationToken.IsCancellationRequested ? NotCompleted : await RejectOneAsync(id, scope => reject(scope, id, actor, reason, note, CancellationToken.None)).ConfigureAwait(false);
                stopped |= code == NotCompleted;
                results.Add(new BulkResult(id, code));
            }

            return TypedResults.Ok(new BulkRejectResponse(results));
        });
    }

    /// <summary>
    /// Null when rejected, otherwise why not. Each ad has its own scope, so a failed one leaves nothing behind for the
    /// next; it is not cancelled half-way, so that no rejection misses its audit entry when the browser goes away.
    /// </summary>
    private async Task<string?> RejectOneAsync(Guid id, Func<IServiceProvider, Task> reject)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            try
            {
                await reject(scope.ServiceProvider).ConfigureAwait(false);
                return null;
            }
            catch (ListingDomainException ex)
            {
                return ex.Code;
            }
            catch (WantedDomainException ex)
            {
                return ex.Code;
            }
#pragma warning disable CA1031 // The answer must still say which ads were rejected before this one.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogFailed(logger, ex, id);
                return NotCompleted;
            }
        }
    }

    [LoggerMessage(EventId = 2010, Level = LogLevel.Error, Message = "Rejecting several ads stopped at {SubjectId}.")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid subjectId);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record BulkRejectRequest(IReadOnlyList<Guid>? Ids, string? Reason, string? Note);

/// <summary><c>Code</c> is null when the ad was rejected.</summary>
internal sealed record BulkResult(Guid Id, string? Code);

internal sealed record BulkRejectResponse(IReadOnlyList<BulkResult> Results);
