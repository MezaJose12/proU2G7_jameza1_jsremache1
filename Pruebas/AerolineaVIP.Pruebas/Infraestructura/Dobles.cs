using MoldeMVC_Core.Services;

namespace AerolineaVIP.Pruebas.Infraestructura
{
    // Reloj controlado por la prueba: permite simular "ahora" (ventanas de check-in, expiracion, cancelacion).
    // Igual que el sistema, usa la hora local de Ecuador marcada como UTC.
    public class RelojFijo : IRelojOperacion
    {
        private DateTime _ahora;

        public RelojFijo(DateTime ahora) => Ahora = ahora;

        public DateTime Ahora
        {
            get => _ahora;
            set => _ahora = DateTime.SpecifyKind(value, DateTimeKind.Utc);
        }

        public void Avanzar(TimeSpan tiempo) => Ahora = Ahora + tiempo;
    }

    // Auditoria en memoria: guarda cada registro para que la prueba lo revise (CP-032, RF-049)
    public class AuditoriaFalsa : IAuditoriaService
    {
        public record Registro(string Usuario, string Operacion, string Entidad, string? EntidadId, string Resultado);

        private readonly List<Registro> _registros = new();

        public IReadOnlyList<Registro> Registros
        {
            get { lock (_registros) return _registros.ToList(); }
        }

        public void Registrar(string usuario, string operacion, string entidad, string? entidadId, string resultado)
        {
            lock (_registros) _registros.Add(new Registro(usuario, operacion, entidad, entidadId, resultado));
        }
    }
}
