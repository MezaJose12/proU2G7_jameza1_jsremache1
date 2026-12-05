using AerolineaVIP.Pruebas.Infraestructura;
using Microsoft.AspNetCore.Mvc;
using MoldeMVC_Core.Controllers;
using MoldeMVC_Core.Models;
using static AerolineaVIP.Pruebas.Infraestructura.DatosPrueba;

namespace AerolineaVIP.Pruebas.Funcionales
{
    // ================================================================================
    //  MOD-07 / MOD-09 / MOD-10: cancelacion (DP-08), check-in (DP-12), counter (DP-13),
    //  reporte de ocupacion y trazabilidad
    //  CP-019, CP-020, CP-021, CP-023, CP-025, CP-032
    // ================================================================================
    public class CP05_CancelacionCheckInCounterTests
    {
        // ---------------------------------------------------------------- CP-019
        [Fact(DisplayName = "CP-019 Cancelación de reserva pendiente: se cancela sin penalización y libera los asientos")]
        public async Task CP019_CancelacionDeReservaPendiente()
        {
            await using var esc = await Escenario.CrearAsync();
            var r = await esc.ReservarAsync("cliente-1", esc.VueloGuayaquil, (1, 1));

            var cancelar = await esc.Cancelaciones().CancelarAsync(r.Valor!._id, "cliente-1", "cliente-1", esCounter: false, puedeVerTodas: false);

            Assert.True(cancelar.Exito, string.Join(" | ", cancelar.Errores.Select(e => e.Mensaje)));
            Assert.Equal(EstadosReserva.Cancelada, (await esc.ReservaAsync(r.Valor._id)).estado);
            Assert.All(await esc.AsignacionesDeAsync(r.Valor._id), a => Assert.Equal(EstadosAsignacion.Cancelada, a.estado));
            Assert.Equal(EstadosCompra.Anulada, (await esc.CompraDeAsync(r.Valor._id)).estado);
            Assert.True((await esc.ReservarAsync("cliente-2", esc.VueloGuayaquil, (2, 1))).Exito);   // asiento libre otra vez
        }

        [Fact(DisplayName = "CP-019 Cancelación de compra pagada con más de 48 h: reembolso del 100 % y nota de crédito")]
        public async Task CP019_CancelacionPagadaReembolsoCompleto()
        {
            await using var esc = await Escenario.CrearAsync();
            var reserva = await esc.ReservarYPagarAsync("cliente-1", esc.VueloGuayaquilJueves, (1, 1));   // sale en 72 h

            var ev = await esc.Cancelaciones().EvaluarAsync(reserva, esCounter: false);
            var cancelar = await esc.Cancelaciones().CancelarAsync(reserva._id, "cliente-1", "cliente-1", false, false);

            Assert.True(ev.Permitida);
            Assert.Equal(100, ev.PorcentajeReembolso);
            Assert.Equal(150m, ev.ImporteReembolso);
            Assert.True(cancelar.Exito);
            var compra = await esc.CompraDeAsync(reserva._id);
            Assert.Equal(EstadosCompra.Anulada, compra.estado);
            Assert.Equal(EstadosPago.Reversado, Assert.Single(compra.pagos).estado);
            Assert.Contains(compra.comprobantes, c => c.tipo == TiposComprobante.NotaCredito && c.numero.StartsWith("NC-ACAD-"));
        }

        [Fact(DisplayName = "CP-019 Cancelación de compra pagada: 24-48 h reembolsa 50 %; con menos de 24 h se rechaza")]
        public async Task CP019_CancelacionPagadaSegunAnticipacion()
        {
            await using var esc = await Escenario.CrearAsync();
            var reserva = await esc.ReservarYPagarAsync("cliente-1", esc.VueloGuayaquil, (1, 1));   // sale en 24 h exactas

            var ev24 = await esc.Cancelaciones().EvaluarAsync(reserva, false);
            Assert.True(ev24.Permitida);
            Assert.Equal(50, ev24.PorcentajeReembolso);
            Assert.Equal(75m, ev24.ImporteReembolso);

            esc.Reloj.Avanzar(TimeSpan.FromHours(2));   // faltan 22 h
            var cancelar = await esc.Cancelaciones().CancelarAsync(reserva._id, "cliente-1", "cliente-1", false, false);
            Assert.False(cancelar.Exito);
            Assert.Contains("24 horas", cancelar.Errores[0].Mensaje);
            Assert.Equal(EstadosReserva.Confirmada, (await esc.ReservaAsync(reserva._id)).estado);
        }

