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
    // CRUD de rutas (coleccion "rutas") y de sus frecuencias embebidas (rutas.frecuencias[]).
    // DP-04: tarifa en USD guardada como entero. La fuente de verdad es la ruta; los vuelos
    // vendibles reciben la tarifa nueva en su instantanea, los ya realizados no cambian.
    [Authorize(Policy = "SoloAdministrativos")]
    public class RutasController : Controller
    {
        private readonly AerolineaMongoContext _db;
        private readonly SecuenciaService _secuencias;
        private readonly IAuditoriaService _auditoria;

        public RutasController(AerolineaMongoContext db, SecuenciaService secuencias, IAuditoriaService auditoria)
        {
            _db = db;
            _secuencias = secuencias;
            _auditoria = auditoria;
        }

        // ======================= LISTAR Y DETALLE =======================

        [AutorizarPermiso("Rutas", "Ver")]
        public async Task<IActionResult> Index()
        {
            var rutas = await _db.Rutas.Find(Builders<Ruta>.Filter.Empty).SortBy(r => r.idSql).ToListAsync();
            return View(rutas);
        }

        [AutorizarPermiso("Rutas", "Ver")]
        public async Task<IActionResult> Details(string id)
        {
            var ruta = await BuscarAsync(id);
            if (ruta == null) return NotFound();
            ViewBag.Frecuencia = new FrecuenciaForm { rutaId = id };
            ViewBag.Dias = DiasSelect(null);
            return View(ruta);
        }

        // ======================= CREAR =======================

        [AutorizarPermiso("Rutas", "Crear")]
        public async Task<IActionResult> Create()
        {
            await CargarAeropuertosAsync();
            return View(new RutaForm());
        }

        [HttpPost, ValidateAntiForgeryToken]
        [AutorizarPermiso("Rutas", "Crear")]
        public async Task<IActionResult> Create([Bind("origenId,destinoId,tarifaReferencial,activa")] RutaForm form)
        {
            var (origen, destino) = await ValidarAsync(form);
            if (!ModelState.IsValid)
            {
                await CargarAeropuertosAsync();
                return View(form);
            }

            var id = await _secuencias.ConSiguienteAsync(Secuencias.Ruta, async idSql =>
            {
                var nueva = new Ruta
                {
                    _id = ObjectId.GenerateNewId().ToString(),
                    idSql = idSql,
                    origen = Resumen(origen!),
                    destino = Resumen(destino!),
                    tarifaReferencial = form.tarifaReferencial!.Value,
                    activa = form.activa,
                    frecuencias = new()
                };
                await _db.Rutas.InsertOneAsync(nueva);
                return nueva._id;
            });

            _auditoria.Registrar(Usuario, "CrearRuta", "rutas", id, origen!.codigoIATA + "-" + destino!.codigoIATA);
            TempData["Ok"] = $"Ruta {origen.codigoIATA} → {destino.codigoIATA} creada. Agregue sus frecuencias.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // ======================= EDITAR =======================

        [AutorizarPermiso("Rutas", "Actualizar")]
        public async Task<IActionResult> Edit(string id)
        {
            var r = await BuscarAsync(id);
            if (r == null) return NotFound();
            await CargarAeropuertosAsync();
            ViewBag.TieneVuelos = await TieneVuelosAsync(id);
            return View(new RutaForm
            {
                _id = r._id,
                origenId = r.origen.aeropuertoId,
                destinoId = r.destino.aeropuertoId,
                tarifaReferencial = (int)r.tarifaReferencial,
                activa = r.activa
            });
        }

        [HttpPost, ValidateAntiForgeryToken]
        [AutorizarPermiso("Rutas", "Actualizar")]
        public async Task<IActionResult> Edit(string id, [Bind("_id,origenId,destinoId,tarifaReferencial,activa")] RutaForm form)
        {
            if (id != form._id) return NotFound();
            var original = await BuscarAsync(id);
            if (original == null) return NotFound();

            var tieneVuelos = await TieneVuelosAsync(id);
            // Con vuelos programados, el origen y el destino no cambian (los vuelos guardan esa ruta)
            if (tieneVuelos && (form.origenId != original.origen.aeropuertoId || form.destinoId != original.destino.aeropuertoId))
                ModelState.AddModelError("", "La ruta ya tiene vuelos: no se puede cambiar el origen ni el destino. Cree una ruta nueva.");

            var (origen, destino) = await ValidarAsync(form);
            if (!ModelState.IsValid)
            {
                await CargarAeropuertosAsync();
                ViewBag.TieneVuelos = tieneVuelos;
                return View(form);
            }

            await _db.Rutas.UpdateOneAsync(r => r._id == id, Builders<Ruta>.Update
                .Set(r => r.origen, Resumen(origen!))
                .Set(r => r.destino, Resumen(destino!))
                .Set(r => r.tarifaReferencial, form.tarifaReferencial!.Value)
                .Set(r => r.activa, form.activa));

            // Los vuelos vendibles muestran la tarifa vigente; los realizados conservan la suya
            await _db.Vuelos.UpdateManyAsync(
                Builders<Vuelo>.Filter.Eq(v => v.ruta.rutaId, id) & Builders<Vuelo>.Filter.In(v => v.estado, EstadosVuelo.Vendibles),
                Builders<Vuelo>.Update.Set(v => v.ruta.tarifaReferencial, form.tarifaReferencial!.Value));

            _auditoria.Registrar(Usuario, "EditarRuta", "rutas", id, $"tarifa={form.tarifaReferencial} activa={form.activa}");
            TempData["Ok"] = "Ruta actualizada.";
            return RedirectToAction(nameof(Index));
        }

        // ======================= ELIMINAR =======================

        [AutorizarPermiso("Rutas", "Eliminar")]
        public async Task<IActionResult> Delete(string id)
        {
            var r = await BuscarAsync(id);
            if (r == null) return NotFound();
            ViewBag.TieneVuelos = await TieneVuelosAsync(id);
            return View(r);
        }

        [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
        [AutorizarPermiso("Rutas", "Eliminar")]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            var r = await BuscarAsync(id);
            if (r == null) return NotFound();
            if (await TieneVuelosAsync(id))
            {
                TempData["Error"] = $"No se puede eliminar la ruta {r.RutaTexto}: tiene vuelos. Puede marcarla como inactiva.";
                return RedirectToAction(nameof(Index));
            }

            await _db.Rutas.DeleteOneAsync(x => x._id == id);
            _auditoria.Registrar(Usuario, "EliminarRuta", "rutas", id, r.RutaTexto);
            TempData["Ok"] = $"Ruta {r.RutaTexto} eliminada.";
            return RedirectToAction(nameof(Index));
        }

        // ======================= FRECUENCIAS (embebidas) =======================

        [HttpPost, ValidateAntiForgeryToken]
        [AutorizarPermiso("Rutas", "Actualizar")]
        public async Task<IActionResult> AgregarFrecuencia([Bind("rutaId,diaSemana,horaSalida,horaLlegada")] FrecuenciaForm form)
        {
            var ruta = await BuscarAsync(form.rutaId);
            if (ruta == null) return NotFound();

            if (ModelState.IsValid)
            {
                if (form.horaLlegada <= form.horaSalida)
                    ModelState.AddModelError(nameof(form.horaLlegada), "La llegada debe ser posterior a la salida (mismo día).");
                var salida = Hora(form.horaSalida!.Value);
                if (ruta.frecuencias.Any(f => f.diaSemana == form.diaSemana && f.horaSalida == salida))
                    ModelState.AddModelError(nameof(form.horaSalida), "La ruta ya tiene una frecuencia ese día a esa hora.");
            }

            if (!ModelState.IsValid)
            {
                ViewBag.Frecuencia = form;
                ViewBag.Dias = DiasSelect(form.diaSemana);
                return View(nameof(Details), ruta);
            }

            await _secuencias.ConSiguienteAsync(Secuencias.Frecuencia, async idSql =>
            {
                var nueva = new FrecuenciaRuta
                {
                    idSql = idSql,
                    diaSemana = form.diaSemana!.Value,
                    horaSalida = Hora(form.horaSalida!.Value),
                    horaLlegada = Hora(form.horaLlegada!.Value),
                    activa = true
                };
                await _db.Rutas.UpdateOneAsync(r => r._id == ruta._id, Builders<Ruta>.Update.Push(r => r.frecuencias, nueva));
                return idSql;
            });

            _auditoria.Registrar(Usuario, "AgregarFrecuencia", "rutas", ruta._id, $"{VueloService.Dias[form.diaSemana!.Value]} {Hora(form.horaSalida!.Value)}");
            TempData["Ok"] = "Frecuencia agregada. Ya puede programar vuelos con ella.";
            return RedirectToAction(nameof(Details), new { id = ruta._id });
        }

        // Activa o desactiva una frecuencia (una frecuencia inactiva no genera vuelos nuevos)
        [HttpPost, ValidateAntiForgeryToken]
        [AutorizarPermiso("Rutas", "Actualizar")]
        public async Task<IActionResult> CambiarFrecuencia(string id, int frecuenciaIdSql)
        {
            var ruta = await BuscarAsync(id);
            var f = ruta?.frecuencias.FirstOrDefault(x => x.idSql == frecuenciaIdSql);
            if (ruta == null || f == null) return NotFound();

            var filtro = Builders<Ruta>.Filter.Eq(r => r._id, id)
                & Builders<Ruta>.Filter.ElemMatch(r => r.frecuencias, x => x.idSql == frecuenciaIdSql);
            await _db.Rutas.UpdateOneAsync(filtro, Builders<Ruta>.Update.Set("frecuencias.$.activa", !f.activa));

            _auditoria.Registrar(Usuario, "CambiarFrecuencia", "rutas", id, $"frecuencia={frecuenciaIdSql} activa={!f.activa}");
            TempData["Ok"] = f.activa ? "Frecuencia desactivada." : "Frecuencia activada.";
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost, ValidateAntiForgeryToken]
        [AutorizarPermiso("Rutas", "Eliminar")]
        public async Task<IActionResult> EliminarFrecuencia(string id, int frecuenciaIdSql)
        {
            var ruta = await BuscarAsync(id);
            if (ruta == null || ruta.frecuencias.All(x => x.idSql != frecuenciaIdSql)) return NotFound();

            var usada = await _db.Vuelos.Find(v => v.frecuencia.idSql == frecuenciaIdSql).AnyAsync();
            if (usada)
            {
                TempData["Error"] = "No se puede eliminar la frecuencia: tiene vuelos programados. Puede desactivarla.";
                return RedirectToAction(nameof(Details), new { id });
            }

            await _db.Rutas.UpdateOneAsync(r => r._id == id,
                Builders<Ruta>.Update.PullFilter(r => r.frecuencias, x => x.idSql == frecuenciaIdSql));
            _auditoria.Registrar(Usuario, "EliminarFrecuencia", "rutas", id, $"frecuencia={frecuenciaIdSql}");
            TempData["Ok"] = "Frecuencia eliminada.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // ======================= APOYO =======================

        private string Usuario => User.Identity?.Name ?? "-";

        private async Task<Ruta?> BuscarAsync(string id) =>
            string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _) ? null
                : await _db.Rutas.Find(r => r._id == id).FirstOrDefaultAsync();

        private async Task<bool> TieneVuelosAsync(string rutaId) =>
            await _db.Vuelos.Find(v => v.ruta.rutaId == rutaId).AnyAsync();

        private async Task<(Aeropuerto? Origen, Aeropuerto? Destino)> ValidarAsync(RutaForm form)
        {
            if (!ModelState.IsValid) return (null, null);

            var origen = ObjectId.TryParse(form.origenId, out _) ? await _db.Aeropuertos.Find(a => a._id == form.origenId).FirstOrDefaultAsync() : null;
            var destino = ObjectId.TryParse(form.destinoId, out _) ? await _db.Aeropuertos.Find(a => a._id == form.destinoId).FirstOrDefaultAsync() : null;
            if (origen == null) ModelState.AddModelError(nameof(form.origenId), "Seleccione un aeropuerto de origen válido.");
            if (destino == null) ModelState.AddModelError(nameof(form.destinoId), "Seleccione un aeropuerto de destino válido.");
            if (origen == null || destino == null) return (origen, destino);

            if (origen._id == destino._id)
                ModelState.AddModelError(nameof(form.destinoId), "El destino debe ser distinto del origen.");

            var repetida = await _db.Rutas.Find(r => r.origen.aeropuertoId == origen._id && r.destino.aeropuertoId == destino._id && r._id != form._id).AnyAsync();
            if (repetida)
                ModelState.AddModelError("", $"Ya existe la ruta {origen.codigoIATA} → {destino.codigoIATA}.");

            return (origen, destino);
        }

        private async Task CargarAeropuertosAsync()
        {
            var aeropuertos = await _db.Aeropuertos.Find(Builders<Aeropuerto>.Filter.Empty).SortBy(a => a.codigoIATA).ToListAsync();
            ViewBag.Aeropuertos = aeropuertos
                .Select(a => new SelectListItem(a.codigoIATA + " · " + a.localidad + (a.activo ? "" : " (inactivo)"), a._id))
                .ToList();
        }

        private static List<SelectListItem> DiasSelect(int? seleccionado) =>
            Enumerable.Range(1, 7)
                .Select(d => new SelectListItem(VueloService.Dias[d], d.ToString(), d == seleccionado))
                .ToList();

        private static AeropuertoResumen Resumen(Aeropuerto a) =>
            new() { aeropuertoId = a._id, codigoIATA = a.codigoIATA, nombre = a.nombre, localidad = a.localidad };

        // Mismo formato que la BD: "HH:mm:ss"
        private static string Hora(TimeSpan t) => t.ToString(@"hh\:mm\:ss");
    }
}
