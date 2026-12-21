using BLL;
using AutoMapper;
using AutoMapper.Internal;
using BLL.Interfaces;
using BLL.Services.Interfaces;
using BLL.DTOs.Accounts;
using BLL.DTOs.Activations;
using BLL.DTOs.Gyms;
using BLL.DTOs.Students;
using DAL;
using DAL.Repositories.Implementation;
using DAL.Repositories.Interfaces;
using Entity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using System.Reflection;
using System.Reflection.Emit;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace Static_X.Tests;

public class ArchitectureTests
{
    [Fact]
    public void RenamedEntitySurface_UsesRequestedClrNamesWithoutObsoleteAliases()
    {
        var assembly = typeof(Account).Assembly;
        var expected = new Dictionary<string, string[]>
        {
            ["Entity.Student"] = ["GymId", "FirstName", "LastName", "IsActive"],
            ["Entity.Gym"] = ["Name"],
            ["DAL.IdentityAccount"] = ["GymId", "Role", "IsEnabled"],
            ["DAL.GymProvisioningRecord"] = ["IdempotencyKey", "InitialAdminAccountId"],
            ["DAL.Repositories.Interfaces.ActivationDelivery"] = ["LeaseId", "RecipientEmail", "OutboxEntryId"]
        };
        foreach (var (name, properties) in expected)
        {
            var type = assembly.GetType(name);
            Assert.NotNull(type);
            foreach (var property in properties) Assert.NotNull(type.GetProperty(property));
        }
        foreach (var name in new[] { "Entity.Alumno", "Entity.Gimnasio", "DAL.GymAccount", "DAL.ProvisioningRequest" })
            Assert.Null(assembly.GetType(name));
        Assert.All(new[] { "GimnasioId", "Nombre", "Apellido", "Activo" }, name => Assert.Null(typeof(Student).GetProperty(name)));
        Assert.Null(typeof(Gym).GetProperty("Nombre"));
        Assert.All(new[] { "Key", "AccountId" }, name => Assert.Null(typeof(GymProvisioningRecord).GetProperty(name)));
        Assert.All(new[] { "LeaseOwner", "Email", "JobId" }, name => Assert.Null(typeof(ActivationDelivery).GetProperty(name)));
        Assert.Equal(new[] { "OutboxEntryId", "InvitationId", "LeaseId", "RecipientEmail", "ProtectedToken", "RecipientName", "GymName" },
            typeof(ActivationDelivery).GetConstructors().Single().GetParameters().Select(parameter => parameter.Name));
        Assert.Equal(new[] { 1, 2, 3, 4 }, AccountRole.All.Select(role => (int)role));
    }

    [Fact]
    public void RenamedProperties_RetainLegacyColumnsKeysAndIndexes()
    {
        using var context = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var model = context.GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>().Model;
        var student = model.FindEntityType(typeof(Student))!;
        Assert.Equal("Alumnos", student.GetTableName());
        foreach (var (property, column) in new[] { ("GymId", "GimnasioId"), ("FirstName", "Nombre"), ("LastName", "Apellido"), ("IsActive", "Activo") })
            Assert.Equal(column, student.FindProperty(property)!.GetColumnName());
        Assert.Equal("AK_Alumnos_GimnasioId_Id", student.GetKeys().Single(key => key.Properties.Select(p => p.Name).SequenceEqual(new[] { "GymId", "Id" })).GetName());
        Assert.Equal("IX_Alumnos_GimnasioId_Email", student.GetIndexes().Single(index => index.Properties.Select(p => p.Name).SequenceEqual(new[] { "GymId", "Email" })).GetDatabaseName());
        Assert.Equal("FK_Alumnos_Gimnasios_GimnasioId", student.GetForeignKeys().Single(key => key.PrincipalEntityType.ClrType == typeof(Gym)).GetConstraintName());
        var gym = model.FindEntityType(typeof(Gym))!;
        Assert.Equal("Gimnasios", gym.GetTableName());
        Assert.Equal("Nombre", gym.FindProperty(nameof(Gym.Name))!.GetColumnName());
        var request = model.FindEntityType(typeof(GymProvisioningRecord))!;
        Assert.Equal("ProvisioningRequests", request.GetTableName());
        Assert.Equal("Key", request.FindProperty(nameof(GymProvisioningRecord.IdempotencyKey))!.GetColumnName());
        Assert.Equal("AccountId", request.FindProperty(nameof(GymProvisioningRecord.InitialAdminAccountId))!.GetColumnName());
        Assert.Equal("PK_ProvisioningRequests", request.FindPrimaryKey()!.GetName());
        Assert.Contains(request.GetIndexes(), index => index.GetDatabaseName() == "IX_ProvisioningRequests_AccountId");
        Assert.Equal("LeaseOwner", model.FindEntityType(typeof(ActivationOutbox))!.FindProperty(nameof(ActivationOutbox.LeaseOwner))!.GetColumnName());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IdentityTokens_PreservePurposesAcrossGenericUserTypes(bool dedicatedReset)
    {
        using var legacyContext = new Microsoft.AspNetCore.Identity.EntityFrameworkCore.IdentityUserContext<IdentityUser>(
            new DbContextOptionsBuilder<Microsoft.AspNetCore.Identity.EntityFrameworkCore.IdentityUserContext<IdentityUser>>()
                .UseSqlite("Data Source=:memory:").Options);
        using var currentContext = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>().UseSqlite("Data Source=:memory:").Options);
        using var services = new ServiceCollection().BuildServiceProvider();
        using var legacyManager = Manager(new Microsoft.AspNetCore.Identity.EntityFrameworkCore.UserOnlyStore<IdentityUser>(legacyContext));
        using var currentManager = Manager(new Microsoft.AspNetCore.Identity.EntityFrameworkCore.UserOnlyStore<IdentityAccount, StaticXDbContext>(currentContext));
        var protection = new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider();
        var expectedName = dedicatedReset ? "Static-X.PasswordReset.Identity.v1" : "DataProtectorTokenProvider";
        var oldOptions = new DataProtectionTokenProviderOptions { Name = expectedName, TokenLifespan = TimeSpan.FromMinutes(dedicatedReset ? 30 : 1440) };
        var legacy = new DataProtectorTokenProvider<IdentityUser>(protection, Options.Create(oldOptions),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<DataProtectorTokenProvider<IdentityUser>>.Instance);
        DataProtectorTokenProvider<IdentityAccount> current = dedicatedReset
            ? new PasswordResetTokenProvider(protection, Options.Create(new PasswordResetTokenProviderOptions()),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<DataProtectorTokenProvider<IdentityAccount>>.Instance)
            : new DataProtectorTokenProvider<IdentityAccount>(protection, Options.Create(new DataProtectionTokenProviderOptions()),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<DataProtectorTokenProvider<IdentityAccount>>.Instance);
        Assert.Equal(expectedName, current.Name);
        Assert.Equal("Static-X.PasswordReset", PasswordResetTokenProvider.ProviderName);
        Assert.Equal(TimeSpan.FromMinutes(30), new PasswordResetTokenProviderOptions().TokenLifespan);
        var previousUser = new IdentityUser { Id = "persisted-id", SecurityStamp = "persisted-stamp" };
        var renamedUser = new IdentityAccount { Id = previousUser.Id, SecurityStamp = previousUser.SecurityStamp };
        var token = await legacy.GenerateAsync("ResetPassword", legacyManager, previousUser);
        Assert.True(await current.ValidateAsync("ResetPassword", token, currentManager, renamedUser));
        var currentToken = await current.GenerateAsync("ResetPassword", currentManager, renamedUser);
        Assert.True(await legacy.ValidateAsync("ResetPassword", currentToken, legacyManager, previousUser));
        Assert.False(await current.ValidateAsync("EmailConfirmation", token, currentManager, renamedUser));
        renamedUser.SecurityStamp = "rotated-stamp";
        Assert.False(await current.ValidateAsync("ResetPassword", token, currentManager, renamedUser));

        UserManager<TUser> Manager<TUser>(IUserStore<TUser> store) where TUser : class =>
            new(store, Options.Create(new IdentityOptions()), new PasswordHasher<TUser>(), [], [],
                new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(), services,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<UserManager<TUser>>.Instance);
    }

