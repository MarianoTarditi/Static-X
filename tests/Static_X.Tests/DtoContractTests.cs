using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using BLL;
using BLL.DTOs.Accounts;
using BLL.DTOs.Activations;
using BLL.DTOs.Classes;
using BLL.DTOs.Gyms;
using BLL.DTOs.Students;
using BLL.DTOs.Payments;
using BLL.DTOs.Reception;
using Entity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Static_X.API.Auth;
using Static_X.API.Controllers;
using Xunit;

namespace Static_X.Tests;

public sealed class DtoContractTests
{
    private static readonly Type[] Contracts =
    [
        typeof(LoginRequest), typeof(AccountResponse), typeof(CsrfResponse), typeof(ChangePasswordRequest),
        typeof(PersonalProfileRequest), typeof(PersonalProfileResponse),
        typeof(AccountSessionResponse),
        typeof(RequestLoginEmailChange), typeof(ConfirmLoginEmailChange),
        typeof(ForgotPasswordRequest), typeof(ForgotPasswordResponse), typeof(ResetPasswordRequest),
        typeof(MembershipResponse), typeof(SelectMembershipRequest), typeof(AcceptMembershipRequest),
        typeof(NotificationListRequest), typeof(NotificationResponse), typeof(NotificationPageResponse),
        typeof(SubmitGymTrialRequest), typeof(GymTrialRequestResponse), typeof(GymTrialRequestPageResponse),
        typeof(PaymentReminderPreviewRequest), typeof(PaymentReminderCandidateResponse), typeof(PaymentReminderPreviewResponse),
        typeof(FeeReminderConsentResponse), typeof(FeeReminderVerificationRequest), typeof(FeeReminderChallengeResponse),
        typeof(RecordReminderSimulationRequest), typeof(ReminderSimulationItemResponse), typeof(ReminderSimulationHistoryResponse),
        typeof(ReminderActivityRequest), typeof(ReminderActivityItemResponse), typeof(ReminderActivityResponse),
        typeof(FeeReminderScheduleSettings),
        typeof(NotificationPreferencesRequest), typeof(NotificationPreferencesResponse),
        typeof(ActivateAccountRequest), typeof(CreateStudentRequest), typeof(UpdateStudentRequest), typeof(StudentDniRequest), typeof(StudentResponse),
        typeof(StudentImportRow), typeof(StudentImportResult), typeof(StudentImportResponse),
        typeof(AssignTrainerRequest), typeof(StudentTrainerResponse),
        typeof(ExportStudentsRequest),
        typeof(CreateAccountRequest), typeof(ProvisionGymRequest), typeof(CreateGymRequest), typeof(GymResponse),
        typeof(StudentListRequest), typeof(StudentListResponse), typeof(ActivationResponse),
        typeof(StudentMovementReportRequest), typeof(StudentMovementReportResponse), typeof(StudentMovementMonthResponse),
        typeof(StudentMovementDetailRequest), typeof(StudentMovementDetailResponse), typeof(StudentMovementDetailPageResponse),
        typeof(StudentRetentionReportResponse), typeof(StudentRetentionPeriodResponse),
        typeof(StudentVisitDeclineRequest), typeof(StudentVisitDeclineResponse), typeof(StudentVisitDeclinePageResponse),
        typeof(StudentRosterRequest), typeof(StudentRosterResponse), typeof(StudentRosterRowResponse), typeof(StudentProfileResponse),
        typeof(DashboardResponse), typeof(DashboardStudentsResponse),
        typeof(GymListRequest), typeof(GymListResponse), typeof(PendingAdministratorResponse), typeof(PendingAdministratorListResponse),
        typeof(GymAdministratorListResponse), typeof(GymAdministratorResponse), typeof(GymSubscriptionRequest),
        typeof(GymSubscriptionResponse), typeof(GymSubscriptionEntryResponse),
        typeof(GymProfileSettingsRequest), typeof(GymProfileSettingsResponse), typeof(GymLogoUpload), typeof(GymLogoResponse),
        typeof(GymPlanRequest), typeof(GymPlanResponse), typeof(StudentGymPlanResponse),
        typeof(ScheduleGymPlanPriceRequest),
        typeof(StudentPaymentSettings),
        typeof(GymSetupRequest), typeof(GymSetupResponse),
        typeof(InviteAccountRequest), typeof(AccountInvitationResponse),
        typeof(BulkStudentInvitationRequest), typeof(BulkStudentInvitationResult),
        typeof(StudentInvitationPreviewRow), typeof(StudentInvitationPreviewResponse),
        typeof(InvitationListRequest), typeof(InvitationListResponse), typeof(InvitationLifecycleResponse),
        typeof(TrainerListRequest), typeof(TrainerListResponse), typeof(TrainerResponse),
        typeof(PaymentPreviewRequest), typeof(RegisterPaymentRequest), typeof(SetPassPriceRequest), typeof(VoidPaymentRequest),
        typeof(PaymentListRequest), typeof(PaymentResponse), typeof(PassPriceResponse), typeof(PaymentPreviewResponse),
        typeof(PaymentStudentResponse), typeof(PaymentListResponse), typeof(PaymentAuditResponse),
        typeof(PaymentSummaryResponse), typeof(PaymentCollectionRequest), typeof(PaymentCollectionResponse), typeof(PaymentCollectionMethodResponse),
        typeof(PaymentCollectionsReportResponse), typeof(PaymentCollectionsMonthResponse),
        typeof(PaymentTransactionRequest), typeof(PaymentTransactionResponse), typeof(PaymentTransactionPageResponse),
        typeof(RecentPaymentRequest), typeof(RecentPaymentResponse), typeof(RecentPaymentPageResponse),
        typeof(CashPreviewResponse),
        typeof(CashClosingRequest), typeof(CashClosingResponse),
        typeof(CashClosingHistoryRequest), typeof(CashClosingPageResponse),
        typeof(PaymentReceiptResponse),
        typeof(ReceptionReceiptResponse), typeof(ReceptionHistoryRequest), typeof(ReceptionHistoryResponse), typeof(ReceptionHistoryItemResponse),
        typeof(RegisterReceptionDeviceRequest), typeof(ReceptionDeviceRegistrationResponse), typeof(ReceptionDeviceResponse),
        typeof(ReceptionOccupantResponse),
        typeof(DayPassPriceSettings), typeof(SellDayPassRequest), typeof(DayPassReceiptResponse),
        typeof(ReceptionOfflineRecordRequest), typeof(ReceptionOfflineReviewRequest), typeof(ReceptionOfflineRecordResponse),
        typeof(ReceptionPassRequest), typeof(ReceptionDniRequest), typeof(ReceptionPassResponse), typeof(ReceptionPassPayload), typeof(ReceptionSummaryResponse),
        typeof(ReceptionGraceSettingsRequest), typeof(ReceptionGraceSettingsResponse),
        typeof(ReceptionReportRequest), typeof(ReceptionReportResponse), typeof(ReceptionReportDayResponse), typeof(ReceptionReportHourResponse),
        typeof(ReceptionReportWeekdayHourResponse),
        typeof(ClassScheduleRequest), typeof(ClassScheduleResponse), typeof(ClassAgendaRequest), typeof(ClassAgendaResponse),
        typeof(StudentClassAgendaItemResponse), typeof(StudentClassAgendaResponse),
        typeof(ClassBookingListRequest), typeof(ClassBookingListResponse), typeof(ClassBookingItemResponse), typeof(ClassWaitlistPositionResponse), typeof(ClassWaitlistOfferResponse),
        typeof(WaitlistWhatsAppStartRequest), typeof(WaitlistWhatsAppStatusResponse), typeof(WaitlistWhatsAppChallengeResponse), typeof(WaitlistWhatsAppInboundProof),
        typeof(ClassWaitlistDispatchSendingIdentity), typeof(ClassWaitlistDispatchStatusRequest),
        typeof(FeeReminderSendingIdentity), typeof(FeeReminderDeliveryStatusRequest),
        typeof(ClassWaitlistAdminPageRequest), typeof(ClassWaitlistAdminPageResponse), typeof(ClassWaitlistAdminEntryResponse), typeof(ClassWaitlistAssignmentRequest),
        typeof(ClassOccupancyResponse), typeof(ClassEnrolleePageRequest), typeof(ClassEnrolleePageResponse), typeof(ClassEnrolleeResponse),
        typeof(ClassAttendanceRequest), typeof(ClassAttendanceItemResponse), typeof(ClassAttendancePageResponse),
        typeof(ClassAttendanceReportRequest), typeof(ClassAttendanceReportResponse), typeof(ClassActivityAttendanceResponse),
        typeof(PublishRoutineRequest), typeof(RoutineAiBriefRequest), typeof(RoutineAiDraftResponse), typeof(RoutineAiSuggestionResponse), typeof(RoutineDraftGeneration), typeof(RoutineDayRequest), typeof(RoutineExerciseRequest),
        typeof(RoutineEnvelopeResponse), typeof(RoutineResponse), typeof(RoutineDayResponse), typeof(RoutineExerciseResponse),
        typeof(RoutineCompletionRequest), typeof(RoutineProgressResponse),
        typeof(CreateVideoRequest), typeof(VideoContentResponse), typeof(VideoListRequest), typeof(VideoListResponse),
        typeof(VideoRangeRequest), typeof(VideoResponse)
    ];

