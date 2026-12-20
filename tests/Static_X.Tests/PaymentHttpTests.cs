using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BLL.DTOs.Payments;
using BLL.Services.Interfaces;
using DAL;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Static_X.Tests;

public sealed class PaymentHttpTests
{
    private const string Transactions = "/api/payments/transactions";
    private const string TransactionPeriod = "?from=2026-11-13&to=2026-11-15";

    [Fact]
    public async Task IncomeExport_ReturnsMonthlyMethodTotalsWithoutVoidsOrStudentDetails()
    {
        const string path = "/api/payments/collections/report/export";
        var period = new { from = "2026-10-25", to = "2026-11-15" };
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var forbidden = await app.PostAsync(trainer, path, period);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var noCsrf = await admin.PostAsJsonAsync(path, period);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        using var reversed = await app.PostAsync(admin, path, new { from = period.to, to = period.from });
        Assert.Equal(HttpStatusCode.BadRequest, reversed.StatusCode);

        async Task<PaymentResponse> RegisterAsync()
        {
            using var response = await app.PostAsync(admin, "/api/payments/students/1", await app.ConfirmationAsync(admin));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<PaymentResponse>())!;
        }

        var valid = await RegisterAsync();
        var second = await RegisterAsync();
        using var voided = await app.PostAsync(admin, $"/api/payments/students/1/{second.Id}/void", new { reason = "Correction" });
        Assert.Equal(HttpStatusCode.NoContent, voided.StatusCode);
        using var export = await app.PostAsync(admin, path, period);
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.True(export.Headers.CacheControl?.NoStore);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", export.Content.Headers.ContentType?.MediaType);
        using var stream = await export.Content.ReadAsStreamAsync();
        using var workbook = new ClosedXML.Excel.XLWorkbook(stream);
        var sheet = workbook.Worksheet("Ingresos");
        Assert.Equal(7, sheet.LastRowUsed()!.RowNumber());
        Assert.Equal(6, sheet.LastColumnUsed()!.ColumnNumber());
        var nonzero = Assert.Single(Enumerable.Range(2, 6), row => sheet.Cell(row, 5).GetDouble() != 0);
        Assert.Equal("01/11/2026", sheet.Cell(nonzero, 2).GetString());
        Assert.Equal("15/11/2026", sheet.Cell(nonzero, 3).GetString());
        Assert.Equal("Efectivo", sheet.Cell(nonzero, 4).GetString());
        Assert.Equal(1, sheet.Cell(nonzero, 5).GetDouble());
        Assert.Equal(valid.AmountCents / 100d, sheet.Cell(nonzero, 6).GetDouble());
        Assert.DoesNotContain(sheet.CellsUsed(), cell => cell.GetString().Contains("Ana Own", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Receipt_UsesSelectedGymAndExplicitStudentOwnershipEvenAfterVoid()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var created = await app.PostAsync(admin, "/api/payments/students/1", await app.ConfirmationAsync(admin));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var payment = (await created.Content.ReadFromJsonAsync<PaymentResponse>())!;
        using var voided = await app.PostAsync(admin, $"/api/payments/students/1/{payment.Id}/void", new { reason = "Private correction" });
        Assert.Equal(HttpStatusCode.NoContent, voided.StatusCode);

        var path = $"/api/student/me/payments/{payment.Id}/receipt";
        using var own = await student.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.True(own.Headers.CacheControl?.NoStore);
        var receipt = await own.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Ana Own", receipt.GetProperty("studentName").GetString());
        Assert.Equal(payment.AmountCents, receipt.GetProperty("amountCents").GetInt64());
        Assert.True(receipt.GetProperty("isVoid").GetBoolean());
        Assert.DoesNotContain("Private correction", receipt.GetRawText());
        using var staff = await admin.GetAsync($"/api/payments/{payment.Id}/receipt");
        Assert.Equal(HttpStatusCode.OK, staff.StatusCode);

        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        (await db.Alumnos.SingleAsync(row => row.Id == 1)).AccountId = null;
        await db.SaveChangesAsync();
        using var denied = await student.GetAsync(path + "?gymId=1&studentId=1");
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData(AccountRole.GymAdmin, HttpStatusCode.OK)]
    [InlineData(AccountRole.Trainer, HttpStatusCode.Forbidden)]
    [InlineData(AccountRole.Student, HttpStatusCode.Forbidden)]
    [InlineData(AccountRole.SuperAdmin, HttpStatusCode.Forbidden)]
    public async Task Transactions_RequireSelectedGymAdmin(AccountRole? role, HttpStatusCode expected)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var client = role is { } value ? await app.LoginAsync(value) :
            app.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var response = await client.GetAsync(Transactions + TransactionPeriod + "&gymId=1&role=GymAdmin");
        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.OK)
        {
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.Empty(TransactionRows(await response.Content.ReadFromJsonAsync<JsonElement>(), 0));
        }
        else
        {
            // Authorization short-circuits before payment middleware and returns no transaction body.
            Assert.Empty(await response.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task Transactions_OrderFilterAndPageOnlyTheSelectedGymsHistory()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var registeredAt = app.Clock.Now;
        var outside = await RecordTransactionAsync(app, admin, 1, "2026-11-12", PaymentMethod.Cash, "outside");
        var backdated = await RecordTransactionAsync(app, admin, 1, "2026-11-13", PaymentMethod.Cash, "backdated");
        var first = await RecordTransactionAsync(app, admin, 1, "2026-11-15", PaymentMethod.Cash, "first");
        var voided = await RecordTransactionAsync(app, admin, 1, "2026-11-15", PaymentMethod.Cash, "voided");
        using var correction = await app.PostAsync(admin, $"/api/payments/students/1/{voided}/void", new { reason = "Internal correction" });
        Assert.Equal(HttpStatusCode.NoContent, correction.StatusCode);

        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.GymMemberships.Add(new GymMembership { AccountId = "GymAdmin", GymId = 2, Role = AccountRole.GymAdmin, IsAccepted = true, IsEnabled = true });
            db.Alumnos.Add(new Student { Id = 3, GymId = 1, FirstName = "Bea", LastName = "Other", Email = "BEA@EXAMPLE.INVALID" });
            await db.SaveChangesAsync();
        }
        var laterIdEarlierDate = await RecordTransactionAsync(app, admin, 3, "2026-11-14", PaymentMethod.Transfer, "earlier");
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            await db.Alumnos.Where(s => s.Id == 1).ExecuteUpdateAsync(s => s.SetProperty(x => x.FirstName, "Anabel").SetProperty(x => x.IsActive, false));
            var storedRegistration = registeredAt.ToOffset(TimeSpan.FromHours(-3));
            await db.Payments.Where(p => p.Id == voided).ExecuteUpdateAsync(p => p.SetProperty(x => x.CreatedAt, storedRegistration));
        }
        using var unselected = await app.LoginAsync(AccountRole.GymAdmin);
        using var requiresSelection = await unselected.GetAsync(Transactions + TransactionPeriod + "&gymId=1");
        using var selectOther = await app.PostAsync(admin, "/api/account/memberships/select", new { gymId = 2 });
        Assert.Equal(HttpStatusCode.OK, selectOther.StatusCode);
        using var price = await app.PostAsync(admin, "/api/payments/prices", new { amountCents = 999, initialEffectiveFrom = "2026-11-01" });
        Assert.Equal(HttpStatusCode.OK, price.StatusCode);
        var foreign = await RecordTransactionAsync(app, admin, 2, "2026-11-15", PaymentMethod.Cash, "foreign");
        using var selectFirst = await app.PostAsync(admin, "/api/account/memberships/select", new { gymId = 1 });
        Assert.Equal(HttpStatusCode.OK, selectFirst.StatusCode);

