//******************** Gestion de roles ********************
using MoldeMVC_Core.Roles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Internal;
using static System.Collections.Specialized.BitVector32;

namespace MoldeMVC_Core.Controllers
{
    [Authorize(Policy = "SoloSuperAdmin")]
    public class RolesController : Controller
    {
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly UserManager<IdentityUser> _userManager;
        private readonly ILogger<RolesController> _logger;

        public RolesController(RoleManager<IdentityRole> roleManager,
            UserManager<IdentityUser> userManager, ILogger<RolesController> logger)
        {
            _roleManager = roleManager; _userManager = userManager; _logger = logger;
        }

        private static bool EsProtegido(string? nombre) =>
            nombre != null && NombresRol.Protegidos.Contains(nombre, StringComparer.OrdinalIgnoreCase);

        public async Task<IActionResult> Index()
        {
            try { return View(await _roleManager.Roles.OrderBy(r => r.Name).ToListAsync()); }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar roles.");
                TempData["Error"] = "No se pudo cargar la lista de roles.";
                return View(new List<IdentityRole>());
            }
        }

        public IActionResult Create() => View();

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(string roleName)
        {
            if (string.IsNullOrWhiteSpace(roleName))
            { ModelState.AddModelError("", "El nombre del rol es obligatorio."); return View(); }

            var nombre = roleName.Trim();
            if (await _roleManager.RoleExistsAsync(nombre))
            { ModelState.AddModelError("", $"El rol '{nombre}' ya existe."); return View(); }

            var res = await _roleManager.CreateAsync(new IdentityRole(nombre));
            if (res.Succeeded) return RedirectToAction(nameof(Index));
            foreach (var e in res.Errors) ModelState.AddModelError("", e.Description);
            return View();
        }

        public async Task<IActionResult> Edit(string id)
        {
            var rol = await _roleManager.FindByIdAsync(id ?? "");
            if (rol == null) return NotFound();
            if (EsProtegido(rol.Name))
            { TempData["Error"] = $"'{rol.Name}' es un rol del sistema y no se puede editar."; return RedirectToAction(nameof(Index)); }
            return View(rol);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, string roleName)
        {
            var rol = await _roleManager.FindByIdAsync(id ?? "");
            if (rol == null) return NotFound();
            if (EsProtegido(rol.Name))
            { TempData["Error"] = "Rol del sistema: no se puede modificar."; return RedirectToAction(nameof(Index)); }
            if (string.IsNullOrWhiteSpace(roleName))
            { ModelState.AddModelError("", "El nombre no puede quedar vacio."); return View(rol); }

            rol.Name = roleName.Trim();
            var res = await _roleManager.UpdateAsync(rol);
            if (res.Succeeded) return RedirectToAction(nameof(Index));
            foreach (var e in res.Errors) ModelState.AddModelError("", e.Description);
            return View(rol);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string id)
        {
            var rol = await _roleManager.FindByIdAsync(id ?? "");
            if (rol == null) { TempData["Error"] = "El rol no existe."; return RedirectToAction(nameof(Index)); }
            if (EsProtegido(rol.Name))
            { TempData["Error"] = $"'{rol.Name}' es un rol del sistema y no se puede eliminar."; return RedirectToAction(nameof(Index)); }

            // MOD-11: un rol no se elimina si tiene usuarios asignados
            if ((await _userManager.GetUsersInRoleAsync(rol.Name!)).Any())
            { TempData["Error"] = "No se puede eliminar: el rol tiene usuarios asignados."; return RedirectToAction(nameof(Index)); }

            var res = await _roleManager.DeleteAsync(rol);
            if (!res.Succeeded)
                TempData["Error"] = "No se pudo eliminar: " + string.Join(", ", res.Errors.Select(e => e.Description));
            return RedirectToAction(nameof(Index));
        }
    }
}
//***********************************************************
