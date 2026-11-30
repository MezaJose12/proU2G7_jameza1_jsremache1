//******************** Gestion de usuarios (Pantalla 20) ********************
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MongoDB.Driver;
using MoldeMVC_Core.Areas.Identity.Pages.Account;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Filters;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;

namespace AerolineaVIP.Controllers
{
    [Authorize(Policy = "SoloAdministrativos")]
    public class UsuariosController : Controller
    {
        private readonly UserManager<IdentityUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly ILogger<UsuariosController> _logger;
        private readonly AerolineaMongoContext _mongo;

        public UsuariosController(UserManager<IdentityUser> userManager,
            RoleManager<IdentityRole> roleManager, ILogger<UsuariosController> logger, AerolineaMongoContext mongo)
        { _userManager = userManager; _roleManager = roleManager; _logger = logger; _mongo = mongo; }

        [AutorizarPermiso("Usuarios", "Ver")]
        public async Task<IActionResult> Index(string? buscar)
        {
            try
            {
                var query = _userManager.Users.AsQueryable();
                if (!string.IsNullOrWhiteSpace(buscar))
                    query = query.Where(u => u.UserName!.Contains(buscar) || u.Email!.Contains(buscar));

                var usuarios = await query.OrderBy(u => u.UserName).ToListAsync();
                var roles = new Dictionary<string, IList<string>>();
                foreach (var u in usuarios) roles[u.Id] = await _userManager.GetRolesAsync(u);

                ViewBag.RolesPorUsuario = roles;
                ViewBag.Buscar = buscar;
                return View(usuarios);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar usuarios.");
                TempData["Error"] = "No se pudo cargar la lista de usuarios.";
                ViewBag.RolesPorUsuario = new Dictionary<string, IList<string>>();
                return View(new List<IdentityUser>());
            }
        }

        // Solo SuperAdmin asigna roles (pantalla 20, mensaje de error de acceso)
        [Authorize(Policy = "SoloSuperAdmin")]
        public async Task<IActionResult> EditarRoles(string usuarioId)
        {
            var user = await _userManager.FindByIdAsync(usuarioId ?? "");
            if (user == null) return NotFound();

            ViewBag.RolesDisponibles = await _roleManager.Roles.Select(r => r.Name!).ToListAsync();
            ViewBag.RolesAsignados = await _userManager.GetRolesAsync(user);
            return View(user);
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Authorize(Policy = "SoloSuperAdmin")]
        public async Task<IActionResult> EditarRoles(string usuarioId, string[] rolesSeleccionados)
        {
            var user = await _userManager.FindByIdAsync(usuarioId ?? "");
            if (user == null) return NotFound();

            try
            {
                rolesSeleccionados ??= Array.Empty<string>();

                // Solo roles que existan; evita enviar nombres inventados
                var existentes = await _roleManager.Roles.Select(r => r.Name!).ToListAsync();
                rolesSeleccionados = rolesSeleccionados.Where(existentes.Contains).Distinct().ToArray();

                // Proteccion: el SuperAdmin no puede quitarse su propio rol de SuperAdmin
                if (user.UserName == User.Identity!.Name
                    && !rolesSeleccionados.Contains(NombresRol.SuperAdmin))
                {
                    TempData["Error"] = "No puede quitarse a usted mismo el rol de SuperAdmin.";
                    return RedirectToAction(nameof(Index));
                }

                var actuales = await _userManager.GetRolesAsync(user);
                var quitar = actuales.Except(rolesSeleccionados).ToList();
                var agregar = rolesSeleccionados.Except(actuales).ToList();

                if (quitar.Any()) await _userManager.RemoveFromRolesAsync(user, quitar);
                if (agregar.Any()) await _userManager.AddToRolesAsync(user, agregar);

                // Fuerza a refrescar la cookie del usuario afectado
                await _userManager.UpdateSecurityStampAsync(user);

                TempData["Ok"] = "Cambios guardados.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al actualizar roles de {Id}", usuarioId);
                TempData["Error"] = "Ocurrio un error al actualizar los roles.";
            }
            return RedirectToAction(nameof(Index));
        }

