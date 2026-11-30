//******************** Servicio de verificacion de permisos ********************
using Microsoft.AspNetCore.Identity;
using MoldeMVC_Core.Roles;
using System.Security.Claims;

namespace MoldeMVC_Core.Services
{
    public class ServicioPermisos
    {
        private readonly UserManager<IdentityUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly ILogger<ServicioPermisos> _logger;

        public ServicioPermisos(UserManager<IdentityUser> userManager,
            RoleManager<IdentityRole> roleManager, ILogger<ServicioPermisos> logger)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _logger = logger;
        }

        public async Task<bool> TienePermisoAsync(ClaimsPrincipal user, string modulo, string accion)
        {
            if (user?.Identity?.IsAuthenticated != true) return false;
            if (string.IsNullOrWhiteSpace(modulo) || string.IsNullOrWhiteSpace(accion)) return false;
            if (user.IsInRole(NombresRol.SuperAdmin)) return true;

            try
            {
                var usuario = await _userManager.GetUserAsync(user);
                if (usuario == null) return false;

                var requerido = CatalogoPermisos.Permiso(modulo, accion);
                foreach (var rolNombre in await _userManager.GetRolesAsync(usuario))
                {
                    var rol = await _roleManager.FindByNameAsync(rolNombre);
                    if (rol == null) continue;
                    var claims = await _roleManager.GetClaimsAsync(rol);
                    if (claims.Any(c => c.Type == CatalogoPermisos.TipoClaim && c.Value == requerido))
                        return true;
                }
                return false;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al verificar {Modulo}.{Accion}", modulo, accion);
                return false; // ante fallo, se deniega
            }
        }
    }
}
//*********************************************************************************
