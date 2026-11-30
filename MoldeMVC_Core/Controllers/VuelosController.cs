using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Filters;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Services;

namespace MoldeMVC_Core.Controllers
{
    // Pantalla 18 - Administracion de vuelos e itinerarios. Cada accion valida el permiso del rol (RG-31).
    [Authorize(Policy = "SoloAdministrativos")]
    public class VuelosController : Controller
    {
        private readonly AerolineaMongoContext _context;
        private readonly VueloService _vuelos;
        private static readonly string[] Dias = VueloService.Dias;

        // Las reglas de negocio (dias de operacion, aeronave disponible, solapamientos DP-03, etc.)
        // viven en VueloService; el controlador solo coordina la peticion y la vista.
        public VuelosController(AerolineaMongoContext context, VueloService vuelos)
        {
            _context = context;
            _vuelos = vuelos;
        }

        // ======================= LISTAR Y DETALLE =======================

        // GET: Vuelos
        [AutorizarPermiso("Vuelos", "Ver")]
        public async Task<IActionResult> Index()
        {
            var vuelos = await _context.Vuelos
                .Find(Builders<Vuelo>.Filter.Empty)
                .SortBy(v => v.fechaOperacion)
                .ToListAsync();

            var asignaciones = await _context.ObtenerAsignacionesQueOcupanAsync(Builders<Asignacion>.Filter.Empty);
            Vuelo.CalcularOcupacion(vuelos, asignaciones);

            return View(vuelos);
        }

        // GET: Vuelos/Details/5
        [AutorizarPermiso("Vuelos", "Ver")]
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var vuelo = await _context.Vuelos
                .Find(v => v._id == id)
                .FirstOrDefaultAsync();

            if (vuelo == null)
            {
                return NotFound();
            }

            var asignaciones = await _context.ObtenerAsignacionesQueOcupanAsync(
                Builders<Asignacion>.Filter.Eq(a => a.vueloId, id));

            Aeronave? aeronave = null;
            if (vuelo.aeronave != null)
            {
                aeronave = await _context.Aeronaves
                    .Find(a => a._id == vuelo.aeronave.aeronaveId)
                    .FirstOrDefaultAsync();
            }

            vuelo.CalcularAsientos(aeronave, asignaciones);

            return View(vuelo);
        }

        // ======================= CREAR =======================

        // GET: Vuelos/Create
        [AutorizarPermiso("Vuelos", "Crear")]
        public async Task<IActionResult> Create()
        {
            var form = new VueloForm { fechaOperacion = DateTime.Today };
            await CargarListasAsync(form);
            return View(form);
        }

        // POST: Vuelos/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        [AutorizarPermiso("Vuelos", "Crear")]
        public async Task<IActionResult> Create([Bind("frecuenciaIdSql,fechaOperacion,aeronaveId,estado")] VueloForm form)
        {
            if (ModelState.IsValid)
            {
                var resultado = await _vuelos.CrearAsync(form, User.Identity?.Name ?? "-");
                if (resultado.Exito) return RedirectToAction(nameof(Index));
                AgregarErrores(resultado);
            }

            await CargarListasAsync(form);
            return View(form);
        }

        // ======================= EDITAR =======================

        // GET: Vuelos/Edit/5
        [AutorizarPermiso("Vuelos", "Actualizar")]
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var vuelo = await _context.Vuelos.Find(v => v._id == id).FirstOrDefaultAsync();
            if (vuelo == null)
            {
                return NotFound();
            }

            var form = new VueloForm
            {
                _id = vuelo._id,
                frecuenciaIdSql = vuelo.frecuencia.idSql,
                fechaOperacion = vuelo.fechaOperacion.Date,
                aeronaveId = vuelo.aeronave?.aeronaveId,
                estado = vuelo.estado
            };

