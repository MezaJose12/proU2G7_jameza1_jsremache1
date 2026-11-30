using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Services
{
    // ======================= PARAMETROS DE POLITICAS (DP) =======================
    // Se leen de la seccion "Politicas" de appsettings.json. Reemplazan a la tabla
    // ParametroPolitica de la version SQL, para no modificar la base de datos.
    public class PoliticasOptions
    {
        public int ReservaRetencionMinutos { get; set; } = 30;                 // DP-07
        public int PreparacionAeronaveMinutos { get; set; } = 30;              // DP-03
        public int LiberacionAeronaveMinutos { get; set; } = 30;               // DP-03
        public int ConexionMinimaMinutos { get; set; } = 60;                   // DP-10
        public int CancelacionAnticipacionMinimaHoras { get; set; } = 24;      // DP-08
        public int CancelacionReembolsoCompletoDesdeHoras { get; set; } = 48;  // DP-08
        public int CancelacionReembolsoParcialPorcentaje { get; set; } = 50;   // DP-08
        public int CheckInAperturaHoras { get; set; } = 24;                    // DP-12
        public int CheckInCierreMinutos { get; set; } = 60;                    // DP-12
        public int DesfaseHorarioOperacionHoras { get; set; } = -5;            // Ecuador continental (UTC-5)
        public int CapacidadMaximaAsientos { get; set; } = 7;                  // RT-01
    }

    // ======================= RESULTADO DE UNA OPERACION =======================
    // Los servicios no lanzan excepciones por reglas de negocio: devuelven los errores
    // (campo + mensaje) para que el controlador los pase al ModelState.
    public class ResultadoOperacion
    {
        public List<(string Campo, string Mensaje)> Errores { get; } = new();
        public string? Mensaje { get; set; }
        public bool Exito => Errores.Count == 0;

        public ResultadoOperacion Error(string mensaje, string campo = "")
        {
            Errores.Add((campo, mensaje));
            return this;
        }
    }

    public class ResultadoOperacion<T> : ResultadoOperacion
    {
        public T? Valor { get; set; }

        public new ResultadoOperacion<T> Error(string mensaje, string campo = "")
        {
            base.Error(mensaje, campo);
            return this;
        }
    }

    // ======================= RELOJ DE OPERACION =======================
    // Los datos de la BD guardan la hora LOCAL de Ecuador marcada como UTC
    // (p. ej. fechaOperacion = 2026-10-13T00:00Z es el 13/10 local). Para comparar
    // con las horas de salida se usa el mismo marco: hora local con Kind = Utc.
    public interface IRelojOperacion
    {
        DateTime Ahora { get; }
    }

    public class RelojOperacion : IRelojOperacion
    {
        private readonly PoliticasOptions _politicas;
        public RelojOperacion(IOptions<PoliticasOptions> politicas) => _politicas = politicas.Value;

        public DateTime Ahora => DateTime.SpecifyKind(
            DateTime.UtcNow.AddHours(_politicas.DesfaseHorarioOperacionHoras), DateTimeKind.Utc);
    }

    // Horarios de un vuelo calculados con su fecha y su frecuencia embebida
    public static class HorarioVuelo
    {
        public static DateTime Salida(Vuelo v) => v.fechaOperacion.Date + TimeSpan.Parse(v.frecuencia.horaSalida);
        public static DateTime Llegada(Vuelo v)
        {
            var llegada = v.fechaOperacion.Date + TimeSpan.Parse(v.frecuencia.horaLlegada);
            return llegada < Salida(v) ? llegada.AddDays(1) : llegada; // llegada despues de medianoche
        }
    }

    // ======================= AUDITORIA (RF-049) =======================
    // La coleccion "auditoria" no existe y la BD no se modifica: las operaciones criticas
    // se registran en el log de la aplicacion. Nunca se registran datos sensibles (RNF-018).
    public interface IAuditoriaService
    {
        void Registrar(string usuario, string operacion, string entidad, string? entidadId, string resultado);
    }

    public class AuditoriaLogService : IAuditoriaService
    {
        private readonly ILogger<AuditoriaLogService> _logger;
        public AuditoriaLogService(ILogger<AuditoriaLogService> logger) => _logger = logger;

        public void Registrar(string usuario, string operacion, string entidad, string? entidadId, string resultado)
        {
            _logger.LogInformation(
                "AUDITORIA | usuario={Usuario} | operacion={Operacion} | entidad={Entidad} | id={EntidadId} | resultado={Resultado}",
                usuario, operacion, entidad, entidadId ?? "-", resultado);
        }
    }

    // ======================= CANDADO ASINCRONO POR VUELO (RF-050) =======================
    // Control de concurrencia de asientos SOLO con codigo: un SemaphoreSlim por vuelo.
    // Las reservas del mismo vuelo se atienden una a la vez (await, sin bloquear hilos).
    // Es valido para la aplicacion monolitica en un solo proceso.
    public class CandadoVueloService
    {
        private readonly ConcurrentDictionary<string, SemaphoreSlim> _candados = new();

        // Toma los candados de varios vuelos en orden fijo (evita interbloqueos en itinerarios)
        public async Task<IAsyncDisposable> TomarAsync(IEnumerable<string> vueloIds, CancellationToken ct = default)
        {
            var tomados = new List<SemaphoreSlim>();
            try
            {
                foreach (var id in vueloIds.Distinct().OrderBy(x => x, StringComparer.Ordinal))
                {
                    var candado = _candados.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
                    await candado.WaitAsync(ct);
                    tomados.Add(candado);
                }
                return new Liberador(tomados);
            }
            catch
            {
                foreach (var c in tomados) c.Release();
                throw;
            }
        }

        private sealed class Liberador : IAsyncDisposable
        {
            private readonly List<SemaphoreSlim> _tomados;
            private int _liberado;
            public Liberador(List<SemaphoreSlim> tomados) => _tomados = tomados;

            public ValueTask DisposeAsync()
            {
                if (Interlocked.Exchange(ref _liberado, 1) == 0)
                {
                    for (var i = _tomados.Count - 1; i >= 0; i--) _tomados[i].Release();
                }
                return ValueTask.CompletedTask;
            }
        }
    }
}