    [Fact]
    public void UnifiedIdentityCutover_AddsOnlyApprovedRelationalDifferencesToFrozenHistory()
    {
        using var context = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var assembly = context.GetService<IMigrationsAssembly>();
        var migration = assembly.CreateMigration(assembly.Migrations["20261125013528_AddVideoLibrary"], context.Database.ProviderName!);
        var frozen = context.GetService<Microsoft.EntityFrameworkCore.Infrastructure.IModelRuntimeInitializer>()
            .Initialize(migration.TargetModel, designTime: true);
        var cutover = assembly.CreateMigration(assembly.Migrations["20261127012847_AddUnifiedIdentityMemberships"], context.Database.ProviderName!);
        var current = context.GetService<Microsoft.EntityFrameworkCore.Infrastructure.IModelRuntimeInitializer>()
            .Initialize(cutover.TargetModel, designTime: true);
        var differences = context.GetService<IMigrationsModelDiffer>().GetDifferences(frozen.GetRelationalModel(), current.GetRelationalModel());
        Assert.Equal(15, differences.Count);
        Assert.Equal(new[] { "ActivationInvitations.RequiresOwnershipAcceptance", "AspNetUsers.IsPlatformAdministrator", "Gimnasios.IsEnabled" },
            differences.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.AddColumnOperation>().Select(c => c.Table + "." + c.Name).Order());
        var table = Assert.Single(differences.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>());
        Assert.Equal("GymMemberships", table.Name);
        Assert.Equal(new[] { "AccountId", "GymId" }, table.PrimaryKey!.Columns);
        Assert.Equal(new[] { "EmailIndex", "GlobalEmailIndex", "IX_Alumnos_AccountId", "IX_AspNetUsers_GymId_NormalizedEmail" },
            differences.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.DropIndexOperation>().Select(i => i.Name).Order());
        Assert.Equal(new[] { "CK_AspNetUsers_RoleGym", "CK_AspNetUsers_StudentSuspension" },
            differences.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.DropCheckConstraintOperation>().Select(c => c.Name).Order());
        Assert.Equal(new[] { "EmailIndex", "IX_Alumnos_AccountId", "IX_Alumnos_GimnasioId_AccountId", "IX_AspNetUsers_GymId", "IX_GymMemberships_GymId" },
            differences.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateIndexOperation>().Select(i => i.Name).Order());
        var target = assembly.CreateMigration(assembly.Migrations["20261128170435_AddGymSubscriptions"], context.Database.ProviderName!);
        var draft = context.GetService<Microsoft.EntityFrameworkCore.Infrastructure.IModelRuntimeInitializer>().Initialize(target.TargetModel, designTime: true);
        var subscriptionChanges = context.GetService<IMigrationsModelDiffer>().GetDifferences(current.GetRelationalModel(), draft.GetRelationalModel());
        Assert.Equal(6, subscriptionChanges.Count);
        Assert.Equal(new[] { "GymSubscriptionEntries", "GymSubscriptions" }, subscriptionChanges
            .OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>().Select(t => t.Name).Order());
        var reception = assembly.CreateMigration(assembly.Migrations["20261129000000_AddManualReception"], context.Database.ProviderName!);
        var receptionDraft = context.GetService<Microsoft.EntityFrameworkCore.Infrastructure.IModelRuntimeInitializer>()
            .Initialize(reception.TargetModel, designTime: true);
        var receptionChanges = context.GetService<IMigrationsModelDiffer>().GetDifferences(draft.GetRelationalModel(), receptionDraft.GetRelationalModel());
        Assert.Equal(2, receptionChanges.Count);
        Assert.Equal("ReceptionAttempts", Assert.Single(receptionChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>()).Name);
        Assert.IsType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateIndexOperation>(receptionChanges[1]);
        var settings = assembly.CreateMigration(assembly.Migrations["20261130000000_AddGymProfileSettings"], context.Database.ProviderName!);
        var settingsDraft = context.GetService<Microsoft.EntityFrameworkCore.Infrastructure.IModelRuntimeInitializer>()
            .Initialize(settings.TargetModel, designTime: true);
        var settingsChanges = context.GetService<IMigrationsModelDiffer>().GetDifferences(receptionDraft.GetRelationalModel(), settingsDraft.GetRelationalModel());
        Assert.Equal(new[] { "Address", "ContactEmail", "DisplayName", "Phone" }, settingsChanges
            .Select(operation => Assert.IsType<Microsoft.EntityFrameworkCore.Migrations.Operations.AddColumnOperation>(operation).Name).Order());
        var logo = assembly.CreateMigration(assembly.Migrations["20261201000000_AddGymLogos"], context.Database.ProviderName!);
        var logoDraft = context.GetService<Microsoft.EntityFrameworkCore.Infrastructure.IModelRuntimeInitializer>()
            .Initialize(logo.TargetModel, designTime: true);
        var logoChanges = context.GetService<IMigrationsModelDiffer>().GetDifferences(settingsDraft.GetRelationalModel(), logoDraft.GetRelationalModel());
        Assert.Equal("GymLogos", Assert.IsType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>(Assert.Single(logoChanges)).Name);
        var qr = assembly.CreateMigration(assembly.Migrations["20261202000000_AddReceptionQr"], context.Database.ProviderName!);
        var qrDraft = context.GetService<Microsoft.EntityFrameworkCore.Infrastructure.IModelRuntimeInitializer>()
            .Initialize(qr.TargetModel, designTime: true);
        var qrChanges = context.GetService<IMigrationsModelDiffer>().GetDifferences(logoDraft.GetRelationalModel(), qrDraft.GetRelationalModel());
        Assert.Collection(qrChanges,
            operation =>
            {
                var column = Assert.IsType<Microsoft.EntityFrameworkCore.Migrations.Operations.AddColumnOperation>(operation);
                Assert.Equal(("ReceptionAttempts", "PassId", true), (column.Table, column.Name, column.IsNullable));
            },
            operation =>
            {
                var index = Assert.IsType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateIndexOperation>(operation);
                Assert.Equal(("ReceptionAttempts", "PassId", true, "[PassId] IS NOT NULL"),
                    (index.Table, Assert.Single(index.Columns), index.IsUnique, index.Filter));
            });
        var classes = assembly.CreateMigration(assembly.Migrations["20261203000000_AddClassSchedule"], context.Database.ProviderName!);
        var classDraft = context.GetService<IModelRuntimeInitializer>().Initialize(classes.TargetModel, designTime: true);
        var classChanges = context.GetService<IMigrationsModelDiffer>().GetDifferences(qrDraft.GetRelationalModel(), classDraft.GetRelationalModel());
        Assert.Equal(2, classChanges.Count);
        Assert.Equal("GymClassSessions", Assert.Single(classChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>()).Name);
        Assert.Equal("GymClassSessions", Assert.Single(classChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateIndexOperation>()).Table);
        var bookings = assembly.CreateMigration(assembly.Migrations["20261204000000_AddClassBookings"], context.Database.ProviderName!);
        var bookingDraft = context.GetService<IModelRuntimeInitializer>().Initialize(bookings.TargetModel, designTime: true);
        var bookingChanges = context.GetService<IMigrationsModelDiffer>().GetDifferences(classDraft.GetRelationalModel(), bookingDraft.GetRelationalModel());
        Assert.Equal(4, bookingChanges.Count);
        Assert.Equal("GymClassSessions", Assert.Single(bookingChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.AddUniqueConstraintOperation>()).Table);
        Assert.Equal("ClassBookings", Assert.Single(bookingChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>()).Name);
        Assert.Equal(2, bookingChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateIndexOperation>().Count());
        var waitlist = assembly.CreateMigration(assembly.Migrations["20261205000000_AddClassWaitlist"], context.Database.ProviderName!);
        var waitlistDraft = context.GetService<IModelRuntimeInitializer>().Initialize(waitlist.TargetModel, designTime: true);
        var waitlistChanges = context.GetService<IMigrationsModelDiffer>().GetDifferences(bookingDraft.GetRelationalModel(), waitlistDraft.GetRelationalModel());
        Assert.Equal(5, waitlistChanges.Count);
        Assert.Equal("ClassWaitlistEntries", Assert.Single(waitlistChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>()).Name);
        var waitlistIndexes = waitlistChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateIndexOperation>().ToArray();
        Assert.Equal(4, waitlistIndexes.Length);
        Assert.All(waitlistIndexes, index => Assert.Equal("ClassWaitlistEntries", index.Table));
        var holds = assembly.CreateMigration(assembly.Migrations["20261206000000_AddClassWaitlistHolds"], context.Database.ProviderName!);
        var holdsDraft = context.GetService<IModelRuntimeInitializer>().Initialize(holds.TargetModel, designTime: true);
        var differ = context.GetService<IMigrationsModelDiffer>();
        var holdChanges = differ.GetDifferences(waitlistDraft.GetRelationalModel(), holdsDraft.GetRelationalModel());
        Assert.Equal(8, holdChanges.Count);
        Assert.Equal("ClassWaitlistEntries", Assert.Single(holdChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.DropCheckConstraintOperation>()).Table);
        Assert.Equal("ClassWaitlistEntries", Assert.Single(holdChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.AddCheckConstraintOperation>()).Table);
        Assert.Equal("ClassWaitlistEntries", Assert.Single(holdChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.AddUniqueConstraintOperation>()).Table);
        Assert.Equal("ClassWaitlistHolds", Assert.Single(holdChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>()).Name);
        Assert.Equal(4, holdChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateIndexOperation>().Count());
        Assert.All(holdChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateIndexOperation>(),
            index => Assert.Equal("ClassWaitlistHolds", index.Table));
        var notices = assembly.CreateMigration(assembly.Migrations["20261207121804_AddClassWaitlistNotices"], context.Database.ProviderName!);
        var noticesDraft = context.GetService<IModelRuntimeInitializer>().Initialize(notices.TargetModel, designTime: true);
        var noticeChanges = differ.GetDifferences(holdsDraft.GetRelationalModel(), noticesDraft.GetRelationalModel());
        Assert.Equal(3, noticeChanges.Count);
        Assert.Equal("ClassWaitlistHolds", Assert.Single(noticeChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.AddUniqueConstraintOperation>()).Table);
        Assert.Equal("ClassWaitlistNotices", Assert.Single(noticeChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>()).Name);
        Assert.Equal("ClassWaitlistNotices", Assert.Single(noticeChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateIndexOperation>()).Table);
        var consent = assembly.CreateMigration(assembly.Migrations["20261207135119_AddWaitlistWhatsAppConsent"], context.Database.ProviderName!);
        var consentDraft = context.GetService<Microsoft.EntityFrameworkCore.Infrastructure.IModelRuntimeInitializer>()
            .Initialize(consent.TargetModel, designTime: true);
        var consentChanges = differ.GetDifferences(noticesDraft.GetRelationalModel(), consentDraft.GetRelationalModel());
        Assert.Equal(4, consentChanges.Count);
        Assert.Equal("WaitlistWhatsAppConsents", Assert.Single(consentChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>()).Name);
        Assert.Equal(3, consentChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateIndexOperation>().Count());
        var dispatch = assembly.CreateMigration(assembly.Migrations["20261208000000_AddClassWaitlistDispatch"], context.Database.ProviderName!);
        var dispatchDraft = context.GetService<IModelRuntimeInitializer>().Initialize(dispatch.TargetModel, designTime: true);
        var dispatchChanges = differ.GetDifferences(consentDraft.GetRelationalModel(), dispatchDraft.GetRelationalModel());
        Assert.Equal(5, dispatchChanges.Count);
        Assert.Equal(new[] { "DispatchStartedAt", "ProviderMessageId" }, dispatchChanges
            .OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.AddColumnOperation>().Select(c => c.Name).Order());
        var status = assembly.CreateMigration(assembly.Migrations["20261208010000_AddClassWaitlistDispatchStatus"], context.Database.ProviderName!);
        var statusDraft = context.GetService<IModelRuntimeInitializer>().Initialize(status.TargetModel, designTime: true);
        var statusChanges = differ.GetDifferences(dispatchDraft.GetRelationalModel(), statusDraft.GetRelationalModel());
        Assert.Equal(8, statusChanges.Count);
        Assert.Equal(new[] { "DeliveryEvidence", "DispatchPhoneNumberId", "DispatchWabaId", "StatusConflict", "StatusMessageId" }, statusChanges
            .OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.AddColumnOperation>().Select(c => c.Name).Order());
        Assert.Equal(2, statusChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateIndexOperation>().Count());
        Assert.Equal("CK_ClassWaitlistNotices_Status", Assert.Single(statusChanges
            .OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.AddCheckConstraintOperation>()).Name);
        var attendance = assembly.CreateMigration(assembly.Migrations["20261208225908_AddClassAttendance"], context.Database.ProviderName!);
        var attendanceDraft = context.GetService<IModelRuntimeInitializer>().Initialize(attendance.TargetModel, designTime: true);
        var attendanceChanges = differ.GetDifferences(statusDraft.GetRelationalModel(), attendanceDraft.GetRelationalModel());
        Assert.Equal(3, attendanceChanges.Count);
        Assert.Equal("ClassAttendances", Assert.Single(attendanceChanges
            .OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>()).Name);
        var movements = assembly.CreateMigration(assembly.Migrations["20261208233940_AddStudentMovements"], context.Database.ProviderName!);
        var movementsDraft = context.GetService<IModelRuntimeInitializer>().Initialize(movements.TargetModel, designTime: true);
        var movementChanges = differ.GetDifferences(attendanceDraft.GetRelationalModel(), movementsDraft.GetRelationalModel());
        Assert.Equal(4, movementChanges.Count);
        Assert.Equal(new[] { "StudentMovementCoverage", "StudentMovements" }, movementChanges
            .OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>().Select(table => table.Name).Order());
        var cashClosing = assembly.CreateMigration(assembly.Migrations["20261209163007_AddCashClosings"], context.Database.ProviderName!);
        var cashClosingDraft = context.GetService<IModelRuntimeInitializer>().Initialize(cashClosing.TargetModel, designTime: true);
        var cashClosingChanges = differ.GetDifferences(movementsDraft.GetRelationalModel(), cashClosingDraft.GetRelationalModel());
        Assert.Equal(4, cashClosingChanges.Count);
        Assert.Equal(new[] { "CashClosingMethods", "CashClosings" }, cashClosingChanges
            .OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>().Select(table => table.Name).Order());
        var grace = assembly.CreateMigration(assembly.Migrations["20261209220712_AddReceptionGracePeriod"], context.Database.ProviderName!);
        var graceDraft = context.GetService<IModelRuntimeInitializer>().Initialize(grace.TargetModel, designTime: true);
        Assert.Equal(4, differ.GetDifferences(cashClosingDraft.GetRelationalModel(), graceDraft.GetRelationalModel()).Count);
        var rules = assembly.CreateMigration(assembly.Migrations["20261209222125_AddReceptionWarningsAndExceptions"], context.Database.ProviderName!);
        var rulesDraft = context.GetService<IModelRuntimeInitializer>().Initialize(rules.TargetModel, designTime: true);
        Assert.Equal(4, differ.GetDifferences(graceDraft.GetRelationalModel(), rulesDraft.GetRelationalModel()).Count);
        var links = assembly.CreateMigration(assembly.Migrations["20261210010331_AddReceptionPaymentLinks"], context.Database.ProviderName!);
        var linksDraft = context.GetService<IModelRuntimeInitializer>().Initialize(links.TargetModel, designTime: true);
        Assert.Equal(7, differ.GetDifferences(rulesDraft.GetRelationalModel(), linksDraft.GetRelationalModel()).Count);
        var devices = assembly.CreateMigration(assembly.Migrations["20261210011211_AddReceptionDevices"], context.Database.ProviderName!);
        var devicesDraft = context.GetService<IModelRuntimeInitializer>().Initialize(devices.TargetModel, designTime: true);
        Assert.Equal(2, differ.GetDifferences(linksDraft.GetRelationalModel(), devicesDraft.GetRelationalModel()).Count);
        var visits = assembly.CreateMigration(assembly.Migrations["20261210011903_AddReceptionVisits"], context.Database.ProviderName!);
        var visitsDraft = context.GetService<IModelRuntimeInitializer>().Initialize(visits.TargetModel, designTime: true);
        Assert.Equal(4, differ.GetDifferences(devicesDraft.GetRelationalModel(), visitsDraft.GetRelationalModel()).Count);
        var offline = assembly.CreateMigration(assembly.Migrations["20261210012539_AddReceptionOfflineRecords"], context.Database.ProviderName!);
        var offlineDraft = context.GetService<IModelRuntimeInitializer>().Initialize(offline.TargetModel, designTime: true);
        Assert.Equal(7, differ.GetDifferences(visitsDraft.GetRelationalModel(), offlineDraft.GetRelationalModel()).Count);
        var plans = assembly.CreateMigration(assembly.Migrations["20261210013730_AddGymPlans"], context.Database.ProviderName!);
        var plansDraft = context.GetService<IModelRuntimeInitializer>().Initialize(plans.TargetModel, designTime: true);
        Assert.Equal(3, differ.GetDifferences(offlineDraft.GetRelationalModel(), plansDraft.GetRelationalModel()).Count);
        var planPrices = assembly.CreateMigration(assembly.Migrations["20261210014536_AddGymPlanPrices"], context.Database.ProviderName!);
        var planPricesDraft = context.GetService<IModelRuntimeInitializer>().Initialize(planPrices.TargetModel, designTime: true);
        Assert.Equal(5, differ.GetDifferences(plansDraft.GetRelationalModel(), planPricesDraft.GetRelationalModel()).Count);
        var adjustments = assembly.CreateMigration(assembly.Migrations["20261210015208_AddStudentPaymentAdjustments"], context.Database.ProviderName!);
        var adjustmentsDraft = context.GetService<IModelRuntimeInitializer>().Initialize(adjustments.TargetModel, designTime: true);
        Assert.Equal(8, differ.GetDifferences(planPricesDraft.GetRelationalModel(), adjustmentsDraft.GetRelationalModel()).Count);
        var dayPasses = assembly.CreateMigration(assembly.Migrations["20261210020525_AddReceptionDayPasses"], context.Database.ProviderName!);
        var dayPassesDraft = context.GetService<IModelRuntimeInitializer>().Initialize(dayPasses.TargetModel, designTime: true);
        Assert.Equal(10, differ.GetDifferences(adjustmentsDraft.GetRelationalModel(), dayPassesDraft.GetRelationalModel()).Count);
        var setup = assembly.CreateMigration(assembly.Migrations["20261210124005_AddGymSetupProgress"], context.Database.ProviderName!);
        var setupDraft = context.GetService<IModelRuntimeInitializer>().Initialize(setup.TargetModel, designTime: true);
        Assert.Single(differ.GetDifferences(dayPassesDraft.GetRelationalModel(), setupDraft.GetRelationalModel()));
        var assignments = assembly.CreateMigration(assembly.Migrations["20261210173235_AddStudentTrainerAssignments"], context.Database.ProviderName!);
        var assignmentsDraft = context.GetService<IModelRuntimeInitializer>().Initialize(assignments.TargetModel, designTime: true);
        Assert.Equal(2, differ.GetDifferences(setupDraft.GetRelationalModel(), assignmentsDraft.GetRelationalModel()).Count);
        // The two branches below diverged after AddStudentTrainerAssignments and were merged; each migration's target model is
        // compared with its own branch predecessor because neither branch's Designer models contain the other branch's changes.
        // Account branch: personal display name and account sessions.
        var personalProfile = assembly.CreateMigration(assembly.Migrations["20261211011157_AddPersonalDisplayName"], context.Database.ProviderName!);
        var personalProfileDraft = context.GetService<IModelRuntimeInitializer>().Initialize(personalProfile.TargetModel, designTime: true);
        Assert.Single(differ.GetDifferences(assignmentsDraft.GetRelationalModel(), personalProfileDraft.GetRelationalModel()));
        var sessions = assembly.CreateMigration(assembly.Migrations["20261211161022_AddAccountSessions"], context.Database.ProviderName!);
        var sessionsDraft = context.GetService<IModelRuntimeInitializer>().Initialize(sessions.TargetModel, designTime: true);
        Assert.Equal(2, differ.GetDifferences(personalProfileDraft.GetRelationalModel(), sessionsDraft.GetRelationalModel()).Count);
        // Operations branch: routines, bookings and notifications.
        var exerciseVideos = assembly.CreateMigration(assembly.Migrations["20261211203939_AddRoutineExerciseVideo"], context.Database.ProviderName!);
        var exerciseVideosDraft = context.GetService<IModelRuntimeInitializer>().Initialize(exerciseVideos.TargetModel, designTime: true);
        Assert.Equal(3, differ.GetDifferences(assignmentsDraft.GetRelationalModel(), exerciseVideosDraft.GetRelationalModel()).Count);
        var routineReview = assembly.CreateMigration(assembly.Migrations["20261212004858_AddRoutineReviewDate"], context.Database.ProviderName!);
        var routineReviewDraft = context.GetService<IModelRuntimeInitializer>().Initialize(routineReview.TargetModel, designTime: true);
        Assert.Single(differ.GetDifferences(exerciseVideosDraft.GetRelationalModel(), routineReviewDraft.GetRelationalModel()));
        var completions = assembly.CreateMigration(assembly.Migrations["20261212010614_AddStudentExerciseCompletions"], context.Database.ProviderName!);
        var completionsDraft = context.GetService<IModelRuntimeInitializer>().Initialize(completions.TargetModel, designTime: true);
        Assert.IsType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>(Assert.Single(
            differ.GetDifferences(routineReviewDraft.GetRelationalModel(), completionsDraft.GetRelationalModel())));
        var weeklyLimit = assembly.CreateMigration(assembly.Migrations["20261212011521_AddWeeklyBookingLimit"], context.Database.ProviderName!);
        var weeklyLimitDraft = context.GetService<IModelRuntimeInitializer>().Initialize(weeklyLimit.TargetModel, designTime: true);
        Assert.Equal(2, differ.GetDifferences(completionsDraft.GetRelationalModel(), weeklyLimitDraft.GetRelationalModel()).Count);
        var inbox = assembly.CreateMigration(assembly.Migrations["20261212181213_AddNotificationInbox"], context.Database.ProviderName!);
        var inboxDraft = context.GetService<IModelRuntimeInitializer>().Initialize(inbox.TargetModel, designTime: true);
        var inboxChanges = differ.GetDifferences(weeklyLimitDraft.GetRelationalModel(), inboxDraft.GetRelationalModel());
        Assert.Equal("InboxNotifications", Assert.Single(inboxChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>()).Name);
        Assert.Equal(5, inboxChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateIndexOperation>().Count());
        Assert.Equal(6, inboxChanges.Count);
        var preferences = assembly.CreateMigration(assembly.Migrations["20261212182705_AddNotificationPreferencesAndPaymentVoids"], context.Database.ProviderName!);
        var preferencesDraft = context.GetService<IModelRuntimeInitializer>().Initialize(preferences.TargetModel, designTime: true);
        var preferenceChanges = differ.GetDifferences(inboxDraft.GetRelationalModel(), preferencesDraft.GetRelationalModel());
        Assert.Equal("NotificationPreferences", Assert.Single(preferenceChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>()).Name);
        Assert.Equal(10, preferenceChanges.Count);
        var classNotifications = assembly.CreateMigration(assembly.Migrations["20261212183326_AddClassCancellationNotifications"], context.Database.ProviderName!);
        var classNotificationsDraft = context.GetService<IModelRuntimeInitializer>().Initialize(classNotifications.TargetModel, designTime: true);
        Assert.Equal(9, differ.GetDifferences(preferencesDraft.GetRelationalModel(), classNotificationsDraft.GetRelationalModel()).Count);
        var trialMigration = assembly.CreateMigration(assembly.Migrations["20261213014412_AddGymTrialRequests"], context.Database.ProviderName!);
        var trialDraft = context.GetService<IModelRuntimeInitializer>().Initialize(trialMigration.TargetModel, designTime: true);
        var trialChanges = differ.GetDifferences(classNotificationsDraft.GetRelationalModel(), trialDraft.GetRelationalModel());
        Assert.Equal(2, trialChanges.Count);
        Assert.Equal("GymTrialRequests", Assert.Single(trialChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>()).Name);
        var consentMigration = assembly.CreateMigration(assembly.Migrations["20261213020933_AddFeeReminderConsent"], context.Database.ProviderName!);
        var reminderConsentDraft = context.GetService<IModelRuntimeInitializer>().Initialize(consentMigration.TargetModel, designTime: true);
        var reminderConsentChanges = differ.GetDifferences(trialDraft.GetRelationalModel(), reminderConsentDraft.GetRelationalModel());
        Assert.Equal(2, reminderConsentChanges.Count);
        Assert.Equal("FeeReminderConsents", Assert.Single(reminderConsentChanges.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>()).Name);
        var reminderVerification = assembly.CreateMigration(assembly.Migrations["20261213021942_AddFeeReminderVerification"], context.Database.ProviderName!);
        var reminderVerificationDraft = context.GetService<IModelRuntimeInitializer>().Initialize(reminderVerification.TargetModel, designTime: true);
        Assert.Equal(5, differ.GetDifferences(reminderConsentDraft.GetRelationalModel(), reminderVerificationDraft.GetRelationalModel()).Count);
        var simulationMigration = assembly.CreateMigration(assembly.Migrations["20261213205855_AddFeeReminderSimulations"], context.Database.ProviderName!);
        var simulationDraft = context.GetService<IModelRuntimeInitializer>().Initialize(simulationMigration.TargetModel, designTime: true);
        // The delivery migration must contain both branch tips plus the additive reminder storage.
        var deliveryMigration = assembly.CreateMigration(assembly.Migrations["20261215022151_AddFeeReminderDelivery"], context.Database.ProviderName!);
        var deliveryDraft = context.GetService<IModelRuntimeInitializer>().Initialize(deliveryMigration.TargetModel, designTime: true);
        static string[] Shape(IReadOnlyList<Microsoft.EntityFrameworkCore.Migrations.Operations.MigrationOperation> operations) => operations
            .Select(operation => operation switch
            {
                Microsoft.EntityFrameworkCore.Migrations.Operations.ColumnOperation column => $"{operation.GetType().Name}:{column.Table}.{column.Name}",
                Microsoft.EntityFrameworkCore.Migrations.Operations.CreateIndexOperation index => $"{operation.GetType().Name}:{index.Table}.{index.Name}",
                Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation table => $"{operation.GetType().Name}:{table.Name}",
                Microsoft.EntityFrameworkCore.Migrations.Operations.AddForeignKeyOperation key => $"{operation.GetType().Name}:{key.Table}.{key.Name}",
                Microsoft.EntityFrameworkCore.Migrations.Operations.AddCheckConstraintOperation check => $"{operation.GetType().Name}:{check.Table}.{check.Name}",
                _ => operation.GetType().Name,
            }).Order(StringComparer.Ordinal).ToArray();
        var accountBranch = differ.GetDifferences(assignmentsDraft.GetRelationalModel(), sessionsDraft.GetRelationalModel());
        var operationsBranch = differ.GetDifferences(assignmentsDraft.GetRelationalModel(), reminderVerificationDraft.GetRelationalModel());
        Assert.Equal(3, accountBranch.Count);
        string[] simulationShape = ["CreateIndexOperation:FeeReminderSimulations.IX_FeeReminderSimulations_GymId_BusinessDate_Phase_StudentId",
            "CreateIndexOperation:FeeReminderSimulations.IX_FeeReminderSimulations_GymId_Id",
            "CreateIndexOperation:FeeReminderSimulations.IX_FeeReminderSimulations_GymId_StudentId", "CreateTableOperation:FeeReminderSimulations",
            "CreateTableOperation:FeeReminderSchedules"];
        const string recipientColumn = "AddColumnOperation:FeeReminderConsents.ProtectedRecipient";
        string[] attemptShape = ["CreateIndexOperation:FeeReminderAttempts.IX_FeeReminderAttempts_State_SimulationId",
            "CreateTableOperation:FeeReminderAttempts"];
        string[] dniShape = ["AddColumnOperation:Alumnos.DniLookup", "CreateIndexOperation:Alumnos.IX_Alumnos_GimnasioId_DniLookup"];
        string[] deliveryShape = ["AddCheckConstraintOperation:FeeReminderAttempts.CK_FeeReminderAttempts_Delivery",
            "AddCheckConstraintOperation:FeeReminderAttempts.CK_FeeReminderAttempts_State", "AddColumnOperation:FeeReminderAttempts.DeliveryEvidence",
            "AddColumnOperation:FeeReminderAttempts.DeliveryReference", "AddColumnOperation:FeeReminderAttempts.ProviderMessageId",
            "AddColumnOperation:FeeReminderAttempts.SenderPhoneNumberId", "AddColumnOperation:FeeReminderAttempts.SenderWabaId",
            "AddColumnOperation:FeeReminderAttempts.StatusConflict", "AddColumnOperation:FeeReminderAttempts.StatusMessageId",
            "CreateIndexOperation:FeeReminderAttempts.IX_FeeReminderAttempts_DeliveryReference",
            "CreateIndexOperation:FeeReminderAttempts.IX_FeeReminderAttempts_SenderWabaId_SenderPhoneNumberId_StatusMessageId"];
        // Where FeeReminderAttempts is created in the same diff, only the new delivery indexes surface as separate operations.
        string[] trailingShape = [.. dniShape, .. deliveryShape.Where(shape => shape.StartsWith("CreateIndexOperation:", StringComparison.Ordinal))];
        Assert.Equal(Shape(accountBranch).Concat(simulationShape).Append(recipientColumn).Concat(attemptShape).Concat(trailingShape).Order(StringComparer.Ordinal),
            Shape(differ.GetDifferences(reminderVerificationDraft.GetRelationalModel(), deliveryDraft.GetRelationalModel())));
        Assert.Equal(Shape(operationsBranch).Concat(simulationShape).Concat(attemptShape).Concat(trailingShape).Order(StringComparer.Ordinal),
            Shape(differ.GetDifferences(sessionsDraft.GetRelationalModel(), deliveryDraft.GetRelationalModel())));
        Assert.Equal(new[] { recipientColumn, "AddColumnOperation:FeeReminderSimulations.ScheduledTime", "CreateTableOperation:FeeReminderSchedules" }
                .Concat(attemptShape).Concat(trailingShape).Order(StringComparer.Ordinal),
            Shape(differ.GetDifferences(simulationDraft.GetRelationalModel(), deliveryDraft.GetRelationalModel())));
        var recipientMigration = assembly.CreateMigration(assembly.Migrations["20261213215825_AddProtectedFeeReminderRecipient"], context.Database.ProviderName!);
        var recipientDraft = context.GetService<IModelRuntimeInitializer>().Initialize(recipientMigration.TargetModel, designTime: true);
        Assert.Equal(attemptShape.Concat(trailingShape).Order(StringComparer.Ordinal), Shape(differ.GetDifferences(recipientDraft.GetRelationalModel(), deliveryDraft.GetRelationalModel())));
        var dniMigration = assembly.CreateMigration(assembly.Migrations["20261214013245_AddStudentDniLookup"], context.Database.ProviderName!);
        var dniDraft = context.GetService<IModelRuntimeInitializer>().Initialize(dniMigration.TargetModel, designTime: true);
        Assert.Equal(deliveryShape, Shape(differ.GetDifferences(dniDraft.GetRelationalModel(), deliveryDraft.GetRelationalModel())));
        var snapshot = context.GetService<IModelRuntimeInitializer>().Initialize(assembly.ModelSnapshot!.Model, designTime: true);
        string[] suggestionShape = ["AddColumnOperation:Alumnos.DeletedAt", "AddColumnOperation:AspNetUsers.FirstName", "AddColumnOperation:AspNetUsers.LastName", "AddColumnOperation:GymMemberships.BlockedAt", "CreateIndexOperation:Alumnos.IX_Alumnos_GimnasioId_Email", "CreateIndexOperation:RoutineAiSuggestions.IX_RoutineAiSuggestions_GymId_StudentId_CreatedAt",
            "CreateIndexOperation:RoutineAiSuggestions.IX_RoutineAiSuggestions_RequestedById_GymId", "CreateTableOperation:RoutineAiSuggestions",
            "DropColumnOperation", "DropForeignKeyOperation", "DropIndexOperation", "DropIndexOperation", "DropTableOperation", "DropTableOperation", "DropTableOperation", "DropTableOperation"];
        // Frozen identity history ends before the separately reviewed multiple-routines restructuring.
        var softDeleteMigration = assembly.CreateMigration(assembly.Migrations["20261220145512_SoftDeleteStudentFichas"], context.Database.ProviderName!);
        var softDeleteDraft = context.GetService<IModelRuntimeInitializer>().Initialize(softDeleteMigration.TargetModel, designTime: true);
        Assert.Equal(suggestionShape, Shape(differ.GetDifferences(deliveryDraft.GetRelationalModel(), softDeleteDraft.GetRelationalModel())));
        var routinesMigration = assembly.CreateMigration(assembly.Migrations["20261220165215_AddMultipleStudentRoutines"], context.Database.ProviderName!);
        var routinesDraft = context.GetService<IModelRuntimeInitializer>().Initialize(routinesMigration.TargetModel, designTime: true);
        var accountMigration = assembly.CreateMigration(assembly.Migrations["20261220181935_AccountProfileAndSessionDevice"], context.Database.ProviderName!);
        var accountDraft = context.GetService<IModelRuntimeInitializer>().Initialize(accountMigration.TargetModel, designTime: true);
        // Account simplification: the person display name is dropped and sessions gain a parsed device label.
        Assert.Equal(["AddColumnOperation:AccountSessions.DeviceLabel", "DropColumnOperation"],
            Shape(differ.GetDifferences(routinesDraft.GetRelationalModel(), accountDraft.GetRelationalModel())));
        var extrasMigration = assembly.CreateMigration(assembly.Migrations["20261220223333_RemoveReceptionExtras"], context.Database.ProviderName!);
        var extrasDraft = context.GetService<IModelRuntimeInitializer>().Initialize(extrasMigration.TargetModel, designTime: true);
        var unusedMigration = assembly.CreateMigration(assembly.Migrations["20261220223808_DropUnusedTables"], context.Database.ProviderName!);
        var unusedDraft = context.GetService<IModelRuntimeInitializer>().Initialize(unusedMigration.TargetModel, designTime: true);
        // Thesis cleanup: reception extras and unused tables are dropped; nothing is created.
        Assert.DoesNotContain(differ.GetDifferences(accountDraft.GetRelationalModel(), extrasDraft.GetRelationalModel()),
            operation => operation is Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation);
        Assert.DoesNotContain(differ.GetDifferences(extrasDraft.GetRelationalModel(), unusedDraft.GetRelationalModel()),
            operation => operation is Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation);
        var cleanupMigration = assembly.CreateMigration(assembly.Migrations["20261220230424_RemoveVisitsTrialRequestsAndPaymentLinks"], context.Database.ProviderName!);
        var cleanupDraft = context.GetService<IModelRuntimeInitializer>().Initialize(cleanupMigration.TargetModel, designTime: true);
        // Visits, public trial requests and attempt-payment links are dropped; only the attempt FK index replaces the alternate key.
        Assert.Equal(["CreateIndexOperation:ReceptionAttempts.IX_ReceptionAttempts_GymId_StudentId", "DropTableOperation", "DropTableOperation", "DropTableOperation", "DropUniqueConstraintOperation"],
            Shape(differ.GetDifferences(unusedDraft.GetRelationalModel(), cleanupDraft.GetRelationalModel())));
        var gymDeletionMigration = assembly.CreateMigration(assembly.Migrations["20261220231959_SoftDeleteGyms"], context.Database.ProviderName!);
        var gymDeletionDraft = context.GetService<IModelRuntimeInitializer>().Initialize(gymDeletionMigration.TargetModel, designTime: true);
        // Platform gym deletion is logical: only a nullable deletion stamp is added.
        Assert.Equal(["AddColumnOperation:Gimnasios.DeletedAt"],
            Shape(differ.GetDifferences(cleanupDraft.GetRelationalModel(), gymDeletionDraft.GetRelationalModel())));
        var accessControlMigration = assembly.CreateMigration(assembly.Migrations["20261221130659_AddAccessControl"], context.Database.ProviderName!);
        var accessControlDraft = context.GetService<IModelRuntimeInitializer>().Initialize(accessControlMigration.TargetModel, designTime: true);
        // Gym permission groups, their grants and members, and direct membership permissions are added as new tables only.
        Assert.All(differ.GetDifferences(gymDeletionDraft.GetRelationalModel(), accessControlDraft.GetRelationalModel()),
            operation => Assert.True(operation is Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation
                or Microsoft.EntityFrameworkCore.Migrations.Operations.CreateIndexOperation, operation.GetType().Name));
        var auditMigration = assembly.CreateMigration(assembly.Migrations["20261221141355_AddAudit"], context.Database.ProviderName!);
        var auditDraft = context.GetService<IModelRuntimeInitializer>().Initialize(auditMigration.TargetModel, designTime: true);
        // The audit adds two append-only tables and widens the permission module range to include the audit module (6).
        Assert.All(differ.GetDifferences(accessControlDraft.GetRelationalModel(), auditDraft.GetRelationalModel()),
            operation => Assert.True(operation is Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation
                or Microsoft.EntityFrameworkCore.Migrations.Operations.CreateIndexOperation
                or Microsoft.EntityFrameworkCore.Migrations.Operations.DropCheckConstraintOperation { Name: "CK_PermissionGroupGrants_Module" or "CK_MembershipPermissions_Module" }
                or Microsoft.EntityFrameworkCore.Migrations.Operations.AddCheckConstraintOperation { Name: "CK_PermissionGroupGrants_Module" or "CK_MembershipPermissions_Module", Sql: "[Module] BETWEEN 1 AND 6" },
                operation.GetType().Name));
        Assert.Empty(differ.GetDifferences(auditDraft.GetRelationalModel(), snapshot.GetRelationalModel()));
        Assert.Empty(differ.GetDifferences(snapshot.GetRelationalModel(),
            context.GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>().Model.GetRelationalModel()));
        Assert.False(context.Database.HasPendingModelChanges());
    }

