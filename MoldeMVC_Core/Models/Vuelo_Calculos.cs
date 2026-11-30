using System.Globalization;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    public partial class Vuelo
    {
        private static readonly string[] Dias = { "", "Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado", "Domingo" };

        [BsonIgnore]
        public int AsientosOcupados { get; set; }

        [BsonIgnore]
        public List<AsientoVuelo> Asientos { get; set; } = new();

        // Codigo visible del vuelo, igual que en el proyecto de la Unidad 1 (VIP + id con 5 digitos)
        [BsonIgnore]
        public string CodigoVuelo => "VIP" + idSql.ToString("D5", CultureInfo.InvariantCulture);

        [BsonIgnore]
        public decimal Precio => ruta.tarifaReferencial;

        [BsonIgnore]
        public string PrecioTexto => "$ " + Precio.ToString("N2", CultureInfo.InvariantCulture);

        [BsonIgnore]
        public string RutaTexto => ruta.origen.codigoIATA + " → " + ruta.destino.codigoIATA;

        [BsonIgnore]
        public string OrigenTexto => ruta.origen.nombre + " (" + ruta.origen.localidad + ")";

        [BsonIgnore]
        public string DestinoTexto => ruta.destino.nombre + " (" + ruta.destino.localidad + ")";

        [BsonIgnore]
        public string FechaTexto => fechaOperacion.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

        [BsonIgnore]
        public string DiaTexto => frecuencia.diaSemana >= 1 && frecuencia.diaSemana <= 7 ? Dias[frecuencia.diaSemana] : "";

        [BsonIgnore]
        public string HorarioTexto => Hora(frecuencia.horaSalida) + " - " + Hora(frecuencia.horaLlegada);

        [BsonIgnore]
        public bool TieneAeronave => aeronave != null;

        [BsonIgnore]
        public string AeronaveTexto => aeronave == null ? "Sin aeronave asignada" : aeronave.matricula + " · " + aeronave.fabricante + " " + aeronave.modelo;

        [BsonIgnore]
        public int? Capacidad => aeronave?.capacidadAsientos;

        [BsonIgnore]
        public int? AsientosDisponibles => aeronave == null ? null : Math.Max(0, aeronave.capacidadAsientos - AsientosOcupados);

        [BsonIgnore]
        public string DisponibilidadTexto => AsientosDisponibles == null ? "Sin aeronave" : AsientosDisponibles + " de " + Capacidad;

        [BsonIgnore]
        public string ClaseDisponibilidad => AsientosDisponibles == null ? "text-bg-secondary" : AsientosDisponibles == 0 ? "text-bg-danger" : "text-bg-success";

        private static string Hora(string hora)
        {
            return hora.Length >= 5 ? hora.Substring(0, 5) : hora;
        }

        // Cuenta cuantos asientos ocupa cada vuelo y lo asigna a cada vuelo de la lista
        public static void CalcularOcupacion(IEnumerable<Vuelo> vuelos, IEnumerable<Asignacion> asignacionesQueOcupan)
        {
            var ocupadosPorVuelo = asignacionesQueOcupan
                .GroupBy(a => a.vueloId)
                .ToDictionary(g => g.Key, g => g.Count());

            foreach (var vuelo in vuelos)
            {
                vuelo.AsientosOcupados = ocupadosPorVuelo.GetValueOrDefault(vuelo._id, 0);
            }
        }

        // Arma el listado de asientos de la aeronave marcando su estado (PENDIENTE = reservado, CONFIRMADA = ocupado)
        public void CalcularAsientos(Aeronave? aeronaveCompleta, IEnumerable<Asignacion> asignacionesQueOcupan)
        {
            var estadoPorAsiento = asignacionesQueOcupan
                .Where(a => a.vueloId == _id)
                .GroupBy(a => a.numeroAsiento)
                .ToDictionary(g => g.Key, g => g.Any(a => a.estado == EstadosAsignacion.Confirmada)
                    ? EstadosAsignacion.Confirmada : EstadosAsignacion.Pendiente);

            AsientosOcupados = estadoPorAsiento.Count;
            Asientos = aeronaveCompleta == null
                ? new List<AsientoVuelo>()
                : aeronaveCompleta.asientos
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

    // Asiento de un vuelo para el mapa de asientos (DP-11).
    // El color lo decide el servidor (RG-27): verde disponible, morado reservado, rojo ocupado.
    public class AsientoVuelo
    {
        public int Numero { get; set; }
        public string Codigo { get; set; } = "";
        public int Fila { get; set; }
        public string Lado { get; set; } = "";
        public string Ubicacion { get; set; } = "";

        // null = libre; PENDIENTE = reservado sin pagar; CONFIRMADA = pagado
        public string? EstadoAsignacion { get; set; }

        public bool Ocupado => EstadoAsignacion != null;
        public string EstadoVisual => EstadoAsignacion switch
        {
            EstadosAsignacion.Confirmada => "OCUPADO",
            EstadosAsignacion.Pendiente => "RESERVADO",
            _ => "DISPONIBLE"
        };
        public string EstadoTexto => EstadoVisual switch
        {
            "OCUPADO" => "Ocupado",
            "RESERVADO" => "Reservado",
            _ => "Disponible"
        };
        public string ClaseEstado => EstadoVisual switch
        {
            "OCUPADO" => "asiento-ocupado",
            "RESERVADO" => "asiento-reservado",
            _ => "asiento-disponible"
        };
    }
}
