using System.ComponentModel.DataAnnotations;
using AerolineaVIP.Pruebas.Infraestructura;
using MongoDB.Driver;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Services;
using static AerolineaVIP.Pruebas.Infraestructura.DatosPrueba;

namespace AerolineaVIP.Pruebas.Funcionales
{
    // ================================================================================
    //  MOD-04 / MOD-05: pasajeros y reservas
    //  CP-009, CP-012, CP-013, CP-014, CP-015, CP-016
    // ================================================================================
    public class CP03_ReservasTests
    {
        // ---------------------------------------------------------------- CP-009
        [Fact(DisplayName = "CP-009 Límite de siete asientos: con el vuelo lleno no se acepta un octavo pasajero")]
        public async Task CP009_LimiteDeSieteAsientos()
        {
            await using var esc = await Escenario.CrearAsync();

            var siete = await esc.ReservarAsync("cliente-1", esc.VueloGuayaquil,
                (1, 1), (2, 2), (3, 3), (4, 4), (5, 5), (6, 6), (7, 7));
            Assert.True(siete.Exito, string.Join(" | ", siete.Errores.Select(e => e.Mensaje)));

            var octavo = await esc.ReservarAsync("cliente-2", esc.VueloGuayaquil, (8, 1));
            Assert.False(octavo.Exito);

            var ocupan = await esc.Disponibilidad().AsignacionesQueOcupanAsync(new[] { esc.VueloGuayaquil._id });
            Assert.Equal(7, ocupan.Count);
            Assert.Empty(await esc.Busqueda().BuscarAsync("UIO", "GYE", Martes, 1));   // ya no se ofrece
        }

        // ---------------------------------------------------------------- CP-012
        [Fact(DisplayName = "CP-012 Asiento ya ocupado: un segundo cliente no puede tomar el mismo asiento")]
        public async Task CP012_AsientoYaOcupado()
        {
            await using var esc = await Escenario.CrearAsync();

            var primero = await esc.ReservarAsync("cliente-1", esc.VueloGuayaquil, (1, 3));
            var segundo = await esc.ReservarAsync("cliente-2", esc.VueloGuayaquil, (2, 3));

            Assert.True(primero.Exito);
            Assert.False(segundo.Exito);
            Assert.Contains("ya no está disponible", segundo.Errores[0].Mensaje);
        }

        [Fact(DisplayName = "CP-012 Mapa de asientos: disponible (verde), reservado (morado) y ocupado (rojo)")]
        public async Task CP012_MapaDeAsientosConColores()
        {
            await using var esc = await Escenario.CrearAsync();
            await esc.ReservarYPagarAsync("cliente-1", esc.VueloGuayaquil, (1, 1));   // pagado -> OCUPADO
            await esc.ReservarAsync("cliente-2", esc.VueloGuayaquil, (2, 2));         // pendiente -> RESERVADO

            var mapa = await esc.Disponibilidad().MapaAsientosAsync(esc.VueloGuayaquil);

            Assert.Equal(7, mapa.Count);
            Assert.Equal("OCUPADO", mapa.Single(a => a.Numero == 1).EstadoVisual);
            Assert.Equal("RESERVADO", mapa.Single(a => a.Numero == 2).EstadoVisual);
            Assert.All(mapa.Where(a => a.Numero > 2), a => Assert.Equal("DISPONIBLE", a.EstadoVisual));
        }

        // ---------------------------------------------------------------- CP-013
        [Fact(DisplayName = "CP-013 Solicitudes concurrentes: 5 clientes piden el mismo asiento a la vez y solo uno lo obtiene")]
        public async Task CP013_SolicitudesConcurrentes()
        {
            await using var esc = await Escenario.CrearAsync();

            var tareas = Enumerable.Range(1, 5)
                .Select(i => Task.Run(() => esc.ReservarAsync($"cliente-{i}", esc.VueloGuayaquil, (i, 4))))
                .ToList();
            var resultados = await Task.WhenAll(tareas);

            Assert.Equal(1, resultados.Count(r => r.Exito));
            var asiento4 = await esc.Db.Asignaciones.Find(a => a.vueloId == esc.VueloGuayaquil._id && a.numeroAsiento == 4
                && (a.estado == EstadosAsignacion.Pendiente || a.estado == EstadosAsignacion.Confirmada)).ToListAsync();
            Assert.Single(asiento4);   // sin sobreventa
        }

        // ---------------------------------------------------------------- CP-014
        [Fact(DisplayName = "CP-014 Datos obligatorios del pasajero: Data Annotations rechazan un formulario vacío")]
        public void CP014_DatosObligatoriosDataAnnotations()
        {
            var datos = new DatosPasajero { TipoDocumento = "", NumeroDocumento = "", Nombres = "", Apellidos = "", Correo = "no-es-correo" };
            var errores = new List<ValidationResult>();

            var valido = Validator.TryValidateObject(datos, new ValidationContext(datos), errores, validateAllProperties: true);

            Assert.False(valido);
            var campos = errores.SelectMany(e => e.MemberNames).ToHashSet();
            Assert.Contains(nameof(DatosPasajero.TipoDocumento), campos);
            Assert.Contains(nameof(DatosPasajero.NumeroDocumento), campos);
            Assert.Contains(nameof(DatosPasajero.Nombres), campos);
            Assert.Contains(nameof(DatosPasajero.Apellidos), campos);
            Assert.Contains(nameof(DatosPasajero.Correo), campos);
        }

