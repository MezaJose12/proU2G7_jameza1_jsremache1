using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Services
{
    // MOD-07 / DP-12: check-in embebido en asignaciones.checkIn
    public class CheckInService
    {
        private readonly AerolineaMongoContext _db;
        private readonly DisponibilidadService _disponibilidad;
        private readonly SecuenciaService _secuencias;
        private readonly IRelojOperacion _reloj;
        private readonly IAuditoriaService _auditoria;
        private readonly PoliticasOptions _politicas;

        public CheckInService(AerolineaMongoContext db, DisponibilidadService disponibilidad, SecuenciaService secuencias,
            IRelojOperacion reloj, IAuditoriaService auditoria, IOptions<PoliticasOptions> politicas)
        {
            _db = db;
            _disponibilidad = disponibilidad;
            _secuencias = secuencias;
            _reloj = reloj;
            _auditoria = auditoria;
            _politicas = politicas.Value;
        }

        // Ventana del check-in calculada con la salida del primer tramo de la reserva (RG-28)
        public (DateTime Abre, DateTime Cierra) Ventana(DateTime salidaPrimerTramo) =>
            (salidaPrimerTramo.AddHours(-_politicas.CheckInAperturaHoras),
             salidaPrimerTramo.AddMinutes(-_politicas.CheckInCierreMinutos));

        public async Task<ResultadoOperacion<int>> RegistrarAsync(string codigoReserva, string numeroDocumento,
            string usuarioId, string usuarioNombre, bool puedeVerTodas)
        {
            var r = new ResultadoOperacion<int>();
            var codigo = (codigoReserva ?? "").Trim().ToUpperInvariant();
            var documento = (numeroDocumento ?? "").Trim().ToUpperInvariant();
            if (codigo.Length == 0) r.Error("Ingrese el código de reserva.", "CodigoReserva");
            if (documento.Length < 5 || documento.Length > 20) r.Error("Ingrese un número de documento válido.", "Documento");
            if (!r.Exito) return r;

            await _disponibilidad.ExpirarReservasVencidasAsync();

            // RF-035: reserva propia (o counter/administracion), CONFIRMADA y con compra PAGADA
            var reserva = await _db.Reservas.Find(x => x.codigoReserva == codigo).FirstOrDefaultAsync();
            if (reserva == null || (!puedeVerTodas && reserva.usuarioId != usuarioId) || reserva.estado != EstadosReserva.Confirmada)
                return r.Error("No se encontró una reserva confirmada y pagada con esos datos.");

            var pagada = await _db.Compras.Find(c => c.reservaId == reserva._id && c.estado == EstadosCompra.Pagada).AnyAsync();
            if (!pagada) return r.Error("No se encontró una reserva confirmada y pagada con esos datos.");

            var asignaciones = await _db.Asignaciones.Find(a => a.reservaId == reserva._id).ToListAsync();
            var pasajero = await _db.Pasajeros
                .Find(Builders<Pasajero>.Filter.In(p => p._id, asignaciones.Select(a => a.pasajeroId).Distinct())
                    & Builders<Pasajero>.Filter.Eq(p => p.numeroDocumento, documento))
                .FirstOrDefaultAsync();
            // RG-29: solo asignaciones CONFIRMADA del pasajero indicado
            var delPasajero = pasajero == null ? new List<Asignacion>()
                : asignaciones.Where(a => a.pasajeroId == pasajero._id && a.estado == EstadosAsignacion.Confirmada).ToList();
            if (delPasajero.Count == 0)
                return r.Error("El documento no corresponde a un pasajero confirmado de esa reserva.");

            // RG-28: ventana calculada con el primer tramo; cubre todos los tramos del itinerario
            var vuelos = await _db.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, asignaciones.Select(a => a.vueloId).Distinct())).ToListAsync();
            if (vuelos.Any(v => v.estado == EstadosVuelo.Cancelado))
                return r.Error("Uno de los vuelos de la reserva fue cancelado. Acérquese al counter.");
            var (abre, cierra) = Ventana(vuelos.Min(HorarioVuelo.Salida));
            var ahora = _reloj.Ahora;
            if (ahora < abre || ahora >= cierra)
                return r.Error($"El check-in está habilitado desde el {abre:dd/MM/yyyy HH:mm} hasta el {cierra:dd/MM/yyyy HH:mm}.");

            // RG-30: un check-in por asignacion. La escritura es condicional (checkIn == null): atomica.
            var registrados = 0;
            foreach (var asignacion in delPasajero.Where(a => a.checkIn == null))
            {
                var ok = await _secuencias.ConSiguienteAsync(Secuencias.CheckIn, async idSql =>
                {
                    var res = await _db.Asignaciones.UpdateOneAsync(
                        a => a._id == asignacion._id && a.checkIn == null && a.estado == EstadosAsignacion.Confirmada,
                        Builders<Asignacion>.Update.Set(a => a.checkIn, new CheckInAsignacion
                        {
                            idSql = idSql,
                            fechaRegistro = ahora,
                            estado = EstadosCheckIn.Completado
                        }));
                    return res.ModifiedCount == 1;
                });
                if (ok) registrados++;
            }

            if (registrados == 0)
                return r.Error($"{pasajero!.NombreCompleto} ya tenía el check-in registrado.");

            _auditoria.Registrar(usuarioNombre, "CheckIn", "asignaciones", reserva._id, $"OK {registrados} tramo(s)");
            r.Valor = registrados;
            r.Mensaje = $"Check-in registrado para {pasajero!.NombreCompleto} en {registrados} tramo(s).";
            return r;
        }
    }
}
