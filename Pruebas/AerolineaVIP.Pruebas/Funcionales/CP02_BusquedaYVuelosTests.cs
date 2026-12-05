using AerolineaVIP.Pruebas.Infraestructura;
using MongoDB.Driver;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Services;
using static AerolineaVIP.Pruebas.Infraestructura.DatosPrueba;

namespace AerolineaVIP.Pruebas.Funcionales
{
    // ================================================================================
    //  MOD-02 / MOD-03 / MOD-10: busqueda, itinerarios, programacion de vuelos y aeronaves
    //  CP-005, CP-006, CP-007, CP-008, CP-010, CP-011, CP-024, CP-026
    //  Requieren MongoDB (base temporal creada y eliminada por cada prueba).
    // ================================================================================
    public class CP02_BusquedaYVuelosTests
    {
        // ---------------------------------------------------------------- CP-005
        [Fact(DisplayName = "CP-005 Búsqueda por origen, destino y fecha devuelve el vuelo con sus asientos libres")]
        public async Task CP005_BusquedaPorOrigenDestinoFecha()
        {
            await using var esc = await Escenario.CrearAsync();

            var resultados = await esc.Busqueda().BuscarAsync("UIO", "GYE", Martes, 1);

            var producto = Assert.Single(resultados);
            Assert.Equal("DIRECTO", producto.Tipo);
            Assert.Equal(esc.VueloGuayaquil._id, producto.Primero._id);
            Assert.Equal(7, producto.AsientosDisponibles);
            Assert.Equal(150m, producto.PrecioPorPasajero);
        }

        [Fact(DisplayName = "CP-005 Búsqueda sin coincidencias (fecha sin vuelo o vuelo sin aeronave) devuelve lista vacía")]
        public async Task CP005_BusquedaSinResultados()
        {
            await using var esc = await Escenario.CrearAsync();

            Assert.Empty(await esc.Busqueda().BuscarAsync("UIO", "GYE", Miercoles, 1));   // no hay vuelo ese dia
            Assert.Empty(await esc.Busqueda().BuscarAsync("UIO", "GYE", Sabado, 1));      // vuelo sin aeronave (DP-02)
            Assert.Empty(await esc.Busqueda().BuscarAsync("UIO", "GYE", Martes, 8));      // nunca mas de 7 asientos
        }

        // ---------------------------------------------------------------- CP-006
        [Fact(DisplayName = "CP-006 Día de operación no válido: no se programa un vuelo fuera del día de su frecuencia")]
        public async Task CP006_DiaDeOperacionNoValido()
        {
            await using var esc = await Escenario.CrearAsync();
            var form = new VueloForm
            {
                frecuenciaIdSql = Escenario.FrecGuayaquilMartes,   // opera los martes
                fechaOperacion = Miercoles.AddDays(7),              // miercoles
                aeronaveId = esc.AV02._id,
                estado = EstadosVuelo.Programado
            };

            var r = await esc.Vuelos().CrearAsync(form, "admin");

            Assert.False(r.Exito);
            Assert.Contains(r.Errores, e => e.Campo == nameof(VueloForm.fechaOperacion) && e.Mensaje.Contains("Miércoles"));
            Assert.Equal(9, await esc.Db.Vuelos.CountDocumentsAsync(FilterDefinition<Vuelo>.Empty)); // no se inserto nada
        }

        // ---------------------------------------------------------------- CP-007
        [Fact(DisplayName = "CP-007 Verificación de horarios: salida y llegada correctas, y un vuelo que ya salió no se ofrece")]
        public async Task CP007_VerificacionDeHorarios()
        {
            await using var esc = await Escenario.CrearAsync();

            Assert.Equal(Martes.AddHours(8), HorarioVuelo.Salida(esc.VueloGuayaquil));
            Assert.Equal(Martes.AddHours(9), HorarioVuelo.Llegada(esc.VueloGuayaquil));

            var ida = Assert.Single(await esc.Busqueda().BuscarAsync("UIO", "GPS", Domingo, 1));
            Assert.Equal(Domingo.AddHours(7), HorarioVuelo.Salida(ida.Primero));
            Assert.Equal(Domingo.AddHours(11).AddMinutes(30), HorarioVuelo.Llegada(ida.Ultimo));

            // El martes a las 08:30 el vuelo de las 08:00 ya salio: no se vende
            esc.Reloj.Ahora = Martes.AddHours(8).AddMinutes(30);
            Assert.Empty(await esc.Busqueda().BuscarAsync("UIO", "GYE", Martes, 1));
            Assert.NotNull(await esc.Disponibilidad().MotivoNoVendibleAsync(esc.VueloGuayaquil));
        }

