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
    // CRUD de catalogos (coleccion "catalogos": un documento por tipo + codigo, indice unico existente).
    // - Tipos administrables (MarcaTarjeta, MetodoPago): se crean, editan y eliminan.
    // - Tipos del sistema (estados, tipos de comprobante y de documento, moneda): el codigo lo usa la
    //   aplicacion, asi que solo se edita su descripcion; no se crean ni se eliminan (regla del grupo:
    //   no se agregan estados nuevos).
    [Authorize(Policy = "SoloAdministrativos")]
    public class CatalogosController : Controller
    {
        public static readonly string[] TiposAdministrables = { TiposCatalogo.MarcaTarjeta, TiposCatalogo.MetodoPago };

        private readonly AerolineaMongoContext _db;
        private readonly IMongoCollection<BsonDocument> _documentos;
        private readonly IAuditoriaService _auditoria;

        public CatalogosController(AerolineaMongoContext db, IMongoDatabase database, IAuditoriaService auditoria)
        {
            _db = db;
            // Escritura como BsonDocument: solo se guardan los campos de cada tipo (sin campos nulos),
            // con el mismo formato que los documentos existentes
            _documentos = database.GetCollection<BsonDocument>("catalogos");
            _auditoria = auditoria;
        }

        public static bool EsAdministrable(string tipo) => TiposAdministrables.Contains(tipo);

        [AutorizarPermiso("Catalogos", "Ver")]
        public async Task<IActionResult> Index(string? tipo)
        {
            var filtro = string.IsNullOrEmpty(tipo) ? Builders<Catalogo>.Filter.Empty : Builders<Catalogo>.Filter.Eq(c => c.tipo, tipo);
            var catalogos = await _db.Catalogos.Find(filtro).SortBy(c => c.tipo).ThenBy(c => c.codigo).ToListAsync();
            ViewBag.Tipos = await _db.Catalogos.Distinct(c => c.tipo, Builders<Catalogo>.Filter.Empty).ToListAsync();
            ViewBag.Tipo = tipo;
            return View(catalogos);
        }

        // ======================= CREAR =======================

        [AutorizarPermiso("Catalogos", "Crear")]
        public IActionResult Create(string? tipo)
        {
            var form = new CatalogoForm { tipo = EsAdministrable(tipo ?? "") ? tipo! : TiposCatalogo.MarcaTarjeta };
            return View(form);
        }

        [HttpPost, ValidateAntiForgeryToken]
        [AutorizarPermiso("Catalogos", "Crear")]
        public async Task<IActionResult> Create([Bind("tipo,codigo,descripcion,activo,longitudNumero,longitudCodigoSeguridad,prefijosReferencia")] CatalogoForm form)
        {
            Normalizar(form);
            if (!EsAdministrable(form.tipo))
                ModelState.AddModelError(nameof(form.tipo), "Solo se pueden crear marcas de tarjeta y métodos de pago.");
            ValidarCamposDelTipo(form);
            if (ModelState.IsValid && await _db.Catalogos.Find(c => c.tipo == form.tipo && c.codigo == form.codigo).AnyAsync())
                ModelState.AddModelError(nameof(form.codigo), "Ya existe ese código en el catálogo.");
            if (!ModelState.IsValid) return View(form);

            var doc = new BsonDocument
            {
                { "_id", ObjectId.GenerateNewId() },
                { "tipo", form.tipo },
                { "codigo", form.codigo },
                { "descripcion", form.descripcion }
            };
            if (form.tipo == TiposCatalogo.MarcaTarjeta)
            {
                doc.Add("longitudNumero", form.longitudNumero!.Value);
                doc.Add("longitudCodigoSeguridad", form.longitudCodigoSeguridad!.Value);
                doc.Add("prefijosReferencia", form.prefijosReferencia);
                doc.Add("activa", form.activo);
            }
            else
            {
                doc.Add("activo", form.activo);
            }

            try
            {
                await _documentos.InsertOneAsync(doc);
            }
            catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
            {
                ModelState.AddModelError(nameof(form.codigo), "Ya existe ese código en el catálogo.");
                return View(form);
            }

            _auditoria.Registrar(Usuario, "CrearCatalogo", "catalogos", doc["_id"].ToString(), form.tipo + "." + form.codigo);
            TempData["Ok"] = $"{form.codigo} agregado a {form.tipo}.";
            return RedirectToAction(nameof(Index), new { tipo = form.tipo });
        }

        // ======================= EDITAR =======================

        [AutorizarPermiso("Catalogos", "Actualizar")]
        public async Task<IActionResult> Edit(string id)
        {
            var c = await BuscarAsync(id);
            if (c == null) return NotFound();
            return View(new CatalogoForm
            {
                _id = c._id,
                tipo = c.tipo,
                codigo = c.codigo,
                descripcion = c.descripcion,
                activo = c.activo ?? c.activa ?? true,
                longitudNumero = c.longitudNumero,
                longitudCodigoSeguridad = c.longitudCodigoSeguridad,
                prefijosReferencia = c.prefijosReferencia
            });
        }

        [HttpPost, ValidateAntiForgeryToken]
        [AutorizarPermiso("Catalogos", "Actualizar")]
        public async Task<IActionResult> Edit(string id, [Bind("_id,descripcion,activo,longitudNumero,longitudCodigoSeguridad,prefijosReferencia")] CatalogoForm form)
        {
            if (id != form._id) return NotFound();
            var original = await BuscarAsync(id);
            if (original == null) return NotFound();

            // El tipo y el codigo no cambian (los usan pagos, reservas y la propia aplicacion)
            form.tipo = original.tipo;
            form.codigo = original.codigo;
            ModelState.Remove(nameof(form.tipo));
            ModelState.Remove(nameof(form.codigo));
            Normalizar(form);
            ValidarCamposDelTipo(form);
            if (!ModelState.IsValid) return View(form);

            var update = Builders<BsonDocument>.Update.Set("descripcion", form.descripcion);
            if (original.tipo == TiposCatalogo.MarcaTarjeta)
            {
                update = update
                    .Set("longitudNumero", form.longitudNumero!.Value)
                    .Set("longitudCodigoSeguridad", form.longitudCodigoSeguridad!.Value)
                    .Set("prefijosReferencia", form.prefijosReferencia)
                    .Set("activa", form.activo);
            }
            else if (original.tipo == TiposCatalogo.MetodoPago)
            {
                update = update.Set("activo", form.activo);
            }

            await _documentos.UpdateOneAsync(Builders<BsonDocument>.Filter.Eq("_id", ObjectId.Parse(id)), update);
            _auditoria.Registrar(Usuario, "EditarCatalogo", "catalogos", id, original.tipo + "." + original.codigo);
            TempData["Ok"] = $"{original.codigo} actualizado.";
            return RedirectToAction(nameof(Index), new { tipo = original.tipo });
        }

        // ======================= ELIMINAR =======================

        [AutorizarPermiso("Catalogos", "Eliminar")]
        public async Task<IActionResult> Delete(string id)
        {
            var c = await BuscarAsync(id);
            if (c == null) return NotFound();
            ViewBag.Motivo = await MotivoParaNoEliminarAsync(c);
            return View(c);
        }

        [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
        [AutorizarPermiso("Catalogos", "Eliminar")]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            var c = await BuscarAsync(id);
            if (c == null) return NotFound();

            var motivo = await MotivoParaNoEliminarAsync(c);
            if (motivo != null)
            {
                TempData["Error"] = motivo;
                return RedirectToAction(nameof(Index), new { tipo = c.tipo });
            }

            await _db.Catalogos.DeleteOneAsync(x => x._id == id);
            _auditoria.Registrar(Usuario, "EliminarCatalogo", "catalogos", id, c.tipo + "." + c.codigo);
            TempData["Ok"] = $"{c.codigo} eliminado de {c.tipo}.";
            return RedirectToAction(nameof(Index), new { tipo = c.tipo });
        }

        // ======================= APOYO =======================

        private string Usuario => User.Identity?.Name ?? "-";

        private async Task<Catalogo?> BuscarAsync(string id) =>
            string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _) ? null
                : await _db.Catalogos.Find(c => c._id == id).FirstOrDefaultAsync();

        private static void Normalizar(CatalogoForm f)
        {
            f.tipo = (f.tipo ?? "").Trim();
            f.codigo = (f.codigo ?? "").Trim().ToUpperInvariant();
            f.descripcion = (f.descripcion ?? "").Trim();
            f.prefijosReferencia = string.IsNullOrWhiteSpace(f.prefijosReferencia) ? null : f.prefijosReferencia.Trim();
        }

        // Una marca de tarjeta necesita sus longitudes y prefijos (los usa la validacion del pago, DP-06)
        private void ValidarCamposDelTipo(CatalogoForm f)
        {
            if (f.tipo != TiposCatalogo.MarcaTarjeta) return;
            if (f.longitudNumero == null) ModelState.AddModelError(nameof(f.longitudNumero), "Indique la longitud del número.");
            if (f.longitudCodigoSeguridad == null) ModelState.AddModelError(nameof(f.longitudCodigoSeguridad), "Indique la longitud del código de seguridad.");
            if (f.prefijosReferencia == null) ModelState.AddModelError(nameof(f.prefijosReferencia), "Indique los prefijos de la marca.");
        }

        // Devuelve el motivo por el que no se puede eliminar, o null si se puede
        private async Task<string?> MotivoParaNoEliminarAsync(Catalogo c)
        {
            if (!EsAdministrable(c.tipo))
                return $"{c.codigo} es un código del sistema ({c.tipo}): no se puede eliminar, solo editar su descripción.";

            var campo = c.tipo == TiposCatalogo.MarcaTarjeta ? "pagos.marcaTarjeta" : "pagos.metodoPago";
            var usado = await _db.Compras.Find(Builders<Compra>.Filter.Eq(campo, c.codigo)).AnyAsync();
            if (usado)
                return $"No se puede eliminar {c.codigo}: hay pagos registrados con ese valor. Puede desactivarlo.";

            var quedanActivos = await _db.Catalogos.Find(x => x.tipo == c.tipo && x._id != c._id && (x.activo == true || x.activa == true)).AnyAsync();
            if (!quedanActivos)
                return $"No se puede eliminar {c.codigo}: es el último {c.tipo} activo y los pagos dejarían de funcionar.";

            return null;
        }
    }
}
