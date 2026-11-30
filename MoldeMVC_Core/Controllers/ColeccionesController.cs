using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Controllers
{
    // Consultas de colecciones: solo personal (contiene reservas y compras de todos los clientes)
    [Authorize(Roles = "SuperAdmin,Administrador,Counter")]
    public class ColeccionesController : Controller
    {
        private readonly AerolineaMongoContext _context;

        public ColeccionesController(AerolineaMongoContext context)
        {
            _context = context;
        }

        // GET: Colecciones
        public IActionResult Index()
        {
            return View();
        }

        // GET: Colecciones/Aeropuertos
        public async Task<IActionResult> Aeropuertos()
        {
            // variable aeropuertos que obtiene la lista de aeropuertos de la base de datos MongoDB, ordenados por código IATA
            var aeropuertos = await _context.Aeropuertos
                .Find(Builders<Aeropuerto>.Filter.Empty)
                .SortBy(a => a.codigoIATA)
                .ToListAsync();

            return View(aeropuertos);
        }

        // GET: Colecciones/Rutas
        public async Task<IActionResult> Rutas()
        {
          
            var rutas = await _context.Rutas
                .Find(Builders<Ruta>.Filter.Empty)
                .SortBy(r => r.idSql)
                .ToListAsync();

            return View(rutas);
        }

        // GET: Colecciones/Itinerarios
        public async Task<IActionResult> Itinerarios()
        {
            var itinerarios = await _context.Itinerarios
                .Find(Builders<Itinerario>.Filter.Empty)
                .SortBy(i => i.referencia)
                .ToListAsync();

            return View(itinerarios);
        }

        // GET: Colecciones/Reservas
        public async Task<IActionResult> Reservas()
        {
            var reservas = await _context.Reservas
                .Find(Builders<Reserva>.Filter.Empty)
                .SortByDescending(r => r.fechaCreacion)
                .ToListAsync();

            return View(reservas);
        }

        // GET: Colecciones/Compras
        public async Task<IActionResult> Compras()
        {
            var compras = await _context.Compras
                .Find(Builders<Compra>.Filter.Empty)
                .SortByDescending(c => c.fechaCompra)
                .ToListAsync();

            return View(compras);
        }
    }
}
