using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Services
{
    // Consultas de lectura que arman las vistas de reservas y comprobantes (pantallas 12 a 16 y 20).
    // Une documentos de varias colecciones por sus referencias ObjectId.
    public class ConsultaReservasService
    {
        private readonly AerolineaMongoContext _db;
        private readonly IRelojOperacion _reloj;

        public ConsultaReservasService(AerolineaMongoContext db, IRelojOperacion reloj)
        {
            _db = db;
            _reloj = reloj;
        }

        public async Task<ReservaDetalle?> DetalleAsync(string reservaId)
        {
            if (!ObjectId.TryParse(reservaId, out _)) return null;
            var reserva = await _db.Reservas.Find(r => r._id == reservaId).FirstOrDefaultAsync();
            if (reserva == null) return null;

            var asignaciones = await _db.Asignaciones.Find(a => a.reservaId == reservaId).ToListAsync();
            var pasajeros = (await _db.Pasajeros.Find(Builders<Pasajero>.Filter.In(p => p._id, asignaciones.Select(a => a.pasajeroId).Distinct())).ToListAsync())
                .ToDictionary(p => p._id);
            var vuelos = (await _db.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, asignaciones.Select(a => a.vueloId).Distinct())).ToListAsync())
                .ToDictionary(v => v._id);
            var codigos = await CodigosAsientoAsync(vuelos.Values);

            var compra = await _db.Compras.Find(c => c.reservaId == reservaId)
                .SortByDescending(c => c.fechaCompra).FirstOrDefaultAsync();

            var detalle = new ReservaDetalle
            {
                Reserva = reserva,
                Compra = compra,
                Asignaciones = asignaciones
                    .Select(a =>
                    {
                        var vuelo = vuelos.GetValueOrDefault(a.vueloId);
                        return new AsignacionDetalle
                        {
                            Asignacion = a,
                            Pasajero = pasajeros.GetValueOrDefault(a.pasajeroId),
                            Vuelo = vuelo,
                            CodigoAsiento = vuelo?.aeronave != null && codigos.TryGetValue((vuelo.aeronave.aeronaveId, a.numeroAsiento), out var c) ? c : "#" + a.numeroAsiento
                        };
                    })
                    .OrderBy(x => x.Vuelo == null ? DateTime.MaxValue : HorarioVuelo.Salida(x.Vuelo))
                    .ThenBy(x => x.Pasajero?.apellidos)
                    .ToList()
            };

            detalle.PuedePagar = reserva.estado == EstadosReserva.Pendiente
                && reserva.fechaExpiracion > _reloj.Ahora
                && compra?.estado == EstadosCompra.Pendiente;
            return detalle;
        }

        public async Task<List<ReservaResumen>> ResumenesAsync(List<Reserva> reservas)
        {
            var ids = reservas.Select(r => r._id).ToList();
            var asignaciones = await _db.Asignaciones.Find(Builders<Asignacion>.Filter.In(a => a.reservaId, ids)).ToListAsync();
            var vuelos = (await _db.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, asignaciones.Select(a => a.vueloId).Distinct())).ToListAsync())
                .ToDictionary(v => v._id);
            var compras = await _db.Compras.Find(Builders<Compra>.Filter.In(c => c.reservaId, ids)).ToListAsync();

            return reservas.Select(r =>
            {
                var propias = asignaciones.Where(a => a.reservaId == r._id).ToList();
                var tramos = propias.Select(a => vuelos.GetValueOrDefault(a.vueloId)).Where(v => v != null).Distinct()
                    .OrderBy(v => HorarioVuelo.Salida(v!)).ToList();
                return new ReservaResumen
                {
                    Reserva = r,
                    RutaTexto = tramos.Count == 0 ? "—"
                        : string.Join(" → ", tramos.Select(t => t!.ruta.origen.codigoIATA).Append(tramos[^1]!.ruta.destino.codigoIATA)),
                    Salida = tramos.Count == 0 ? null : HorarioVuelo.Salida(tramos[0]!),
                    Pasajeros = propias.Select(a => a.pasajeroId).Distinct().Count(),
                    Total = propias.Sum(a => a.importeTramo),
                    EstadoCompra = compras.Where(c => c.reservaId == r._id).OrderByDescending(c => c.fechaCompra).FirstOrDefault()?.estado
                };
            }).ToList();
        }

        // (aeronaveId, numeroAsiento) -> codigo (1D, 2I, ...) segun la aeronave de cada vuelo
        private async Task<Dictionary<(string, int), string>> CodigosAsientoAsync(IEnumerable<Vuelo> vuelos)
        {
            var aeronaveIds = vuelos.Where(v => v.aeronave != null).Select(v => v.aeronave!.aeronaveId).Distinct().ToList();
            var aeronaves = await _db.Aeronaves.Find(Builders<Aeronave>.Filter.In(a => a._id, aeronaveIds)).ToListAsync();
            return aeronaves.SelectMany(a => a.asientos.Select(s => (Clave: (a._id, s.numeroAsiento), s.codigo)))
                .ToDictionary(x => x.Clave, x => x.codigo);
        }

        // Comprobantes visibles para el usuario (RF-033 / RF-034: solo los propios, salvo personal autorizado)
        public async Task<List<ComprobanteVista>> ComprobantesAsync(string usuarioId, bool todos)
        {
            var reservas = todos
                ? await _db.Reservas.Find(Builders<Reserva>.Filter.Empty).ToListAsync()
                : await _db.Reservas.Find(r => r.usuarioId == usuarioId).ToListAsync();
            var porId = reservas.ToDictionary(r => r._id);
            var compras = await _db.Compras.Find(Builders<Compra>.Filter.In(c => c.reservaId, porId.Keys)).ToListAsync();

            return compras
                .SelectMany(c => c.comprobantes.Select(x => new ComprobanteVista { Compra = c, Comprobante = x, Reserva = porId[c.reservaId] }))
                .OrderByDescending(v => v.Comprobante.fechaEmision)
                .ToList();
        }
    }
}