    private static readonly (Type Contract, Type Implementation)[] Services =
    [
        (typeof(IAccountService), typeof(AccountService)),
        (typeof(IActivationService), typeof(ActivationService)),
        (typeof(IActivationDispatcher), typeof(ActivationDispatcher)),
        (typeof(IPasswordRecoveryDispatcher), typeof(PasswordRecoveryDispatcher)),
        (typeof(IGymService), typeof(GymService)),
        (typeof(IStudentService), typeof(StudentService)),
        (typeof(IDashboardService), typeof(DashboardService)),
        (typeof(IPaymentService), typeof(PaymentService)),
        (typeof(IReceptionService), typeof(ReceptionService)),
        (typeof(IRoutineService), typeof(RoutineService)),
        (typeof(IAccessControlService), typeof(AccessControlService)),
        (typeof(IPlatformUserService), typeof(PlatformUserService)),
        (typeof(IAuditService), typeof(AuditService))
    ];

    private static readonly (Type Contract, Type Implementation)[] DeclaredServices = [.. Services];

    [Fact]
    public void ServiceInterfaces_PreservePublicSignaturesAndDefaults()
    {
        var nullability = new NullabilityInfoContext();
        foreach (var (contract, implementation) in DeclaredServices)
        {
            Assert.Equal("BLL.Services.Interfaces", contract.Namespace);
            Assert.Contains(contract, implementation.GetInterfaces());
            Assert.True(implementation.IsSealed);
            var publicMethods = implementation.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            Assert.Equal(publicMethods.Length, contract.GetMethods().Length);
            foreach (var method in publicMethods)
            {
                var contractMethod = contract.GetMethod(method.Name, method.GetParameters().Select(p => p.ParameterType).ToArray());
                Assert.NotNull(contractMethod);
                Assert.Equal(method.ReturnType, contractMethod.ReturnType);
                Assert.Equal(NullabilityShape(nullability.Create(method.ReturnParameter)),
                    NullabilityShape(nullability.Create(contractMethod.ReturnParameter)));
                var parameters = method.GetParameters();
                var contractParameters = contractMethod.GetParameters();
                for (var i = 0; i < parameters.Length; i++)
                {
                    Assert.Equal(parameters[i].Name, contractParameters[i].Name);
                    Assert.Equal(parameters[i].HasDefaultValue, contractParameters[i].HasDefaultValue);
                    Assert.Equal(parameters[i].DefaultValue, contractParameters[i].DefaultValue);
                    Assert.Equal(NullabilityShape(nullability.Create(parameters[i])),
                        NullabilityShape(nullability.Create(contractParameters[i])));
                }
            }
        }
    }

