using MongoDB.Bson;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Services;

namespace AerolineaVIP.Pruebas.Infraestructura
{
    // Datos de prueba propuestos en el enunciado (seccion 13.7.1):
    // AV-01, AV-02, AV-03 (Embraer Phenom 300E, 7 asientos), ruta Guayaquil (mar/jue/sab),
    // ruta Manta (lun/mie/vie), ruta Galapagos (4 tramos dominicales) y pasajeros ficticios.
    public static class DatosPrueba
    {
        // Semana de prueba: lunes 01/03/2027 a domingo 07/03/2027 (hora local de Ecuador marcada UTC)
        public static readonly DateTime Lunes = Fecha(2027, 3, 1);
        public static readonly DateTime Martes = Fecha(2027, 3, 2);
        public static readonly DateTime Miercoles = Fecha(2027, 3, 3);
        public static readonly DateTime Jueves = Fecha(2027, 3, 4);
        public static readonly DateTime Viernes = Fecha(2027, 3, 5);
        public static readonly DateTime Sabado = Fecha(2027, 3, 6);
        public static readonly DateTime Domingo = Fecha(2027, 3, 7);

        // "Ahora" por defecto de las pruebas: lunes 01/03/2027 08:00
        public static readonly DateTime AhoraInicial = Lunes.AddHours(8);

        public static DateTime Fecha(int anio, int mes, int dia) =>
            DateTime.SpecifyKind(new DateTime(anio, mes, dia), DateTimeKind.Utc);

        public static AeropuertoResumen Aeropuerto(string iata, string localidad) => new()
        {
            aeropuertoId = Id(),
            codigoIATA = iata,
            nombre = "Aeropuerto " + localidad,
            localidad = localidad
        };

        public static readonly AeropuertoResumen UIO = Aeropuerto("UIO", "Quito");
        public static readonly AeropuertoResumen GYE = Aeropuerto("GYE", "Guayaquil");
        public static readonly AeropuertoResumen MEC = Aeropuerto("MEC", "Manta");
        public static readonly AeropuertoResumen GPS = Aeropuerto("GPS", "Galápagos");

        public static string Id() => ObjectId.GenerateNewId().ToString();

        // Aeronave Embraer Phenom 300E con "capacidad" asientos numerados 1..capacidad
        public static Aeronave Aeronave(string matricula, string estado = EstadosAeronave.Disponible, int capacidad = 7, int idSql = 1) => new()
        {
            _id = Id(),
            idSql = idSql,
            matricula = matricula,
            estado = estado,
            modelo = new ModeloAeronave { idSql = 1, fabricante = "Embraer", nombre = "Phenom 300E", capacidadAsientos = capacidad },
            asientos = Enumerable.Range(1, capacidad).Select(n => new AsientoAeronave
            {
                numeroAsiento = n,
                codigo = ((n + 1) / 2) + (n % 2 == 1 ? "A" : "B"),
                fila = (n + 1) / 2,
                lado = n % 2 == 1 ? "IZQUIERDO" : "DERECHO",
                ubicacion = n % 2 == 1 ? "VENTANA" : "PASILLO"
            }).ToList()
        };

        // Vuelo armado en memoria (pruebas unitarias o semilla de la BD de prueba)
        public static Vuelo Vuelo(AeropuertoResumen origen, AeropuertoResumen destino, DateTime fecha,
            string salida, string llegada, Aeronave? aeronave = null, string estado = EstadosVuelo.Programado,
            decimal tarifa = 150, string? rutaId = null, int frecuenciaIdSql = 0, int idSql = 0) => new()
        {
            _id = Id(),
            idSql = idSql,
            fechaOperacion = DateTime.SpecifyKind(fecha.Date, DateTimeKind.Utc),
            estado = estado,
            ruta = new RutaVuelo { rutaId = rutaId ?? Id(), tarifaReferencial = tarifa, origen = origen, destino = destino },
            frecuencia = new FrecuenciaVuelo
            {
                idSql = frecuenciaIdSql,
                diaSemana = VueloService.DiaSemana(fecha),
                horaSalida = salida,
                horaLlegada = llegada
            },
            aeronave = aeronave == null ? null : new AeronaveVuelo
            {
                aeronaveId = aeronave._id,
                matricula = aeronave.matricula,
                modelo = aeronave.modelo.nombre,
                fabricante = aeronave.modelo.fabricante,
                capacidadAsientos = aeronave.modelo.capacidadAsientos
            }
        };

        // Genera una cedula ecuatoriana VALIDA (provincia 17, tercer digito 0, digito verificador modulo 10)
        public static string Cedula(int numero)
        {
            var nueve = "170" + (numero % 1_000_000).ToString("D6");
            var suma = 0;
            for (var i = 0; i < 9; i++)
            {
                var d = nueve[i] - '0';
                if (i % 2 == 0) { d *= 2; if (d > 9) d -= 9; }
                suma += d;
            }
            return nueve + ((10 - suma % 10) % 10);
        }

        // Pasajero ficticio con identificador de prueba
        public static DatosPasajero Pasajero(int numero, string nombres = "Ana Lucía", string apellidos = "Prueba Ficticia") => new()
        {
            TipoDocumento = TiposDocumento.Cedula,
            NumeroDocumento = Cedula(numero),
            Nombres = nombres,
            Apellidos = apellidos,
            Correo = $"pasajero{numero}@prueba.ec",
            Telefono = "0991234567"
        };

        // DP-06: tarjeta de prueba aprobada (no termina en 0000)
        public static DatosPago PagoAprobado() => new()
        {
            MetodoPago = "TARJETA_CREDITO",
            MarcaTarjeta = "VISA",
            NumeroTarjeta = "4111 1111 1111 1111",
            Vencimiento = "12/30",
            CodigoSeguridad = "123",
            NombreTitular = "Juan Perez"
        };

        // DP-06: tarjeta de prueba rechazada (termina en 0000)
        public static DatosPago PagoRechazado()
        {
            var d = PagoAprobado();
            d.NumeroTarjeta = "4111111111110000";
            return d;
        }
    }
}
