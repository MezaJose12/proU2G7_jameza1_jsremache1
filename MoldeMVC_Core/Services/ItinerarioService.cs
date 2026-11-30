using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Services
{
    // Producto vendible: un vuelo directo o la ida / el regreso de un itinerario (DP-09)
    public class ProductoViaje
    {
        public string Tipo { get; set; } = "DIRECTO";            // DIRECTO | IDA | REGRESO
        public string? ItinerarioId { get; set; }
        public string? ItinerarioNombre { get; set; }
        public List<Vuelo> Tramos { get; set; } = new();

        public Vuelo Primero => Tramos[0];
        public Vuelo Ultimo => Tramos[^1];
        public string RutaTexto => string.Join(" → ", Tramos.Select(t => t.ruta.origen.codigoIATA).Append(Ultimo.ruta.destino.codigoIATA));
        public decimal PrecioPorPasajero => Tramos.Sum(t => t.ruta.tarifaReferencial);
        public int AsientosDisponibles { get; set; }
        public string Clave => string.Join(",", Tramos.Select(t => t._id));
    }

    // Reglas de itinerarios: venta solo por ida o regreso completos (DP-09) y conexiones (DP-10)
    public class ItinerarioService
    {
        private readonly AerolineaMongoContext _db;
        private readonly PoliticasOptions _politicas;

        public ItinerarioService(AerolineaMongoContext db, IOptions<PoliticasOptions> politicas)
        {
            _db = db;
            _politicas = politicas.Value;
        }

        // Itinerarios ACTIVOS que contienen alguno de los vuelos
        public async Task<List<Itinerario>> ItinerariosActivosConVuelosAsync(IEnumerable<string> vueloIds)
        {
            var ids = vueloIds.ToList();
            return await _db.Itinerarios
                .Find(Builders<Itinerario>.Filter.Eq(i => i.estado, EstadosItinerario.Activo)
                    & Builders<Itinerario>.Filter.ElemMatch(i => i.tramos, Builders<TramoItinerario>.Filter.In(t => t.vueloId, ids)))
                .ToListAsync();
        }

        // DP-09: divide un itinerario de 4 tramos en ida (orden 1-2) y regreso (orden 3-4).
        // Un itinerario de 2 tramos es un solo producto (ida).
        public static List<(string Tipo, List<TramoItinerario> Tramos)> Partes(Itinerario itinerario)
        {
            var ordenados = itinerario.tramos.OrderBy(t => t.orden).ToList();
            if (ordenados.Count == 4)
            {
                return new()
                {
                    ("IDA", ordenados.Take(2).ToList()),
                    ("REGRESO", ordenados.Skip(2).ToList())
                };
            }
            return new() { ("IDA", ordenados) };
        }

        // Un tramo "con escala" es el que lleva de un origen a un destino distinto pasando por otro aeropuerto
        // (ida o regreso de Galapagos). Los itinerarios de ida y vuelta directos (UIO->MEC->UIO) no tienen escala:
        // sus vuelos se siguen vendiendo por separado (DP-09).
        public static bool EsConEscala(List<Vuelo> vuelos) =>
            vuelos.Count > 1 && vuelos[0].ruta.origen.codigoIATA != vuelos[^1].ruta.destino.codigoIATA;

        // Partes con escala de los itinerarios activos, con sus vuelos cargados
        private async Task<List<(Itinerario Itinerario, string Tipo, List<Vuelo> Vuelos)>> PartesConEscalaAsync(List<Itinerario> itinerarios)
        {
            var ids = itinerarios.SelectMany(i => i.tramos.Select(t => t.vueloId)).Distinct().ToList();
            var porId = (await _db.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, ids)).ToListAsync()).ToDictionary(v => v._id);
            var partes = new List<(Itinerario, string, List<Vuelo>)>();
            foreach (var itinerario in itinerarios)
                foreach (var (tipo, tramos) in Partes(itinerario))
                {
                    if (!tramos.All(t => porId.ContainsKey(t.vueloId))) continue;
                    var vuelos = tramos.Select(t => porId[t.vueloId]).ToList();
                    if (EsConEscala(vuelos)) partes.Add((itinerario, tipo, vuelos));
                }
            return partes;
        }

        // Verifica que los vuelos pedidos formen un producto vendible.
        // - Si ningun vuelo pertenece a un itinerario activo: se vende como directo (un solo vuelo).
        // - Si pertenece: deben pedirse exactamente los tramos de la ida o del regreso (RG-22).
        public async Task<ResultadoOperacion<ProductoViaje>> ValidarProductoAsync(List<Vuelo> vuelos)
        {
            var r = new ResultadoOperacion<ProductoViaje>();
            if (vuelos.Count == 0) return r.Error("Seleccione un vuelo.");

            var pedidos = vuelos.Select(v => v._id).ToHashSet();
            var partes = (await PartesConEscalaAsync(await ItinerariosActivosConVuelosAsync(pedidos)))
                .Where(p => p.Vuelos.Any(v => pedidos.Contains(v._id))).ToList();

            if (partes.Count == 0)
            {
                if (vuelos.Count > 1)
                    return r.Error("Los vuelos directos se reservan de uno en uno.");
                r.Valor = new ProductoViaje { Tipo = "DIRECTO", Tramos = vuelos };
                return r;
            }

            foreach (var (itinerario, tipo, tramos) in partes)
            {
                if (tramos.Select(t => t._id).ToHashSet().SetEquals(pedidos))
                {
                    var conexion = ValidarConexiones(tramos);
                    if (!conexion.Exito) return r.Error(conexion.Errores[0].Mensaje);

                    r.Valor = new ProductoViaje
                    {
                        Tipo = tipo,
                        ItinerarioId = itinerario._id,
                        ItinerarioNombre = itinerario.nombre,
                        Tramos = tramos
                    };
                    return r;
                }
            }

            return r.Error("Este tramo forma parte de un itinerario con escala y solo se vende como viaje completo (ida o regreso).");
        }

        // DP-10: tramos consecutivos del mismo dia, continuidad de aeropuerto y conexion minima.
        // Tambien RG-25: un itinerario con un tramo cancelado no se vende.
        public ResultadoOperacion ValidarConexiones(List<Vuelo> tramos)
        {
            var r = new ResultadoOperacion();
            if (tramos.Any(t => t.estado == EstadosVuelo.Cancelado))
                return r.Error("Uno de los tramos del itinerario está cancelado; el itinerario no se puede vender.");

            for (var i = 1; i < tramos.Count; i++)
            {
                var anterior = tramos[i - 1];
                var siguiente = tramos[i];

                if (anterior.fechaOperacion.Date != siguiente.fechaOperacion.Date)
                    r.Error($"Los tramos {anterior.RutaTexto} y {siguiente.RutaTexto} no son del mismo día.");

                if (anterior.ruta.destino.codigoIATA != siguiente.ruta.origen.codigoIATA)
                    r.Error($"El tramo {siguiente.RutaTexto} no sale del aeropuerto donde llega {anterior.RutaTexto}.");

                var espera = HorarioVuelo.Salida(siguiente) - HorarioVuelo.Llegada(anterior);
                if (espera.TotalMinutes < _politicas.ConexionMinimaMinutos)
                    r.Error($"La conexión en {anterior.ruta.destino.localidad} tiene {(int)espera.TotalMinutes} minutos; el mínimo es {_politicas.ConexionMinimaMinutos}.");
            }
            return r;
        }

        // Productos de itinerario (ida/regreso) que salen de "origen" y llegan a "destino" en "fecha"
        public async Task<List<ProductoViaje>> BuscarProductosItinerarioAsync(string origenIata, string destinoIata, DateTime fecha)
        {
            var dia = DateTime.SpecifyKind(fecha.Date, DateTimeKind.Utc);
            var vuelosDia = await _db.Vuelos.Find(v => v.fechaOperacion == dia).ToListAsync();
            if (vuelosDia.Count == 0) return new();

            var partes = await PartesConEscalaAsync(await ItinerariosActivosConVuelosAsync(vuelosDia.Select(v => v._id)));
            var productos = new List<ProductoViaje>();
            foreach (var (itinerario, tipo, vuelos) in partes)
            {
                if (vuelos[0].fechaOperacion != dia) continue;
                if (vuelos[0].ruta.origen.codigoIATA != origenIata || vuelos[^1].ruta.destino.codigoIATA != destinoIata) continue;
                if (!ValidarConexiones(vuelos).Exito) continue;

                productos.Add(new ProductoViaje
                {
                    Tipo = tipo,
                    ItinerarioId = itinerario._id,
                    ItinerarioNombre = itinerario.nombre,
                    Tramos = vuelos
                });
            }
            return productos;
        }

        // Ids de los vuelos que son tramos de un viaje con escala activo (no se ofrecen como tramos sueltos, RG-22)
        public async Task<HashSet<string>> VuelosEnItinerarioActivoAsync(IEnumerable<string> vueloIds)
        {
            var partes = await PartesConEscalaAsync(await ItinerariosActivosConVuelosAsync(vueloIds));
            return partes.SelectMany(p => p.Vuelos.Select(v => v._id)).ToHashSet();
        }

        // DP-10: reservas activas afectadas por un vuelo cancelado (cola de revision calculada, sin tabla nueva)
        public async Task<List<Reserva>> ReservasAfectadasPorCancelacionesAsync()
        {
            var cancelados = await _db.Vuelos.Find(v => v.estado == EstadosVuelo.Cancelado).Project(v => v._id).ToListAsync();
            if (cancelados.Count == 0) return new();

            var reservaIds = await _db.Asignaciones
                .Find(Builders<Asignacion>.Filter.In(a => a.vueloId, cancelados)
                    & Builders<Asignacion>.Filter.In(a => a.estado, EstadosAsignacion.Ocupan))
                .Project(a => a.reservaId)
                .ToListAsync();

            return await _db.Reservas
                .Find(Builders<Reserva>.Filter.In(r => r._id, reservaIds.Distinct())
                    & Builders<Reserva>.Filter.In(r => r.estado, new[] { EstadosReserva.Pendiente, EstadosReserva.Confirmada }))
                .ToListAsync();
        }
    }
}