        // ---------------------------------------------------------------- CP-020
        [Fact(DisplayName = "CP-020 Check-in válido: reserva pagada, documento del pasajero y dentro de la ventana")]
        public async Task CP020_CheckInValido()
        {
            await using var esc = await Escenario.CrearAsync();
            var reserva = await esc.ReservarYPagarAsync("cliente-1", esc.VueloGuayaquil, (1, 1));
            esc.Reloj.Ahora = Lunes.AddHours(12);   // ventana: lunes 08:00 a martes 07:00

            var r = await esc.CheckIn().RegistrarAsync(reserva.codigoReserva!, Cedula(1), "cliente-1", "cliente-1", false);

            Assert.True(r.Exito, string.Join(" | ", r.Errores.Select(e => e.Mensaje)));
            Assert.Equal(1, r.Valor);
            var asignacion = Assert.Single(await esc.AsignacionesDeAsync(reserva._id));
            Assert.Equal(EstadosCheckIn.Completado, asignacion.checkIn!.estado);

            // Un segundo check-in del mismo pasajero no duplica el registro (RG-30)
            var repetido = await esc.CheckIn().RegistrarAsync(reserva.codigoReserva!, Cedula(1), "cliente-1", "cliente-1", false);
            Assert.False(repetido.Exito);
        }

        // ---------------------------------------------------------------- CP-021
        [Fact(DisplayName = "CP-021 Check-in no autorizado: reserva sin pagar, de otro cliente, documento ajeno o fuera de ventana")]
        public async Task CP021_CheckInNoAutorizado()
        {
            await using var esc = await Escenario.CrearAsync();
            var pagada = await esc.ReservarYPagarAsync("cliente-1", esc.VueloGuayaquil, (1, 1));
            var pendiente = await esc.ReservarAsync("cliente-2", esc.VueloGuayaquil, (2, 2));
            var jueves = await esc.ReservarYPagarAsync("cliente-3", esc.VueloGuayaquilJueves, (3, 1));
            esc.Reloj.Ahora = Lunes.AddHours(8).AddMinutes(10);
            var checkIn = esc.CheckIn();

            var sinPagar = await checkIn.RegistrarAsync((await esc.ReservaAsync(pendiente.Valor!._id)).codigoReserva!, Cedula(2), "cliente-2", "cliente-2", false);
            var otroCliente = await checkIn.RegistrarAsync(pagada.codigoReserva!, Cedula(1), "cliente-intruso", "intruso", false);
            var documentoAjeno = await checkIn.RegistrarAsync(pagada.codigoReserva!, Cedula(99), "cliente-1", "cliente-1", false);
            var antesDeVentana = await checkIn.RegistrarAsync(jueves.codigoReserva!, Cedula(3), "cliente-3", "cliente-3", false);

            Assert.False(sinPagar.Exito);
            Assert.False(otroCliente.Exito);
            Assert.False(documentoAjeno.Exito);
            Assert.False(antesDeVentana.Exito);
            Assert.Contains("habilitado desde", antesDeVentana.Errores[0].Mensaje);

            // Despues del cierre (60 min antes de la salida) tampoco se permite
            esc.Reloj.Ahora = Martes.AddHours(7).AddMinutes(30);
            var tarde = await checkIn.RegistrarAsync(pagada.codigoReserva!, Cedula(1), "cliente-1", "cliente-1", false);
            Assert.False(tarde.Exito);
            Assert.All(await esc.AsignacionesDeAsync(pagada._id), a => Assert.Null(a.checkIn));
        }

        [Fact(DisplayName = "CP-021 Una reserva con check-in realizado ya no se puede cancelar")]
        public async Task CP021_NoSeCancelaConCheckIn()
        {
            await using var esc = await Escenario.CrearAsync();
            var reserva = await esc.ReservarYPagarAsync("cliente-1", esc.VueloGuayaquilJueves, (1, 1));
            esc.Reloj.Ahora = Miercoles.AddHours(10);
            Assert.True((await esc.CheckIn().RegistrarAsync(reserva.codigoReserva!, Cedula(1), "cliente-1", "cliente-1", false)).Exito);

            var ev = await esc.Cancelaciones().EvaluarAsync(reserva, esCounter: false);

            Assert.False(ev.Permitida);
            Assert.Contains("check-in", ev.Motivo);
        }

