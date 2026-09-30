namespace SistemaSatHospitalario.Infrastructure.Services;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Infrastructure.Identity.Models; // <-- Namespace de UsuarioHospital

/// <summary>
/// Resolves information about the currently authenticated user from the HTTP context.
/// </summary>
public sealed class UserResolverService : IUserResolverService
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly UserManager<UsuarioHospital> _userManager; // ✅ Cambiado a UsuarioHospital

    public UserResolverService(
        IHttpContextAccessor httpContextAccessor,
        UserManager<UsuarioHospital> userManager) // ✅ Cambiado a UsuarioHospital
    {
        _httpContextAccessor = httpContextAccessor
            ?? throw new ArgumentNullException(nameof(httpContextAccessor));
        _userManager = userManager
            ?? throw new ArgumentNullException(nameof(userManager));
    }

    /// <inheritdoc />
    public Guid GetCurrentUserId()
    {
        var user = GetAuthenticatedUser();

        var userIdClaim = user.FindFirst(ClaimTypes.NameIdentifier);

        if (userIdClaim is null || string.IsNullOrWhiteSpace(userIdClaim.Value))
        {
            throw new UnauthorizedAccessException(
                "The authenticated user does not have a user ID claim.");
        }

        if (!Guid.TryParse(userIdClaim.Value, out var userId))
        {
            throw new UnauthorizedAccessException(
                "The authenticated user has an invalid user ID.");
        }

        return userId;
    }

    /// <inheritdoc />
    public string GetCurrentUserName()
    {
        var user = GetAuthenticatedUser();

        var userName = user.Identity?.Name;

        if (string.IsNullOrWhiteSpace(userName))
        {
            var nameClaim = user.FindFirst(ClaimTypes.Name);

            if (nameClaim is not null && !string.IsNullOrWhiteSpace(nameClaim.Value))
            {
                return nameClaim.Value;
            }
        }

        if (string.IsNullOrWhiteSpace(userName))
        {
            throw new UnauthorizedAccessException(
                "The authenticated user does not have a valid user name.");
        }

        return userName;
    }

    /// <inheritdoc />
    public bool IsAdmin
    {
        get
        {
            var user = _httpContextAccessor.HttpContext?.User;

            return user?.Identity?.IsAuthenticated == true
                   && user.IsInRole(AuthorizationConstants.Admin);
        }
    }

    /// <inheritdoc />
    public async Task<Dictionary<Guid, string>> GetDisplayNameMapAsync(
        IEnumerable<Guid> userIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);

        var distinctIds = userIds.Distinct().ToList();
        if (distinctIds.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var users = await _userManager.Users
            .Where(u => distinctIds.Contains(u.Id))
            .Select(u => new
            {
                u.Id,
                u.UserName,
                u.NombreReal,
                u.ApellidoReal
            })
            .ToListAsync(cancellationToken);

        var result = new Dictionary<Guid, string>();
        foreach (var id in distinctIds)
        {
            var user = users.FirstOrDefault(u => u.Id == id);
            if (user != null)
            {
                var fullName = $"{user.NombreReal} {user.ApellidoReal}".Trim();
                if (!string.IsNullOrWhiteSpace(fullName))
                {
                    result[id] = fullName;
                }
                else if (!string.IsNullOrWhiteSpace(user.UserName))
                {
                    result[id] = user.UserName;
                }
                else
                {
                    result[id] = $"User_{id}";
                }
            }
            else
            {
                result[id] = $"User_{id}";
            }
        }

        return result;
    }

    private ClaimsPrincipal GetAuthenticatedUser()
    {
        var user = _httpContextAccessor.HttpContext?.User;

        if (user?.Identity?.IsAuthenticated != true)
        {
            throw new UnauthorizedAccessException(
                "No authenticated user was found.");
        }

        return user;
    }

    /// <inheritdoc />
    public Task<Guid?> ResolveUserIdByUsernameAsync(string username, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            return Task.FromResult<Guid?>(GetCurrentUserId());
        }

        var currentUser = _httpContextAccessor.HttpContext?.User;
        var currentUserName = currentUser?.Identity?.Name;

        if (string.Equals(currentUserName, username, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult<Guid?>(GetCurrentUserId());
        }

        throw new InvalidOperationException("No se puede resolver un usuario diferente al autenticado sin consultar la base de datos.");
    }

    /// <inheritdoc />
    public async Task<string> ResolveUserIdAsync(Guid? targetUserId, CancellationToken cancellationToken)
    {
        if (!targetUserId.HasValue || targetUserId.Value == Guid.Empty)
        {
            return GetCurrentUserId().ToString();
        }

        var user = await _userManager.FindByIdAsync(targetUserId.Value.ToString());

        if (user == null)
        {
            throw new KeyNotFoundException($"El usuario con ID '{targetUserId}' no existe en el sistema.");
        }

        return user.UserName ?? user.Id.ToString();
    }
}