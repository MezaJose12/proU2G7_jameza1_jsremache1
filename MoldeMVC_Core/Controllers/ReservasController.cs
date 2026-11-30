using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;
using MoldeMVC_Core.Services;

namespace MoldeMVC_Core.Controllers
{
    // Flujo de compra y reservas: pantallas 5 a 14.
    // El controlador coordina; las reglas de negocio estan en los servicios de dominio.
    public class ReservasController : Controller
    {
        private readonly AerolineaMongoContext _db;
        private readonly BusquedaService _busqueda;
        private readonly DisponibilidadService _disponibilidad;
        private readonly ItinerarioService _itinerarios;
        private readonly PasajeroService _pasajeros;
        private readonly ReservaService _reservas;
        private readonly PagoService _pagos;
        private readonly CancelacionService _cancelacion;
        private readonly ConsultaReservasService _consultas;
        private readonly UserManager<IdentityUser> _userManager;
        private readonly IRelojOperacion _reloj;

        public ReservasController(AerolineaMongoContext db, BusquedaService busqueda, DisponibilidadService disponibilidad,
            ItinerarioService itinerarios, PasajeroService pasajeros, ReservaService reservas, PagoService pagos,
            CancelacionService cancelacion, ConsultaReservasService consultas, UserManager<IdentityUser> userManager,
            IRelojOperacion reloj)
        {
            _db = db;
            _busqueda = busqueda;
            _disponibilidad = disponibilidad;
            _itinerarios = itinerarios;
            _pasajeros = pasajeros;
            _reservas = reservas;
            _pagos = pagos;
            _cancelacion = cancelacion;
            _consultas = consultas;
            _userManager = userManager;
            _reloj = reloj;
        }

        private string UsuarioId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        private string UsuarioNombre => User.Identity?.Name ?? "-";
        private bool EsCounter => User.IsInRole(NombresRol.Counter);
        private bool EsAdmin => User.IsInRole(NombresRol.SuperAdmin) || User.IsInRole(NombresRol.Administrador);
        private bool VeTodas => EsCounter || EsAdmin;

        // ======================= PANTALLA 5: BUSQUEDA =======================
        [HttpGet]
        public async Task<IActionResult> Buscar(BusquedaVuelo? modelo = null)
        {
            modelo ??= new BusquedaVuelo();
            ModelState.Clear();
            modelo.Fecha ??= _reloj.Ahora.Date;
            await CargarAeropuertosAsync(modelo);
            return View(modelo);
        }

        // ======================= PANTALLA 6: RESULTADOS =======================
        [HttpGet]
        public async Task<IActionResult> Resultados(BusquedaVuelo modelo)
        {
            // RF-009 / RF-051: las validaciones estan en Models/BusquedaVuelo_Validaciones.cs
            await CargarAeropuertosAsync(modelo);
            if (!ModelState.IsValid) return View("Buscar", modelo);

            modelo.Resultados = await _busqueda.BuscarAsync(modelo.Origen!, modelo.Destino!, modelo.Fecha!.Value, modelo.Pasajeros);
            modelo.Buscado = true;
            return View(modelo);
        }