        // ---------------------------------------------------------------- CP-023
        [Fact(DisplayName = "CP-023 Asistencia desde counter: paga, cancela reservas pendientes y hace el check-in de un cliente")]
        public async Task CP023_AsistenciaDesdeCounter()
        {
            await using var esc = await Escenario.CrearAsync();
            var delCliente = await esc.ReservarAsync("cliente-1", esc.VueloGuayaquil, (1, 1));
            var otraDelCliente = await esc.ReservarAsync("cliente-1", esc.VueloManta, (1, 1));

            // El counter (puedeVerTodas = true) paga la reserva del cliente
            var pago = await esc.Pagos().PagarAsync(delCliente.Valor!._id, "id-counter", "Counter", true, PagoAprobado());
            Assert.True(pago.Exito);

            // ...cancela una reserva PENDIENTE del cliente
            var cancelar = await esc.Cancelaciones().CancelarAsync(otraDelCliente.Valor!._id, "id-counter", "Counter", esCounter: true, puedeVerTodas: true);
            Assert.True(cancelar.Exito, string.Join(" | ", cancelar.Errores.Select(e => e.Mensaje)));

            // ...y registra el check-in del pasajero
            esc.Reloj.Ahora = Lunes.AddHours(9);
            var codigo = (await esc.ReservaAsync(delCliente.Valor._id)).codigoReserva!;
            Assert.True((await esc.CheckIn().RegistrarAsync(codigo, Cedula(1), "id-counter", "Counter", true)).Exito);
        }

        [Fact(DisplayName = "CP-023 Counter: no puede cancelar una compra pagada (DP-13)")]
        public async Task CP023_CounterNoCancelaCompraPagada()
        {
            await using var esc = await Escenario.CrearAsync();
            var reserva = await esc.ReservarYPagarAsync("cliente-1", esc.VueloGuayaquilJueves, (1, 1));

            var r = await esc.Cancelaciones().CancelarAsync(reserva._id, "id-counter", "Counter", esCounter: true, puedeVerTodas: true);

            Assert.False(r.Exito);
            Assert.Contains("counter no puede cancelar", r.Errores[0].Mensaje);
            Assert.Equal(EstadosReserva.Confirmada, (await esc.ReservaAsync(reserva._id)).estado);
        }

        // ---------------------------------------------------------------- CP-025
        [Fact(DisplayName = "CP-025 Reporte de ocupación: confirmados, reservados, porcentaje e ingresos por vuelo")]
        public async Task CP025_ReporteDeOcupacion()
        {
            await using var esc = await Escenario.CrearAsync();
            await esc.ReservarYPagarAsync("cliente-1", esc.VueloGuayaquil, (1, 1), (2, 2));   // 2 confirmados
            await esc.ReservarAsync("cliente-2", esc.VueloGuayaquil, (3, 3));               // 1 reservado
            var controlador = new ReportesController(esc.Db, esc.Disponibilidad(), esc.Reloj);

            var vista = Assert.IsType<ViewResult>(await controlador.Index(Lunes, Domingo, null));
            var reporte = Assert.IsType<ReportesController.ReporteResultado>(vista.Model);

            var fila = reporte.Ocupacion.Single(f => f.Vuelo._id == esc.VueloGuayaquil._id);
            Assert.Equal(7, fila.Capacidad);
            Assert.Equal(2, fila.Confirmados);
            Assert.Equal(1, fila.Reservados);
            Assert.Equal(43, fila.Porcentaje);   // 3 de 7
            Assert.Equal(300m, fila.Ingresos);
            Assert.Equal(1, reporte.ComprasPagadas);
            Assert.Equal(300m, reporte.ImportePagado);
        }

        // ---------------------------------------------------------------- CP-032
        [Fact(DisplayName = "CP-032 Trazabilidad: reservar y pagar quedan auditados sin datos sensibles")]
        public async Task CP032_Trazabilidad()
        {
            await using var esc = await Escenario.CrearAsync();
            var reserva = await esc.ReservarYPagarAsync("cliente-1", esc.VueloGuayaquilJueves, (1, 1));
            await esc.Cancelaciones().CancelarAsync(reserva._id, "cliente-1", "cliente-1", false, false);

            var registros = esc.Auditoria.Registros;

            Assert.Contains(registros, a => a.Operacion == "CrearReserva" && a.Usuario == "cliente-1" && a.Resultado.StartsWith("OK"));
            Assert.Contains(registros, a => a.Operacion == "Pagar" && a.Resultado.StartsWith("APROBADO"));
            Assert.Contains(registros, a => a.Operacion == "CancelarReserva" && a.EntidadId == reserva._id);
            Assert.DoesNotContain(registros, a => a.Resultado.Contains("4111111111111111"));   // RNF-018
        }
    }
}
