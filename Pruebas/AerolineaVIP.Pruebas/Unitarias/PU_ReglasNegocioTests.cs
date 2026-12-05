using AerolineaVIP.Pruebas.Infraestructura;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Services;
using static AerolineaVIP.Pruebas.Infraestructura.DatosPrueba;

namespace AerolineaVIP.Pruebas.Unitarias
{
    // ================================================================================
    //  PRUEBAS UNITARIAS CONCEPTUALES (PU-01 a PU-08)
    //  Verifican de forma AISLADA las reglas de negocio. No necesitan MongoDB ni SQL Server:
    //  el contexto Mongo se crea pero nunca se consulta (el driver no conecta hasta la primera operacion).
    // ================================================================================
    public class PU_ReglasNegocioTests
    {
        private static readonly IOptions<PoliticasOptions> Politicas = Options.Create(new PoliticasOptions());
        private static readonly AerolineaMongoContext DbSinConexion =
            new(new MongoClient("mongodb://localhost:27017").GetDatabase("sin_uso"));
        private static readonly RelojFijo Reloj = new(AhoraInicial);

        // ---------------------------------------------------------------- PU-01
        [Theory(DisplayName = "PU-01 Límite de siete asientos: la capacidad nunca supera 7")]
        [InlineData(7, 7)]
        [InlineData(5, 5)]
        [InlineData(9, 7)]   // RT-01: una aeronave mas grande se limita a 7
        public void PU01_CapacidadMaximaSieteAsientos(int capacidadAeronave, int esperado)
        {
            var disponibilidad = new DisponibilidadService(DbSinConexion, Reloj, Politicas);
            var vuelo = Vuelo(UIO, GYE, Martes, "08:00", "09:00", Aeronave("AV-X", capacidad: capacidadAeronave));

            Assert.Equal(esperado, disponibilidad.Capacidad(vuelo));
        }

        [Fact(DisplayName = "PU-01 Límite de siete asientos: una reserva con 8 pasajeros se rechaza")]
        public async Task PU01_ReservaConOchoPasajerosSeRechaza()
        {
            var secuencias = new SecuenciaService(DbSinConexion);
            var disponibilidad = new DisponibilidadService(DbSinConexion, Reloj, Politicas);
            var servicio = new ReservaService(DbSinConexion, disponibilidad, new ItinerarioService(DbSinConexion, Politicas),
                new PasajeroService(DbSinConexion, secuencias, Reloj), new ComprobanteService(DbSinConexion, secuencias),
                secuencias, new CandadoVueloService(), Reloj, new AuditoriaFalsa(), Politicas);

            var vueloId = Id();
            var resultado = await servicio.CrearAsync(new SolicitudReserva
            {
                UsuarioId = "cliente-1",
                VueloIds = new() { vueloId },
                Pasajeros = Enumerable.Range(1, 8).Select(i => new PasajeroSolicitud
                {
                    Datos = Pasajero(i),
                    Asientos = new() { [vueloId] = i }
                }).ToList()
            });

            Assert.False(resultado.Exito);
            Assert.Contains("máximo 7 pasajeros", resultado.Errores[0].Mensaje);
        }

        [Fact(DisplayName = "PU-01 Vuelo sin aeronave tiene capacidad 0 (no se vende)")]
        public void PU01_VueloSinAeronaveCapacidadCero()
        {
            var disponibilidad = new DisponibilidadService(DbSinConexion, Reloj, Politicas);
            Assert.Equal(0, disponibilidad.Capacidad(Vuelo(UIO, GYE, Sabado, "08:00", "09:00")));
        }

        // ---------------------------------------------------------------- PU-02
        [Fact(DisplayName = "PU-02 Validación de itinerario: 4 tramos se dividen en ida (1-2) y regreso (3-4)")]
        public void PU02_ItinerarioCuatroTramosSeDivideEnIdaYRegreso()
        {
            var itinerario = new Itinerario
            {
                tramos = new()
                {
                    new TramoItinerario { orden = 3, vueloId = "c" }, new TramoItinerario { orden = 1, vueloId = "a" },
                    new TramoItinerario { orden = 4, vueloId = "d" }, new TramoItinerario { orden = 2, vueloId = "b" }
                }
            };

            var partes = ItinerarioService.Partes(itinerario);

            Assert.Equal(2, partes.Count);
            Assert.Equal("IDA", partes[0].Tipo);
            Assert.Equal(new[] { "a", "b" }, partes[0].Tramos.Select(t => t.vueloId));
            Assert.Equal("REGRESO", partes[1].Tipo);
            Assert.Equal(new[] { "c", "d" }, partes[1].Tramos.Select(t => t.vueloId));
        }

