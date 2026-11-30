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
    // Pantalla 20 - Pasajeros: datos personales, solo personal autorizado (RNF-004). CRUD completo.
    // Las validaciones (cedula ecuatoriana, pasaporte, nombres, fecha de nacimiento) son las mismas
    // del proceso de compra (PasajeroService). RF-017: no se repite tipo + numero de documento.
    [Authorize(Roles = "SuperAdmin,Administrador,Counter")]
    public class PasajerosController : Controller
    {
        private readonly AerolineaMongoContext _context;
        private readonly PasajeroService _pasajeros;
        private readonly SecuenciaService _secuencias;
        private readonly IRelojOperacion _reloj;
        private readonly IAuditoriaService _auditoria;

        public PasajerosController(AerolineaMongoContext context, PasajeroService pasajeros, SecuenciaService secuencias,
            IRelojOperacion reloj, IAuditoriaService auditoria)
        {
            _context = context;
            _pasajeros = pasajeros;
            _secuencias = secuencias;
            _reloj = reloj;
            _auditoria = auditoria;
        }

        // GET: Pasajeros
        [AutorizarPermiso("Pasajeros", "Ver")]
        public async Task<IActionResult> Index(string? buscar)
        {
            var filtro = Builders<Pasajero>.Filter.Empty;
            if (!string.IsNullOrWhiteSpace(buscar))
            {
                var texto = new BsonRegularExpression(System.Text.RegularExpressions.Regex.Escape(buscar.Trim()), "i");
                filtro = Builders<Pasajero>.Filter.Or(
                    Builders<Pasajero>.Filter.Regex(p => p.nombres, texto),
                    Builders<Pasajero>.Filter.Regex(p => p.apellidos, texto),
                    Builders<Pasajero>.Filter.Regex(p => p.numeroDocumento, texto));
            }

            var pasajeros = await _context.Pasajeros
                .Find(filtro)
                .SortBy(p => p.apellidos)
                .ToListAsync();

            ViewBag.Buscar = buscar;
            return View(pasajeros);
        }

        // GET: Pasajeros/Details/5
        [AutorizarPermiso("Pasajeros", "Ver")]
        public async Task<IActionResult> Details(string id)
        {
            var pasajero = await BuscarAsync(id);
            if (pasajero == null)
            {
                return NotFound();
            }

            var asignaciones = await _context.Asignaciones
                .Find(a => a.pasajeroId == id)
                .ToListAsync();

            var idsVuelos = asignaciones.Select(a => a.vueloId).Distinct().ToList();
            var vuelos = await _context.Vuelos
                .Find(Builders<Vuelo>.Filter.In(v => v._id, idsVuelos))
                .ToListAsync();

            pasajero.CalcularViajes(asignaciones, vuelos);

            return View(pasajero);
        }

        // ======================= CREAR =======================

        [AutorizarPermiso("Pasajeros", "Crear")]
        public async Task<IActionResult> Create()
        {
            await CargarTiposAsync();
            return View(new DatosPasajero());
        }

        [HttpPost, ValidateAntiForgeryToken]
        [AutorizarPermiso("Pasajeros", "Crear")]
        public async Task<IActionResult> Create(DatosPasajero datos)
        {
            var tipo = await ValidarAsync(datos, null);
            if (!ModelState.IsValid)
            {
                await CargarTiposAsync();
                return View(datos);
            }

            try
            {
                var id = await _secuencias.ConSiguienteAsync(Secuencias.Pasajero, async idSql =>
                {
                    var nuevo = new Pasajero
                    {
                        _id = ObjectId.GenerateNewId().ToString(),
                        idSql = idSql,
                        tipoDocumento = new TipoDocumento { codigo = tipo!.codigo, descripcion = tipo.descripcion },
                        numeroDocumento = datos.NumeroDocumento,
                        nombres = datos.Nombres,
                        apellidos = datos.Apellidos,
                        fechaNacimiento = FechaBd(datos.FechaNacimiento),
                        correo = datos.Correo,
                        telefono = datos.Telefono,
                        fechaRegistro = _reloj.Ahora
                    };
                    await _context.Pasajeros.InsertOneAsync(nuevo);
                    return nuevo._id;
                });

                _auditoria.Registrar(Usuario, "CrearPasajero", "pasajeros", id, "OK");
                TempData["Ok"] = $"Pasajero {datos.Nombres} {datos.Apellidos} registrado.";
                return RedirectToAction(nameof(Index));
            }
            catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
            {
                ModelState.AddModelError(nameof(DatosPasajero.NumeroDocumento), "Ya existe un pasajero con ese documento.");
                await CargarTiposAsync();
                return View(datos);
            }
        }

        // ======================= EDITAR =======================

        [AutorizarPermiso("Pasajeros", "Actualizar")]
        public async Task<IActionResult> Edit(string id)
        {
            var p = await BuscarAsync(id);
            if (p == null) return NotFound();

            await CargarTiposAsync();
            ViewBag.Id = id;
            return View(new DatosPasajero
            {
                TipoDocumento = p.tipoDocumento.codigo,
                NumeroDocumento = p.numeroDocumento,
                Nombres = p.nombres,
                Apellidos = p.apellidos,
                FechaNacimiento = p.fechaNacimiento,
                Correo = p.correo,
                Telefono = p.telefono
            });
        }

        [HttpPost, ValidateAntiForgeryToken]
        [AutorizarPermiso("Pasajeros", "Actualizar")]
        public async Task<IActionResult> Edit(string id, DatosPasajero datos)
        {
            var original = await BuscarAsync(id);
            if (original == null) return NotFound();

            var tipo = await ValidarAsync(datos, id);
            if (!ModelState.IsValid)
            {
                await CargarTiposAsync();
                ViewBag.Id = id;
                return View(datos);
            }

            try
            {
                await _context.Pasajeros.UpdateOneAsync(p => p._id == id, Builders<Pasajero>.Update
                    .Set(p => p.tipoDocumento, new TipoDocumento { codigo = tipo!.codigo, descripcion = tipo.descripcion })
                    .Set(p => p.numeroDocumento, datos.NumeroDocumento)
                    .Set(p => p.nombres, datos.Nombres)
                    .Set(p => p.apellidos, datos.Apellidos)
                    .Set(p => p.fechaNacimiento, FechaBd(datos.FechaNacimiento))
                    .Set(p => p.correo, datos.Correo)
                    .Set(p => p.telefono, datos.Telefono));
            }
            catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
            {
                ModelState.AddModelError(nameof(DatosPasajero.NumeroDocumento), "Ya existe un pasajero con ese documento.");
                await CargarTiposAsync();
                ViewBag.Id = id;
                return View(datos);
            }

            _auditoria.Registrar(Usuario, "EditarPasajero", "pasajeros", id, "OK");
            TempData["Ok"] = "Datos del pasajero actualizados.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // ======================= ELIMINAR =======================

        [AutorizarPermiso("Pasajeros", "Eliminar")]
        public async Task<IActionResult> Delete(string id)
        {
            var p = await BuscarAsync(id);
            if (p == null) return NotFound();
            ViewBag.Asignaciones = await _context.Asignaciones.CountDocumentsAsync(a => a.pasajeroId == id);
            return View(p);
        }

        [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
        [AutorizarPermiso("Pasajeros", "Eliminar")]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            var p = await BuscarAsync(id);
            if (p == null) return NotFound();

            // Integridad referencial: un pasajero con viajes (asignaciones) conserva su historial
            var viajes = await _context.Asignaciones.CountDocumentsAsync(a => a.pasajeroId == id);
            if (viajes > 0)
            {
                TempData["Error"] = $"No se puede eliminar a {p.NombreCompleto}: tiene {viajes} asiento(s) en reservas.";
                return RedirectToAction(nameof(Index));
            }

            await _context.Pasajeros.DeleteOneAsync(x => x._id == id);
            _auditoria.Registrar(Usuario, "EliminarPasajero", "pasajeros", id, "OK");
            TempData["Ok"] = $"Pasajero {p.NombreCompleto} eliminado.";
            return RedirectToAction(nameof(Index));
        }

        // ======================= APOYO =======================

        private string Usuario => User.Identity?.Name ?? "-";

        private async Task<Pasajero?> BuscarAsync(string id) =>
            string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _) ? null
                : await _context.Pasajeros.Find(p => p._id == id).FirstOrDefaultAsync();

        // Validacion de servidor: reglas de PasajeroService + documento unico (RF-017)
        private async Task<Catalogo?> ValidarAsync(DatosPasajero datos, string? idActual)
        {
            if (!ModelState.IsValid) return null;

            var r = await _pasajeros.ValidarAsync(datos); // tambien normaliza los textos
            foreach (var (campo, mensaje) in r.Errores)
                ModelState.AddModelError(campo, mensaje);
            if (!ModelState.IsValid) return null;

            var repetido = await _context.Pasajeros
                .Find(p => p.tipoDocumento.codigo == datos.TipoDocumento && p.numeroDocumento == datos.NumeroDocumento && p._id != idActual)
                .AnyAsync();
            if (repetido)
                ModelState.AddModelError(nameof(DatosPasajero.NumeroDocumento), "Ya existe un pasajero con ese documento.");

            return await _context.Catalogos
                .Find(c => c.tipo == TiposCatalogo.TipoDocumentoIdentidad && c.codigo == datos.TipoDocumento)
                .FirstOrDefaultAsync();
        }

        private async Task CargarTiposAsync()
        {
            var tipos = await _context.Catalogos.Find(c => c.tipo == TiposCatalogo.TipoDocumentoIdentidad).SortBy(c => c.descripcion).ToListAsync();
            ViewBag.TiposDocumento = tipos.Select(t => new SelectListItem(t.descripcion, t.codigo)).ToList();
        }

        private static DateTime? FechaBd(DateTime? fecha) =>
            fecha == null ? null : DateTime.SpecifyKind(fecha.Value.Date, DateTimeKind.Utc);
    }
}
