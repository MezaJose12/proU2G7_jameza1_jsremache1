using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Services
{
    // Resultado de evaluar si una reserva se puede cancelar (se muestra antes de confirmar, RG-19)
    public class EvaluacionCancelacion
    {
        public bool Permitida { get; set; }
        public string Motivo { get; set; } = "";
        public int PorcentajeReembolso { get; set; }
        public decimal ImporteReembolso { get; set; }
        public bool EsPagada { get; set; }
    }

    // DP-08: cancelacion de la reserva completa usando SOLO estados existentes
    // (se elimino el estado SOLICITUD_CANCELACION de la version SQL).
    public class CancelacionService
    {
        private readonly AerolineaMongoContext _db;
        private readonly DisponibilidadService _disponibilidad;
        private readonly ComprobanteService _comprobantes;
        private readonly IRelojOperacion _reloj;
        private readonly IAuditoriaService _auditoria;
        private readonly PoliticasOptions _politicas;

        public CancelacionService(AerolineaMongoContext db, DisponibilidadService disponibilidad, ComprobanteService comprobantes,
            IRelojOperacion reloj, IAuditoriaService auditoria, IOptions<PoliticasOptions> politicas)
        {
            _db = db;
            _disponibilidad = disponibilidad;
            _comprobantes = comprobantes;
            _reloj = reloj;
            _auditoria = auditoria;
            _politicas = politicas.Value;
        }

        // esCounter: el rol Counter solo cancela reservas PENDIENTE (DP-13)
        public async Task<EvaluacionCancelacion> EvaluarAsync(Reserva reserva, bool esCounter)
        {
            var ev = new EvaluacionCancelacion();

            if (reserva.estado is EstadosReserva.Cancelada or EstadosReserva.Expirada)
            {
                ev.Motivo = "La reserva ya está cancelada o expirada.";
                return ev;
            }

            var asignaciones = await _db.Asignaciones.Find(a => a.reservaId == reserva._id).ToListAsync();
            if (asignaciones.Any(a => a.checkIn?.estado == EstadosCheckIn.Completado))
            {
                ev.Motivo = "No se puede cancelar una reserva con check-in realizado.";
                return ev;
            }

            if (reserva.estado == EstadosReserva.Pendiente)
            {
                ev.Permitida = true;
                ev.Motivo = "Reserva pendiente de pago: se cancela sin penalización.";
                return ev;
            }

            // Reserva CONFIRMADA (pagada)
            ev.EsPagada = true;
            if (esCounter)
            {
                ev.Motivo = "El counter no puede cancelar compras pagadas; la cancelación la realiza el titular.";
                return ev;
            }

            var compra = await _db.Compras.Find(c => c.reservaId == reserva._id && c.estado == EstadosCompra.Pagada).FirstOrDefaultAsync();
            var vuelos = await _db.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, asignaciones.Select(a => a.vueloId).Distinct())).ToListAsync();
            if (compra == null || vuelos.Count == 0)
            {
                ev.Motivo = "La reserva no tiene una compra pagada que se pueda cancelar.";
                return ev;
            }

            var horasRestantes = (vuelos.Min(HorarioVuelo.Salida) - _reloj.Ahora).TotalHours;
            if (horasRestantes < _politicas.CancelacionAnticipacionMinimaHoras)
            {
                ev.Motivo = $"Una compra pagada solo se cancela con al menos {_politicas.CancelacionAnticipacionMinimaHoras} horas de anticipación a la salida del primer tramo.";
                return ev;
            }

            ev.Permitida = true;
            ev.PorcentajeReembolso = horasRestantes > _politicas.CancelacionReembolsoCompletoDesdeHoras
                ? 100 : Math.Clamp(_politicas.CancelacionReembolsoParcialPorcentaje, 0, 100);
            // Los importes se guardan como enteros en la BD: el reembolso se redondea al dolar
            ev.ImporteReembolso = Math.Round(compra.importe * ev.PorcentajeReembolso / 100m, 0, MidpointRounding.AwayFromZero);
            ev.Motivo = $"Reembolso simulado del {ev.PorcentajeReembolso} %: {ev.ImporteReembolso:N2} {compra.moneda} (nota de crédito académica, sin movimiento de dinero).";
            return ev;
        }

        public async Task<ResultadoOperacion> CancelarAsync(string reservaId, string usuarioId, string usuarioNombre, bool esCounter, bool puedeVerTodas)
        {
            var r = new ResultadoOperacion();
            await _disponibilidad.ExpirarReservasVencidasAsync();

            var reserva = await _db.Reservas.Find(x => x._id == reservaId).FirstOrDefaultAsync();
            if (reserva == null || (!puedeVerTodas && reserva.usuarioId != usuarioId))
                return r.Error("No se encontró la reserva.");

            var ev = await EvaluarAsync(reserva, esCounter);
            if (!ev.Permitida) return r.Error(ev.Motivo);

            var ahora = _reloj.Ahora;
            var estadoAnterior = reserva.estado;

            // 1. La reserva cambia de estado de forma condicional (evita doble cancelacion)
            var cambio = await _db.Reservas.UpdateOneAsync(
                x => x._id == reservaId && x.estado == estadoAnterior,
                Builders<Reserva>.Update.Set(x => x.estado, EstadosReserva.Cancelada).Set(x => x.fechaExpiracion, null));
            if (cambio.ModifiedCount == 0) return r.Error("La reserva cambió de estado. Actualice la página.");

            // 2. Se liberan los asientos (RN: el inventario se recalcula al consultar)
            await _db.Asignaciones.UpdateManyAsync(
                Builders<Asignacion>.Filter.Eq(a => a.reservaId, reservaId)
                & Builders<Asignacion>.Filter.In(a => a.estado, EstadosAsignacion.Ocupan),
                Builders<Asignacion>.Update.Set(a => a.estado, EstadosAsignacion.Cancelada));

            // 3. La compra se anula; si estaba pagada, el pago aprobado pasa a REVERSADO y se emite la nota de credito
            var compra = await _db.Compras.Find(c => c.reservaId == reservaId && c.estado != EstadosCompra.Anulada).FirstOrDefaultAsync();
            if (compra != null)
            {
                var update = Builders<Compra>.Update.Set(c => c.estado, EstadosCompra.Anulada);
                if (estadoAnterior == EstadosReserva.Confirmada)
                {
                    await _db.Compras.UpdateOneAsync(
                        Builders<Compra>.Filter.Eq(c => c._id, compra._id)
                        & Builders<Compra>.Filter.ElemMatch(c => c.pagos, p => p.estado == EstadosPago.Aprobado),
                        Builders<Compra>.Update.Set("pagos.$.estado", EstadosPago.Reversado));
                }
                await _db.Compras.UpdateOneAsync(c => c._id == compra._id, update);

                if (estadoAnterior == EstadosReserva.Confirmada && ev.ImporteReembolso > 0)
                {
                    var nota = await _comprobantes.EmitirAsync(compra._id, TiposComprobante.NotaCredito, ahora);
                    r.Mensaje = $"Reserva {reserva.codigoReserva} cancelada. {ev.Motivo} Nota de crédito {nota}.";
                }
            }

            r.Mensaje ??= $"Reserva {reserva.codigoReserva} cancelada; los asientos quedaron disponibles.";
            _auditoria.Registrar(usuarioNombre, "CancelarReserva", "reservas", reservaId, "OK " + estadoAnterior + " -> CANCELADA");
            return r;
        }
    }
}
