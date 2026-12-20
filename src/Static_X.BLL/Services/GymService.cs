using AutoMapper;
using BLL.Services.Interfaces;
using BLL.DTOs.Gyms;
using DAL.Repositories.Interfaces;
using Entity;
using DAL.Repositories.Models;
using System.Security.Cryptography;
using System.Text;
using System.Globalization;

namespace BLL;

// Validate the gym name and coordinate creation through the repository.
/// <summary>Validates creation and paged administrative queries and returns safe public representations.</summary>
public sealed partial class GymService : IGymService
{
    private readonly IGymRepository repository;
    private readonly IMapper mapper;
    private readonly TimeProvider clock;

    /// <summary>Validates the operator and pages administrators without exposing entities or Identity credentials.</summary>
    public async Task<GymAdministratorListResponse?> ListAdministratorsAsync(int gymId, string actorId, bool isPlatformAdministrator,
        GymListRequest request, CancellationToken cancellationToken = default)
    {
        ValidateOperator(gymId, actorId, isPlatformAdministrator);
        var offset = ValidatePage(request);
        var page = await repository.ListAdministratorsAsync(gymId, actorId, offset, request.PageSize, cancellationToken);
        return page is null ? null : new GymAdministratorListResponse(mapper.Map<GymAdministratorResponse[]>(page.Items),
            page.TotalCount, request.Page, request.PageSize);
    }

    /// <summary>Receives persistence, response mapping and the clock for gym operations.</summary>
    public GymService(IGymRepository repository, IMapper mapper, TimeProvider? clock = null)
    {
        this.repository = repository;
        this.mapper = mapper;
        this.clock = clock ?? TimeProvider.System;
    }

