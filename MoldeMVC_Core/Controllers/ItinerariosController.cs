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
    // Pantalla 18 - Itinerarios y sus tramos embebidos (coleccion "itinerarios", tramos[]).
    // Reglas: DP-09 (un vuelo pertenece a un solo itinerario activo), DP-10 (tramos del mismo dia,
    // continuidad de aeropuerto y conexion minima) y referencia unica (indice existente).
    // Un itinerario con pasajeros no cambia sus tramos ni se elimina: se puede inactivar.
    [Authorize(Policy = "SoloAdministrativos")]
    public class ItinerariosController : Controller
    {
        private const int MaximoTramos = 4;

        private readonly AerolineaMongoContext _db;
        private readonly ItinerarioService _itinerarios;
        private readonly SecuenciaService _secuencias;
        private readonly IRelojOperacion _reloj;
        private readonly IAuditoriaService _auditoria;

        public ItinerariosController(AerolineaMongoContext db, ItinerarioService itinerarios, SecuenciaService secuencias,
            IRelojOperacion reloj, IAuditoriaService auditoria)
        {
            _db = db;
            _itinerarios = itinerarios;
            _secuencias = secuencias;
            _reloj = reloj;
            _auditoria = auditoria;
        }

        public class ItinerarioFila
        {
            public Itinerario Itinerario { get; set; } = default!;
            public List<Vuelo> Vuelos { get; set; } = new();
            public string RecorridoTexto => Vuelos.Count == 0 ? "—"
                : string.Join(" → ", Vuelos.Select(v => v.ruta.origen.codigoIATA).Append(Vuelos[^1].ruta.destino.codigoIATA));
            public string FechaTexto => Vuelos.Count == 0 ? "—" : Vuelos[0].FechaTexto;
        }

        // ======================= LISTAR Y DETALLE =======================

        [AutorizarPermiso("Itinerarios", "Ver")]
        public async Task<IActionResult> Index()
        {
            var itinerarios = await _db.Itinerarios.Find(Builders<Itinerario>.Filter.Empty).SortByDescending(i => i.referencia).ToListAsync();
            var vuelos = await VuelosPorIdAsync(itinerarios.SelectMany(i => i.tramos.Select(t => t.vueloId)));
            return View(itinerarios.Select(i => Fila(i, vuelos)).ToList());
        }

        [AutorizarPermiso("Itinerarios", "Ver")]
        public async Task<IActionResult> Details(string id)
        {
            var it = await BuscarAsync(id);
            if (it == null) return NotFound();
            var vuelos = await VuelosPorIdAsync(it.tramos.Select(t => t.vueloId));
            var fila = Fila(it, vuelos);
            ViewBag.Validacion = _itinerarios.ValidarConexiones(fila.Vuelos);
            ViewBag.ConPasajeros = await TienePasajerosAsync(it);
            return View(fila);
        }

        // ======================= CREAR =======================

        [AutorizarPermiso("Itinerarios", "Crear")]
        public async Task<IActionResult> Create()
        {
            await CargarVuelosAsync(null);
            return View(new ItinerarioForm());
        }

        [HttpPost, ValidateAntiForgeryToken]
        [AutorizarPermiso("Itinerarios", "Crear")]
        public async Task<IActionResult> Create([Bind("referencia,nombre,estado,tramos")] ItinerarioForm form)
        {
            var vuelos = await ValidarAsync(form, null);
            if (!ModelState.IsValid)
            {
                await CargarVuelosAsync(null);
                Completar(form);
                return View(form);
            }

            try
            {
                var id = await _secuencias.ConSiguienteAsync(Secuencias.Itinerario, idSql =>
                    _secuencias.ConSiguienteAsync(Secuencias.Tramo, async primerTramo =>
                    {
                        var nuevo = new Itinerario
                        {
                            _id = ObjectId.GenerateNewId().ToString(),
                            idSql = idSql,
                            referencia = form.referencia,
                            nombre = form.nombre,
                            estado = form.estado,
                            tramos = Tramos(vuelos, primerTramo)
                        };
                        await _db.Itinerarios.InsertOneAsync(nuevo);
                        return nuevo._id;
                    }));

                _auditoria.Registrar(Usuario, "CrearItinerario", "itinerarios", id, form.referencia);
                TempData["Ok"] = $"Itinerario {form.referencia} creado con {vuelos.Count} tramo(s).";
                return RedirectToAction(nameof(Details), new { id });
            }
            catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
            {
                ModelState.AddModelError(nameof(form.referencia), "Ya existe un itinerario con esa referencia.");
                await CargarVuelosAsync(null);
                Completar(form);
                return View(form);
            }
        }

        // ======================= EDITAR =======================

        [AutorizarPermiso("Itinerarios", "Actualizar")]
        public async Task<IActionResult> Edit(string id)
        {
            var it = await BuscarAsync(id);
            if (it == null) return NotFound();

            var form = new ItinerarioForm
            {
                _id = it._id,
                referencia = it.referencia,
                nombre = it.nombre,
                estado = it.estado,
                tramos = it.tramos.OrderBy(t => t.orden).Select(t => (string?)t.vueloId).ToList()
            };
            Completar(form);
            await CargarVuelosAsync(it);
            ViewBag.ConPasajeros = await TienePasajerosAsync(it);
            return View(form);
        }

        [HttpPost, ValidateAntiForgeryToken]
        [AutorizarPermiso("Itinerarios", "Actualizar")]
        public async Task<IActionResult> Edit(string id, [Bind("_id,referencia,nombre,estado,tramos")] ItinerarioForm form)
        {
            if (id != form._id) return NotFound();
            var original = await BuscarAsync(id);
            if (original == null) return NotFound();

            var conPasajeros = await TienePasajerosAsync(original);
            var actuales = original.tramos.OrderBy(t => t.orden).Select(t => t.vueloId).ToList();
            var nuevos = form.tramos.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!).ToList();
            var cambianTramos = !actuales.SequenceEqual(nuevos);
            if (conPasajeros && cambianTramos)
                ModelState.AddModelError("", "El itinerario ya tiene pasajeros: no se pueden cambiar sus tramos. Puede inactivarlo y crear otro.");

            var vuelos = await ValidarAsync(form, id);
            if (!ModelState.IsValid)
            {
                await CargarVuelosAsync(original);
                Completar(form);
                ViewBag.ConPasajeros = conPasajeros;
                return View(form);
            }

            try
            {
                var update = Builders<Itinerario>.Update
                    .Set(i => i.referencia, form.referencia)
                    .Set(i => i.nombre, form.nombre)
                    .Set(i => i.estado, form.estado);

                if (cambianTramos)
                {
                    await _secuencias.ConSiguienteAsync(Secuencias.Tramo, async primerTramo =>
                    {
                        await _db.Itinerarios.UpdateOneAsync(i => i._id == id, update.Set(i => i.tramos, Tramos(vuelos, primerTramo)));
                        return true;
                    });
                }
                else
                {
                    await _db.Itinerarios.UpdateOneAsync(i => i._id == id, update);
                }
            }
            catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
            {
                ModelState.AddModelError(nameof(form.referencia), "Ya existe un itinerario con esa referencia.");
                await CargarVuelosAsync(original);
                Completar(form);
                ViewBag.ConPasajeros = conPasajeros;
                return View(form);
            }

            _auditoria.Registrar(Usuario, "EditarItinerario", "itinerarios", id, form.referencia + " " + form.estado);
            TempData["Ok"] = $"Itinerario {form.referencia} actualizado.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // ======================= ELIMINAR =======================

        [AutorizarPermiso("Itinerarios", "Eliminar")]
        public async Task<IActionResult> Delete(string id)
        {
            var it = await BuscarAsync(id);
            if (it == null) return NotFound();
            var vuelos = await VuelosPorIdAsync(it.tramos.Select(t => t.vueloId));
            ViewBag.ConPasajeros = await TienePasajerosAsync(it);
            return View(Fila(it, vuelos));
        }

        [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
        [AutorizarPermiso("Itinerarios", "Eliminar")]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            var it = await BuscarAsync(id);
            if (it == null) return NotFound();
            if (await TienePasajerosAsync(it))
            {
                TempData["Error"] = $"No se puede eliminar {it.referencia}: sus vuelos tienen pasajeros. Puede marcarlo como INACTIVO.";
                return RedirectToAction(nameof(Index));
            }

            // Los vuelos no se borran: quedan como vuelos sueltos (se venden por separado)
            await _db.Itinerarios.DeleteOneAsync(i => i._id == id);
            _auditoria.Registrar(Usuario, "EliminarItinerario", "itinerarios", id, it.referencia);
            TempData["Ok"] = $"Itinerario {it.referencia} eliminado. Sus vuelos se conservan.";
            return RedirectToAction(nameof(Index));
        }

        // ======================= APOYO =======================

        private string Usuario => User.Identity?.Name ?? "-";

        private async Task<Itinerario?> BuscarAsync(string id) =>
            string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _) ? null
                : await _db.Itinerarios.Find(i => i._id == id).FirstOrDefaultAsync();

        private async Task<Dictionary<string, Vuelo>> VuelosPorIdAsync(IEnumerable<string> ids)
        {
            var lista = ids.Distinct().ToList();
            return (await _db.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, lista)).ToListAsync()).ToDictionary(v => v._id);
        }

        private static ItinerarioFila Fila(Itinerario it, Dictionary<string, Vuelo> vuelos) => new()
        {
            Itinerario = it,
            Vuelos = it.tramos.OrderBy(t => t.orden).Where(t => vuelos.ContainsKey(t.vueloId)).Select(t => vuelos[t.vueloId]).ToList()
        };

        // Un itinerario "tiene pasajeros" si algun vuelo de sus tramos tiene asientos ocupados
        private async Task<bool> TienePasajerosAsync(Itinerario it)
        {
            var ids = it.tramos.Select(t => t.vueloId).ToList();
            return await _db.Asignaciones
                .Find(Builders<Asignacion>.Filter.In(a => a.vueloId, ids) & Builders<Asignacion>.Filter.In(a => a.estado, EstadosAsignacion.Ocupan))
                .AnyAsync();
        }

        private static List<TramoItinerario> Tramos(List<Vuelo> vuelos, int primerIdSql) =>
            vuelos.Select((v, i) => new TramoItinerario { idSql = primerIdSql + i, orden = i + 1, vueloId = v._id }).ToList();

        // El formulario siempre muestra 4 selectores de tramo
        private static void Completar(ItinerarioForm form)
        {
            form.tramos ??= new();
            while (form.tramos.Count < MaximoTramos) form.tramos.Add(null);
        }

        // Validacion de servidor; devuelve los vuelos de los tramos en orden
        private async Task<List<Vuelo>> ValidarAsync(ItinerarioForm form, string? idActual)
        {
            form.referencia = (form.referencia ?? "").Trim().ToUpperInvariant();
            form.nombre = (form.nombre ?? "").Trim();

            if (form.estado != EstadosItinerario.Activo && form.estado != EstadosItinerario.Inactivo)
                ModelState.AddModelError(nameof(form.estado), "Seleccione un estado válido.");

            var ids = (form.tramos ?? new()).Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!).ToList();
            if (ids.Count == 0)
                ModelState.AddModelError(nameof(form.tramos), "Seleccione al menos un vuelo (tramo 1).");
            if (ids.Count > MaximoTramos)
                ModelState.AddModelError(nameof(form.tramos), $"Un itinerario tiene como máximo {MaximoTramos} tramos.");
            if (ids.Distinct().Count() != ids.Count)
                ModelState.AddModelError(nameof(form.tramos), "Un mismo vuelo no puede repetirse en el itinerario.");
            if (ids.Any(i => !ObjectId.TryParse(i, out _)))
                ModelState.AddModelError(nameof(form.tramos), "Seleccione vuelos válidos.");
            if (!ModelState.IsValid) return new();

            var porId = await VuelosPorIdAsync(ids);
            if (porId.Count != ids.Count)
            {
                ModelState.AddModelError(nameof(form.tramos), "Alguno de los vuelos ya no existe.");
                return new();
            }
            var vuelos = ids.Select(i => porId[i]).ToList();

            // DP-10: mismo dia, continuidad de aeropuerto, conexion minima y ningun tramo cancelado
            foreach (var (_, mensaje) in _itinerarios.ValidarConexiones(vuelos).Errores)
                ModelState.AddModelError(nameof(form.tramos), mensaje);

            if (await _db.Itinerarios.Find(i => i.referencia == form.referencia && i._id != idActual).AnyAsync())
                ModelState.AddModelError(nameof(form.referencia), "Ya existe un itinerario con esa referencia.");

            // DP-09: un vuelo solo pertenece a un itinerario activo (un unico canal de venta)
            if (form.estado == EstadosItinerario.Activo)
            {
                var otros = await _db.Itinerarios
                    .Find(Builders<Itinerario>.Filter.Eq(i => i.estado, EstadosItinerario.Activo)
                        & Builders<Itinerario>.Filter.Ne(i => i._id, idActual)
                        & Builders<Itinerario>.Filter.ElemMatch(i => i.tramos, Builders<TramoItinerario>.Filter.In(t => t.vueloId, ids)))
                    .ToListAsync();
                foreach (var o in otros)
                    ModelState.AddModelError(nameof(form.tramos), $"Uno de los vuelos ya es parte del itinerario activo {o.referencia}.");
            }
            return vuelos;
        }

        // Vuelos que se pueden elegir: desde hoy, no cancelados, mas los tramos actuales del itinerario
        private async Task CargarVuelosAsync(Itinerario? actual)
        {
            var hoy = DateTime.SpecifyKind(_reloj.Ahora.Date, DateTimeKind.Utc);
            var vuelos = await _db.Vuelos
                .Find(Builders<Vuelo>.Filter.Gte(v => v.fechaOperacion, hoy) & Builders<Vuelo>.Filter.Ne(v => v.estado, EstadosVuelo.Cancelado))
                .ToListAsync();
            if (actual != null)
            {
                var faltan = actual.tramos.Select(t => t.vueloId).Where(id => vuelos.All(v => v._id != id)).ToList();
                vuelos.AddRange(await _db.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, faltan)).ToListAsync());
            }

            ViewBag.Vuelos = vuelos
                .OrderBy(v => v.fechaOperacion).ThenBy(v => v.frecuencia.horaSalida)
                .Select(v => new SelectListItem(v.FechaTexto + " · " + v.HorarioTexto + " · " + v.RutaTexto + (v.estado == EstadosVuelo.Cancelado ? " (cancelado)" : ""), v._id))
                .ToList();
        }
    }
}