        var path = Transactions + TransactionPeriod;
        app.Fault.Commands.Clear();
        using var response = await admin.GetAsync(path + "&pageSize=2&gymId=2");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var page = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(new[] { "items", "page", "pageSize", "totalCount", "validCents", "validCount", "voidCents", "voidCount" }, page.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(1, page.GetProperty("page").GetInt32());
        Assert.Equal(2, page.GetProperty("pageSize").GetInt32());
        var rows = TransactionRows(page, 4, voided, first);
        var row = rows[0];
        Assert.Equal(new[] { "amountCents", "id", "isVoid", "method", "paidOn", "registeredAt", "studentId", "studentName" },
            row.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(1, row.GetProperty("studentId").GetInt32());
        Assert.Equal("Anabel Own", row.GetProperty("studentName").GetString());
        Assert.Equal("2026-11-15", row.GetProperty("paidOn").GetString());
        Assert.Equal(registeredAt, row.GetProperty("registeredAt").GetDateTimeOffset());
        Assert.Equal(TimeSpan.Zero, row.GetProperty("registeredAt").GetDateTimeOffset().Offset);
        Assert.Equal((int)PaymentMethod.Cash, row.GetProperty("method").GetInt32());
        Assert.Equal(100099, row.GetProperty("amountCents").GetInt64());
        Assert.True(row.GetProperty("isVoid").GetBoolean());
        Assert.False(rows[1].GetProperty("isVoid").GetBoolean());

        var next = await GetTransactionsAsync(admin, path + "&page=2&pageSize=2");
        Assert.Equal(2, next.GetProperty("page").GetInt32());
        var nextRows = TransactionRows(next, 4, laterIdEarlierDate, backdated);
        Assert.Equal("2026-11-13", nextRows[1].GetProperty("paidOn").GetString());
        Assert.Equal(registeredAt, nextRows[1].GetProperty("registeredAt").GetDateTimeOffset());
        Assert.Equal(4, app.Fault.Commands.Count(command => command.Contains("\"Payments\"", StringComparison.Ordinal)));
        Assert.Empty(TransactionRows(await GetTransactionsAsync(admin, path + "&page=3&pageSize=2"), 4));
        app.Fault.Commands.Clear();
        TransactionRows(await GetTransactionsAsync(admin, path + "&voidState=all"), 4, voided, first, laterIdEarlierDate, backdated);
        Assert.Equal(2, app.Fault.Commands.Count(command => command.Contains("\"Payments\"", StringComparison.Ordinal)));
        TransactionRows(await GetTransactionsAsync(admin, path + "&voidState=valid"), 3, first, laterIdEarlierDate, backdated);
        TransactionRows(await GetTransactionsAsync(admin, path + "&voidState=voided"), 1, voided);
        TransactionRows(await GetTransactionsAsync(admin, path + "&method=Transfer"), 1, laterIdEarlierDate);
        TransactionRows(await GetTransactionsAsync(admin, path + "&sort=registered"), 4, laterIdEarlierDate, voided, first, backdated);
        TransactionRows(await GetTransactionsAsync(admin, path + "&sort=registered&direction=asc"), 4, backdated, first, voided, laterIdEarlierDate);
        TransactionRows(await GetTransactionsAsync(admin, path + "&sort=receipt&direction=asc&pageSize=1"), 4, backdated);
        TransactionRows(await GetTransactionsAsync(admin, path + "&sort=student&direction=asc"), 4, backdated, first, voided, laterIdEarlierDate);
        TransactionRows(await GetTransactionsAsync(admin, path + "&sort=method&direction=desc"), 4, laterIdEarlierDate, voided, first, backdated);
        var totals = await GetTransactionsAsync(admin, path + "&pageSize=1");
        Assert.Equal((3, 300297L, 1, 100099L), (totals.GetProperty("validCount").GetInt32(), totals.GetProperty("validCents").GetInt64(),
            totals.GetProperty("voidCount").GetInt32(), totals.GetProperty("voidCents").GetInt64()));
        var filteredTotals = await GetTransactionsAsync(admin, path + "&method=Transfer");
        Assert.Equal((1, 0L), (filteredTotals.GetProperty("validCount").GetInt32(), filteredTotals.GetProperty("voidCents").GetInt64()));
        Assert.Equal(0, (await GetTransactionsAsync(admin, path + "&studentName=nobody")).GetProperty("validCount").GetInt32());
        TransactionRows(await GetTransactionsAsync(admin, path + "&studentName=%20nabel%20O%20"), 3, voided, first, backdated);
        TransactionRows(await GetTransactionsAsync(admin, path + $"&paymentId={first}"), 1, first);
        var combined = await GetTransactionsAsync(admin, path + $"&method=1&voidState=valid&studentName=nabel&paymentId={backdated}");
        Assert.Equal(20, combined.GetProperty("pageSize").GetInt32());
        TransactionRows(combined, 1, backdated);
        TransactionRows(await GetTransactionsAsync(admin, path + $"&method=1&voidState=valid&studentName=nabel&paymentId={voided}"), 0);
        TransactionRows(await GetTransactionsAsync(admin, path + $"&paymentId={outside}"), 0);
        TransactionRows(await GetTransactionsAsync(admin, path + $"&paymentId={foreign}&gymId=2"), 0);
        using var switchAgain = await app.PostAsync(admin, "/api/account/memberships/select", new { gymId = 2 });
        Assert.Equal(HttpStatusCode.OK, switchAgain.StatusCode);
        TransactionRows(await GetTransactionsAsync(admin, path + "&gymId=1"), 1, foreign);
        Assert.Equal(HttpStatusCode.Forbidden, requiresSelection.StatusCode);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("?from=2026-11-15", true)]
    [InlineData("?to=2026-11-15", true)]
    [InlineData("?from=invalid&to=2026-11-15", true)]
    [InlineData("?from=0001-01-01&to=0001-01-01", false)]
    [InlineData("?from=2026-11-16&to=2026-11-15", false)]
    [InlineData("?from=9998-12-30&to=9999-12-31", false)]
    [InlineData(TransactionPeriod + "&method=0", true)]
    [InlineData(TransactionPeriod + "&method=unknown", true)]
    [InlineData(TransactionPeriod + "&voidState=unknown", false)]
    [InlineData(TransactionPeriod + "&voidState=", false)]
    [InlineData(TransactionPeriod + "&sort=createdAt", false)]
    [InlineData(TransactionPeriod + "&sort=registered&direction=up", false)]
    [InlineData(TransactionPeriod + "&paymentId=0", false)]
    [InlineData(TransactionPeriod + "&paymentId=-1", false)]
    [InlineData(TransactionPeriod + "&paymentId=9223372036854775808", true)]
    [InlineData(TransactionPeriod + "&page=0", false)]
    [InlineData(TransactionPeriod + "&pageSize=0", false)]
    [InlineData(TransactionPeriod + "&pageSize=101", false)]
    [InlineData(TransactionPeriod + "&page=2147483647&pageSize=2", false)]
    public async Task Transactions_InvalidQueriesReturnSafeBadRequestWithoutChangingHistoryOrRevision(string query, bool bindingError)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        const string history = "/api/payments/students/1";
        var paymentId = await RecordTransactionAsync(app, admin, 1, "2026-11-15", PaymentMethod.Cash, "unchanged");
        var before = await admin.GetFromJsonAsync<JsonElement>(history);
        var revisionBefore = await TransactionRevisionAsync(app, admin);

        using var response = await admin.GetAsync(Transactions + query);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(400, error.GetProperty("status").GetInt32());
        Assert.Equal(bindingError ? "La solicitud contiene datos no válidos." : "La solicitud de pago no es válida.", error.GetProperty("title").GetString());
        Assert.False(error.TryGetProperty("detail", out _));
        if (bindingError)
            Assert.All(error.GetProperty("errors").EnumerateObject(), entry =>
                Assert.All(entry.Value.EnumerateArray(), message => Assert.Equal("El valor proporcionado no es válido.", message.GetString())));
        var after = await admin.GetFromJsonAsync<JsonElement>(history);
        Assert.Equal(paymentId, Assert.Single(after.EnumerateArray()).GetProperty("id").GetInt64());
        Assert.True(JsonElement.DeepEquals(before, after));
        Assert.Equal(revisionBefore, await TransactionRevisionAsync(app, admin));
    }

