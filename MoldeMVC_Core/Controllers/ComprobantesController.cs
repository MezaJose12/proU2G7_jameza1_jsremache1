using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;
using MoldeMVC_Core.Services;

namespace MoldeMVC_Core.Controllers
{
    // Pantalla 16 - Visualizacion de comprobantes (DP-05, RF-032 a RF-034)
    [Authorize]
    public class ComprobantesController : Controller
    {
        private readonly ConsultaReservasService _consultas;
        private readonly ComprobanteService _comprobantes;

        public ComprobantesController(ConsultaReservasService consultas, ComprobanteService comprobantes)
        {
            _consultas = consultas;
            _comprobantes = comprobantes;
        }

        private string UsuarioId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        private bool VeTodos => User.IsInRole(NombresRol.Counter) || User.IsInRole(NombresRol.Administrador) || User.IsInRole(NombresRol.SuperAdmin);

        public async Task<IActionResult> Index(string? tipo, DateTime? desde, DateTime? hasta)
        {
            var lista = await _consultas.ComprobantesAsync(UsuarioId, VeTodos);
            if (!string.IsNullOrEmpty(tipo)) lista = lista.Where(c => c.Comprobante.tipo == tipo).ToList();
            if (desde != null) lista = lista.Where(c => c.Comprobante.fechaEmision.Date >= desde.Value.Date).ToList();
            if (hasta != null) lista = lista.Where(c => c.Comprobante.fechaEmision.Date <= hasta.Value.Date).ToList();

            ViewBag.Tipo = tipo;
            ViewBag.Desde = desde;
            ViewBag.Hasta = hasta;
            return View(lista);
        }

        // Vista imprimible / guardar como PDF desde el navegador
        public async Task<IActionResult> Imprimir(string compraId, string numero)
        {
            // RF-034: solo comprobantes de operaciones propias (salvo personal autorizado)
            var vista = (await _consultas.ComprobantesAsync(UsuarioId, VeTodos))
                .FirstOrDefault(c => c.Compra._id == compraId && c.Comprobante.numero == numero);
            if (vista == null) return NotFound();

            var detalle = await _consultas.DetalleAsync(vista.Reserva._id);
            if (detalle == null) return NotFound();

            return View(new ComprobanteImpresion
            {
                Vista = vista,
                Detalle = detalle,
                Emisor = await _comprobantes.EmisorAsync()
            });
        }
    }
}