        [Fact(DisplayName = "PU-02 Validación de itinerario: UIO→GYE→GPS es con escala; UIO→MEC→UIO no")]
        public void PU02_DeteccionDeViajeConEscala()
        {
            var galapagos = new List<Vuelo>
            {
                Vuelo(UIO, GYE, Domingo, "07:00", "08:00"),
                Vuelo(GYE, GPS, Domingo, "09:30", "11:30")
            };
            var idaYVuelta = new List<Vuelo>
            {
                Vuelo(UIO, MEC, Lunes, "10:00", "11:00"),
                Vuelo(MEC, UIO, Lunes, "13:00", "14:00")
            };

            Assert.True(ItinerarioService.EsConEscala(galapagos));
            Assert.False(ItinerarioService.EsConEscala(idaYVuelta));
            Assert.False(ItinerarioService.EsConEscala(galapagos.Take(1).ToList()));
        }

        // ---------------------------------------------------------------- PU-03
        [Fact(DisplayName = "PU-03 Continuidad de tramos: conexión válida (mismo día, mismo aeropuerto, ≥ 60 min)")]
        public void PU03_ConexionValida()
        {
            var servicio = new ItinerarioService(DbSinConexion, Politicas);
            var r = servicio.ValidarConexiones(new()
            {
                Vuelo(UIO, GYE, Domingo, "07:00", "08:00"),
                Vuelo(GYE, GPS, Domingo, "09:30", "11:30")
            });
            Assert.True(r.Exito);
        }

        [Fact(DisplayName = "PU-03 Continuidad de tramos: el tramo siguiente debe salir del aeropuerto de llegada")]
        public void PU03_AeropuertoDiscontinuoSeRechaza()
        {
            var servicio = new ItinerarioService(DbSinConexion, Politicas);
            var r = servicio.ValidarConexiones(new()
            {
                Vuelo(UIO, GYE, Domingo, "07:00", "08:00"),
                Vuelo(MEC, GPS, Domingo, "09:30", "11:30")
            });
            Assert.False(r.Exito);
            Assert.Contains(r.Errores, e => e.Mensaje.Contains("no sale del aeropuerto"));
        }

        [Fact(DisplayName = "PU-03 Continuidad de tramos: conexión menor a 60 minutos se rechaza")]
        public void PU03_ConexionCortaSeRechaza()
        {
            var servicio = new ItinerarioService(DbSinConexion, Politicas);
            var r = servicio.ValidarConexiones(new()
            {
                Vuelo(UIO, GYE, Domingo, "07:00", "08:00"),
                Vuelo(GYE, GPS, Domingo, "08:30", "10:30")
            });
            Assert.False(r.Exito);
            Assert.Contains(r.Errores, e => e.Mensaje.Contains("30 minutos"));
        }

        [Fact(DisplayName = "PU-03 Continuidad de tramos: tramos de días distintos o cancelados se rechazan")]
        public void PU03_DiasDistintosOCanceladoSeRechaza()
        {
            var servicio = new ItinerarioService(DbSinConexion, Politicas);

            var diasDistintos = servicio.ValidarConexiones(new()
            {
                Vuelo(UIO, GYE, Sabado, "07:00", "08:00"),
                Vuelo(GYE, GPS, Domingo, "09:30", "11:30")
            });
            var cancelado = servicio.ValidarConexiones(new()
            {
                Vuelo(UIO, GYE, Domingo, "07:00", "08:00", estado: EstadosVuelo.Cancelado),
                Vuelo(GYE, GPS, Domingo, "09:30", "11:30")
            });

            Assert.Contains(diasDistintos.Errores, e => e.Mensaje.Contains("no son del mismo día"));
            Assert.Contains(cancelado.Errores, e => e.Mensaje.Contains("cancelado"));
        }

        // ---------------------------------------------------------------- PU-04
        [Theory(DisplayName = "PU-04 Estado de reserva: color del asiento según el estado de la asignación")]
        [InlineData(null, "DISPONIBLE", false)]
        [InlineData(EstadosAsignacion.Pendiente, "RESERVADO", true)]
        [InlineData(EstadosAsignacion.Confirmada, "OCUPADO", true)]
        public void PU04_EstadoVisualDelAsiento(string? estadoAsignacion, string visualEsperado, bool ocupado)
        {
            var asiento = new AsientoVuelo { Numero = 1, EstadoAsignacion = estadoAsignacion };
            Assert.Equal(visualEsperado, asiento.EstadoVisual);
            Assert.Equal(ocupado, asiento.Ocupado);
        }