    /// <summary>Returns the private binary logo for the live selected administrator.</summary>
    public async Task<GymLogoResponse?> GetLogoAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken)
    {
        ValidateProfileScope(gymId, actorId, revision);
        var stored = await repository.ReadLogoAsync(gymId, actorId, revision, cancellationToken);
        return stored is null ? null : mapper.Map<GymLogoResponse>(stored);
    }

    /// <summary>Validates a bounded image before attempting the atomic replacement.</summary>
    public Task ReplaceLogoAsync(int gymId, string actorId, Guid revision, GymLogoUpload upload, CancellationToken cancellationToken)
    {
        ValidateProfileScope(gymId, actorId, revision);
        ArgumentNullException.ThrowIfNull(upload);
        if (upload.Content.Length is 0 or > GymLogoUpload.MaxBytes ||
            GymLogoImage.DetectMediaType(upload.Content) is not { } mediaType)
            throw new ArgumentException("Invalid logo image.", nameof(upload));

        return repository.WriteLogoAsync(gymId, actorId, revision,
            new GymLogo { GymId = gymId, MediaType = mediaType, Content = upload.Content }, cancellationToken);
    }

    /// <summary>Deletes the current logo without changing profile or membership data.</summary>
    public Task DeleteLogoAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken)
    {
        ValidateProfileScope(gymId, actorId, revision);
        return repository.WriteLogoAsync(gymId, actorId, revision, null, cancellationToken);
    }

    /// <summary>Reads the profile for a live selected administrator.</summary>
    public async Task<GymProfileSettingsResponse> GetProfileAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken)
    {
        ValidateProfileScope(gymId, actorId, revision);
        return mapper.Map<GymProfileSettingsResponse>(await repository.ReadProfileAsync(gymId, actorId, revision, cancellationToken));
    }

    /// <summary>Normalizes and validates the four profile values before persisting them together.</summary>
    public async Task<GymProfileSettingsResponse> UpdateProfileAsync(int gymId, string actorId, Guid revision,
        GymProfileSettingsRequest request, CancellationToken cancellationToken)
    {
        ValidateProfileScope(gymId, actorId, revision);
        ArgumentNullException.ThrowIfNull(request);
        var settings = new Gym
        {
            DisplayName = NormalizeProfileField(request.DisplayName, 120),
            Address = NormalizeProfileField(request.Address, 240),
            Phone = NormalizeProfileField(request.Phone, 40),
            ContactEmail = NormalizeProfileField(request.ContactEmail, 254)
        };
        if (settings.Phone is { } phone &&
            (phone.Count(char.IsAsciiDigit) is < 7 or > 15 ||
             phone.TrimStart('+').Any(c => !char.IsAsciiDigit(c) && c is not (' ' or '(' or ')' or '-' or '.')) ||
             phone.Count(c => c == '+') > 1))
            throw new ArgumentException("Invalid contact phone.");
        if (settings.ContactEmail is { } email &&
            (!System.Net.Mail.MailAddress.TryCreate(email, out var address) ||
             !string.Equals(email, address.Address, StringComparison.Ordinal) || !address.Host.Contains('.') ||
             email.Any(char.IsWhiteSpace)))
            throw new ArgumentException("Invalid contact email.");

        return mapper.Map<GymProfileSettingsResponse>(await repository.WriteProfileAsync(gymId, actorId, revision, settings, cancellationToken));
    }

    /// <summary>Rejects incomplete trusted session context before accessing storage.</summary>
    private static void ValidateProfileScope(int gymId, string actorId, Guid revision)
    {
        if (gymId <= 0 || revision == Guid.Empty || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 ||
            actorId.Any(char.IsControl)) throw new UnauthorizedAccessException();
    }

    /// <summary>Clears blank fields and bounds the normalized value before storage.</summary>
    private static string? NormalizeProfileField(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength || trimmed.Any(char.IsControl))
            throw new ArgumentException("Invalid profile field.");
        return trimmed;
    }

    /// <summary>Validates the operator and derives current debt without automatic collection or suspension.</summary>
    public async Task<GymSubscriptionResponse?> GetSubscriptionAsync(int gymId, string actorId, bool isPlatformAdministrator,
        GymListRequest request, CancellationToken cancellationToken = default)
    {
        ValidateOperator(gymId, actorId, isPlatformAdministrator);
        var offset = ValidatePage(request);
        var now = clock.GetUtcNow().UtcDateTime;
        var snapshot = await repository.ReadSubscriptionAsync(gymId, actorId, offset, request.PageSize, now.Year, cancellationToken);
        if (snapshot is null) return null;
        var accrued = Accrue(snapshot, now, actorId);
        var state = snapshot.Subscription;
        var end = state.StartedAtUtc is DateTime anchor && state.NextSequence > 0
            ? GymSubscriptionCalendar.EffectiveBoundary(Utc(anchor), state.NextSequence, TimeSpan.FromTicks(state.PausedTicks))
            : (DateTimeOffset?)null;
        var suspendedAt = state.SuspendedAtUtc is { } pausedAt ? Utc(pausedAt) : (DateTimeOffset?)null;
        var elapsedPause = suspendedAt is { } since && now >= since.UtcDateTime ? now - since.UtcDateTime : (TimeSpan?)null;
        var estimatedEnd = end is { } boundary && elapsedPause is { } elapsed ? boundary.Add(elapsed) : (DateTimeOffset?)null;
        DateTimeOffset? initialStart = state.StartedAtUtc is null && snapshot.HasAdmittedAdministrator && state.MonthlyPriceCents > 0 &&
            !(snapshot.LastRecordedAtUtc > now) ? Utc(now) : null;
        var initialEnd = initialStart is { } start ? GymSubscriptionCalendar.EffectiveBoundary(start, 1, TimeSpan.Zero) : (DateTimeOffset?)null;
        return new GymSubscriptionResponse(gymId, state.StartedAtUtc is null ? "Pending" :
            state.SuspendedAtUtc is not null ? "Suspended" : "Operational", state.MonthlyPriceCents, checked(PersistedDebt(snapshot) + Debt(accrued)), end,
            mapper.Map<GymSubscriptionEntryResponse[]>(snapshot.Entries), snapshot.TotalCount, request.Page, request.PageSize,
            suspendedAt, snapshot.SuspensionActorId, elapsedPause?.Days, estimatedEnd, snapshot.HasAdmittedAdministrator, initialStart, initialEnd,
            now.Year, snapshot.AnnualPaymentCents, snapshot.AnnualPaymentCount);
    }

    /// <summary>Validates and commits an idempotent manual operation using a single clock instant.</summary>
    public async Task<GymSubscriptionEntryResponse?> ExecuteSubscriptionAsync(int gymId, string actorId, bool isPlatformAdministrator,
        GymSubscriptionRequest request, CancellationToken cancellationToken = default)
    {
        ValidateOperator(gymId, actorId, isPlatformAdministrator);
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow().UtcDateTime;
        if (request.Key == Guid.Empty || request.Action is not ("Price" or "Enable" or "Suspend" or "Resume" or "Payment") ||
            (request.Action is "Price" or "Payment" ? request.AmountCents is <= 0 or > 1_000_000_000_000 : request.AmountCents != 0) ||
            (request.Action == "Payment" ? request.ReceivedAt is null || request.ReceivedAt.Value.UtcDateTime > now : request.ReceivedAt is not null))
            throw new ArgumentException("Invalid subscription operation.");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|", actorId, request.Action,
            request.AmountCents.ToString(CultureInfo.InvariantCulture), request.ReceivedAt?.UtcDateTime.Ticks.ToString(CultureInfo.InvariantCulture)))));
        var result = await repository.CommitSubscriptionAsync(gymId, actorId, request.Key,
            snapshot => CalculateOperation(snapshot, request, actorId, now, fingerprint), cancellationToken);
        return result is null ? null : mapper.Map<GymSubscriptionEntryResponse>(result);
    }

    /// <summary>Requires opaque identity and trusted global authority separate from client fields.</summary>
    private static void ValidateOperator(int gymId, string actorId, bool isPlatformAdministrator)
    {
        if (!isPlatformAdministrator) throw new UnauthorizedAccessException();
        if (gymId <= 0 || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 || actorId.Any(char.IsControl))
            throw new ArgumentException("Invalid subscription scope.");
    }

    /// <summary>Calculates the financial plan over locked state without rewriting prior facts.</summary>
    private static GymSubscriptionCommit CalculateOperation(GymSubscriptionSnapshot snapshot, GymSubscriptionRequest request,
        string actorId, DateTime now, string fingerprint)
    {
        var replay = snapshot.Entries.SingleOrDefault(e => e.RequestKey == request.Key);
        if (replay is not null)
        {
            if (replay.Fingerprint != fingerprint) throw new InvalidOperationException("Subscription request conflict.");
            return new GymSubscriptionCommit(Array.Empty<GymSubscriptionEntry>(), false, replay);
        }
        var state = snapshot.Subscription;
        if (snapshot.LastRecordedAtUtc > now) throw new InvalidOperationException("Clock precedes recorded history.");
        var additions = Accrue(snapshot, now, actorId);
        var debt = checked(PersistedDebt(snapshot) + Debt(additions));
        var revoke = false;
        switch (request.Action)
        {
            case "Price":
                state.MonthlyPriceCents = request.AmountCents;
                break;
            case "Enable":
                if (state.StartedAtUtc is not null) throw new InvalidOperationException("Subscription already started.");
                if (!snapshot.HasAdmittedAdministrator || state.MonthlyPriceCents <= 0)
                    throw new InvalidOperationException("An admitted administrator and positive price are required.");
                state.StartedAtUtc = now;
                snapshot.Gym.IsEnabled = true;
                additions.AddRange(Accrue(snapshot, now, actorId));
                debt = checked(PersistedDebt(snapshot) + Debt(additions));
                break;
            case "Suspend":
                if (state.StartedAtUtc is null) throw new InvalidOperationException("Subscription has not started.");
                if (state.SuspendedAtUtc is null)
                {
                    state.SuspendedAtUtc = now;
                    snapshot.Gym.IsEnabled = false;
                    revoke = true;
                }
                break;
            case "Resume":
                if (state.StartedAtUtc is null) throw new InvalidOperationException("Subscription has not started.");
                if (state.SuspendedAtUtc is DateTime pausedAt)
                {
                    if (now < pausedAt) throw new InvalidOperationException("Clock precedes suspension.");
                    state.PausedTicks = checked(state.PausedTicks + (now - pausedAt).Ticks);
                    state.SuspendedAtUtc = null;
                    snapshot.Gym.IsEnabled = true;
                }
                break;
            case "Payment":
                if (state.StartedAtUtc is null || request.AmountCents > debt)
                    throw new InvalidOperationException("Payment exceeds outstanding debt.");
                debt -= request.AmountCents;
                break;
        }
        var result = new GymSubscriptionEntry
        {
            GymId = snapshot.Gym.Id,
            Kind = request.Action,
            AmountCents = request.AmountCents,
            RecordedAtUtc = now,
            ReceivedAtUtc = request.ReceivedAt?.UtcDateTime,
            ActorId = actorId,
            RequestKey = request.Key,
            Fingerprint = fingerprint,
            ResultDebtCents = debt
        };
        additions.Add(result);
        return new GymSubscriptionCommit(additions, revoke, result);
    }

    /// <summary>Materializes only periods reached during active time with immutable original amounts and boundaries.</summary>
    private static List<GymSubscriptionEntry> Accrue(GymSubscriptionSnapshot snapshot, DateTime now, string actorId)
    {
        var result = new List<GymSubscriptionEntry>();
        var state = snapshot.Subscription;
        if (state.StartedAtUtc is not DateTime anchor || state.SuspendedAtUtc is not null) return result;
        var debt = PersistedDebt(snapshot);
        while (true)
        {
            var start = GymSubscriptionCalendar.EffectiveBoundary(Utc(anchor), state.NextSequence, TimeSpan.FromTicks(state.PausedTicks));
            if (start.UtcDateTime > now) break;
            var end = GymSubscriptionCalendar.EffectiveBoundary(Utc(anchor), checked(state.NextSequence + 1), TimeSpan.FromTicks(state.PausedTicks));
            result.Add(new GymSubscriptionEntry
            {
                GymId = snapshot.Gym.Id,
                Kind = "Charge",
                PeriodSequence = state.NextSequence,
                PeriodStartUtc = start.UtcDateTime,
                PeriodEndUtc = end.UtcDateTime,
                AmountCents = state.MonthlyPriceCents,
                RecordedAtUtc = now,
                ActorId = actorId,
                ResultDebtCents = debt = checked(debt + state.MonthlyPriceCents)
            });
            state.NextSequence = checked(state.NextSequence + 1);
        }
        return result;
    }

    /// <summary>Sums charges and payments in cents with explicit overflow detection.</summary>
    private static long Debt(IEnumerable<GymSubscriptionEntry> entries) => entries.Aggregate(0L,
        (total, entry) => checked(total + (entry.Kind == "Charge" ? entry.AmountCents : entry.Kind == "Payment" ? -entry.AmountCents : 0)));

    /// <summary>Calculates debt from persistence-aggregated historical amounts without loading the full history.</summary>
    private static long PersistedDebt(GymSubscriptionSnapshot snapshot) => checked(snapshot.ChargeTotalCents - snapshot.PaymentTotalCents);

    /// <summary>Interprets persisted dates as UTC without local time zone conversions.</summary>
    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    /// <summary>Rejects empty names and returns the created gym without exposing its entity.</summary>
    public async Task<GymResponse> AddAsync(CreateGymRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var name = request.Name;
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("A gym name is required.", nameof(name));

        var gym = await repository.AddAsync(new Gym { Name = name.Trim(), IsEnabled = false }, cancellationToken);
        return mapper.Map<GymResponse>(gym);
    }

    /// <summary>Validates bounds and returns a page of all persisted gyms.</summary>
    public async Task<GymListResponse> ListAsync(GymDirectoryRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var offset = ValidatePage(new GymListRequest { Page = request.Page, PageSize = request.PageSize });
        var sort = request.Sort switch
        {
            null or "" => GymListSort.Id,
            "name" => GymListSort.Name,
            "status" => GymListSort.Status,
            "price" => GymListSort.Price,
            _ => throw new ArgumentException("Invalid gym list sort.", nameof(request)),
        };
        var descending = request.Direction switch
        {
            null or "" or "asc" => false,
            "desc" => true,
            _ => throw new ArgumentException("Invalid gym list sort direction.", nameof(request)),
        };
        var result = sort == GymListSort.Id && !descending
            ? await repository.ListAsync(offset, request.PageSize, cancellationToken)
            : await repository.ListSortedAsync(offset, request.PageSize, sort, descending, cancellationToken);
        return new GymListResponse(mapper.Map<GymResponse[]>(result.Items), request.Page, request.PageSize, result.TotalCount);
    }

    /// <summary>Validates the selected gym and returns only pending administrator identifiers and emails.</summary>
    public async Task<PendingAdministratorListResponse?> ListPendingAdministratorsAsync(int gymId, GymListRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        var offset = ValidatePage(request);
        var result = await repository.ListPendingAdministratorsAsync(gymId, offset, request.PageSize, cancellationToken);
        return result is null ? null : new PendingAdministratorListResponse(
            mapper.Map<PendingAdministratorResponse[]>(result.Items), request.Page, request.PageSize, result.TotalCount);
    }

    /// <summary>Requires positive pages, bounded sizes and representable offsets without overflow.</summary>
    private static int ValidatePage(GymListRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.Page);
        if (request.PageSize < 1 || request.PageSize > 100)
            throw new ArgumentOutOfRangeException(nameof(request.PageSize));
        var offset = ((long)request.Page - 1) * request.PageSize;
        if (offset > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(request.Page));
        return (int)offset;
    }
}
