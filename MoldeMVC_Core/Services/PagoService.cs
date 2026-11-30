using System.Globalization;
using System.Text.RegularExpressions;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Services
{
    // MOD-06 / DP-06: pago simulado. Aprueba salvo que el numero termine en 0000.
    public class PagoService
    {
        private static readonly Regex SoloLetras = new(@"^[\p{L} ]+$", RegexOptions.Compiled);

        private readonly AerolineaMongoContext _db;
        private readonly DisponibilidadService _disponibilidad;
        private readonly ComprobanteService _comprobantes;
        private readonly SecuenciaService _secuencias;
        private readonly IRelojOperacion _reloj;
        private readonly IAuditoriaService _auditoria;

        public PagoService(AerolineaMongoContext db, DisponibilidadService disponibilidad, ComprobanteService comprobantes,
            SecuenciaService secuencias, IRelojOperacion reloj, IAuditoriaService auditoria)
        {
            _db = db;
            _disponibilidad = disponibilidad;
            _comprobantes = comprobantes;
            _secuencias = secuencias;
            _reloj = reloj;
            _auditoria = auditoria;
        }

        // Validacion de servidor de los datos de la tarjeta contra el catalogo de marcas (RF-051)
        public async Task<ResultadoOperacion> ValidarAsync(DatosPago d)
        {
            var r = new ResultadoOperacion();
            d.NumeroTarjeta = (d.NumeroTarjeta ?? "").Replace(" ", "").Replace("-", "");
            d.NombreTitular = Regex.Replace((d.NombreTitular ?? "").Trim(), @"\s+", " ");

            var metodo = await _db.Catalogos.Find(c => c.tipo == TiposCatalogo.MetodoPago && c.codigo == d.MetodoPago && c.activo == true).FirstOrDefaultAsync();
            if (metodo == null) r.Error("Seleccione un método de pago activo.", nameof(DatosPago.MetodoPago));

            var marca = await _db.Catalogos.Find(c => c.tipo == TiposCatalogo.MarcaTarjeta && c.codigo == d.MarcaTarjeta && c.activa == true).FirstOrDefaultAsync();
            if (marca == null)
            {
                r.Error("Seleccione una marca de tarjeta activa.", nameof(DatosPago.MarcaTarjeta));
            }
            else
            {
                if (!d.NumeroTarjeta.All(char.IsDigit) || d.NumeroTarjeta.Length != marca.longitudNumero)
                    r.Error($"El número de {marca.descripcion} debe tener {marca.longitudNumero} dígitos.", nameof(DatosPago.NumeroTarjeta));
                if (string.IsNullOrEmpty(d.CodigoSeguridad) || !d.CodigoSeguridad.All(char.IsDigit) || d.CodigoSeguridad.Length != marca.longitudCodigoSeguridad)
                    r.Error($"El código de seguridad debe tener {marca.longitudCodigoSeguridad} dígitos.", nameof(DatosPago.CodigoSeguridad));
            }

            if (!DateTime.TryParseExact(d.Vencimiento, "MM/yy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var venc)
                || venc.AddMonths(1) <= _reloj.Ahora.Date)
                r.Error("La tarjeta debe tener un vencimiento válido y no vencido.", nameof(DatosPago.Vencimiento));

            if (!SoloLetras.IsMatch(d.NombreTitular))
                r.Error("Use solo letras y espacios en el nombre del titular.", nameof(DatosPago.NombreTitular));

            return r;
        }

        public async Task<ResultadoOperacion<Compra>> PagarAsync(string reservaId, string usuarioId, string usuarioNombre, bool puedeVerTodas, DatosPago datos)
        {
            var r = new ResultadoOperacion<Compra>();
            var validacion = await ValidarAsync(datos);
            foreach (var e in validacion.Errores) r.Error(e.Mensaje, e.Campo);
            if (!r.Exito) return r;

            // RG-13: antes de cobrar se aplican las expiraciones (DP-07)
            await _disponibilidad.ExpirarReservasVencidasAsync();

            var reserva = await _db.Reservas.Find(x => x._id == reservaId).FirstOrDefaultAsync();
            if (reserva == null || (!puedeVerTodas && reserva.usuarioId != usuarioId))
                return r.Error("No se encontró la reserva.");

            var compra = await _db.Compras.Find(c => c.reservaId == reservaId && c.estado != EstadosCompra.Anulada)
                .SortByDescending(c => c.fechaCompra).FirstOrDefaultAsync();

            // RF-034 / RG-14: una compra ya pagada no se cobra otra vez
            if (compra?.estado == EstadosCompra.Pagada)
            {
                r.Valor = compra;
                r.Mensaje = "Esta reserva ya estaba pagada. No se registró un nuevo cobro.";
                return r;
            }
            if (reserva.estado != EstadosReserva.Pendiente)
                return r.Error(reserva.estado == EstadosReserva.Expirada
                    ? "La reserva venció y sus asientos fueron liberados. Realice una nueva reserva."
                    : "Solo se puede pagar una reserva pendiente.");
            if (compra == null)
                return r.Error("La reserva no tiene una compra pendiente. Realice una nueva reserva.");

            // RG-09: el importe lo calcula el servidor con los tramos de la reserva
            var asignaciones = await _db.Asignaciones
                .Find(a => a.reservaId == reservaId && a.estado == EstadosAsignacion.Pendiente).ToListAsync();
            if (asignaciones.Count == 0) return r.Error("La reserva ya no tiene asientos retenidos.");
            var importe = asignaciones.Sum(a => a.importeTramo);

            var aprobado = !datos.NumeroTarjeta.EndsWith("0000", StringComparison.Ordinal);
            var ahora = _reloj.Ahora;

            var pago = await _secuencias.ConSiguienteAsync(Secuencias.Pago, idSql => Task.FromResult(new PagoCompra
            {
                idSql = idSql,
                fechaPago = ahora,
                importe = importe,
                estado = aprobado ? EstadosPago.Aprobado : EstadosPago.Rechazado,
                metodoPago = datos.MetodoPago,
                marcaTarjeta = datos.MarcaTarjeta,
                ultimosCuatroDigitos = datos.NumeroTarjeta[^4..],   // nunca el numero completo, ni CVV ni vencimiento
                nombreTitular = datos.NombreTitular.ToUpperInvariant(),
                codigoOperacion = $"SIM-{reserva.codigoReserva}-{(compra.pagos.Count + 1).ToString("D2", CultureInfo.InvariantCulture)}",
                esSimulado = true,
                mensajeResultado = aprobado
                    ? "Pago simulado aprobado; no se realizó ningún cobro."
                    : "Pago simulado rechazado por la regla de prueba DP-06 (número terminado en 0000)."
            }));

            // Se "aparta" la reserva quitando temporalmente su fecha de expiracion (condicional y atomico):
            // asi la expiracion automatica no la libera mientras se procesa el pago.
            var expiracionOriginal = reserva.fechaExpiracion;
            var apartada = await _db.Reservas.UpdateOneAsync(
                x => x._id == reservaId && x.estado == EstadosReserva.Pendiente && x.fechaExpiracion > ahora,
                Builders<Reserva>.Update.Set(x => x.fechaExpiracion, null));
            if (apartada.ModifiedCount == 0)
                return r.Error("La reserva venció o cambió de estado mientras se procesaba el pago. Revise «Mis reservas».");

            // Escritura condicional y atomica: solo si la compra sigue PENDIENTE (evita doble aprobacion)
            var update = Builders<Compra>.Update.Push(c => c.pagos, pago).Set(c => c.importe, importe);
            if (aprobado) update = update.Set(c => c.estado, EstadosCompra.Pagada);
            var resultado = await _db.Compras.UpdateOneAsync(
                c => c._id == compra._id && c.estado == EstadosCompra.Pendiente, update);

            // Si el pago no se aprobo (o no se registro), la reserva vuelve a tener su vencimiento
            if (!aprobado || resultado.ModifiedCount == 0)
                await _db.Reservas.UpdateOneAsync(
                    x => x._id == reservaId && x.estado == EstadosReserva.Pendiente,
                    Builders<Reserva>.Update.Set(x => x.fechaExpiracion, expiracionOriginal));

            if (resultado.ModifiedCount == 0)
            {
                r.Valor = await _db.Compras.Find(c => c._id == compra._id).FirstAsync();
                r.Mensaje = "La compra ya fue procesada por otra solicitud. No se registró un nuevo cobro.";
                return r;
            }

            if (!aprobado)
            {
                _auditoria.Registrar(usuarioNombre, "Pagar", "compras", compra._id, "RECHAZADO " + pago.codigoOperacion);
                return r.Error("Pago rechazado por la simulación. La reserva sigue pendiente; puede intentarlo de nuevo con otra tarjeta de prueba.");
            }

            // RG-15: con el pago aprobado, se confirman reserva y asientos
            await _db.Asignaciones.UpdateManyAsync(
                a => a.reservaId == reservaId && a.estado == EstadosAsignacion.Pendiente,
                Builders<Asignacion>.Update.Set(a => a.estado, EstadosAsignacion.Confirmada));
            await _db.Reservas.UpdateOneAsync(
                x => x._id == reservaId,
                Builders<Reserva>.Update.Set(x => x.estado, EstadosReserva.Confirmada).Set(x => x.fechaExpiracion, null));

            var numero = await _comprobantes.EmitirAsync(compra._id, TiposComprobante.Factura, ahora);
            _auditoria.Registrar(usuarioNombre, "Pagar", "compras", compra._id, "APROBADO " + pago.codigoOperacion);

            r.Valor = await _db.Compras.Find(c => c._id == compra._id).FirstAsync();
            r.Mensaje = $"Pago simulado aprobado. Comprobante académico {numero}. No se realizó ningún cobro real.";
            return r;
        }
    }
}
