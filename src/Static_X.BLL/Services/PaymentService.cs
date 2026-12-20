using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AutoMapper;
using BLL.DTOs.Payments;
using BLL.DTOs.Students;
using BLL.Exceptions;
using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;
using DAL.Repositories.Models;
using Entity;
using Microsoft.AspNetCore.DataProtection;

namespace BLL;

/// <summary>Validates manual payments and calculates coverage and prices using the Buenos Aires calendar.</summary>
public sealed partial class PaymentService : IPaymentService
{
    private readonly IPaymentRepository repository;
    private readonly TimeProvider time;
    private readonly IMapper mapper;
    private readonly IDataProtector protector;

    /// <summary>Receives persistence, clock, mapping and durable preview protection.</summary>
    public PaymentService(IPaymentRepository repository, TimeProvider time, IMapper mapper, IDataProtectionProvider protection)
    {
        this.repository = repository; this.time = time; this.mapper = mapper;
        protector = protection.CreateProtector("Static-X.PaymentPreview.v1");
    }

    /// <summary>Gets the business date independently of the server time zone.</summary>
    private DateOnly Today() => PaymentCoveragePolicy.BusinessDate(time.GetUtcNow());

    /// <summary>Validates selected administrator scope and pages registrations for today or, with the latest scope, across all days.</summary>
    public async Task<RecentPaymentPageResponse> RecentAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        RecentPaymentRequest request, CancellationToken cancellationToken)
    {
        if (gymId <= 0 || role != AccountRole.GymAdmin || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 ||
            membershipRevision == Guid.Empty) throw new UnauthorizedAccessException();
        ArgumentNullException.ThrowIfNull(request);
        if (request.Page < 1 || request.PageSize is < 1 or > 100 || (long)(request.Page - 1) * request.PageSize > int.MaxValue)
            throw new ArgumentException("Invalid recent payment pagination.", nameof(request));

        var latest = string.Equals(request.Scope, "latest", StringComparison.OrdinalIgnoreCase);
        if (!latest && !string.Equals(request.Scope, "today", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Invalid recent payment scope.", nameof(request));

        var today = Today();
        var fromUtc = latest ? DateTimeOffset.MinValue : PaymentCoveragePolicy.BusinessDayStartUtc(today);
        var toUtc = latest ? DateTimeOffset.MaxValue : PaymentCoveragePolicy.BusinessDayStartUtc(today.AddDays(1));
        var result = await repository.RecentAsync(gymId, actorId, membershipRevision, fromUtc, toUtc,
            (request.Page - 1) * request.PageSize, request.PageSize, cancellationToken);
        return new RecentPaymentPageResponse(today, mapper.Map<RecentPaymentResponse[]>(result.Items), request.Page,
            request.PageSize, result.TotalCount);
    }

    /// <summary>Calculates today's registered collections and expected cash for the selected administrator.</summary>
    public async Task<CashPreviewResponse> CashPreviewAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        CancellationToken cancellationToken)
    {
        if (gymId <= 0 || role != AccountRole.GymAdmin || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 ||
            membershipRevision == Guid.Empty) throw new UnauthorizedAccessException();

        var today = Today();
        var rows = await repository.CashPreviewAsync(gymId, actorId, membershipRevision, PaymentCoveragePolicy.BusinessDayStartUtc(today),
            PaymentCoveragePolicy.BusinessDayStartUtc(today.AddDays(1)), cancellationToken);
        var byMethod = rows.ToDictionary(row => row.Method);
        var methods = Enum.GetValues<PaymentMethod>().Select(method =>
        {
            var row = byMethod.GetValueOrDefault(method);
            return new PaymentCollectionMethodResponse(method, row?.ValidCount ?? 0, row?.ValidCents ?? 0, row?.VoidCount ?? 0, row?.VoidCents ?? 0);
        }).ToArray();
        return new CashPreviewResponse(today, methods, byMethod.GetValueOrDefault(PaymentMethod.Cash)?.ValidCents ?? 0);
    }

    /// <summary>Summarizes active records and estimated renewals using a single reference business date.</summary>
    public async Task<PaymentSummaryResponse> SummaryAsync(int gymId, AccountRole role, CancellationToken cancellationToken)
    {
        Staff(gymId, role);
        var today = Today();
        var nextMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(1);
        var result = await repository.SummaryAsync(gymId, today, today.AddDays(8), nextMonth, cancellationToken);
        return new PaymentSummaryResponse(today, result.ActiveStudents, result.NoValidPayment, result.Expired, result.DueSoon,
            result.Current, result.RenewalCount, result.RenewalCents);
    }

    /// <summary>Requires an administrator and bounded inclusive dates to report collections and voids by payment method.</summary>
    public async Task<PaymentCollectionResponse> CollectionsAsync(int gymId, AccountRole role, PaymentCollectionRequest request, CancellationToken cancellationToken)
    {
        Staff(gymId, role);
        if (role != AccountRole.GymAdmin) throw new UnauthorizedAccessException();
        ArgumentNullException.ThrowIfNull(request);
        if (request.From is null || request.To is null || request.From == default(DateOnly) || request.To == default(DateOnly) ||
            request.To < request.From || request.To.Value.DayNumber - request.From.Value.DayNumber >= 366)
            throw new ArgumentException("Provide an inclusive paid-on range of 1..366 days.");
        var today = Today();
        var rows = await repository.CollectionsAsync(gymId, request.From.Value, request.To.Value, cancellationToken);
        var methods = Enum.GetValues<PaymentMethod>().Select(method =>
        {
            var row = rows.SingleOrDefault(r => r.Method == method);
            return new PaymentCollectionMethodResponse(method, row?.ValidCount ?? 0, row?.ValidCents ?? 0, row?.VoidCount ?? 0, row?.VoidCents ?? 0);
        }).ToArray();
        return new PaymentCollectionResponse(today, request.From.Value, request.To.Value, methods);
    }

    /// <summary>Builds a calendar-month series and compares it with the immediately preceding equal-length receipt-date period.</summary>
    public async Task<PaymentCollectionsReportResponse> CollectionsReportAsync(int gymId, AccountRole role, string actorId,
        Guid membershipRevision, PaymentCollectionRequest request, CancellationToken cancellationToken)
    {
        if (gymId <= 0 || role != AccountRole.GymAdmin || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 ||
            membershipRevision == Guid.Empty) throw new UnauthorizedAccessException();
        ArgumentNullException.ThrowIfNull(request);
        if (request.From is not { } from || request.To is not { } to || to < from ||
            to.DayNumber - from.DayNumber >= 366 || from.DayNumber <= to.DayNumber - from.DayNumber + 1)
            throw new ArgumentException("Invalid collections report date range.", nameof(request));

        var previousFrom = from.AddDays(-(to.DayNumber - from.DayNumber + 1));
        var previousTo = from.AddDays(-1);
        var today = Today();
        var rows = await repository.CollectionDaysAsync(gymId, actorId, membershipRevision, previousFrom, to, cancellationToken);
        var current = CollectionMethods(rows.Where(row => row.PaidOn >= from));
        var previous = CollectionMethods(rows.Where(row => row.PaidOn < from));
        var months = new List<PaymentCollectionsMonthResponse>();
        for (var start = from; ;)
        {
            var monthEnd = new DateOnly(start.Year, start.Month, DateTime.DaysInMonth(start.Year, start.Month));
            var end = monthEnd < to ? monthEnd : to;
            months.Add(new PaymentCollectionsMonthResponse(start, end,
                CollectionMethods(rows.Where(row => row.PaidOn >= start && row.PaidOn <= end))));
            if (end == to) break;
            start = end.AddDays(1);
        }

        return new PaymentCollectionsReportResponse(new PaymentCollectionResponse(today, from, to, current),
            new PaymentCollectionResponse(today, previousFrom, previousTo, previous),
            current.Sum(method => method.ValidCents) - previous.Sum(method => method.ValidCents), months.ToArray());
    }

    /// <summary>Fills every payment method from daily ledger aggregates, keeping voids separate from collections.</summary>
    private static PaymentCollectionMethodResponse[] CollectionMethods(IEnumerable<PaymentCollectionDay> days)
    {
        var byMethod = days.ToLookup(day => day.Method);
        return Enum.GetValues<PaymentMethod>().Select(method =>
        {
            var rows = byMethod[method];
            return new PaymentCollectionMethodResponse(method, rows.Sum(row => row.ValidCount), rows.Sum(row => row.ValidCents),
                rows.Sum(row => row.VoidCount), rows.Sum(row => row.VoidCents));
        }).ToArray();
    }

    /// <summary>Requires a selected gym administrator and validates the transaction query independently of HTTP.</summary>
    public async Task<PaymentTransactionPageResponse> TransactionsAsync(int gymId, AccountRole role, PaymentTransactionRequest request,
        CancellationToken cancellationToken)
    {
        if (gymId <= 0 || role != AccountRole.GymAdmin) throw new UnauthorizedAccessException();
        ArgumentNullException.ThrowIfNull(request);
        if (request.From is not { } from || request.To is not { } to || from == default || to == default ||
            to < from || to.DayNumber - from.DayNumber >= 366)
            throw new ArgumentException("Provide an inclusive paid-on range of 1..366 days.", nameof(request));

        if (request.Page < 1 || request.PageSize is < 1 or > 100 || (long)(request.Page - 1) * request.PageSize > int.MaxValue ||
            request.StudentName?.Length > 320 || request.PaymentId is <= 0 ||
            (request.Method is { } method && !Enum.IsDefined(method)))
            throw new ArgumentException("Invalid payment transaction query.", nameof(request));

        var sort = request.Sort switch
        {
            null or "" or "paidOn" => PaymentTransactionSort.PaidOn,
            "registered" => PaymentTransactionSort.RegisteredAt,
            "receipt" => PaymentTransactionSort.Receipt,
            "student" => PaymentTransactionSort.Student,
            "method" => PaymentTransactionSort.Method,
            "amount" => PaymentTransactionSort.Amount,
            _ => throw new ArgumentException("Invalid payment transaction sort.", nameof(request))
        };
        var descending = request.Direction switch
        {
            null or "" or "desc" => true,
            "asc" => false,
            _ => throw new ArgumentException("Invalid payment transaction sort direction.", nameof(request))
        };

        bool? isVoid = request.VoidState switch
        {
            "all" => null,
            "valid" => false,
            "voided" => true,
            _ => throw new ArgumentException("Invalid payment void state.", nameof(request))
        };
        var studentName = string.IsNullOrWhiteSpace(request.StudentName) ? null : request.StudentName.Trim();
        var offset = (request.Page - 1) * request.PageSize;
        var result = await repository.TransactionsAsync(gymId, from, to, request.Method, isVoid, studentName,
            request.PaymentId, sort, descending, offset, request.PageSize, cancellationToken);
        return new PaymentTransactionPageResponse(mapper.Map<PaymentTransactionResponse[]>(result.Items),
            request.Page, request.PageSize, result.TotalCount, result.ValidCount, result.ValidCents, result.VoidCount, result.VoidCents);
    }

    /// <summary>Methods accepted for new payments; Card stays readable only on historical ledger rows.</summary>
    public static readonly IReadOnlySet<PaymentMethod> AcceptedMethods = new HashSet<PaymentMethod> { PaymentMethod.Cash, PaymentMethod.Transfer };

    /// <summary>Requires staff authority and a valid trusted gym.</summary>
    private static void Staff(int gymId, AccountRole role)
    {
        if (gymId <= 0 || role is not (AccountRole.GymAdmin or AccountRole.Trainer)) throw new UnauthorizedAccessException();
    }

    /// <summary>Validates opaque operator and account identifiers.</summary>
    private static void Actor(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 450) throw new ArgumentException("Invalid account identifier.");
    }

    /// <summary>Validates pagination bounds without overflow.</summary>
    private static int Offset(PaymentListRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Page < 1 || request.PageSize is < 1 or > 100 || (long)(request.Page - 1) * request.PageSize > int.MaxValue ||
            request.Search?.Length > 320 || (request.Status.HasValue && !Enum.IsDefined(request.Status.Value))) throw new ArgumentException("Invalid payment query.");
        return (request.Page - 1) * request.PageSize;
    }

    /// <summary>Validates the payment date and method and requires an active record with a historical price.</summary>
    private async Task<PaymentSnapshot> ValidateAsync(int gymId, int studentId, DateOnly paidOn, PaymentMethod method, CancellationToken cancellationToken)
    {
        if (studentId <= 0 || paidOn == default || !Enum.IsDefined(method)) throw new ArgumentException("Invalid payment date or method.");
        if (!AcceptedMethods.Contains(method))
            throw new PaymentRejectedException(PaymentRejectionReason.MethodNotAccepted, "Only cash and transfer are accepted for new payments.");
        if (paidOn > Today()) throw new PaymentRejectedException(PaymentRejectionReason.PaidOnOutOfRange, "Payment date is in the future.");
        var snapshot = await repository.SnapshotAsync(gymId, studentId, paidOn, cancellationToken) ?? throw new KeyNotFoundException();
        if (!snapshot.Student.IsActive) throw new PaymentRejectedException(PaymentRejectionReason.StudentInactive, "The student ficha must be active.");
        if (snapshot.Price is null) throw new PaymentRejectedException(PaymentRejectionReason.TariffMissing, "Configure an initial tariff covering the payment date.");
        if (snapshot.LastPayment is not null && paidOn < snapshot.LastPayment.PaidOn)
            throw new PaymentRejectedException(PaymentRejectionReason.PaidOnOutOfRange, "Payment date precedes the last payment.");
        return snapshot;
    }

    /// <summary>Builds a thirty-day extension while preserving the continuous interval start.</summary>
    private static Payment Terms(PaymentSnapshot snapshot, DateOnly paidOn, PaymentMethod method)
    {
        var prior = snapshot.LastPayment;
        var start = prior is not null && prior.CoverageEndExclusive > paidOn ? prior.CoverageEndExclusive : paidOn;
        return new Payment
        {
            GymId = snapshot.Student.GymId,
            StudentId = snapshot.Student.Id,
            Sequence = checked(snapshot.Student.PaymentRevision + 1),
            PreviousPaymentId = prior?.Id,
            PriceId = snapshot.Price!.Id,
            AmountCents = snapshot.Price!.AmountCents,
            PaidOn = paidOn,
            Method = method,
            ExtensionStart = start,
            CoverageStart = prior is not null && prior.CoverageEndExclusive >= paidOn ? prior.CoverageStart : paidOn,
            CoverageEndExclusive = start.AddDays(30)
        };
    }

    /// <summary>Binds confirmation to the actor, business date, revision and calculated terms.</summary>
    private string Confirmation(Payment payment, string actorId, long revision) =>
        FormattableString.Invariant($"{payment.GymId}|{payment.StudentId}|{actorId}|{revision}|{payment.PriceId}|{payment.AmountCents}|{payment.PaidOn:yyyy-MM-dd}|{(int)payment.Method}|{payment.CoverageStart:yyyy-MM-dd}|{payment.ExtensionStart:yyyy-MM-dd}|{payment.CoverageEndExclusive:yyyy-MM-dd}|{Today():yyyy-MM-dd}");

    /// <summary>Prepares trusted terms and protects their revision against client tampering.</summary>
    public async Task<PaymentPreviewResponse> PreviewAsync(int gymId, AccountRole role, string actorId, int studentId, PaymentPreviewRequest request, CancellationToken cancellationToken)
    {
        Staff(gymId, role); Actor(actorId); ArgumentNullException.ThrowIfNull(request);
        var snapshot = await ValidateAsync(gymId, studentId, request.PaidOn, request.Method, cancellationToken);
        var terms = Terms(snapshot, request.PaidOn, request.Method);
        return new PaymentPreviewResponse(snapshot.Student.PaymentRevision, terms.AmountCents, terms.ExtensionStart, terms.CoverageStart, terms.CoverageEndExclusive,
            protector.Protect(Confirmation(terms, actorId, snapshot.Student.PaymentRevision)));
    }

    /// <summary>Replays identical keys or records a current confirmation without accepting a client price.</summary>
    public async Task<PaymentResponse> RegisterAsync(int gymId, AccountRole role, string actorId, int studentId, RegisterPaymentRequest request, CancellationToken cancellationToken)
    {
        Staff(gymId, role); Actor(actorId); ArgumentNullException.ThrowIfNull(request);
        if (studentId <= 0 || string.IsNullOrWhiteSpace(request.IdempotencyKey) || request.IdempotencyKey.Length > 128 ||
            string.IsNullOrWhiteSpace(request.PreviewToken) || request.PreviewToken.Length > 4096) throw new ArgumentException("Invalid confirmation.");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(FormattableString.Invariant($"{actorId}|{studentId}|{request.PaidOn:yyyy-MM-dd}|{(int)request.Method}|{request.PreviewToken}"))));
        var replay = await ReplayAsync(gymId, actorId, request.IdempotencyKey, fingerprint, cancellationToken);
        if (replay is not null) return replay;
        try
        {
            var snapshot = await ValidateAsync(gymId, studentId, request.PaidOn, request.Method, cancellationToken);
            var payment = Terms(snapshot, request.PaidOn, request.Method);
            string confirmation;
            try { confirmation = protector.Unprotect(request.PreviewToken); }
            catch (CryptographicException) { throw new PaymentRejectedException(PaymentRejectionReason.StalePreview, "Invalid preview. Request a new preview."); }
            if (confirmation != Confirmation(payment, actorId, snapshot.Student.PaymentRevision))
                throw new PaymentRejectedException(PaymentRejectionReason.StalePreview, "Stale preview. Request a new preview.");
            payment.ActorId = actorId; payment.IdempotencyKey = request.IdempotencyKey; payment.RequestFingerprint = fingerprint; payment.CreatedAt = time.GetUtcNow();
            Payment registered;
            // The repository rechecks the observed state under the gym lock; any change there means the preview is stale.
            try { registered = await repository.RegisterAsync(payment, snapshot.Student.PaymentRevision, Today(), cancellationToken); }
            catch (InvalidOperationException exception)
            { throw new PaymentRejectedException(PaymentRejectionReason.StalePreview, "Payment state changed. Request a new preview.", exception); }
            return ConfirmationResponse(registered);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or PaymentRejectedException)
        {
            // Another identical request may have committed between the first replay lookup and snapshot validation.
            replay = await ReplayAsync(gymId, actorId, request.IdempotencyKey, fingerprint, cancellationToken);
            if (replay is not null) return replay;
            throw;
        }
    }

    /// <summary>Replays only the persisted request with the same actor and confirmed content.</summary>
    private async Task<PaymentResponse?> ReplayAsync(int gymId, string actorId, string key, string fingerprint, CancellationToken cancellationToken)
    {
        var replay = await repository.FindReplayAsync(gymId, key, cancellationToken);
        if (replay is null) return null;
        if (replay.ActorId != actorId || replay.RequestFingerprint != fingerprint) throw new PaymentRejectedException(PaymentRejectionReason.IdempotencyConflict, "Idempotency key already used with different confirmation.");
        return ConfirmationResponse(replay);
    }

    /// <summary>Adds the persisted UTC registration timestamp only to the staff confirmation response.</summary>
    private PaymentResponse ConfirmationResponse(Payment payment)
    {
        var response = mapper.Map<PaymentResponse>(payment);
        response.RegisteredAt = payment.CreatedAt.ToUniversalTime();
        return response;
    }

    /// <summary>Allows an administrator to set the initial price or schedule a new price for tomorrow.</summary>
    public async Task<PassPriceResponse> SetPriceAsync(int gymId, AccountRole role, string actorId, SetPassPriceRequest request, CancellationToken cancellationToken)
    {
        Staff(gymId, role); if (role != AccountRole.GymAdmin) throw new UnauthorizedAccessException(); Actor(actorId); ArgumentNullException.ThrowIfNull(request);
        if (request.AmountCents is <= 0 or > 10000000000) throw new ArgumentException("Price must be 1..10000000000 ARS cents.");
        var initial = (await repository.PricesAsync(gymId, cancellationToken)).Count == 0;
        var effective = initial ? request.InitialEffectiveFrom ?? throw new ArgumentException("Initial effective date is required.") : Today().AddDays(1);
        if (initial && (effective == default || effective > Today()) || !initial && request.InitialEffectiveFrom.HasValue) throw new ArgumentException("Invalid effective date.");
        var price = new GymPassPrice { GymId = gymId, AmountCents = request.AmountCents, EffectiveFrom = effective, CreatedBy = actorId, CreatedAt = time.GetUtcNow() };
        return mapper.Map<PassPriceResponse>(await repository.SetPriceAsync(price, initial, cancellationToken));
    }

    /// <summary>Gets historical and scheduled prices for gym staff.</summary>
    public async Task<IReadOnlyList<PassPriceResponse>> PricesAsync(int gymId, AccountRole role, CancellationToken cancellationToken)
    { Staff(gymId, role); return mapper.Map<PassPriceResponse[]>(await repository.PricesAsync(gymId, cancellationToken)); }

    /// <summary>Requires an administrator and a bounded reason before voiding the latest valid payment.</summary>
    public Task<bool> VoidAsync(int gymId, AccountRole role, string actorId, int studentId, long paymentId, VoidPaymentRequest request, CancellationToken cancellationToken)
    {
        Staff(gymId, role); if (role != AccountRole.GymAdmin) throw new UnauthorizedAccessException(); Actor(actorId); ArgumentNullException.ThrowIfNull(request);
        if (studentId <= 0 || paymentId <= 0 || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 500) throw new ArgumentException("A void reason of 1..500 characters is required.");
        return repository.VoidAsync(gymId, studentId, paymentId, actorId, request.Reason.Trim(), time.GetUtcNow(), cancellationToken);
    }

    /// <summary>Calculates status for the specified business date and separates the current price from historical amounts.</summary>
    private PaymentStudentResponse Summary(PaymentSnapshot snapshot, DateOnly today)
    {
        var last = snapshot.LastPayment; var through = last?.CoverageEndExclusive.AddDays(-1);
        var status = PaymentCoveragePolicy.Status(last?.CoverageEndExclusive, today);
        return new PaymentStudentResponse(snapshot.Student.Id, snapshot.Student.FirstName + " " + snapshot.Student.LastName, snapshot.Student.IsActive, snapshot.Price?.AmountCents,
            last is null ? null : mapper.Map<PaymentResponse>(last), today, through, last?.CoverageEndExclusive, status);
    }

    /// <summary>Returns the paged gym table with filters validated independently of HTTP.</summary>
    public async Task<PaymentListResponse> ListAsync(int gymId, AccountRole role, PaymentListRequest request, CancellationToken cancellationToken)
    {
        Staff(gymId, role); var skip = Offset(request);
        var today = Today();
        var result = await repository.ListAsync(gymId, string.IsNullOrWhiteSpace(request.Search) ? null : request.Search.Trim(), request.Status, request.Active, today, skip, request.PageSize, cancellationToken);
        return new PaymentListResponse(result.Items.Select(snapshot => Summary(snapshot, today)).ToArray(), request.Page, request.PageSize, result.TotalCount);
    }

    /// <summary>Resolves the caller's own record exclusively through an explicit link and the Student role.</summary>
    private Task<Student?> OwnAsync(int gymId, AccountRole role, string accountId, CancellationToken cancellationToken)
    {
        if (gymId <= 0 || role != AccountRole.Student) throw new UnauthorizedAccessException(); Actor(accountId);
        return repository.FindOwnAsync(gymId, accountId, cancellationToken);
    }

    /// <summary>Counts the authenticated Student's own payment history for pagination.</summary>
    public async Task<int> OwnHistoryCountAsync(int gymId, AccountRole role, string actorId, CancellationToken cancellationToken)
    {
        Actor(actorId);
        if (role != AccountRole.Student) throw new UnauthorizedAccessException();
        var studentId = (await OwnAsync(gymId, role, actorId, cancellationToken))?.Id ?? throw new KeyNotFoundException();
        return await repository.HistoryCountAsync(gymId, studentId, cancellationToken);
    }

    /// <summary>Gets paged history and rejects filters exclusive to the student table.</summary>
    public async Task<IReadOnlyList<PaymentResponse>> HistoryAsync(int gymId, AccountRole role, string actorId, int? studentId, PaymentListRequest request, CancellationToken cancellationToken)
    {
        Actor(actorId); var skip = Offset(request);
        if (request.Search is not null || request.Status.HasValue)
            throw new ArgumentException("Payment history supports pagination only.", nameof(request));
        if (role == AccountRole.Student)
        {
            if (studentId.HasValue) throw new UnauthorizedAccessException();
            studentId = (await OwnAsync(gymId, role, actorId, cancellationToken))?.Id ?? throw new KeyNotFoundException();
        }
        else Staff(gymId, role);
        if (studentId is null or <= 0) throw new ArgumentException("Invalid student identifier.");
        if (await repository.SnapshotAsync(gymId, studentId.Value, Today(), cancellationToken) is null) throw new KeyNotFoundException();
        var rows = await repository.HistoryAsync(gymId, studentId.Value, skip, request.PageSize, cancellationToken);
        var responses = mapper.Map<PaymentResponse[]>(rows);
        if (role != AccountRole.Student)
        {
            var actorIds = rows.Select(row => row.ActorId).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToArray();
            var names = (await repository.PersonNamesAsync(actorIds, cancellationToken))
                .GroupBy(person => person.Id).ToDictionary(group => group.Key, group => RegistrarName(group.First()));
            for (var index = 0; index < rows.Count; index++)
            {
                responses[index].Audit = new PaymentAuditResponse(rows[index].ActorId, rows[index].CreatedAt, rows[index].VoidedBy, rows[index].VoidedAt,
                    rows[index].VoidReason, names.GetValueOrDefault(rows[index].ActorId));
            }
        }
        return responses;
    }

    /// <summary>Builds the registrar label from first and last name, falling back to the email.</summary>
    public static string? RegistrarName(DAL.IdentityAccount person)
    {
        var fullName = $"{person.FirstName?.Trim()} {person.LastName?.Trim()}".Trim();
        if (fullName.Length > 0) return fullName;
        return string.IsNullOrWhiteSpace(person.Email) ? null : person.Email.Trim();
    }

    /// <summary>Returns the caller's own record without inferring identity from the contact email.</summary>
    public async Task<StudentResponse?> OwnProfileAsync(int gymId, AccountRole role, string accountId, CancellationToken cancellationToken)
    { var student = await OwnAsync(gymId, role, accountId, cancellationToken); return student is null ? null : mapper.Map<StudentResponse>(student); }

    /// <summary>Queries the caller's persisted coverage state on every request.</summary>
    public async Task<PaymentStudentResponse?> OwnCoverageAsync(int gymId, AccountRole role, string accountId, CancellationToken cancellationToken)
    {
        var student = await OwnAsync(gymId, role, accountId, cancellationToken);
        if (student is null) return null;
        var snapshot = await repository.SnapshotAsync(gymId, student.Id, Today(), cancellationToken);
        return snapshot is null ? null : Summary(snapshot, Today());
    }

    /// <summary>Requires an active record and current persisted coverage without changing authentication or cookies.</summary>
    public async Task<bool> HasCoverageAsync(int gymId, string accountId, CancellationToken cancellationToken)
    {
        var summary = await OwnCoverageAsync(gymId, AccountRole.Student, accountId, cancellationToken);
        return summary is { Active: true } && PaymentCoveragePolicy.IsCurrent(summary.Status) &&
            PaymentCoveragePolicy.HasStarted(summary.LastPayment!.CoverageStart, Today());
    }
}