            await CargarListasAsync(form);
            return View(form);
        }

        // POST: Vuelos/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [AutorizarPermiso("Vuelos", "Actualizar")]
        public async Task<IActionResult> Edit(string id, [Bind("_id,frecuenciaIdSql,fechaOperacion,aeronaveId,estado")] VueloForm form)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _) || id != form._id)
            {
                return NotFound();
            }

            var original = await _context.Vuelos.Find(v => v._id == id).FirstOrDefaultAsync();
            if (original == null)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                var resultado = await _vuelos.ActualizarAsync(original, form, User.Identity?.Name ?? "-");
                if (resultado.Exito) return RedirectToAction(nameof(Index));
                AgregarErrores(resultado);
            }

            await CargarListasAsync(form);
            return View(form);
        }

        // ======================= ELIMINAR =======================

        // GET: Vuelos/Delete/5
        [AutorizarPermiso("Vuelos", "Eliminar")]
        public async Task<IActionResult> Delete(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var vuelo = await _context.Vuelos.Find(v => v._id == id).FirstOrDefaultAsync();
            if (vuelo == null)
            {
                return NotFound();
            }

            return View(vuelo);
        }

        // POST: Vuelos/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [AutorizarPermiso("Vuelos", "Eliminar")]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var vuelo = await _context.Vuelos.Find(v => v._id == id).FirstOrDefaultAsync();
            if (vuelo == null)
            {
                return NotFound();
            }

            // Mongo no tiene claves foraneas: VueloService revisa las referencias (RF-048)
            var resultado = await _vuelos.EliminarAsync(id, User.Identity?.Name ?? "-");
            if (!resultado.Exito)
            {
                AgregarErrores(resultado);
                return View("Delete", vuelo);
            }
            return RedirectToAction(nameof(Index));
        }

        // ======================= GENERAR PROGRAMACION (reemplaza usp_GenerarVuelos) =======================

        [AutorizarPermiso("Vuelos", "Crear")]
        public IActionResult Generar()
        {
            var hoy = DateTime.Today;
            ViewBag.Desde = hoy.ToString("yyyy-MM-dd");
            ViewBag.Hasta = hoy.AddDays(27).ToString("yyyy-MM-dd");
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [AutorizarPermiso("Vuelos", "Crear")]
        public async Task<IActionResult> Generar(DateTime? desde, DateTime? hasta)
        {
            if (desde == null || hasta == null)
            {
                ModelState.AddModelError("", "Indique el rango de fechas.");
            }
            else if (desde.Value.Date < DateTime.Today)
            {
                ModelState.AddModelError("", "No se generan vuelos en fechas pasadas.");
            }
            else
            {
                var r = await _vuelos.GenerarVuelosAsync(desde.Value, hasta.Value, User.Identity?.Name ?? "-");
                if (r.Exito)
                {
                    TempData["Ok"] = r.Mensaje + " Asigne una aeronave a cada vuelo para ponerlo a la venta.";
                    return RedirectToAction(nameof(Index));
                }
                AgregarErrores(r);
            }
            ViewBag.Desde = desde?.ToString("yyyy-MM-dd");
            ViewBag.Hasta = hasta?.ToString("yyyy-MM-dd");
            return View();
        }

        // ======================= CONSULTAR CONFLICTOS (DP-03) Y REVISIONES (DP-10) =======================

        [AutorizarPermiso("Vuelos", "Ver")]
        public async Task<IActionResult> Conflictos([FromServices] ItinerarioService itinerarios)
        {
            var desde = DateTime.SpecifyKind(DateTime.Today, DateTimeKind.Utc);
            var vuelos = await _context.Vuelos
                .Find(Builders<Vuelo>.Filter.Gte(v => v.fechaOperacion, desde) & Builders<Vuelo>.Filter.Ne(v => v.estado, EstadosVuelo.Cancelado))
                .SortBy(v => v.fechaOperacion).ToListAsync();
            var aeronaves = (await _context.Aeronaves.Find(Builders<Aeronave>.Filter.Empty).ToListAsync()).ToDictionary(a => a._id);

            var conflictos = new List<(Vuelo Vuelo, string Mensaje)>();
            foreach (var v in vuelos)
            {
                if (v.aeronave == null)
                {
                    conflictos.Add((v, "Sin aeronave asignada: no se comercializa (DP-02)."));
                    continue;
                }
                if (!aeronaves.TryGetValue(v.aeronave.aeronaveId, out var aeronave)) continue;
                if (aeronave.estado != EstadosAeronave.Disponible)
                    conflictos.Add((v, $"La aeronave {aeronave.matricula} está NO DISPONIBLE."));
                foreach (var c in await _vuelos.ConflictosAeronaveAsync(aeronave, v))
                    conflictos.Add((v, c));
            }

            ViewBag.Revisiones = await itinerarios.ReservasAfectadasPorCancelacionesAsync();
            return View(conflictos);
        }

        // ======================= METODOS DE APOYO =======================

        // Llena las listas desplegables: frecuencias (de rutas), aeronaves y estados (de catalogos)
        private async Task CargarListasAsync(VueloForm form)
        {
            var rutas = await _context.Rutas.Find(Builders<Ruta>.Filter.Empty).ToListAsync();
            var frecuencias = rutas
                .SelectMany(r => r.frecuencias.Select(f => new { r, f }))
                .OrderBy(x => x.f.diaSemana).ThenBy(x => x.f.horaSalida)
                .Select(x => new
                {
                    Id = x.f.idSql,
                    Texto = x.r.origen.codigoIATA + " → " + x.r.destino.codigoIATA + " · " + Dias[x.f.diaSemana]
                            + " · " + Hora(x.f.horaSalida) + " - " + Hora(x.f.horaLlegada)
                            + (x.f.activa && x.r.activa ? "" : " (inactiva)")
                });
            ViewData["Frecuencias"] = new SelectList(frecuencias, "Id", "Texto", form.frecuenciaIdSql);

            var aeronaves = await _context.Aeronaves.Find(Builders<Aeronave>.Filter.Empty).SortBy(a => a.matricula).ToListAsync();
            ViewData["Aeronaves"] = new SelectList(
                aeronaves.Select(a => new
                {
                    Id = a._id,
                    Texto = a.matricula + " · " + a.modelo.fabricante + " " + a.modelo.nombre
                            + (a.estado == EstadosAeronave.Disponible ? "" : " (no disponible)")
                }),
                "Id", "Texto", form.aeronaveId);

            var estados = await _context.Catalogos.Find(c => c.tipo == TiposCatalogo.EstadoVuelo).SortBy(c => c.descripcion).ToListAsync();
            ViewData["Estados"] = new SelectList(estados, "codigo", "descripcion", form.estado);
        }

        private void AgregarErrores(ResultadoOperacion resultado)
        {
            foreach (var (campo, mensaje) in resultado.Errores)
                ModelState.AddModelError(campo, mensaje);
        }

        private static string Hora(string hora) => hora.Length >= 5 ? hora.Substring(0, 5) : hora;
    }
}
