using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Services;
using static AerolineaVIP.Pruebas.Infraestructura.DatosPrueba;

namespace AerolineaVIP.Pruebas.Infraestructura
{
    // Escenario de integracion: crea una base MongoDB TEMPORAL y AISLADA para cada prueba
    // (AerolineaVIP_Pruebas_<guid>), la llena con los datos de prueba y la elimina al terminar.
    // La base real del sistema (AerolineaVIP_MongoBD) NUNCA se modifica.
    //
    // Servidor: variable de entorno AEROLINEA_PRUEBAS_MONGO o, si no existe, mongodb://localhost:27017
    public sealed class Escenario : IAsyncDisposable
    {
        public static string CadenaConexion =>
            Environment.GetEnvironmentVariable("AEROLINEA_PRUEBAS_MONGO") ?? "mongodb://localhost:27017";

        private readonly IMongoClient _cliente;
        private readonly string _nombreBd;

        public AerolineaMongoContext Db { get; }
        public RelojFijo Reloj { get; } = new(AhoraInicial);
        public AuditoriaFalsa Auditoria { get; } = new();
        public PoliticasOptions Politicas { get; } = new();   // valores por defecto = appsettings.json
        public IOptions<PoliticasOptions> Opciones => Options.Create(Politicas);

        // Singletons del sistema (en Program.cs tambien son singletons)
        public CandadoVueloService Candados { get; } = new();
        public SecuenciaService Secuencias { get; }

        // ---------- Datos sembrados ----------
        public Aeronave AV01 { get; } = DatosPrueba.Aeronave("AV-01", idSql: 1);
        public Aeronave AV02 { get; } = DatosPrueba.Aeronave("AV-02", idSql: 2);
        public Aeronave AV03 { get; } = DatosPrueba.Aeronave("AV-03", idSql: 3);
        public Aeronave AV04NoDisponible { get; } = DatosPrueba.Aeronave("AV-04", EstadosAeronave.NoDisponible, idSql: 4);

        public Ruta RutaGuayaquil { get; private set; } = default!;
        public Ruta RutaManta { get; private set; } = default!;

        public Vuelo VueloGuayaquil { get; private set; } = default!;        // UIO-GYE martes 02/03 08:00-09:00, AV-01
        public Vuelo VueloGuayaquilJueves { get; private set; } = default!;  // UIO-GYE jueves 04/03 08:00-09:00, AV-02
        public Vuelo VueloManta { get; private set; } = default!;            // UIO-MEC miercoles 03/03 10:00-11:00, AV-03
        public Vuelo VueloMantaNoDisponible { get; private set; } = default!;// UIO-MEC viernes 05/03, AV-04 NO_DISPONIBLE
        public Vuelo VueloSinAeronave { get; private set; } = default!;      // UIO-GYE sabado 06/03, sin aeronave
        public List<Vuelo> TramosGalapagos { get; private set; } = new();    // domingo 07/03: UIO-GYE-GPS-GYE-UIO
        public Itinerario ItinerarioGalapagos { get; private set; } = default!;

        // Frecuencias (idSql) usadas por las pruebas de programacion de vuelos
        public const int FrecGuayaquilMartes = 1;
        public const int FrecGuayaquilJueves = 2;
        public const int FrecMantaMartes = 11;   // UIO-MEC martes 08:30-09:30 (para probar cruces de aeronave)

        private Escenario(IMongoClient cliente, string nombreBd)
        {
            _cliente = cliente;
            _nombreBd = nombreBd;
            Db = new AerolineaMongoContext(cliente.GetDatabase(nombreBd));
            Secuencias = new SecuenciaService(Db);
        }

