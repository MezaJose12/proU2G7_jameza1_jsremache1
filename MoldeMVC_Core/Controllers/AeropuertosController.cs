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
    // CRUD de aeropuertos (coleccion "aeropuertos"). DP-01: codigo IATA unico (indice existente).
    // Editar un aeropuerto actualiza la copia embebida en "rutas" y en los vuelos aun no realizados;
    // los vuelos COMPLETADO o CANCELADO conservan su instantanea (C-09).
    [Authorize(Policy = "SoloAdministrativos")]
    public class AeropuertosController : Controller
    {
        private readonly AerolineaMongoContext _db;
        private readonly SecuenciaService _secuencias;
        private readonly IAuditoriaService _auditoria;

        public AeropuertosController(AerolineaMongoContext db, SecuenciaService secuencias, IAuditoriaService auditoria)
        {
            _db = db;
            _secuencias = secuencias;
            _auditoria = auditoria;
        }

        [AutorizarPermiso("Aeropuertos", "Ver")]
        public async Task<IActionResult> Index()
        {
            var aeropuertos = await _db.Aeropuertos.Find(Builders<Aeropuerto>.Filter.Empty).SortBy(a => a.codigoIATA).ToListAsync();
            return View(aeropuertos);
        }

        [AutorizarPermiso("Aeropuertos", "Crear")]
        public IActionResult Create() => View(new AeropuertoForm());

        [HttpPost, ValidateAntiForgeryToken]
        [AutorizarPermiso("Aeropuertos", "Crear")]
        public async Task<IActionResult> Create([Bind("codigoIATA,nombre,localidad,activo")] AeropuertoForm form)
        {
            Normalizar(form);
            await ValidarAsync(form);
            if (!ModelState.IsValid) return View(form);

            try
            {
                var id = await _secuencias.ConSiguienteAsync(Secuencias.Aeropuerto, async idSql =>
                {
                    var nuevo = new Aeropuerto
                    {
                        _id = ObjectId.GenerateNewId().ToString(),
                        idSql = idSql,
                        codigoIATA = form.codigoIATA,
                        nombre = form.nombre,
                        localidad = form.localidad,
                        activo = form.activo
                    };
                    await _db.Aeropuertos.InsertOneAsync(nuevo);
                    return nuevo._id;
                });
                _auditoria.Registrar(Usuario, "CrearAeropuerto", "aeropuertos", id, form.codigoIATA);
                TempData["Ok"] = $"Aeropuerto {form.codigoIATA} creado.";
                return RedirectToAction(nameof(Index));
            }
            catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
            {
                ModelState.AddModelError(nameof(form.codigoIATA), "Ya existe un aeropuerto con ese código IATA.");
                return View(form);
            }
        }

        [AutorizarPermiso("Aeropuertos", "Actualizar")]
        public async Task<IActionResult> Edit(string id)
        {
            var a = await BuscarAsync(id);
            if (a == null) return NotFound();
            return View(new AeropuertoForm { _id = a._id, codigoIATA = a.codigoIATA, nombre = a.nombre, localidad = a.localidad, activo = a.activo });
        }

        [HttpPost, ValidateAntiForgeryToken]
        [AutorizarPermiso("Aeropuertos", "Actualizar")]
        public async Task<IActionResult> Edit(string id, [Bind("_id,codigoIATA,nombre,localidad,activo")] AeropuertoForm form)
        {
            if (id != form._id) return NotFound();
            var original = await BuscarAsync(id);
            if (original == null) return NotFound();

            Normalizar(form);
            await ValidarAsync(form);
            if (!ModelState.IsValid) return View(form);

            try
            {
                await _db.Aeropuertos.UpdateOneAsync(a => a._id == id, Builders<Aeropuerto>.Update
                    .Set(a => a.codigoIATA, form.codigoIATA)
                    .Set(a => a.nombre, form.nombre)
                    .Set(a => a.localidad, form.localidad)
                    .Set(a => a.activo, form.activo));
            }
            catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
            {
                ModelState.AddModelError(nameof(form.codigoIATA), "Ya existe un aeropuerto con ese código IATA.");
                return View(form);
            }

            // Copias embebidas: rutas y vuelos que aun no se realizan
            var resumen = new AeropuertoResumen { aeropuertoId = id, codigoIATA = form.codigoIATA, nombre = form.nombre, localidad = form.localidad };
            await _db.Rutas.UpdateManyAsync(r => r.origen.aeropuertoId == id, Builders<Ruta>.Update.Set(r => r.origen, resumen));
            await _db.Rutas.UpdateManyAsync(r => r.destino.aeropuertoId == id, Builders<Ruta>.Update.Set(r => r.destino, resumen));
            var vigentes = Builders<Vuelo>.Filter.In(v => v.estado, EstadosVuelo.Vendibles);
            await _db.Vuelos.UpdateManyAsync(vigentes & Builders<Vuelo>.Filter.Eq(v => v.ruta.origen.aeropuertoId, id), Builders<Vuelo>.Update.Set(v => v.ruta.origen, resumen));
            await _db.Vuelos.UpdateManyAsync(vigentes & Builders<Vuelo>.Filter.Eq(v => v.ruta.destino.aeropuertoId, id), Builders<Vuelo>.Update.Set(v => v.ruta.destino, resumen));

            _auditoria.Registrar(Usuario, "EditarAeropuerto", "aeropuertos", id, form.codigoIATA);
            TempData["Ok"] = $"Aeropuerto {form.codigoIATA} actualizado.";
            return RedirectToAction(nameof(Index));
        }

        [AutorizarPermiso("Aeropuertos", "Eliminar")]
        public async Task<IActionResult> Delete(string id)
        {
            var a = await BuscarAsync(id);
            if (a == null) return NotFound();
            ViewBag.Rutas = await RutasQueLoUsanAsync(id);
            return View(a);
        }

        [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
        [AutorizarPermiso("Aeropuertos", "Eliminar")]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            var a = await BuscarAsync(id);
            if (a == null) return NotFound();

            // Integridad referencial (Mongo no tiene claves foraneas): no se borra si una ruta lo usa
            var rutas = await RutasQueLoUsanAsync(id);
            if (rutas > 0)
            {
                TempData["Error"] = $"No se puede eliminar {a.codigoIATA}: lo usan {rutas} ruta(s). Puede marcarlo como inactivo.";
                return RedirectToAction(nameof(Index));
            }

            await _db.Aeropuertos.DeleteOneAsync(x => x._id == id);
            _auditoria.Registrar(Usuario, "EliminarAeropuerto", "aeropuertos", id, a.codigoIATA);
            TempData["Ok"] = $"Aeropuerto {a.codigoIATA} eliminado.";
            return RedirectToAction(nameof(Index));
        }

        // ======================= APOYO =======================

        private string Usuario => User.Identity?.Name ?? "-";

        private async Task<Aeropuerto?> BuscarAsync(string id) =>
            string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _) ? null
                : await _db.Aeropuertos.Find(a => a._id == id).FirstOrDefaultAsync();

        private async Task<long> RutasQueLoUsanAsync(string id) =>
            await _db.Rutas.CountDocumentsAsync(r => r.origen.aeropuertoId == id || r.destino.aeropuertoId == id);

        private static void Normalizar(AeropuertoForm f)
        {
            f.codigoIATA = (f.codigoIATA ?? "").Trim().ToUpperInvariant();
            f.nombre = (f.nombre ?? "").Trim();
            f.localidad = (f.localidad ?? "").Trim();
        }

        private async Task ValidarAsync(AeropuertoForm f)
        {
            if (!ModelState.IsValid) return;
            var repetido = await _db.Aeropuertos.Find(a => a.codigoIATA == f.codigoIATA && a._id != f._id).AnyAsync();
            if (repetido) ModelState.AddModelError(nameof(f.codigoIATA), "Ya existe un aeropuerto con ese código IATA.");
        }
    }
}