        // ======================= CREAR (solo SuperAdmin) =======================
        // Es el mecanismo restringido al superusuario para crear cuentas con roles elevados.

        [Authorize(Policy = "SoloSuperAdmin")]
        public async Task<IActionResult> Create()
        {
            await CargarRolesAsync();
            return View(new UsuarioForm { Roles = new() { NombresRol.Counter } });
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Authorize(Policy = "SoloSuperAdmin")]
        public async Task<IActionResult> Create(UsuarioForm form)
        {
            await ValidarAsync(form, null);
            if (string.IsNullOrEmpty(form.Password))
                ModelState.AddModelError(nameof(form.Password), "Ingrese una contraseña.");
            else
                ValidacionesCuenta.ValidarPassword(ModelState, nameof(form.Password), form.Password, form.UserName, form.Email);

            if (!ModelState.IsValid)
            {
                await CargarRolesAsync();
                return View(form);
            }

            var user = new IdentityUser { UserName = form.UserName, Email = form.Email, EmailConfirmed = true };
            var result = await _userManager.CreateAsync(user, form.Password!);
            if (!result.Succeeded)
            {
                foreach (var e in result.Errors) ModelState.AddModelError("", ValidacionesCuenta.Traducir(e));
                await CargarRolesAsync();
                return View(form);
            }

            if (form.Roles.Count > 0)
            {
                var roles = await _userManager.AddToRolesAsync(user, form.Roles);
                if (!roles.Succeeded)
                {
                    await _userManager.DeleteAsync(user); // no se dejan cuentas a medias
                    ModelState.AddModelError("", "No se pudieron asignar los roles. La cuenta no se creó.");
                    await CargarRolesAsync();
                    return View(form);
                }
            }

            _logger.LogInformation("AUDITORIA | usuario={Usuario} | operacion=CrearUsuario | entidad={Nuevo} | roles={Roles}",
                User.Identity?.Name, form.UserName, string.Join(",", form.Roles));
            TempData["Ok"] = $"Usuario {form.UserName} creado.";
            return RedirectToAction(nameof(Index));
        }

        // ======================= EDITAR (usuario y correo) =======================

        [AutorizarPermiso("Usuarios", "Actualizar")]
        public async Task<IActionResult> Edit(string id)
        {
            var user = await _userManager.FindByIdAsync(id ?? "");
            if (user == null) return NotFound();
            if (!await PuedeGestionarAsync(user)) return Forbid();

            return View(new UsuarioForm { Id = user.Id, UserName = user.UserName ?? "", Email = user.Email ?? "" });
        }

        [HttpPost, ValidateAntiForgeryToken]
        [AutorizarPermiso("Usuarios", "Actualizar")]
        public async Task<IActionResult> Edit(string id, [Bind("Id,UserName,Email")] UsuarioForm form)
        {
            if (id != form.Id) return NotFound();
            var user = await _userManager.FindByIdAsync(id ?? "");
            if (user == null) return NotFound();
            if (!await PuedeGestionarAsync(user)) return Forbid();

            await ValidarAsync(form, user.Id);
            if (!ModelState.IsValid) return View(form);

            user.UserName = form.UserName;
            user.Email = form.Email;
            var result = await _userManager.UpdateAsync(user);
            if (!result.Succeeded)
            {
                foreach (var e in result.Errors) ModelState.AddModelError("", ValidacionesCuenta.Traducir(e));
                return View(form);
            }
            await _userManager.UpdateSecurityStampAsync(user);

            _logger.LogInformation("AUDITORIA | usuario={Usuario} | operacion=EditarUsuario | entidad={Id}", User.Identity?.Name, id);
            TempData["Ok"] = $"Usuario {form.UserName} actualizado.";
            return RedirectToAction(nameof(Index));
        }

