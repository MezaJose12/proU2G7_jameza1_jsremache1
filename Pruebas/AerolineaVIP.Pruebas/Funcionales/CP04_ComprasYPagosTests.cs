using System.ComponentModel.DataAnnotations;
using AerolineaVIP.Pruebas.Infraestructura;
using MongoDB.Driver;
using MoldeMVC_Core.Models;
using static AerolineaVIP.Pruebas.Infraestructura.DatosPrueba;

namespace AerolineaVIP.Pruebas.Funcionales
{
    // ================================================================================
    //  MOD-06 / MOD-08: compras, pagos simulados (DP-06) y comprobantes (DP-05)
    //  CP-017, CP-018, CP-022, CP-027, CP-028
    // ================================================================================
    public class CP04_ComprasYPagosTests
    {
        // ---------------------------------------------------------------- CP-017
        [Fact(DisplayName = "CP-017 Compra con pago aprobado: reserva y asientos CONFIRMADA, compra PAGADA, comprobante de venta")]
        public async Task CP017_CompraConPagoAprobado()
        {
            await using var esc = await Escenario.CrearAsync();
            var r = await esc.ReservarAsync("cliente-1", esc.VueloGuayaquil, (1, 1));

            var pago = await esc.Pagos().PagarAsync(r.Valor!._id, "cliente-1", "cliente-1", false, PagoAprobado());

            Assert.True(pago.Exito, string.Join(" | ", pago.Errores.Select(e => e.Mensaje)));
            var reserva = await esc.ReservaAsync(r.Valor._id);
            Assert.Equal(EstadosReserva.Confirmada, reserva.estado);
            Assert.Null(reserva.fechaExpiracion);
            Assert.All(await esc.AsignacionesDeAsync(reserva._id), a => Assert.Equal(EstadosAsignacion.Confirmada, a.estado));

            var compra = await esc.CompraDeAsync(reserva._id);
            Assert.Equal(EstadosCompra.Pagada, compra.estado);
            var registro = Assert.Single(compra.pagos);
            Assert.Equal(EstadosPago.Aprobado, registro.estado);
            Assert.True(registro.esSimulado);
            Assert.Equal("1111", registro.ultimosCuatroDigitos);   // nunca el numero completo
            Assert.Contains(compra.comprobantes, c => c.tipo == TiposComprobante.Factura && c.numero.StartsWith("ACAD-"));
        }

        // ---------------------------------------------------------------- CP-018
        [Fact(DisplayName = "CP-018 Pago rechazado: la reserva sigue PENDIENTE y se puede reintentar")]
        public async Task CP018_PagoRechazado()
        {
            await using var esc = await Escenario.CrearAsync();
            var r = await esc.ReservarAsync("cliente-1", esc.VueloGuayaquil, (1, 1));

            var rechazado = await esc.Pagos().PagarAsync(r.Valor!._id, "cliente-1", "cliente-1", false, PagoRechazado());

            Assert.False(rechazado.Exito);
            Assert.Contains("rechazado", rechazado.Errores[0].Mensaje);
            var reserva = await esc.ReservaAsync(r.Valor._id);
            Assert.Equal(EstadosReserva.Pendiente, reserva.estado);
            Assert.NotNull(reserva.fechaExpiracion);   // conserva su vencimiento
            var compra = await esc.CompraDeAsync(reserva._id);
            Assert.Equal(EstadosCompra.Pendiente, compra.estado);
            Assert.Equal(EstadosPago.Rechazado, Assert.Single(compra.pagos).estado);
            Assert.DoesNotContain(compra.comprobantes, c => c.tipo == TiposComprobante.Factura);

            // Reintento con una tarjeta aprobada
            var reintento = await esc.Pagos().PagarAsync(r.Valor._id, "cliente-1", "cliente-1", false, PagoAprobado());
            Assert.True(reintento.Exito);
        }

        [Fact(DisplayName = "CP-018 Pago de una reserva vencida: se rechaza y no se cobra")]
        public async Task CP018_PagoDeReservaVencida()
        {
            await using var esc = await Escenario.CrearAsync();
            var r = await esc.ReservarAsync("cliente-1", esc.VueloGuayaquil, (1, 1));
            esc.Reloj.Avanzar(TimeSpan.FromMinutes(45));

            var pago = await esc.Pagos().PagarAsync(r.Valor!._id, "cliente-1", "cliente-1", false, PagoAprobado());

            Assert.False(pago.Exito);
            Assert.Contains("venció", pago.Errores[0].Mensaje);
            Assert.Empty((await esc.CompraDeAsync(r.Valor._id)).pagos);
        }

        // ---------------------------------------------------------------- CP-022
        [Fact(DisplayName = "CP-022 Consulta de comprobante: el titular ve su confirmación y su comprobante de venta; otro cliente no")]
        public async Task CP022_ConsultaDeComprobante()
        {
            await using var esc = await Escenario.CrearAsync();
            await esc.ReservarYPagarAsync("cliente-1", esc.VueloGuayaquil, (1, 1));

            var propios = await esc.Consultas().ComprobantesAsync("cliente-1", todos: false);
            var ajenos = await esc.Consultas().ComprobantesAsync("cliente-2", todos: false);

            Assert.Equal(2, propios.Count);
            Assert.Contains(propios, c => c.Comprobante.tipo == TiposComprobante.Confirmacion && c.Comprobante.numero == "CNF-000001");
            Assert.Contains(propios, c => c.Comprobante.tipo == TiposComprobante.Factura && c.Comprobante.numero == "ACAD-000001");
            Assert.Empty(ajenos);

            var detalle = await esc.Consultas().DetalleAsync(propios[0].Reserva._id);
            Assert.NotNull(detalle);
        }

