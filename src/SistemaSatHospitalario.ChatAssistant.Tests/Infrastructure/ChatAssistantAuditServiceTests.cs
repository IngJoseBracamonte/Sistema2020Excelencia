using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.WebAPI.Infrastructure;
using Xunit;

namespace SistemaSatHospitalario.ChatAssistant.Tests.Infrastructure;

public sealed class ChatAssistantAuditServiceTests
{
    [Fact]
    public async Task RecordAsync_PersistsOnlyResourceGuidsAndNonPersonalMetadata()
    {
        var actorId = Guid.NewGuid();
        var patientId = Guid.NewGuid();
        var dbSet = new Mock<DbSet<AuditLog>>();
        AuditLog? storedAudit = null;

        dbSet.Setup(set => set.AddAsync(It.IsAny<AuditLog>(), It.IsAny<CancellationToken>()))
            .Callback<AuditLog, CancellationToken>((audit, _) => storedAudit = audit)
            .Returns(new ValueTask<EntityEntry<AuditLog>>(null!));

        var context = new Mock<IApplicationDbContext>();
        context.SetupGet(database => database.AuditLogs).Returns(dbSet.Object);
        context.Setup(database => database.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var httpContext = new DefaultHttpContext();
        httpContext.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("203.0.113.42");
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, actorId.ToString()) },
            authenticationType: "test"));

        var service = new ChatAssistantAuditService(
            context.Object,
            NullLogger<ChatAssistantAuditService>.Instance);

        var saved = await service.RecordAsync(
            principal,
            httpContext,
            "CHAT_QUERY_PATIENT_BILLING",
            new[] { patientId },
            "2026-12-26",
            "2026-12-26",
            resultCount: 2,
            found: true,
            resourceKind: "paciente",
            CancellationToken.None);

        Assert.True(saved);
        Assert.NotNull(storedAudit);
        Assert.Equal("CHAT_QUERY_PATIENT_BILLING", storedAudit!.ActionType);
        Assert.Equal(actorId, storedAudit.UsuarioIdentityId);
        Assert.Equal("203.0.113.42", storedAudit.IpAddress);
        Assert.Contains(patientId.ToString(), storedAudit.NewValue);
        Assert.Contains("2026-12-26", storedAudit.NewValue);
        Assert.Contains("\"resultCount\":2", storedAudit.NewValue);
        Assert.DoesNotContain("12345678", storedAudit.NewValue);
        Assert.DoesNotContain("Nombre Paciente", storedAudit.NewValue);
        context.Verify(database => database.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RecordAsync_RejectsUnknownActionsWithoutPersisting()
    {
        var dbSet = new Mock<DbSet<AuditLog>>();
        var context = new Mock<IApplicationDbContext>();
        context.SetupGet(database => database.AuditLogs).Returns(dbSet.Object);
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()) },
            authenticationType: "test"));

        var service = new ChatAssistantAuditService(
            context.Object,
            NullLogger<ChatAssistantAuditService>.Instance);

        var saved = await service.RecordAsync(
            principal,
            new DefaultHttpContext(),
            "CHAT_QUERY_EXPORT_PATIENT",
            Array.Empty<Guid>(),
            null,
            null,
            resultCount: 0,
            found: false,
            resourceKind: null,
            CancellationToken.None);

        Assert.False(saved);
        context.Verify(database => database.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        dbSet.Verify(set => set.AddAsync(It.IsAny<AuditLog>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RecordAsync_FailsClosedWhenAuthenticatedGuidIsMissing()
    {
        var dbSet = new Mock<DbSet<AuditLog>>();
        var context = new Mock<IApplicationDbContext>();
        context.SetupGet(database => database.AuditLogs).Returns(dbSet.Object);

        var service = new ChatAssistantAuditService(
            context.Object,
            NullLogger<ChatAssistantAuditService>.Instance);

        var saved = await service.RecordAsync(
            new ClaimsPrincipal(new ClaimsIdentity()),
            new DefaultHttpContext(),
            "CHAT_QUERY_PRODUCT_DAY",
            new[] { Guid.NewGuid() },
            "2026-12-26",
            "2026-12-26",
            resultCount: 5,
            found: true,
            resourceKind: "producto",
            CancellationToken.None);

        Assert.False(saved);
        context.Verify(database => database.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RecordAsync_FailsClosedWhenAuditDatabaseWriteFails()
    {
        var dbSet = new Mock<DbSet<AuditLog>>();
        dbSet.Setup(set => set.AddAsync(It.IsAny<AuditLog>(), It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<EntityEntry<AuditLog>>(null!));

        var context = new Mock<IApplicationDbContext>();
        context.SetupGet(database => database.AuditLogs).Returns(dbSet.Object);
        context.Setup(database => database.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("database details must not be propagated"));

        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim("sub", Guid.NewGuid().ToString()) },
            authenticationType: "test"));
        var service = new ChatAssistantAuditService(
            context.Object,
            NullLogger<ChatAssistantAuditService>.Instance);

        var saved = await service.RecordAsync(
            principal,
            new DefaultHttpContext(),
            "CHAT_QUERY_DOCTOR_CONSULTATIONS",
            new[] { Guid.NewGuid() },
            "2026-12-20",
            "2026-12-26",
            resultCount: 3,
            found: true,
            resourceKind: "medico",
            CancellationToken.None);

        Assert.False(saved);
    }
}