    private static string NullabilityShape(NullabilityInfo info) =>
        $"{info.ReadState}/{info.WriteState}[{string.Join(",", info.GenericTypeArguments.Select(NullabilityShape))}]";

    [Fact]
    public void PublicServiceContracts_DoNotExposeEntities_EvenInsideDtosOrGenericResults()
    {
        var contracts = typeof(AccountService).Assembly.GetExportedTypes().Where(type => type.IsInterface &&
            type.Namespace is "BLL.Services.Interfaces" or "BLL.Interfaces").ToArray();
        Assert.Equal(16, contracts.Length);
        Assert.Equal(DeclaredServices.Select(pair => pair.Contract)
                .Concat(new[] { typeof(IActivationEmailSender), typeof(IPasswordRecoveryEmailSender), typeof(ILoginEmailChangeSender) })
                .OrderBy(type => type.FullName),
            contracts.OrderBy(type => type.FullName));
        Assert.Contains(typeof(BLL.Interfaces.IPasswordRecoveryEmailSender), contracts);
        Assert.Contains(typeof(IAccountService), contracts);
        Assert.Contains(typeof(IPasswordRecoveryDispatcher), contracts);
        Assert.Contains(typeof(IRoutineService), contracts);
        Assert.Contains(typeof(IDashboardService), contracts);
        foreach (var type in contracts.Concat(DeclaredServices.Select(pair => pair.Implementation)))
        {
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                Assert.False(ExposesEntity(method.ReturnType, new HashSet<Type>()), $"{type.Name}.{method.Name} returns an entity.");
                Assert.All(method.GetParameters(), parameter => Assert.False(ExposesEntity(parameter.ParameterType, new HashSet<Type>()),
                    $"{type.Name}.{method.Name} accepts an entity through {parameter.Name}."));
            }
        }
    }

    [Fact]
    public void BusinessServiceContracts_GroupFieldsInDtos_AndKeepTrustedContextSeparate()
    {
        AssertSignature<IDashboardService>("GetAsync", typeof(Task<DashboardResponse>), typeof(int), typeof(AccountRole), typeof(CancellationToken));
        AssertSignature<IReceptionService>("RecordAsync", typeof(Task<BLL.DTOs.Reception.ReceptionReceiptResponse>), typeof(int),
            typeof(AccountRole), typeof(string), typeof(Guid), typeof(int), typeof(CancellationToken));
        AssertSignature<IReceptionService>("GetHistoryAsync", typeof(Task<BLL.DTOs.Reception.ReceptionHistoryResponse>), typeof(int),
            typeof(AccountRole), typeof(string), typeof(Guid), typeof(BLL.DTOs.Reception.ReceptionHistoryRequest), typeof(CancellationToken));
        AssertSignature<IReceptionRepository>("GetHistoryAsync", typeof(Task<ReceptionHistoryPage>), typeof(int),
            typeof(string), typeof(Guid), typeof(DateOnly), typeof(int), typeof(int), typeof(CancellationToken));
        Assert.Same(typeof(Account).Assembly, typeof(ReceptionHistoryProjection).Assembly);
        Assert.Same(typeof(Account).Assembly, typeof(ReceptionHistoryPage).Assembly);
        AssertSignature<IDashboardRepository>("GetStudentCountsAsync", typeof(Task<global::DAL.Repositories.Models.DashboardStudentCounts>), typeof(int), typeof(CancellationToken));
        AssertSignature<IStudentService>("AddAsync", typeof(Task<StudentResponse>), typeof(int), typeof(CreateStudentRequest), typeof(CancellationToken));
        AssertSignature<IStudentService>("UpdateAsync", typeof(Task<StudentResponse>), typeof(int), typeof(int), typeof(UpdateStudentRequest), typeof(CancellationToken));
        AssertSignature<IStudentService>("FindAsync", typeof(Task<StudentResponse>), typeof(int), typeof(int), typeof(CancellationToken), typeof(string), typeof(Guid?));
        AssertSignature<IStudentService>("ListRosterAsync", typeof(Task<StudentRosterResponse>), typeof(int), typeof(AccountRole), typeof(StudentRosterRequest), typeof(CancellationToken), typeof(string), typeof(Guid?));
        AssertSignature<IStudentRepository>("ListRosterAsync", typeof(Task<StudentRosterPage>), typeof(int), typeof(StudentRosterQuery), typeof(CancellationToken), typeof(TrainerStudentScope));
        AssertSignature<IStudentService>("DeactivateAsync", typeof(Task<StudentResponse>), typeof(int), typeof(int), typeof(CancellationToken));
        AssertSignature<IStudentService>("ReactivateAsync", typeof(Task<StudentResponse>), typeof(int), typeof(int), typeof(CancellationToken));
        AssertSignature<IAccountService>("CreateAsync", typeof(Task<AccountResponse>), typeof(int), typeof(CreateAccountRequest), typeof(AccountRole), typeof(CancellationToken));
        AssertSignature<IAccountService>("SignInAsync", typeof(Task<AccountResponse>), typeof(int?), typeof(LoginRequest), typeof(CancellationToken));
        AssertSignature<IAccountService>("FindByEmailAsync", typeof(Task<AccountResponse>), typeof(int), typeof(string), typeof(CancellationToken));
        AssertSignature<IAccountService>("FindByIdAsync", typeof(Task<AccountResponse>), typeof(int?), typeof(string), typeof(CancellationToken));
        AssertSignature<IAccountService>("ChangePasswordAsync", typeof(Task<bool>), typeof(string), typeof(ChangePasswordRequest), typeof(CancellationToken));
        AssertSignature<IAccountService>("ListTrainersAsync", typeof(Task<TrainerListResponse>), typeof(int), typeof(AccountRole), typeof(TrainerListRequest), typeof(CancellationToken));
        AssertSignature<IAccountService>("SetTrainerEnabledAsync", typeof(Task<bool>), typeof(int), typeof(AccountRole), typeof(string), typeof(bool), typeof(CancellationToken));
        AssertSignature<IAccountRepository>("ListTrainersAsync", typeof(Task<global::DAL.Repositories.Models.TrainerAccountPage>), typeof(int), typeof(int), typeof(int), typeof(CancellationToken));
        AssertSignature<IAccountRepository>("SetTrainerEnabledAsync", typeof(Task<bool>), typeof(int), typeof(string), typeof(bool), typeof(CancellationToken));
        Assert.Equal(new[] { "Page", "PageSize" }, typeof(TrainerListRequest).GetProperties().Select(property => property.Name).Order());
        Assert.Same(typeof(Account).Assembly, typeof(TrainerAccountProjection).Assembly);
        Assert.Equal(typeof(IReadOnlyList<TrainerAccountProjection>), typeof(global::DAL.Repositories.Models.TrainerAccountPage).GetProperty("Items")!.PropertyType);
        AssertSignature<IAccountRepository>("ChangePasswordAsync", typeof(Task<bool>), typeof(string), typeof(string), typeof(string), typeof(CancellationToken));
        AssertSignature<IAccountRepository>("EnqueueAsync", typeof(Task), typeof(string), typeof(DateTimeOffset), typeof(CancellationToken));
        Assert.Equal(new[] { "CurrentPassword", "NewPassword" }, typeof(ChangePasswordRequest).GetProperties().Select(property => property.Name).Order());
        AssertSignature<IGymService>("AddAsync", typeof(Task<GymResponse>), typeof(CreateGymRequest), typeof(CancellationToken));
        AssertSignature<IGymService>("ListAsync", typeof(Task<GymListResponse>), typeof(GymDirectoryRequest), typeof(CancellationToken));
        Assert.Equal(new[] { "Page", "PageSize" }, typeof(GymListRequest).GetProperties().Select(property => property.Name).Order());
        Assert.Equal(new[] { "Direction", "Page", "PageSize", "Sort" }, typeof(GymDirectoryRequest).GetProperties().Select(property => property.Name).Order());
        AssertSignature<IActivationService>("ProvisionAsync", typeof(Task<int>), typeof(ProvisionGymRequest), typeof(CancellationToken));
        AssertSignature<IActivationService>("ActivateAsync", typeof(Task<ActivationResponse>), typeof(ActivateAccountRequest), typeof(CancellationToken));
        AssertSignature<IActivationService>("ReissueAsync", typeof(Task<bool>), typeof(int), typeof(string), typeof(CancellationToken));
        AssertSignature<IActivationDispatcher>("DispatchOneAsync", typeof(Task<bool>), typeof(CancellationToken));
        AssertSignature<IAccountService>("ForgotAsync", typeof(Task<ForgotPasswordResponse>), typeof(ForgotPasswordRequest), typeof(CancellationToken));
        AssertSignature<IAccountService>("ResetAsync", typeof(Task<string>), typeof(ResetPasswordRequest), typeof(CancellationToken));
        AssertSignature<IPasswordRecoveryDispatcher>("DispatchOneAsync", typeof(Task<bool>), typeof(CancellationToken));
        Assert.Equal(new[] { "Email", "Password" }, typeof(CreateAccountRequest).GetProperties().Select(property => property.Name).Order());
        Assert.Equal(new[] { "Apellido", "Dni", "Email", "Nombre" }, typeof(CreateStudentRequest).GetProperties().Select(property => property.Name).Order());
        Assert.Equal(new[] { "Apellido", "Email", "Nombre" }, typeof(UpdateStudentRequest).GetProperties().Select(property => property.Name).Order());
    }

    private static void AssertSignature<T>(string name, Type result, params Type[] parameters)
    {
        var method = typeof(T).GetMethod(name);
        Assert.NotNull(method);
        Assert.Equal(result, method.ReturnType);
        Assert.Equal(parameters, method.GetParameters().Select(parameter => parameter.ParameterType));
    }

    [Fact]
    public void EntityBoundaryCheck_TraversesNestedResults_AndAllowsDomainCatalogs()
    {
        Assert.True(ExposesEntity(typeof(Task<IReadOnlyList<Account>>), new HashSet<Type>()));
        Assert.True(ExposesEntity(typeof(Dictionary<string, List<Student[]>>), new HashSet<Type>()));
        Assert.True(ExposesEntity(typeof(Task<Gym>), new HashSet<Type>()));
        Assert.False(ExposesEntity(typeof(BLL.DTOs.Accounts.AccountResponse), new HashSet<Type>()));
        Assert.False(ExposesEntity(typeof(CancellationToken), new HashSet<Type>()));
        Assert.False(ExposesEntity(typeof(AccountRole), new HashSet<Type>()));
    }

    private static bool IsCatalog(Type type)
    {
        for (var current = type; current is not null; current = current.BaseType)
            if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(SmartEnum<>)) return true;
        return false;
    }

    private static bool ExposesEntity(Type type, HashSet<Type> visited)
    {
        if (!visited.Add(type) || IsCatalog(type)) return false;
        if (type.Assembly == typeof(Account).Assembly) return true;
        if (type.HasElementType && ExposesEntity(type.GetElementType()!, visited)) return true;
        if (type.IsGenericType && type.GetGenericArguments().Any(argument => ExposesEntity(argument, visited))) return true;
        return type.Namespace?.StartsWith("BLL.DTOs.", StringComparison.Ordinal) == true &&
            type.GetProperties().Any(property => ExposesEntity(property.PropertyType, visited));
    }

    [Fact]
    public void Controllers_DoNotReferenceBusinessEntities_IncludingAsyncBodies()
    {
        // Auth/Identity and Program composition are deliberately outside the business-controller boundary.
        var controllers = typeof(Program).Assembly.GetTypes().Where(type =>
            type.Namespace == "Static_X.API.Controllers").ToArray();
        Assert.Contains(controllers, type => type.Name == "StudentsController");
        Assert.Contains(controllers, type => type.Name == "AuthenticationController");
        foreach (var type in controllers)
        {
            Assert.All(type.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic),
                field => Assert.False(ExposesEntity(field.FieldType, new HashSet<Type>()), field.ToString()));
            Assert.DoesNotContain(type.GetConstructors().SelectMany(constructor => constructor.GetParameters()),
                parameter => parameter.ParameterType == typeof(IMapper));
            foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                Assert.False(ExposesEntity(method.ReturnType, new HashSet<Type>()), method.ToString());
                Assert.All(method.GetParameters(), parameter => Assert.False(ExposesEntity(parameter.ParameterType, new HashSet<Type>()), method.ToString()));
                var body = method.GetMethodBody();
                if (body is null) continue;
                Assert.All(body.LocalVariables, local => Assert.False(ExposesEntity(local.LocalType, new HashSet<Type>()), method.ToString()));
                foreach (var member in ReferencedMembers(method))
                {
                    var owner = member as Type ?? member.DeclaringType;
                    Assert.False(owner is not null && ExposesEntity(owner, new HashSet<Type>()),
                        $"{method.DeclaringType?.FullName}.{method.Name} references {member}.");
                }
            }
        }
        Assert.Same(typeof(Account).Assembly, typeof(IdentityAccount).Assembly); // Retain the explicit Identity adapter.
    }

    private static IEnumerable<MemberInfo> ReferencedMembers(MethodInfo method)
    {
        var codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.FieldType == typeof(OpCode)).Select(field => (OpCode)field.GetValue(null)!)
            .ToDictionary(code => unchecked((ushort)code.Value));
        var bytes = method.GetMethodBody()!.GetILAsByteArray()!;
        for (var offset = 0; offset < bytes.Length;)
        {
            ushort value = bytes[offset++];
            if (value == 0xfe) value = (ushort)(0xfe00 | bytes[offset++]);
            var operand = codes[value].OperandType;
            if (operand is OperandType.InlineField or OperandType.InlineMethod or OperandType.InlineType or OperandType.InlineTok)
            {
                var member = method.Module.ResolveMember(BitConverter.ToInt32(bytes, offset), method.DeclaringType?.GetGenericArguments(), method.GetGenericArguments());
                if (member is not null) yield return member;
            }
            offset += operand switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(bytes, offset),
                _ => 4
            };
        }
    }

    [Fact]
    public void PasswordRecovery_UsesCanonicalAccountBindingsAndPreservesActionMetadata()
    {
        var api = typeof(Program).Assembly;
        var business = typeof(AccountService).Assembly;
        var data = typeof(AccountRepository).Assembly;
        Assert.Null(api.GetType("Static_X.API.Controllers.PasswordRecoveryController"));
        Assert.Null(business.GetType("BLL.PasswordRecoveryService"));
        Assert.Null(business.GetType("BLL.Services.Interfaces.IPasswordRecoveryService"));
        Assert.Null(data.GetType("DAL.Repositories.Implementation.PasswordRecoveryRepository"));
        Assert.Null(data.GetType("DAL.Repositories.Interfaces.IPasswordRecoveryRepository"));

        var controller = typeof(Static_X.API.Controllers.AuthenticationController);
        Assert.Equal("api/account", controller.GetCustomAttribute<Microsoft.AspNetCore.Mvc.RouteAttribute>()!.Template);
        Assert.Single(controller.GetConstructors().Single().GetParameters(), parameter => parameter.ParameterType == typeof(IAccountService));
        foreach (var (name, route, request) in new[]
        {
            ("ForgotPassword", "forgot-password", typeof(ForgotPasswordRequest)),
            ("ResetPassword", "reset-password", typeof(ResetPasswordRequest))
        })
        {
            var action = controller.GetMethod(name)!;
            Assert.Equal(route, action.GetCustomAttribute<Microsoft.AspNetCore.Mvc.HttpPostAttribute>()!.Template);
            Assert.NotNull(action.GetCustomAttribute<Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute>());
            Assert.Equal(new[] { request, typeof(CancellationToken) }, action.GetParameters().Select(parameter => parameter.ParameterType));
        }
        Assert.Equal("password-recovery", controller.GetMethod("ForgotPassword")!
            .GetCustomAttribute<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>()!.PolicyName);
        Assert.Null(controller.GetMethod("ResetPassword")!
            .GetCustomAttribute<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>());
        Assert.Single(typeof(PasswordRecoveryDispatcher).GetConstructors().Single().GetParameters(),
            parameter => parameter.ParameterType == typeof(IAccountRepository));
    }

    [Fact]
    public void ApplicationDI_ResolvesEachServiceInterfaceOncePerScope()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Static-X", "Server=unused;Database=unused;Integrated Security=true")
            .UseSetting("Activation:KeyRingPath", "")
            .ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<StaticXDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<StaticXDbContext>>();
                services.AddDbContext<StaticXDbContext>(options => options.UseSqlite("Data Source=:memory:"));
            }));
        using var first = factory.Services.CreateScope();
        using var second = factory.Services.CreateScope();
        Assert.Single(factory.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>(),
            service => service is Static_X.API.Integrations.ActivationOutboxWorker);
        foreach (var (contract, implementation) in Services)
        {
            var service = first.ServiceProvider.GetRequiredService(contract);
            Assert.IsType(implementation, service);
            Assert.Same(service, Assert.Single(first.ServiceProvider.GetServices(contract)));
            Assert.Same(service, first.ServiceProvider.GetRequiredService(contract));
            Assert.NotSame(service, second.ServiceProvider.GetRequiredService(contract));
            Assert.Null(first.ServiceProvider.GetService(implementation));
        }
        var repository = Assert.Single(first.ServiceProvider.GetServices<IAccountRepository>());
        Assert.IsType<AccountRepository>(repository);
        Assert.Same(repository, first.ServiceProvider.GetRequiredService<IAccountRepository>());
        Assert.NotSame(repository, second.ServiceProvider.GetRequiredService<IAccountRepository>());
        Assert.IsType<ReceptionRepository>(Assert.Single(first.ServiceProvider.GetServices<IReceptionRepository>()));
    }

    [Fact]
    public void ApplicationDI_UsesSingleBllMappingConfigurationAndExternalLicenseSetting()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Static-X", "Server=unused;Database=unused;Integrated Security=true")
            .UseSetting("Activation:KeyRingPath", "")
            .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["AutoMapper:LicenseKey"] = "" })));
        using var first = factory.Services.CreateScope();
        using var second = factory.Services.CreateScope();
        var mapper = first.ServiceProvider.GetRequiredService<IMapper>();
        var configuration = first.ServiceProvider.GetRequiredService<AutoMapper.IConfigurationProvider>();

        Assert.Same(configuration, mapper.ConfigurationProvider);
        Assert.Same(configuration, second.ServiceProvider.GetRequiredService<IMapper>().ConfigurationProvider);
        configuration.AssertConfigurationIsValid();
        Assert.Equal("", factory.Services.GetRequiredService<IOptions<MapperConfigurationExpression>>().Value.LicenseKey);
        Assert.Equal(new[] { "AccountProfile", "AccountProfile", "AccountProfile", "AccountProfile", "DashboardProfile", "GymProfile", "GymProfile", "GymProfile", "GymProfile",
                "GymProfile", "PaymentProfile", "PaymentProfile", "PaymentProfile", "PaymentProfile", "PaymentProfile", "RoutineProfile", "RoutineProfile", "RoutineProfile", "RoutineProfile", "StudentProfile", "StudentProfile", "StudentProfile" },
            configuration.Internal().GetAllTypeMaps().Select(map => map.Profile.Name.Split('.').Last()).Order());
        var result = mapper.Map<StudentResponse>(new Student { Id = 73, FirstName = "DI name", LastName = "DI surname", Email = "DI@EXAMPLE.COM" });
        Assert.Equal((73, "DI name", "DI surname", "DI@EXAMPLE.COM"),
            (result.Id, result.Nombre, result.Apellido, result.Email));
    }

    [Fact]
    public void MappingDependencies_RemainOutsideDalEntityAndActivationServices()
    {
        foreach (var assembly in new[] { typeof(Account).Assembly, typeof(StaticXDbContext).Assembly })
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(), reference => reference.Name == "AutoMapper");
        foreach (var service in new[] { typeof(ActivationService), typeof(ActivationDispatcher) })
            Assert.DoesNotContain(service.GetConstructors().SelectMany(constructor => constructor.GetParameters()),
                parameter => parameter.ParameterType == typeof(IMapper));
        foreach (var service in new[] { typeof(StudentService), typeof(AccountService), typeof(GymService), typeof(DashboardService) })
            Assert.Single(service.GetConstructors().Single().GetParameters(), parameter => parameter.ParameterType == typeof(IMapper));
    }

    [Fact]
    public void DomainAccount_IsIndependentOfIdentityAndPersistence()
    {
        Assert.Equal("Entity", typeof(Account).Namespace);
        Assert.Equal("Entity", typeof(AccountRole).Namespace);
        Assert.Equal(typeof(object), typeof(Account).BaseType);
        Assert.All(typeof(Account).GetProperties(), property =>
            Assert.DoesNotContain("Microsoft.AspNetCore", property.PropertyType.FullName ?? ""));
        Assert.Equal(typeof(IdentityUser), typeof(IdentityAccount).BaseType);
        Assert.Equal("DAL", typeof(IdentityAccount).Namespace);
        Assert.Same(typeof(Account).Assembly, typeof(IdentityAccount).Assembly);
        Assert.Same(typeof(Account).Assembly, typeof(ActivationInvitation).Assembly);
        Assert.Same(typeof(Account).Assembly, typeof(GymProvisioningRecord).Assembly);
        Assert.Same(typeof(Account).Assembly, typeof(ActivationDelivery).Assembly);
        Assert.NotSame(typeof(Account).Assembly, typeof(StaticXDbContext).Assembly);
    }

    [Fact]
    public void RepositoryContractsAndProviderAdapters_OccupyTheirOwningLayers()
    {
        AssertSignature<IGymRepository>("ListAsync", typeof(Task<global::DAL.Repositories.Models.GymPage>), typeof(int), typeof(int), typeof(CancellationToken));
        Assert.Same(typeof(StaticXDbContext).Assembly, typeof(global::DAL.Repositories.Models.GymPage).Assembly);
        Assert.Same(typeof(StaticXDbContext).Assembly, typeof(global::DAL.Repositories.Models.DashboardStudentCounts).Assembly);
        Assert.Equal(typeof(IReadOnlyList<Gym>), typeof(global::DAL.Repositories.Models.GymPage).GetProperty("Items")!.PropertyType);
        var ports = new[] { typeof(IAccountRepository), typeof(IGymRepository),
            typeof(IStudentRepository), typeof(IDashboardRepository), typeof(IActivationRepository),
            typeof(IActivationDeliveryRepository), typeof(IPaymentRepository), typeof(IReceptionRepository), typeof(IRoutineRepository),
            typeof(IAccessControlRepository), typeof(IPlatformUserRepository), typeof(IAuditRepository) };
        Assert.All(ports, port => Assert.Equal("DAL.Repositories.Interfaces", port.Namespace));
        Assert.Equal("BLL.Interfaces", typeof(IActivationEmailSender).Namespace);
        Assert.Equal("BLL.Interfaces", typeof(BLL.Interfaces.IPasswordRecoveryEmailSender).Namespace);

        var assembly = typeof(AccountService).Assembly;
        var businessTypes = assembly.GetTypes().Where(type => type.Namespace == "BLL" ||
            type.Namespace == "Entity" || type.Namespace == "BLL.Interfaces" ||
            type.Namespace == "BLL.Services.Interfaces");
        Assert.All(businessTypes, type =>
        {
            var dependencies = type.GetConstructors().SelectMany(ctor => ctor.GetParameters()
                .Select(parameter => parameter.ParameterType));
            Assert.DoesNotContain(dependencies, dependency =>
                (dependency.Namespace?.StartsWith("DAL", StringComparison.Ordinal) == true &&
                 !(type.Namespace == "BLL" && dependency.IsInterface && ports.Contains(dependency))) ||
                dependency.Namespace?.StartsWith("Resend", StringComparison.Ordinal) == true);
        });
        var dataAssembly = typeof(StaticXDbContext).Assembly;
        Assert.DoesNotContain(dataAssembly.GetTypes(),
            type => type.GetConstructors().SelectMany(ctor => ctor.GetParameters())
                .Any(parameter => parameter.ParameterType.Namespace?.StartsWith("Resend", StringComparison.Ordinal) == true));
        var adapter = typeof(Program).Assembly.GetType("Static_X.API.Integrations.ResendActivationEmailSender");
        Assert.NotNull(adapter);
        Assert.Contains(typeof(IActivationEmailSender), adapter.GetInterfaces());
        Assert.DoesNotContain(dataAssembly.GetTypes(),
            type => type.GetConstructors().SelectMany(ctor => ctor.GetParameters())
                .Any(parameter => parameter.ParameterType.Namespace?.StartsWith("BLL", StringComparison.Ordinal) == true));
        Assert.Equal("DAL.Repositories.Interfaces", typeof(ActivationDelivery).Namespace);
        var repositories = new[] { typeof(AccountRepository), typeof(GymRepository), typeof(StudentRepository), typeof(DashboardRepository),
            typeof(ActivationRepository), typeof(ActivationDeliveryRepository), typeof(ReceptionRepository), typeof(RoutineRepository),
            typeof(AccessControlRepository), typeof(PlatformUserRepository), typeof(AuditRepository) };
        Assert.All(repositories, repository => Assert.Equal("DAL.Repositories.Implementation", repository.Namespace));
        Assert.All(repositories.Concat(ports), type => Assert.Same(dataAssembly, type.Assembly));
        Assert.All(DeclaredServices, pair =>
        {
            Assert.Same(assembly, pair.Contract.Assembly);
            Assert.Same(assembly, pair.Implementation.Assembly);
        });
        Assert.Same(assembly, typeof(IActivationEmailSender).Assembly);
        Assert.Same(assembly, typeof(BLL.Interfaces.IPasswordRecoveryEmailSender).Assembly);
        Assert.Contains(typeof(BLL.Interfaces.IPasswordRecoveryEmailSender), typeof(Static_X.API.Integrations.ResendPasswordRecoveryEmailSender).GetInterfaces());
        Assert.Same(typeof(Program).Assembly, typeof(Static_X.API.Integrations.ResendPasswordRecoveryEmailSender).Assembly);
        Assert.Same(typeof(Program).Assembly, adapter.Assembly);
    }

    [Fact]
    public void IdentityAdapter_RetainsIdentityTableAndRoleMapping()
    {
        var options = new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlite("Data Source=:memory:").Options;
        using var context = new StaticXDbContext(options);
        var user = context.Model.FindEntityType(typeof(IdentityAccount));
        Assert.NotNull(user);
        Assert.Equal("AspNetUsers", user.GetTableName());
        Assert.Equal(typeof(string), user.FindProperty(nameof(IdentityAccount.Role))?.GetTypeMapping().Converter?.ProviderClrType);
        Assert.Contains(user.GetIndexes(), index => index.IsUnique &&
            index.Properties.Select(property => property.Name).SequenceEqual(new[] { "NormalizedEmail" }));
        Assert.NotNull(user.FindProperty(nameof(IdentityAccount.IsPlatformAdministrator)));
        Assert.Null(context.Model.FindEntityType(typeof(ActivationDelivery)));
        Assert.Null(context.Model.FindEntityType(typeof(Account)));
    }

    [Fact]
    public void PhysicalProjects_EnforceTraditionalReferenceBoundaries()
    {
        var root = RepositoryRoot();
        var expected = new Dictionary<string, string[]>
        {
            ["Entity"] = [],
            ["DAL"] = ["Entity"],
            ["BLL"] = ["DAL", "Entity"],
            ["API"] = ["BLL", "DAL", "Entity"]
        };
        foreach (var (layer, dependencies) in expected)
        {
            var directory = Path.Combine(root, "src", "Static_X." + layer);
            var project = XDocument.Load(Path.Combine(directory, "Static_X." + layer + ".csproj"));
            var actual = project.Descendants("ProjectReference").Select(reference =>
                Path.GetFullPath(Path.Combine(directory, reference.Attribute("Include")!.Value
                    .Replace('\\', Path.DirectorySeparatorChar)))).Order().ToArray();
            var allowed = dependencies.Select(dependency => Path.GetFullPath(Path.Combine(root, "src",
                "Static_X." + dependency, "Static_X." + dependency + ".csproj"))).Order().ToArray();
            Assert.Equal(allowed, actual);
            Assert.Equal("net10.0", project.Descendants("TargetFramework").Single().Value);
        }

        var entity = XDocument.Load(Path.Combine(root, "src", "Static_X.Entity", "Static_X.Entity.csproj"));
        Assert.Empty(entity.Descendants("PackageReference"));
        Assert.Equal("Microsoft.AspNetCore.App", entity.Descendants("FrameworkReference")
            .Single().Attribute("Include")!.Value); // Deliberate IdentityAccount Identity exception, not EF.
        var assemblies = new[] { typeof(Account).Assembly, typeof(StaticXDbContext).Assembly,
            typeof(AccountService).Assembly, typeof(Program).Assembly };
        foreach (var assembly in assemblies)
        {
            var layer = assembly.GetName().Name!["Static_X.".Length..];
            var referencedLayers = assembly.GetReferencedAssemblies()
                .Where(reference => reference.Name!.StartsWith("Static_X.", StringComparison.Ordinal))
                .Select(reference => reference.Name!["Static_X.".Length..]).ToArray();
            Assert.All(referencedLayers, reference => Assert.Contains(reference, expected[layer]));
        }
        Assert.DoesNotContain(typeof(Account).Assembly.GetReferencedAssemblies(), reference =>
            reference.Name!.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ||
            reference.Name.StartsWith("Resend", StringComparison.Ordinal));
        Assert.All(typeof(Account).Assembly.GetExportedTypes().Where(type => type != typeof(IdentityAccount)), type =>
        {
            Assert.False(type.BaseType?.Namespace?.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) == true,
                $"Only IdentityAccount may inherit an ASP.NET Core type, not {type.FullName}.");
            Assert.All(type.GetProperties(), property =>
                Assert.False(property.PropertyType.Namespace?.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) == true,
                    $"Domain property {type.FullName}.{property.Name} must not expose ASP.NET Core types."));
        });
    }

    [Fact]
    public void SqlServerModel_MatchesPreservedSnapshotAndMigrationHistoryOffline()
    {
        using var context = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var migrations = context.GetService<IMigrationsAssembly>();
        Assert.Same(typeof(StaticXDbContext).Assembly, migrations.Assembly);
        Assert.NotNull(migrations.ModelSnapshot);
        Assert.Equal(new[]
        {
            "20261018181500_InicialAlumno", "20261019234555_AddGymStudentTenancy",
            "20261020000233_AddGymAccounts", "20261020002609_AddActivationProvisioning",
            "20261020003316_AddActivationDeliveryRecovery", "20261027023459_AddStudentActiveState",
            "20261028230341_AddGlobalSuperAdmin", "20261109221729_AddPasswordRecoveryOutbox",
            "20261111012132_AddTenantAccountInvitations", "20261116000000_AddPayments",
            "20261119013122_AddStudentRoutines", "20261123000000_AddRoutineMetadata",
            "20261123010000_AddExerciseDuration", "20261125013528_AddVideoLibrary",
            "20261127012847_AddUnifiedIdentityMemberships", "20261128170435_AddGymSubscriptions", "20261129000000_AddManualReception",
            "20261130000000_AddGymProfileSettings", "20261201000000_AddGymLogos", "20261202000000_AddReceptionQr",
            "20261203000000_AddClassSchedule", "20261204000000_AddClassBookings", "20261205000000_AddClassWaitlist",
            "20261206000000_AddClassWaitlistHolds", "20261207121804_AddClassWaitlistNotices", "20261207135119_AddWaitlistWhatsAppConsent",
            "20261208000000_AddClassWaitlistDispatch", "20261208010000_AddClassWaitlistDispatchStatus", "20261208225908_AddClassAttendance",
            "20261208233940_AddStudentMovements", "20261209163007_AddCashClosings", "20261209220712_AddReceptionGracePeriod",
            "20261209222125_AddReceptionWarningsAndExceptions",
            "20261210010331_AddReceptionPaymentLinks",
            "20261210011211_AddReceptionDevices",
            "20261210011903_AddReceptionVisits",
            "20261210012539_AddReceptionOfflineRecords",
            "20261210013730_AddGymPlans",
            "20261210014536_AddGymPlanPrices",
            "20261210015208_AddStudentPaymentAdjustments",
            "20261210020525_AddReceptionDayPasses",
            "20261210124005_AddGymSetupProgress",
            "20261210173235_AddStudentTrainerAssignments",
            "20261211011157_AddPersonalDisplayName",
            "20261211161022_AddAccountSessions",
            "20261211203939_AddRoutineExerciseVideo",
            "20261212004858_AddRoutineReviewDate",
            "20261212010614_AddStudentExerciseCompletions",
            "20261212011521_AddWeeklyBookingLimit", "20261212181213_AddNotificationInbox", "20261212182705_AddNotificationPreferencesAndPaymentVoids",
            "20261212183326_AddClassCancellationNotifications", "20261213014412_AddGymTrialRequests", "20261213020933_AddFeeReminderConsent",
            "20261213021942_AddFeeReminderVerification", "20261213205855_AddFeeReminderSimulations", "20261213213002_AddFeeReminderSchedule",
            "20261213215825_AddProtectedFeeReminderRecipient", "20261214003514_AddFeeReminderAttempts", "20261214013245_AddStudentDniLookup",
            "20261215022151_AddFeeReminderDelivery", "20261216022642_AddRoutineAiSuggestions",
            "20261219160903_AddGymMembershipBlockedAt", "20261219170717_AddPersonNames",
            "20261220042147_RemoveNotificationsAndVideos", "20261220145512_SoftDeleteStudentFichas",
            "20261220165215_AddMultipleStudentRoutines", "20261220181935_AccountProfileAndSessionDevice",
            "20261220223333_RemoveReceptionExtras", "20261220223808_DropUnusedTables",
            "20261220230424_RemoveVisitsTrialRequestsAndPaymentLinks", "20261220231959_SoftDeleteGyms",
            "20261221130659_AddAccessControl", "20261221141355_AddAudit"
        }, migrations.Migrations.Keys);
        Assert.False(context.Database.HasPendingModelChanges());
        var script = context.GetService<IMigrator>().GenerateScript();
        Assert.Contains("CREATE TABLE [AspNetUsers]", script);
        Assert.Contains("[IX_AspNetUsers_GymId_NormalizedEmail]", script);
        Assert.Contains("[LeaseExpiresAt]", script);
        Assert.DoesNotContain("CREATE TABLE [ActivationDelivery]", script);
    }

    [Fact]
    public void StudentStateMigration_OnlyAddsNonNullBitDefaultTrue_AndDownOnlyRemovesColumn()
    {
        using var context = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var assembly = context.GetService<IMigrationsAssembly>();
        var migration = assembly.CreateMigration(assembly.Migrations["20261027023459_AddStudentActiveState"], context.Database.ProviderName!);
        var add = Assert.IsType<Microsoft.EntityFrameworkCore.Migrations.Operations.AddColumnOperation>(Assert.Single(migration.UpOperations));
        Assert.Equal(("Alumnos", "Activo", "bit", false, true), (add.Table, add.Name, add.ColumnType, add.IsNullable, add.DefaultValue));
        var drop = Assert.IsType<Microsoft.EntityFrameworkCore.Migrations.Operations.DropColumnOperation>(Assert.Single(migration.DownOperations));
        Assert.Equal(("Alumnos", "Activo"), (drop.Table, drop.Name));
        var script = context.GetService<IMigrator>().GenerateScript("20261020003316_AddActivationDeliveryRecovery", "20261027023459_AddStudentActiveState");
        Assert.Contains("ALTER TABLE [Alumnos] ADD [Activo] bit NOT NULL DEFAULT CAST(1 AS bit)", script);
        Assert.DoesNotContain("DROP TABLE", script);
        Assert.DoesNotContain("DELETE", script);
        Assert.DoesNotContain("CREATE TABLE [Alumnos]", script);
        Assert.Empty(context.Model.FindEntityType(typeof(Student))!.GetDeclaredQueryFilters());
    }

    [Fact]
    public void HttpHost_UsesMovedApiAssemblyAndContentRoot()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Static-X", "Server=unused;Database=unused;Integrated Security=true")
            .UseSetting("Activation:KeyRingPath", ""));
        var environment = factory.Services.GetRequiredService<IWebHostEnvironment>();
        Assert.Equal("Static_X.API", environment.ApplicationName);
        Assert.Equal(Path.GetFullPath(Path.Combine(RepositoryRoot(), "src", "Static_X.API")),
            Path.GetFullPath(environment.ContentRootPath));
    }

    [Fact]
    public void GlobalMigration_ChangesOnlyScopeIntegrityAndDoesNotSeedAccounts()
    {
        using var context = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var assembly = context.GetService<IMigrationsAssembly>();
        var migration = assembly.CreateMigration(assembly.Migrations["20261028230341_AddGlobalSuperAdmin"], context.Database.ProviderName!);
        Assert.Equal(5, migration.UpOperations.Count);
        Assert.DoesNotContain(migration.UpOperations, operation => operation is Microsoft.EntityFrameworkCore.Migrations.Operations.InsertDataOperation or
            Microsoft.EntityFrameworkCore.Migrations.Operations.UpdateDataOperation or Microsoft.EntityFrameworkCore.Migrations.Operations.DeleteDataOperation);
        var column = Assert.Single(migration.UpOperations.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.AlterColumnOperation>());
        Assert.Equal(("AspNetUsers", "GymId", true), (column.Table, column.Name, column.IsNullable));
        var indexes = migration.UpOperations.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateIndexOperation>().ToArray();
        Assert.Contains(indexes, index => index.Name == "GlobalEmailIndex" && index.IsUnique && index.Filter == "[GymId] IS NULL");
        Assert.Contains(indexes, index => index.Name == "IX_AspNetUsers_GymId_NormalizedEmail" && index.IsUnique && index.Filter == "[GymId] IS NOT NULL");
        var constraint = Assert.Single(migration.UpOperations.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.AddCheckConstraintOperation>());
        Assert.Equal("CK_AspNetUsers_RoleGym", constraint.Name);
        var rollback = context.GetService<IMigrator>().GenerateScript("20261028230341_AddGlobalSuperAdmin", "20261027023459_AddStudentActiveState");
        Assert.Contains("THROW 51000", rollback);
        Assert.DoesNotContain("SET [GymId] = 0", rollback);
        Assert.Null(typeof(Program).Assembly.GetType("Static_X.API.ActivationCli"));
        Assert.Null(typeof(Program).Assembly.GetType("Static_X.API.Integrations.DevelopmentPickupEmailSender"));
        Assert.DoesNotContain(typeof(ActivationDispatcher).GetConstructors().Single().GetParameters(), parameter => parameter.ParameterType == typeof(bool));
    }

    private static string RepositoryRoot()
    {
        // Isolated build outputs need an explicit source root; retain the same source assertions.
        var configured = Environment.GetEnvironmentVariable("STATIC_X_TEST_REPOSITORY_ROOT");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (!Path.IsPathFullyQualified(configured) || !File.Exists(Path.Combine(configured, "Static-X.sln")))
                throw new InvalidOperationException("The configured test repository root is invalid.");
            return Path.GetFullPath(configured);
        }
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Static-X.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Static-X.sln was not found.");
    }
}