    [Fact]
    public async Task Transactions_AcceptDateAndPageBoundsAndRejectOverlongName()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        TransactionRows(await GetTransactionsAsync(admin, Transactions + "?from=9998-12-31&to=9999-12-31&pageSize=100"), 0);
        TransactionRows(await GetTransactionsAsync(admin, Transactions + "?from=9999-12-31&to=9999-12-31&page=2147483647&pageSize=1"), 0);
        TransactionRows(await GetTransactionsAsync(admin, Transactions + TransactionPeriod + "&studentName=" + new string('a', 320)), 0);
        using var rejected = await admin.GetAsync(Transactions + TransactionPeriod + "&studentName=" + new string('a', 321));
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.True(rejected.Headers.CacheControl?.NoStore);
        var problem = await rejected.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("La solicitud de pago no es válida.", problem.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Recent_RejectsUnknownScopeWithSafeBadRequest()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var invalid = await admin.GetAsync("/api/payments/recent?scope=forever");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task Transactions_ServiceIndependentlyRejectsUntrustedScopeAndInvalidEnum()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var scope = app.Factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IPaymentService>();
        var request = new PaymentTransactionRequest { From = new DateOnly(2026, 11, 15), To = new DateOnly(2026, 11, 15) };
        app.Fault.Commands.Clear();
        foreach (var role in new[] { AccountRole.Trainer, AccountRole.Student, AccountRole.SuperAdmin })
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.TransactionsAsync(1, role, request, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.TransactionsAsync(0, AccountRole.GymAdmin, request, default));
        request.Method = (PaymentMethod)0;
        await Assert.ThrowsAsync<ArgumentException>(() => service.TransactionsAsync(1, AccountRole.GymAdmin, request, default));
        Assert.Empty(app.Fault.Commands);
    }

    private static async Task<long> RecordTransactionAsync(PaymentHttpApp app, HttpClient staff, int studentId, string paidOn, PaymentMethod method, string key)
    {
        var path = $"/api/payments/students/{studentId}";
        using var preview = await app.PostAsync(staff, path + "/preview", new { paidOn, method });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var terms = await preview.Content.ReadFromJsonAsync<JsonElement>();
        using var saved = await app.PostAsync(staff, path, new { paidOn, method, previewToken = terms.GetProperty("previewToken").GetString(), idempotencyKey = key });
        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);
        return (await saved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64();
    }

    private static async Task<JsonElement> GetTransactionsAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static JsonElement[] TransactionRows(JsonElement page, int count, params long[] ids)
    {
        Assert.Equal(count, page.GetProperty("totalCount").GetInt32());
        var rows = page.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(ids, rows.Select(r => r.GetProperty("id").GetInt64()));
        return rows;
    }

    private static async Task<long> TransactionRevisionAsync(PaymentHttpApp app, HttpClient staff)
    {
        using var preview = await app.PostAsync(staff, "/api/payments/students/1/preview", new { paidOn = "2026-11-15", method = PaymentMethod.Cash });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        return (await preview.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("revision").GetInt64();
    }

    [Theory]
    [InlineData(AccountRole.GymAdmin, HttpStatusCode.OK, HttpStatusCode.OK)]
    [InlineData(AccountRole.Trainer, HttpStatusCode.OK, HttpStatusCode.Forbidden)]
    [InlineData(AccountRole.Student, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)]
    [InlineData(AccountRole.SuperAdmin, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)]
    public async Task Analytics_RoleMatrixUsesAuthenticatedGym(AccountRole role, HttpStatusCode summary, HttpStatusCode collections)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var client = await app.LoginAsync(role);
        var response = await client.GetAsync("/api/payments/summary?gymId=2");
        Assert.Equal(summary, response.StatusCode);
        Assert.Equal(collections, (await client.GetAsync("/api/payments/collections?from=2026-11-15&to=2026-11-15&gymId=2")).StatusCode);
        if (summary == HttpStatusCode.OK)
        {
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(1, json.GetProperty("activeStudents").GetInt32());
            Assert.Equal(1, json.GetProperty("noValidPayment").GetInt32());
            Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("?from=2026-11-15")]
    [InlineData("?to=2026-11-15")]
    [InlineData("?from=2026-11-16&to=2026-11-15")]
    [InlineData("?from=2025-01-01&to=2026-11-15")]
    [InlineData("?from=invalid&to=2026-11-15")]
    public async Task Analytics_CollectionsRejectsMissingMalformedReversedAndExcessiveRange(string query)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var client = await app.LoginAsync(AccountRole.GymAdmin);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/payments/collections" + query)).StatusCode);
    }

