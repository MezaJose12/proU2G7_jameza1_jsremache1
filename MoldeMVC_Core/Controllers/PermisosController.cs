//******************** Permisos por rol ********************
using MoldeMVC_Core.Roles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace MoldeMVC_Core.Controllers
{
    [Authorize(Policy = "SoloSuperAdmin")]
    public class PermisosController : Controller
    {
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly ILogger<PermisosController> _logger;

        public PermisosController(RoleManager<IdentityRole> roleManager, ILogger<PermisosController> logger)
        { _roleManager = roleManager; _logger = logger; }

        public async Task<IActionResult> Listar()
            => View(await _roleManager.Roles.OrderBy(r => r.Name).ToListAsync());

        public async Task<IActionResult> Index(string rolId)
        {
            if (string.IsNullOrEmpty(rolId)) return RedirectToAction(nameof(Listar));
            var rol = await _roleManager.FindByIdAsync(rolId);
            if (rol == null) return NotFound();

            var claims = await _roleManager.GetClaimsAsync(rol);
            ViewBag.PermisosActivos = claims
                .Where(c => c.Type == CatalogoPermisos.TipoClaim)
                .Select(c => c.Value).ToList();
            return View(rol);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Guardar(string rolId, string[] permisosSeleccionados)
        {
            var rol = await _roleManager.FindByIdAsync(rolId ?? "");
            if (rol == null) return NotFound();

            // El SuperAdmin siempre tiene acceso total: no se le asignan claims
            if (rol.Name == NombresRol.SuperAdmin)
            {
                TempData["Error"] = "El SuperAdmin tiene acceso total; no requiere permisos.";
                return RedirectToAction(nameof(Listar));
            }

            try
            {
                // Solo se aceptan permisos que existan en el catalogo (validacion servidor)
                var validos = CatalogoPermisos.Modulos
                    .SelectMany(m => CatalogoPermisos.Acciones.Select(a => CatalogoPermisos.Permiso(m.Clave, a)))
                    .ToHashSet();
                var nuevos = (permisosSeleccionados ?? Array.Empty<string>())
                    .Where(validos.Contains).Distinct().ToList();

                var actuales = (await _roleManager.GetClaimsAsync(rol))
                    .Where(c => c.Type == CatalogoPermisos.TipoClaim).ToList();

                foreach (var c in actuales.Where(c => !nuevos.Contains(c.Value)))
                    await _roleManager.RemoveClaimAsync(rol, c);

                foreach (var p in nuevos.Where(p => !actuales.Any(c => c.Value == p)))
                    await _roleManager.AddClaimAsync(rol, new Claim(CatalogoPermisos.TipoClaim, p));

                TempData["Ok"] = $"Permisos del rol '{rol.Name}' actualizados.";
                return RedirectToAction(nameof(Listar));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al guardar permisos del rol {Rol}", rolId);
                TempData["Error"] = "Ocurrio un error al guardar los permisos.";
                return RedirectToAction(nameof(Listar));
            }
        }
    }
}
//***********************************************************