    [Fact]
    public void Dtos_AreSeparateConventionalBllClasses_NotApiOrEntityTypes()
    {
        var assembly = typeof(AccountService).Assembly;
        Assert.Equal(Contracts.OrderBy(type => type.FullName), assembly.GetExportedTypes()
            .Where(type => type.Namespace?.StartsWith("BLL.DTOs.", StringComparison.Ordinal) == true)
            .OrderBy(type => type.FullName));
        foreach (var type in Contracts)
        {
            Assert.Same(assembly, type.Assembly);
            Assert.True(type.IsClass && type.IsSealed && !type.IsNested);
            Assert.Null(type.GetMethod("<Clone>$"));
            Assert.Null(typeof(Program).Assembly.GetType("Static_X.API.Controllers." + type.Name));
            Assert.NotEmpty(type.GetConstructors());
        }
        Assert.Equal("BLL.DTOs.Activations", typeof(ActivateAccountRequest).Namespace);
        Assert.Equal("BLL.DTOs.Students", typeof(StudentResponse).Namespace);
        Assert.Equal("BLL.DTOs.Students", typeof(CreateStudentRequest).Namespace);
        Assert.All(new[] { typeof(LoginRequest), typeof(AccountResponse), typeof(CsrfResponse) },
            type => Assert.Equal("BLL.DTOs.Accounts", type.Namespace));
        Assert.All(new[] { typeof(PaymentTransactionRequest), typeof(PaymentTransactionResponse), typeof(PaymentTransactionPageResponse) },
            type => Assert.Equal("BLL.DTOs.Payments", type.Namespace));
        Assert.NotSame(assembly, typeof(Account).Assembly);
    }