        [Fact(DisplayName = "PU-04 Estado de reserva: solo PENDIENTE y CONFIRMADA ocupan inventario; solo PROGRAMADO/CONFIRMADO se venden")]
        public void PU04_EstadosQueOcupanYVendibles()
        {
            Assert.Equal(new[] { EstadosAsignacion.Pendiente, EstadosAsignacion.Confirmada }, EstadosAsignacion.Ocupan);
            Assert.DoesNotContain(EstadosAsignacion.Cancelada, EstadosAsignacion.Ocupan);
            Assert.DoesNotContain(EstadosAsignacion.Liberada, EstadosAsignacion.Ocupan);
            Assert.Equal(new[] { EstadosVuelo.Programado, EstadosVuelo.Confirmado }, EstadosVuelo.Vendibles);
        }

        // ---------------------------------------------------------------- PU-05
        [Theory(DisplayName = "PU-05 Día de operación: 1 = lunes ... 7 = domingo")]
        [InlineData(2027, 3, 1, 1)]
        [InlineData(2027, 3, 2, 2)]
        [InlineData(2027, 3, 6, 6)]
        [InlineData(2027, 3, 7, 7)]
        public void PU05_DiaSemanaDeOperacion(int anio, int mes, int dia, int esperado)
        {
            Assert.Equal(esperado, VueloService.DiaSemana(new DateTime(anio, mes, dia)));
        }

        // ---------------------------------------------------------------- PU-06
        [Fact(DisplayName = "PU-06 Ventana de check-in: abre 24 h antes y cierra 60 min antes de la salida")]
        public void PU06_VentanaDeCheckIn()
        {
            var secuencias = new SecuenciaService(DbSinConexion);
            var servicio = new CheckInService(DbSinConexion, new DisponibilidadService(DbSinConexion, Reloj, Politicas),
                secuencias, Reloj, new AuditoriaFalsa(), Politicas);
            var salida = Martes.AddHours(8);

            var (abre, cierra) = servicio.Ventana(salida);

            Assert.Equal(Lunes.AddHours(8), abre);
            Assert.Equal(Martes.AddHours(7), cierra);
        }

        // ---------------------------------------------------------------- PU-07
        [Theory(DisplayName = "PU-07 Datos del pasajero: validación de cédula ecuatoriana (módulo 10)")]
        [InlineData("1710034065", true)]
        [InlineData("1710034066", false)]   // digito verificador incorrecto
        [InlineData("2510034065", false)]   // provincia 25 no existe
        [InlineData("17100340", false)]     // longitud incorrecta
        [InlineData("17A0034065", false)]   // letras
        [InlineData("", false)]
        public void PU07_CedulaEcuatoriana(string cedula, bool esperado)
        {
            Assert.Equal(esperado, CedulaEcuatoriana.EsValida(cedula));
        }

        [Fact(DisplayName = "PU-07 Las cédulas generadas para los pasajeros de prueba son válidas")]
        public void PU07_CedulasDePruebaValidas()
        {
            Assert.All(Enumerable.Range(1, 50), n => Assert.True(CedulaEcuatoriana.EsValida(Cedula(n))));
        }

        // ---------------------------------------------------------------- PU-08
        [Fact(DisplayName = "PU-08 Horario de vuelo: la llegada después de medianoche pasa al día siguiente")]
        public void PU08_LlegadaDespuesDeMedianoche()
        {
            var vuelo = Vuelo(UIO, GYE, Martes, "23:30", "00:30");

            Assert.Equal(Martes.AddHours(23).AddMinutes(30), HorarioVuelo.Salida(vuelo));
            Assert.Equal(Miercoles.AddMinutes(30), HorarioVuelo.Llegada(vuelo));
        }

        [Fact(DisplayName = "PU-08 Control de concurrencia: el candado del vuelo atiende una reserva a la vez")]
        public async Task PU08_CandadoPorVueloSerializaReservas()
        {
            var candados = new CandadoVueloService();
            var primero = await candados.TomarAsync(new[] { "vuelo-1" });

            var segundo = candados.TomarAsync(new[] { "vuelo-1" });
            await Task.Delay(100);
            Assert.False(segundo.IsCompleted);           // espera mientras el primero tiene el candado

            var otroVuelo = await candados.TomarAsync(new[] { "vuelo-2" }); // otro vuelo no espera
            await otroVuelo.DisposeAsync();

            await primero.DisposeAsync();
            await using var liberado = await segundo.WaitAsync(TimeSpan.FromSeconds(2));
            Assert.True(segundo.IsCompletedSuccessfully);
        }
    }
}
