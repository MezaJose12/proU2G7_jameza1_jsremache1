using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Filters;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Services;

namespace MoldeMVC_Core.Controllers
{
    // Pantalla 19 - Administracion de aeronaves (MOD-03, RF-044). CRUD completo:
    // - Crear: toda aeronave nueva tiene la cabina de 7 asientos (RT-01, DP-11: 1D, 2D, 2I, 3D, 3I, 4D, 4I).
    // - Editar: matricula, fabricante, modelo y estado; los vuelos vendibles reciben la instantanea nueva.
    // - Eliminar: solo si ningun vuelo la usa (integridad referencial hecha en codigo).
    // Tambien se consulta su distribucion de asientos, sus proximos vuelos y se cambia su estado operativo.
    [Authorize(Policy = "SoloAdministrativos")]
    public class AeronavesController : Controller
    {
        private readonly AerolineaMongoContext _db;
        private readonly IRelojOperacion _reloj;
        private readonly IAuditoriaService _auditoria;
        private readonly SecuenciaService _secuencias;

        public AeronavesController(AerolineaMongoContext db, IRelojOperacion reloj, IAuditoriaService auditoria, SecuenciaService secuencias)
        {
            _db = db;
            _reloj = reloj;
            _auditoria = auditoria;
            _secuencias = secuencias;
        }

        // Cabina estandar (DP-11). Se usa si no hay otra aeronave de la cual copiarla.
        private static readonly AsientoAeronave[] CabinaEstandar =
        {
            new() { numeroAsiento = 1, codigo = "1D", fila = 1, lado = "D", ubicacion = "Fila 1, lado derecho, ventanilla (junto a la cabina de mando)" },
            new() { numeroAsiento = 2, codigo = "2D", fila = 2, lado = "D", ubicacion = "Fila 2, lado derecho, ventanilla" },
            new() { numeroAsiento = 3, codigo = "2I", fila = 2, lado = "I", ubicacion = "Fila 2, lado izquierdo, ventanilla (después de la puerta)" },
            new() { numeroAsiento = 4, codigo = "3D", fila = 3, lado = "D", ubicacion = "Fila 3, lado derecho, ventanilla" },
            new() { numeroAsiento = 5, codigo = "3I", fila = 3, lado = "I", ubicacion = "Fila 3, lado izquierdo, ventanilla" },
            new() { numeroAsiento = 6, codigo = "4D", fila = 4, lado = "D", ubicacion = "Fila 4, lado derecho, ventanilla (junto al baño)" },
            new() { numeroAsiento = 7, codigo = "4I", fila = 4, lado = "I", ubicacion = "Fila 4, lado izquierdo, ventanilla" }
        };

        public class AeronaveFila
        {
            public Aeronave Aeronave { get; set; } = default!;
            public List<Vuelo> ProximosVuelos { get; set; } = new();
        }

        [AutorizarPermiso("Aeronaves", "Ver")]
        public async Task<IActionResult> Index()
        {
            var aeronaves = await _db.Aeronaves.Find(Builders<Aeronave>.Filter.Empty).SortBy(a => a.matricula).ToListAsync();
            var hoy = DateTime.SpecifyKind(_reloj.Ahora.Date, DateTimeKind.Utc);
            var vuelos = await _db.Vuelos
                .Find(Builders<Vuelo>.Filter.Gte(v => v.fechaOperacion, hoy) & Builders<Vuelo>.Filter.Ne(v => v.aeronave, null)
                      & Builders<Vuelo>.Filter.Ne(v => v.estado, EstadosVuelo.Cancelado))
                .SortBy(v => v.fechaOperacion).ToListAsync();

            return View(aeronaves.Select(a => new AeronaveFila
            {
                Aeronave = a,
                ProximosVuelos = vuelos.Where(v => v.aeronave!.aeronaveId == a._id).Take(5).ToList()
            }).ToList());
        }

        [AutorizarPermiso("Aeronaves", "Ver")]
        public async Task<IActionResult> Details(string id)
        {
            if (!ObjectId.TryParse(id, out _)) return NotFound();
            var aeronave = await _db.Aeronaves.Find(a => a._id == id).FirstOrDefaultAsync();
            if (aeronave == null) return NotFound();

            // Mapa de la cabina sin ocupacion (configuracion fisica)
            ViewBag.Mapa = new TramoAsientos
            {
                Indice = 0,
                Vuelo = new Vuelo { ruta = new RutaVuelo { origen = new(), destino = new() }, frecuencia = new() },
                Asientos = aeronave.asientos.OrderBy(a => a.numeroAsiento).Select(a => new AsientoVuelo
                {
                    Numero = a.numeroAsiento, Codigo = a.codigo, Fila = a.fila, Lado = a.lado, Ubicacion = a.ubicacion
                }).ToList()
            };
            return View(aeronave);
        }