    [Fact]
    public void Json_WebContracts_RoundTripWithExactFieldsAndNumericRole()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var examples = new (object Value, string Json)[]
        {
            (new LoginRequest { GymId = 7, Email = "member@example.com", Password = "example" },
                "{\"gymId\":7,\"email\":\"member@example.com\",\"password\":\"example\"}"),
            (new AccountResponse(Id: "account-1", GymId: 7, Email: "member@example.com", Role: AccountRole.GymAdmin),
                "{\"id\":\"account-1\",\"gymId\":7,\"email\":\"member@example.com\",\"role\":1,\"isPlatformAdministrator\":false,\"membershipRevision\":null}"),
            (new CsrfResponse("request-token"), "{\"token\":\"request-token\"}"),
            (new DashboardStudentsResponse(42, 36, 6, 12), "{\"total\":42,\"active\":36,\"inactive\":6,\"activeWithoutAccount\":12}"),
            (new DashboardResponse(new DashboardStudentsResponse(42, 36, 6, 12)),
                "{\"students\":{\"total\":42,\"active\":36,\"inactive\":6,\"activeWithoutAccount\":12}}"),
            (new TrainerListRequest(), "{\"page\":1,\"pageSize\":20}"),
            (new TrainerResponse("opaque", "trainer@example.invalid", false, true),
                "{\"accountId\":\"opaque\",\"email\":\"trainer@example.invalid\",\"isEnabled\":false,\"emailConfirmed\":true}"),
            (new TrainerListResponse(new[] { new TrainerResponse("opaque", "trainer@example.invalid", true, false) }, 2, 1, 3),
                "{\"items\":[{\"accountId\":\"opaque\",\"email\":\"trainer@example.invalid\",\"isEnabled\":true,\"emailConfirmed\":false}],\"page\":2,\"pageSize\":1,\"totalCount\":3}"),
            (new ForgotPasswordRequest { Email = "member@example.invalid", GymId = null }, "{\"email\":\"member@example.invalid\",\"gymId\":null}"),
            (new ForgotPasswordResponse(), "{\"message\":\"Si existe una cuenta que cumple los requisitos, se enviar\\u00E1n instrucciones para restablecer la contrase\\u00F1a.\"}"),
            (new ResetPasswordRequest { Token = "opaque", NewPassword = " unchanged " }, "{\"token\":\"opaque\",\"newPassword\":\" unchanged \"}"),
            (new ChangePasswordRequest { CurrentPassword = " current ", NewPassword = " replacement " },
                "{\"currentPassword\":\" current \",\"newPassword\":\" replacement \"}"),
            (new ActivateAccountRequest { Token = "activation-token", Password = "example" },
                "{\"token\":\"activation-token\",\"password\":\"example\"}"),
            (new ActivationResponse(2), "{\"gymId\":2}"),
            (new InviteAccountRequest("opaque", "member@example.invalid", AccountRole.Student, 23),
                "{\"key\":\"opaque\",\"email\":\"member@example.invalid\",\"role\":3,\"studentId\":23}"),
            (new AccountInvitationResponse("persisted"), "{\"accountId\":\"persisted\"}"),
            (new CreateStudentRequest { Nombre = "Ana", Apellido = "Smith", Email = "ana@example.com" },
                "{\"nombre\":\"Ana\",\"apellido\":\"Smith\",\"email\":\"ana@example.com\"}"),
            (new UpdateStudentRequest { Nombre = "Ana", Apellido = "Smith", Email = "ana@example.com" },
                "{\"nombre\":\"Ana\",\"apellido\":\"Smith\",\"email\":\"ana@example.com\"}"),
            (new StudentResponse(23, "Ana", "Smith", "ana@example.com", false),
                "{\"id\":23,\"nombre\":\"Ana\",\"apellido\":\"Smith\",\"email\":\"ana@example.com\",\"activo\":false}"),
            (new StudentListResponse(new[] { new StudentResponse(23, "Ana", "Smith", "ana@example.com", false) }, 2, 1, 42),
                "{\"items\":[{\"id\":23,\"nombre\":\"Ana\",\"apellido\":\"Smith\",\"email\":\"ana@example.com\",\"activo\":false}],\"page\":2,\"pageSize\":1,\"totalCount\":42}"),
            (new StudentRosterResponse([new StudentRosterRowResponse(23, "Ana", "Smith", "ana@example.com", false,
                PaymentStatus.NoPayments, null, null, null, StudentRosterAppAccessState.Unavailable)], 1, 20, 1, new DateOnly(2026, 11, 15)),
                "{\"items\":[{\"id\":23,\"nombre\":\"Ana\",\"apellido\":\"Smith\",\"email\":\"ana@example.com\",\"activo\":false,\"paymentStatus\":\"NoPayments\",\"paidThrough\":null,\"lastPaidOn\":null,\"lastPaymentMethod\":null,\"appAccessState\":\"Unavailable\"}],\"page\":1,\"pageSize\":20,\"totalCount\":1,\"businessDate\":\"2026-11-15\"}"),
            (new GymListRequest(), "{\"page\":1,\"pageSize\":20}"),
            (new GymListResponse([new GymResponse(2, "Example gym")], 1, 20, 1),
                "{\"items\":[{\"id\":2,\"nombre\":\"Example gym\",\"isEnabled\":false}],\"page\":1,\"pageSize\":20,\"totalCount\":1}"),
            (new PendingAdministratorResponse("opaque", "admin@example.invalid"),
                "{\"accountId\":\"opaque\",\"email\":\"admin@example.invalid\"}"),
            (new PendingAdministratorListResponse([new PendingAdministratorResponse("opaque", "admin@example.invalid")], 2, 1, 3),
                "{\"items\":[{\"accountId\":\"opaque\",\"email\":\"admin@example.invalid\"}],\"page\":2,\"pageSize\":1,\"totalCount\":3}")
        };
        foreach (var (value, json) in examples)
        {
            Assert.Equal(json, JsonSerializer.Serialize(value, value.GetType(), options));
            var restored = JsonSerializer.Deserialize(json, value.GetType(), options);
            Assert.Equal(json, JsonSerializer.Serialize(restored, value.GetType(), options));
        }
        Assert.Equal("{\"token\":null}", JsonSerializer.Serialize(new CsrfResponse(null), options));
        Assert.Equal("{\"token\":\"request-token\"}", JsonSerializer.Serialize(new CsrfResponse("request-token")));
    }

    [Fact]
    public void Requests_KeepRequiredMetadataDefaultsAndValidation()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<LoginRequest>("{}", options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ChangePasswordRequest>("{}", options));
        Assert.Equal(new[] { "CurrentPassword", "NewPassword" }, InvalidMembers(new ChangePasswordRequest { CurrentPassword = "", NewPassword = null! }));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ActivateAccountRequest>("{}", options));
        Assert.All(typeof(LoginRequest).GetProperties().Where(property => property.Name != "GymId"), property =>
            Assert.NotNull(property.GetCustomAttribute<RequiredMemberAttribute>()));
        Assert.All(typeof(ActivateAccountRequest).GetProperties(), property =>
            Assert.NotNull(property.GetCustomAttribute<RequiredMemberAttribute>()));
        var emptyStudent = JsonSerializer.Deserialize<CreateStudentRequest>("{}", options)!;
        Assert.Equal(string.Empty, emptyStudent.Nombre);
        Assert.Equal(string.Empty, emptyStudent.Apellido);
        Assert.Equal(string.Empty, emptyStudent.Email);
        Assert.Equal(new[] { "Apellido", "Email", "Nombre" }, InvalidMembers(emptyStudent));
        var emptyUpdate = JsonSerializer.Deserialize<UpdateStudentRequest>("{}", options)!;
        Assert.Equal(string.Empty, emptyUpdate.Nombre);
        Assert.Equal(string.Empty, emptyUpdate.Apellido);
        Assert.Equal(string.Empty, emptyUpdate.Email);
        Assert.Equal(new[] { "Apellido", "Email", "Nombre" }, InvalidMembers(emptyUpdate));
        Assert.Equal(new[] { "Email", "GymId", "Password" }, InvalidMembers(
            new LoginRequest { GymId = 0, Email = "invalid", Password = " " }));
        Assert.Empty(InvalidMembers(new LoginRequest { GymId = int.MaxValue, Email = "a@example.com", Password = "example" }));
        var global = JsonSerializer.Deserialize<LoginRequest>("{\"email\":\"global@example.com\",\"password\":\"example\"}", options)!;
        Assert.Null(global.GymId);
        Assert.Empty(InvalidMembers(global));
        Assert.Equal("{\"id\":\"global\",\"gymId\":null,\"email\":\"global@example.com\",\"role\":4,\"isPlatformAdministrator\":false,\"membershipRevision\":null}",
            JsonSerializer.Serialize(new AccountResponse("global", null, "global@example.com", AccountRole.SuperAdmin), options));
        Assert.Equal(new[] { "Password", "Token" }, InvalidMembers(new ActivateAccountRequest { Token = " ", Password = "" }));
        Assert.Empty(InvalidMembers(new ActivateAccountRequest { Token = "token", Password = "example" }));
        Assert.Empty(InvalidMembers(new CreateStudentRequest { Nombre = "Ana", Apellido = "Smith", Email = "invalid" }));
        Assert.Equal(NullabilityState.Nullable, new NullabilityInfoContext().Create(typeof(CsrfResponse).GetProperty("Token")!).ReadState);
    }

    [Fact]
    public void Mvc_DiscoveryUsesBllRequestMetadata_WithoutDtoActions()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Static-X", "Server=unused;Database=unused;Integrated Security=true")
            .UseSetting("Activation:KeyRingPath", "")
            .ConfigureServices(services => services.RemoveAll<IHostedService>()));
        var actions = factory.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
            .Cast<ControllerActionDescriptor>().ToArray();
        Assert.Equal(181, actions.Length);
        var routineSuggestions = actions.Where(action => action.ControllerTypeInfo.AsType() == typeof(StudentRoutinesController) &&
            action.ActionName is nameof(StudentRoutinesController.GenerateSuggestion) or nameof(StudentRoutinesController.DiscardSuggestion)).ToArray();
        Assert.Equal(new[] { "DiscardSuggestion", "GenerateSuggestion" }, routineSuggestions.Select(action => action.ActionName).Order());
        Assert.Equal(BindingSource.Body, Assert.Single(routineSuggestions.Single(action => action.ActionName == nameof(StudentRoutinesController.GenerateSuggestion)).Parameters,
            parameter => parameter.ParameterType == typeof(RoutineAiBriefRequest)).BindingInfo?.BindingSource);
        var reminderActivity = Assert.Single(actions, action => action.ControllerTypeInfo.AsType() == typeof(PaymentsController) &&
            action.ActionName == nameof(PaymentsController.ReminderActivity));
        Assert.Equal("api/payments/reminders/activity", reminderActivity.AttributeRouteInfo?.Template);
        Assert.Equal(BindingSource.Query, Assert.Single(reminderActivity.Parameters,
            parameter => parameter.ParameterType == typeof(ReminderActivityRequest)).BindingInfo?.BindingSource);
        var movementDetail = Assert.Single(actions, action => action.ControllerTypeInfo.AsType() == typeof(StudentsController) &&
            action.ActionName == nameof(StudentsController.MovementDetails));
        Assert.Equal("api/students/movements/report/detail", movementDetail.AttributeRouteInfo?.Template);
        Assert.Equal(BindingSource.Query, Assert.Single(movementDetail.Parameters,
            parameter => parameter.ParameterType == typeof(StudentMovementDetailRequest)).BindingInfo?.BindingSource);
        var movementExport = Assert.Single(actions, action => action.ControllerTypeInfo.AsType() == typeof(StudentsController) &&
            action.ActionName == nameof(StudentsController.ExportMovementsReport));
        Assert.Equal("api/students/movements/report/export", movementExport.AttributeRouteInfo?.Template);
        Assert.Equal(BindingSource.Body, Assert.Single(movementExport.Parameters,
            parameter => parameter.ParameterType == typeof(StudentMovementReportRequest)).BindingInfo?.BindingSource);
        var webhook = actions.Where(action => action.ControllerTypeInfo.AsType() == typeof(MetaWhatsAppWebhookController)).ToArray();
        Assert.Equal(new[] { "Get", "Post" }, webhook.Select(action => action.ActionName).Order());
        Assert.All(webhook, action =>
        {
            Assert.Equal("api/webhooks/meta/whatsapp", action.AttributeRouteInfo?.Template);
            Assert.DoesNotContain(action.Parameters, p => p.BindingInfo?.BindingSource == BindingSource.Body);
            Assert.True(action.ControllerTypeInfo.IsDefined(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute)));
            Assert.False(action.ControllerTypeInfo.IsDefined(typeof(Microsoft.AspNetCore.Mvc.IgnoreAntiforgeryTokenAttribute)));
            Assert.Equal(action.ActionName == "Post", action.MethodInfo.IsDefined(typeof(Microsoft.AspNetCore.Mvc.IgnoreAntiforgeryTokenAttribute)));
        });
        var consent = actions.Where(action => action.ControllerTypeInfo.AsType() == typeof(StudentWaitlistWhatsAppController)).ToArray();
        Assert.Equal(new[] { "Read", "Revoke", "Start" }, consent.Select(action => action.ActionName).Order());
        Assert.All(consent, action =>
        {
            Assert.Equal("api/student/me/waitlist-whatsapp", action.AttributeRouteInfo?.Template);
            Assert.True(action.MethodInfo.IsDefined(typeof(AllowWithoutPaymentAttribute)));
            Assert.False(action.ControllerTypeInfo.IsDefined(typeof(AllowWithoutPaymentAttribute)));
            Assert.True(action.MethodInfo.IsDefined(typeof(Static_X.API.Filters.AdministrativeQueryResponseAttribute)));
            var bodies = action.Parameters.Where(p => p.BindingInfo?.BindingSource == BindingSource.Body).ToArray();
            if (action.ActionName == "Start") Assert.Equal(typeof(WaitlistWhatsAppStartRequest), Assert.Single(bodies).ParameterType);
            else Assert.Empty(bodies);
        });
        Assert.DoesNotContain(actions.SelectMany(a => a.Parameters), p => p.ParameterType == typeof(WaitlistWhatsAppInboundProof));
        var adminWaitlist = actions.Where(action => action.ControllerTypeInfo.AsType() == typeof(ClassWaitlistController)).ToArray();
        Assert.Equal(new[] { "Assign", "Read" }, adminWaitlist.Select(action => action.ActionName).Order());
        foreach (var action in adminWaitlist)
        {
            var bodies = action.Parameters.Where(parameter => parameter.BindingInfo?.BindingSource == BindingSource.Body);
            if (action.ActionName == nameof(ClassWaitlistController.Assign))
                Assert.Equal(typeof(ClassWaitlistAssignmentRequest), Assert.Single(bodies).ParameterType);
            else Assert.Empty(bodies);
        }
        var classes = actions.Where(action => action.ControllerTypeInfo.AsType() == typeof(ClassScheduleController)).ToArray();
        Assert.Equal(new[] { "AttendanceReport", "Cancel", "ExportAttendanceReport", "Read", "Reschedule", "Schedule" }, classes.Select(action => action.ActionName).Order());
        foreach (var action in classes)
        {
            var body = action.Parameters.Where(parameter => parameter.BindingInfo?.BindingSource == BindingSource.Body).ToArray();
            if (action.ActionName is nameof(ClassScheduleController.Cancel) or nameof(ClassScheduleController.Read) or
                nameof(ClassScheduleController.AttendanceReport)) Assert.Empty(body);
            else Assert.Equal(action.ActionName == nameof(ClassScheduleController.ExportAttendanceReport)
                ? typeof(ClassAttendanceReportRequest) : typeof(ClassScheduleRequest), Assert.Single(body).ParameterType);
        }
        var attendanceReport = Assert.Single(classes, action => action.ActionName == nameof(ClassScheduleController.AttendanceReport));
        Assert.Equal("api/classes/attendance/report", attendanceReport.AttributeRouteInfo?.Template);
        Assert.Equal(BindingSource.Query, Assert.Single(attendanceReport.Parameters,
            parameter => parameter.ParameterType == typeof(ClassAttendanceReportRequest)).BindingInfo?.BindingSource);
        var staffAgenda = Assert.Single(classes, action => action.ActionName == nameof(ClassScheduleController.Read));
        var studentClasses = actions.Where(action => action.ControllerTypeInfo.AsType() == typeof(StudentClassScheduleController)).ToArray();
        Assert.Equal(new[] { "ConfirmWaitlistOffer", "DeclineWaitlistOffer", "JoinWaitlist", "LeaveWaitlist", "Read", "ReadBookings", "ReadWaitlistOffer", "ReadWaitlistPosition", "Release", "Reserve" }, studentClasses.Select(action => action.ActionName).Order());
        var studentAgenda = Assert.Single(studentClasses, action => action.ActionName == nameof(StudentClassScheduleController.Read));
        var bookingList = Assert.Single(studentClasses, action => action.ActionName == nameof(StudentClassScheduleController.ReadBookings));
        Assert.False(studentAgenda.MethodInfo.IsDefined(typeof(AllowWithoutPaymentAttribute)));
        Assert.True(bookingList.MethodInfo.IsDefined(typeof(AllowWithoutPaymentAttribute)));
        Assert.False(bookingList.ControllerTypeInfo.IsDefined(typeof(AllowWithoutPaymentAttribute)));
        Assert.Equal("GET", Assert.Single(bookingList.ActionConstraints!
            .OfType<Microsoft.AspNetCore.Mvc.ActionConstraints.HttpMethodActionConstraint>().Single().HttpMethods));
        Assert.Equal("api/student/me/classes/bookings", bookingList.AttributeRouteInfo?.Template);
        Assert.Equal(new[] { typeof(ClassBookingListRequest), typeof(CancellationToken) }, bookingList.Parameters.Select(parameter => parameter.ParameterType));
        Assert.Equal(BindingSource.Query, bookingList.Parameters[0].BindingInfo?.BindingSource);
        foreach (var booking in studentClasses.Where(action => action.ActionName is nameof(StudentClassScheduleController.Release) or nameof(StudentClassScheduleController.Reserve)))
        {
            var isRelease = booking.ActionName == nameof(StudentClassScheduleController.Release);
            Assert.Equal(isRelease, booking.MethodInfo.IsDefined(typeof(AllowWithoutPaymentAttribute)));
            Assert.Equal(isRelease ? "DELETE" : "POST", Assert.Single(booking.ActionConstraints!
                .OfType<Microsoft.AspNetCore.Mvc.ActionConstraints.HttpMethodActionConstraint>().Single().HttpMethods));
            Assert.Equal("api/student/me/classes/{id:guid}/booking", booking.AttributeRouteInfo?.Template);
            Assert.Equal(new[] { typeof(Guid), typeof(CancellationToken) }, booking.Parameters.Select(parameter => parameter.ParameterType));
            Assert.Equal(BindingSource.Path, booking.Parameters[0].BindingInfo?.BindingSource);
        }
        foreach (var (name, method) in new[] { ("JoinWaitlist", "POST"), ("LeaveWaitlist", "DELETE"), ("ReadWaitlistPosition", "GET") })
        {
            var action = Assert.Single(studentClasses, action => action.ActionName == name);
            Assert.Equal(method != "POST", action.MethodInfo.IsDefined(typeof(AllowWithoutPaymentAttribute)));
            Assert.Equal(method, Assert.Single(action.ActionConstraints!
                .OfType<Microsoft.AspNetCore.Mvc.ActionConstraints.HttpMethodActionConstraint>().Single().HttpMethods));
            Assert.Equal("api/student/me/classes/{id:guid}/waitlist", action.AttributeRouteInfo?.Template);
            Assert.Equal(new[] { typeof(Guid), typeof(CancellationToken) }, action.Parameters.Select(parameter => parameter.ParameterType));
            Assert.Equal(BindingSource.Path, action.Parameters[0].BindingInfo?.BindingSource);
        }
        Assert.Equal("api/classes", staffAgenda.AttributeRouteInfo?.Template);
        foreach (var name in new[] { "ReadWaitlistOffer", "ConfirmWaitlistOffer", "DeclineWaitlistOffer" })
        {
            var action = Assert.Single(studentClasses, action => action.ActionName == name);
            var read = name == "ReadWaitlistOffer";
            Assert.Equal(name != "ConfirmWaitlistOffer", action.MethodInfo.IsDefined(typeof(AllowWithoutPaymentAttribute)));
            Assert.Equal(read ? "GET" : "POST", Assert.Single(action.ActionConstraints!
                .OfType<Microsoft.AspNetCore.Mvc.ActionConstraints.HttpMethodActionConstraint>().Single().HttpMethods));
            Assert.Equal(read ? "api/student/me/classes/{id:guid}/waitlist/offer" :
                $"api/student/me/classes/{{id:guid}}/waitlist/offers/{{offerId:guid}}/{(name == "ConfirmWaitlistOffer" ? "confirm" : "decline")}", action.AttributeRouteInfo?.Template);
            Assert.Equal(read ? new[] { typeof(Guid), typeof(CancellationToken) } : new[] { typeof(Guid), typeof(Guid), typeof(CancellationToken) },
                action.Parameters.Select(parameter => parameter.ParameterType));
            Assert.All(action.Parameters.Where(p => p.ParameterType == typeof(Guid)), p => Assert.Equal(BindingSource.Path, p.BindingInfo?.BindingSource));
            Assert.DoesNotContain(action.Parameters, p => p.BindingInfo?.BindingSource == BindingSource.Body);
        }
        Assert.Equal("api/student/me/classes", studentAgenda.AttributeRouteInfo?.Template);
        foreach (var agenda in new[] { staffAgenda, studentAgenda })
        {
            Assert.Equal(new[] { typeof(ClassAgendaRequest), typeof(CancellationToken) }, agenda.Parameters.Select(parameter => parameter.ParameterType));
            Assert.Equal(BindingSource.Query, agenda.Parameters[0].BindingInfo?.BindingSource);
        }
        var logoActions = actions.Where(action => action.ControllerTypeInfo.AsType() == typeof(GymLogoController)).ToArray();
        Assert.Equal(new[] { "Delete", "Get", "Put" }, logoActions.Select(action => action.ActionName).Order());
        Assert.All(logoActions, action =>
        {
            Assert.Equal("api/gym/settings/profile/logo", action.AttributeRouteInfo?.Template);
            Assert.Equal(typeof(CancellationToken), Assert.Single(action.Parameters).ParameterType);
        });
        var settingsActions = actions.Where(action => action.ControllerTypeInfo.AsType() == typeof(GymSettingsController)).ToArray();
        Assert.Equal(6, settingsActions.Length);
        Assert.Equal(2, settingsActions.Count(action => action.AttributeRouteInfo?.Template == "api/gym/settings/setup"));
        Assert.Equal(2, settingsActions.Count(action => action.AttributeRouteInfo?.Template == "api/gym/settings/profile"));
        Assert.Equal(2, settingsActions.Count(action => action.AttributeRouteInfo?.Template == "api/gym/settings/student-payments"));
        var settingsRead = Assert.Single(settingsActions, action => action.ActionName == nameof(GymSettingsController.Get));
        Assert.Equal(typeof(CancellationToken), Assert.Single(settingsRead.Parameters).ParameterType);
        var settingsWrite = Assert.Single(settingsActions, action => action.ActionName == nameof(GymSettingsController.Update));
        Assert.Equal(new[] { typeof(GymProfileSettingsRequest), typeof(CancellationToken) },
            settingsWrite.Parameters.Select(parameter => parameter.ParameterType));
        Assert.Equal(BindingSource.Body, settingsWrite.Parameters[0].BindingInfo?.BindingSource);
        var receptionActions = actions.Where(action => action.ControllerTypeInfo.AsType() == typeof(ReceptionController)).ToArray();
        Assert.Equal(25, receptionActions.Length);
        var dni = Assert.Single(receptionActions, action => action.AttributeRouteInfo?.Template == "api/reception/dni/attempts");
        Assert.Equal(typeof(ReceptionDniRequest), dni.Parameters[0].ParameterType);
        Assert.Equal(BindingSource.Body, dni.Parameters[0].BindingInfo?.BindingSource);
        Assert.Single(receptionActions, action => action.AttributeRouteInfo?.Template == "api/reception/attempts/{attemptId:long}/payments/{paymentId:long}");
        var receptionReport = Assert.Single(receptionActions, action => action.AttributeRouteInfo?.Template == "api/reception/report");
        Assert.Equal(new[] { typeof(ReceptionReportRequest), typeof(CancellationToken) }, receptionReport.Parameters.Select(parameter => parameter.ParameterType));
        Assert.Equal(BindingSource.Query, receptionReport.Parameters[0].BindingInfo?.BindingSource);
        var receptionExport = Assert.Single(receptionActions, action => action.AttributeRouteInfo?.Template == "api/reception/report/export");
        Assert.Equal(typeof(ReceptionReportRequest), receptionExport.Parameters[0].ParameterType);
        Assert.Equal(BindingSource.Body, receptionExport.Parameters[0].BindingInfo?.BindingSource);
        var receptionSummary = Assert.Single(receptionActions, action => action.AttributeRouteInfo?.Template == "api/reception/summary");
        Assert.Equal(typeof(CancellationToken), Assert.Single(receptionSummary.Parameters).ParameterType);
        var scan = Assert.Single(receptionActions, action => action.AttributeRouteInfo?.Template == "api/reception/qr/attempts");
        Assert.Equal(new[] { typeof(ReceptionPassRequest), typeof(CancellationToken) }, scan.Parameters.Select(parameter => parameter.ParameterType));
        Assert.Equal(BindingSource.Body, scan.Parameters[0].BindingInfo?.BindingSource);
        var issue = Assert.Single(actions, action => action.ControllerTypeInfo.AsType() == typeof(StudentReceptionController));
        Assert.Equal("api/student/me/reception/pass", issue.AttributeRouteInfo?.Template);
        Assert.Equal(typeof(CancellationToken), Assert.Single(issue.Parameters).ParameterType);
        var receptionAction = Assert.Single(receptionActions, action => action.AttributeRouteInfo?.Template == "api/reception/students/{studentId:int}/attempts");
        Assert.Equal(new[] { typeof(int), typeof(CancellationToken) }, receptionAction.Parameters.Select(parameter => parameter.ParameterType));
        var receptionHistory = Assert.Single(receptionActions, action => action.AttributeRouteInfo?.Template == "api/reception/attempts");
        Assert.Equal(new[] { typeof(ReceptionHistoryRequest), typeof(CancellationToken) }, receptionHistory.Parameters.Select(parameter => parameter.ParameterType));
        Assert.Equal(BindingSource.Query, receptionHistory.Parameters[0].BindingInfo?.BindingSource);
        var profileAction = Assert.Single(actions, action => action.ControllerTypeInfo.AsType() == typeof(StudentsController) &&
            action.ActionName == nameof(StudentsController.GetStudentProfile));
        Assert.Equal("api/students/{id:int}/profile", profileAction.AttributeRouteInfo?.Template);
        var rosterAction = Assert.Single(actions, action => action.ControllerTypeInfo.AsType() == typeof(StudentsController) &&
            action.ActionName == nameof(StudentsController.GetRoster));
        Assert.Equal("api/students/roster", rosterAction.AttributeRouteInfo?.Template);
        var rosterParameter = Assert.Single(rosterAction.Parameters, parameter => parameter.ParameterType == typeof(StudentRosterRequest));
        Assert.Equal(BindingSource.Query, rosterParameter.BindingInfo?.BindingSource);
        Assert.All(actions, action => Assert.Equal(typeof(Program).Assembly, action.ControllerTypeInfo.Assembly));
        var dashboardAction = Assert.Single(actions, action => action.ControllerTypeInfo.AsType() == typeof(DashboardController));
        Assert.Equal(nameof(DashboardController.Get), dashboardAction.ActionName);
        var transactionAction = Assert.Single(actions, action => action.AttributeRouteInfo?.Template == "api/payments/transactions");
        Assert.Equal(typeof(PaymentsController), transactionAction.ControllerTypeInfo.AsType());
        Assert.Equal(nameof(PaymentsController.Transactions), transactionAction.ActionName);
        Assert.Equal(new[] { typeof(PaymentTransactionRequest), typeof(CancellationToken) },
            transactionAction.Parameters.Select(parameter => parameter.ParameterType));
        Assert.Equal(BindingSource.Query, transactionAction.Parameters[0].BindingInfo?.BindingSource);
        var recentAction = Assert.Single(actions, action => action.AttributeRouteInfo?.Template == "api/payments/recent");
        Assert.Equal(typeof(PaymentsController), recentAction.ControllerTypeInfo.AsType());
        Assert.Equal(nameof(PaymentsController.Recent), recentAction.ActionName);
        Assert.Equal(new[] { typeof(RecentPaymentRequest), typeof(CancellationToken) },
            recentAction.Parameters.Select(parameter => parameter.ParameterType));
        Assert.Equal(BindingSource.Query, recentAction.Parameters[0].BindingInfo?.BindingSource);
        var trainerRoutineActions = actions.Where(action => action.ControllerTypeInfo.AsType() == typeof(StudentRoutinesController)).ToArray();
        Assert.Equal(new[] { nameof(StudentRoutinesController.DiscardSuggestion), nameof(StudentRoutinesController.GenerateSuggestion),
            nameof(StudentRoutinesController.Publish), nameof(StudentRoutinesController.Read) },
            trainerRoutineActions.Select(action => action.ActionName).Order());
        Assert.Contains(trainerRoutineActions.Single(action => action.ActionName == nameof(StudentRoutinesController.Publish)).Parameters,
            parameter => parameter.ParameterType == typeof(PublishRoutineRequest));
        var selfRoutineActions = actions.Where(action => action.ControllerTypeInfo.AsType() == typeof(MyRoutineController)).ToArray();
        Assert.Equal(new[] { nameof(MyRoutineController.Read), nameof(MyRoutineController.ReadProgress), nameof(MyRoutineController.SetCompletion) },
            selfRoutineActions.Select(action => action.ActionName).Order());
        var videoActions = actions.Where(action => action.ControllerTypeInfo.AsType() == typeof(VideoLibraryController)).ToArray();
        Assert.Equal(new[] { nameof(VideoLibraryController.Content), nameof(VideoLibraryController.Delete), nameof(VideoLibraryController.List),
            nameof(VideoLibraryController.Replace), nameof(VideoLibraryController.Upload) }, videoActions.Select(action => action.ActionName).Order());
        var videoAction = Assert.Single(videoActions, action => action.ActionName == nameof(VideoLibraryController.List));
        Assert.Contains(videoAction.Parameters, parameter => parameter.ParameterType == typeof(VideoListRequest));
        Assert.Contains(videoActions.Single(action => action.ActionName == nameof(VideoLibraryController.Upload)).Parameters,
            parameter => parameter.ParameterType == typeof(CreateVideoRequest));
        var provider = factory.Services.GetRequiredService<IModelMetadataProvider>();
        var transactionMetadata = provider.GetMetadataForType(typeof(PaymentTransactionRequest));
        Assert.Equal(new[] { nameof(PaymentTransactionRequest.From), nameof(PaymentTransactionRequest.To) },
            transactionMetadata.Properties.Where(property => property.ValidatorMetadata.OfType<RequiredAttribute>().Any())
                .Select(property => property.PropertyName).Order());
        foreach (var type in new[] { typeof(LoginRequest), typeof(ChangePasswordRequest), typeof(ActivateAccountRequest), typeof(CreateStudentRequest), typeof(UpdateStudentRequest), typeof(InviteAccountRequest), typeof(GymSubscriptionRequest) })
        {
            Assert.Contains(actions.SelectMany(action => action.Parameters), parameter => parameter.ParameterType == type);
            var metadata = provider.GetMetadataForType(type);
            Assert.All(metadata.Properties.Where(property => property.ModelType == typeof(string)), property =>
                Assert.Contains(property.ValidatorMetadata, validator => validator is RequiredAttribute));
        }
    }

    [Fact]
    public async Task OpenApi_MovedDtosRetainSchemaNamesAndPublicFields()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:Static-X", "Server=unused;Database=unused;Integrated Security=true")
            .UseSetting("Activation:KeyRingPath", "")
            .ConfigureServices(services => services.RemoveAll<IHostedService>()));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var response = await client.GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var logoutPath = document.RootElement.GetProperty("paths").GetProperty("/api/account/logout");
        Assert.False(logoutPath.TryGetProperty("get", out _));
        var logout = logoutPath.GetProperty("post");
        Assert.False(logout.TryGetProperty("requestBody", out _));
        Assert.Equal(new[] { "204", "400", "401" }, logout.GetProperty("responses")
            .EnumerateObject().Select(property => property.Name).Order());
        Assert.False(logout.GetProperty("responses").GetProperty("204").TryGetProperty("content", out _));
        var change = document.RootElement.GetProperty("paths").GetProperty("/api/account/change-password").GetProperty("post");
        Assert.True(change.GetProperty("requestBody").GetProperty("required").GetBoolean());
        Assert.Equal(new[] { "204", "400", "401" }, change.GetProperty("responses").EnumerateObject().Select(property => property.Name).Order());
        Assert.False(change.GetProperty("responses").GetProperty("204").TryGetProperty("content", out _));
        Assert.EndsWith("/ChangePasswordRequest", change.GetProperty("requestBody").GetProperty("content")
            .GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var trainers = document.RootElement.GetProperty("paths").GetProperty("/api/trainers").GetProperty("get");
        Assert.False(trainers.TryGetProperty("requestBody", out _));
        Assert.Equal(new[] { "200", "400", "401", "403", "500" }, trainers.GetProperty("responses").EnumerateObject().Select(p => p.Name).Order());
        foreach (var action in new[] { "deactivate", "reactivate" })
        {
            var path = document.RootElement.GetProperty("paths").GetProperty("/api/trainers/{accountId}/" + action);
            Assert.Equal(new[] { "patch" }, path.EnumerateObject().Select(p => p.Name));
            var patch = path.GetProperty("patch");
            Assert.False(patch.TryGetProperty("requestBody", out _));
            Assert.Equal(new[] { "204", "400", "401", "403", "404", "500" }, patch.GetProperty("responses").EnumerateObject().Select(p => p.Name).Order());
            Assert.False(patch.GetProperty("responses").GetProperty("204").TryGetProperty("content", out _));
        }
        var forgot = document.RootElement.GetProperty("paths").GetProperty("/api/account/forgot-password").GetProperty("post");
        Assert.Equal(new[] { "202", "400", "429", "503" }, forgot.GetProperty("responses").EnumerateObject().Select(p => p.Name).Order());
        var reset = document.RootElement.GetProperty("paths").GetProperty("/api/account/reset-password").GetProperty("post");
        Assert.Equal(new[] { "204", "400", "503" }, reset.GetProperty("responses").EnumerateObject().Select(p => p.Name).Order());
        Assert.False(reset.GetProperty("responses").GetProperty("204").TryGetProperty("content", out _));
        var expected = new Dictionary<string, string[]>
        {
            ["LoginRequest"] = ["email", "gymId", "password"],
            ["ChangePasswordRequest"] = ["currentPassword", "newPassword"],
            ["ForgotPasswordRequest"] = ["email", "gymId"],
            ["ForgotPasswordResponse"] = ["message"],
            ["ResetPasswordRequest"] = ["newPassword", "token"],
            ["AccountResponse"] = ["email", "gymId", "id", "isPlatformAdministrator", "membershipRevision", "role"],
            ["PersonalProfileRequest"] = ["displayName"],
            ["RequestLoginEmailChange"] = ["currentPassword", "newEmail"],
            ["ConfirmLoginEmailChange"] = ["code"],
            ["PersonalProfileResponse"] = ["displayName"],
            ["AccountSessionResponse"] = ["createdAt", "expiresAt", "id", "isCurrent"],
            ["ActivateAccountRequest"] = ["password", "token"],
            ["InviteAccountRequest"] = ["email", "key", "role", "studentId"],
            ["AccountInvitationResponse"] = ["accountId"],
            ["BulkStudentInvitationRequest"] = ["batchId", "previewToken", "studentIds"],
            ["StudentInvitationPreviewRow"] = ["email", "name", "status", "studentId"],
            ["StudentInvitationPreviewResponse"] = ["previewToken", "rows"],
            ["BulkStudentInvitationResult"] = ["status", "studentId"],
            ["ActivationResponse"] = ["gymId"],
            ["CreateStudentRequest"] = ["apellido", "email", "nombre"],
            ["StudentImportResult"] = ["email", "firstName", "lastName", "row", "status", "studentId"],
            ["StudentImportResponse"] = ["previewToken", "rows"],
            ["AssignTrainerRequest"] = ["trainerAccountId"],
            ["ExportStudentsRequest"] = ["studentIds"],
            ["StudentTrainerResponse"] = ["studentId", "trainerAccountId"],
            ["UpdateStudentRequest"] = ["apellido", "email", "nombre"],
            ["StudentResponse"] = ["activo", "apellido", "email", "id", "nombre"],
            ["StudentListResponse"] = ["items", "page", "pageSize", "totalCount"],
            ["StudentRosterResponse"] = ["businessDate", "items", "page", "pageSize", "totalCount"],
            ["StudentRosterRowResponse"] = ["activo", "apellido", "appAccessState", "email", "id", "lastPaidOn", "lastPaymentMethod", "nombre", "paidThrough", "paymentStatus"],
            ["DashboardResponse"] = ["students"],
            ["DashboardStudentsResponse"] = ["active", "activeWithoutAccount", "inactive", "total"],
            ["GymResponse"] = ["id", "isEnabled", "nombre"],
            ["GymProfileSettingsRequest"] = ["address", "contactEmail", "displayName", "phone"],
            ["GymProfileSettingsResponse"] = ["address", "contactEmail", "displayName", "effectiveDisplayName", "phone"],
            ["GymPlanRequest"] = ["description", "name", "weeklyBookingLimit"],
            ["ScheduleGymPlanPriceRequest"] = ["amountCents", "effectiveFrom"],
            ["StudentPaymentSettings"] = ["cashDiscountBasisPoints", "enrollmentFeeCents"],
            ["GymSetupRequest"] = ["step"],
            ["GymSetupResponse"] = ["step", "updatedAt"],
            ["GymPlanResponse"] = ["archivedAt", "description", "id", "name", "weeklyBookingLimit"],
            ["StudentGymPlanResponse"] = ["plan", "studentId"],
            ["GymListResponse"] = ["items", "page", "pageSize", "totalCount"],
            ["PendingAdministratorResponse"] = ["accountId", "email"],
            ["PendingAdministratorListResponse"] = ["items", "page", "pageSize", "totalCount"],
            ["TrainerResponse"] = ["accountId", "email", "emailConfirmed", "isEnabled"],
            ["TrainerListResponse"] = ["items", "page", "pageSize", "totalCount"],
            ["ClassScheduleRequest"] = ["capacity", "endsAt", "name", "room", "startsAt", "trainerAccountId"],
            ["ClassScheduleResponse"] = ["capacity", "endsAt", "id", "isCancelled", "name", "revision", "room", "startsAt", "trainerAccountId"],
            ["ClassAgendaResponse"] = ["items", "page", "pageSize", "totalCount"],
            ["StudentClassAgendaResponse"] = ["items", "page", "pageSize", "totalCount"],
            ["StudentClassAgendaItemResponse"] = ["availableSeats", "capacity", "endsAt", "id", "name", "room", "startsAt"],
            ["ClassBookingListResponse"] = ["hasMore", "items", "page", "pageSize"],
            ["ClassBookingItemResponse"] = ["classId", "endsAt", "name", "room", "startsAt"],
            ["ClassWaitlistPositionResponse"] = ["position"],
            ["ClassWaitlistOfferResponse"] = ["expiresAt", "offerId"],
            ["ClassWaitlistAdminEntryResponse"] = ["entryId", "firstName", "lastName"],
            ["ClassWaitlistAdminPageResponse"] = ["hasMore", "items", "nextEligibleEntryId", "page", "pageSize"],
            ["ClassWaitlistAssignmentRequest"] = ["expectedEntryId"],
            ["ClassOccupancyResponse"] = ["activeReservationCount", "availableSeats", "capacity", "isCancelled"],
            ["ClassEnrolleeResponse"] = ["firstName", "lastName"],
            ["ClassEnrolleePageResponse"] = ["hasMore", "items", "page", "pageSize"],
            ["ClassAttendanceRequest"] = ["present"],
            ["ClassAttendanceItemResponse"] = ["firstName", "lastName", "present", "studentId"],
            ["ClassAttendancePageResponse"] = ["hasMore", "items", "page", "pageSize"],
            ["ClassAttendanceReportResponse"] = ["activities", "from", "to", "totalPresent"],
            ["ClassActivityAttendanceResponse"] = ["activity", "presentCount"],
            ["ReceptionPassRequest"] = ["pass"],
            ["ReceptionPassResponse"] = ["expiresAt", "pass"],
            ["ReceptionReceiptResponse"] = ["actorId", "admitted", "businessDate", "gymId", "id", "occurredAt", "reason", "studentId"],
            ["ReceptionHistoryResponse"] = ["businessDate", "items", "page", "pageSize", "totalCount"],
            ["ReceptionSummaryResponse"] = ["admittedAttempts", "businessDate", "coverageExpiredDenials", "coverageNotStartedDenials", "currentOccupancy", "doorCollectedCents", "inactiveStudentDenials", "noPaymentDenials", "totalAttempts"],
            ["ReceptionReportResponse"] = ["admittedVisitsChange", "days", "from", "hours", "previousFrom", "previousTo", "previousTotalAdmittedVisits", "to", "totalAdmittedVisits", "weekdayHours"],
            ["ReceptionReportDayResponse"] = ["admittedVisits", "businessDate"],
            ["ReceptionReportHourResponse"] = ["admittedVisits", "hour"],
            ["ReceptionReportWeekdayHourResponse"] = ["admittedVisits", "averageAdmittedVisits", "dateCount", "hour", "isoWeekday"],
            ["ReceptionHistoryItemResponse"] = ["actorId", "admitted", "id", "linkedPaymentId", "occurredAt", "reason", "studentId", "studentName"],
            ["RegisterReceptionDeviceRequest"] = ["name"],
            ["ReceptionDeviceRegistrationResponse"] = ["id", "token"],
            ["ReceptionDeviceResponse"] = ["id", "isOnline", "lastContactAt", "name", "revokedAt"],
            ["ReceptionOccupantResponse"] = ["enteredAt", "studentId", "studentName", "visitId"],
            ["DayPassPriceSettings"] = ["amountCents"],
            ["SellDayPassRequest"] = ["expectedAmountCents", "method", "requestId"],
            ["DayPassReceiptResponse"] = ["amountCents", "businessDate", "currency", "expiresAt", "id", "method", "registeredAt", "studentId"],
            ["ReceptionOfflineRecordRequest"] = ["capturedAt", "kind", "studentId"],
            ["ReceptionOfflineReviewRequest"] = ["disposition"],
            ["ReceptionOfflineRecordResponse"] = ["capturedAt", "deviceId", "disposition", "eventId", "id", "kind", "receivedAt", "reviewedAt", "studentId"],
            ["PaymentTransactionPageResponse"] = ["items", "page", "pageSize", "totalCount"],
            ["PaymentCollectionsReportResponse"] = ["collectedCentsChange", "current", "months", "previous"],
            ["PaymentCollectionsMonthResponse"] = ["from", "methods", "to", "totalCents"],
            ["PaymentTransactionResponse"] = ["amountCents", "id", "isVoid", "method", "paidOn", "registeredAt", "studentId", "studentName"],
            ["RecentPaymentPageResponse"] = ["businessDate", "items", "page", "pageSize", "totalCount"],
            ["CashPreviewResponse"] = ["businessDate", "expectedCashCents", "methods", "totalCollectedCents"],
            ["CashClosingRequest"] = ["businessDate", "countedCashCents", "expectedCashCents", "explanation", "requestKey"],
            ["CashClosingPageResponse"] = ["items", "page", "pageSize", "totalCount"],
            ["CashClosingResponse"] = ["businessDate", "closedAt", "closedBy", "countedCashCents", "differenceCents", "expectedCashCents", "explanation", "methods", "totalCollectedCents"],
            ["RecentPaymentResponse"] = ["amountCents", "id", "isVoid", "method", "operatorDisplay", "paidOn", "registeredAt", "studentId", "studentName"]
        };
        foreach (var (name, fields) in expected)
        {
            var schema = schemas.GetProperty(name);
            Assert.Equal(fields, schema.GetProperty("properties").EnumerateObject().Select(property => property.Name).Order());
        }
        Assert.Equal(new[] { "email", "password" }, schemas.GetProperty("LoginRequest")
            .GetProperty("required").EnumerateArray().Select(field => field.GetString()).Order());
        Assert.Equal(new[] { "currentPassword", "newPassword" }, schemas.GetProperty("ChangePasswordRequest")
            .GetProperty("required").EnumerateArray().Select(field => field.GetString()).Order());
        Assert.Equal(new[] { "password", "token" }, schemas.GetProperty("ActivateAccountRequest")
            .GetProperty("required").EnumerateArray().Select(field => field.GetString()).Order());
        foreach (var (route, method, code, body, revision) in new[]
        {
            ("/api/classes", "post", "201", true, false),
            ("/api/classes/{id}", "put", "200", true, true),
            ("/api/classes/{id}/cancel", "post", "200", false, true)
        })
        {
            var path = document.RootElement.GetProperty("paths").GetProperty(route);
            Assert.Equal(route == "/api/classes" ? new[] { "get", "post" } : new[] { method },
                path.EnumerateObject().Select(property => property.Name).Order());
            var operation = path.GetProperty(method);
            Assert.Contains("X-CSRF-TOKEN", operation.GetProperty("description").GetString());
            Assert.Equal(body, operation.TryGetProperty("requestBody", out var input));
            if (body)
                Assert.Equal("#/components/schemas/ClassScheduleRequest", input.GetProperty("content")
                    .GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
            if (revision)
                Assert.Contains(operation.GetProperty("parameters").EnumerateArray(),
                    p => p.GetProperty("in").GetString() == "header" && p.GetProperty("name").GetString() == "X-Class-Revision");
            Assert.Equal("#/components/schemas/ClassScheduleResponse", operation.GetProperty("responses").GetProperty(code)
                .GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        }
        foreach (var (route, responseType, itemType) in new[]
        {
            ("/api/classes", "ClassAgendaResponse", "ClassScheduleResponse"),
            ("/api/student/me/classes", "StudentClassAgendaResponse", "StudentClassAgendaItemResponse")
        })
        {
            var operation = document.RootElement.GetProperty("paths").GetProperty(route).GetProperty("get");
            Assert.False(operation.TryGetProperty("requestBody", out _));
            var parameters = operation.GetProperty("parameters").EnumerateArray().ToArray();
            Assert.Equal(new[] { "From", "Page", "PageSize", "To" }, parameters.Select(p => p.GetProperty("name").GetString()).Order());
            Assert.All(parameters, p => Assert.Equal("query", p.GetProperty("in").GetString()));
            Assert.Equal("#/components/schemas/" + responseType, operation.GetProperty("responses").GetProperty("200")
                .GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
            Assert.Equal("#/components/schemas/" + itemType, schemas.GetProperty(responseType)
                .GetProperty("properties").GetProperty("items").GetProperty("items").GetProperty("$ref").GetString());
        }
        foreach (var (detail, responseType) in new[] { ("occupancy", "ClassOccupancyResponse"), ("enrollees", "ClassEnrolleePageResponse") })
        {
            var path = document.RootElement.GetProperty("paths").GetProperty("/api/classes/{id}/" + detail);
            var read = Assert.Single(path.EnumerateObject());
            Assert.Equal("get", read.Name);
            Assert.False(read.Value.TryGetProperty("requestBody", out _));
            var responses = read.Value.GetProperty("responses");
            Assert.Equal(new[] { "200", "400", "401", "403", "404", "500" }, responses.EnumerateObject().Select(p => p.Name).Order());
            Assert.Equal("#/components/schemas/" + responseType, responses.GetProperty("200")
                .GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        }
        Assert.Equal("#/components/schemas/ClassEnrolleeResponse", schemas.GetProperty("ClassEnrolleePageResponse")
            .GetProperty("properties").GetProperty("items").GetProperty("items").GetProperty("$ref").GetString());
        var paths = document.RootElement.GetProperty("paths");
        var queueRead = Assert.Single(paths.GetProperty("/api/classes/{id}/waitlist").EnumerateObject());
        Assert.Equal("get", queueRead.Name);
        Assert.False(queueRead.Value.TryGetProperty("requestBody", out _));
        Assert.Equal(new[] { "id", "page", "pageSize" }, queueRead.Value.GetProperty("parameters").EnumerateArray()
            .Select(p => p.GetProperty("name").GetString()).Order());
        var queueResponses = queueRead.Value.GetProperty("responses");
        Assert.Equal(new[] { "200", "400", "401", "403", "404", "500" }, queueResponses.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("#/components/schemas/ClassWaitlistAdminPageResponse", queueResponses.GetProperty("200")
            .GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        Assert.Equal("#/components/schemas/ClassWaitlistAdminEntryResponse", schemas.GetProperty("ClassWaitlistAdminPageResponse")
            .GetProperty("properties").GetProperty("items").GetProperty("items").GetProperty("$ref").GetString());

        var assignment = Assert.Single(paths.GetProperty("/api/classes/{id}/waitlist/assign").EnumerateObject());
        Assert.Equal("post", assignment.Name);
        Assert.Contains("X-CSRF-TOKEN", assignment.Value.GetProperty("description").GetString());
        Assert.Equal("#/components/schemas/ClassWaitlistAssignmentRequest", assignment.Value.GetProperty("requestBody")
            .GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        Assert.Equal(new[] { "204", "400", "401", "403", "404", "409", "500" },
            assignment.Value.GetProperty("responses").EnumerateObject().Select(p => p.Name).Order());
        var bookingPath = paths.GetProperty("/api/student/me/classes/bookings");
        var ownBookings = Assert.Single(bookingPath.EnumerateObject());
        Assert.Equal("get", ownBookings.Name);
        Assert.False(ownBookings.Value.TryGetProperty("requestBody", out _));
        var bookingParameters = ownBookings.Value.GetProperty("parameters").EnumerateArray().ToArray();
        Assert.Equal(new[] { "Page", "PageSize" }, bookingParameters.Select(p => p.GetProperty("name").GetString()).Order());
        Assert.All(bookingParameters, p => Assert.Equal("query", p.GetProperty("in").GetString()));
        var bookingResponses = ownBookings.Value.GetProperty("responses");
        Assert.Equal(new[] { "200", "400", "401", "403", "500" }, bookingResponses.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("#/components/schemas/ClassBookingListResponse", bookingResponses.GetProperty("200")
            .GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        Assert.Equal("#/components/schemas/ClassBookingItemResponse", schemas.GetProperty("ClassBookingListResponse")
            .GetProperty("properties").GetProperty("items").GetProperty("items").GetProperty("$ref").GetString());
        var waitlist = document.RootElement.GetProperty("paths").GetProperty("/api/student/me/classes/{id}/waitlist");
        Assert.Equal(new[] { "delete", "get", "post" }, waitlist.EnumerateObject().Select(operation => operation.Name).Order());
        foreach (var (method, codes) in new[]
        {
            ("get", new[] { "200", "400", "401", "403", "404", "500" }),
            ("post", new[] { "204", "400", "401", "403", "404", "409", "500", "503" }),
            ("delete", new[] { "204", "400", "401", "403", "404", "409", "500" })
        })
        {
            var operation = waitlist.GetProperty(method);
            Assert.False(operation.TryGetProperty("requestBody", out _));
            var parameter = Assert.Single(operation.GetProperty("parameters").EnumerateArray());
            Assert.Equal("id", parameter.GetProperty("name").GetString());
            Assert.Equal("path", parameter.GetProperty("in").GetString());
            Assert.Equal(codes, operation.GetProperty("responses").EnumerateObject().Select(response => response.Name).Order());
        }
        Assert.Equal("#/components/schemas/ClassWaitlistPositionResponse", waitlist.GetProperty("get").GetProperty("responses")
            .GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        var gymProfilePath = document.RootElement.GetProperty("paths").GetProperty("/api/gym/settings/profile");
        Assert.Equal(new[] { "get", "put" }, gymProfilePath.EnumerateObject().Select(operation => operation.Name).Order());
        foreach (var method in new[] { "get", "put" })
        {
            var operation = gymProfilePath.GetProperty(method);
            Assert.False(operation.TryGetProperty("parameters", out _));
            Assert.Equal(method == "put", operation.TryGetProperty("requestBody", out var request));
            if (method == "put")
            {
                Assert.Contains("X-CSRF-TOKEN", operation.GetProperty("description").GetString());
                Assert.Equal("#/components/schemas/GymProfileSettingsRequest", request.GetProperty("content")
                    .GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
            }
            Assert.Equal("#/components/schemas/GymProfileSettingsResponse", operation.GetProperty("responses")
                .GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        }
        var logoPath = document.RootElement.GetProperty("paths").GetProperty("/api/gym/settings/profile/logo");
        Assert.Equal(new[] { "delete", "get", "put" }, logoPath.EnumerateObject().Select(operation => operation.Name).Order());
        foreach (var method in new[] { "delete", "get", "put" })
        {
            var operation = logoPath.GetProperty(method);
            Assert.False(operation.TryGetProperty("parameters", out _));
            Assert.Equal(method == "put", operation.TryGetProperty("requestBody", out var request));
            var responses = operation.GetProperty("responses");
            var expectedStatuses = method switch
            {
                "get" => new[] { "200", "401", "403", "404", "500" },
                "put" => new[] { "204", "400", "401", "403", "413", "500" },
                _ => new[] { "204", "400", "401", "403", "500" }
            };
            Assert.Equal(expectedStatuses, responses.EnumerateObject().Select(property => property.Name).Order());
            if (method == "get")
            {
                var binary = responses.GetProperty("200").GetProperty("content");
                Assert.Equal(new[] { "image/jpeg", "image/png", "image/webp" }, binary.EnumerateObject().Select(media => media.Name).Order());
                Assert.All(binary.EnumerateObject(), media => Assert.Equal("binary", media.Value.GetProperty("schema").GetProperty("format").GetString()));
            }
            else
            {
                Assert.Contains("X-CSRF-TOKEN", operation.GetProperty("description").GetString());
                Assert.False(responses.GetProperty("204").TryGetProperty("content", out _));
                if (method == "put")
                {
                    Assert.True(request.GetProperty("required").GetBoolean());
                    Assert.Equal("binary", request.GetProperty("content").GetProperty("application/octet-stream")
                        .GetProperty("schema").GetProperty("format").GetString());
                }
            }
        }
        var receptionPath = document.RootElement.GetProperty("paths").GetProperty("/api/reception/students/{studentId}/attempts");
        var reception = Assert.Single(receptionPath.EnumerateObject());
        Assert.Equal("post", reception.Name);
        Assert.False(reception.Value.TryGetProperty("requestBody", out _));
        Assert.Equal(new[] { "200", "400", "401", "403", "404", "500" }, reception.Value.GetProperty("responses")
            .EnumerateObject().Select(property => property.Name).Order());
        var historyPath = document.RootElement.GetProperty("paths").GetProperty("/api/reception/attempts");
        var history = Assert.Single(historyPath.EnumerateObject());
        Assert.Equal("get", history.Name);
        Assert.False(history.Value.TryGetProperty("requestBody", out _));
        Assert.Equal(new[] { "200", "400", "401", "403", "500" }, history.Value.GetProperty("responses")
            .EnumerateObject().Select(property => property.Name).Order());
        var historyParameters = history.Value.GetProperty("parameters").EnumerateArray().ToArray();
        Assert.Equal(new[] { "Page", "PageSize" }, historyParameters.Select(parameter => parameter.GetProperty("name").GetString()).Order());
        Assert.All(historyParameters, parameter => Assert.Equal("query", parameter.GetProperty("in").GetString()));
        Assert.Equal("#/components/schemas/ReceptionHistoryResponse", history.Value.GetProperty("responses")
            .GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        Assert.Equal("#/components/schemas/ReceptionHistoryItemResponse", schemas.GetProperty("ReceptionHistoryResponse")
            .GetProperty("properties").GetProperty("items").GetProperty("items").GetProperty("$ref").GetString());
        var transactionPath = document.RootElement.GetProperty("paths").GetProperty("/api/payments/transactions");
        Assert.Equal(new[] { "get" }, transactionPath.EnumerateObject().Select(property => property.Name));
        var transactions = transactionPath.GetProperty("get");
        Assert.False(transactions.TryGetProperty("requestBody", out _));
        var transactionParameters = transactions.GetProperty("parameters").EnumerateArray().ToArray();
        Assert.Equal(new[] { "From", "Method", "Page", "PageSize", "PaymentId", "StudentName", "To", "VoidState" },
            transactionParameters.Select(parameter => parameter.GetProperty("name").GetString()).Order());
        Assert.All(transactionParameters, parameter => Assert.Equal("query", parameter.GetProperty("in").GetString()));
        Assert.Equal("#/components/schemas/PaymentTransactionPageResponse", transactions.GetProperty("responses")
            .GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        Assert.Equal("#/components/schemas/PaymentTransactionResponse", schemas.GetProperty("PaymentTransactionPageResponse")
            .GetProperty("properties").GetProperty("items").GetProperty("items").GetProperty("$ref").GetString());

        var listOperation = document.RootElement.GetProperty("paths").GetProperty("/api/students").GetProperty("get");
        foreach (var (path, responseType, parameters) in new[]
        {
            ("/api/gyms", "GymListResponse", new[] { "Page", "PageSize" }),
            ("/api/students/roster", "StudentRosterResponse", new[] { "Activo", "AppAccessState", "Descending", "Page", "PageSize", "PaymentStatus", "RoutineReviewDue", "Search", "Sort" }),
            ("/api/gyms/{gymId}/administrators/pending", "PendingAdministratorListResponse", new[] { "Page", "PageSize", "gymId" })
        })
        {
            var operation = document.RootElement.GetProperty("paths").GetProperty(path).GetProperty("get");
            Assert.EndsWith("/" + responseType, operation.GetProperty("responses").GetProperty("200").GetProperty("content")
                .GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
            Assert.Equal(parameters.Order(), operation.GetProperty("parameters").EnumerateArray()
                .Select(parameter => parameter.GetProperty("name").GetString()).Order());
            foreach (var status in new[] { "400", "401", "403", "500" })
                Assert.True(operation.GetProperty("responses").TryGetProperty(status, out _));
        }
        Assert.EndsWith("/StudentRosterRowResponse", schemas.GetProperty("StudentRosterResponse").GetProperty("properties")
            .GetProperty("items").GetProperty("items").GetProperty("$ref").GetString());
        var activationResponses = document.RootElement.GetProperty("paths").GetProperty("/api/account/activation")
            .GetProperty("post").GetProperty("responses");
        Assert.False(activationResponses.TryGetProperty("204", out _));
        Assert.EndsWith("/ActivationResponse", activationResponses.GetProperty("200").GetProperty("content")
            .GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        var listSchema = listOperation.GetProperty("responses").GetProperty("200").GetProperty("content")
            .GetProperty("application/json").GetProperty("schema");
        Assert.EndsWith("/StudentListResponse", listSchema.GetProperty("$ref").GetString());
        Assert.EndsWith("/StudentResponse", schemas.GetProperty("StudentListResponse").GetProperty("properties")
            .GetProperty("items").GetProperty("items").GetProperty("$ref").GetString());
        Assert.Equal(new[] { "Activo", "Page", "PageSize", "Search" }, listOperation.GetProperty("parameters")
            .EnumerateArray().Select(p => p.GetProperty("name").GetString()).Order());
        using var csrf = await client.GetAsync("/api/account/csrf");
        csrf.EnsureSuccessStatusCode();
        using var token = JsonDocument.Parse(await csrf.Content.ReadAsStringAsync());
        var tokenProperty = Assert.Single(token.RootElement.EnumerateObject());
        Assert.Equal("token", tokenProperty.Name);
        Assert.False(string.IsNullOrWhiteSpace(tokenProperty.Value.GetString()));
        Assert.True(csrf.Headers.CacheControl?.NoStore);
        Assert.True(csrf.Headers.CacheControl?.NoCache);
    }

    private static string[] InvalidMembers(object value)
    {
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(value, new ValidationContext(value), errors, validateAllProperties: true);
        return errors.SelectMany(error => error.MemberNames).Distinct().Order().ToArray();
    }
}
