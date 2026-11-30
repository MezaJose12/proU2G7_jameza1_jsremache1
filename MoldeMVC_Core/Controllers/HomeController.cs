using Microsoft.AspNetCore.Mvc;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Services;
using System.Diagnostics;

namespace MoldeMVC_Core.Controllers
{
    public class HomeController : Controller
    {
        private readonly BusquedaService _busqueda;
        private readonly IRelojOperacion _reloj;

        public HomeController(BusquedaService busqueda, IRelojOperacion reloj)
        {
            _busqueda = busqueda;
            _reloj = reloj;
        }

        // Pantalla 1 - Pagina de inicio con el formulario de busqueda
        public async Task<IActionResult> Index()
        {
            var modelo = new BusquedaVuelo { Fecha = _reloj.Ahora.Date };
            await _busqueda.PrepararFormularioAsync(modelo);
            return View(modelo);
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorDetalle { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
