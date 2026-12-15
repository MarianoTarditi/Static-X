using AutoMapper;
using AutoMapper.Internal;
using BLL;
using BLL.DTOs.Accounts;
using BLL.DTOs.Classes;
using BLL.DTOs.Gyms;
using BLL.DTOs.Students;
using BLL.DTOs.Payments;
using BLL.Mappings;
using DAL;
using DAL.Repositories.Models;
using Entity;
using Xunit;

namespace Static_X.Tests;

public sealed class MappingTests
{
    [Fact]
    public void Profiles_ConfigurationIsValid()
    {
        TestMapper.Configuration.AssertConfigurationIsValid();
    }

    [Fact]
    public void Profiles_ContainOnlyExplicitPersistedResultToResponseMapsInBll()
    {
        // Test-only configuration inspection prevents accidental reverse, request, or Identity maps.
        var maps = TestMapper.Configuration.Internal().GetAllTypeMaps();
        Assert.Equal(33, maps.Count);
        Assert.Contains(maps, map => map.SourceType == typeof(FeeReminderActivityProjection) &&
            map.DestinationType == typeof(ReminderActivityItemResponse) && map.Profile.Name == typeof(PaymentProfile).FullName);
        Assert.Contains(maps, map => map.SourceType == typeof(GymTrialRequest) && map.DestinationType == typeof(GymTrialRequestResponse) &&
            map.Profile.Name == typeof(GymProfile).FullName);
        Assert.Contains(maps, map => map.SourceType == typeof(ClassWaitlistOfferProjection) &&
            map.DestinationType == typeof(ClassWaitlistOfferResponse) && map.Profile.Name == typeof(ClassScheduleProfile).FullName);
        Assert.Contains(maps, map => map.SourceType == typeof(ClassWaitlistAdminEntryProjection) &&
            map.DestinationType == typeof(ClassWaitlistAdminEntryResponse) && map.Profile.Name == typeof(ClassScheduleProfile).FullName);
        var waitlistMap = Assert.Single(maps, map => map.DestinationType == typeof(ClassWaitlistPositionResponse));
        Assert.Equal(typeof(ClassWaitlistPositionProjection), waitlistMap.SourceType);
        Assert.Equal(typeof(ClassScheduleProfile).FullName, waitlistMap.Profile.Name);
        Assert.Equal(3L, TestMapper.Configuration.CreateMapper().Map<ClassWaitlistPositionResponse>(new ClassWaitlistPositionProjection(3)).Position);
        Assert.Contains(maps, map => map.SourceType == typeof(ClassOccupancyProjection) && map.DestinationType == typeof(ClassOccupancyResponse) &&
            map.Profile.Name == typeof(ClassScheduleProfile).FullName);
        Assert.Contains(maps, map => map.SourceType == typeof(ClassEnrolleeProjection) && map.DestinationType == typeof(ClassEnrolleeResponse) &&
            map.Profile.Name == typeof(ClassScheduleProfile).FullName);
        var bookingMap = Assert.Single(maps, map => map.DestinationType == typeof(ClassBookingItemResponse));
        Assert.Equal(typeof(ClassBookingProjection), bookingMap.SourceType);
        Assert.Equal(typeof(ClassScheduleProfile).FullName, bookingMap.Profile.Name);
        Assert.Contains(maps, map => map.SourceType == typeof(GymClassSession) && map.DestinationType == typeof(ClassScheduleResponse) &&
            map.Profile.Name == typeof(ClassScheduleProfile).FullName);
        Assert.Contains(maps, map => map.SourceType == typeof(StudentClassAgendaProjection) && map.DestinationType == typeof(StudentClassAgendaItemResponse) &&
            map.Profile.Name == typeof(ClassScheduleProfile).FullName);
        Assert.Contains(maps, map => map.SourceType == typeof(GymLogo) && map.DestinationType == typeof(GymLogoResponse) &&
            map.Profile.Name == typeof(GymProfile).FullName);
        Assert.Contains(maps, map => map.SourceType == typeof(Gym) && map.DestinationType == typeof(GymProfileSettingsResponse) &&
            map.Profile.Name == typeof(GymProfile).FullName);
        Assert.Contains(maps, map => map.SourceType == typeof(StudentRosterRow) && map.DestinationType == typeof(StudentRosterRowResponse));
        Assert.Contains(maps, map => map.SourceType == typeof(GymAdministratorProjection) && map.DestinationType == typeof(GymAdministratorResponse));
        Assert.Contains(maps, map => map.SourceType == typeof(GymSubscriptionEntry) && map.DestinationType == typeof(GymSubscriptionEntryResponse));
        Assert.Contains(maps, map => map.SourceType == typeof(MembershipOption) && map.DestinationType == typeof(MembershipResponse));
        Assert.Contains(maps, map => map.SourceType == typeof(LibraryVideo) && map.DestinationType == typeof(VideoResponse));
        Assert.Contains(maps, map => map.SourceType == typeof(DashboardStudentCounts) && map.DestinationType == typeof(DashboardStudentsResponse));
        Assert.Contains(maps, map => map.SourceType == typeof(Payment) && map.DestinationType == typeof(PaymentResponse));
        Assert.Contains(maps, map => map.SourceType == typeof(RecentPaymentProjection) && map.DestinationType == typeof(RecentPaymentResponse));
        var transactionMap = Assert.Single(maps, map => map.DestinationType == typeof(PaymentTransactionResponse));
        Assert.Equal(typeof(PaymentTransactionProjection), transactionMap.SourceType);
        Assert.Equal(typeof(PaymentProfile).FullName, transactionMap.Profile.Name);
        Assert.Contains(maps, map => map.SourceType == typeof(GymPassPrice) && map.DestinationType == typeof(PassPriceResponse));
        Assert.Contains(maps, map => map.SourceType == typeof(TrainerAccountProjection) && map.DestinationType == typeof(TrainerResponse));
        Assert.Contains(maps, map => map.SourceType == typeof(Student) && map.DestinationType == typeof(StudentResponse));
        Assert.Contains(maps, map => map.SourceType == typeof(Account) && map.DestinationType == typeof(AccountResponse));
        Assert.Contains(maps, map => map.SourceType == typeof(Account) && map.DestinationType == typeof(PendingAdministratorResponse));
        Assert.Contains(maps, map => map.SourceType == typeof(Gym) && map.DestinationType == typeof(GymResponse));
        Assert.Contains(maps, map => map.SourceType == typeof(StudentRoutine) && map.DestinationType == typeof(RoutineResponse));
        Assert.Contains(maps, map => map.SourceType == typeof(StudentRoutineDay) && map.DestinationType == typeof(RoutineDayResponse));
        Assert.Contains(maps, map => map.SourceType == typeof(StudentRoutineExercise) && map.DestinationType == typeof(RoutineExerciseResponse));
        Assert.All(new[] { typeof(StudentProfile), typeof(AccountProfile), typeof(GymProfile), typeof(PaymentProfile), typeof(RoutineProfile), typeof(DashboardProfile), typeof(VideoProfile), typeof(ClassScheduleProfile) }, profile =>
        {
            Assert.Same(typeof(StudentService).Assembly, profile.Assembly);
            Assert.Equal("BLL.Mappings", profile.Namespace);
            Assert.True(profile.IsSealed);
        });
    }

