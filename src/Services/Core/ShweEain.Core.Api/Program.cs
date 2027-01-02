using Microsoft.Extensions.DependencyInjection.Extensions;
using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.Core.Api.Listings;
using ShweEain.Core.Api.Location;
using ShweEain.Core.Api.Mail;
using ShweEain.Core.Api.Media;
using ShweEain.Core.Api.Moderation;
using ShweEain.Core.Api.Profile;
using ShweEain.Core.Api.Wanted;
using ShweEain.Listing.Infrastructure;
using ShweEain.Location.Infrastructure;
using ShweEain.Media.Application;
using ShweEain.Media.Infrastructure;
using ShweEain.Profile.Application;
using ShweEain.Profile.Infrastructure;
using ShweEain.Reference.Infrastructure;
using ShweEain.Wanted.Application;
using ShweEain.Wanted.Infrastructure;
using ShweEain.Core.Api.Notifications;
using ShweEain.Notification.Application;
using ShweEain.Notification.Infrastructure;
using ShweEain.Core.Api.Messaging;
using ShweEain.Messaging.Application;
using ShweEain.Messaging.Infrastructure;
using ShweEain.Admin.Application;
using ShweEain.Admin.Infrastructure;
using ShweEain.Core.Api.Admin;
using ShweEain.Core.Api.Ai;
using ShweEain.Core.Api.Export;
using ShweEain.Core.Api.Retention;

// Core.Api hosts the transactional bounded-context modules (BOUNDED_CONTEXTS.md §2).
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("shweeain-core-api");
builder.AddShweEainAuthentication();
builder.AddPostgres();
builder.AddRabbitMq();
builder.AddLocationModule();
builder.AddReferenceModule();
builder.AddListingModule();
builder.AddProfileModule();
builder.AddMediaModule();
builder.AddWantedModule();
builder.AddNotificationModule();
builder.AddMessagingModule();
builder.AddMessagingHub();
builder.AddAdminModule();
builder.AddAdRuleSettings();
builder.AddAiHelp();
builder.AddProfileRateLimits();
builder.AddAppVersions();
builder.AddDataExport();
builder.AddDataLinks();
builder.AddStatistics();
builder.AddListingRateLimits();
builder.AddWantedRateLimits();
builder.AddNotificationRateLimits();
builder.AddMessagingRateLimits();
builder.AddAdminRateLimits();
builder.AddFeedback();
builder.AddAppErrors();
builder.AddListingOutboxRelay();
builder.AddLocationOutboxRelay();
builder.AddProfileOutboxRelay();
builder.AddWantedOutboxRelay();
builder.AddMessagingOutboxRelay();

// Profile reaches the Listing module through its application API, in-process (ADR-0011).
builder.Services.AddScoped<IListingAdvertiserLookup, ListingAdvertiserLookup>();
builder.Services.AddScoped<IAccountClosureParticipant, ListingAccountClosure>();
builder.Services.AddScoped<IAccountClosureParticipant, MediaAccountClosure>();
builder.Services.AddScoped<IAccountClosureParticipant, WantedAccountClosure>();
builder.Services.AddScoped<IAccountClosureParticipant, NotificationAccountClosure>();
builder.Services.AddScoped<IAccountClosureParticipant, MessagingAccountClosure>();
builder.Services.AddScoped<IAccountClosureParticipant, AdminAccountClosure>();

// Listing reads advertiser standing and public advertiser details from Profile the same way (Phase 12).
builder.Services.Replace(ServiceDescriptor.Scoped<ShweEain.Listing.Application.IAdvertiserDirectory, ProfileAdvertiserDirectory>());

// Listing and Media meet through ports (Phase 13): photo ownership and hashes one way, visibility and use the other.
builder.Services.Replace(ServiceDescriptor.Scoped<ShweEain.Listing.Application.IListingMediaDirectory, ListingMediaDirectory>());
builder.Services.Replace(ServiceDescriptor.Scoped<IMediaUsage, ListingMediaUsage>());