    [Fact]
    public async Task Analytics_AnonymousRequiresAuthentication()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var client = app.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/payments/summary")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/payments/collections?from=2026-11-15&to=2026-11-15")).StatusCode);
    }

    [Fact]
    public async Task Analytics_CollectionsReturnsOnlySameGymAggregateContractWithoutPersonalDetails()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var client = await app.LoginAsync(AccountRole.GymAdmin);
        Assert.Equal(HttpStatusCode.Created, (await app.PostAsync(client, "/api/payments/students/1", await app.ConfirmationAsync(client))).StatusCode);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.GymPassPrices.Add(new GymPassPrice { GymId = 2, AmountCents = 999, CreatedBy = "foreign", EffectiveFrom = new DateOnly(2026, 11, 1) });
            await db.SaveChangesAsync();
            db.Payments.Add(new Payment
            {
                GymId = 2,
                StudentId = 2,
                PriceId = (await db.GymPassPrices.SingleAsync(p => p.GymId == 2)).Id,
                Sequence = 1,
                PaidOn = new DateOnly(2026, 11, 15),
                CoverageStart = new DateOnly(2026, 11, 15),
                ExtensionStart = new DateOnly(2026, 11, 15),
                CoverageEndExclusive = new DateOnly(2026, 12, 15),
                AmountCents = 999,
                Method = PaymentMethod.Card,
                ActorId = "foreign",
                IdempotencyKey = "foreign",
                RequestFingerprint = new string('A', 64)
            });
            await db.SaveChangesAsync();
        }
        var response = await client.GetAsync("/api/payments/collections?from=2026-11-15&to=2026-11-15&gymId=2");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(new[] { "businessDate", "currency", "from", "methods", "to", "validCents", "validCount", "voidCents", "voidCount" }, json.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(100099, json.GetProperty("validCents").GetInt64());
        Assert.Equal(1, json.GetProperty("validCount").GetInt32());
        Assert.Equal(0, json.GetProperty("voidCount").GetInt32());
        Assert.Equal(3, json.GetProperty("methods").GetArrayLength());
        foreach (var method in json.GetProperty("methods").EnumerateArray())
            Assert.Equal(new[] { "method", "validCents", "validCount", "voidCents", "voidCount" }, method.EnumerateObject().Select(p => p.Name).Order());
    }

    [Fact]
    public async Task SameCookie_ObservesPaymentExpiryVoidAndDefaultGateWhileSelfAndSecurityRemainAvailable()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var student = await app.LoginAsync(AccountRole.Student);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        await AssertSelfAllowed(student);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/test/payment-probe")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/test/payment-probe-alternate")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/test/payment-probe")).StatusCode);
        var request = await app.ConfirmationAsync(admin);
        var registered = await app.PostAsync(admin, "/api/payments/students/1", request);
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        Assert.EndsWith("/api/payments/students/1", registered.Headers.Location!.ToString());
        var payment = (await registered.Content.ReadFromJsonAsync<PaymentResponse>())!;
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync("/test/payment-probe")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync("/test/payment-probe-alternate")).StatusCode);
        app.Clock.Now = new DateTimeOffset(2026, 12, 15, 3, 0, 0, TimeSpan.Zero);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/test/payment-probe")).StatusCode);
        await AssertSelfAllowed(student);
        app.Clock.Now = new DateTimeOffset(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(HttpStatusCode.NoContent, (await app.PostAsync(admin, $"/api/payments/students/1/{payment.Id}/void", new { reason = "Internal correction" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/test/payment-probe")).StatusCode);
        var history = await student.GetStringAsync("/api/student/me/payments");
        Assert.Contains("\"isVoid\":true", history);
        Assert.DoesNotContain("Internal correction", history);
        Assert.DoesNotContain("voidedBy", history, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Created, (await app.PostAsync(admin, "/api/payments/students/1", request)).StatusCode);
        using var scope = app.Factory.Services.CreateScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<StaticXDbContext>().Payments.CountAsync());
        Assert.Equal(HttpStatusCode.NoContent, (await app.PostAsync(student, "/api/account/logout", null)).StatusCode);
    }

    [Fact]
    public async Task CoverageInfrastructureFailure_Returns503WithoutLogoutOrFakeNoPayments()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var student = await app.LoginAsync(AccountRole.Student);
        app.Fault.FailReads = true;
        var response = await student.GetAsync("/test/payment-probe");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.DoesNotContain("NoPayments", await response.Content.ReadAsStringAsync());
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync("/api/account/me")).StatusCode);
        app.Fault.FailReads = false;
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/test/payment-probe")).StatusCode);
    }

    [Theory]
    [InlineData(AccountRole.GymAdmin)]
    [InlineData(AccountRole.Trainer)]
    public async Task Staff_RegisterHistoryAndTableAreTenantScopedAndCsrfProtected(AccountRole role)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var staff = await app.LoginAsync(role);
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.PostAsJsonAsync("/api/payments/students/1/preview", new { paidOn = "2026-11-15", method = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.PostAsync(staff, "/api/payments/students/2/preview", new { paidOn = "2026-11-15", method = 1, gymId = 2 })).StatusCode);
        var request = await app.ConfirmationAsync(staff);
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.PostAsJsonAsync("/api/payments/students/1", request)).StatusCode);
        var saved = await app.PostAsync(staff, "/api/payments/students/1", request);
        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);
        var payment = (await saved.Content.ReadFromJsonAsync<PaymentResponse>())!;
        Assert.Equal(100099, payment.AmountCents);
        Assert.Single((await staff.GetFromJsonAsync<PaymentResponse[]>("/api/payments/students/1"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync("/api/payments/students/2?gymId=2")).StatusCode);
        var table = (await staff.GetFromJsonAsync<PaymentListResponse>("/api/payments?search=Ana&pageSize=1&gymId=2"))!;
        Assert.Equal(1, table.TotalCount);
        Assert.Equal(1, Assert.Single(table.Items).StudentId);
        Assert.Equal(role == AccountRole.GymAdmin ? HttpStatusCode.BadRequest : HttpStatusCode.Forbidden,
            (await staff.PostAsJsonAsync($"/api/payments/students/1/{payment.Id}/void", new { reason = "correction" })).StatusCode);
        var expected = role == AccountRole.GymAdmin ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden;
        Assert.Equal(expected, (await app.PostAsync(staff, $"/api/payments/students/1/{payment.Id}/void", new { reason = "correction" })).StatusCode);
        Assert.Equal(role == AccountRole.GymAdmin ? HttpStatusCode.OK : HttpStatusCode.Forbidden,
            (await app.PostAsync(staff, "/api/payments/prices", new { amountCents = 200000 })).StatusCode);
    }

    [Fact]
    public async Task Staff_TableActiveFilterKeepsOnlyMatchingFichasAndCountsThem()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var staff = await app.LoginAsync(AccountRole.GymAdmin);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.Alumnos.AddRange(new Student { Id = 3, GymId = 1, FirstName = "Bea", LastName = "Active", Email = "BEA@EXAMPLE.INVALID" },
                new Student { Id = 4, GymId = 1, FirstName = "Zoe", LastName = "Inactive", Email = "ZOE@EXAMPLE.INVALID", IsActive = false });
            await db.SaveChangesAsync();
        }
        var status = (int)PaymentStatus.NoPayments;
        var all = (await staff.GetFromJsonAsync<PaymentListResponse>($"/api/payments?status={status}"))!;
        Assert.Equal(3, all.TotalCount);
        var active = (await staff.GetFromJsonAsync<PaymentListResponse>($"/api/payments?status={status}&active=true&pageSize=1"))!;
        Assert.Equal(2, active.TotalCount);
        Assert.True(Assert.Single(active.Items).Active);
        var inactive = (await staff.GetFromJsonAsync<PaymentListResponse>($"/api/payments?status={status}&active=false"))!;
        Assert.Equal(4, Assert.Single(inactive.Items).StudentId);
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.GetAsync("/api/payments?active=maybe")).StatusCode);
    }

    [Fact]
    public async Task StaffConfirmation_ReturnsPersistedUtcReceiptTimestampOnRegistrationAndExactReplayOnly()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var staff = await app.LoginAsync(AccountRole.Trainer);
        using var student = await app.LoginAsync(AccountRole.Student);
        const string historyPath = "/api/payments/students/1";
        var registeredAt = new DateTimeOffset(2026, 11, 16, 14, 23, 45, TimeSpan.Zero);
        app.Clock.Now = registeredAt;
        var paidOn = new DateOnly(2026, 11, 15);
        using var previewResponse = await app.PostAsync(staff, historyPath + "/preview", new { paidOn, method = PaymentMethod.Cash });
        Assert.Equal(HttpStatusCode.OK, previewResponse.StatusCode);
        var preview = await previewResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(preview.TryGetProperty("registeredAt", out _));
        var request = new RegisterPaymentRequest
        {
            PaidOn = paidOn,
            Method = PaymentMethod.Cash,
            PreviewToken = preview.GetProperty("previewToken").GetString()!,
            IdempotencyKey = Guid.NewGuid().ToString("N")
        };

        using var registered = await app.PostAsync(staff, historyPath, request);
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        Assert.Equal(new Uri(staff.BaseAddress!, historyPath), registered.Headers.Location);
        var receipt = await registered.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(receipt.TryGetProperty("registeredAt", out var timestamp), "Confirmation must include registeredAt.");
        Assert.Equal(registeredAt, timestamp.GetDateTimeOffset());
        Assert.Equal(TimeSpan.Zero, timestamp.GetDateTimeOffset().Offset);
        Assert.Equal("2026-11-15", receipt.GetProperty("paidOn").GetString());
        Assert.Equal(
            new[] { "amountCents", "coverageEndExclusive", "coverageStart", "currency", "extensionStart", "id", "isVoid", "method", "paidOn", "priceId", "registeredAt", "sequence" },
            receipt.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        var paymentId = receipt.GetProperty("id").GetInt64();
        Assert.True(paymentId > 0);

        app.Clock.Now = registeredAt.AddDays(1);
        using var replayed = await app.PostAsync(staff, historyPath, request);
        Assert.Equal(HttpStatusCode.Created, replayed.StatusCode);
        Assert.Equal(registered.Headers.Location, replayed.Headers.Location);
        var replay = await replayed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(JsonElement.DeepEquals(receipt, replay), "An exact replay must return the original receipt.");

        var history = await staff.GetFromJsonAsync<JsonElement>(historyPath);
        var row = Assert.Single(history.EnumerateArray());
        Assert.Equal(paymentId, row.GetProperty("id").GetInt64());
        Assert.False(row.TryGetProperty("registeredAt", out _));
        var audit = row.GetProperty("audit");
        Assert.Equal("Trainer", audit.GetProperty("actorId").GetString());
        Assert.Equal(registeredAt, audit.GetProperty("createdAt").GetDateTimeOffset());

        var table = await staff.GetFromJsonAsync<JsonElement>("/api/payments");
        var tablePayment = Assert.Single(table.GetProperty("items").EnumerateArray()).GetProperty("lastPayment");
        Assert.Equal(paymentId, tablePayment.GetProperty("id").GetInt64());
        Assert.False(tablePayment.TryGetProperty("registeredAt", out _));
        var ownHistory = await student.GetFromJsonAsync<JsonElement>("/api/student/me/payments");
        var ownPayment = Assert.Single(ownHistory.EnumerateArray());
        Assert.Equal(paymentId, ownPayment.GetProperty("id").GetInt64());
        Assert.False(ownPayment.TryGetProperty("registeredAt", out _));
        Assert.False(ownPayment.TryGetProperty("audit", out _));
        var ownCount = await student.GetFromJsonAsync<JsonElement>("/api/student/me/payments/count");
        Assert.Equal(1, ownCount.GetProperty("totalCount").GetInt32());
        var coverage = await student.GetFromJsonAsync<JsonElement>("/api/student/me/coverage");
        var coveragePayment = coverage.GetProperty("lastPayment");
        Assert.Equal(paymentId, coveragePayment.GetProperty("id").GetInt64());
        Assert.False(coveragePayment.TryGetProperty("registeredAt", out _));
    }

    [Theory]
    [InlineData(AccountRole.Student)]
    [InlineData(AccountRole.SuperAdmin)]
    public async Task StudentAndGlobal_HaveNoStaffPaymentAuthority(AccountRole role)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var client = await app.LoginAsync(role);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/payments")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/payments/prices")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/payments/students/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.PostAsync(client, "/api/payments/prices", new { amountCents = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.PostAsync(client, "/api/payments/students/1/preview", new { paidOn = "2026-11-15", method = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.PostAsync(client, "/api/payments/students/1", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.PostAsync(client, "/api/payments/students/1/1/void", new { reason = "test" })).StatusCode);
        if (role == AccountRole.SuperAdmin) Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/student/me/profile")).StatusCode);
    }

    [Fact]
    public async Task MissingOrIncorrectLink_DoesNotAdoptFichaByMatchingEmail()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var student = await app.LoginAsync(AccountRole.Student);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            await db.Alumnos.Where(s => s.Id == 1).ExecuteUpdateAsync(s => s.SetProperty(x => x.AccountId, (string?)null));
        }
        foreach (var url in new[] { "/api/student/me/profile", "/api/student/me/coverage", "/api/student/me/payments" })
            Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/test/payment-probe")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync("/api/account/me")).StatusCode);
    }

    [Fact]
    public async Task RegisterFailure_RollsBackRevisionAndLedgerAndCanRetryOriginalPreview()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var staff = await app.LoginAsync(AccountRole.Trainer);
        var request = await app.ConfirmationAsync(staff);
        app.Fault.FailInserts = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await app.PostAsync(staff, "/api/payments/students/1", request)).StatusCode);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            Assert.Empty(await db.Payments.ToArrayAsync());
            Assert.Equal(0, (await db.Alumnos.SingleAsync(s => s.Id == 1)).PaymentRevision);
        }
        app.Fault.FailInserts = false;
        Assert.Equal(HttpStatusCode.Created, (await app.PostAsync(staff, "/api/payments/students/1", request)).StatusCode);
    }

    [Fact]
    public async Task StalePreviewAndDifferentKeyPayload_Return409NotSilentRepricingOrExtension()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var staff = await app.LoginAsync(AccountRole.Trainer);
        var first = await app.ConfirmationAsync(staff);
        var stale = await app.ConfirmationAsync(staff);
        Assert.Equal(HttpStatusCode.Created, (await app.PostAsync(staff, "/api/payments/students/1", first)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await app.PostAsync(staff, "/api/payments/students/1", stale)).StatusCode);
        first.Method = PaymentMethod.Transfer;
        Assert.Equal(HttpStatusCode.Conflict, (await app.PostAsync(staff, "/api/payments/students/1", first)).StatusCode);
    }

    [Fact]
    public async Task Receipt_ExposesExtensionStartOfTheRenewalSeparatelyFromContiguousCoverageStart()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        Assert.Equal(HttpStatusCode.Created, (await app.PostAsync(admin, "/api/payments/students/1", await app.ConfirmationAsync(admin))).StatusCode);
        using var renewal = await app.PostAsync(admin, "/api/payments/students/1", await app.ConfirmationAsync(admin));
        Assert.Equal(HttpStatusCode.Created, renewal.StatusCode);
        var paymentId = (await renewal.Content.ReadFromJsonAsync<PaymentResponse>())!.Id;

        foreach (var (client, path) in new[] { (admin, $"/api/payments/{paymentId}/receipt"), (student, $"/api/student/me/payments/{paymentId}/receipt") })
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var receipt = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("2026-11-15", receipt.GetProperty("coverageStart").GetString());
            Assert.Equal("2026-12-15", receipt.GetProperty("extensionStart").GetString());
            Assert.Equal("2027-01-14", receipt.GetProperty("coverageEndExclusive").GetString());
        }
    }

    [Theory]
    [InlineData("2026-10-31", HttpStatusCode.Conflict, "urn:static-x:payment-tariff-missing")]
    [InlineData("2026-11-16", HttpStatusCode.BadRequest, "urn:static-x:payment-date-out-of-range")]
    public async Task Preview_RejectionsCarrySpecificProblemTypeAndSafeSpanishTitle(string paidOn, HttpStatusCode status, string type)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var staff = await app.LoginAsync(AccountRole.Trainer);
        await AssertRejectionAsync(await app.PostAsync(staff, "/api/payments/students/1/preview", new { paidOn, method = 1 }), status, type);
    }

    [Fact]
    public async Task Preview_RejectsDateBeforeLastValidPaymentAndInactiveStudentWithSpecificProblemTypes()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var staff = await app.LoginAsync(AccountRole.Trainer);
        Assert.Equal(HttpStatusCode.Created, (await app.PostAsync(staff, "/api/payments/students/1", await app.ConfirmationAsync(staff))).StatusCode);
        await AssertRejectionAsync(await app.PostAsync(staff, "/api/payments/students/1/preview", new { paidOn = "2026-11-14", method = 1 }),
            HttpStatusCode.BadRequest, "urn:static-x:payment-date-out-of-range");

        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            await db.Alumnos.Where(row => row.Id == 1).ExecuteUpdateAsync(row => row.SetProperty(s => s.IsActive, false));
        }
        await AssertRejectionAsync(await app.PostAsync(staff, "/api/payments/students/1/preview", new { paidOn = "2026-11-15", method = 1 }),
            HttpStatusCode.Conflict, "urn:static-x:payment-student-inactive");
    }

    [Fact]
    public async Task ActiveFichaWithoutAccount_IsListedAndCanBePreviewedAndPaidWhileInactiveOneIsRejected()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.Alumnos.AddRange(new Student { Id = 5, GymId = 1, FirstName = "Pura", LastName = "Ficha", Email = "FICHA@EXAMPLE.INVALID" },
                new Student { Id = 6, GymId = 1, FirstName = "Baja", LastName = "Ficha", Email = "BAJA@EXAMPLE.INVALID", IsActive = false });
            await db.SaveChangesAsync();
        }

        var picker = (await admin.GetFromJsonAsync<PaymentListResponse>("/api/payments?active=true&pageSize=100"))!;
        Assert.Contains(picker.Items, item => item.StudentId == 5);
        using var previewResponse = await app.PostAsync(admin, "/api/payments/students/5/preview", new { paidOn = "2026-11-15", method = 1 });
        Assert.Equal(HttpStatusCode.OK, previewResponse.StatusCode);
        var preview = (await previewResponse.Content.ReadFromJsonAsync<PaymentPreviewResponse>())!;
        using var created = await app.PostAsync(admin, "/api/payments/students/5", new RegisterPaymentRequest { PaidOn = new DateOnly(2026, 11, 15),
            Method = PaymentMethod.Cash, PreviewToken = preview.PreviewToken, IdempotencyKey = Guid.NewGuid().ToString("N") });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        await AssertRejectionAsync(await app.PostAsync(admin, "/api/payments/students/6/preview", new { paidOn = "2026-11-15", method = 1 }),
            HttpStatusCode.Conflict, "urn:static-x:payment-student-inactive");

        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            Assert.True(await db.Payments.AnyAsync(payment => payment.StudentId == 5 && payment.VoidedAt == null));
            Assert.False(await db.Payments.AnyAsync(payment => payment.StudentId == 6));
            Assert.Null((await db.Alumnos.AsNoTracking().SingleAsync(s => s.Id == 5)).AccountId);
        }
    }

    [Fact]
    public async Task DeletedFicha_LeavesThePickerAndCannotBePaid_ButItsPaymentHistoryStillRenders()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.Alumnos.Add(new Student { Id = 5, GymId = 1, FirstName = "Borrada", LastName = "Ficha", Email = "BORRADA@EXAMPLE.INVALID" });
            await db.SaveChangesAsync();
        }
        using var previewResponse = await app.PostAsync(admin, "/api/payments/students/5/preview", new { paidOn = "2026-11-15", method = 1 });
        var preview = (await previewResponse.Content.ReadFromJsonAsync<PaymentPreviewResponse>())!;
        using var created = await app.PostAsync(admin, "/api/payments/students/5", new RegisterPaymentRequest { PaidOn = new DateOnly(2026, 11, 15),
            Method = PaymentMethod.Cash, PreviewToken = preview.PreviewToken, IdempotencyKey = Guid.NewGuid().ToString("N") });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using (var scope = app.Factory.Services.CreateScope())
        {
            var repository = new global::DAL.Repositories.Implementation.StudentRepository(scope.ServiceProvider.GetRequiredService<StaticXDbContext>());
            Assert.True(await repository.DeleteUnlinkedAsync(1, 5, CancellationToken.None));
        }

        var picker = (await admin.GetFromJsonAsync<PaymentListResponse>("/api/payments?pageSize=100"))!;
        Assert.DoesNotContain(picker.Items, item => item.StudentId == 5);
        using var rejected = await app.PostAsync(admin, "/api/payments/students/5/preview", new { paidOn = "2026-11-16", method = 1 });
        Assert.NotEqual(HttpStatusCode.OK, rejected.StatusCode);
        var history = await admin.GetFromJsonAsync<JsonElement>(Transactions + TransactionPeriod);
        Assert.Contains(history.GetProperty("items").EnumerateArray(), item => item.GetProperty("studentId").GetInt32() == 5 &&
            item.GetProperty("studentName").GetString() == "Borrada Ficha");
        using (var scope = app.Factory.Services.CreateScope())
            Assert.True(await scope.ServiceProvider.GetRequiredService<StaticXDbContext>().Payments.AnyAsync(p => p.StudentId == 5 && p.VoidedAt == null));
    }

    [Fact]
    public async Task Register_StaleOrInvalidPreviewAndReusedKeyCarrySpecificProblemTypes()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var staff = await app.LoginAsync(AccountRole.Trainer);
        var first = await app.ConfirmationAsync(staff);
        var stale = await app.ConfirmationAsync(staff);
        var tampered = await app.ConfirmationAsync(staff);
        tampered.PreviewToken = "not-a-protected-preview";
        Assert.Equal(HttpStatusCode.Created, (await app.PostAsync(staff, "/api/payments/students/1", first)).StatusCode);
        await AssertRejectionAsync(await app.PostAsync(staff, "/api/payments/students/1", stale), HttpStatusCode.Conflict, "urn:static-x:payment-preview-stale");
        await AssertRejectionAsync(await app.PostAsync(staff, "/api/payments/students/1", tampered), HttpStatusCode.Conflict, "urn:static-x:payment-preview-stale");
        first.Method = PaymentMethod.Transfer;
        await AssertRejectionAsync(await app.PostAsync(staff, "/api/payments/students/1", first), HttpStatusCode.Conflict, "urn:static-x:payment-idempotency-conflict");
    }

    [Fact]
    public async Task PlanStudent_IsChargedGeneralTariffIgnoringLegacyPlanPriceAndStalePreviewAfterTariffChangeIsRejected()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var staff = await app.LoginAsync(AccountRole.GymAdmin);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var plan = new GymPlan { GymId = 1, Name = "Legacy plan" };
            db.Add(new StudentGymPlan { GymId = 1, StudentId = 1, Plan = plan });
            await db.SaveChangesAsync();
            db.GymPassPrices.Add(new GymPassPrice { GymId = 1, PlanId = plan.Id, AmountCents = 55500, CreatedBy = "legacy", EffectiveFrom = new DateOnly(2026, 11, 10) });
            await db.SaveChangesAsync();
        }

        using var preview = await app.PostAsync(staff, "/api/payments/students/1/preview", new { paidOn = "2026-11-15", method = 1 });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        Assert.Equal(100099, (await preview.Content.ReadFromJsonAsync<PaymentPreviewResponse>())!.AmountCents);
        using (var first = await app.PostAsync(staff, "/api/payments/students/1", await app.ConfirmationAsync(staff)))
        {
            Assert.Equal(HttpStatusCode.Created, first.StatusCode);
            Assert.Equal(100099, (await first.Content.ReadFromJsonAsync<PaymentResponse>())!.AmountCents);
        }

        var stale = await app.ConfirmationAsync(staff);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.GymPassPrices.Add(new GymPassPrice { GymId = 1, AmountCents = 120000, CreatedBy = "admin", EffectiveFrom = new DateOnly(2026, 11, 15) });
            await db.SaveChangesAsync();
        }
        await AssertRejectionAsync(await app.PostAsync(staff, "/api/payments/students/1", stale), HttpStatusCode.Conflict, "urn:static-x:payment-preview-stale");

        using var registered = await app.PostAsync(staff, "/api/payments/students/1", await app.ConfirmationAsync(staff));
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        Assert.Equal(120000, (await registered.Content.ReadFromJsonAsync<PaymentResponse>())!.AmountCents);
    }

    /// <summary>Asserts the status, machine-readable problem type and a non-empty title that never leaks internal diagnostics.</summary>
    private static async Task AssertRejectionAsync(HttpResponseMessage response, HttpStatusCode status, string type)
    {
        using (response)
        {
            Assert.Equal(status, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(type, problem.GetProperty("type").GetString());
            var title = problem.GetProperty("title").GetString();
            Assert.False(string.IsNullOrWhiteSpace(title));
            foreach (var internalText in new[] { "Request a new preview", "Idempotency", "tariff", "ficha must", "precedes", "Payment state" })
                Assert.DoesNotContain(internalText, title, StringComparison.Ordinal);
            Assert.False(problem.TryGetProperty("detail", out _), "Internal exception text must not be exposed.");
        }
    }

    [Fact]
    public async Task Void_PaymentOfAnotherStudentOrMissing_Returns404WithoutVoiding()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.Alumnos.Add(new Student { Id = 3, GymId = 1, FirstName = "Bea", LastName = "Same", Email = "BEA@EXAMPLE.INVALID" });
            await db.SaveChangesAsync();
        }
        using var created = await app.PostAsync(admin, "/api/payments/students/1", await app.ConfirmationAsync(admin));
        var paymentId = (await created.Content.ReadFromJsonAsync<PaymentResponse>())!.Id;

        foreach (var path in new[]
        {
            $"/api/payments/students/3/{paymentId}/void",
            $"/api/payments/students/2/{paymentId}/void",
            "/api/payments/students/1/999999/void",
            "/api/payments/students/999/999999/void"
        })
            Assert.Equal(HttpStatusCode.NotFound, (await app.PostAsync(admin, path, new { reason = "Corrección" })).StatusCode);

        using var scopeAfter = app.Factory.Services.CreateScope();
        var after = scopeAfter.ServiceProvider.GetRequiredService<StaticXDbContext>();
        Assert.Null((await after.Payments.AsNoTracking().SingleAsync()).VoidedAt);
        Assert.Equal(1, (await after.Alumnos.AsNoTracking().SingleAsync(s => s.Id == 1)).PaymentRevision);
    }

    [Fact]
    public async Task Void_OwnPaymentThatIsNotTheLatestValid_Returns409()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var first = await app.PostAsync(admin, "/api/payments/students/1", await app.ConfirmationAsync(admin));
        var firstId = (await first.Content.ReadFromJsonAsync<PaymentResponse>())!.Id;
        using var renewal = await app.PostAsync(admin, "/api/payments/students/1", await app.ConfirmationAsync(admin));
        var renewalId = (await renewal.Content.ReadFromJsonAsync<PaymentResponse>())!.Id;

        Assert.Equal(HttpStatusCode.Conflict, (await app.PostAsync(admin, $"/api/payments/students/1/{firstId}/void", new { reason = "Corrección" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await app.PostAsync(admin, $"/api/payments/students/1/{renewalId}/void", new { reason = "Corrección" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await app.PostAsync(admin, $"/api/payments/students/1/{renewalId}/void", new { reason = "Corrección" })).StatusCode);
    }

    [Fact]
    public async Task ClientPriceRoleGymAndDuration_CannotOverrideTrustedTerms_AndFractionalTariffIsRejected()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        Assert.Equal(HttpStatusCode.BadRequest, (await app.PostAsync(admin, "/api/payments/prices", new { amountCents = 1.5m })).StatusCode);
        var request = await app.ConfirmationAsync(admin);
        var response = await app.PostAsync(admin, "/api/payments/students/1", new
        {
            request.PaidOn,
            request.Method,
            request.PreviewToken,
            request.IdempotencyKey,
            amountCents = 1,
            priceId = 999,
            gymId = 2,
            role = "SuperAdmin",
            days = 365
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var payment = (await response.Content.ReadFromJsonAsync<PaymentResponse>())!;
        Assert.Equal(100099, payment.AmountCents);
        Assert.Equal(new DateOnly(2026, 12, 15), payment.CoverageEndExclusive);
        Assert.Equal("ARS", payment.Currency);
    }

    [Fact]
    public async Task Table_DatabaseCountOrderingPaginationAndThreeQueriesDoNotGrowPerRow()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.Alumnos.AddRange(new Student { Id = 3, GymId = 1, FirstName = "Bea", LastName = "Before", Email = "BEA@EXAMPLE.INVALID" },
            new Student { Id = 4, GymId = 1, FirstName = "Zoe", LastName = "After", Email = "ZOE@EXAMPLE.INVALID" });
        await db.SaveChangesAsync(); db.ChangeTracker.Clear(); app.Fault.Commands.Clear();
        var page = await scope.ServiceProvider.GetRequiredService<IPaymentService>().ListAsync(1, AccountRole.Trainer,
            new PaymentListRequest { Page = 2, PageSize = 1 }, default);
        Assert.Equal(3, page.TotalCount);
        Assert.Equal(3, Assert.Single(page.Items).StudentId);
        Assert.Equal(3, app.Fault.Commands.Count);
        Assert.Contains("COUNT(*)", app.Fault.Commands[0]);
        Assert.Contains("LIMIT", app.Fault.Commands[1]);
        Assert.Contains("OFFSET", app.Fault.Commands[1]);
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task AnonymousPaymentAndSelfRoutes_RequireAuthentication()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var anonymous = app.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        foreach (var route in new[] { "/api/payments", "/api/payments/prices", "/api/payments/students/1", "/api/student/me/profile", "/api/student/me/coverage", "/api/student/me/payments" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(route)).StatusCode);
    }

    private static async Task AssertSelfAllowed(HttpClient client)
    {
        foreach (var path in new[] { "/api/student/me/profile", "/api/student/me/coverage", "/api/student/me/payments", "/api/account/me", "/api/account/csrf" })
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(path)).StatusCode);
    }
}