    [Fact]
    public void ClassScheduleProfile_MapsOfferDeadlineAndHoldAwareAvailabilityWithoutCountingHoldsAsReservations()
    {
        var id = Guid.NewGuid();
        var deadline = new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero).AddTicks(1);
        var offer = TestMapper.Instance.Map<ClassWaitlistOfferResponse>(new ClassWaitlistOfferProjection(id, deadline));
        Assert.Equal((id, deadline), (offer.OfferId, offer.ExpiresAt));
        var occupancy = TestMapper.Instance.Map<ClassOccupancyResponse>(new ClassOccupancyProjection(5, 2, false, 2));
        Assert.Equal((5, 2, 1, false), (occupancy.Capacity, occupancy.ActiveReservationCount, occupancy.AvailableSeats, occupancy.IsCancelled));
        Assert.Equal(0, TestMapper.Instance.Map<ClassOccupancyResponse>(new ClassOccupancyProjection(1, 1, false, 2)).AvailableSeats);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StudentProfile_MapsAllConstructorFieldsWithoutNormalizingOrExposingGym(bool active)
    {
        var source = new Student { Id = 43, GymId = 97, FirstName = " First name ", LastName = " Last name ", Email = " Mixed@Example.com ", IsActive = active };
        var result = TestMapper.Instance.Map<StudentResponse>(source);

        Assert.Equal((43, " First name ", " Last name ", " Mixed@Example.com "),
            (result.Id, result.Nombre, result.Apellido, result.Email));
        Assert.Equal(active, result.Activo);
        Assert.Equal(active, source.IsActive);
        Assert.Equal(new[] { "Activo", "Apellido", "Email", "Id", "Nombre" }, typeof(StudentResponse).GetProperties().Select(property => property.Name).Order());
        Assert.All(typeof(StudentResponse).GetProperties(), property => Assert.Null(property.SetMethod));
        Assert.Equal((43, 97, " First name ", " Last name ", " Mixed@Example.com "),
            (source.Id, source.GymId, source.FirstName, source.LastName, source.Email));
    }

