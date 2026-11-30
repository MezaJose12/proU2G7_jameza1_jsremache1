using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;
using MoldeMVC_Core.Services;

namespace MoldeMVC_Core.Controllers
{
    // Pantalla 15 - Check-in (DP-12). Cliente para sus reservas; counter y administracion para cualquiera.
    [Authorize]
    public class CheckInController : Controller
    {
        private readonly CheckInService _checkIn;
        private readonly PoliticasOptions _politicas;

        public CheckInController(CheckInService checkIn, IOptions<PoliticasOptions> politicas)
        {
            _checkIn = checkIn;
            _politicas = politicas.Value;
        }

        private string TextoVentana =>
            $"El check-in abre {_politicas.CheckInAperturaHoras} horas antes de la salida del primer tramo y cierra {_politicas.CheckInCierreMinutos} minutos antes.";

        [HttpGet]
        public IActionResult Index(string? codigo)
        {
            ViewBag.Ventana = TextoVentana;
            return View(new CheckInForm { CodigoReserva = codigo ?? "" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Index(CheckInForm form)
        {
            ViewBag.Ventana = TextoVentana;
            if (!ModelState.IsValid) return View(form);

            var veTodas = User.IsInRole(NombresRol.Counter) || User.IsInRole(NombresRol.Administrador) || User.IsInRole(NombresRol.SuperAdmin);
            var resultado = await _checkIn.RegistrarAsync(form.CodigoReserva, form.Documento,
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", User.Identity?.Name ?? "-", veTodas);

            if (!resultado.Exito)
            {
                foreach (var (campo, mensaje) in resultado.Errores) ModelState.AddModelError(campo, mensaje);
                return View(form);
            }

            TempData["Ok"] = resultado.Mensaje;
            return RedirectToAction(nameof(Index));
        }
    }

}