        // ---------------------------------------------------------------- CP-008
        [Fact(DisplayName = "CP-008 Viaje a Galápagos con escala: se ofrece como ida UIO→GYE→GPS y regreso GPS→GYE→UIO")]
        public async Task CP008_GalapagosSeOfreceComoViajeConEscala()
        {
            await using var esc = await Escenario.CrearAsync();

            var ida = Assert.Single(await esc.Busqueda().BuscarAsync("UIO", "GPS", Domingo, 2));
            var regreso = Assert.Single(await esc.Busqueda().BuscarAsync("GPS", "UIO", Domingo, 2));

            Assert.Equal("IDA", ida.Tipo);
            Assert.Equal("UIO → GYE → GPS", ida.RutaTexto);
            Assert.Equal(2, ida.Tramos.Count);
            Assert.Equal(400m, ida.PrecioPorPasajero);
            Assert.Equal("REGRESO", regreso.Tipo);
            Assert.Equal("GPS → GYE → UIO", regreso.RutaTexto);

            // El primer tramo (UIO→GYE del domingo) no se ofrece suelto (RG-22)
            Assert.Empty(await esc.Busqueda().BuscarAsync("UIO", "GYE", Domingo, 1));
        }

        [Fact(DisplayName = "CP-008 Galápagos: un tramo suelto se rechaza y la ida completa se reserva")]
        public async Task CP008_GalapagosSoloSeReservaCompleto()
        {
            await using var esc = await Escenario.CrearAsync();

            var tramoSuelto = await esc.ReservarAsync("cliente-1", esc.TramosGalapagos[1], (1, 1));
            Assert.False(tramoSuelto.Exito);
            Assert.Contains("viaje completo", tramoSuelto.Errores[0].Mensaje);

            var idaCompleta = await esc.ReservarAsync("cliente-1", esc.TramosGalapagos.Take(2), (1, 1), (2, 2));
            Assert.True(idaCompleta.Exito, string.Join(" | ", idaCompleta.Errores.Select(e => e.Mensaje)));
            Assert.Equal(4, (await esc.AsignacionesDeAsync(idaCompleta.Valor!._id)).Count); // 2 pasajeros x 2 tramos
            Assert.Equal(800m, (await esc.CompraDeAsync(idaCompleta.Valor._id)).importe);
        }

        // ---------------------------------------------------------------- CP-010
        [Fact(DisplayName = "CP-010 Asignación de aeronave: se asigna una aeronave disponible y se copia su instantánea")]
        public async Task CP010_AsignacionDeAeronaveValida()
        {
            await using var esc = await Escenario.CrearAsync();
            var form = new VueloForm
            {
                frecuenciaIdSql = Escenario.FrecMantaMartes,
                fechaOperacion = Martes,
                aeronaveId = esc.AV02._id,   // AV-02 no vuela el martes
                estado = EstadosVuelo.Programado
            };

            var r = await esc.Vuelos().CrearAsync(form, "admin");

            Assert.True(r.Exito, string.Join(" | ", r.Errores.Select(e => e.Mensaje)));
            var guardado = await esc.Db.Vuelos.Find(v => v._id == r.Valor!._id).FirstAsync();
            Assert.Equal("AV-02", guardado.aeronave!.matricula);
            Assert.Equal(7, guardado.aeronave.capacidadAsientos);
            Assert.True(guardado.idSql > 0);
        }

        [Fact(DisplayName = "CP-010 Asignación de aeronave: una aeronave ya ocupada en ese horario se rechaza (RF-019 / DP-03)")]
        public async Task CP010_AeronaveConCruceDeHorarioSeRechaza()
        {
            await using var esc = await Escenario.CrearAsync();
            var form = new VueloForm
            {
                frecuenciaIdSql = Escenario.FrecMantaMartes,   // martes 08:30-09:30
                fechaOperacion = Martes,
                aeronaveId = esc.AV01._id,                     // AV-01 vuela UIO-GYE martes 08:00-09:00
                estado = EstadosVuelo.Programado
            };

            var r = await esc.Vuelos().ValidarYArmarAsync(form, null);

            Assert.False(r.Exito);
            Assert.Contains(r.Errores, e => e.Campo == nameof(VueloForm.aeronaveId) && e.Mensaje.Contains("AV-01"));
        }

