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

// Valida el nombre del gimnasio y coordina su alta mediante el repositorio
/// <summary>Valida altas y consultas administrativas paginadas y devuelve representaciones públicas seguras.</summary>
public sealed class GymService : IGymService
{
    private readonly IGymRepository repository;
    private readonly IMapper mapper;
    private readonly TimeProvider clock;

    /// <summary>Valida el operador y pagina administradores sin exponer entidades ni credenciales de Identity.</summary>
    public async Task<GymAdministratorListResponse?> ListAdministratorsAsync(int gymId, string actorId, bool isPlatformAdministrator,
        GymListRequest request, CancellationToken cancellationToken = default)
    {
        ValidateOperator(gymId, actorId, isPlatformAdministrator);
        var offset = ValidatePage(request);
        var page = await repository.ListAdministratorsAsync(gymId, actorId, offset, request.PageSize, cancellationToken);
        return page is null ? null : new GymAdministratorListResponse(mapper.Map<GymAdministratorResponse[]>(page.Items),
            page.TotalCount, request.Page, request.PageSize);
    }

    /// <summary>Recibe la persistencia, el mapeador de respuestas y el reloj de las operaciones del gimnasio.</summary>
    public GymService(IGymRepository repository, IMapper mapper, TimeProvider? clock = null)
    {
        this.repository = repository;
        this.mapper = mapper;
        this.clock = clock ?? TimeProvider.System;
    }

    /// <summary>Valida el operador y deriva la deuda vigente sin cobrar ni suspender automáticamente.</summary>
    public async Task<GymSubscriptionResponse?> GetSubscriptionAsync(int gymId, string actorId, bool isPlatformAdministrator,
        GymListRequest request, CancellationToken cancellationToken = default)
    {
        ValidateOperator(gymId, actorId, isPlatformAdministrator);
        var offset = ValidatePage(request);
        var now = clock.GetUtcNow().UtcDateTime;
        var snapshot = await repository.ReadSubscriptionAsync(gymId, actorId, offset, request.PageSize, cancellationToken);
        if (snapshot is null) return null;
        var accrued = Accrue(snapshot, now, actorId);
        var state = snapshot.Subscription;
        var end = state.StartedAtUtc is DateTime anchor && state.NextSequence > 0
            ? GymSubscriptionCalendar.EffectiveBoundary(Utc(anchor), state.NextSequence, TimeSpan.FromTicks(state.PausedTicks))
            : (DateTimeOffset?)null;
        return new GymSubscriptionResponse(gymId, state.StartedAtUtc is null ? "Pending" :
            state.SuspendedAtUtc is not null ? "Suspended" : "Operational", state.MonthlyPriceCents, checked(PersistedDebt(snapshot) + Debt(accrued)), end,
            mapper.Map<GymSubscriptionEntryResponse[]>(snapshot.Entries), snapshot.TotalCount, request.Page, request.PageSize);
    }

    /// <summary>Valida y confirma una operación manual idempotente con un único instante del reloj.</summary>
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

    /// <summary>Exige identidad opaca y autoridad global confiable separadas de los campos del cliente.</summary>
    private static void ValidateOperator(int gymId, string actorId, bool isPlatformAdministrator)
    {
        if (!isPlatformAdministrator) throw new UnauthorizedAccessException();
        if (gymId <= 0 || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 || actorId.Any(char.IsControl))
            throw new ArgumentException("Invalid subscription scope.");
    }

    /// <summary>Calcula el plan financiero sobre el estado bloqueado sin reescribir hechos anteriores.</summary>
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

    /// <summary>Materializa solo períodos alcanzados durante tiempo activo con importes y límites originales inmutables.</summary>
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

    /// <summary>Suma cargos y pagos en centavos con detección explícita de desbordamientos.</summary>
    private static long Debt(IEnumerable<GymSubscriptionEntry> entries) => entries.Aggregate(0L,
        (total, entry) => checked(total + (entry.Kind == "Charge" ? entry.AmountCents : entry.Kind == "Payment" ? -entry.AmountCents : 0)));

    /// <summary>Calcula la deuda de los importes históricos agregados por persistencia sin cargar el historial completo.</summary>
    private static long PersistedDebt(GymSubscriptionSnapshot snapshot) => checked(snapshot.ChargeTotalCents - snapshot.PaymentTotalCents);

    /// <summary>Interpreta fechas persistidas como UTC sin conversiones de zona local.</summary>
    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    /// <summary>Rechaza nombres vacíos y devuelve el gimnasio creado sin exponer su entidad.</summary>
    public async Task<GymResponse> AddAsync(CreateGymRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var name = request.Name;
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("A gym name is required.", nameof(name));

        var gym = await repository.AddAsync(new Gym { Name = name.Trim(), IsEnabled = false }, cancellationToken);
        return mapper.Map<GymResponse>(gym);
    }

    /// <summary>Valida los límites y devuelve una página de todos los gimnasios persistidos.</summary>
    public async Task<GymListResponse> ListAsync(GymListRequest request, CancellationToken cancellationToken = default)
    {
        var offset = ValidatePage(request);
        var result = await repository.ListAsync(offset, request.PageSize, cancellationToken);
        return new GymListResponse(mapper.Map<GymResponse[]>(result.Items), request.Page, request.PageSize, result.TotalCount);
    }

    /// <summary>Valida el gimnasio seleccionado y devuelve únicamente identificadores y correos de administradores pendientes.</summary>
    public async Task<PendingAdministratorListResponse?> ListPendingAdministratorsAsync(int gymId, GymListRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        var offset = ValidatePage(request);
        var result = await repository.ListPendingAdministratorsAsync(gymId, offset, request.PageSize, cancellationToken);
        return result is null ? null : new PendingAdministratorListResponse(
            mapper.Map<PendingAdministratorResponse[]>(result.Items), request.Page, request.PageSize, result.TotalCount);
    }

    /// <summary>Exige páginas positivas, tamaños acotados y desplazamientos representables sin desbordamiento.</summary>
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
