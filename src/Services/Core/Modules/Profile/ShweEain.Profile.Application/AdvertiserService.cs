using ShweEain.Profile.Domain;

namespace ShweEain.Profile.Application;

/// <summary>
/// Advertiser onboarding of the signed-in user (FR-ACC-04, FR-TEN-03, Phase 12): advertiser type and CEA number,
/// declarations, contacts and their verification. Like <see cref="ProfileService"/>, the user is always the token's
/// subject. <paramref name="emailVerified"/> parameters carry the token's <c>email_verified</c> claim, recorded the first
/// time it is true. A change of type or of the "contact verified" state publishes <c>profile.advertiser_changed</c>.
/// </summary>
public sealed class AdvertiserService(
    IProfileRepository repository,
    IAdvertiserRepository advertisers,
    IProfileUnitOfWork unitOfWork,
    IDeclarationCatalog declarations,
    IVerificationCodeSender sender,
    ProfileOptions profileOptions,
    AdvertiserOptions options,
    WhatsAppOptions whatsApp,
    TimeProvider clock)
{
    /// <summary>The declarations in force (shown before the advertiser accepts them).</summary>
    public DeclarationSet CurrentDeclarations() => declarations.Current(clock.GetUtcNow());

    /// <summary>Null when the user has not become an advertiser yet.</summary>
    public Task<AdvertiserView?> GetAsync(Guid userId, bool emailVerified, CancellationToken cancellationToken) =>
        RunAsync(userId, emailVerified, requireAdvertiser: false, (state, _, _) => Task.FromResult(state.Advertiser is null ? null : state.View()), null, cancellationToken);

    /// <summary>Becomes an advertiser, or changes the advertiser type (agents need a CEA number).</summary>
    public Task<AdvertiserView> SetupAsync(Guid userId, AdvertiserKind kind, string? ceaNumber, bool emailVerified, string? correlationId, CancellationToken cancellationToken) =>
        RunAsync(userId, emailVerified, requireAdvertiser: false, (state, now, _) =>
        {
            if (state.Advertiser is { } existing)
            {
                existing.Change(kind, ceaNumber, now);
            }
            else
            {
                state.Advertiser = AdvertiserProfile.Create(userId, kind, ceaNumber, now);
                advertisers.AddAdvertiser(state.Advertiser);
            }

            return Task.FromResult(state.View()!);
        }, correlationId, cancellationToken)!;

    /// <exception cref="ProfileDomainException"><c>profile.declarations_outdated</c> when <paramref name="version"/> is not the current one.</exception>
    public Task<AdvertiserView> AcceptDeclarationsAsync(Guid userId, int version, bool emailVerified, string? correlationId, CancellationToken cancellationToken) =>
        RunAsync(userId, emailVerified, requireAdvertiser: true, (state, now, _) =>
        {
            // Accepting the version already accepted changes nothing (no new record, the first acceptance time stays).
            if (!(version == state.Declarations.Version && state.Advertiser!.HasAcceptedDeclarations(version)))
            {
                state.Advertiser!.AcceptDeclarations(version, state.Declarations.Version, now);
                advertisers.AddAcceptance(DeclarationAcceptance.Create(userId, version, now));
            }

            return Task.FromResult(state.View()!);
        }, correlationId, cancellationToken)!;

    /// <exception cref="ProfileDomainException"><c>profile.contact_limit</c>, <c>profile.contact_exists</c> or an invalid value.</exception>
    public Task<ContactView> AddContactAsync(Guid userId, ContactKind kind, string value, bool showOnListings, bool emailVerified, CancellationToken cancellationToken) =>
        RunAsync(userId, emailVerified, requireAdvertiser: true, (state, now, _) =>
        {
            var contact = ContactMethod.Create(Guid.CreateVersion7(now), userId, kind, value, showOnListings, options.DefaultCallingCode, now);
            if (state.Contacts.Any(c => c.Kind == contact.Kind && c.Value == contact.Value))
            {
                throw new ProfileDomainException("profile.contact_exists", "You have already added this contact.");
            }

            if (state.Contacts.Count >= options.MaxContacts)
            {
                throw new ProfileDomainException("profile.contact_limit", $"You can add at most {options.MaxContacts} contacts.");
            }

            advertisers.AddContact(contact);
            state.Contacts.Add(contact);
            return Task.FromResult(ContactView.From(contact, now, sender.IsAvailable, whatsApp.Enabled));
        }, null, cancellationToken);

    /// <summary>Null when the user has no such contact.</summary>
    public Task<ContactView?> UpdateContactAsync(Guid userId, Guid contactId, bool showOnListings, bool emailVerified, CancellationToken cancellationToken) =>
        RunAsync(userId, emailVerified, requireAdvertiser: true, (state, now, _) =>
        {
            var contact = state.Contacts.FirstOrDefault(c => c.Id == contactId);
            contact?.SetShowOnListings(showOnListings, now);
            return Task.FromResult(contact is null ? null : ContactView.From(contact, now, sender.IsAvailable, whatsApp.Enabled));
        }, null, cancellationToken);

    /// <summary>Returns false when the user has no such contact. Removing the last verified contact can clear the badge.</summary>
    public Task<bool> RemoveContactAsync(Guid userId, Guid contactId, bool emailVerified, string? correlationId, CancellationToken cancellationToken) =>
        RunAsync(userId, emailVerified, requireAdvertiser: true, (state, _, _) =>
        {
            if (state.Contacts.FirstOrDefault(c => c.Id == contactId) is not { } contact)
            {
                return Task.FromResult(false);
            }

            advertisers.RemoveContact(contact);
            state.Contacts.Remove(contact);
            return Task.FromResult(true);
        }, correlationId, cancellationToken);

    /// <summary>
    /// Sends a new code to the contact. The limits are checked and the send is recorded (code hash, cooldown, the
    /// contact's and the advertiser's daily counts) and committed first; the code is then sent outside the transaction
    /// and the profile lock, so a slow provider holds no lock and a retried transaction never sends twice. When the
    /// provider fails, the code is voided but the send still counts. The response never contains the code.
    /// </summary>
    /// <exception cref="ProfileDomainException"><c>profile.contact_not_found</c>, <c>profile.code_cooldown</c>, <c>profile.code_limit</c>, <c>profile.contact_not_verifiable</c> and others.</exception>
    /// <exception cref="VerificationUnavailableException">No code can be sent in this environment, or the provider failed.</exception>
    public async Task<VerificationStarted> StartVerificationAsync(Guid userId, Guid contactId, bool emailVerified, CancellationToken cancellationToken)
    {
        if (!sender.IsAvailable)
        {
            throw new VerificationUnavailableException();
        }

        var (message, started) = await RunAsync(userId, emailVerified, requireAdvertiser: true, (state, now, _) =>
        {
            var contact = Contact(state, contactId);
            contact.EnsureCanSend(now, options.Rules);
            if (!options.CanSendTo(contact.Value))
            {
                throw new ProfileDomainException("profile.contact_not_verifiable", "Codes can only be sent to numbers in the supported countries.");
            }

            state.Advertiser!.CountCodeSend(now, options.MaxSendsPerUserPerDay);
            var code = VerificationCodes.Create();
            var resendAfter = contact.StartVerification(code, now, options.Rules);
            return Task.FromResult((
                new VerificationMessage(contact.Kind, contact.Value, code, state.Profile.Language),
                new VerificationStarted(contact.CodeExpiresAt!.Value, resendAfter)));
        }, null, cancellationToken).ConfigureAwait(false);

        try
        {
            await sender.SendAsync(message, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            await RunAsync(userId, emailVerified: false, requireAdvertiser: true, (state, now, _) =>
            {
                state.Contacts.FirstOrDefault(c => c.Id == contactId)?.CancelCode(now);
                return Task.FromResult(true);
            }, null, CancellationToken.None).ConfigureAwait(false);
            throw e as VerificationUnavailableException ?? new VerificationUnavailableException("The code could not be sent.", e);
        }

        return started;
    }

    /// <summary>
    /// Checks a code. Wrong attempts are stored before the error is reported, so retrying cannot get around the limit.
    /// </summary>
    /// <exception cref="ProfileDomainException"><c>profile.code_wrong</c>, <c>profile.code_expired</c>, <c>profile.code_missing</c> or <c>profile.code_attempts</c>.</exception>
    public async Task<ContactView> ConfirmVerificationAsync(Guid userId, Guid contactId, string? code, bool emailVerified, string? correlationId, CancellationToken cancellationToken)
    {
        var (check, view) = await RunAsync(userId, emailVerified, requireAdvertiser: true, (state, now, _) =>
        {
            var contact = Contact(state, contactId);
            var result = contact.Confirm(code, now, options.Rules);
            return Task.FromResult((result, ContactView.From(contact, now, sender.IsAvailable, whatsApp.Enabled)));
        }, correlationId, cancellationToken).ConfigureAwait(false);

        return check switch
        {
            CodeCheck.Verified => view,
            CodeCheck.Wrong => throw new ProfileDomainException("profile.code_wrong", "That code is not right; check it and try again."),
            CodeCheck.Expired => throw new ProfileDomainException("profile.code_expired", "The code has expired; ask for a new one."),
            CodeCheck.TooManyAttempts => throw new ProfileDomainException("profile.code_attempts", "Too many wrong codes; ask for a new one."),
            _ => throw new ProfileDomainException("profile.code_missing", "Ask for a code first."),
        };
    }

    /// <summary>
    /// Starts confirming a WhatsApp number by a message from it (ADR-0033). The code goes back to the caller, who sends it
    /// to us in WhatsApp; it proves nothing by itself and is refused by <see cref="ConfirmVerificationAsync"/>.
    /// </summary>
    /// <exception cref="VerificationUnavailableException">We have no WhatsApp number (yet).</exception>
    public Task<WhatsAppCheckStarted> StartWhatsAppCheckAsync(Guid userId, Guid contactId, bool emailVerified, CancellationToken cancellationToken) =>
        !whatsApp.Enabled
            ? throw new VerificationUnavailableException()
            : RunAsync(userId, emailVerified, requireAdvertiser: true, (state, now, _) =>
            {
                var contact = Contact(state, contactId);
                var code = VerificationCodes.Create();
                contact.StartMessageCheck(code, now, options.Rules.CodeLifetime, whatsApp.MaxCodesPerDay);
                return Task.FromResult(new WhatsAppCheckStarted(whatsApp.Number, code, contact.CodeExpiresAt!.Value));
            }, null, cancellationToken);

    /// <summary>A message with <paramref name="code"/> came from <paramref name="number"/>, as WhatsApp itself says.</summary>
    internal async Task<MessageCheckResult> ConfirmByMessageAsync(string number, string code, string? correlationId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var justNow = now - options.Rules.CodeLifetime;
        var already = false;
        foreach (var userId in await advertisers.FindMessageCheckUsersAsync(number, now, justNow, cancellationToken).ConfigureAwait(false))
        {
            try
            {
                var (confirmed, before, language) = await RunAsync(userId, emailVerified: false, requireAdvertiser: true, (state, at, _) =>
                {
                    var contact = state.Contacts.FirstOrDefault(c => c.Kind == ContactKind.Whatsapp && c.Value == number);
                    return Task.FromResult((contact?.ConfirmByMessage(code, at) ?? false, contact?.VerifiedAt > justNow, state.Profile.Language));
                }, correlationId, cancellationToken).ConfigureAwait(false);
                if (confirmed)
                {
                    return new MessageCheckResult(MessageCheck.Confirmed, language);
                }

                already |= before;
            }
            catch (ProfileDomainException)
            {
                // The account was deleted meanwhile: nothing to confirm there.
            }
        }

        return new MessageCheckResult(already ? MessageCheck.AlreadyConfirmed : MessageCheck.NoMatch);
    }

    /// <summary>For the Listing module at publish time. Null when the user is not an advertiser (or has no profile).</summary>
    public async Task<AdvertiserStandingView?> GetStandingAsync(Guid userId, CancellationToken cancellationToken)
    {
        var profile = await repository.FindAsync(userId, lockForUpdate: false, cancellationToken).ConfigureAwait(false);
        var advertiser = profile is null ? null : await advertisers.FindAdvertiserAsync(userId, cancellationToken).ConfigureAwait(false);
        if (profile is null || advertiser is null)
        {
            return null;
        }

        var contacts = await advertisers.ListContactsAsync(userId, cancellationToken).ConfigureAwait(false);
        return new AdvertiserStandingView(
            advertiser.Kind,
            advertiser.CeaNumber is not null,
            advertiser.HasAcceptedDeclarations(declarations.Current(clock.GetUtcNow()).Version),
            VisibleContacts(contacts).Count > 0,
            profile.Restricted);
    }

    /// <summary>For listing pages. Null when the user is not (or no longer) an advertiser.</summary>
    public async Task<PublicAdvertiserView?> GetPublicAsync(Guid userId, CancellationToken cancellationToken)
    {
        var advertiser = await advertisers.FindAdvertiserAsync(userId, cancellationToken).ConfigureAwait(false);
        if (advertiser is null)
        {
            return null;
        }

        var contacts = await advertisers.ListContactsAsync(userId, cancellationToken).ConfigureAwait(false);
        return new PublicAdvertiserView(advertiser.Kind, advertiser.CeaNumber, VisibleContacts(contacts));
    }

    /// <summary>
    /// The kinds of contact that earn an ad the "contact verified" badge when it offers them. A confirmed e-mail address
    /// does not count: every account has one and tenants never see it (K-79).
    /// </summary>
    internal static IReadOnlyList<ContactKind> VisibleContacts(IEnumerable<ContactMethod> contacts) =>
        [.. contacts.Where(c => c.VisibleToTenants).Select(c => c.Kind).Distinct().Order()];

    private static ContactMethod Contact(State state, Guid contactId) =>
        state.Contacts.FirstOrDefault(c => c.Id == contactId)
        ?? throw new ProfileDomainException("profile.contact_not_found", "Contact not found.");

    /// <summary>
    /// Runs <paramref name="work"/> on the locked profile with the advertiser data loaded. Before and after, the parts
    /// Search shows (type, kinds of visible contacts) are compared; a difference writes <c>profile.advertiser_changed</c> in the
    /// same transaction.
    /// </summary>
    private Task<T> RunAsync<T>(
        Guid userId,
        bool emailVerified,
        bool requireAdvertiser,
        Func<State, DateTimeOffset, CancellationToken, Task<T>> work,
        string? correlationId,
        CancellationToken cancellationToken) =>
        ProfileScope.RunAsync(repository, unitOfWork, profileOptions, clock, userId, lockForUpdate: true, async (profile, now, ct) =>
        {
            var advertiser = await advertisers.FindAdvertiserAsync(userId, ct).ConfigureAwait(false);
            if (requireAdvertiser && advertiser is null)
            {
                throw new ProfileDomainException("profile.advertiser_required", "Set up your advertiser profile first.");
            }

            var contacts = advertiser is null ? [] : (await advertisers.ListContactsAsync(userId, ct).ConfigureAwait(false)).ToList();
            var before = advertiser?.Kind;
            var visibleBefore = VisibleContacts(contacts);
            if (emailVerified)
            {
                advertiser?.MarkEmailVerified(now);
            }

            var state = new State(profile, advertiser, contacts, declarations.Current(now), now, sender.IsAvailable, whatsApp.Enabled);
            var result = await work(state, now, ct).ConfigureAwait(false);

            if (state.Advertiser is { } after && emailVerified)
            {
                after.MarkEmailVerified(now);
            }

            if (state.Advertiser is { } current && (before != current.Kind || !visibleBefore.SequenceEqual(VisibleContacts(state.Contacts))))
            {
                repository.AddOutbox(ProfileEvents.ForAdvertiser(
                    userId, profile.NextBlocksVersion(), current.Kind, VisibleContacts(state.Contacts), now, correlationId));
            }

            return result;
        }, cancellationToken);

    private sealed class State(UserProfile profile, AdvertiserProfile? advertiser, List<ContactMethod> contacts, DeclarationSet declarations, DateTimeOffset now, bool codesAvailable, bool whatsApp)
    {
        public UserProfile Profile { get; } = profile;

        public AdvertiserProfile? Advertiser { get; set; } = advertiser;

        public List<ContactMethod> Contacts { get; } = contacts;

        public DeclarationSet Declarations { get; } = declarations;

        public AdvertiserView? View()
        {
            if (Advertiser is not { } a)
            {
                return null;
            }

            var status = new DeclarationStatus(Declarations.Version, a.DeclarationsVersion, a.DeclarationsAcceptedAt);
            return new AdvertiserView(
                a.Kind,
                a.CeaNumber,
                status,
                a.EmailVerifiedAt is not null,
                VisibleContacts(Contacts).Count > 0,
                [.. Contacts.OrderBy(c => c.CreatedAt).Select(c => ContactView.From(c, now, codesAvailable, whatsApp))],
                status.UpToDate && !Profile.Restricted,
                codesAvailable,
                whatsApp);
        }
    }
}