        // ======================= ELIMINAR (solo SuperAdmin) =======================

        [Authorize(Policy = "SoloSuperAdmin")]
        public async Task<IActionResult> Delete(string id)
        {
            var user = await _userManager.FindByIdAsync(id ?? "");
            if (user == null) return NotFound();
            ViewBag.Roles = await _userManager.GetRolesAsync(user);
            ViewBag.Motivo = await MotivoParaNoEliminarAsync(user);
            return View(user);
        }

        [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
        [Authorize(Policy = "SoloSuperAdmin")]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            var user = await _userManager.FindByIdAsync(id ?? "");
            if (user == null) return NotFound();

            var motivo = await MotivoParaNoEliminarAsync(user);
            if (motivo != null)
            {
                TempData["Error"] = motivo;
                return RedirectToAction(nameof(Index));
            }

            var result = await _userManager.DeleteAsync(user);
            if (!result.Succeeded)
            {
                TempData["Error"] = "No se pudo eliminar el usuario.";
                return RedirectToAction(nameof(Index));
            }

            _logger.LogInformation("AUDITORIA | usuario={Usuario} | operacion=EliminarUsuario | entidad={Id}", User.Identity?.Name, id);
            TempData["Ok"] = $"Usuario {user.UserName} eliminado.";
            return RedirectToAction(nameof(Index));
        }

        // ======================= APOYO =======================

        private async Task CargarRolesAsync() =>
            ViewBag.RolesDisponibles = await _roleManager.Roles.OrderBy(r => r.Name).Select(r => r.Name!).ToListAsync();

        // Un Administrador no edita cuentas de SuperAdmin (solo el SuperAdmin gestiona privilegios elevados)
        private async Task<bool> PuedeGestionarAsync(IdentityUser user) =>
            User.IsInRole(NombresRol.SuperAdmin) || !await _userManager.IsInRoleAsync(user, NombresRol.SuperAdmin);

        private async Task ValidarAsync(UsuarioForm form, string? idActual)
        {
            form.UserName = (form.UserName ?? "").Trim();
            form.Email = (form.Email ?? "").Trim().ToLowerInvariant();
            form.Roles ??= new();

            if (!ModelState.IsValid) return;

            var porNombre = await _userManager.FindByNameAsync(form.UserName);
            if (porNombre != null && porNombre.Id != idActual)
                ModelState.AddModelError(nameof(form.UserName), "Ese nombre de usuario ya está en uso.");

            var porCorreo = await _userManager.FindByEmailAsync(form.Email);
            if (porCorreo != null && porCorreo.Id != idActual)
                ModelState.AddModelError(nameof(form.Email), "Ese correo ya está registrado.");

            var existentes = await _roleManager.Roles.Select(r => r.Name!).ToListAsync();
            if (form.Roles.Any(r => !existentes.Contains(r)))
                ModelState.AddModelError(nameof(form.Roles), "Seleccione roles válidos.");
        }

        private async Task<string?> MotivoParaNoEliminarAsync(IdentityUser user)
        {
            if (user.UserName == User.Identity?.Name)
                return "No puede eliminar su propia cuenta.";

            if (await _userManager.IsInRoleAsync(user, NombresRol.SuperAdmin)
                && (await _userManager.GetUsersInRoleAsync(NombresRol.SuperAdmin)).Count <= 1)
                return "No se puede eliminar al único SuperAdmin del sistema.";

            // Integridad entre las dos bases: reservas.usuarioId referencia AspNetUsers (RT-06)
            var reservas = await _mongo.Reservas.CountDocumentsAsync(r => r.usuarioId == user.Id);
            if (reservas > 0)
                return $"No se puede eliminar {user.UserName}: tiene {reservas} reserva(s) registradas.";

            return null;
        }
    }
}
//**************************************************************************