        // ---------------------------------------------------------------- CP-011
        [Fact(DisplayName = "CP-011 Aeronave no disponible: no se asigna ni se vende")]
        public async Task CP011_AeronaveNoDisponible()
        {
            await using var esc = await Escenario.CrearAsync();

            // 1. No se asigna a un vuelo nuevo
            var asignar = await esc.Vuelos().ValidarYArmarAsync(new VueloForm
            {
                frecuenciaIdSql = Escenario.FrecGuayaquilJueves,
                fechaOperacion = Jueves.AddDays(7),
                aeronaveId = esc.AV04NoDisponible._id,
                estado = EstadosVuelo.Programado
            }, null);
            Assert.Contains(asignar.Errores, e => e.Mensaje.Contains("no está disponible"));

            // 2. El vuelo que ya la tenia no aparece en la busqueda ni se puede reservar
            Assert.Empty(await esc.Busqueda().BuscarAsync("UIO", "MEC", Viernes, 1));
            var reserva = await esc.ReservarAsync("cliente-1", esc.VueloMantaNoDisponible, (1, 1));
            Assert.False(reserva.Exito);
            Assert.Contains("aeronave", reserva.Errores[0].Mensaje);
        }

        // ---------------------------------------------------------------- CP-024
        [Fact(DisplayName = "CP-024 Gestión administrativa: crear, actualizar y eliminar un vuelo")]
        public async Task CP024_GestionAdministrativaDeVuelos()
        {
            await using var esc = await Escenario.CrearAsync();
            var servicio = esc.Vuelos();
            var form = new VueloForm
            {
                frecuenciaIdSql = Escenario.FrecMantaMartes,
                fechaOperacion = Martes.AddDays(7),
                aeronaveId = esc.AV03._id,
                estado = EstadosVuelo.Programado
            };

            var creado = await servicio.CrearAsync(form, "admin");
            Assert.True(creado.Exito, string.Join(" | ", creado.Errores.Select(e => e.Mensaje)));

            form.estado = EstadosVuelo.Confirmado;
            var original = await esc.Db.Vuelos.Find(v => v._id == creado.Valor!._id).FirstAsync();
            var actualizado = await servicio.ActualizarAsync(original, form, "admin");
            Assert.True(actualizado.Exito);
            Assert.Equal(EstadosVuelo.Confirmado, (await esc.Db.Vuelos.Find(v => v._id == original._id).FirstAsync()).estado);

            var eliminado = await servicio.EliminarAsync(original._id, "admin");
            Assert.True(eliminado.Exito);
            Assert.False(await esc.Db.Vuelos.Find(v => v._id == original._id).AnyAsync());

            // Un vuelo duplicado (misma frecuencia y fecha) se rechaza
            var duplicado = await servicio.CrearAsync(new VueloForm
            {
                frecuenciaIdSql = Escenario.FrecGuayaquilMartes, fechaOperacion = Martes, estado = EstadosVuelo.Programado
            }, "admin");
            Assert.Contains(duplicado.Errores, e => e.Mensaje.Contains("Ya existe un vuelo"));
        }

        // ---------------------------------------------------------------- CP-026
        [Fact(DisplayName = "CP-026 Integridad referencial: no se elimina un vuelo con asientos o que es tramo de un itinerario")]
        public async Task CP026_IntegridadReferencial()
        {
            await using var esc = await Escenario.CrearAsync();
            var reserva = await esc.ReservarAsync("cliente-1", esc.VueloGuayaquil, (1, 1));
            Assert.True(reserva.Exito);

            var conAsientos = await esc.Vuelos().EliminarAsync(esc.VueloGuayaquil._id, "admin");
            var enItinerario = await esc.Vuelos().EliminarAsync(esc.TramosGalapagos[0]._id, "admin");

            Assert.False(conAsientos.Exito);
            Assert.False(enItinerario.Exito);
            Assert.True(await esc.Db.Vuelos.Find(v => v._id == esc.VueloGuayaquil._id).AnyAsync());
            Assert.True(await esc.Db.Vuelos.Find(v => v._id == esc.TramosGalapagos[0]._id).AnyAsync());
        }
    }
}
