//******************** Inicializacion de roles, usuarios y permisos ********************
using MoldeMVC_Core.Roles;
using Microsoft.AspNetCore.Identity;
using System.Security.Claims;

namespace MoldeMVC_Core.Roles
{
    public class RolesUsuarios
    {
        public static async Task InitializeRoles(IServiceProvider serviceProvider)
        {
            var logger = serviceProvider.GetService<ILogger<RolesUsuarios>>();

            try
            {
                var roleManager = serviceProvider.GetRequiredService<RoleManager<IdentityRole>>();
                var userManager = serviceProvider.GetRequiredService<UserManager<IdentityUser>>();

                // 1) Roles del sistema (incluye Pasajero, aunque no tenga usuario semilla)
                foreach (var role in NombresRol.Todos)
                {
                    if (!await roleManager.RoleExistsAsync(role))
                    {
                        var roleResult = await roleManager.CreateAsync(new IdentityRole(role));
                        if (!roleResult.Succeeded)
                        {
                            logger?.LogWarning("No se pudo crear el rol {Role}: {Errors}", role,
                                string.Join(", ", roleResult.Errors.Select(e => e.Description)));
                        }
                    }
                }

                // 2) Permisos por defecto de cada rol (solo la primera vez)
                const string defaultsMarker = "PermissionDefaultsInitialized";
                foreach (var (rolNombre, permisos) in CatalogoPermisos.PorDefecto)
                {
                    var rol = await roleManager.FindByNameAsync(rolNombre);
                    if (rol == null) continue;

                    var roleClaims = await roleManager.GetClaimsAsync(rol);
                    if (roleClaims.Any(c => c.Type == defaultsMarker)) continue;

                    var defaultsInitialized = true;
                    foreach (var permiso in permisos)
                    {
                        if (roleClaims.Any(c => c.Type == CatalogoPermisos.TipoClaim && c.Value == permiso))
                            continue;

                        var result = await roleManager.AddClaimAsync(rol,
                            new Claim(CatalogoPermisos.TipoClaim, permiso));
                        if (!result.Succeeded)
                        {
                            defaultsInitialized = false;
                            logger?.LogWarning("No se pudo asignar {Permission} al rol {Role}: {Errors}",
                                permiso, rolNombre, string.Join(", ", result.Errors.Select(e => e.Description)));
                        }
                    }

                    if (defaultsInitialized)
                    {
                        var marker = await roleManager.AddClaimAsync(rol, new Claim(defaultsMarker, "true"));
                        if (!marker.Succeeded)
                            logger?.LogWarning("No se pudo registrar el marcador del rol {Role}.", rolNombre);
                    }
                }

                // 3) Usuarios semilla con sus roles (los pasajeros NO van aqui).
                //    Username = correo, porque el Login de Areas/Identity pide el correo.
                var users = new[]
                {
                    new { Username = "SuperAdmin", Email = "superadmin@hotmail.com", Password = "superadmin123", Roles = new[] { NombresRol.SuperAdmin } },
                    new { Username = "Administrador",      Email = "admin@hotmail.com",      Password = "admin123", Roles = new[] { NombresRol.Administrador } },
                    new { Username = "Counter",    Email = "counter@hotmail.com",    Password = "counter123", Roles = new[] { NombresRol.Counter } }
                };

                foreach (var userInfo in users)
                {
                    var user = await userManager.FindByNameAsync(userInfo.Username);

                    if (user == null)
                    {
                        user = new IdentityUser
                        {
                            UserName = userInfo.Username,
                            Email = userInfo.Email,
                            EmailConfirmed = true
                        };

                        var result = await userManager.CreateAsync(user, userInfo.Password);
                        if (result.Succeeded)
                        {
                            foreach (var role in userInfo.Roles)
                            {
                                var addRoleResult = await userManager.AddToRoleAsync(user, role);
                                if (!addRoleResult.Succeeded)
                                    logger?.LogWarning("No se pudo asignar el rol {Role} al usuario {User}.", role, userInfo.Username);
                            }
                        }
                        else
                        {
                            logger?.LogWarning("No se pudo crear el usuario {User}: {Errors}", userInfo.Username,
                                string.Join(", ", result.Errors.Select(e => e.Description)));
                        }
                    }
                    else
                    {
                        // Sincroniza roles faltantes en usuarios ya existentes
                        foreach (var role in userInfo.Roles)
                        {
                            if (!await userManager.IsInRoleAsync(user, role))
                            {
                                var addRoleResult = await userManager.AddToRoleAsync(user, role);
                                if (!addRoleResult.Succeeded)
                                    logger?.LogWarning("No se pudo asignar el rol {Role} al usuario existente {User}.", role, userInfo.Username);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                logger?.LogError(ex, "Error inesperado durante la inicializacion de roles y usuarios semilla.");
            }
        }
    }
}
//********************************************************************************