        // ======================= PANTALLAS 7 y 8: DISPONIBILIDAD Y SELECCION DE ASIENTOS =======================
        [HttpGet]
        public async Task<IActionResult> Asientos(string clave, int pasajeros = 1, string? vista = null)
        {
            await _disponibilidad.ExpirarReservasVencidasAsync();
            var modelo = await ArmarAsientosAsync(clave, pasajeros);
            if (modelo == null)
            {
                TempData["Aviso"] = "El vuelo seleccionado ya no está disponible. Realice una nueva búsqueda.";
                return RedirectToAction(nameof(Buscar));
            }
            // "Consultar disponibilidad" muestra el mapa solo como vista previa (sin seleccion)
            if (vista == "consulta") modelo.PuedeSeleccionar = false;
            return View(modelo);
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Asientos(string clave, int pasajeros, string[] sel)
        {
            var modelo = await ArmarAsientosAsync(clave, pasajeros);
            if (modelo == null)
            {
                TempData["Aviso"] = "El vuelo seleccionado ya no está disponible. Realice una nueva búsqueda.";
                return RedirectToAction(nameof(Buscar));
            }

            // sel = "indiceTramo:numeroAsiento"
            var porTramo = new Dictionary<int, List<int>>();
            foreach (var s in sel ?? Array.Empty<string>())
            {
                var partes = s.Split(':');
                if (partes.Length == 2 && int.TryParse(partes[0], out var t) && int.TryParse(partes[1], out var n))
                {
                    if (!porTramo.ContainsKey(t)) porTramo[t] = new List<int>();
                    if (!porTramo[t].Contains(n)) porTramo[t].Add(n);
                }
            }

            foreach (var tramo in modelo.Tramos)
            {
                var elegidos = porTramo.GetValueOrDefault(tramo.Indice) ?? new List<int>();
                if (elegidos.Count != pasajeros)
                    ModelState.AddModelError("", $"Elija {pasajeros} asiento(s) en el tramo {tramo.Vuelo.RutaTexto} (eligió {elegidos.Count}).");
                else if (elegidos.Any(n => tramo.Asientos.All(a => a.Numero != n || a.Ocupado)))
                    ModelState.AddModelError("", $"La disponibilidad cambió en el tramo {tramo.Vuelo.RutaTexto}. Elija otro asiento.");
            }
            if (!ModelState.IsValid) return View(modelo);

            // Pantalla 9: un formulario por pasajero con sus asientos ya asignados
            var form = new PasajerosReservaForm { Clave = clave };
            for (var i = 0; i < pasajeros; i++)
            {
                form.Pasajeros.Add(new PasajeroReservaForm
                {
                    Asientos = string.Join(",", modelo.Tramos.Select(t => porTramo[t.Indice].OrderBy(x => x).ElementAt(i)))
                });
            }
            await CompletarPasajerosAsync(form);
            return View("Pasajeros", form);
        }

        // ======================= PANTALLA 9 -> 10: DATOS DE PASAJEROS Y REVISION =======================
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Pasajeros(PasajerosReservaForm form, bool volver = false)
        {
            if (volver) ModelState.Clear(); // "Volver a modificar" desde la pantalla 10
            else await ValidarPasajerosAsync(form);
            await CompletarPasajerosAsync(form);
            if (form.Producto == null)
            {
                TempData["Aviso"] = "El vuelo seleccionado ya no está disponible. Realice una nueva búsqueda.";
                return RedirectToAction(nameof(Buscar));
            }
            return View(!volver && ModelState.IsValid ? "Revisar" : "Pasajeros", form);
        }

        // ======================= PANTALLA 10: CONFIRMAR RESERVA =======================
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Confirmar(PasajerosReservaForm form)
        {
            await ValidarPasajerosAsync(form);
            await CompletarPasajerosAsync(form);
            if (form.Producto == null)
            {
                TempData["Aviso"] = "El vuelo seleccionado ya no está disponible. Realice una nueva búsqueda.";
                return RedirectToAction(nameof(Buscar));
            }
            if (!ModelState.IsValid) return View("Pasajeros", form);

            // Titular: el propio usuario; el counter reserva a nombre de un cliente (DP-13)
            var titular = UsuarioId;
            if (EsCounter || EsAdmin)
            {
                var cliente = string.IsNullOrEmpty(form.UsuarioClienteId) ? null : await _userManager.FindByIdAsync(form.UsuarioClienteId);
                if (cliente == null || !await _userManager.IsInRoleAsync(cliente, NombresRol.Pasajero))
                {
                    ModelState.AddModelError(nameof(form.UsuarioClienteId), "Seleccione el cliente titular de la reserva.");
                    return View("Revisar", form);
                }
                titular = cliente.Id;
            }

            var vueloIds = form.Clave.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
            var solicitud = new SolicitudReserva
            {
                UsuarioId = titular,
                UsuarioNombre = UsuarioNombre,
                VueloIds = vueloIds,
                Pasajeros = form.Pasajeros.Select(p => new PasajeroSolicitud
                {
                    Datos = p.Datos,
                    Asientos = vueloIds.Zip(ParsearAsientos(p.Asientos)).ToDictionary(x => x.First, x => x.Second)
                }).ToList()
            };

            var resultado = await _reservas.CrearAsync(solicitud);
            if (!resultado.Exito)
            {
                foreach (var (campo, mensaje) in resultado.Errores) ModelState.AddModelError(campo, mensaje);
                return View("Revisar", form);
            }

            TempData["Ok"] = resultado.Mensaje;
            return RedirectToAction(nameof(Pagar), new { id = resultado.Valor!._id });
        }

        // ======================= PANTALLA 11: PAGO SIMULADO =======================
        [HttpGet]
        [Authorize]
        public async Task<IActionResult> Pagar(string id)
        {
            await _disponibilidad.ExpirarReservasVencidasAsync();
            var detalle = await DetalleAutorizadoAsync(id);
            if (detalle == null) return NotFound();
            if (!detalle.PuedePagar)
            {
                TempData["Aviso"] = "Esta reserva no tiene un pago pendiente.";
                return RedirectToAction(nameof(Detalle), new { id });
            }
            return View(await ArmarPagoAsync(detalle, new DatosPago()));
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Pagar(string id, [Bind(Prefix = "Datos")] DatosPago datos)
        {
            var detalle = await DetalleAutorizadoAsync(id);
            if (detalle == null) return NotFound();

            if (ModelState.IsValid)
            {
                var resultado = await _pagos.PagarAsync(id, UsuarioId, UsuarioNombre, VeTodas, datos);
                if (resultado.Exito)
                {
                    TempData["Ok"] = resultado.Mensaje;
                    return RedirectToAction(nameof(Confirmacion), new { id });
                }
                foreach (var (campo, mensaje) in resultado.Errores)
                    ModelState.AddModelError(string.IsNullOrEmpty(campo) ? "" : "Datos." + campo, mensaje);
                detalle = await DetalleAutorizadoAsync(id) ?? detalle;
            }

            // Nunca se devuelve el numero de tarjeta ni el codigo de seguridad a la vista
            datos.NumeroTarjeta = "";
            datos.CodigoSeguridad = "";
            ModelState.Remove("Datos.NumeroTarjeta");
            ModelState.Remove("Datos.CodigoSeguridad");
            if (!detalle.PuedePagar) return RedirectToAction(nameof(Detalle), new { id });
            return View(await ArmarPagoAsync(detalle, datos));
        }

        // ======================= PANTALLA 12: CONFIRMACION =======================
        [HttpGet]
        [Authorize]
        public async Task<IActionResult> Confirmacion(string id)
        {
            var detalle = await DetalleAutorizadoAsync(id);
            return detalle == null ? NotFound() : View(detalle);
        }

        // ======================= PANTALLA 13: RESERVAS =======================
        [HttpGet]
        [Authorize]
        public async Task<IActionResult> MisReservas(string? estado)
        {
            var reservas = await _reservas.ListarAsync(UsuarioId, VeTodas, estado);
            ViewBag.Estado = estado;
            ViewBag.VeTodas = VeTodas;
            return View(await _consultas.ResumenesAsync(reservas));
        }

        // ======================= PANTALLA 14: GESTION Y CANCELACION =======================
        [HttpGet]
        [Authorize]
        public async Task<IActionResult> Detalle(string id)
        {
            await _disponibilidad.ExpirarReservasVencidasAsync();
            var detalle = await DetalleAutorizadoAsync(id);
            if (detalle == null) return NotFound();
            detalle.Cancelacion = await _cancelacion.EvaluarAsync(detalle.Reserva, EsCounter && !EsAdmin);
            return View(detalle);
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancelar(string id, bool confirmo)
        {
            if (!confirmo)
            {
                TempData["Error"] = "Marque la casilla de confirmación para cancelar la reserva.";
                return RedirectToAction(nameof(Detalle), new { id });
            }

            var resultado = await _cancelacion.CancelarAsync(id, UsuarioId, UsuarioNombre, EsCounter && !EsAdmin, VeTodas);
            if (resultado.Exito) TempData["Ok"] = resultado.Mensaje;
            else TempData["Error"] = resultado.Errores[0].Mensaje;
            return RedirectToAction(nameof(Detalle), new { id });
        }

        // ======================= APOYO =======================

        private async Task<ReservaDetalle?> DetalleAutorizadoAsync(string id)
        {
            var detalle = await _consultas.DetalleAsync(id);
            if (detalle == null) return null;
            // RF-034: un cliente no ve reservas ajenas
            return VeTodas || detalle.Reserva.usuarioId == UsuarioId ? detalle : null;
        }

        private Task CargarAeropuertosAsync(BusquedaVuelo modelo) => _busqueda.PrepararFormularioAsync(modelo);

        private async Task<SeleccionAsientos?> ArmarAsientosAsync(string clave, int pasajeros)
        {
            var ids = (clave ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
            if (ids.Count == 0 || ids.Any(i => !ObjectId.TryParse(i, out _)) || pasajeros < 1 || pasajeros > 7) return null;

            var vuelos = await _db.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, ids)).ToListAsync();
            if (vuelos.Count != ids.Distinct().Count()) return null;
            vuelos = ids.Select(i => vuelos.First(v => v._id == i)).ToList();

            var producto = await _itinerarios.ValidarProductoAsync(vuelos);
            if (!producto.Exito) return null;
            foreach (var v in vuelos)
                if (await _disponibilidad.MotivoNoVendibleAsync(v) != null) return null;

            var modelo = new SeleccionAsientos
            {
                Clave = clave!,
                Pasajeros = pasajeros,
                Producto = producto.Valor!,
                PuedeSeleccionar = User.Identity?.IsAuthenticated == true
            };
            for (var i = 0; i < vuelos.Count; i++)
                modelo.Tramos.Add(new TramoAsientos { Indice = i, Vuelo = vuelos[i], Asientos = await _disponibilidad.MapaAsientosAsync(vuelos[i]) });
            return modelo;
        }

        private async Task CompletarPasajerosAsync(PasajerosReservaForm form)
        {
            var ids = (form.Clave ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
            if (ids.Count > 0 && ids.All(i => ObjectId.TryParse(i, out _)))
            {
                var vuelos = await _db.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, ids)).ToListAsync();
                if (vuelos.Count == ids.Distinct().Count())
                {
                    var producto = await _itinerarios.ValidarProductoAsync(ids.Select(i => vuelos.First(v => v._id == i)).ToList());
                    form.Producto = producto.Valor;
                }
            }

            // DP-04 / RG-09: el total lo calcula el servidor
            form.Total = (form.Producto?.PrecioPorPasajero ?? 0) * form.Pasajeros.Count;

            var tipos = await _db.Catalogos.Find(c => c.tipo == TiposCatalogo.TipoDocumentoIdentidad).ToListAsync();
            form.TiposDocumento = tipos.Select(t => new SelectListItem(t.descripcion, t.codigo)).ToList();

            form.EsCounter = EsCounter || EsAdmin;
            if (form.EsCounter)
            {
                var clientes = await _userManager.GetUsersInRoleAsync(NombresRol.Pasajero);
                form.Clientes = clientes.OrderBy(c => c.UserName)
                    .Select(c => new SelectListItem($"{c.UserName} ({c.Email})", c.Id, c.Id == form.UsuarioClienteId)).ToList();
            }
        }

        // Las reglas del formulario (cantidad, asientos, duplicados) estan en Models/PasajerosReservaForm_Validaciones.cs.
        // Aqui solo quedan las que consultan la BD (catalogo de tipos de documento), en PasajeroService.
        private async Task ValidarPasajerosAsync(PasajerosReservaForm form)
        {
            for (var i = 0; i < form.Pasajeros.Count; i++)
            {
                var r = await _pasajeros.ValidarAsync(form.Pasajeros[i].Datos, $"Pasajeros[{i}].Datos.");
                foreach (var (campo, mensaje) in r.Errores) ModelState.AddModelError(campo, mensaje);
            }
        }

        private static List<int> ParsearAsientos(string? csv) =>
            (csv ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => int.TryParse(x, out var n) ? n : -1).Where(n => n > 0).ToList();

        private async Task<PagoReserva> ArmarPagoAsync(ReservaDetalle detalle, DatosPago datos)
        {
            var metodos = await _db.Catalogos.Find(c => c.tipo == TiposCatalogo.MetodoPago && c.activo == true).ToListAsync();
            var marcas = await _db.Catalogos.Find(c => c.tipo == TiposCatalogo.MarcaTarjeta && c.activa == true).ToListAsync();
            return new PagoReserva
            {
                Detalle = detalle,
                Datos = datos,
                Metodos = metodos.Select(m => new SelectListItem(m.descripcion, m.codigo)).ToList(),
                Marcas = marcas.Select(m => new SelectListItem($"{m.descripcion} ({m.longitudNumero} dígitos)", m.codigo)).ToList()
            };
        }
    }
}