        // UN solo MongoClient para todas las pruebas (igual que el singleton de Program.cs).
        // Con MongoDB.Driver 3.x cada "new MongoClient" abre su propio grupo de conexiones e hilos de monitoreo;
        // crear uno por prueba sin cerrarlo provocaba MongoConnectionException / SocketException internas
        // al terminar la ejecucion.
        private static readonly Lazy<MongoClient> ClienteCompartido = new(() =>
        {
            var settings = MongoClientSettings.FromConnectionString(CadenaConexion);
            settings.ServerSelectionTimeout = TimeSpan.FromSeconds(3);
            return new MongoClient(settings);
        });

        public static async Task<Escenario> CrearAsync()
        {
            var cliente = ClienteCompartido.Value;

            try
            {
                await cliente.ListDatabaseNamesAsync();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"No se pudo conectar a MongoDB en '{CadenaConexion}'. Inicie el servicio MongoDB " +
                    "(o defina la variable AEROLINEA_PRUEBAS_MONGO) y vuelva a ejecutar las pruebas.", ex);
            }

            var escenario = new Escenario(cliente, "AerolineaVIP_Pruebas_" + Guid.NewGuid().ToString("N")[..12]);
            await escenario.SembrarAsync();
            return escenario;
        }

        public async ValueTask DisposeAsync() => await _cliente.DropDatabaseAsync(_nombreBd);

        // ======================= SERVICIOS DEL SISTEMA (mismas dependencias que Program.cs) =======================
        public DisponibilidadService Disponibilidad() => new(Db, Reloj, Opciones);
        public ItinerarioService Itinerarios() => new(Db, Opciones);
        public PasajeroService Pasajeros() => new(Db, Secuencias, Reloj);
        public ComprobanteService Comprobantes() => new(Db, Secuencias);
        public ReservaService Reservas() => new(Db, Disponibilidad(), Itinerarios(), Pasajeros(), Comprobantes(),
            Secuencias, Candados, Reloj, Auditoria, Opciones);
        public PagoService Pagos() => new(Db, Disponibilidad(), Comprobantes(), Secuencias, Reloj, Auditoria);
        public CancelacionService Cancelaciones() => new(Db, Disponibilidad(), Comprobantes(), Reloj, Auditoria, Opciones);
        public CheckInService CheckIn() => new(Db, Disponibilidad(), Secuencias, Reloj, Auditoria, Opciones);
        public VueloService Vuelos() => new(Db, Secuencias, Auditoria, Opciones);
        public BusquedaService Busqueda() => new(Db, Disponibilidad(), Itinerarios());
        public ConsultaReservasService Consultas() => new(Db, Reloj);

        // ======================= AYUDANTES =======================

        // Reserva un vuelo directo: cada pasajero (numero de cedula de prueba) con su asiento
        public Task<ResultadoOperacion<Reserva>> ReservarAsync(string usuarioId, Vuelo vuelo, params (int Pasajero, int Asiento)[] pasajeros) =>
            ReservarAsync(usuarioId, new[] { vuelo }, pasajeros);

        // Reserva uno o varios tramos; el pasajero usa el mismo numero de asiento en todos los tramos
        public Task<ResultadoOperacion<Reserva>> ReservarAsync(string usuarioId, IEnumerable<Vuelo> vuelos, params (int Pasajero, int Asiento)[] pasajeros)
        {
            var ids = vuelos.Select(v => v._id).ToList();
            return Reservas().CrearAsync(new SolicitudReserva
            {
                UsuarioId = usuarioId,
                UsuarioNombre = usuarioId,
                VueloIds = ids,
                Pasajeros = pasajeros.Select(p => new PasajeroSolicitud
                {
                    Datos = DatosPrueba.Pasajero(p.Pasajero),
                    Asientos = ids.ToDictionary(id => id, _ => p.Asiento)
                }).ToList()
            });
        }