        [Fact(DisplayName = "CP-014 Datos del pasajero: el servidor rechaza cédula inválida y nombres con números")]
        public async Task CP014_DatosDelPasajeroValidadosEnServidor()
        {
            await using var esc = await Escenario.CrearAsync();
            var vuelo = esc.VueloGuayaquil._id;

            var r = await esc.Reservas().CrearAsync(new SolicitudReserva
            {
                UsuarioId = "cliente-1",
                VueloIds = new() { vuelo },
                Pasajeros = new()
                {
                    new PasajeroSolicitud
                    {
                        Datos = new DatosPasajero { TipoDocumento = "CEDULA", NumeroDocumento = "1710034066", Nombres = "Ana 123", Apellidos = "Prueba" },
                        Asientos = new() { [vuelo] = 1 }
                    }
                }
            });

            Assert.False(r.Exito);
            Assert.Contains(r.Errores, e => e.Campo == "Pasajeros[0].Datos.NumeroDocumento");
            Assert.Contains(r.Errores, e => e.Campo == "Pasajeros[0].Datos.Nombres");
            Assert.Equal(0, await esc.Db.Reservas.CountDocumentsAsync(FilterDefinition<Reserva>.Empty));
        }

        // ---------------------------------------------------------------- CP-015
        [Fact(DisplayName = "CP-015 Creación de reserva: queda PENDIENTE con asientos retenidos, compra pendiente y comprobante de confirmación")]
        public async Task CP015_CreacionDeReserva()
        {
            await using var esc = await Escenario.CrearAsync();

            var r = await esc.ReservarAsync("cliente-1", esc.VueloGuayaquil, (1, 1), (2, 2));

            Assert.True(r.Exito, string.Join(" | ", r.Errores.Select(e => e.Mensaje)));
            var reserva = await esc.ReservaAsync(r.Valor!._id);
            Assert.Equal(EstadosReserva.Pendiente, reserva.estado);
            Assert.Matches(@"^RV\d{8}$", reserva.codigoReserva);
            Assert.Equal(AhoraInicial.AddMinutes(30), reserva.fechaExpiracion);   // DP-07: 30 min de retencion

            var asignaciones = await esc.AsignacionesDeAsync(reserva._id);
            Assert.Equal(2, asignaciones.Count);
            Assert.All(asignaciones, a => Assert.Equal(EstadosAsignacion.Pendiente, a.estado));

            var compra = await esc.CompraDeAsync(reserva._id);
            Assert.Equal(EstadosCompra.Pendiente, compra.estado);
            Assert.Equal(300m, compra.importe);   // RG-09: 2 x 150 calculado en el servidor
            Assert.Contains(compra.comprobantes, c => c.tipo == TiposComprobante.Confirmacion && c.numero.StartsWith("CNF-"));

            Assert.Equal(2, await esc.Db.Pasajeros.CountDocumentsAsync(FilterDefinition<Pasajero>.Empty));
        }

        [Fact(DisplayName = "CP-015 Reserva no pagada a tiempo: expira y libera los asientos (DP-07)")]
        public async Task CP015_ReservaExpiraYLiberaAsientos()
        {
            await using var esc = await Escenario.CrearAsync();
            var r = await esc.ReservarAsync("cliente-1", esc.VueloGuayaquil, (1, 1));
            Assert.True(r.Exito);

            esc.Reloj.Avanzar(TimeSpan.FromMinutes(31));
            var expiradas = await esc.Disponibilidad().ExpirarReservasVencidasAsync();

            Assert.Equal(1, expiradas);
            Assert.Equal(EstadosReserva.Expirada, (await esc.ReservaAsync(r.Valor!._id)).estado);
            Assert.All(await esc.AsignacionesDeAsync(r.Valor._id), a => Assert.Equal(EstadosAsignacion.Liberada, a.estado));

            var otro = await esc.ReservarAsync("cliente-2", esc.VueloGuayaquil, (2, 1));   // el asiento 1 ya esta libre
            Assert.True(otro.Exito);
        }

        // ---------------------------------------------------------------- CP-016
        [Fact(DisplayName = "CP-016 Consulta de reservas propias: el cliente solo ve sus reservas")]
        public async Task CP016_ConsultaDeReservasPropias()
        {
            await using var esc = await Escenario.CrearAsync();
            var deA = await esc.ReservarAsync("cliente-A", esc.VueloGuayaquil, (1, 1));
            var deB = await esc.ReservarAsync("cliente-B", esc.VueloManta, (2, 1));
            var servicio = esc.Reservas();

            var listaA = await servicio.ListarAsync("cliente-A", todas: false, estado: null);
            var todas = await servicio.ListarAsync("counter", todas: true, estado: null);

            Assert.Equal(deA.Valor!._id, Assert.Single(listaA)._id);
            Assert.Equal(2, todas.Count);
            Assert.Null(await servicio.ObtenerAutorizadaAsync(deB.Valor!._id, "cliente-A", puedeVerTodas: false));
            Assert.NotNull(await servicio.ObtenerAutorizadaAsync(deB.Valor._id, "counter", puedeVerTodas: true));
        }
    }
}
