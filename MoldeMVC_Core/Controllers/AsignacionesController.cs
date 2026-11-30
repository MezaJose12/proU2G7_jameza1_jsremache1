using System.Globalization;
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
    // Pantalla 19 - Asignaciones de asientos (coleccion "asignaciones": reserva + pasajero + vuelo + asiento).
    // Las asignaciones NUEVAS nacen solo del proceso de reserva (pantallas 8 a 10), que valida tarifa,
    // capacidad e itinerarios. Aqui el personal las consulta, cambia el asiento de una asignacion vigente
    // (con el mismo candado por vuelo que usan las reservas, RF-050) y elimina las que ya no ocupan asiento.
    [Authorize(Policy = "SoloAdministrativos")]
    public class AsignacionesController : Controller
    {
        private readonly AerolineaMongoContext _db;
        private readonly CandadoVueloService _candados;
        private readonly IAuditoriaService _auditoria;

        public AsignacionesController(AerolineaMongoContext db, CandadoVueloService candados, IAuditoriaService auditoria)
        {
            _db = db;
            _candados = candados;
            _auditoria = auditoria;
        }

        public class AsignacionFila
        {
            public Asignacion Asignacion { get; set; } = default!;
            public Reserva? Reserva { get; set; }
            public Pasajero? Pasajero { get; set; }
            public Vuelo? Vuelo { get; set; }
            public string AsientoTexto { get; set; } = "";

            public string ReservaTexto => Reserva?.CodigoTexto ?? "—";
            public string PasajeroTexto => Pasajero?.NombreCompleto ?? "—";
            public string VueloTexto => Vuelo == null ? "—" : Vuelo.FechaTexto + " · " + Vuelo.HorarioTexto + " · " + Vuelo.RutaTexto;
            public string ImporteTexto => "$ " + Asignacion.importeTramo.ToString("N2", CultureInfo.InvariantCulture);
            public bool Ocupa => EstadosAsignacion.Ocupan.Contains(Asignacion.estado);
            public bool PuedeCambiarAsiento => Ocupa && Asignacion.checkIn == null && Vuelo != null && EstadosVuelo.Vendibles.Contains(Vuelo.estado);
            public bool PuedeEliminar => !Ocupa && Asignacion.checkIn == null;
        }

        // ======================= LISTAR Y DETALLE =======================

        [AutorizarPermiso("Asignaciones", "Ver")]
        public async Task<IActionResult> Index(string? estado, string? reserva)
        {
            var filtro = Builders<Asignacion>.Filter.Empty;
            if (!string.IsNullOrEmpty(estado))
                filtro &= Builders<Asignacion>.Filter.Eq(a => a.estado, estado);

            if (!string.IsNullOrWhiteSpace(reserva))
            {
                var codigo = reserva.Trim().ToUpperInvariant();
                var ids = await _db.Reservas.Find(r => r.codigoReserva == codigo).Project(r => r._id).ToListAsync();
                filtro &= Builders<Asignacion>.Filter.In(a => a.reservaId, ids);
            }

            var asignaciones = await _db.Asignaciones.Find(filtro).SortByDescending(a => a.fechaAsignacion).Limit(300).ToListAsync();
            ViewBag.Estado = estado;
            ViewBag.Reserva = reserva;
            ViewBag.Estados = EstadosAsignacionLista();
            return View(await FilasAsync(asignaciones));
        }

        [AutorizarPermiso("Asignaciones", "Ver")]
        public async Task<IActionResult> Details(string id)
        {
            var a = await BuscarAsync(id);
            if (a == null) return NotFound();
            return View((await FilasAsync(new List<Asignacion> { a }))[0]);
        }

        // Crear: las asignaciones se crean en el proceso de reserva (pantallas 8 a 10)
        [AutorizarPermiso("Asignaciones", "Crear")]
        public IActionResult Create()
        {
            TempData["Aviso"] = "Las asignaciones de asiento se crean al reservar: busque el vuelo, elija los asientos y registre a los pasajeros.";
            return RedirectToAction("Buscar", "Reservas");
        }

        // ======================= EDITAR (cambio de asiento) =======================

        [AutorizarPermiso("Asignaciones", "Actualizar")]
        public async Task<IActionResult> Edit(string id)
        {
            var a = await BuscarAsync(id);
            if (a == null) return NotFound();
            var fila = (await FilasAsync(new List<Asignacion> { a }))[0];
            if (!fila.PuedeCambiarAsiento)
            {
                TempData["Error"] = "Solo se cambia el asiento de una asignación vigente, sin check-in y en un vuelo que aún no se realiza.";
                return RedirectToAction(nameof(Details), new { id });
            }

            await CargarAsientosAsync(fila);
            return View(new AsignacionForm { _id = a._id, numeroAsiento = a.numeroAsiento });
        }

        [HttpPost, ValidateAntiForgeryToken]
        [AutorizarPermiso("Asignaciones", "Actualizar")]
        public async Task<IActionResult> Edit(string id, [Bind("_id,numeroAsiento")] AsignacionForm form)
        {
            if (id != form._id) return NotFound();
            var a = await BuscarAsync(id);
            if (a == null) return NotFound();

            if (ModelState.IsValid)
            {
                // Mismo candado que el proceso de reserva: nadie toma asientos de este vuelo mientras se valida
                await using (await _candados.TomarAsync(new[] { a.vueloId }))
                {
                    a = await BuscarAsync(id);
                    var fila = (await FilasAsync(new List<Asignacion> { a! }))[0];
                    var error = await ValidarCambioAsync(fila, form.numeroAsiento!.Value);
                    if (error == null)
                    {
                        var r = await _db.Asignaciones.UpdateOneAsync(
                            x => x._id == id && x.checkIn == null && EstadosAsignacion.Ocupan.Contains(x.estado),
                            Builders<Asignacion>.Update.Set(x => x.numeroAsiento, form.numeroAsiento!.Value));
                        if (r.ModifiedCount == 1 || a!.numeroAsiento == form.numeroAsiento)
                        {
                            _auditoria.Registrar(Usuario, "CambiarAsiento", "asignaciones", id, $"{a!.numeroAsiento} -> {form.numeroAsiento}");
                            TempData["Ok"] = "Asiento actualizado.";
                            return RedirectToAction(nameof(Details), new { id });
                        }
                        error = "La asignación cambió mientras se editaba. Vuelva a intentarlo.";
                    }
                    ModelState.AddModelError(nameof(form.numeroAsiento), error);
                }
            }

            var filaVista = (await FilasAsync(new List<Asignacion> { a! }))[0];
            await CargarAsientosAsync(filaVista);
            return View(form);
        }

        // ======================= ELIMINAR =======================

        [AutorizarPermiso("Asignaciones", "Eliminar")]
        public async Task<IActionResult> Delete(string id)
        {
            var a = await BuscarAsync(id);
            if (a == null) return NotFound();
            return View((await FilasAsync(new List<Asignacion> { a }))[0]);
        }

        [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
        [AutorizarPermiso("Asignaciones", "Eliminar")]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            var a = await BuscarAsync(id);
            if (a == null) return NotFound();

            // Solo las que ya no ocupan asiento (CANCELADA, LIBERADA) y sin check-in; filtro atomico
            var r = await _db.Asignaciones.DeleteOneAsync(x => x._id == id && x.checkIn == null && !EstadosAsignacion.Ocupan.Contains(x.estado));
            if (r.DeletedCount == 0)
            {
                TempData["Error"] = "Solo se eliminan asignaciones canceladas o liberadas y sin check-in. Para liberar un asiento vigente, cancele la reserva.";
                return RedirectToAction(nameof(Details), new { id });
            }

            _auditoria.Registrar(Usuario, "EliminarAsignacion", "asignaciones", id, a.estado);
            TempData["Ok"] = "Asignación eliminada.";
            return RedirectToAction(nameof(Index));
        }

        // ======================= APOYO =======================

        private string Usuario => User.Identity?.Name ?? "-";

        private async Task<Asignacion?> BuscarAsync(string id) =>
            string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _) ? null
                : await _db.Asignaciones.Find(a => a._id == id).FirstOrDefaultAsync();

        // Une cada asignacion con su reserva, pasajero, vuelo y codigo de asiento (consultas en lote)
        private async Task<List<AsignacionFila>> FilasAsync(List<Asignacion> asignaciones)
        {
            var reservas = (await _db.Reservas.Find(Builders<Reserva>.Filter.In(r => r._id, asignaciones.Select(a => a.reservaId).Distinct())).ToListAsync()).ToDictionary(r => r._id);
            var pasajeros = (await _db.Pasajeros.Find(Builders<Pasajero>.Filter.In(p => p._id, asignaciones.Select(a => a.pasajeroId).Distinct())).ToListAsync()).ToDictionary(p => p._id);
            var vuelos = (await _db.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, asignaciones.Select(a => a.vueloId).Distinct())).ToListAsync()).ToDictionary(v => v._id);
            var aeronaves = (await _db.Aeronaves.Find(Builders<Aeronave>.Filter.Empty).ToListAsync()).ToDictionary(a => a._id);

            return asignaciones.Select(a =>
            {
                vuelos.TryGetValue(a.vueloId, out var vuelo);
                Aeronave? aeronave = null;
                if (vuelo?.aeronave != null) aeronaves.TryGetValue(vuelo.aeronave.aeronaveId, out aeronave);
                var codigo = aeronave?.asientos.FirstOrDefault(s => s.numeroAsiento == a.numeroAsiento)?.codigo;
                return new AsignacionFila
                {
                    Asignacion = a,
                    Reserva = reservas.GetValueOrDefault(a.reservaId),
                    Pasajero = pasajeros.GetValueOrDefault(a.pasajeroId),
                    Vuelo = vuelo,
                    AsientoTexto = codigo == null ? "N.º " + a.numeroAsiento : codigo + " (n.º " + a.numeroAsiento + ")"
                };
            }).ToList();
        }

        // Asientos del avion: los ocupados por otras asignaciones se muestran deshabilitados
        private async Task CargarAsientosAsync(AsignacionFila fila)
        {
            var asientos = await AsientosDelVueloAsync(fila.Vuelo);
            var ocupados = await OcupadosAsync(fila.Asignacion);
            ViewBag.Fila = fila;
            ViewBag.Asientos = asientos
                .Select(s => new SelectListItem(
                    s.codigo + " · " + s.ubicacion + (ocupados.Contains(s.numeroAsiento) ? " (ocupado)" : ""),
                    s.numeroAsiento.ToString(),
                    s.numeroAsiento == fila.Asignacion.numeroAsiento,
                    ocupados.Contains(s.numeroAsiento)))
                .ToList();
        }

        private async Task<List<AsientoAeronave>> AsientosDelVueloAsync(Vuelo? vuelo)
        {
            if (vuelo?.aeronave == null) return new();
            var aeronave = await _db.Aeronaves.Find(a => a._id == vuelo.aeronave.aeronaveId).FirstOrDefaultAsync();
            return aeronave?.asientos.OrderBy(s => s.numeroAsiento).ToList() ?? new();
        }

        private async Task<HashSet<int>> OcupadosAsync(Asignacion a)
        {
            var otras = await _db.ObtenerAsignacionesQueOcupanAsync(
                Builders<Asignacion>.Filter.Eq(x => x.vueloId, a.vueloId) & Builders<Asignacion>.Filter.Ne(x => x._id, a._id));
            return otras.Select(x => x.numeroAsiento).ToHashSet();
        }

        private async Task<string?> ValidarCambioAsync(AsignacionFila fila, int asiento)
        {
            if (!fila.PuedeCambiarAsiento)
                return "Solo se cambia el asiento de una asignación vigente, sin check-in y en un vuelo que aún no se realiza.";
            var asientos = await AsientosDelVueloAsync(fila.Vuelo);
            if (asientos.All(s => s.numeroAsiento != asiento))
                return "Ese asiento no existe en la aeronave del vuelo (DP-11).";
            if ((await OcupadosAsync(fila.Asignacion)).Contains(asiento))
                return "Ese asiento ya está ocupado en este vuelo.";
            return null;
        }

        private static List<SelectListItem> EstadosAsignacionLista() => new()
        {
            new("Pendiente", EstadosAsignacion.Pendiente),
            new("Confirmada", EstadosAsignacion.Confirmada),
            new("Cancelada", EstadosAsignacion.Cancelada),
            new("Liberada", EstadosAsignacion.Liberada)
        };
    }
}