        // Cambia el estado operativo (DISPONIBLE / NO_DISPONIBLE)
        [HttpPost]
        [ValidateAntiForgeryToken]
        [AutorizarPermiso("Aeronaves", "Actualizar")]
        public async Task<IActionResult> CambiarEstado(string id, string estado)
        {
            if (!ObjectId.TryParse(id, out _)) return NotFound();
            if (estado != EstadosAeronave.Disponible && estado != EstadosAeronave.NoDisponible)
            {
                TempData["Error"] = "Seleccione un estado válido.";
                return RedirectToAction(nameof(Index));
            }

            var aeronave = await _db.Aeronaves.Find(a => a._id == id).FirstOrDefaultAsync();
            if (aeronave == null) return NotFound();

            if (estado == EstadosAeronave.NoDisponible)
            {
                // No se deja fuera de servicio una aeronave con vuelos futuros que ya tienen pasajeros
                if (await TieneVuelosFuturosConPasajerosAsync(id))
                {
                    TempData["Error"] = $"La aeronave {aeronave.matricula} tiene vuelos futuros con pasajeros. Reasigne esos vuelos antes de marcarla como no disponible.";
                    return RedirectToAction(nameof(Index));
                }
            }

            await _db.Aeronaves.UpdateOneAsync(a => a._id == id, Builders<Aeronave>.Update.Set(a => a.estado, estado));
            _auditoria.Registrar(User.Identity?.Name ?? "-", "CambiarEstadoAeronave", "aeronaves", id, estado);
            TempData["Ok"] = $"La aeronave {aeronave.matricula} quedó {(estado == EstadosAeronave.Disponible ? "disponible" : "no disponible")}.";
            return RedirectToAction(nameof(Index));
        }

        // ======================= CREAR =======================

        [AutorizarPermiso("Aeronaves", "Crear")]
        public IActionResult Create() => View(new AeronaveForm());

        [HttpPost]
        [ValidateAntiForgeryToken]
        [AutorizarPermiso("Aeronaves", "Crear")]
        public async Task<IActionResult> Create([Bind("matricula,fabricante,modelo,estado")] AeronaveForm form)
        {
            Normalizar(form);
            await ValidarAsync(form);
            if (!ModelState.IsValid) return View(form);

            // Misma cabina y mismo modelo (idSql) que la flota existente
            var plantilla = await _db.Aeronaves.Find(Builders<Aeronave>.Filter.Empty).SortBy(a => a.idSql).FirstOrDefaultAsync();
            var asientos = (plantilla?.asientos.Count == CapacidadMaxima ? plantilla.asientos : CabinaEstandar.ToList())
                .Select(a => new AsientoAeronave { numeroAsiento = a.numeroAsiento, codigo = a.codigo, fila = a.fila, lado = a.lado, ubicacion = a.ubicacion })
                .ToList();

            try
            {
                var id = await _secuencias.ConSiguienteAsync(Secuencias.Aeronave, async idSql =>
                {
                    var nueva = new Aeronave
                    {
                        _id = ObjectId.GenerateNewId().ToString(),
                        idSql = idSql,
                        matricula = form.matricula,
                        estado = form.estado,
                        modelo = new ModeloAeronave
                        {
                            idSql = plantilla?.modelo.idSql ?? 1,
                            fabricante = form.fabricante,
                            nombre = form.modelo,
                            capacidadAsientos = CapacidadMaxima
                        },
                        asientos = asientos
                    };
                    await _db.Aeronaves.InsertOneAsync(nueva);
                    return nueva._id;
                });
                _auditoria.Registrar(User.Identity?.Name ?? "-", "CrearAeronave", "aeronaves", id, form.matricula);
                TempData["Ok"] = $"Aeronave {form.matricula} creada con su cabina de {CapacidadMaxima} asientos.";
                return RedirectToAction(nameof(Index));
            }
            catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
            {
                ModelState.AddModelError(nameof(form.matricula), "Ya existe una aeronave con esa matrícula.");
                return View(form);
            }
        }

        // ======================= EDITAR =======================