// Test-only endpoints deliberately have no coverage exception, including the alternate route.
[ApiController]
[Authorize]
public sealed class PaymentProbeController : ControllerBase
{
    [HttpGet("/test/payment-probe")]
    [HttpGet("/test/payment-probe-alternate")]
    public IActionResult Probe() => Ok();
}

internal sealed class PaymentFault : DbCommandInterceptor
{
    public List<string> Commands { get; } = new List<string>();
    public bool FailReads { get; set; }
    public bool FailInserts { get; set; }
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Commands.Add(command.CommandText);
        if (FailReads && command.CommandText.Contains("\"Payments\"", StringComparison.Ordinal) || FailInserts && command.CommandText.StartsWith("INSERT INTO \"Payments\"", StringComparison.Ordinal))
            throw new IOException("Injected payment persistence failure.");
        return ValueTask.FromResult(result);
    }
}

internal sealed class PaymentHttpApp : IAsyncDisposable
{
    private readonly SqliteConnection connection;
    public WebApplicationFactory<Program> Factory { get; }
    public PaymentClock Clock { get; }
    public PaymentFault Fault { get; }

    private PaymentHttpApp(SqliteConnection connection, WebApplicationFactory<Program> factory, PaymentClock clock, PaymentFault fault)
    { this.connection = connection; Factory = factory; Clock = clock; Fault = fault; }

