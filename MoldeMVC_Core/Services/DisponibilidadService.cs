using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Services
{
    // Reglas de inventario de asientos: expiracion de reservas (DP-07), ocupacion,
    // mapa de asientos (DP-11) y si un vuelo se puede vender (DP-02).
    public class DisponibilidadService
    {
        private readonly AerolineaMongoContext _db;
        private readonly IRelojOperacion _reloj;
        private readonly PoliticasOptions _politicas;

        public DisponibilidadService(AerolineaMongoContext db, IRelojOperacion reloj, IOptions<PoliticasOptions> politicas)
        {
            _db = db;
            _reloj = reloj;
            _politicas = politicas.Value;
        }

        // DP-07: sin tareas en segundo plano, la expiracion se aplica al consultar.
        // Reserva PENDIENTE vencida -> EXPIRADA; sus asignaciones PENDIENTE -> LIBERADA.
        public async Task<int> ExpirarReservasVencidasAsync()
        {
            var ahora = _reloj.Ahora;
            var filtro = Builders<Reserva>.Filter.Eq(r => r.estado, EstadosReserva.Pendiente)
                       & Builders<Reserva>.Filter.Ne(r => r.fechaExpiracion, null)
                       & Builders<Reserva>.Filter.Lte(r => r.fechaExpiracion, ahora);

            var vencidas = await _db.Reservas.Find(filtro).Project(r => r._id).ToListAsync();
            if (vencidas.Count == 0) return 0;

            // Primero se liberan los asientos y luego se marca la reserva: si algo falla a mitad,
            // la siguiente consulta vuelve a encontrar la reserva PENDIENTE vencida y repite el paso.
            await _db.Asignaciones.UpdateManyAsync(
                Builders<Asignacion>.Filter.In(a => a.reservaId, vencidas)
                & Builders<Asignacion>.Filter.Eq(a => a.estado, EstadosAsignacion.Pendiente),
                Builders<Asignacion>.Update.Set(a => a.estado, EstadosAsignacion.Liberada));

            await _db.Reservas.UpdateManyAsync(
                Builders<Reserva>.Filter.In(r => r._id, vencidas) & Builders<Reserva>.Filter.Eq(r => r.estado, EstadosReserva.Pendiente),
                Builders<Reserva>.Update.Set(r => r.estado, EstadosReserva.Expirada));

            return vencidas.Count;
        }

        // Asignaciones que ocupan asiento en los vuelos indicados (PENDIENTE y CONFIRMADA)
        public async Task<List<Asignacion>> AsignacionesQueOcupanAsync(IEnumerable<string> vueloIds)
        {
            var ids = vueloIds.Distinct().ToList();
            return await _db.Asignaciones
                .Find(Builders<Asignacion>.Filter.In(a => a.vueloId, ids)
                    & Builders<Asignacion>.Filter.In(a => a.estado, EstadosAsignacion.Ocupan))
                .ToListAsync();
        }

        // DP-02: un vuelo se vende si esta PROGRAMADO o CONFIRMADO, tiene aeronave DISPONIBLE y aun no sale
        public async Task<string?> MotivoNoVendibleAsync(Vuelo vuelo)
        {
            if (!EstadosVuelo.Vendibles.Contains(vuelo.estado))
                return $"El vuelo {vuelo.RutaTexto} del {vuelo.FechaTexto} no está disponible para la venta.";
            if (vuelo.aeronave == null)
                return $"El vuelo {vuelo.RutaTexto} del {vuelo.FechaTexto} aún no tiene aeronave asignada.";
            if (HorarioVuelo.Salida(vuelo) <= _reloj.Ahora)
                return $"El vuelo {vuelo.RutaTexto} del {vuelo.FechaTexto} ya salió o está por salir.";

            var aeronave = await _db.Aeronaves.Find(a => a._id == vuelo.aeronave.aeronaveId).FirstOrDefaultAsync();
            if (aeronave == null || aeronave.estado != EstadosAeronave.Disponible)
                return $"La aeronave del vuelo {vuelo.RutaTexto} no está disponible.";

            return null;
        }

        // Capacidad efectiva: la de la aeronave, nunca mayor que el maximo de la flota (RT-01)
        public int Capacidad(Vuelo vuelo) =>
            Math.Min(vuelo.aeronave?.capacidadAsientos ?? 0, _politicas.CapacidadMaximaAsientos);

        // Mapa de asientos de un vuelo con su estado visual (DP-11, RG-27)
        public async Task<List<AsientoVuelo>> MapaAsientosAsync(Vuelo vuelo)
        {
            if (vuelo.aeronave == null) return new List<AsientoVuelo>();

            var aeronave = await _db.Aeronaves.Find(a => a._id == vuelo.aeronave.aeronaveId).FirstOrDefaultAsync();
            if (aeronave == null) return new List<AsientoVuelo>();

            var ocupan = await AsignacionesQueOcupanAsync(new[] { vuelo._id });
            var estadoPorAsiento = ocupan
                .GroupBy(a => a.numeroAsiento)
                .ToDictionary(g => g.Key, g => g.Any(a => a.estado == EstadosAsignacion.Confirmada)
                    ? EstadosAsignacion.Confirmada : EstadosAsignacion.Pendiente);

            return aeronave.asientos
                .OrderBy(a => a.numeroAsiento)
                .Select(a => new AsientoVuelo
                {
                    Numero = a.numeroAsiento,
                    Codigo = a.codigo,
                    Fila = a.fila,
                    Lado = a.lado,
                    Ubicacion = a.ubicacion,
                    EstadoAsignacion = estadoPorAsiento.GetValueOrDefault(a.numeroAsiento)
                })
                .ToList();
        }
    }
}
