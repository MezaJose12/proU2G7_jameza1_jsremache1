//******************** Panel del administrador (Pantalla 17) ********************
using MoldeMVC_Core.Roles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MoldeMVC_Core.Controllers
{
    [Authorize(Policy = "SoloAdministrativos")]
    public class AdminController : Controller
    {
        private readonly UserManager<IdentityUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;

        public AdminController(UserManager<IdentityUser> userManager, RoleManager<IdentityRole> roleManager)
        {
            _userManager = userManager;
            _roleManager = roleManager;
        }

        public async Task<IActionResult> Index()
        {
            // Conteo de usuarios por rol (solo SQL Server / Identity)
            var conteo = new Dictionary<string, int>();
            foreach (var rol in await _roleManager.Roles.Select(r => r.Name!).ToListAsync())
                conteo[rol] = (await _userManager.GetUsersInRoleAsync(rol)).Count;

            ViewBag.UsuariosPorRol = conteo;
            ViewBag.TotalUsuarios = await _userManager.Users.CountAsync();
            return View();
        }
    }
}
//*********************************************************************************