        // Reserva + pago aprobado (deja la reserva CONFIRMADA)
        public async Task<Reserva> ReservarYPagarAsync(string usuarioId, Vuelo vuelo, params (int Pasajero, int Asiento)[] pasajeros)
        {
            var reserva = await ReservarAsync(usuarioId, vuelo, pasajeros);
            Assert.True(reserva.Exito, string.Join(" | ", reserva.Errores.Select(e => e.Mensaje)));
            var pago = await Pagos().PagarAsync(reserva.Valor!._id, usuarioId, usuarioId, false, PagoAprobado());
            Assert.True(pago.Exito, string.Join(" | ", pago.Errores.Select(e => e.Mensaje)));
            return await ReservaAsync(reserva.Valor._id);
        }

        public async Task<Reserva> ReservaAsync(string id) => await Db.Reservas.Find(r => r._id == id).FirstAsync();
        public async Task<Compra> CompraDeAsync(string reservaId) => await Db.Compras.Find(c => c.reservaId == reservaId).FirstAsync();
        public async Task<List<Asignacion>> AsignacionesDeAsync(string reservaId) => await Db.Asignaciones.Find(a => a.reservaId == reservaId).ToListAsync();

        // ======================= SEMILLA =======================
        private async Task SembrarAsync()
        {
            // Mismo indice unico que el script Init_MongoDB_AerolineaVIP.js (un pasajero por documento)
            await Db.Pasajeros.Indexes.CreateOneAsync(new CreateIndexModel<Pasajero>(
                Builders<Pasajero>.IndexKeys.Ascending("tipoDocumento.codigo").Ascending(p => p.numeroDocumento),
                new CreateIndexOptions { Unique = true }));

            await Db.Catalogos.InsertManyAsync(Catalogos());

            await Db.Aeropuertos.InsertManyAsync(new[] { UIO, GYE, MEC, GPS }.Select((a, i) => new Aeropuerto
            {
                _id = a.aeropuertoId, idSql = i + 1, codigoIATA = a.codigoIATA, nombre = a.nombre, localidad = a.localidad, activo = true
            }));

            await Db.Aeronaves.InsertManyAsync(new[] { AV01, AV02, AV03, AV04NoDisponible });

            // Rutas y frecuencias (1 = lunes ... 7 = domingo)
            RutaGuayaquil = NuevaRuta(1, UIO, GYE, 150,
                (FrecGuayaquilMartes, 2, "08:00", "09:00"), (FrecGuayaquilJueves, 4, "08:00", "09:00"),
                (3, 6, "08:00", "09:00"), (4, 7, "07:00", "08:00"));
            RutaManta = NuevaRuta(2, UIO, MEC, 120,
                (5, 1, "10:00", "11:00"), (6, 3, "10:00", "11:00"), (7, 5, "10:00", "11:00"), (FrecMantaMartes, 2, "08:30", "09:30"));
            var rutaGyeGps = NuevaRuta(3, GYE, GPS, 250, (8, 7, "09:30", "11:30"));
            var rutaGpsGye = NuevaRuta(4, GPS, GYE, 250, (9, 7, "13:00", "15:00"));
            var rutaGyeUio = NuevaRuta(5, GYE, UIO, 150, (10, 7, "16:30", "17:30"));
            await Db.Rutas.InsertManyAsync(new[] { RutaGuayaquil, RutaManta, rutaGyeGps, rutaGpsGye, rutaGyeUio });

            var idSql = 0;
            Vuelo De(Ruta ruta, int frecuencia, DateTime fecha, Aeronave? aeronave)
            {
                var f = ruta.frecuencias.First(x => x.idSql == frecuencia);
                return DatosPrueba.Vuelo(ruta.origen, ruta.destino, fecha, f.horaSalida, f.horaLlegada, aeronave,
                    tarifa: ruta.tarifaReferencial, rutaId: ruta._id, frecuenciaIdSql: f.idSql, idSql: ++idSql);
            }

            VueloGuayaquil = De(RutaGuayaquil, FrecGuayaquilMartes, Martes, AV01);
            VueloGuayaquilJueves = De(RutaGuayaquil, FrecGuayaquilJueves, Jueves, AV02);
            VueloManta = De(RutaManta, 6, Miercoles, AV03);
            VueloMantaNoDisponible = De(RutaManta, 7, Viernes, AV04NoDisponible);
            VueloSinAeronave = De(RutaGuayaquil, 3, Sabado, null);
            TramosGalapagos = new()
            {
                De(RutaGuayaquil, 4, Domingo, AV01),
                De(rutaGyeGps, 8, Domingo, AV01),
                De(rutaGpsGye, 9, Domingo, AV01),
                De(rutaGyeUio, 10, Domingo, AV01)
            };
            await Db.Vuelos.InsertManyAsync(new[] { VueloGuayaquil, VueloGuayaquilJueves, VueloManta, VueloMantaNoDisponible, VueloSinAeronave }
                .Concat(TramosGalapagos));

            ItinerarioGalapagos = new Itinerario
            {
                _id = Id(),
                idSql = 1,
                referencia = "GAL-01",
                nombre = "Quito - Galápagos (ida y regreso)",
                estado = EstadosItinerario.Activo,
                tramos = TramosGalapagos.Select((v, i) => new TramoItinerario { idSql = i + 1, orden = i + 1, vueloId = v._id }).ToList()
            };
            await Db.Itinerarios.InsertOneAsync(ItinerarioGalapagos);
        }