    public static async Task<PaymentHttpApp> CreateAsync(bool enableDni = true)
    {
        var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True"); await connection.OpenAsync();
        var clock = new PaymentClock(); var fault = new PaymentFault();
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Static-X", "Server=unused;Database=unused;Integrated Security=true")
            .UseSetting("Activation:KeyRingPath", "")
            .UseSetting("StudentDni:LookupKey", enableDni ? Convert.ToBase64String(Enumerable.Repeat((byte)81, 32).ToArray()) : "")
            .ConfigureServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.RemoveAll<DbContextOptions<StaticXDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<StaticXDbContext>>();
                services.AddDbContext<StaticXDbContext>(options => options.UseSqlite(connection).AddInterceptors(fault));
                services.RemoveAll<TimeProvider>(); services.AddSingleton<TimeProvider>(clock);
                // Keep authentication valid across the coverage boundary; cookie expiry is tested separately.
                services.ConfigureApplicationCookie(options => options.ExpireTimeSpan = TimeSpan.FromDays(90));
                services.AddControllers().AddApplicationPart(typeof(PaymentProbeController).Assembly);
            }));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        await db.Database.EnsureCreatedAsync();
        db.Gimnasios.AddRange(new Gym { Id = 1, Name = "First" }, new Gym { Id = 2, Name = "Other" });
        await db.SaveChangesAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>();
        foreach (var role in new[] { AccountRole.GymAdmin, AccountRole.Trainer, AccountRole.Student, AccountRole.SuperAdmin })
        {
            var user = new IdentityAccount
            {
                Id = role.ToString(),
                GymId = role == AccountRole.SuperAdmin ? null : 1,
                Role = role,
                IsPlatformAdministrator = role == AccountRole.SuperAdmin,
                UserName = role.ToString(),
                Email = role + "@example.invalid",
                EmailConfirmed = true
            };
            Assert.True((await users.CreateAsync(user, "CorrectPassword1!")).Succeeded);
            if (role != AccountRole.SuperAdmin)
                db.GymMemberships.Add(new GymMembership { AccountId = user.Id, GymId = 1, Role = role, IsAccepted = true, IsEnabled = true });
        }
        db.Alumnos.AddRange(new Student { Id = 1, GymId = 1, AccountId = "Student", FirstName = "Ana", LastName = "Own", Email = "STUDENT@EXAMPLE.INVALID" },
            new Student { Id = 2, GymId = 2, FirstName = "Ana", LastName = "Foreign", Email = "STUDENT@EXAMPLE.INVALID" });
        await db.SaveChangesAsync();
        await scope.ServiceProvider.GetRequiredService<IPaymentService>().SetPriceAsync(1, AccountRole.GymAdmin, "GymAdmin", new SetPassPriceRequest { AmountCents = 100099, InitialEffectiveFrom = new DateOnly(2026, 11, 1) }, default);
        return new PaymentHttpApp(connection, factory, clock, fault);
    }

    public async Task<HttpClient> LoginAsync(AccountRole role)
    {
        var client = Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var response = await PostAsync(client, "/api/account/login", new { gymId = role == AccountRole.SuperAdmin ? (int?)null : 1, email = role + "@example.invalid", password = "CorrectPassword1!" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    public async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, object? body)
    {
        var token = (await client.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString();
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = body is null ? null : JsonContent.Create(TestDniBodies.WithDni(path, body)) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(request);
    }

    public async Task<RegisterPaymentRequest> ConfirmationAsync(HttpClient staff)
    {
        var result = await PostAsync(staff, "/api/payments/students/1/preview", new { paidOn = "2026-11-15", method = 1 });
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var preview = (await result.Content.ReadFromJsonAsync<PaymentPreviewResponse>())!;
        return new RegisterPaymentRequest { PaidOn = new DateOnly(2026, 11, 15), Method = PaymentMethod.Cash, PreviewToken = preview.PreviewToken, IdempotencyKey = Guid.NewGuid().ToString("N") };
    }

    public async ValueTask DisposeAsync() { await Factory.DisposeAsync(); await connection.DisposeAsync(); }
}
