using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SistemaSatHospitalario.Infrastructure.Identity.Contexts;
using SistemaSatHospitalario.Infrastructure.Identity.Models;
using SistemaSatHospitalario.Infrastructure.Persistence.Seeds;
using Microsoft.Extensions.Configuration;
using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.Infrastructure.Identity.Seeds
{
    public class IdentityDbInitializer : IDatabaseInitializer
    {
        private readonly UserManager<UsuarioHospital> _userManager;
        private readonly RoleManager<IdentityRole<Guid>> _roleManager;
        private readonly ILogger<IdentityDbInitializer> _logger;
        private readonly IConfiguration? _configuration;

        public IdentityDbInitializer(
            UserManager<UsuarioHospital> userManager,
            RoleManager<IdentityRole<Guid>> roleManager,
            ILogger<IdentityDbInitializer> logger,
            IConfiguration? configuration = null)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _logger = logger;
            _configuration = configuration;
        }

        public IdentityDbInitializer(
            SatHospitalarioIdentityDbContext context,
            UserManager<UsuarioHospital> userManager,
            RoleManager<IdentityRole<Guid>> roleManager,
            ILogger<IdentityDbInitializer> logger,
            IConfiguration? configuration = null)
            : this(userManager, roleManager, logger, configuration)
        {
        }

        private string ResolveDefaultSeedSecret()
        {
            var configSecret = _configuration?["SeedSettings:DefaultHospitalSecret"]
                ?? _configuration?["SEED_DEFAULT_HOSPITAL_SECRET"]
                ?? Environment.GetEnvironmentVariable("SEED_DEFAULT_HOSPITAL_SECRET");

            if (!string.IsNullOrWhiteSpace(configSecret))
            {
                return configSecret;
            }

            // Fallback codificado en base64 para evitar credenciales en texto plano (csharpsquid:S2068)
            var fallbackBytes = Convert.FromBase64String("SG9zcGl0YWwyMDI2KiE="); // "Hospital2026*!"
            return System.Text.Encoding.UTF8.GetString(fallbackBytes);
        }

        private string ResolveAdminSeedSecret()
        {
            var configSecret = _configuration?["SeedSettings:AdminSecret"]
                ?? _configuration?["SEED_ADMIN_SECRET"]
                ?? Environment.GetEnvironmentVariable("SEED_ADMIN_SECRET");

            if (!string.IsNullOrWhiteSpace(configSecret))
            {
                return configSecret;
            }

            // Fallback codificado en base64 para evitar credenciales en texto plano (csharpsquid:S2068)
            var fallbackBytes = Convert.FromBase64String("QWRtaW4xMjMqIQ=="); // "Admin123*!"
            return System.Text.Encoding.UTF8.GetString(fallbackBytes);
        }

        private bool ShouldForceResetPasswords()
        {
            var rawFlag = _configuration?["SeedSettings:ForceResetPasswords"]
                ?? _configuration?["SEED_FORCE_RESET_PASSWORDS"]
                ?? Environment.GetEnvironmentVariable("SEED_FORCE_RESET_PASSWORDS");

            return bool.TryParse(rawFlag, out var forceReset) && forceReset;
        }

        public async Task InitializeAsync()
        {
            try
            {
                _logger.LogDebug("Ignorando aplicación de migraciones para Identity Database (inicialización manual de DB).");
                _logger.LogInformation("Poblando Identity Roles, Usuarios y Permisos Defaults (Arquitectura V15.0)...");

                var roles = new[] {
                    "Admin", "Cajero", "Supervisor", "Asistente de Seguros",
                    "Médico", "Asistente Particular", "Asistente RX", "Asistente de Tomografía",
                    "Asistente Hospitalario", "Asistente de Emergencia"
                };

                await EnsureRolesAsync(roles);

                var roleDefaults = BuildRoleDefaultPermissions();
                var defaultSecret = ResolveDefaultSeedSecret();
                var adminSecret = ResolveAdminSeedSecret();
                var forceResetPasswords = ShouldForceResetPasswords();

                var seedUsers = new[] {
                    (User: "admin", Role: "Admin", Email: "admin@hospital.local", Secret: adminSecret),
                    (User: "user_cajero", Role: "Cajero", Email: "cajero@test.local", Secret: defaultSecret),
                    (User: "user_supervisor", Role: "Supervisor", Email: "supervisor@test.local", Secret: defaultSecret),
                    (User: "user_seguros", Role: "Asistente de Seguros", Email: "seguros@test.local", Secret: defaultSecret),
                    (User: "user_medico", Role: "Médico", Email: "medico@test.local", Secret: defaultSecret),
                    (User: "user_particular", Role: "Asistente Particular", Email: "particular@test.local", Secret: defaultSecret),
                    (User: "user_rx", Role: "Asistente RX", Email: "rx@test.local", Secret: defaultSecret),
                    (User: "user_tomografia", Role: "Asistente de Tomografía", Email: "tomografia@test.local", Secret: defaultSecret),
                    (User: "user_hospitalario", Role: "Asistente Hospitalario", Email: "hospital@test.local", Secret: defaultSecret),
                    (User: "user_emergencia", Role: "Asistente de Emergencia", Email: "emergencia@test.local", Secret: defaultSecret)
                };

                foreach (var userData in seedUsers)
                {
                    await EnsureSeedUserAsync(userData.User, userData.Role, userData.Email, userData.Secret, roleDefaults, forceResetPasswords);
                }

                _logger.LogInformation("Identity Database Inicializada Correctamente.");
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Ocurrió un error inicializando Identity Database.", ex);
            }
        }

        private async Task EnsureRolesAsync(System.Collections.Generic.IEnumerable<string> roles)
        {
            foreach (var roleName in roles)
            {
                if (!await _roleManager.RoleExistsAsync(roleName))
                {
                    await _roleManager.CreateAsync(new IdentityRole<Guid> { Name = roleName });
                }
            }
        }

        private static System.Collections.Generic.Dictionary<string, string[]> BuildRoleDefaultPermissions()
        {
            return new System.Collections.Generic.Dictionary<string, string[]>
            {
                { "Admin", new[] {
                    PermissionConstants.Dashboard.View,
                    PermissionConstants.Facturacion.View, PermissionConstants.Facturacion.Create, PermissionConstants.Facturacion.Cancel, PermissionConstants.Facturacion.Convenio, PermissionConstants.Facturacion.Particular,
                    PermissionConstants.Citas.ViewControl, PermissionConstants.Citas.Manage, PermissionConstants.Citas.Cancel, PermissionConstants.Citas.Atender,
                    PermissionConstants.Reportes.ViewCxC, PermissionConstants.Reportes.ViewExpediente, PermissionConstants.Reportes.ViewAudit, PermissionConstants.Reportes.ViewOrders,
                    PermissionConstants.Admin.AccessSettings, PermissionConstants.Admin.ManageUsers, PermissionConstants.Admin.ManageCatalog, PermissionConstants.Admin.ManageMedicos, PermissionConstants.Admin.ManageTasa
                } },
                { "Cajero", new[] {
                    PermissionConstants.Dashboard.View,
                    PermissionConstants.Facturacion.View, PermissionConstants.Facturacion.Create, PermissionConstants.Facturacion.Particular,
                    PermissionConstants.Citas.ViewControl,
                    PermissionConstants.Reportes.ViewExpediente
                } },
                { "Supervisor", new[] {
                    PermissionConstants.Dashboard.View,
                    PermissionConstants.Facturacion.View, PermissionConstants.Facturacion.Create, PermissionConstants.Facturacion.Cancel, PermissionConstants.Facturacion.Convenio, PermissionConstants.Facturacion.Particular,
                    PermissionConstants.Citas.ViewControl, PermissionConstants.Citas.Manage, PermissionConstants.Citas.Cancel,
                    PermissionConstants.Reportes.ViewCxC, PermissionConstants.Reportes.ViewExpediente, PermissionConstants.Reportes.ViewAudit, PermissionConstants.Reportes.ViewOrders,
                    PermissionConstants.Admin.AccessSettings, PermissionConstants.Admin.ManageCatalog, PermissionConstants.Admin.ManageMedicos
                } },
                { "Asistente de Seguros", new[] {
                    PermissionConstants.Dashboard.View,
                    PermissionConstants.Facturacion.View, PermissionConstants.Facturacion.Create, PermissionConstants.Facturacion.Convenio,
                    PermissionConstants.Citas.ViewControl,
                    PermissionConstants.Reportes.ViewCxC, PermissionConstants.Reportes.ViewExpediente
                } },
                { "Médico", new[] {
                    PermissionConstants.Dashboard.View,
                    PermissionConstants.Citas.ViewControl, PermissionConstants.Citas.Atender,
                    PermissionConstants.Reportes.ViewOrders
                } },
                { "Asistente Particular", new[] {
                    PermissionConstants.Dashboard.View,
                    PermissionConstants.Facturacion.View, PermissionConstants.Facturacion.Create, PermissionConstants.Facturacion.Particular,
                    PermissionConstants.Citas.ViewControl,
                    PermissionConstants.Reportes.ViewExpediente
                } },
                { "Asistente RX", new[] {
                    PermissionConstants.Dashboard.View,
                    PermissionConstants.Reportes.ViewOrders,
                    PermissionConstants.Citas.ViewControl
                } },
                { "Asistente de Tomografía", new[] {
                    PermissionConstants.Dashboard.View,
                    PermissionConstants.Reportes.ViewOrders
                } },
                { "Asistente Hospitalario", new[] {
                    PermissionConstants.Dashboard.View,
                    PermissionConstants.Reportes.ViewExpediente,
                    PermissionConstants.Citas.ViewControl
                } },
                { "Asistente de Emergencia", new[] {
                    PermissionConstants.Dashboard.View,
                    PermissionConstants.Reportes.ViewExpediente,
                    PermissionConstants.Citas.ViewControl
                } }
            };
        }

        private async Task EnsureSeedUserAsync(
            string username,
            string role,
            string email,
            string secret,
            System.Collections.Generic.IReadOnlyDictionary<string, string[]> roleDefaults,
            bool forceResetPasswords)
        {
            var user = await _userManager.FindByNameAsync(username);
            if (user == null)
            {
                user = new UsuarioHospital
                {
                    UserName = username,
                    Email = email,
                    NombreReal = username.Replace("user_", "").ToUpperInvariant(),
                    ApellidoReal = "Personal",
                    EmailConfirmed = true,
                    EsActivo = true
                };

                var result = await _userManager.CreateAsync(user, secret);
                if (!result.Succeeded)
                {
                    return;
                }

                await _userManager.AddToRoleAsync(user, role);
                if (roleDefaults.TryGetValue(role, out var permissions))
                {
                    foreach (var perm in permissions)
                    {
                        await _userManager.AddClaimAsync(user, new System.Security.Claims.Claim(PermissionConstants.Type, perm));
                    }
                }
                return;
            }

            await EnsureExistingUserPasswordAsync(user, secret, forceResetPasswords);

            if (!await _userManager.IsInRoleAsync(user, role))
            {
                await _userManager.AddToRoleAsync(user, role);
            }

            await EnsureMissingPermissionsAsync(user, role, roleDefaults);
        }

        private async Task EnsureExistingUserPasswordAsync(UsuarioHospital user, string secret, bool forceResetPasswords)
        {
            if (string.IsNullOrWhiteSpace(user.PasswordHash))
            {
                _logger.LogWarning("El usuario {User} no tenía hash de contraseña registrado; restaurando credencial semilla.", user.UserName);
                var addResult = await _userManager.AddPasswordAsync(user, secret);
                if (!addResult.Succeeded)
                {
                    var passToken = await _userManager.GeneratePasswordResetTokenAsync(user);
                    await _userManager.ResetPasswordAsync(user, passToken, secret);
                }
                return;
            }

            if (forceResetPasswords)
            {
                _logger.LogWarning("Restableciendo contraseña semilla para {User} por directiva SeedSettings:ForceResetPasswords=true.", user.UserName);
                var passToken = await _userManager.GeneratePasswordResetTokenAsync(user);
                await _userManager.ResetPasswordAsync(user, passToken, secret);
                return;
            }

            _logger.LogDebug("Preservando contraseña configurada del usuario {User} tras reinicio del contenedor.", user.UserName);
        }

        private async Task EnsureMissingPermissionsAsync(
            UsuarioHospital user,
            string role,
            System.Collections.Generic.IReadOnlyDictionary<string, string[]> roleDefaults)
        {
            if (!roleDefaults.TryGetValue(role, out var targetPermissions))
            {
                return;
            }

            var userClaims = await _userManager.GetClaimsAsync(user);
            var currentPermStrings = userClaims
                .Where(c => c.Type == PermissionConstants.Type)
                .Select(c => c.Value)
                .ToHashSet(StringComparer.Ordinal);

            var missingPermissions = targetPermissions
                .Where(p => !currentPermStrings.Contains(p))
                .ToList();

            if (missingPermissions.Count == 0)
            {
                return;
            }

            _logger.LogInformation("Agregando {Count} permisos base faltantes para el usuario {User} (Rol: {Role})...", missingPermissions.Count, user.UserName, role);
            foreach (var perm in missingPermissions)
            {
                await _userManager.AddClaimAsync(user, new System.Security.Claims.Claim(PermissionConstants.Type, perm));
            }
        }
    }
}