    [Fact]
    public void AccountProfile_MapsOnlyDomainIdentityFields()
    {
        var result = TestMapper.Instance.Map<AccountResponse>(new Account("account-82", 31, " Mixed@Example.com ", AccountRole.Trainer));

        Assert.Equal(("account-82", 31, " Mixed@Example.com ", AccountRole.Trainer),
            (result.Id, result.GymId, result.Email, result.Role));
        Assert.Equal(new[] { "Email", "GymId", "Id", "IsPlatformAdministrator", "MembershipRevision", "Role" }, typeof(AccountResponse).GetProperties().Select(property => property.Name).Order());
    }

    [Fact]
    public void GymProfile_MapsReadOnlyConstructorFieldsWithoutTrimming()
    {
        var result = TestMapper.Instance.Map<GymResponse>(new Gym { Id = 61, Name = " Persisted gym " });

        Assert.Equal((61, " Persisted gym "), (result.Id, result.Nombre));
        Assert.True(result.IsEnabled);
        Assert.All(typeof(GymResponse).GetProperties(), property => Assert.Null(property.SetMethod));
    }

    [Fact]
    public void GymProfile_MapsOnlyPersistedLogoContentAndMediaType()
    {
        byte[] content = [0, 1, 255];
        var result = TestMapper.Instance.Map<GymLogoResponse>(new GymLogo { GymId = 61, Content = content, MediaType = "image/png" });

        Assert.Equal(content, result.Content);
        Assert.Equal("image/png", result.MediaType);
        Assert.Equal(new[] { "Content", "MediaType" }, typeof(GymLogoResponse).GetProperties().Select(property => property.Name).Order());
    }

    [Fact]
    public void AccountProfile_PendingAdministrator_MapsOnlyExactSafeFieldsWithoutNormalization()
    {
        var result = TestMapper.Instance.Map<PendingAdministratorResponse>(new Account("opaque", 31, " Mixed@Example.invalid ", AccountRole.GymAdmin));
        Assert.Equal(("opaque", " Mixed@Example.invalid "), (result.AccountId, result.Email));
        Assert.Equal(new[] { "AccountId", "Email" }, typeof(PendingAdministratorResponse).GetProperties().Select(property => property.Name).Order());
        Assert.Null(TestMapper.Instance.Map<PendingAdministratorResponse>((Account?)null));
        Assert.Empty(TestMapper.Instance.Map<PendingAdministratorResponse[]>(Array.Empty<Account>()));
        var items = TestMapper.Instance.Map<PendingAdministratorResponse[]>(new[]
        {
            new Account("z", 31, "z@example.invalid", AccountRole.GymAdmin),
            new Account("a", 31, "a@example.invalid", AccountRole.GymAdmin)
        });
        Assert.Equal(new[] { ("z", "z@example.invalid"), ("a", "a@example.invalid") }, items.Select(item => (item.AccountId, item.Email)));
    }

