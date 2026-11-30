using System.Globalization;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Services
{
    // Lo que se necesita para crear una reserva (pantallas 8 a 10)
    public class SolicitudReserva
    {
        public string UsuarioId { get; set; } = "";       // titular: Id de AspNetUsers
        public string UsuarioNombre { get; set; } = "";   // solo para auditoria
        public List<string> VueloIds { get; set; } = new(); // un vuelo directo o los tramos de ida/regreso
        public List<PasajeroSolicitud> Pasajeros { get; set; } = new();
    }

    public class PasajeroSolicitud
    {
        public DatosPasajero Datos { get; set; } = new();
        // Asiento elegido en cada vuelo: vueloId -> numeroAsiento (1..7)
        public Dictionary<string, int> Asientos { get; set; } = new();
    }

    // MOD-05: creacion de reservas con control de sobreventa SOLO con codigo asincrono (RF-050).
    public class ReservaService
    {
        private readonly AerolineaMongoContext _db;
        private readonly DisponibilidadService _disponibilidad;
        private readonly ItinerarioService _itinerarios;
        private readonly PasajeroService _pasajeros;
        private readonly ComprobanteService _comprobantes;
        private readonly SecuenciaService _secuencias;
        private readonly CandadoVueloService _candados;
        private readonly IRelojOperacion _reloj;
        private readonly IAuditoriaService _auditoria;
        private readonly PoliticasOptions _politicas;

        public ReservaService(AerolineaMongoContext db, DisponibilidadService disponibilidad, ItinerarioService itinerarios,
            PasajeroService pasajeros, ComprobanteService comprobantes, SecuenciaService secuencias,
            CandadoVueloService candados, IRelojOperacion reloj, IAuditoriaService auditoria, IOptions<PoliticasOptions> politicas)
        {
            _db = db;
            _disponibilidad = disponibilidad;
            _itinerarios = itinerarios;
            _pasajeros = pasajeros;
            _comprobantes = comprobantes;
            _secuencias = secuencias;
            _candados = candados;
            _reloj = reloj;
            _auditoria = auditoria;
            _politicas = politicas.Value;
        }

        public async Task<ResultadoOperacion<Reserva>> CrearAsync(SolicitudReserva s)
        {
            var r = new ResultadoOperacion<Reserva>();

            // ---------- 1. Validaciones de la solicitud (sin tocar la BD) ----------
            if (string.IsNullOrWhiteSpace(s.UsuarioId)) return r.Error("Debe iniciar sesión para reservar.");
            if (s.VueloIds.Count == 0) return r.Error("Seleccione un vuelo.");
            if (s.Pasajeros.Count == 0) return r.Error("Agregue al menos un pasajero.");
            if (s.Pasajeros.Count > _politicas.CapacidadMaximaAsientos)
                return r.Error($"Una reserva admite como máximo {_politicas.CapacidadMaximaAsientos} pasajeros.");

            for (var i = 0; i < s.Pasajeros.Count; i++)
            {
                var validacion = await _pasajeros.ValidarAsync(s.Pasajeros[i].Datos, $"Pasajeros[{i}].Datos.");
                foreach (var e in validacion.Errores) r.Error(e.Mensaje, e.Campo);

                if (s.VueloIds.Any(v => !s.Pasajeros[i].Asientos.ContainsKey(v)))
                    r.Error($"Elija un asiento para el pasajero {i + 1} en cada tramo.");
            }
            if (!r.Exito) return r;

            // RF-017: el mismo pasajero no puede ir dos veces en la misma reserva
            if (s.Pasajeros.GroupBy(p => p.Datos.TipoDocumento + "|" + p.Datos.NumeroDocumento).Any(g => g.Count() > 1))
                return r.Error("El mismo pasajero aparece dos veces en la reserva.");

            // Un asiento no puede elegirse dos veces en el mismo vuelo
            foreach (var vueloId in s.VueloIds)
                if (s.Pasajeros.Select(p => p.Asientos[vueloId]).Distinct().Count() != s.Pasajeros.Count)
                    return r.Error("Dos pasajeros eligieron el mismo asiento en un tramo.");

            if (s.VueloIds.Any(id => !ObjectId.TryParse(id, out _))) return r.Error("El vuelo seleccionado no existe.");

            // DP-07: liberar inventario de reservas vencidas antes de calcular disponibilidad
            await _disponibilidad.ExpirarReservasVencidasAsync();

            // ---------- 2. Seccion critica: un candado asincrono por vuelo ----------
            await using (await _candados.TomarAsync(s.VueloIds))
            {
                var vuelos = await _db.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, s.VueloIds)).ToListAsync();
                if (vuelos.Count != s.VueloIds.Distinct().Count()) return r.Error("El vuelo seleccionado ya no existe.");
                vuelos = s.VueloIds.Select(id => vuelos.First(v => v._id == id)).ToList();

                // DP-02: cada tramo debe ser vendible
                foreach (var vuelo in vuelos)
                {
                    var motivo = await _disponibilidad.MotivoNoVendibleAsync(vuelo);
                    if (motivo != null) return r.Error(motivo);
                }

                // DP-09 y DP-10: directo, o ida / regreso completos de un itinerario con conexiones validas
                var producto = await _itinerarios.ValidarProductoAsync(vuelos);
                if (!producto.Exito) return r.Error(producto.Errores[0].Mensaje);
                vuelos = producto.Valor!.Tramos;

                // Verificacion de asientos con datos frescos (dentro del candado)
                var ocupan = await _disponibilidad.AsignacionesQueOcupanAsync(s.VueloIds);
                foreach (var vuelo in vuelos)
                {
                    var aeronave = await _db.Aeronaves.Find(a => a._id == vuelo.aeronave!.aeronaveId).FirstAsync();
                    var asientosValidos = aeronave.asientos.Select(a => a.numeroAsiento).ToHashSet();
                    var ocupados = ocupan.Where(a => a.vueloId == vuelo._id).Select(a => a.numeroAsiento).ToHashSet();
                    var pedidos = s.Pasajeros.Select(p => p.Asientos[vuelo._id]).ToList();

                    if (pedidos.Any(n => !asientosValidos.Contains(n)))
                        return r.Error($"Uno de los asientos elegidos no existe en la aeronave del vuelo {vuelo.RutaTexto}.");
                    if (pedidos.Any(ocupados.Contains))
                        return r.Error($"La disponibilidad cambió: uno de los asientos del vuelo {vuelo.RutaTexto} ya no está disponible. Elija otro.");

                    // RF-015 / RT-01: nunca un octavo pasajero
                    if (ocupados.Count + pedidos.Count > _disponibilidad.Capacidad(vuelo))
                        return r.Error($"El vuelo {vuelo.RutaTexto} no tiene asientos suficientes ({_disponibilidad.Capacidad(vuelo) - ocupados.Count} libres).");
                }

                // RF-022: el titular no puede tener otra reserva activa en el mismo vuelo
                var reservasTitular = await _db.Reservas
                    .Find(x => x.usuarioId == s.UsuarioId && (x.estado == EstadosReserva.Pendiente || x.estado == EstadosReserva.Confirmada))
                    .Project(x => x._id).ToListAsync();
                if (ocupan.Any(a => reservasTitular.Contains(a.reservaId)))
                    return r.Error("Ya tiene una reserva activa en este vuelo. Revísela en «Mis reservas».");

                // Pasajeros: se registran o actualizan (RF-016)
                var pasajeros = new List<Pasajero>();
                foreach (var p in s.Pasajeros) pasajeros.Add(await _pasajeros.ObtenerOCrearAsync(p.Datos));

                // RF-017: un pasajero no puede ocupar dos asientos del mismo vuelo
                var idsPasajeros = pasajeros.Select(p => p._id).ToHashSet();
                var repetido = ocupan.FirstOrDefault(a => idsPasajeros.Contains(a.pasajeroId));
                if (repetido != null)
                {
                    var p = pasajeros.First(x => x._id == repetido.pasajeroId);
                    return r.Error($"{p.NombreCompleto} ya tiene un asiento en uno de estos vuelos.");
                }

                // ---------- 3. Escritura con compensacion ----------
                return await GuardarAsync(s, vuelos, pasajeros, r);
            }
        }

        private async Task<ResultadoOperacion<Reserva>> GuardarAsync(SolicitudReserva s, List<Vuelo> vuelos, List<Pasajero> pasajeros, ResultadoOperacion<Reserva> r)
        {
            var ahora = _reloj.Ahora;
            var salidaPrimerTramo = vuelos.Min(HorarioVuelo.Salida);
            var expira = ahora.AddMinutes(_politicas.ReservaRetencionMinutos);
            if (expira > salidaPrimerTramo) expira = salidaPrimerTramo; // DP-07: nunca despues de la salida

            // DP-04: la tarifa vigente de la ruta se copia al tramo (RG-10); el servidor calcula el total (RG-09)
            var rutaIds = vuelos.Select(v => v.ruta.rutaId).Distinct().ToList();
            var tarifas = (await _db.Rutas.Find(Builders<Ruta>.Filter.In(x => x._id, rutaIds)).ToListAsync())
                .ToDictionary(x => x._id, x => x.tarifaReferencial);

            Reserva? reserva = null;
            var asignaciones = new List<Asignacion>();
            Compra? compra = null;
            try
            {
                reserva = await _secuencias.ConSiguienteAsync(Secuencias.Reserva, async idSql =>
                {
                    var nueva = new Reserva
                    {
                        _id = ObjectId.GenerateNewId().ToString(),
                        idSql = idSql,
                        codigoReserva = "RV" + idSql.ToString("D8", CultureInfo.InvariantCulture),
                        usuarioId = s.UsuarioId,
                        fechaCreacion = ahora,
                        fechaExpiracion = expira,
                        estado = EstadosReserva.Pendiente
                    };
                    await _db.Reservas.InsertOneAsync(nueva);
                    return nueva;
                });

                await _secuencias.ConSiguienteAsync(Secuencias.Asignacion, async primerId =>
                {
                    var n = 0;
                    foreach (var vuelo in vuelos)
                        for (var i = 0; i < pasajeros.Count; i++)
                            asignaciones.Add(new Asignacion
                            {
                                _id = ObjectId.GenerateNewId().ToString(),
                                idSql = primerId + n++,
                                reservaId = reserva._id,
                                pasajeroId = pasajeros[i]._id,
                                vueloId = vuelo._id,
                                numeroAsiento = s.Pasajeros[i].Asientos[vuelo._id],
                                importeTramo = tarifas.GetValueOrDefault(vuelo.ruta.rutaId, vuelo.ruta.tarifaReferencial),
                                estado = EstadosAsignacion.Pendiente,
                                fechaAsignacion = ahora,
                                checkIn = null
                            });
                    await _db.Asignaciones.InsertManyAsync(asignaciones);
                    return true;
                });

                // Verificacion posterior: si aparece otro asiento activo igual, se compensa
                var ocupanDespues = await _disponibilidad.AsignacionesQueOcupanAsync(vuelos.Select(v => v._id));
                var choque = asignaciones.Any(a => ocupanDespues.Count(o => o.vueloId == a.vueloId && o.numeroAsiento == a.numeroAsiento) > 1)
                          || vuelos.Any(v => ocupanDespues.Count(o => o.vueloId == v._id) > _disponibilidad.Capacidad(v));
                if (choque)
                {
                    await CompensarAsync(reserva, asignaciones, null);
                    _auditoria.Registrar(s.UsuarioNombre, "CrearReserva", "reservas", reserva._id, "RECHAZADA: choque de asiento");
                    return r.Error("La disponibilidad cambió mientras se guardaba la reserva. Elija otro asiento.");
                }

                // Compra PENDIENTE y comprobante de confirmacion (DP-05)
                compra = await _secuencias.ConSiguienteAsync(Secuencias.Compra, async idSql =>
                {
                    var nueva = new Compra
                    {
                        _id = ObjectId.GenerateNewId().ToString(),
                        idSql = idSql,
                        reservaId = reserva._id,
                        fechaCompra = ahora,
                        importe = asignaciones.Sum(a => a.importeTramo),
                        moneda = "USD",
                        estado = EstadosCompra.Pendiente,
                        claveIdempotencia = Guid.NewGuid().ToString(),
                        pagos = new(),
                        comprobantes = new()
                    };
                    await _db.Compras.InsertOneAsync(nueva);
                    return nueva;
                });
                await _comprobantes.EmitirAsync(compra._id, TiposComprobante.Confirmacion, ahora);

                _auditoria.Registrar(s.UsuarioNombre, "CrearReserva", "reservas", reserva._id, "OK " + reserva.codigoReserva);
                r.Valor = reserva;
                r.Mensaje = $"Reserva {reserva.codigoReserva} registrada. Tiene hasta las {expira:HH:mm} para pagar.";
                return r;
            }
            catch (Exception ex) when (ex is MongoException or TimeoutException)
            {
                // RNF-012/013: se deshace lo escrito y no se muestran detalles internos
                if (reserva != null) await CompensarAsync(reserva, asignaciones, compra);
                _auditoria.Registrar(s.UsuarioNombre, "CrearReserva", "reservas", reserva?._id, "ERROR: " + ex.GetType().Name);
                return r.Error("No se pudo registrar la reserva. Intente nuevamente en unos minutos.");
            }
        }

        // Compensacion: elimina lo que se alcanzo a escribir de una reserva que no llego a completarse
        private async Task CompensarAsync(Reserva reserva, List<Asignacion> asignaciones, Compra? compra)
        {
            try
            {
                if (compra != null) await _db.Compras.DeleteOneAsync(c => c._id == compra._id);
                if (asignaciones.Count > 0)
                    await _db.Asignaciones.DeleteManyAsync(Builders<Asignacion>.Filter.In(a => a._id, asignaciones.Select(a => a._id)));
                await _db.Reservas.DeleteOneAsync(x => x._id == reserva._id);
            }
            catch (MongoException)
            {
                // Si la compensacion falla, la reserva queda PENDIENTE y expira sola (DP-07)
            }
        }

        // ======================= CONSULTAS =======================

        // RF-028 / RF-034: un cliente solo ve sus reservas; counter y administracion ven todas
        public async Task<Reserva?> ObtenerAutorizadaAsync(string reservaId, string usuarioId, bool puedeVerTodas)
        {
            if (!ObjectId.TryParse(reservaId, out _)) return null;
            var reserva = await _db.Reservas.Find(x => x._id == reservaId).FirstOrDefaultAsync();
            if (reserva == null) return null;
            return puedeVerTodas || reserva.usuarioId == usuarioId ? reserva : null;
        }

        public async Task<List<Reserva>> ListarAsync(string usuarioId, bool todas, string? estado)
        {
            await _disponibilidad.ExpirarReservasVencidasAsync();
            var filtro = todas ? Builders<Reserva>.Filter.Empty : Builders<Reserva>.Filter.Eq(x => x.usuarioId, usuarioId);
            if (!string.IsNullOrWhiteSpace(estado)) filtro &= Builders<Reserva>.Filter.Eq(x => x.estado, estado);
            return await _db.Reservas.Find(filtro).SortByDescending(x => x.fechaCreacion).ToListAsync();
        }
    }
}