        [AutorizarPermiso("Aeronaves", "Actualizar")]
        public async Task<IActionResult> Edit(string id)
        {
            if (!ObjectId.TryParse(id, out _)) return NotFound();
            var a = await _db.Aeronaves.Find(x => x._id == id).FirstOrDefaultAsync();
            if (a == null) return NotFound();
            return View(new AeronaveForm { _id = a._id, matricula = a.matricula, fabricante = a.modelo.fabricante, modelo = a.modelo.nombre, estado = a.estado });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [AutorizarPermiso("Aeronaves", "Actualizar")]
        public async Task<IActionResult> Edit(string id, [Bind("_id,matricula,fabricante,modelo,estado")] AeronaveForm form)
        {
            if (!ObjectId.TryParse(id, out _) || id != form._id) return NotFound();
            var original = await _db.Aeronaves.Find(x => x._id == id).FirstOrDefaultAsync();
            if (original == null) return NotFound();

            Normalizar(form);
            await ValidarAsync(form);
            if (ModelState.IsValid && form.estado == EstadosAeronave.NoDisponible && original.estado != EstadosAeronave.NoDisponible
                && await TieneVuelosFuturosConPasajerosAsync(id))
            {
                ModelState.AddModelError(nameof(form.estado), "La aeronave tiene vuelos futuros con pasajeros. Reasigne esos vuelos antes de marcarla como no disponible.");
            }
            if (!ModelState.IsValid) return View(form);

            try
            {
                await _db.Aeronaves.UpdateOneAsync(x => x._id == id, Builders<Aeronave>.Update
                    .Set(x => x.matricula, form.matricula)
                    .Set(x => x.modelo.fabricante, form.fabricante)
                    .Set(x => x.modelo.nombre, form.modelo)
                    .Set(x => x.estado, form.estado));
            }
            catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
            {
                ModelState.AddModelError(nameof(form.matricula), "Ya existe una aeronave con esa matrícula.");
                return View(form);
            }

            // Instantanea de los vuelos que aun no se realizan (C-09); los realizados conservan la suya
            await _db.Vuelos.UpdateManyAsync(
                Builders<Vuelo>.Filter.Eq(v => v.aeronave!.aeronaveId, id) & Builders<Vuelo>.Filter.In(v => v.estado, EstadosVuelo.Vendibles),
                Builders<Vuelo>.Update
                    .Set(v => v.aeronave!.matricula, form.matricula)
                    .Set(v => v.aeronave!.fabricante, form.fabricante)
                    .Set(v => v.aeronave!.modelo, form.modelo));

            _auditoria.Registrar(User.Identity?.Name ?? "-", "EditarAeronave", "aeronaves", id, form.matricula + " " + form.estado);
            TempData["Ok"] = $"Aeronave {form.matricula} actualizada.";
            return RedirectToAction(nameof(Index));
        }

        // ======================= ELIMINAR =======================

        [AutorizarPermiso("Aeronaves", "Eliminar")]
        public async Task<IActionResult> Delete(string id)
        {
            if (!ObjectId.TryParse(id, out _)) return NotFound();
            var a = await _db.Aeronaves.Find(x => x._id == id).FirstOrDefaultAsync();
            if (a == null) return NotFound();
            ViewBag.Vuelos = await _db.Vuelos.CountDocumentsAsync(Builders<Vuelo>.Filter.Eq(v => v.aeronave!.aeronaveId, id));
            return View(a);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [AutorizarPermiso("Aeronaves", "Eliminar")]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            if (!ObjectId.TryParse(id, out _)) return NotFound();
            var a = await _db.Aeronaves.Find(x => x._id == id).FirstOrDefaultAsync();
            if (a == null) return NotFound();

            // Integridad referencial: los vuelos (incluso los realizados) guardan esta aeronave
            var vuelos = await _db.Vuelos.CountDocumentsAsync(Builders<Vuelo>.Filter.Eq(v => v.aeronave!.aeronaveId, id));
            if (vuelos > 0)
            {
                TempData["Error"] = $"No se puede eliminar {a.matricula}: tiene {vuelos} vuelo(s) asignado(s). Puede marcarla como no disponible.";
                return RedirectToAction(nameof(Index));
            }

            await _db.Aeronaves.DeleteOneAsync(x => x._id == id);
            _auditoria.Registrar(User.Identity?.Name ?? "-", "EliminarAeronave", "aeronaves", id, a.matricula);
            TempData["Ok"] = $"Aeronave {a.matricula} eliminada.";
            return RedirectToAction(nameof(Index));
        }

        // ======================= APOYO =======================

        private const int CapacidadMaxima = 7; // RT-01

        private async Task<bool> TieneVuelosFuturosConPasajerosAsync(string aeronaveId)
        {
            var hoy = DateTime.SpecifyKind(_reloj.Ahora.Date, DateTimeKind.Utc);
            var vuelosFuturos = await _db.Vuelos
                .Find(Builders<Vuelo>.Filter.Eq(v => v.aeronave!.aeronaveId, aeronaveId) & Builders<Vuelo>.Filter.Gte(v => v.fechaOperacion, hoy)
                      & Builders<Vuelo>.Filter.In(v => v.estado, EstadosVuelo.Vendibles))
                .Project(v => v._id).ToListAsync();
            return await _db.Asignaciones
                .Find(Builders<Asignacion>.Filter.In(a => a.vueloId, vuelosFuturos) & Builders<Asignacion>.Filter.In(a => a.estado, EstadosAsignacion.Ocupan))
                .AnyAsync();
        }

        private static void Normalizar(AeronaveForm f)
        {
            f.matricula = (f.matricula ?? "").Trim().ToUpperInvariant();
            f.fabricante = (f.fabricante ?? "").Trim();
            f.modelo = (f.modelo ?? "").Trim();
        }

        private async Task ValidarAsync(AeronaveForm f)
        {
            if (f.estado != EstadosAeronave.Disponible && f.estado != EstadosAeronave.NoDisponible)
                ModelState.AddModelError(nameof(f.estado), "Seleccione un estado válido.");
            if (!ModelState.IsValid) return;
            if (await _db.Aeronaves.Find(a => a.matricula == f.matricula && a._id != f._id).AnyAsync())
                ModelState.AddModelError(nameof(f.matricula), "Ya existe una aeronave con esa matrícula.");
        }
    }
}