// Wanted reaches Listing, Location, Reference and Profile only through its ports (Phase 15, ADR-0015).
builder.AddTextScreens();
builder.Services.AddSingleton<IWantedContentScreen, WantedContentScreen>();
builder.Services.AddScoped<IWantedListingDirectory, WantedListingDirectory>();
builder.Services.AddScoped<IWantedLocationDirectory, WantedLocationDirectory>();
builder.Services.AddScoped<IWantedLifestyleCatalog, WantedLifestyleCatalog>();
builder.Services.AddScoped<IWantedAmenityCatalog, WantedAmenityCatalog>();
builder.Services.AddScoped<IWantedMemberDirectory, WantedMemberDirectory>();

// Notification (Phase 16, ADR-0016) checks account state through its port.
builder.Services.AddScoped<INotificationMemberDirectory, NotificationMemberDirectory>();
builder.Services.AddScoped<INotificationMessageDirectory, NotificationMessageDirectory>();
NotificationListingDirectory.Add(builder.Services);

// Messaging (Phase 17, ADR-0017) reaches Listing, Wanted and Profile only through its ports.
builder.Services.AddScoped<IMessagingSubjects, MessagingSubjects>();
builder.Services.AddScoped<IMessagingBlocks, MessagingBlocks>();
builder.Services.AddScoped<IMessagingMembers, MessagingMembers>();
builder.Services.AddScoped<IMessagingContacts, MessagingContacts>();

// Admin (Phase 20, ADR-0018) reaches Listing, Wanted, Profile and Keycloak only through its ports; notices go to Notification.
builder.Services.AddScoped<IAdminSubjects, AdminSubjects>();
builder.Services.AddScoped<IAppealSubjects, AppealSubjects>();
builder.Services.AddScoped<IAdminMembers, AdminMembers>();
builder.Services.AddScoped<IAdminAccountActions, AdminAccountActions>();
builder.Services.AddScoped<ModerationNotices>();
builder.Services.AddSingleton<BulkRejection>();

// Retention (ADR-0019): report cases hold the ads they are about; one job erases what is past its period.
builder.Services.AddMemoryCache();
builder.Services.AddScoped<TermsGate>();
builder.Services.AddScoped<IAccountEmails, AccountEmails>();
builder.Services.Replace(ServiceDescriptor.Scoped<IAccountDeletionHold, UrgentReportHold>());
builder.AddDeletionMail();
builder.AddStaffNotices();
builder.Services.Replace(ServiceDescriptor.Scoped<ShweEain.Listing.Application.IListingRetentionHolds, ListingReportHolds>());
builder.Services.AddScoped<IWantedRetentionHolds, WantedReportHolds>();
builder.Services.AddOptions<RetentionOptions>().Bind(builder.Configuration.GetSection(RetentionOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddScoped<RetentionRun>();
if (builder.Configuration.GetValue("Retention:Enabled", true))
{
    builder.Services.AddHostedService<RetentionWorker>();
}

var app = builder.Build();

app.UseServiceDefaults();
app.UseShweEainAuthentication();
app.UseRecentSignIn();
app.UseRateLimiter();
app.UseMiddleware<AccountScreeningMiddleware>();
app.UseTermsGate();
app.MapLocationEndpoints();
app.MapListingEndpoints();
app.MapDraftEndpoints();
app.MapMyListingEndpoints();
app.MapModerationEndpoints();
app.MapMediaEndpoints();
app.MapWantedEndpoints();
app.MapNotificationEndpoints();
app.MapMessagingEndpoints();
app.MapMessagingHub();
app.MapProfileEndpoints();
app.MapAppVersionEndpoints();
app.MapDataExportEndpoints();
app.MapDataLinkEndpoints();
app.MapAdvertiserEndpoints();
app.MapWhatsAppEndpoints();
app.MapAdminEndpoints();
app.MapAppealEndpoints();
app.MapFeedbackEndpoints();
app.MapAppErrorEndpoints();
app.MapMasterDataEndpoints();
app.MapSettingsEndpoints();
app.MapAiEndpoints();
app.MapStatisticsEndpoints();

await app.RunAsync().ConfigureAwait(false);