    [Fact]
    public void AccountProfile_TrainerProjection_MapsOnlySafeReadOnlyFieldsAndPreservesNullAndOrder()
    {
        var source = new TrainerAccountProjection("opaque", " Mixed@Example.invalid ", false, true);
        var result = TestMapper.Instance.Map<TrainerResponse>(source);
        Assert.Equal(("opaque", " Mixed@Example.invalid ", false, true), (result.AccountId, result.Email, result.IsEnabled, result.EmailConfirmed));
        Assert.Null(TestMapper.Instance.Map<TrainerResponse>((TrainerAccountProjection?)null));
        Assert.Empty(TestMapper.Instance.Map<TrainerResponse[]>(Array.Empty<TrainerAccountProjection>()));
        var items = TestMapper.Instance.Map<TrainerResponse[]>(new[] { source, new TrainerAccountProjection("second", "second@example.invalid", true, false) });
        Assert.Equal(new[] { "opaque", "second" }, items.Select(i => i.AccountId));
        Assert.Equal(new[] { "AccountId", "Email", "EmailConfirmed", "IsEnabled" }, typeof(TrainerResponse).GetProperties().Select(p => p.Name).Order());
        Assert.All(typeof(TrainerResponse).GetProperties(), p => Assert.Null(p.SetMethod));
        Assert.Throws<AutoMapperMappingException>(() => TestMapper.Instance.Map<TrainerResponse>(new IdentityAccount()));
        Assert.Throws<AutoMapperMappingException>(() => TestMapper.Instance.Map<TrainerAccountProjection>(result));
    }

    [Fact]
    public void Profiles_NullEntitiesRemainNull_AndStudentArraysPreserveOrderAndEmptyResults()
    {
        Assert.Null(TestMapper.Instance.Map<StudentResponse>((Student?)null));
        Assert.Null(TestMapper.Instance.Map<AccountResponse>((Account?)null));
        Assert.Null(TestMapper.Instance.Map<GymResponse>((Gym?)null));
        var result = TestMapper.Instance.Map<StudentResponse[]>(new[]
        {
            new Student { Id = 91, FirstName = "Zoe", LastName = "West", Email = "Z@EXAMPLE.COM" },
            new Student { Id = 12, FirstName = "Amy", LastName = "East", Email = "A@EXAMPLE.COM" }
        });

        Assert.Equal(new[] { (91, "Zoe", "West", "Z@EXAMPLE.COM"), (12, "Amy", "East", "A@EXAMPLE.COM") },
            result.Select(student => (student.Id, student.Nombre, student.Apellido, student.Email)));
        Assert.Empty(TestMapper.Instance.Map<StudentResponse[]>(Array.Empty<Student>()));
    }

    [Fact]
    public void Profiles_DoNotMapRequestsReverseResponsesOrIdentityCredentials()
    {
        var mapper = TestMapper.Instance;
        Assert.Throws<AutoMapperMappingException>(() => mapper.Map<LibraryVideo>(
            new VideoResponse(Guid.NewGuid(), Guid.NewGuid(), "Video", "exercise", null, 42)));
        Assert.Throws<AutoMapperMappingException>(() => mapper.Map<LibraryVideo>(new CreateVideoRequest()));
        Assert.Throws<AutoMapperMappingException>(() => mapper.Map<Student>(new StudentResponse(1, "Name", "Surname", "a@example.com", true)));
        Assert.Throws<AutoMapperMappingException>(() => mapper.Map<Account>(new AccountResponse("id", 2, "a@example.com", AccountRole.Student)));
        Assert.Throws<AutoMapperMappingException>(() => mapper.Map<Gym>(new GymResponse(3, "Gym")));
        Assert.Throws<AutoMapperMappingException>(() => mapper.Map<Student>(new CreateStudentRequest()));
        Assert.Throws<AutoMapperMappingException>(() => mapper.Map<Student>(new UpdateStudentRequest()));
        Assert.Throws<AutoMapperMappingException>(() => mapper.Map<IdentityAccount>(new CreateAccountRequest("a@example.com", "not-a-real-password")));
        Assert.Throws<AutoMapperMappingException>(() => mapper.Map<AccountResponse>(new IdentityAccount { PasswordHash = "not-a-real-hash", SecurityStamp = "not-a-real-stamp" }));
        Assert.Throws<AutoMapperMappingException>(() => mapper.Map<Account>(new PendingAdministratorResponse("id", "a@example.invalid")));
        Assert.Throws<AutoMapperMappingException>(() => mapper.Map<PendingAdministratorResponse>(new IdentityAccount { PasswordHash = "private" }));
    }
}