        [Fact(DisplayName = "CP-022 No se emite comprobante de venta para una compra sin pago aprobado (RG-12)")]
        public async Task CP022_SinComprobanteDeVentaSinPago()
        {
            await using var esc = await Escenario.CrearAsync();
            var r = await esc.ReservarAsync("cliente-1", esc.VueloGuayaquil, (1, 1));
            var compra = await esc.CompraDeAsync(r.Valor!._id);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                esc.Comprobantes().EmitirAsync(compra._id, TiposComprobante.Factura, esc.Reloj.Ahora));
        }

        // ---------------------------------------------------------------- CP-027
        [Fact(DisplayName = "CP-027 Validación en servidor: formulario de pago vacío falla las Data Annotations")]
        public void CP027_DataAnnotationsDelPago()
        {
            var datos = new DatosPago { Vencimiento = "13/99" };
            var errores = new List<ValidationResult>();

            Assert.False(Validator.TryValidateObject(datos, new ValidationContext(datos), errores, true));
            var campos = errores.SelectMany(e => e.MemberNames).ToHashSet();
            Assert.Contains(nameof(DatosPago.MetodoPago), campos);
            Assert.Contains(nameof(DatosPago.NumeroTarjeta), campos);
            Assert.Contains(nameof(DatosPago.Vencimiento), campos);
            Assert.Contains(nameof(DatosPago.CodigoSeguridad), campos);
        }

        [Fact(DisplayName = "CP-027 Validación en servidor: longitud de tarjeta, CVV, vencimiento y titular según el catálogo")]
        public async Task CP027_ValidacionDelPagoEnServidor()
        {
            await using var esc = await Escenario.CrearAsync();
            var datos = new DatosPago
            {
                MetodoPago = "TARJETA_CREDITO",
                MarcaTarjeta = "VISA",
                NumeroTarjeta = "411111111111111",   // 15 digitos (VISA exige 16)
                CodigoSeguridad = "1234",           // VISA exige 3
                Vencimiento = "01/20",              // vencida
                NombreTitular = "Juan 007"
            };

            var r = await esc.Pagos().ValidarAsync(datos);

            Assert.False(r.Exito);
            var campos = r.Errores.Select(e => e.Campo).ToHashSet();
            Assert.Contains(nameof(DatosPago.NumeroTarjeta), campos);
            Assert.Contains(nameof(DatosPago.CodigoSeguridad), campos);
            Assert.Contains(nameof(DatosPago.Vencimiento), campos);
            Assert.Contains(nameof(DatosPago.NombreTitular), campos);
        }

        // ---------------------------------------------------------------- CP-028
        [Fact(DisplayName = "CP-028 Solicitud repetida: pagar dos veces no genera un segundo cobro")]
        public async Task CP028_PagoRepetidoNoCobraDosVeces()
        {
            await using var esc = await Escenario.CrearAsync();
            var r = await esc.ReservarAsync("cliente-1", esc.VueloGuayaquil, (1, 1));

            var primero = await esc.Pagos().PagarAsync(r.Valor!._id, "cliente-1", "cliente-1", false, PagoAprobado());
            var segundo = await esc.Pagos().PagarAsync(r.Valor._id, "cliente-1", "cliente-1", false, PagoAprobado());

            Assert.True(primero.Exito);
            Assert.True(segundo.Exito);
            Assert.Contains("ya estaba pagada", segundo.Mensaje);
            var compra = await esc.CompraDeAsync(r.Valor._id);
            Assert.Single(compra.pagos);
            Assert.Single(compra.comprobantes, c => c.tipo == TiposComprobante.Factura);
        }

        [Fact(DisplayName = "CP-028 Solicitud repetida: tres pagos simultáneos aprueban un solo cobro")]
        public async Task CP028_PagosSimultaneosUnSoloCobro()
        {
            await using var esc = await Escenario.CrearAsync();
            var r = await esc.ReservarAsync("cliente-1", esc.VueloGuayaquil, (1, 1));

            await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(() =>
                esc.Pagos().PagarAsync(r.Valor!._id, "cliente-1", "cliente-1", false, PagoAprobado()))));

            var compra = await esc.CompraDeAsync(r.Valor!._id);
            Assert.Equal(EstadosCompra.Pagada, compra.estado);
            Assert.Equal(1, compra.pagos.Count(p => p.estado == EstadosPago.Aprobado));
        }

        [Fact(DisplayName = "CP-028 Solicitud repetida: el mismo titular no puede reservar dos veces el mismo vuelo")]
        public async Task CP028_ReservaRepetidaDelMismoTitular()
        {
            await using var esc = await Escenario.CrearAsync();

            var primera = await esc.ReservarAsync("cliente-1", esc.VueloGuayaquil, (1, 1));
            var repetida = await esc.ReservarAsync("cliente-1", esc.VueloGuayaquil, (2, 2));

            Assert.True(primera.Exito);
            Assert.False(repetida.Exito);
            Assert.Contains("Ya tiene una reserva activa", repetida.Errores[0].Mensaje);
            Assert.Equal(1, await esc.Db.Reservas.CountDocumentsAsync(FilterDefinition<Reserva>.Empty));
        }
    }
}