        private static Ruta NuevaRuta(int idSql, AeropuertoResumen origen, AeropuertoResumen destino, decimal tarifa,
            params (int IdSql, int Dia, string Salida, string Llegada)[] frecuencias) => new()
        {
            _id = Id(),
            idSql = idSql,
            origen = origen,
            destino = destino,
            tarifaReferencial = tarifa,
            activa = true,
            frecuencias = frecuencias.Select(f => new FrecuenciaRuta
            {
                idSql = f.IdSql, diaSemana = f.Dia, horaSalida = f.Salida, horaLlegada = f.Llegada, activa = true
            }).ToList()
        };

        // Subconjunto del catalogo real (mismos tipos y codigos que Init_MongoDB_AerolineaVIP.js)
        private static IEnumerable<Catalogo> Catalogos()
        {
            Catalogo C(string tipo, string codigo, string descripcion) => new() { _id = Id(), tipo = tipo, codigo = codigo, descripcion = descripcion };

            foreach (var e in new[] { EstadosVuelo.Programado, EstadosVuelo.Confirmado, EstadosVuelo.Completado, EstadosVuelo.Cancelado })
                yield return C(TiposCatalogo.EstadoVuelo, e, e);

            yield return C(TiposCatalogo.TipoDocumentoIdentidad, TiposDocumento.Cedula, "Cédula de identidad");
            yield return C(TiposCatalogo.TipoDocumentoIdentidad, TiposDocumento.Pasaporte, "Pasaporte");

            var credito = C(TiposCatalogo.MetodoPago, "TARJETA_CREDITO", "Tarjeta de crédito"); credito.activo = true; yield return credito;
            var debito = C(TiposCatalogo.MetodoPago, "TARJETA_DEBITO", "Tarjeta de débito"); debito.activo = true; yield return debito;

            var visa = C(TiposCatalogo.MarcaTarjeta, "VISA", "Visa");
            visa.activa = true; visa.longitudNumero = 16; visa.longitudCodigoSeguridad = 3; yield return visa;
            var amex = C(TiposCatalogo.MarcaTarjeta, "AMEX", "American Express");
            amex.activa = true; amex.longitudNumero = 15; amex.longitudCodigoSeguridad = 4; yield return amex;

            foreach (var (codigo, ocupa) in new[] { (EstadosAsignacion.Pendiente, true), (EstadosAsignacion.Confirmada, true),
                                                   (EstadosAsignacion.Cancelada, false), (EstadosAsignacion.Liberada, false) })
            {
                var c = C(TiposCatalogo.EstadoAsignacion, codigo, codigo);
                c.ocupaInventario = ocupa;
                yield return c;
            }
        }
    }
}
